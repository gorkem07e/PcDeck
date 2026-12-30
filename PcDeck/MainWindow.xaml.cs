using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PcDeck.Services;
using Windows.Devices.WiFi;

namespace PcDeck
{
    public partial class MainWindow : Window
    {
        static readonly CultureInfo Tr = new("tr-TR");

        readonly AppSettings _settings = AppSettings.Load();
        readonly HardwareService _hw = new();
        readonly FpsService _fps = new();
        readonly PingService _ping;
        readonly AudioService _audio = new();
        readonly MediaService _media = new();
        readonly BrightnessService _bright = new();
        readonly WirelessService _wireless = new();

        readonly DispatcherTimer _audioDebounce = new() { Interval = TimeSpan.FromMilliseconds(300) };
        readonly DispatcherTimer _slowTimer = new() { Interval = TimeSpan.FromSeconds(1) };
        int _tick;
        bool _suppressVol;
        string _audioSignature = "";
        string _coverKey;
        double _mediaDuration;
        bool _mediaBusy, _btBusy, _wifiBusy;
        WifiNetworkItem _pendingWifi;
        string _fpsSourceNote = "";

        public MainWindow()
        {
            InitializeComponent();
            _ping = new PingService(_settings.PingHost);
            Topmost = _settings.Topmost;
            InitMacroDrag();
            InitLayout();
            InitCdPlayer();
#if !SHARE
            InitKeyboard();
#endif
            InitGameMode();
            InitTray();
            InitNotes();
            InitWidgets();
            SourceInitialized += (_, _) => PlaceOnMonitor(PickMonitor());
            Loaded += OnLoaded;
            Closed += OnClosed;
            SizeChanged += (_, _) => UpdateRootSize();
            DpiChanged += (_, _) => UpdateRootSize();
            KeyDown += (_, e) =>
            {
                bool popup = Sheet.Visibility == Visibility.Visible || Picker.Visibility == Visibility.Visible || _overlayMode != null;
                if (e.Key == Key.F5) { RefreshAll(); e.Handled = true; }
                else if (e.Key == Key.Escape)
                {
                    if (SettingsMenu.Visibility == Visibility.Visible) CloseSettingsMenu();
                    else if (Sheet.Visibility == Visibility.Visible) CloseSheet();
                    else if (Picker.Visibility == Visibility.Visible) ClosePicker();
                    else if (_overlayMode != null) CloseOverlay();
                    else if (_editMode) SetEditMode(false);
                }
                else if (!popup && e.Key is Key.Right or Key.PageDown) SetPage(_page + 1);
                else if (!popup && e.Key is Key.Left or Key.PageUp) SetPage(_page - 1);
            };
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(() =>
            {
                PlaceOnMonitor(PickMonitor());
                DiscoverBrightness();
            });
        }

        // ---------- Window / monitor ----------

        MonitorInfo PickMonitor()
        {
            var mons = Native.GetMonitors();
            return mons.FirstOrDefault(m => m.DeviceName == _settings.MonitorDevice)
                   ?? mons.FirstOrDefault(m => !m.IsPrimary)
                   ?? mons.FirstOrDefault();
        }

        void MoveToNextMonitor()
        {
            var mons = Native.GetMonitors();
            if (mons.Count < 2) return;
            var cur = PickMonitor();
            int i = mons.FindIndex(m => m.DeviceName == cur?.DeviceName);
            var next = mons[(i + 1) % mons.Count];
            _settings.MonitorDevice = next.DeviceName;
            _settings.Save();
            PlaceOnMonitor(next);
        }

        void ToggleTopmost()
        {
            Topmost = !Topmost;
            _settings.Topmost = Topmost;
            _settings.Save();
        }

        void MinBtn_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        void CloseBtn_Click(object sender, RoutedEventArgs e) => ConfirmClose();

        // Prevent accidental closing: X asks for confirmation first. Focus rests on "Cancel"; Enter / Esc / clicking outside do not close the app.
        void ConfirmClose()
        {
            Button Make(string text, Brush bg, Brush fg, Action click)
            {
                var b = new Button
                {
                    Style = (Style)FindResource("Key"), Height = 52, Padding = new Thickness(0),
                    Content = new TextBlock { Text = text, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = fg, HorizontalAlignment = HorizontalAlignment.Center }
                };
                if (bg != null) b.Background = bg;
                b.Click += (_, _) => click();
                return b;
            }

            var cancel = Make("Vazgeç", null, (Brush)FindResource("Text"), CloseSheet);
            var close = Make("Kapat", (Brush)FindResource("AccTemp"), (Brush)FindResource("Bg"), Close);
            var row = new UniformGrid { Columns = 2, VerticalAlignment = VerticalAlignment.Bottom };
            cancel.Margin = new Thickness(0, 0, 6, 0);
            close.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(cancel);
            row.Children.Add(close);

            OpenSheet("PcDeck kapatılsın mı?", "Kapatmak istediğinize emin misiniz?", "\uE7E8", (Brush)FindResource("AccTemp"), row, 500, 200, mode: "close");
            cancel.Focus();
        }

        // ---------- Startup ----------

        async void OnLoaded(object sender, RoutedEventArgs e)
        {
            UpdateClock();
            _hw.Updated += s => Dispatcher.BeginInvoke(() => OnHardware(s));
            _fps.Updated += f => Dispatcher.BeginInvoke(() => OnFps(f));
            _ping.Updated += p => Dispatcher.BeginInvoke(() => OnPing(p));
            if (!Off.Contains("hw")) _hw.Start();
            if (!Off.Contains("fps")) _fps.Start();
            _net.Updated += (d, u) => Dispatcher.BeginInvoke(() => OnNetSpeed(d, u));
            if (!Off.Contains("ping")) { _ping.Start(); _net.Start(); }

            // Sound: no polling, updated by Windows notifications
            _audioDebounce.Tick += (_, _) =>
            {
                _audioDebounce.Stop();
                DbgRefresh++;
                _audio.RefreshDefault();
                RefreshAudioDevices(force: true);
                UpdateVolume();
                _audio.RefreshMic();
                UpdateMic();
                if (_sheetMode == "mic") BuildMicDevices();
                if (_sheetMode == "apps") RefreshAppRows();
            };
            if (!Off.Contains("audio"))
            {
                _audio.DevicesChanged += () => { DbgDev++; Dispatcher.BeginInvoke(() => { _audioDebounce.Stop(); _audioDebounce.Start(); }); };
                _audio.VolumeChanged += () => { DbgVol++; Dispatcher.BeginInvoke(UpdateVolume); };
                _audio.MicChanged += () => Dispatcher.BeginInvoke(UpdateMic);
            }
            _slowTimer.Tick += (_, _) => SlowTick();
            _slowTimer.Start();

            RefreshAudioDevices(force: true);
            UpdateVolume();
            UpdateMic();
            DiscoverBrightness();

            await _media.InitAsync();
            await UpdateMedia();
            if (Environment.GetEnvironmentVariable("PCDECK_CDSHOT") is string shot && shot.Length > 0)
            {
                if (_lastMedia?.HasSession == true && _lastMedia.Artist is string ar)
                {
                    var ge = await _genres.GetAsync(ar, _lastMedia.Title);
                    _genre = ge.Genre;
                    _lastMedia.Cover ??= await _genres.GetArtAsync(ge.Art);
                }
                DebugCdShots();
            }

            _wireless.RadiosChanged += () => Dispatcher.BeginInvoke(UpdateRadioSwitches);
            await _wireless.InitAsync();
            UpdateRadioSwitches();
            await UpdateWifiCurrent();
            await UpdateBt();
            UpdateStatus();
        }

        void OnClosed(object sender, EventArgs e)
        {
            _audioDebounce.Stop();
            _slowTimer.Stop();
            CloseSheet();
            CloseCdWindow();
            CloseNotesOnExit();
            CloseWidgetsOnExit();
            DisposeTray();
            _settings.Save();
            _fps.Dispose();
            _ping.Dispose();
            _speedTest?.Cancel();
            _net.Dispose();
            _hw.Dispose();
            _bright.Dispose();
            _audio.Dispose();
        }

        // For diagnosis: PCDECK_DISABLE=hw,fps,ping,media,audio,wifi,bt
        static int DbgDev, DbgVol, DbgRefresh;
        static readonly string Off =Environment.GetEnvironmentVariable("PCDECK_DISABLE") ?? "";

        async void SlowTick()
        {
            _tick++;
            UpdateClock();
            if (_tick % 2 == 0 && Environment.GetEnvironmentVariable("PCDECK_DEBUG") is string dbg && dbg.Length > 0)
                System.IO.File.AppendAllText(dbg, $"{_tick}s dev={DbgDev} vol={DbgVol} refresh={DbgRefresh} gc0={GC.CollectionCount(0)} heap={GC.GetTotalMemory(false) / 1048576}MB micbuf={_audio.MicBuffers} micmax={_audio.MicMaxPeak:0.0000}\n");
            if (!Off.Contains("media")) await UpdateMedia();
            if (_tick % 120 == 0 && !Off.Contains("audio")) { _audio.RefreshDefault(); RefreshAudioDevices(); UpdateVolume(); } // fallback (names are cached, so it is cheap)
            if (_tick % 5 == 0 && !Off.Contains("wifi")) { UpdateRadioSwitches(); await UpdateWifiCurrent(); }
            if (_tick % 6 == 0 && !Off.Contains("bt")) await UpdateBt();
        }

        void UpdateClock()
        {
            var now = DateTime.Now;
            ClockText.Text = now.ToString("HH:mm", Tr);
            DateText.Text = now.ToString("d MMMM dddd", Tr);
        }

        void UpdateStatus()
        {
            var parts = new List<string>();
            parts.Add(App.IsAdmin ? "Yönetici modu" : "Kısıtlı mod (FPS ve CPU sıcaklığı için yönetici izni gerekli)");
            if (!string.IsNullOrEmpty(_fpsSourceNote)) parts.Add("FPS: " + _fpsSourceNote);
            StatusText.Text = string.Join("  ·  ", parts);
        }

        // ---------- Monitoring ----------

        void OnHardware(HwSnapshot s)
        {
            CpuValue.Text = s.CpuLoad.HasValue ? s.CpuLoad.Value.ToString("0") : "—";
            CpuSpark.Push(s.CpuLoad ?? 0);
            var cpuParts = new List<string>();
            if (s.CpuClockGhz.HasValue) cpuParts.Add(s.CpuClockGhz.Value.ToString("0.0", Tr) + " GHz");
            if (s.CpuPower > 0) cpuParts.Add(s.CpuPower.Value.ToString("0") + " W");
            if (cpuParts.Count == 0 && s.CpuName != null) cpuParts.Add(s.CpuName);
            CpuSub.Text = string.Join(" · ", cpuParts);

            GpuValue.Text = s.GpuLoad.HasValue ? s.GpuLoad.Value.ToString("0") : "—";
            GpuSpark.Push(s.GpuLoad ?? 0);
            var gpuParts = new List<string>();
            if (s.GpuMemUsedMb.HasValue && s.GpuMemTotalMb.HasValue && s.GpuMemTotalMb > 0)
                gpuParts.Add($"VRAM {(s.GpuMemUsedMb.Value / 1024).ToString("0.0", Tr)}/{(s.GpuMemTotalMb.Value / 1024).ToString("0", Tr)} GB");
            if (s.GpuPower.HasValue && s.GpuPower > 0) gpuParts.Add(s.GpuPower.Value.ToString("0") + " W");
            if (gpuParts.Count == 0 && s.GpuName != null) gpuParts.Add(s.GpuName);
            GpuSub.Text = string.Join(" · ", gpuParts);

            RamValue.Text = s.RamTotalGb > 0 ? s.RamPercent.ToString("0") : "—";
            RamSpark.Push(s.RamPercent);
            RamSub.Text = $"{s.RamUsedGb.ToString("0.0", Tr)} / {s.RamTotalGb.ToString("0.0", Tr)} GB";

            SetTemp(CpuTempValue, CpuTempBar, s.CpuTemp);
            SetTemp(GpuTempValue, GpuTempBar, s.GpuTemp);
            SetFan(CpuFanText, s.CpuFanRpm);
            SetFan(GpuFanText, s.GpuFanRpm);
            CpuTempValue.ToolTip = s.CpuTempFromAcpi ? "ACPI termal bölge (yaklaşık). Hassas değer için PawnIO sürücüsünü kurun." : null;
        }

        static readonly SolidColorBrush Green = Frozen("#34D399"), Amber = Frozen("#FBBF24"), Red = Frozen("#F87171"), White = Frozen("#F2F4F8");
        static SolidColorBrush Frozen(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFrom(hex); b.Freeze(); return b; }

        static void SetTemp(TextBlock t, ProgressBar bar, float? v)
        {
            if (v is null or <= 0) { t.Text = "—"; t.Foreground = White; bar.Value = 0; return; }
            t.Text = v.Value.ToString("0");
            var brush = v < 65 ? Green : v < 82 ? Amber : Red;
            t.Foreground = brush;
            bar.Foreground = brush;
            bar.Value = Math.Clamp(v.Value, 0, 100);
        }

        // If the fan speed cannot be read, the row is not shown at all
        static void SetFan(TextBlock t, int? rpm)
        {
            t.Visibility = rpm.HasValue ? Visibility.Visible : Visibility.Collapsed;
            if (rpm.HasValue) t.Text = rpm == 0 ? "Fan duruyor" : $"Fan {rpm.Value.ToString("N0", Tr)} rpm";
        }

        void OnFps(FpsInfo f)
        {
            FpsValue.Text = f.Fps.HasValue ? f.Fps.Value.ToString("0") : "—";
            FpsSpark.Push(f.Fps ?? 0);
            string proc = string.IsNullOrEmpty(f.ProcessName) ? "Ön plandaki uygulama" : f.ProcessName;
            if (f.Source == null) FpsSub.Text = "Yönetici izni veya RTSS gerekli";
            else FpsSub.Text = f.Fps.HasValue ? proc : "Oyun bekleniyor";
            string note = f.Source ?? "";
            if (note != _fpsSourceNote) { _fpsSourceNote = note; UpdateStatus(); }
        }

        void OnPing(PingInfo p)
        {
            PingValue.Text = p.Ms.HasValue ? p.Ms.Value.ToString() : "—";
            PingValue.Foreground = p.Ms is null ? Red : p.Ms < 60 ? White : p.Ms < 120 ? Amber : Red;
            PingSpark.Push(p.Ms ?? 0);
            _pingNote = $"jitter {p.Jitter:0} ms · kayıp %{p.LossPercent:0}";
            if (!SpeedBusy) SetPingSub(null);
        }

        // ---------- Sound ----------

        void UpdateVolume()
        {
            if (VolSlider.IsMouseCaptureWithin) return;
            float v = _audio.Volume;
            bool muted = _audio.Muted;
            _suppressVol = true;
            VolSlider.Value = Math.Round(v * 100);
            _suppressVol = false;
            VolValue.Text = Math.Round(v * 100).ToString("0");
            UpdateMuteVisual(muted);
        }

        void UpdateMuteVisual(bool muted)
        {
            MuteIcon.Text = muted ? "" : "";
            MuteBtn.Background = muted ? (Brush)FindResource("AccTemp") : (Brush)FindResource("KeyBg");
            MuteIcon.Foreground = muted ? (Brush)FindResource("Bg") : (Brush)FindResource("Text");
            VolValue.Foreground = muted ? (Brush)FindResource("Text3") : (Brush)FindResource("Text");
        }

        void VolSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressVol || !IsLoaded) return;
            _audio.Volume = (float)(e.NewValue / 100.0);
            VolValue.Text = e.NewValue.ToString("0");
            if (_audio.Muted && e.NewValue > 0) { _audio.Muted = false; UpdateMuteVisual(false); }
        }

        void Mute_Click(object sender, RoutedEventArgs e) { _audio.Muted = !_audio.Muted; UpdateMuteVisual(_audio.Muted); }
        void VolUp_Click(object sender, RoutedEventArgs e) => VolSlider.Value = Math.Min(100, VolSlider.Value + 5);
        void VolDown_Click(object sender, RoutedEventArgs e) => VolSlider.Value = Math.Max(0, VolSlider.Value - 5);

        void Slider_Wheel(object sender, MouseWheelEventArgs e)
        {
            if (sender is Slider s) { s.Value = Math.Clamp(s.Value + (e.Delta > 0 ? 2 : -2), s.Minimum, s.Maximum); e.Handled = true; }
        }

        void RefreshAudioDevices(bool force = false)
        {
            var list = _audio.GetOutputDevices();
            string sig = string.Join("|", list.Select(d => d.Id + d.IsDefault));
            if (!force && sig == _audioSignature) return;
            _audioSignature = sig;
            AudioDevices.ItemsSource = list;
        }

        void AudioDevice_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is AudioDeviceItem d)
            {
                _audio.SetDefault(d.Id);
                _audio.RefreshDefault();
                RefreshAudioDevices(force: true);
                UpdateVolume();
            }
        }

        // ---------- Media ----------

        async Task UpdateMedia()
        {
            if (_mediaBusy) return;
            _mediaBusy = true;
            try
            {
                var m = await _media.ReadAsync();
                OnMediaInfo(m);
                if (!m.HasSession)
                {
                    MediaTitle.Text = "Çalan bir şey yok";
                    MediaArtist.Text = "Spotify, YouTube veya başka bir oynatıcı başlatın";
                    MediaApp.Text = "MEDYA";
                    SetCover(null, null);
                    MediaProgress.Value = 0; MediaPos.Text = MediaDur.Text = "";
                    PlayIcon.Text = "";
                    _mediaDuration = 0;
                    return;
                }
                MediaApp.Text = string.IsNullOrEmpty(m.AppName) ? "MEDYA" : m.AppName.ToUpperInvariant();
                MediaTitle.Text = string.IsNullOrEmpty(m.Title) ? "Bilinmeyen" : m.Title;
                MediaArtist.Text = m.Artist ?? "";
                PlayIcon.Text = m.IsPlaying ? "" : "";
                _mediaDuration = m.DurationSec;
                if (m.DurationSec > 0)
                {
                    MediaProgress.Value = m.PositionSec / m.DurationSec * 100;
                    MediaPos.Text = Fmt(m.PositionSec);
                    MediaDur.Text = Fmt(m.DurationSec);
                }
                else { MediaProgress.Value = 0; MediaPos.Text = MediaDur.Text = ""; }
                SetCover(m.CoverKey, m.Cover);
            }
            finally { _mediaBusy = false; }
        }

        void SetCover(string key, System.Windows.Media.Imaging.BitmapImage img)
        {
            if (key == _coverKey && (img != null) == (CoverImage.Background != null)) return;
            _coverKey = key;
            CoverImage.Background = img == null ? null : new ImageBrush(img) { Stretch = Stretch.UniformToFill };
            CoverPlaceholder.Visibility = img == null && _settings.MediaStyle != "cd" ? Visibility.Visible : Visibility.Collapsed;
        }

        static string Fmt(double sec)
        {
            var t = TimeSpan.FromSeconds(sec);
            return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
        }

        async void PlayPause_Click(object sender, RoutedEventArgs e) { await _media.PlayPause(); await Task.Delay(250); await UpdateMedia(); }
        async void Next_Click(object sender, RoutedEventArgs e) { await _media.Next(); await Task.Delay(400); await UpdateMedia(); }
        async void Prev_Click(object sender, RoutedEventArgs e) { await _media.Previous(); await Task.Delay(400); await UpdateMedia(); }

        async void MediaProgress_Click(object sender, MouseButtonEventArgs e)
        {
            if (_mediaDuration <= 0) return;
            double frac = Math.Clamp(e.GetPosition(MediaProgress).X / MediaProgress.ActualWidth, 0, 1);
            await _media.Seek(frac * _mediaDuration);
            await Task.Delay(300);
            await UpdateMedia();
        }

        // ---------- Brightness ----------

        async void DiscoverBrightness()
        {
            BrightnessList.ItemsSource = null;
            BrightnessEmpty.Text = "Ekranlar aranıyor…";
            BrightnessEmpty.Visibility = Visibility.Visible;
            await Task.Run(_bright.Discover);
            BrightnessList.ItemsSource = _bright.Targets.ToList();
            if (_bright.Targets.Count == 0)
                BrightnessEmpty.Text = "Parlaklığı ayarlanabilen ekran bulunamadı. Harici monitörlerde, monitörün menüsünden DDC/CI'ı açın.";
            else BrightnessEmpty.Visibility = Visibility.Collapsed;
        }

        void Brightness_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded) return;
            if ((sender as FrameworkElement)?.Tag is BrightnessTarget t && (int)Math.Round(e.NewValue) != t.Value)
                _bright.Set(t, (int)Math.Round(e.NewValue));
        }

        // ---------- Bring the window to the front (on a second launch) ----------

        public void BringToFront()
        {
            _autoShown = false;
            if (WindowState == WindowState.Minimized) WindowState = IsFullMode ? WindowState.Maximized : WindowState.Normal;
            Show();
            Activate();
            bool t = Topmost;
            Topmost = true;
            Topmost = t;
            Focus();
        }

        void TaskManager_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true }); } catch { }
        }

        // ---------- Detail panel (Wi-Fi / Bluetooth) ----------

        string _overlayMode; // "wifi", "bt" or null
        DateTime _statusHoldUntil;

        /// <summary>Hides the middle of a network name: "ORNEK-AG-5G" -> "ORN***-5G"</summary>
        static string Mask(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            if (s.Length <= 2) return "***";
            if (s.Length <= 6) return s[0] + "***" + s[^1];
            return s[..3] + "***" + s[^3..];
        }

        static bool IsInside(object source, DependencyObject parent)
        {
            var d = source as DependencyObject;
            while (d != null)
            {
                if (d == parent) return true;
                d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        void SetOvStatus(string text, double holdSeconds = 0)
        {
            OvStatus.Text = text;
            _statusHoldUntil = DateTime.Now.AddSeconds(holdSeconds);
        }

        bool StatusHeld => DateTime.Now < _statusHoldUntil;

        void OpenOverlay(string mode)
        {
            _overlayMode = mode;
            bool wifi = mode == "wifi";
            OvIcon.Text = wifi ? "" : "";
            OvIcon.Foreground = (Brush)FindResource(wifi ? "AccWifi" : "AccBt");
            OvTitle.Text = wifi ? "Wi-Fi" : "Bluetooth";
            OvRefresh.Visibility = wifi ? Visibility.Visible : Visibility.Collapsed;
            OvList.ItemTemplate = (DataTemplate)FindResource(wifi ? "WifiTemplate" : "BtTemplate");
            OvList.ItemsSource = null;
            OvName.Text = "";
            OvEmpty.Text = "";
            OvDisconnect.Visibility = Visibility.Collapsed;
            WifiPwPanel.Visibility = Visibility.Collapsed;
            SetOvStatus(wifi ? "Ağlar taranıyor…" : "");
            Overlay.Visibility = Visibility.Visible;
            EnsurePanelForPopup();
        }

        void CloseOverlay()
        {
            _overlayMode = null;
            Overlay.Visibility = Visibility.Collapsed;
            OvList.ItemsSource = null;
            WifiPw.Password = "";
            _pendingWifi = null;
            HidePanelAfterPopup();
        }

        void OverlayBackdrop_Click(object sender, MouseButtonEventArgs e) => CloseOverlay();
        void OverlayClose_Click(object sender, RoutedEventArgs e) => CloseOverlay();

        async void OvRefresh_Click(object sender, RoutedEventArgs e)
        {
            if (_overlayMode == "wifi") { await ScanWifi(); await UpdateWifiCurrent(); }
        }

        void BtSettings_Click(object sender, RoutedEventArgs e)
        {
            string uri = _overlayMode == "wifi" ? "ms-settings:network-wifi" : "ms-settings:bluetooth";
            try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); } catch { }
        }

        // ---------- Wi-Fi ----------

        void UpdateRadioSwitches()
        {
            var w = _wireless.WifiOn;
            WifiSwitch.IsEnabled = w.HasValue;
            WifiSwitch.IsChecked = w == true;
            var b = _wireless.BtOn;
            BtSwitch.IsEnabled = b.HasValue;
            BtSwitch.IsChecked = b == true;
        }

        static string BarsGlyph(int bars) => bars switch
        {
            >= 4 => "",
            3 => "",
            2 => "",
            1 => "",
            _ => ""
        };

        async void WifiTile_Click(object sender, MouseButtonEventArgs e)
        {
            if (IsInside(e.OriginalSource, WifiSwitch)) return;
            OpenOverlay("wifi");
            await UpdateWifiCurrent();
            await ScanWifi();
        }

        async Task UpdateWifiCurrent()
        {
            var (ssid, bars) = await _wireless.GetCurrentWifiAsync();
            string ovName, ovStatus;
            bool connected = false;
            if (_wireless.WifiOn == false)
            {
                WifiTileName.Text = "Kapalı";
                WifiTileStatus.Text = "";
                WifiTileBars.Text = "";
                ovName = "Wi-Fi kapalı"; ovStatus = "";
            }
            else if (ssid != null)
            {
                connected = true;
                WifiTileName.Text = Mask(ssid); // the name is hidden in the summary view
                WifiTileStatus.Text = $"Bağlı · sinyal {bars}/5";
                WifiTileBars.Text = BarsGlyph(bars);
                ovName = ssid; ovStatus = $"Bağlı · sinyal {bars}/5";
            }
            else
            {
                WifiTileName.Text = "Bağlı değil";
                WifiTileStatus.Text = _wireless.WifiAccess ? "" : "Konum izni gerekli";
                WifiTileBars.Text = "";
                ovName = "Bağlı değil";
                ovStatus = _wireless.WifiAccess ? "Bağlanmak için bir ağ seçin" : "Wi-Fi erişimi yok (Ayarlar > Gizlilik > Konum'u kontrol edin)";
            }

            if (_overlayMode == "wifi")
            {
                OvName.Text = ovName;
                OvDisconnect.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
                if (!StatusHeld && !_wifiBusy) SetOvStatus(ovStatus);
            }
        }

        async Task ScanWifi()
        {
            if (_wifiBusy) return;
            if (_wireless.WifiOn == false)
            {
                if (_overlayMode == "wifi") { OvList.ItemsSource = null; OvEmpty.Text = "Wi-Fi kapalı"; }
                return;
            }
            _wifiBusy = true;
            OvRefreshIcon.Opacity = 0.4;
            try
            {
                var list = await _wireless.ScanAsync();
                if (_overlayMode == "wifi")
                {
                    OvList.ItemsSource = list;
                    OvEmpty.Text = list.Count > 0 ? "" : _wireless.WifiAccess ? "Ağ bulunamadı" : "Wi-Fi erişimi yok (Ayarlar > Gizlilik > Konum)";
                }
            }
            finally { _wifiBusy = false; OvRefreshIcon.Opacity = 1; }
        }

        async void WifiSwitch_Click(object sender, RoutedEventArgs e)
        {
            bool on = WifiSwitch.IsChecked == true;
            if (!await _wireless.SetWifiAsync(on)) WifiTileStatus.Text = "Değiştirilemedi";
            await Task.Delay(1500);
            UpdateRadioSwitches();
            await UpdateWifiCurrent();
        }

        void WifiDisconnect_Click(object sender, RoutedEventArgs e)
        {
            _wireless.DisconnectWifi();
            SetOvStatus("Bağlantı kesiliyor…", 2);
            _ = Task.Delay(1500).ContinueWith(_ => Dispatcher.BeginInvoke(async () => { await UpdateWifiCurrent(); await ScanWifi(); }));
        }

        async void WifiNetwork_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not WifiNetworkItem n || n.IsConnected) return;
            if (_wifiConnecting) return;
            _wifiConnecting = true;
            try
            {
                SetOvStatus($"{n.Ssid} ağına bağlanılıyor…", 30);
                var r = await _wireless.ConnectAsync(n);
                await HandleWifiResult(n, r);
            }
            finally { _wifiConnecting = false; }
        }

        bool _wifiConnecting;

        async Task HandleWifiResult(WifiNetworkItem n, WifiConnectResult r)
        {
            switch (r)
            {
                case WifiConnectResult.Success:
                    SetOvStatus($"{n.Ssid} ağına bağlanıldı", 3);
                    await UpdateWifiCurrent();
                    await ScanWifi();
                    break;
                case WifiConnectResult.NeedPassword:
                case WifiConnectResult.BadPassword:
                    _pendingWifi = n;
                    WifiPwTitle.Text = r == WifiConnectResult.BadPassword ? $"Şifre hatalı, \"{n.Ssid}\" için tekrar dene" : $"\"{n.Ssid}\" için şifre";
                    WifiPw.Password = "";
                    WifiPwPanel.Visibility = Visibility.Visible;
                    WifiPw.Focus();
                    SetOvStatus("");
                    await UpdateWifiCurrent();
                    break;
                case WifiConnectResult.Unsupported:
                    SetOvStatus("Bu ağ türü için Windows ayarları açılıyor…", 4);
                    try { Process.Start(new ProcessStartInfo("ms-settings:network-wifi") { UseShellExecute = true }); } catch { }
                    break;
                default:
                    SetOvStatus($"{n.Ssid} ağına bağlanılamadı (ağ yanıt vermedi)", 5);
                    await UpdateWifiCurrent();
                    await ScanWifi();
                    break;
            }
        }

        async void WifiPwOk_Click(object sender, RoutedEventArgs e)
        {
            if (_pendingWifi == null || _wifiConnecting || WifiPw.Password.Length == 0) return;
            var n = _pendingWifi;
            string pw = WifiPw.Password;
            WifiPwPanel.Visibility = Visibility.Collapsed;
            WifiPw.Password = "";
            _pendingWifi = null;
            _wifiConnecting = true;
            try
            {
                SetOvStatus($"{n.Ssid} ağına bağlanılıyor…", 30);
                var r = await _wireless.ConnectAsync(n, pw);
                await HandleWifiResult(n, r);
            }
            finally { _wifiConnecting = false; }
        }

        void WifiPwCancel_Click(object sender, RoutedEventArgs e)
        {
            WifiPwPanel.Visibility = Visibility.Collapsed;
            WifiPw.Password = "";
            _pendingWifi = null;
        }

        void WifiPw_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) WifiPwOk_Click(sender, e);
            else if (e.Key == Key.Escape) { WifiPwCancel_Click(sender, e); e.Handled = true; }
        }

        // ---------- Bluetooth ----------

        async void BtTile_Click(object sender, MouseButtonEventArgs e)
        {
            if (IsInside(e.OriginalSource, BtSwitch)) return;
            OpenOverlay("bt");
            await UpdateBt();
        }

        async Task UpdateBt()
        {
            if (_btBusy) return;
            _btBusy = true;
            try
            {
                if (_wireless.BtOn == false)
                {
                    BtTileCount.Text = "—";
                    BtTileName.Text = "Kapalı";
                    if (_overlayMode == "bt")
                    {
                        OvList.ItemsSource = null;
                        OvName.Text = "Bluetooth kapalı";
                        OvEmpty.Text = "";
                        if (!StatusHeld) SetOvStatus("");
                    }
                    return;
                }
                var list = await _wireless.GetBtDevicesAsync();
                var connected = list.Where(d => d.Connected).ToList();
                BtTileCount.Text = connected.Count.ToString();
                BtTileName.Text = connected.Count == 0
                    ? $"{list.Count} eşleşmiş cihaz"
                    : Mask(connected[0].Name) + (connected.Count > 1 ? $"  +{connected.Count - 1}" : ""); // the name is hidden in the summary view

                if (_overlayMode == "bt")
                {
                    OvList.ItemsSource = list;
                    OvName.Text = $"{connected.Count} cihaz bağlı";
                    OvEmpty.Text = list.Count == 0 ? "Eşleşmiş cihaz yok" : "";
                    if (!StatusHeld) SetOvStatus("Kulaklık ve hoparlörlere dokunarak bağlayın veya ayırın · fare ve kumandalar açılınca kendileri bağlanır");
                }
            }
            finally { _btBusy = false; }
        }

        async void BtSwitch_Click(object sender, RoutedEventArgs e)
        {
            bool on = BtSwitch.IsChecked == true;
            if (!await _wireless.SetBtAsync(on)) BtTileName.Text = "Değiştirilemedi";
            await Task.Delay(1500);
            UpdateRadioSwitches();
            await UpdateBt();
        }

        async void BtDevice_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not BtDeviceItem d) return;
            if (d.SelfConnects)
            {
                // Mouse / controller: Windows has no command to connect these either; the device connects by itself when turned on
                SetOvStatus(d.Connected ? $"{d.Name} bağlı · ayırmak için cihazı kapatın"
                                        : $"{d.Name}: cihazı açın veya bir tuşuna basın, kendisi bağlanır", 7);
                return;
            }
            if (!d.CanToggle) { SetOvStatus($"{d.Name} için Windows Bluetooth ayarları açılıyor…", 4); BtSettings_Click(sender, e); return; }
            string id = d.AudioEndpointId;
            bool connect = !d.Connected;
            SetOvStatus(connect ? $"{d.Name} bağlanıyor…" : $"{d.Name} ayrılıyor…", 6);
            await Task.Run(() => connect ? BtAudio.Connect(id) : BtAudio.Disconnect(id));
            for (int i = 0; i < 4; i++) { await Task.Delay(1500); await UpdateBt(); }
        }
    }
}
