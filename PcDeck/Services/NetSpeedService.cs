using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace PcDeck.Services
{
    /// <summary>
    /// Current download/upload: reads the Windows byte counters of the network adapter that goes online, once a second.
    /// It sends no data itself and does not affect ping.
    /// </summary>
    public sealed class NetSpeedService : IDisposable
    {
        /// <summary>Download and upload (Mbps); null if there is no connection.</summary>
        public event Action<double?, double?> Updated;
        readonly CancellationTokenSource _cts = new();

        [DllImport("iphlpapi.dll")] static extern int GetBestInterface(uint destAddr, out uint index);

        public void Start() => Task.Run(Loop);

        // Only the adapter on the route to the internet is used, so virtual adapters (WSL, Hyper-V, Hamachi…) are not counted
        static NetworkInterface FindInternetNic()
        {
            uint dest = BitConverter.ToUInt32(IPAddress.Parse("1.1.1.1").GetAddressBytes(), 0);
            if (GetBestInterface(dest, out uint index) != 0) return null;
            return NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
            {
                try { return n.GetIPProperties().GetIPv4Properties()?.Index == index; } catch { return false; }
            });
        }

        async Task Loop()
        {
            NetworkInterface nic = null;
            long rx = 0, tx = 0, at = 0;
            for (int i = 0; !_cts.IsCancellationRequested; i++)
            {
                double? down = null, up = null;
                try
                {
                    if (nic == null || i % 10 == 0) // the connection may have moved from Wi-Fi to cable
                    {
                        var n = FindInternetNic();
                        if (n?.Id != nic?.Id) at = 0;
                        nic = n;
                    }
                    if (nic != null)
                    {
                        var s = nic.GetIPStatistics();
                        long now = Stopwatch.GetTimestamp();
                        if (at != 0 && s.BytesReceived >= rx && s.BytesSent >= tx)
                        {
                            double sec = Stopwatch.GetElapsedTime(at, now).TotalSeconds;
                            down = (s.BytesReceived - rx) * 8 / 1e6 / sec;
                            up = (s.BytesSent - tx) * 8 / 1e6 / sec;
                        }
                        (rx, tx, at) = (s.BytesReceived, s.BytesSent, now);
                    }
                }
                catch { nic = null; at = 0; }
                Updated?.Invoke(down, up);
                try { await Task.Delay(1000, _cts.Token); } catch { }
            }
        }

        public void Dispose() => _cts.Cancel();
    }

    public enum SpeedPhase { Download, Upload }

    public sealed class SpeedTestException : Exception { public SpeedTestException(string message) : base(message) { } }

    /// <summary>
    /// Speed test: downloads data from Cloudflare's public test server over a few connections, then uploads.
    /// Runs only when called. The uploaded data is random bytes.
    /// </summary>
    public static class SpeedTest
    {
        const string DownUrl = "https://speed.cloudflare.com/__down?bytes=25000000";
        const string UpUrl = "https://speed.cloudflare.com/__up";
        const int UploadSize = 25_000_000;
        const int Connections = 6;
        const double WarmupSec = 2, MeasureSec = 6; // the first seconds, while the connections speed up, are left out of the result

        /// <summary>progress: stage, speed so far (Mbps), progress of the stage (0–1).</summary>
        public static async Task<(double Down, double Up)> RunAsync(Action<SpeedPhase, double, double> progress, CancellationToken ct)
        {
            using var handler = new SocketsHttpHandler
            {
                ConnectTimeout = TimeSpan.FromSeconds(8),
                AutomaticDecompression = DecompressionMethods.None,
                ConnectCallback = async (ctx, token) =>
                {
                    // Fixed send buffer: keeps the upload counter from counting data that has not been sent yet as speed
                    var s = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true, SendBufferSize = 512 * 1024 };
                    try { await s.ConnectAsync(ctx.DnsEndPoint, token); return new NetworkStream(s, ownsSocket: true); }
                    catch { s.Dispose(); throw; }
                }
            };
            using var http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            double down = await Measure(SpeedPhase.Download, (add, t) => Download(http, add, t), progress, ct);
            double up = await Measure(SpeedPhase.Upload, (add, t) => Upload(http, add, t), progress, ct);
            return (down, up);
        }

        static async Task<double> Measure(SpeedPhase phase, Func<Action<int>, CancellationToken, Task> worker, Action<SpeedPhase, double, double> progress, CancellationToken ct)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            long total = 0;
            var tasks = Enumerable.Range(0, Connections).Select(_ => Task.Run(() => worker(n => Interlocked.Add(ref total, n), stop.Token))).ToArray();
            try
            {
                // Wait until the first data arrives: connection setup time must not be part of the measurement
                var wait = Stopwatch.StartNew();
                while (Interlocked.Read(ref total) == 0)
                {
                    if (tasks.All(t => t.IsCompleted)) await tasks[0]; // all failed: pass the error on
                    if (wait.Elapsed.TotalSeconds > 10) throw new SpeedTestException("Test sunucusu yanıt vermiyor");
                    await Task.Delay(50, ct);
                }

                var clock = Stopwatch.StartNew();
                long baseBytes = 0;
                double baseSec = 0, mbps = 0;
                bool warm = false;
                while (clock.Elapsed.TotalSeconds < WarmupSec + MeasureSec)
                {
                    await Task.Delay(200, ct);
                    if (tasks.All(t => t.IsCompleted)) await tasks[0];
                    double sec = clock.Elapsed.TotalSeconds;
                    long bytes = Interlocked.Read(ref total);
                    if (!warm && sec >= WarmupSec) { warm = true; baseBytes = bytes; baseSec = sec; if (phase == SpeedPhase.Upload) mbps = 0; }
                    else if (sec - baseSec > 0.1) mbps = (bytes - baseBytes) * 8 / 1e6 / (sec - baseSec);
                    // Buffers fill at the very start of the upload and the speed looks too high: report 0 until the warm-up ends
                    progress?.Invoke(phase, warm || phase == SpeedPhase.Download ? mbps : 0,Math.Min(1, sec / (WarmupSec + MeasureSec)));
                }
                if (mbps <= 0) throw new SpeedTestException("Bağlantı test sırasında koptu");
                return mbps;
            }
            finally
            {
                stop.Cancel();
                try { await Task.WhenAll(tasks); } catch { }
            }
        }

        static void Check(HttpResponseMessage r)
        {
            if (r.StatusCode == HttpStatusCode.TooManyRequests) throw new SpeedTestException("Çok sık test yapıldı, biraz sonra dene");
            if (!r.IsSuccessStatusCode) throw new SpeedTestException($"Test sunucusu hata verdi ({(int)r.StatusCode})");
        }

        static async Task Download(HttpClient http, Action<int> add, CancellationToken ct)
        {
            var buf = new byte[128 * 1024];
            while (!ct.IsCancellationRequested)
            {
                using var r = await http.GetAsync(DownUrl, HttpCompletionOption.ResponseHeadersRead, ct);
                Check(r);
                using var s = await r.Content.ReadAsStreamAsync(ct);
                int n;
                while ((n = await s.ReadAsync(buf, ct)) > 0) add(n);
            }
        }

        static async Task Upload(HttpClient http, Action<int> add, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                using var content = new CountingContent(add);
                using var r = await http.PostAsync(UpUrl, content, ct);
                Check(r);
            }
        }

        sealed class CountingContent : HttpContent
        {
            static readonly byte[] Block = MakeBlock();
            readonly Action<int> _add;
            public CountingContent(Action<int> add) { _add = add; }

            static byte[] MakeBlock() { var b = new byte[32 * 1024]; new Random().NextBytes(b); return b; }

            protected override bool TryComputeLength(out long length) { length = UploadSize; return true; }
            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context) => SerializeToStreamAsync(stream, context, default);
            protected override async Task SerializeToStreamAsync(Stream stream, TransportContext context, CancellationToken ct)
            {
                for (int left = UploadSize; left > 0;)
                {
                    int n = Math.Min(left, Block.Length);
                    await stream.WriteAsync(Block.AsMemory(0, n), ct);
                    left -= n;
                    _add(n);
                }
            }
        }
    }
}
