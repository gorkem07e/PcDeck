using System;
using System.Management;

namespace PcDeck.Services
{
    /// <summary>
    /// Reads the fan speeds on MSI laptops from the manufacturer's WMI interface (root\WMI, MSI_ACPI.Get_Fan). Needs administrator rights.
    /// It only reads; the Set_* methods are deliberately not used.
    /// Response: [0] success flag, then a 2-byte (big-endian) tachometer value per fan; speed = 480000 / value.
    /// </summary>
    sealed class MsiFanReader : IDisposable
    {
        const double TachoToRpm = 480000;
        const int MaxFailures = 3;

        ManagementObject _acpi;
        ManagementClass _package;
        int _failures;

        /// <summary>CPU and GPU fan (rpm). Both null if unsupported; 0 for a stopped fan.</summary>
        public (int? Cpu, int? Gpu) Read()
        {
            if (_failures >= MaxFailures) return (null, null); // not an MSI or no permission: do not keep trying
            try
            {
                _acpi ??= Find();
                if (_acpi == null) { _failures = MaxFailures; return (null, null); }
                _package ??= new ManagementClass(@"root\WMI", "Package_32", null);

                using var data = _package.CreateInstance();
                data["Bytes"] = new byte[32]; // sub-feature 0: fan speeds
                using var input = _acpi.GetMethodParameters("Get_Fan");
                input["Data"] = data;
                using var output = _acpi.InvokeMethod("Get_Fan", input, null);
                using var result = output?["Data"] as ManagementBaseObject;
                if (result?["Bytes"] is not byte[] b || b.Length < 5 || b[0] == 0) { _failures++; return (null, null); }

                _failures = 0;
                return (ToRpm(b[1], b[2]), ToRpm(b[3], b[4]));
            }
            catch
            {
                _failures++;
                return (null, null);
            }
        }

        static ManagementObject Find()
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM MSI_ACPI");
            foreach (ManagementObject o in searcher.Get()) return o;
            return null;
        }

        static int? ToRpm(byte hi, byte lo)
        {
            int tacho = (hi << 8) | lo;
            if (tacho == 0) return 0;
            double rpm = TachoToRpm / tacho;
            return rpm > 12000 ? null : (int)Math.Round(rpm / 10) * 10; // do not show meaningless values
        }

        public void Dispose()
        {
            _acpi?.Dispose();
            _package?.Dispose();
        }
    }
}
