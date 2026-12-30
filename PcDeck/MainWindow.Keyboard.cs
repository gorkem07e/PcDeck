using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using PcDeck.Controls;
using PcDeck.Services;

namespace PcDeck
{
    // Keyboard light: service, automatic switch-off and edit screen.
    public partial class MainWindow
    {
        readonly KeyboardLightService _kb = new();
        DispatcherTimer _kbIdleTimer;
        bool _kbAutoOff, _kbLocked;

        // Live parts of the edit screen
        KbPreview _kbBig;
        TextBlock _kbModeName, _kbStatus, _kbSpeedNote;
        ToggleButton _kbPower;
        FrameworkElement _kbNightStart, _kbNightEnd;
        readonly List<(Button b, int mode)> _kbModeButtons = new();
        readonly List<(Button b, int v)> _kbBriButtons = new(), _kbSpeedButtons = new(), _kbIdleButtons = new();

        Brush KbAccent => (Brush)FindResource("AccBright");

        void InitKeyboard()
        {
            _kb.ConnectionChanged += _ => Dispatcher.BeginInvoke(UpdateKbStatus);
            Task.Run(() => _kb.Refresh());
            Microsoft.Win32.SystemEvents.SessionSwitch += (_, e) => Dispatcher.BeginInvoke(() =>
            {
                if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) { _kbLocked = true; if (_settings.KbOffOnLock) KbAutoOff(true); }
                else if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock) { _kbLocked = false; if (_kbAutoOff) KbAutoOff(false); }
            });
            _kbIdleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _kbIdleTimer.Tick += (_, _) => KbIdleTick();
            _kbIdleTimer.Start();
        }

        bool? _kbWasNight;

        void KbIdleTick()
        {
            // Night mode: change the brightness when entering / leaving the time range
            bool night = KbNightNow();
            if (_kbWasNight != null && _kbWasNight != night && _settings.KbOn && !_kbAutoOff)
            {
                _kb.Apply(_settings.KbMode, KbEffectiveBrightness(), _settings.KbSpeed);
                UpdateKbSheet();
            }
            _kbWasNight = night;

            if (!_settings.KbOffOnIdle || _kbLocked) return;
            double idle = IdleSeconds();
            if (!_kbAutoOff && _settings.KbOn && idle >= _settings.KbIdleMinutes * 60) KbAutoOff(true);
            else if (_kbAutoOff && idle < 2) KbAutoOff(false);
        }

        bool KbNightNow()
        {
            if (!_settings.KbNight) return false;
            int now = DateTime.Now.Hour * 60 + DateTime.Now.Minute, s = _settings.KbNightStart, e = _settings.KbNightEnd;
            return s == e ? false : s < e ? now >= s && now < e : now >= s || now < e;
        }

        // Brightness to send to the keyboard: off / automatically off / night (at most "Low") / selected
        int KbEffectiveBrightness() =>
            !_settings.KbOn || _kbAutoOff ? 0 : KbNightNow() ? Math.Min(1, _settings.KbBrightness) : _settings.KbBrightness;

        // Automatic switch-off: turns the light off / back on without changing the setting.
        void KbAutoOff(bool off)
        {
            if (!_settings.KbOn) { _kbAutoOff = false; return; }
            _kbAutoOff = off;
            _kb.Apply(_settings.KbMode, KbEffectiveBrightness(), _settings.KbSpeed, force: true);
        }

        void KbApply(bool force = false)
        {
            _kbAutoOff = false;
            _kb.Apply(_settings.KbMode, KbEffectiveBrightness(), _settings.KbSpeed, force);
            _settings.Save();
            UpdateKbSheet();
        }

        public void KbTogglePower()
        {
            _settings.KbOn = !_settings.KbOn;
            KbApply(force: true);
        }

        string KbMenuHint() => !_settings.KbOn ? "Kapalı" : KeyboardLightService.ModeName(_settings.KbMode) + (KbNightNow() ? " · gece" : "");

        static double IdleSeconds()
        {
            var li = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
            if (!GetLastInputInfo(ref li)) return 0;
            return unchecked((uint)Environment.TickCount - li.dwTime) / 1000.0;
        }
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        // ---------- Edit screen ----------

        void OpenKeyboardSheet()
        {
            _kbModeButtons.Clear(); _kbBriButtons.Clear(); _kbSpeedButtons.Clear(); _kbIdleButtons.Clear();
            Task.Run(() => _kb.Refresh());

            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(808) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            root.ColumnDefinitions.Add(new ColumnDefinition());

            // Left: modes
            var left = new StackPanel();
            string lastGroup = null;
            WrapPanel wrap = null;
            foreach (var m in KeyboardLightService.Modes)
            {
                if (m.Group != lastGroup)
                {
                    left.Children.Add(SectionLabel(m.Group.ToUpper(new System.Globalization.CultureInfo("tr-TR")), lastGroup == null ? 0 : 8));
                    wrap = new WrapPanel { Margin = new Thickness(-5, -4, -5, 0) };
                    left.Children.Add(wrap);
                    lastGroup = m.Group;
                }
                wrap.Children.Add(KbModeCard(m.Id, m.Name));
            }
            root.Children.Add(left);

            // Right: preview and settings
            var right = new StackPanel();
            Grid.SetColumn(right, 2);
            root.Children.Add(right);

            _kbBig = new KbPreview { Height = 118, KeyRadius = 4 };
            right.Children.Add(new Border { CornerRadius = new CornerRadius(16), Background = (Brush)FindResource("Bg"), Padding = new Thickness(12), Child = _kbBig });

            var head = new Grid { Margin = new Thickness(2, 10, 0, 0) };
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _kbModeName = new TextBlock { FontSize = 22, FontWeight = FontWeights.SemiBold };
            _kbStatus = new TextBlock { Style = (Style)FindResource("Sub"), FontSize = 13.5, Margin = new Thickness(0, 2, 0, 0) };
            names.Children.Add(_kbModeName);
            names.Children.Add(_kbStatus);
            head.Children.Add(names);
            var pw = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            pw.Children.Add(new TextBlock { Text = "Işık", FontSize = 15, Foreground = (Brush)FindResource("Text2"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            _kbPower = new ToggleButton { Style = (Style)FindResource("Switch"), Background = KbAccent, IsChecked = _settings.KbOn, VerticalAlignment = VerticalAlignment.Center };
            _kbPower.Click += (_, _) => { _settings.KbOn = _kbPower.IsChecked == true; KbApply(); };
            pw.Children.Add(_kbPower);
            Grid.SetColumn(pw, 1);
            head.Children.Add(pw);
            right.Children.Add(head);

            right.Children.Add(SectionLabel("PARLAKLIK", 12));
            right.Children.Add(KbSegment(new[] { (1, "", "Düşük"), (2, "", "Orta"), (3, "", "Yüksek"), (4, "", "Tam") }, _kbBriButtons, v => { _settings.KbBrightness = v; _settings.KbOn = true; KbApply(); }, 48));

            var speedHead = new DockPanel();
            _kbSpeedNote = new TextBlock { Text = "Bu modda hız yok", Style = (Style)FindResource("Sub"), FontSize = 12.5, Margin = new Thickness(0, 14, 2, 0) };
            DockPanel.SetDock(_kbSpeedNote, Dock.Right);
            speedHead.Children.Add(_kbSpeedNote);
            speedHead.Children.Add(SectionLabel("HIZ", 14));
            right.Children.Add(speedHead);
            right.Children.Add(KbSegment(Enumerable.Range(1, 5).Select(i => (i, "", i.ToString())).ToArray(), _kbSpeedButtons, v => { _settings.KbSpeed = v; KbApply(); }, 44));

            right.Children.Add(SectionLabel("OTOMATİK", 16));
            right.Children.Add(KbSwitch("Ekran kilitlenince kapat", _settings.KbOffOnLock, v => { _settings.KbOffOnLock = v; _settings.Save(); }));
            right.Children.Add(KbSwitch("Boşta kalınca kapat", _settings.KbOffOnIdle, v => { _settings.KbOffOnIdle = v; _settings.Save(); UpdateKbSheet(); }));
            right.Children.Add(KbSegment(new[] { (1, "", "1 dk"), (5, "", "5 dk"), (10, "", "10 dk"), (30, "", "30 dk") }, _kbIdleButtons, v => { _settings.KbIdleMinutes = v; _settings.Save(); UpdateKbSheet(); }, 40));
            right.Children.Add(KbSwitch("Gece modu (parlaklık Düşük)", _settings.KbNight, v => { _settings.KbNight = v; _settings.Save(); _kbWasNight = null; if (_settings.KbOn) _kb.Apply(_settings.KbMode, KbEffectiveBrightness(), _settings.KbSpeed, force: true); UpdateKbSheet(); }, 10));
            var nightRow = new Grid();
            nightRow.ColumnDefinitions.Add(new ColumnDefinition());
            nightRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            nightRow.ColumnDefinitions.Add(new ColumnDefinition());
            nightRow.Children.Add(_kbNightStart = TimeStepper(() => _settings.KbNightStart, v => _settings.KbNightStart = v));
            var arrow = new TextBlock { Style = (Style)FindResource("Icon"), Text = "", FontSize = 13, Foreground = (Brush)FindResource("Text2"), HorizontalAlignment = HorizontalAlignment.Center };
            Grid.SetColumn(arrow, 1);
            nightRow.Children.Add(arrow);
            _kbNightEnd = TimeStepper(() => _settings.KbNightEnd, v => _settings.KbNightEnd = v);
            Grid.SetColumn(_kbNightEnd, 2);
            nightRow.Children.Add(_kbNightEnd);
            right.Children.Add(nightRow);

            var foot = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            foot.ColumnDefinitions.Add(new ColumnDefinition());
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            foot.Children.Add(new TextBlock
            {
                Text = "Klavyedeki Fn tuşlarıyla yaptığın değişiklikler buraya yansımaz. Buradan bir şey seçince klavye bu ayara geçer.",
                Style = (Style)FindResource("Sub"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0)
            });
            var resend = new Button { Style = (Style)FindResource("Key"), Height = 44, Padding = new Thickness(14, 0, 14, 0), ToolTip = "Paneldeki ayarı klavyeye yeniden gönder" };
            var rs = new StackPanel { Orientation = Orientation.Horizontal };
            rs.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = "", FontSize = 15 });
            rs.Children.Add(new TextBlock { Text = "Klavyeye uygula", FontSize = 14, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            resend.Content = rs;
            resend.Click += (_, _) => { _settings.KbOn = true; KbApply(force: true); };
            Grid.SetColumn(resend, 1);
            foot.Children.Add(resend);
            right.Children.Add(foot);

            OpenSheet("Klavye ışığı", "AJAZZ AK820 · beyaz ışık", "", KbAccent, root, 1260, 860,
                () => { _kbBig = null; _kbModeButtons.Clear(); }, "keyboard");
            UpdateKbSheet();
        }

        Button KbModeCard(int id, string name)
        {
            var sp = new StackPanel();
            sp.Children.Add(new KbPreview { Mode = id, Width = 128, Height = 46, Speed = 3, KeyRadius = 1.6 });
            sp.Children.Add(new TextBlock { Text = name, FontSize = 13.5, Margin = new Thickness(0, 9, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var b = new Button { Style = (Style)FindResource("Key"), Width = 150, Height = 104, Margin = new Thickness(5), Padding = new Thickness(8), Content = sp, BorderThickness = new Thickness(2), ToolTip = name };
            b.Click += (_, _) => { _settings.KbMode = id; _settings.KbOn = true; KbApply(); };
            _kbModeButtons.Add((b, id));
            return b;
        }

        UniformGrid KbSegment((int v, string glyph, string text)[] items, List<(Button, int)> store, Action<int> pick, double h)
        {
            var g = new UniformGrid { Rows = 1, Margin = new Thickness(-4, 0, -4, 0) };
            foreach (var it in items)
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                if (it.glyph != "") sp.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = it.glyph, FontSize = it.v <= 1 ? 12 : 16, Margin = new Thickness(0, 0, 7, 0) });
                sp.Children.Add(new TextBlock { Text = it.text, FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
                var b = new Button { Style = (Style)FindResource("Key"), Height = h, Margin = new Thickness(4, 0, 4, 0), Padding = new Thickness(4), Content = sp, BorderThickness = new Thickness(2) };
                int v = it.v;
                b.Click += (_, _) => pick(v);
                store.Add((b, v));
                g.Children.Add(b);
            }
            return g;
        }

        FrameworkElement KbSwitch(string title, bool value, Action<bool> set, double top = 0)
        {
            var g = new Grid { Margin = new Thickness(2, top, 0, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = title, FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
            var sw = new ToggleButton { Style = (Style)FindResource("Switch"), Background = KbAccent, IsChecked = value, VerticalAlignment = VerticalAlignment.Center };
            sw.Click += (_, _) => set(sw.IsChecked == true);
            Grid.SetColumn(sw, 1);
            g.Children.Add(sw);
            return g;
        }

        void UpdateKbSheet()
        {
            if (_sheetMode != "keyboard" || _kbBig == null) return;
            var s = _settings;
            _kbBig.Mode = s.KbMode; _kbBig.Level = s.KbOn ? s.KbBrightness : 0; _kbBig.Speed = s.KbSpeed; _kbBig.InvalidateVisual();
            _kbModeName.Text = s.KbOn ? KeyboardLightService.ModeName(s.KbMode) : "Işık kapalı";
            _kbPower.IsChecked = s.KbOn;
            foreach (var (b, m) in _kbModeButtons) b.BorderBrush = s.KbOn && m == s.KbMode ? KbAccent : Brushes.Transparent;
            foreach (var (b, v) in _kbBriButtons) Mark(b, s.KbOn && v == s.KbBrightness);
            bool hasSpeed = KeyboardLightService.HasSpeed(s.KbMode);
            foreach (var (b, v) in _kbSpeedButtons) { Mark(b, hasSpeed && v == s.KbSpeed); b.IsEnabled = hasSpeed; }
            _kbSpeedNote.Visibility = hasSpeed ? Visibility.Hidden : Visibility.Visible;
            foreach (var (b, v) in _kbIdleButtons) { Mark(b, v == s.KbIdleMinutes); b.IsEnabled = s.KbOffOnIdle; }
            _kbNightStart.IsEnabled = _kbNightEnd.IsEnabled = s.KbNight;
            if (s.KbOn && KbNightNow()) _kbModeName.Text += " · gece";
            _kbBig.Level = KbEffectiveBrightness();
            UpdateKbStatus();

            void Mark(Button b, bool on)
            {
                b.BorderBrush = on ? KbAccent : Brushes.Transparent;
                b.Foreground = on ? KbAccent : (Brush)FindResource("Text");
            }
        }

        // [‹] 23:00 [›] — 30-minute steps
        FrameworkElement TimeStepper(Func<int> get, Action<int> set)
        {
            var g = new Grid { Height = 40 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            var text = new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            void Show() { int m = get(); text.Text = $"{m / 60:00}:{m % 60:00}"; }
            Button Step(string glyph, int delta)
            {
                var b = new Button { Style = (Style)FindResource("Key"), Padding = new Thickness(0), Content = new TextBlock { Style = (Style)FindResource("Icon"), Text = glyph, FontSize = 12 } };
                b.Click += (_, _) => { set(((get() + delta) % 1440 + 1440) % 1440); _settings.Save(); Show(); _kbWasNight = KbNightNow() ? (bool?)false : true; KbIdleTick(); };
                return b;
            }
            var minus = Step("", -30); var plus = Step("", 30);
            Grid.SetColumn(text, 1); Grid.SetColumn(plus, 2);
            g.Children.Add(minus); g.Children.Add(text); g.Children.Add(plus);
            Show();
            return g;
        }

        void UpdateKbStatus()
        {
            if (_kbStatus == null || _sheetMode != "keyboard") return;
            _kbStatus.Text = _kb.Connected ? "● Klavye bağlı" : "Klavye bulunamadı – kablonun takılı olduğundan emin ol";
            _kbStatus.Foreground = _kb.Connected ? (Brush)FindResource("AccGpu") : (Brush)FindResource("AccTemp");
        }
    }
}
