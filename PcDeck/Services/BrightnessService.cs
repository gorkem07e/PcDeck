using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace PcDeck.Services
{
    /// <summary>Bir ekranın parlaklığı: dahili ekran WMI ile, harici monitörler DDC/CI ile.</summary>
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

        /// <summary>Ekranları bulur (yavaş olabilir, arka planda çağırın).</summary>
        public void Discover()
        {
            foreach (var t in _targets) if (t.PhysicalHandle != IntPtr.Zero) DestroyPhysicalMonitor(t.PhysicalHandle);
            _targets.Clear();

            // Dahili (laptop) ekran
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

            // Harici monitörler (DDC/CI destekliyse)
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

        /// <summary>Kaydırıcıdan gelen değeri uygular; hızlı ardışık çağrılarda sadece son değer gönderilir.</summary>
        public void Set(BrightnessTarget t, int value)
        {
            value = Math.Clamp(value, 0, 100);
            t.Value = value;
            Interlocked.Exchange(ref t.Pending, value);
            Task.Run(async () =>
            {
                while (true)
                {
                    if (!await t.Lock.WaitAsync(0)) return; // zaten bir yazma sürüyor; o bitince Pending'i alacak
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
