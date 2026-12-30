using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace PcDeck.Services
{
    // AJAZZ AK820 (tek renk, CRS çip, USB 1A2C:9605) ışık kontrolü.
    // Komut: 8 baytlık feature report, kanal MI_01 / kullanım sayfası 0xFF01:
    //   07 FF FF <mod-1> <parlaklık 0..4, 0 = kapalı> <hız-1> 00 00
    // Yalnızca bu komut gönderilir. Klavye ayarı kendi hafızasına yazdığı için gönderimler seyreltilir.
    public sealed class KeyboardLightService : IDisposable
    {
        public const int ModeCount = 20;

        public static readonly (int Id, string Name, string Group)[] Modes =
        {
            (1, "Sabit", "Sabit"),
            (2, "Özel (Fn kaydı)", "Sabit"),
            (3, "Nefes", "Animasyon"),
            (4, "Pervane", "Animasyon"),
            (5, "Dalga", "Animasyon"),
            (6, "Ortadan dışa", "Animasyon"),
            (7, "Akış", "Animasyon"),
            (8, "Dıştan içe", "Animasyon"),
            (13, "Çevre yılanı", "Animasyon"),
            (14, "Ters yılan", "Animasyon"),
            (15, "Köşelerden", "Animasyon"),
            (16, "Satır yılanı", "Animasyon"),
            (17, "Kıvılcım", "Animasyon"),
            (18, "Satır akışı", "Animasyon"),
            (19, "Çapraz", "Animasyon"),
            (20, "Ses dalgası", "Animasyon"),
            (9, "Dalgalanma", "Tuşa basınca"),
            (10, "Satır", "Tuşa basınca"),
            (11, "Tek tuş", "Tuşa basınca"),
            (12, "Sabit + dalga", "Tuşa basınca"),
        };

        public static string ModeName(int id)
        {
            foreach (var m in Modes) if (m.Id == id) return m.Name;
            return "Mod " + id;
        }

        // Hızın anlamı olmayan modlar
        public static bool HasSpeed(int id) => id is not (1 or 2);

        string _path;
        readonly object _lock = new();
        (int mode, int bri, int speed)? _pending;
        (int mode, int bri, int speed)? _lastSent;
        DateTime _lastSendAt = DateTime.MinValue;
        Timer _timer;
        public bool Connected { get; private set; }
        public event Action<bool> ConnectionChanged;

        public bool Refresh()
        {
            var p = FindPath();
            bool c = p != null;
            _path = p;
            if (c != Connected) { Connected = c; ConnectionChanged?.Invoke(c); }
            return c;
        }

        // Ayarı sıraya koy; art arda gelen değişiklikler birleştirilir (en fazla ~3/sn).
        public void Apply(int mode, int brightness, int speed, bool force = false)
        {
            mode = Math.Clamp(mode, 1, ModeCount);
            brightness = Math.Clamp(brightness, 0, 4);
            speed = Math.Clamp(speed, 1, 5);
            lock (_lock)
            {
                if (!force && _pending == null && _lastSent == (mode, brightness, speed)) return;
                _pending = (mode, brightness, speed);
                double wait = Math.Max(0, 350 - (DateTime.Now - _lastSendAt).TotalMilliseconds);
                _timer ??= new Timer(_ => Flush());
                _timer.Change((int)wait + 60, Timeout.Infinite);
            }
        }

        void Flush()
        {
            (int mode, int bri, int speed) s;
            lock (_lock)
            {
                if (_pending == null) return;
                s = _pending.Value;
                _pending = null;
                _lastSendAt = DateTime.Now;
            }
            bool ok = Send(s.mode, s.bri, s.speed);
            if (!ok && Refresh()) ok = Send(s.mode, s.bri, s.speed);
            if (ok) lock (_lock) _lastSent = s;
        }

        bool Send(int mode, int bri, int speed)
        {
            var path = _path ?? FindPath();
            if (path == null) { SetConnected(false); return false; }
            using var h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h.IsInvalid) { _path = null; SetConnected(false); return false; }
            var buf = new byte[] { 0x07, 0xFF, 0xFF, (byte)(mode - 1), (byte)bri, (byte)(speed - 1), 0x00, 0x00 };
            bool ok = HidD_SetFeature(h, buf, buf.Length);
            SetConnected(ok);
            return ok;
        }

        void SetConnected(bool c)
        {
            if (c == Connected) return;
            Connected = c;
            ConnectionChanged?.Invoke(c);
        }

        // VID 1A2C cihazlarında 0xFF01 / kullanım 1 / 8 baytlık feature kanalını arar.
        static string FindPath()
        {
            foreach (var p in HidPaths())
            {
                var lp = p.ToLowerInvariant();
                if (!lp.Contains("vid_1a2c&pid_9605")) continue;
                using var h = CreateFile(p, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h.IsInvalid || !HidD_GetPreparsedData(h, out var pp)) continue;
                try
                {
                    HidP_GetCaps(pp, out var caps);
                    if (caps.UsagePage == 0xFF01 && caps.Usage == 1 && caps.FeatureReportByteLength == 8) return p;
                }
                finally { HidD_FreePreparsedData(pp); }
            }
            return null;
        }

        static List<string> HidPaths()
        {
            var list = new List<string>();
            HidD_GetHidGuid(out var g);
            var set = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return list;
            try
            {
                var d = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
                for (int i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d); i++)
                {
                    SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out int req, IntPtr.Zero);
                    if (req <= 0) continue;
                    var buf = Marshal.AllocHGlobal(req);
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (SetupDiGetDeviceInterfaceDetail(set, ref d, buf, req, out _, IntPtr.Zero))
                            list.Add(Marshal.PtrToStringUni(buf + 4));
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return list;
        }

        public void Dispose()
        {
            lock (_lock) { _timer?.Dispose(); _timer = null; }
        }

        // ---------- Win32 ----------
        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid g; public int flags; public IntPtr r; }

        [StructLayout(LayoutKind.Sequential)]
        struct HIDP_CAPS
        {
            public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices,
                NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices, NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
        }

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, out HIDP_CAPS c);
        [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int len);
        [DllImport("setupapi.dll", SetLastError = true)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr w, int f);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref SP_DEVICE_INTERFACE_DATA d, IntPtr det, int size, out int req, IntPtr di);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern SafeFileHandle CreateFile(string n, uint a, uint s, IntPtr sec, uint c, uint f, IntPtr t);
    }
}
