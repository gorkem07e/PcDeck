using System;
using System.Management;

namespace PcDeck.Services
{
    /// <summary>
    /// MSI laptoplarda fan devirlerini üreticinin WMI arayüzünden okur (root\WMI, MSI_ACPI.Get_Fan). Yönetici izni ister.
    /// Yalnızca okuma yapar; Set_* yöntemleri bilerek kullanılmaz.
    /// Yanıt: [0] başarı bayrağı, sonra fan başına 2 bayt (büyük uçlu) takometre değeri; devir = 480000 / değer.
    /// </summary>
    sealed class MsiFanReader : IDisposable
    {
        const double TachoToRpm = 480000;
        const int MaxFailures = 3;

        ManagementObject _acpi;
        ManagementClass _package;
        int _failures;

        /// <summary>İşlemci ve ekran kartı fanı (rpm). Desteklenmiyorsa ikisi de null; duran fan 0.</summary>
        public (int? Cpu, int? Gpu) Read()
        {
            if (_failures >= MaxFailures) return (null, null); // MSI değil ya da izin yok: tekrar tekrar deneme
            try
            {
                _acpi ??= Find();
                if (_acpi == null) { _failures = MaxFailures; return (null, null); }
                _package ??= new ManagementClass(@"root\WMI", "Package_32", null);

                using var data = _package.CreateInstance();
                data["Bytes"] = new byte[32]; // alt özellik 0: fan devirleri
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
            return rpm > 12000 ? null : (int)Math.Round(rpm / 10) * 10; // anlamsız değerleri gösterme
        }

        public void Dispose()
        {
            _acpi?.Dispose();
            _package?.Dispose();
        }
    }
}
