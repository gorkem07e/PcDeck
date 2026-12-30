using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace PcDeck.Services
{
    public sealed class AudioDeviceItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string ShortName { get; set; }
        public string FullName { get; set; }
        public bool IsHeadphone => (FullName ?? "").Contains("Kulak", StringComparison.OrdinalIgnoreCase)
                                   || (FullName ?? "").Contains("Head", StringComparison.OrdinalIgnoreCase);
        public bool IsDefault { get; set; }
    }

    /// <summary>Audio sessions of the same app (process); the volume is applied to all of them together.</summary>
    public sealed class AppAudioGroup : IDisposable
    {
        public string Key { get; init; }
        public string Name { get; init; }
        public string ExePath { get; init; }
        public bool IsSystem { get; init; }
        public List<AudioSessionControl> Sessions { get; } = new();

        public bool AnyActive
        {
            get
            {
                foreach (var s in Sessions) try { if (s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive) return true; } catch { }
                return false;
            }
        }

        public float Peak
        {
            get
            {
                float m = 0;
                foreach (var s in Sessions) try { m = Math.Max(m, s.AudioMeterInformation.MasterPeakValue); } catch { }
                return m;
            }
        }

        public float Volume
        {
            get { foreach (var s in Sessions) try { return s.SimpleAudioVolume.Volume; } catch { } return 0; }
            set { foreach (var s in Sessions) try { s.SimpleAudioVolume.Volume = Math.Clamp(value, 0f, 1f); } catch { } }
        }

        public bool Muted
        {
            get { foreach (var s in Sessions) try { return s.SimpleAudioVolume.Mute; } catch { } return false; }
            set { foreach (var s in Sessions) try { s.SimpleAudioVolume.Mute = value; } catch { } }
        }

        public void Dispose()
        {
            foreach (var s in Sessions) try { s.Dispose(); } catch { }
            Sessions.Clear();
        }
    }

    /// <summary>Volume/mute of the default output device, and changing the default device.</summary>
    /// <remarks>
    /// Does not poll: listens to Windows notifications (device added/removed/default changed, volume changed).
    /// Events arrive on a COM thread; subscribers must marshal them to the UI thread.
    /// </remarks>
    public sealed class AudioService : IDisposable
    {
        readonly MMDeviceEnumerator _enum = new();
        readonly NotificationClient _notify;
        MMDevice _default;
        string _defaultId;
        readonly Dictionary<string, (string Title, string Sub, string Full)> _names = new();

        /// <summary>The device list or the default device changed.</summary>
        public event Action DevicesChanged;
        /// <summary>The volume or mute state changed (possibly from somewhere else).</summary>
        public event Action VolumeChanged;

        public AudioService()
        {
            _notify = new NotificationClient(this);
            try { _enum.RegisterEndpointNotificationCallback(_notify); } catch { }
            RefreshDefault();
            RefreshMic();
        }

        /// <summary>Re-reads the default device (call on the UI thread, after the notification).</summary>
        public void RefreshDefault()
        {
            try
            {
                var d = _enum.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                if (d.ID == _defaultId) { d.Dispose(); return; }
                if (_default != null)
                {
                    try { _default.AudioEndpointVolume.OnVolumeNotification -= OnVolume; } catch { }
                    _default.Dispose();
                }
                _default = d;
                _defaultId = d.ID;
                try { _default.AudioEndpointVolume.OnVolumeNotification += OnVolume; } catch { }
            }
            catch { _default = null; _defaultId = null; }
        }

        void OnVolume(AudioVolumeNotificationData data) => VolumeChanged?.Invoke();

        MMDevice Default => _default;

        public string DefaultId => _defaultId;

        public float Volume
        {
            get { try { return Default?.AudioEndpointVolume.MasterVolumeLevelScalar ?? 0; } catch { return 0; } }
            set { try { var d = Default; if (d != null) d.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(value, 0f, 1f); } catch { } }
        }

        public bool Muted
        {
            get { try { return Default?.AudioEndpointVolume.Mute ?? false; } catch { return false; } }
            set { try { var d = Default; if (d != null) d.AudioEndpointVolume.Mute = value; } catch { } }
        }

        public List<AudioDeviceItem> GetOutputDevices() => GetDevices(DataFlow.Render, DefaultId);
        public List<AudioDeviceItem> GetInputDevices() => GetDevices(DataFlow.Capture, MicId);

        List<AudioDeviceItem> GetDevices(DataFlow flow, string def)
        {
            var list = new List<AudioDeviceItem>();
            try
            {
                foreach (var d in _enum.EnumerateAudioEndPoints(flow, DeviceState.Active))
                {
                    string id = d.ID;
                    // Reading a name is expensive (NAudio scans the whole property store): read it once per device
                    if (!_names.TryGetValue(id, out var n))
                    {
                        // "Hoparlör (Realtek Audio)" -> title: "Hoparlör", subtitle: "Realtek Audio"
                        string full = d.FriendlyName;
                        string sub;
                        try { sub = d.DeviceFriendlyName; } catch { sub = ""; }
                        int p = full.IndexOf(" (", StringComparison.Ordinal);
                        string title = p > 0 ? full.Substring(0, p) : full;
                        // "SteelSeries Sonar - Gaming" -> title "Gaming", subtitle "SteelSeries Sonar"
                        int dash = title.LastIndexOf(" - ", StringComparison.Ordinal);
                        if (dash > 0) { sub = title.Substring(0, dash); title = title.Substring(dash + 3); }
                        n = (title, sub, full);
                        _names[id] = n;
                    }
                    list.Add(new AudioDeviceItem { Id = id, Name = n.Title, ShortName = n.Sub, FullName = n.Full, IsDefault = id == def });
                    d.Dispose();
                }
            }
            catch { }
            return list;
        }

        public void SetDefault(string deviceId)
        {
            try
            {
                var cfg = (IPolicyConfig)new CPolicyConfigClient();
                cfg.SetDefaultEndpoint(deviceId, ERole.eConsole);
                cfg.SetDefaultEndpoint(deviceId, ERole.eMultimedia);
                cfg.SetDefaultEndpoint(deviceId, ERole.eCommunications);
                Marshal.ReleaseComObject(cfg);
            }
            catch { }
        }

        // ---------- App volumes ----------

        readonly Dictionary<uint, (string Name, string Path)> _procs = new();

        (string Name, string Path) ProcessInfo(uint pid)
        {
            if (_procs.TryGetValue(pid, out var info)) return info;
            string name = null, path = Native.GetProcessPath((int)pid);
            try
            {
                if (path != null)
                {
                    var desc = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription;
                    if (!string.IsNullOrWhiteSpace(desc)) name = desc.Trim();
                }
                name ??= System.Diagnostics.Process.GetProcessById((int)pid).ProcessName;
            }
            catch { name ??= path != null ? System.IO.Path.GetFileNameWithoutExtension(path) : null; }
            info = (name, path);
            if (name != null) _procs[pid] = info;
            return info;
        }

        /// <summary>Audio sessions on the default output device, grouped by app. The caller must Dispose them.</summary>
        public List<AppAudioGroup> GetAppSessions()
        {
            var groups = new Dictionary<string, AppAudioGroup>();
            var dev = Default;
            if (dev == null) return new List<AppAudioGroup>();
            try
            {
                var mgr = dev.AudioSessionManager;
                mgr.RefreshSessions();
                var col = mgr.Sessions;
                for (int i = 0; i < col.Count; i++)
                {
                    var s = col[i];
                    try
                    {
                        if (s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateExpired) { s.Dispose(); continue; }
                        bool sys = s.IsSystemSoundsSession;
                        uint pid = s.GetProcessID;
                        string key, name, path = null;
                        if (sys) { key = "#system"; name = "Sistem sesleri"; }
                        else
                        {
                            (name, path) = ProcessInfo(pid);
                            if (name == null) { s.Dispose(); continue; } // process that has exited
                            key = (path ?? name).ToLowerInvariant();
                        }
                        if (!groups.TryGetValue(key, out var g))
                            groups[key] = g = new AppAudioGroup { Key = key, Name = name, ExePath = path, IsSystem = sys };
                        g.Sessions.Add(s);
                    }
                    catch { try { s.Dispose(); } catch { } }
                }
            }
            catch { }
            return new List<AppAudioGroup>(groups.Values);
        }

        // ---------- Microphone ----------

        MMDevice _mic;
        string _micId;
        NAudio.CoreAudioApi.WasapiCapture _cap;
        volatile float _micPeak;

        /// <summary>The microphone level or mute state changed.</summary>
        public event Action MicChanged;

        public string MicId => _micId;
        public bool HasMic => _mic != null;

        public void RefreshMic()
        {
            try
            {
                MMDevice d;
                try { d = _enum.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia); }
                catch { d = null; }
                if (d?.ID == _micId) { d?.Dispose(); return; }
                bool metering = _cap != null;
                StopMicMeter();
                if (_mic != null)
                {
                    try { _mic.AudioEndpointVolume.OnVolumeNotification -= OnMicVolume; } catch { }
                    _mic.Dispose();
                }
                _mic = d;
                _micId = d?.ID;
                if (_mic != null) try { _mic.AudioEndpointVolume.OnVolumeNotification += OnMicVolume; } catch { }
                if (metering) StartMicMeter();
            }
            catch { _mic = null; _micId = null; }
        }

        void OnMicVolume(AudioVolumeNotificationData data) => MicChanged?.Invoke();

        public string MicName
        {
            get
            {
                if (_mic == null) return null;
                foreach (var d in GetInputDevices()) if (d.IsDefault) return d.Name + (string.IsNullOrEmpty(d.ShortName) ? "" : " · " + d.ShortName);
                return null;
            }
        }

        /// <summary>Microphone sensitivity (the input level in Windows), 0–1.</summary>
        public float MicVolume
        {
            get { try { return _mic?.AudioEndpointVolume.MasterVolumeLevelScalar ?? 0; } catch { return 0; } }
            set { try { if (_mic != null) _mic.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(value, 0f, 1f); } catch { } }
        }

        public bool MicMuted
        {
            get { try { return _mic?.AudioEndpointVolume.Mute ?? false; } catch { return false; } }
            set { try { if (_mic != null) _mic.AudioEndpointVolume.Mute = value; } catch { } }
        }

        /// <summary>Starts listening to the microphone (only to measure the level; nothing is recorded).</summary>
        public bool StartMicMeter()
        {
            StopMicMeter();
            if (_mic == null) return false;
            try
            {
                _cap = new NAudio.CoreAudioApi.WasapiCapture(_mic);
                _cap.DataAvailable += OnMicData;
                _cap.StartRecording();
                return true;
            }
            catch { StopMicMeter(); return false; }
        }

        public void StopMicMeter()
        {
            var c = _cap;
            _cap = null;
            _micPeak = 0;
            if (c == null) return;
            try { c.DataAvailable -= OnMicData; c.StopRecording(); } catch { }
            try { c.Dispose(); } catch { }
        }

        /// <summary>Diagnosis: number of audio buffers received and the highest level seen.</summary>
        public int MicBuffers;
        public float MicMaxPeak;

        /// <summary>Highest level since the last read (0–1).</summary>
        public float TakeMicPeak()
        {
            float p = _micPeak;
            _micPeak = 0;
            return p;
        }

        void OnMicData(object sender, NAudio.Wave.WaveInEventArgs e)
        {
            var f = (sender as NAudio.CoreAudioApi.WasapiCapture)?.WaveFormat;
            MicBuffers++;
            if (f == null || e.BytesRecorded <= 0) return;
            float peak = 0;
            var b = e.Buffer;
            if (f.BitsPerSample == 32)      // in shared mode the mix format is 32-bit floating point
                for (int i = 0; i + 3 < e.BytesRecorded; i += 4) { float v = Math.Abs(BitConverter.ToSingle(b, i)); if (v > peak) peak = v; }
            else if (f.BitsPerSample == 16)
                for (int i = 0; i + 1 < e.BytesRecorded; i += 2) { float v = Math.Abs(BitConverter.ToInt16(b, i) / 32768f); if (v > peak) peak = v; }
            else if (f.BitsPerSample == 24)
                for (int i = 0; i + 2 < e.BytesRecorded; i += 3) { int s = (b[i] | b[i + 1] << 8 | (sbyte)b[i + 2] << 16); float v = Math.Abs(s / 8388608f); if (v > peak) peak = v; }
            if (peak > _micPeak) _micPeak = Math.Min(1, peak);
            if (peak > MicMaxPeak) MicMaxPeak = peak;
        }

        public void Dispose()
        {
            StopMicMeter();
            try { if (_mic != null) _mic.AudioEndpointVolume.OnVolumeNotification -= OnMicVolume; } catch { }
            _mic?.Dispose();
            try { _enum.UnregisterEndpointNotificationCallback(_notify); } catch { }
            try { if (_default != null) _default.AudioEndpointVolume.OnVolumeNotification -= OnVolume; } catch { }
            _default?.Dispose();
            _enum.Dispose();
        }

        sealed class NotificationClient : NAudio.CoreAudioApi.Interfaces.IMMNotificationClient
        {
            readonly AudioService _owner;
            public NotificationClient(AudioService owner) => _owner = owner;
            public void OnDeviceStateChanged(string deviceId, DeviceState newState) => _owner.DevicesChanged?.Invoke();
            public void OnDeviceAdded(string deviceId) => _owner.DevicesChanged?.Invoke();
            public void OnDeviceRemoved(string deviceId) => _owner.DevicesChanged?.Invoke();
            public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId) => _owner.DevicesChanged?.Invoke();
            public void OnPropertyValueChanged(string deviceId, PropertyKey key) { } // arrives very often, ignore
        }

        enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
        class CPolicyConfigClient { }

        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicyConfig
        {
            [PreserveSig] int GetMixFormat(IntPtr a, IntPtr b);
            [PreserveSig] int GetDeviceFormat(IntPtr a, int b, IntPtr c);
            [PreserveSig] int ResetDeviceFormat(IntPtr a);
            [PreserveSig] int SetDeviceFormat(IntPtr a, IntPtr b, IntPtr c);
            [PreserveSig] int GetProcessingPeriod(IntPtr a, int b, IntPtr c, IntPtr d);
            [PreserveSig] int SetProcessingPeriod(IntPtr a, IntPtr b);
            [PreserveSig] int GetShareMode(IntPtr a, IntPtr b);
            [PreserveSig] int SetShareMode(IntPtr a, IntPtr b);
            [PreserveSig] int GetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
            [PreserveSig] int SetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ERole role);
            [PreserveSig] int SetEndpointVisibility(IntPtr a, int b);
        }
    }
}
