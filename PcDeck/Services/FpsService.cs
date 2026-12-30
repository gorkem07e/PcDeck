using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;

namespace PcDeck.Services
{
    public sealed class FpsInfo
    {
        public double? Fps;
        public string ProcessName;
        public string Source; // "RTSS" / "ETW"
    }

    /// <summary>
    /// Measures the FPS of the foreground app. It first checks the shared memory of RivaTuner (RTSS);
    /// otherwise it counts DXGI/D3D9 Present ETW events, as PresentMon does (requires administrator rights).
    /// </summary>
    public sealed class FpsService : IDisposable
    {
        static readonly Guid DxgiProvider = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
        static readonly Guid D3D9Provider = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");
        const string SessionName = "PcDeck-FPS";

        public event Action<FpsInfo> Updated;
        public bool EtwAvailable { get; private set; }

        readonly ConcurrentDictionary<int, int> _presentCounts = new();
        readonly int _ownPid = Environment.ProcessId;
        TraceEventSession _session;
        Timer _timer;
        int _targetPid;
        readonly Dictionary<int, string> _nameCache = new();

        public void Start()
        {
            if (TraceEventSession.IsElevated() == true)
            {
                Task.Run(() =>
                {
                    try
                    {
                        _session = new TraceEventSession(SessionName) { StopOnDispose = true };
                        var opts42 = new TraceEventProviderOptions { EventIDsToEnable = new List<int> { 42 } };
                        var opts1 = new TraceEventProviderOptions { EventIDsToEnable = new List<int> { 1 } };
                        _session.EnableProvider(DxgiProvider, TraceEventLevel.Verbose, ulong.MaxValue, opts42);
                        _session.EnableProvider(D3D9Provider, TraceEventLevel.Verbose, ulong.MaxValue, opts1);
                        _session.Source.AllEvents += OnEvent;
                        EtwAvailable = true;
                        _session.Source.Process(); // blocks
                    }
                    catch { EtwAvailable = false; }
                });
            }
            _timer = new Timer(_ => Tick(), null, 1000, 1000);
        }

        void OnEvent(TraceEvent e)
        {
            int id = (int)e.ID;
            if ((id == 42 && e.ProviderGuid == DxgiProvider) || (id == 1 && e.ProviderGuid == D3D9Provider))
                _presentCounts.AddOrUpdate(e.ProcessID, 1, (_, c) => c + 1);
        }

        void Tick()
        {
            // Target: the last app in the foreground (other than this dashboard)
            var fg = Native.GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                Native.GetWindowThreadProcessId(fg, out uint pid);
                if (pid != 0 && pid != _ownPid) _targetPid = (int)pid;
            }

            var counts = new Dictionary<int, int>();
            foreach (var k in _presentCounts.Keys)
                if (_presentCounts.TryRemove(k, out int c)) counts[k] = c;

            var info = new FpsInfo { ProcessName = GetName(_targetPid) };
            double? rtss = ReadRtss(_targetPid);
            if (rtss.HasValue) { info.Fps = rtss; info.Source = "RTSS"; }
            else if (EtwAvailable)
            {
                info.Source = "ETW";
                if (counts.TryGetValue(_targetPid, out int n) && n > 0) info.Fps = n;
            }
            Updated?.Invoke(info);
        }

        string GetName(int pid)
        {
            if (pid == 0) return null;
            if (_nameCache.TryGetValue(pid, out var n)) return n;
            try { n = Process.GetProcessById(pid).ProcessName; } catch { n = null; }
            if (_nameCache.Count > 200) _nameCache.Clear();
            _nameCache[pid] = n;
            return n;
        }

        /// <summary>If RTSS (comes with MSI Afterburner) is running, reads the FPS it measured.</summary>
        static double? ReadRtss(int pid)
        {
            if (pid == 0) return null;
            try
            {
                using var mmf = MemoryMappedFile.OpenExisting("RTSSSharedMemoryV2", MemoryMappedFileRights.Read);
                using var view = mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
                uint sig = view.ReadUInt32(0);
                if (sig != 0x52545353) return null; // 'RTSS'
                uint entrySize = view.ReadUInt32(8), arrOffset = view.ReadUInt32(12), arrSize = view.ReadUInt32(16);
                for (uint i = 0; i < arrSize; i++)
                {
                    long off = arrOffset + i * (long)entrySize;
                    if (view.ReadUInt32(off) != (uint)pid) continue;
                    uint t0 = view.ReadUInt32(off + 268), t1 = view.ReadUInt32(off + 272), frames = view.ReadUInt32(off + 276);
                    if (t1 > t0 && frames > 0) return 1000.0 * frames / (t1 - t0);
                }
            }
            catch { }
            return null;
        }

        public void Dispose()
        {
            _timer?.Dispose();
            try { _session?.Dispose(); } catch { }
        }
    }
}
