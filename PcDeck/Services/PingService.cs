using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;

namespace PcDeck.Services
{
    public sealed class PingInfo
    {
        public long? Ms;
        public double Jitter;
        public double LossPercent;
        public string Host;
    }

    public sealed class PingService : IDisposable
    {
        public event Action<PingInfo> Updated;
        readonly string _host;
        readonly CancellationTokenSource _cts = new();
        readonly Queue<long?> _history = new();

        public PingService(string host) { _host = string.IsNullOrWhiteSpace(host) ? "1.1.1.1" : host; }

        public void Start() => Task.Run(Loop);

        async Task Loop()
        {
            using var ping = new Ping();
            while (!_cts.IsCancellationRequested)
            {
                long? ms = null;
                try
                {
                    var r = await ping.SendPingAsync(_host, 1500);
                    if (r.Status == IPStatus.Success) ms = r.RoundtripTime;
                }
                catch { }

                _history.Enqueue(ms);
                while (_history.Count > 20) _history.Dequeue();
                var ok = _history.Where(x => x.HasValue).Select(x => (double)x.Value).ToList();
                double jitter = 0;
                for (int i = 1; i < ok.Count; i++) jitter += Math.Abs(ok[i] - ok[i - 1]);
                if (ok.Count > 1) jitter /= ok.Count - 1;

                Updated?.Invoke(new PingInfo
                {
                    Ms = ms,
                    Jitter = jitter,
                    LossPercent = 100.0 * _history.Count(x => !x.HasValue) / _history.Count,
                    Host = _host
                });
                try { await Task.Delay(1000, _cts.Token); } catch { }
            }
        }

        public void Dispose() => _cts.Cancel();
    }
}
