using System;
using System.Linq;
using System.Management;
using System.Threading;
using LibreHardwareMonitor.Hardware;

namespace PcDeck.Services
{
    public sealed class HwSnapshot
    {
        public string CpuName, GpuName;
        public float? CpuLoad, CpuTemp, CpuClockGhz, CpuPower;
        public float? GpuLoad, GpuTemp, GpuHotspot, GpuMemUsedMb, GpuMemTotalMb, GpuPower;
        public double RamUsedGb, RamTotalGb, RamPercent;
        public bool CpuTempFromAcpi;
        public int? CpuFanRpm, GpuFanRpm; // only on laptops that support it (MSI)
    }

    /// <summary>Reads CPU/GPU load and temperature with LibreHardwareMonitor and RAM with GlobalMemoryStatusEx.</summary>
    public sealed class HardwareService : IDisposable
    {
        public event Action<HwSnapshot> Updated;
        Computer _computer;
        Thread _thread;
        volatile bool _running;
        DateTime _lastAcpi = DateTime.MinValue;
        float? _acpiTemp;
        readonly MsiFanReader _fans = new();
        (int? Cpu, int? Gpu) _fanRpm;
        int _loop;

        public void Start()
        {
            _running = true;
            _thread = new Thread(Loop) { IsBackground = true, Name = "HW", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }

        void Loop()
        {
            try
            {
                _computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true };
                _computer.Open();
            }
            catch { _computer = null; }

            while (_running)
            {
                var snap = new HwSnapshot();
                try { ReadSensors(snap); } catch { }
                ReadRam(snap);
                if (snap.CpuTemp == null || snap.CpuTemp <= 0) { snap.CpuTemp = ReadAcpiTemp(); snap.CpuTempFromAcpi = snap.CpuTemp != null; }
                if (_loop++ % 2 == 0) _fanRpm = _fans.Read(); // once every 2 s is enough
                (snap.CpuFanRpm, snap.GpuFanRpm) = _fanRpm;
                Updated?.Invoke(snap);
                Thread.Sleep(1000);
            }
        }

        void ReadSensors(HwSnapshot s)
        {
            if (_computer == null) return;
            IHardware gpu = null;
            foreach (var hw in _computer.Hardware)
            {
                if (hw.HardwareType == HardwareType.Cpu)
                {
                    hw.Update();
                    s.CpuName = hw.Name;
                    var sensors = hw.Sensors;
                    s.CpuLoad = sensors.FirstOrDefault(x => x.SensorType == SensorType.Load && x.Name == "CPU Total")?.Value;
                    s.CpuTemp = Pick(sensors, SensorType.Temperature, "CPU Package", "Core Max", "Core Average", "Core (Tctl/Tdie)", "Core (Tdie)", "Core (Tctl)");
                    var clocks = sensors.Where(x => x.SensorType == SensorType.Clock && x.Name.StartsWith("Core #") && x.Value > 0).Select(x => x.Value.Value).ToList();
                    if (clocks.Count > 0) s.CpuClockGhz = clocks.Average() / 1000f;
                    s.CpuPower = Pick(sensors, SensorType.Power, "CPU Package");
                }
                else if (hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd)
                {
                    gpu = hw; // the discrete GPU has priority
                }
                else if (hw.HardwareType == HardwareType.GpuIntel && gpu == null)
                {
                    gpu = hw;
                }
            }

            if (gpu != null)
            {
                gpu.Update();
                s.GpuName = gpu.Name;
                var g = gpu.Sensors;
                s.GpuLoad = Pick(g, SensorType.Load, "GPU Core", "D3D 3D");
                s.GpuTemp = Pick(g, SensorType.Temperature, "GPU Core");
                s.GpuHotspot = Pick(g, SensorType.Temperature, "GPU Hot Spot");
                s.GpuMemUsedMb = Pick(g, SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used");
                s.GpuMemTotalMb = Pick(g, SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total");
                s.GpuPower = Pick(g, SensorType.Power, "GPU Package", "GPU Power");
            }
        }

        static float? Pick(ISensor[] sensors, SensorType type, params string[] names)
        {
            foreach (var n in names)
            {
                var v = sensors.FirstOrDefault(x => x.SensorType == type && x.Name == n)?.Value;
                if (v.HasValue && !float.IsNaN(v.Value)) return v;
            }
            return null;
        }

        static void ReadRam(HwSnapshot s)
        {
            var m = new Native.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
            if (Native.GlobalMemoryStatusEx(ref m))
            {
                s.RamTotalGb = m.ullTotalPhys / 1073741824.0;
                s.RamUsedGb = (m.ullTotalPhys - m.ullAvailPhys) / 1073741824.0;
                s.RamPercent = s.RamUsedGb / s.RamTotalGb * 100.0;
            }
        }

        /// <summary>Fallback without the LHM driver (PawnIO): ACPI thermal zone (approximate value, requires administrator rights).</summary>
        float? ReadAcpiTemp()
        {
            if ((DateTime.Now - _lastAcpi).TotalSeconds < 5) return _acpiTemp;
            _lastAcpi = DateTime.Now;
            try
            {
                using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
                float max = 0;
                foreach (ManagementObject o in searcher.Get())
                {
                    var c = Convert.ToDouble(o["CurrentTemperature"]) / 10.0 - 273.15;
                    if (c > max && c < 125) max = (float)c;
                }
                _acpiTemp = max > 0 ? max : null;
            }
            catch { _acpiTemp = null; }
            return _acpiTemp;
        }

        public void Dispose()
        {
            _running = false;
            try { _thread?.Join(2000); } catch { }
            try { _computer?.Close(); } catch { }
            _fans.Dispose();
        }
    }
}
