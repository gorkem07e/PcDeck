using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace PcDeck.Services
{
    /// <summary>Brightness of a screen: the built-in screen through WMI, external monitors through DDC/CI.</summary>
    public sealed class BrightnessTarget
    {
        public string Name { get; set; }
        public int Value { get; set; }
        internal bool IsWmi;
        internal IntPtr PhysicalHandle;
        internal uint Min, Max = 100;
        internal int Pending = -1;
        internal readonly SemaphoreSlim Lock = new(1, 1);
    }

    public sealed class BrightnessService : IDisposable
    {
        readonly List<BrightnessTarget> _targets = new();
        public IReadOnlyList<BrightnessTarget> Targets => _targets;

        /// <summary>Finds the screens (can be slow, call in the background).</summary>
        public void Discover()
        {
            foreach (var t in _targets) if (t.PhysicalHandle != IntPtr.Zero) DestroyPhysicalMonitor(t.PhysicalHandle);
            _targets.Clear();

            // Built-in (laptop) screen
            try
            {
                using var s = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
                foreach (ManagementObject o in s.Get())
                {
                    _targets.Add(new BrightnessTarget { Name = "Dahili ekran", IsWmi = true, Value = Convert.ToInt32(o["CurrentBrightness"]) });
                    break;
                }
            }
            catch { }

            // External monitors (if they support DDC/CI)
            int idx = 1;
            foreach (var mon in Native.GetMonitors())
            {
                if (!GetNumberOfPhysicalMonitorsFromHMONITOR(mon.Handle, out uint count) || count == 0) continue;
                var arr = new PHYSICAL_MONITOR[count];
                if (!GetPhysicalMonitorsFromHMONITOR(mon.Handle, count, arr)) continue;
                foreach (var pm in arr)
                {
                    if (GetMonitorBrightness(pm.hPhysicalMonitor, out uint min, out uint cur, out uint max) && max > min)
                    {
                        _targets.Add(new BrightnessTarget
                        {
                            Name = "Monitör " + idx++,
                            PhysicalHandle = pm.hPhysicalMonitor,
                            Min = min, Max = max,
                            Value = (int)Math.Round((cur - min) * 100.0 / (max - min))
                        });
                    }
                    else DestroyPhysicalMonitor(pm.hPhysicalMonitor);
                }
            }
        }

        /// <summary>Applies the value from the slider; during rapid calls only the last value is sent.</summary>
        public void Set(BrightnessTarget t, int value)
        {
            value = Math.Clamp(value, 0, 100);
            t.Value = value;
            Interlocked.Exchange(ref t.Pending, value);
            Task.Run(async () =>
            {
                while (true)
                {
                    if (!await t.Lock.WaitAsync(0)) return; // a write is already in progress; it will pick up Pending when it finishes
                    try
                    {
                        int v;
                        while ((v = Interlocked.Exchange(ref t.Pending, -1)) >= 0)
                        {
                            if (t.IsWmi) SetWmi(v);
                            else SetMonitorBrightness(t.PhysicalHandle, (uint)(t.Min + (t.Max - t.Min) * v / 100.0));
                            await Task.Delay(t.IsWmi ? 30 : 80);
                        }
                    }
                    catch { }
                    finally { t.Lock.Release(); }
                    if (Volatile.Read(ref t.Pending) < 0) return;
                }
            });
        }

        static void SetWmi(int v)
        {
            using var s = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
            foreach (ManagementObject o in s.Get())
            {
                o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)v });
                break;
            }
        }

        public void Dispose()
        {
            foreach (var t in _targets) if (t.PhysicalHandle != IntPtr.Zero) DestroyPhysicalMonitor(t.PhysicalHandle);
            _targets.Clear();
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PHYSICAL_MONITOR
        {
            public IntPtr hPhysicalMonitor;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szPhysicalMonitorDescription;
        }

        [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint count);
        [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint count, [Out] PHYSICAL_MONITOR[] arr);
        [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint cur, out uint max);
        [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(IntPtr h, uint value);
        [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitor(IntPtr h);
    }
}
