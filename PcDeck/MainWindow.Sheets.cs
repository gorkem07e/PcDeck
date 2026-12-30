using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PcDeck.Services;

namespace PcDeck
{
    // Ortak açılır pencere (sheet) + uygulama ses seviyeleri + mikrofon.
    public partial class MainWindow
    {
        // ---------- Ortak pencere ----------

        string _sheetMode;
        Action _sheetClosed;
        DispatcherTimer _meterTimer, _appRefreshTimer;

        void OpenSheet(string title, string sub, string glyph, Brush accent, UIElement body, double width, double height, Action onClose = null, string mode = null)
        {
            CloseSheet();
            SheetTitle.Text = title;
            SheetSub.Text = sub ?? "";
            SheetSub.Visibility = string.IsNullOrEmpty(sub) ? Visibility.Collapsed : Visibility.Visible;
            SheetIcon.Text = glyph;
            SheetIcon.Foreground = accent;
            SheetBox.Width = width;
            SheetBox.Height = height;
            SheetBody.Child = body;
            _sheetClosed = onClose;
            _sheetMode = mode;
            Sheet.Visibility = Visibility.Visible;
            EnsurePanelForPopup();
        }

        void CloseSheet()
        {
            var a = _sheetClosed;
            _sheetClosed = null;
            _sheetMode = null;
            a?.Invoke();
            Sheet.Visibility = Visibility.Collapsed;
            SheetBody.Child = null;
            HidePanelAfterPopup();
        }

        void SheetBackdrop_Click(object sender, MouseButtonEventArgs e) => CloseSheet();
        void SheetClose_Click(object sender, RoutedEventArgs e) => CloseSheet();

        void EnsureMeterTimers()
        {
            if (_meterTimer != null) return;
            _meterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            _meterTimer.Tick += (_, _) =>
            {
                if (_sheetMode == "apps") UpdateAppMeters();
                else if (_sheetMode == "mic") UpdateMicMeter();
                else _meterTimer.Stop();
            };
            _appRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            _appRefreshTimer.Tick += (_, _) => { if (_sheetMode == "apps") RefreshAppRows(); else _appRefreshTimer.Stop(); };
        }

        TextBlock SectionLabel(string text, double top = 0) => new()
        {
            Text = text, Style = (Style)FindResource("TileLabel"), Margin = new Thickness(0, top, 0, 10)
        };

        // ---------- Uygulama ses seviyeleri ----------

        sealed class AppRow
        {
            public AppAudioGroup G;
            public Grid Root;
            public Slider Slider;
            public ScaleTransform Fill;
            public TextBlock Value, MuteIcon;
            public Button Mute;
            public DateTime LastHeard = DateTime.MinValue;
            public double Shown;
            public bool Suppress;
        }

        readonly Dictionary<string, AppRow> _appRows = new();
        StackPanel _appList;
        TextBlock _appEmpty;

        void AppVolume_Click(object sender, RoutedEventArgs e) => OpenAppVolumeSheet();

        void OpenAppVolumeSheet()
        {
            EnsureMeterTimers();
            _appList = new StackPanel();
            _appEmpty = new TextBlock
            {
                Text = "Şu anda ses oturumu açan bir uygulama yok.",
                Style = (Style)FindResource("Sub"), FontSize = 15, Visibility = Visibility.Collapsed
            };
            var body = new Grid();
            body.Children.Add(new ScrollViewer { Content = _appList });
            body.Children.Add(_appEmpty);
            string dev = _audio.GetOutputDevices().FirstOrDefault(d => d.IsDefault)?.Name;
            OpenSheet("Uygulama sesleri", dev == null ? "" : "Çıkış: " + dev + "  ·  ses çıkaranlar en üstte",
                "", (Brush)FindResource("AccVol"), body, 860, 680, CloseAppVolume, "apps");
            RefreshAppRows();
            _meterTimer.Start();
            _appRefreshTimer.Start();
        }

        void CloseAppVolume()
        {
            foreach (var r in _appRows.Values) r.G.Dispose();
            _appRows.Clear();
            _appList = null;
        }

        void RefreshAppRows()
        {
            if (_appList == null) return;
            var groups = _audio.GetAppSessions();
            var seen = new HashSet<string>();
            foreach (var g in groups)
            {
                seen.Add(g.Key);
                if (_appRows.TryGetValue(g.Key, out var row)) { row.G.Dispose(); row.G = g; }
                else { row = CreateAppRow(g); _appRows[g.Key] = row; }
                if (!row.Slider.IsMouseCaptureWithin)
                {
                    row.Suppress = true;
                    row.Slider.Value = Math.Round(g.Volume * 100);
                    row.Suppress = false;
                    row.Value.Text = row.Slider.Value.ToString("0");
                }
                UpdateAppMute(row);
            }
            foreach (var key in _appRows.Keys.Where(k => !seen.Contains(k)).ToList())
            {
                _appRows[key].G.Dispose();
                _appList.Children.Remove(_appRows[key].Root);
                _appRows.Remove(key);
            }
            SortAppRows();
            _appEmpty.Visibility = _appRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void SortAppRows()
        {
            if (_appList == null || _appRows.Values.Any(r => r.Slider.IsMouseCaptureWithin)) return;
            var now = DateTime.Now;
            var order = _appRows.Values
                .OrderBy(r => (now - r.LastHeard).TotalSeconds < 3 ? 0 : r.G.AnyActive ? 1 : 2)
                .ThenBy(r => r.G.IsSystem ? 1 : 0)
                .ThenBy(r => r.G.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(r => r.Root).ToList();
            bool same = order.Count == _appList.Children.Count && order.Select((x, i) => _appList.Children[i] == x).All(b => b);
            if (same) return;
            _appList.Children.Clear();
            foreach (var r in order) _appList.Children.Add(r);
        }

        AppRow CreateAppRow(AppAudioGroup g)
        {
            var row = new AppRow { G = g };
            var grid = new Grid { Height = 74, Margin = new Thickness(0, 0, 0, 6) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });

            // Simge
            if (g.ExePath != null)
            {
                var img = new Image { Width = 36, Height = 36, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                _ = LoadIconAsync(img, g.ExePath);
                grid.Children.Add(img);
            }
            else grid.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = "", FontSize = 26, Foreground = (Brush)FindResource("Text2") });

            // Ad + canlı seviye
            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            mid.Children.Add(new TextBlock { Text = g.Name, FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            var track = new Grid { Height = 6, Margin = new Thickness(0, 9, 0, 0) };
            track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = (Brush)FindResource("Track") });
            row.Fill = new ScaleTransform(0, 1);
            track.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(3), Background = (Brush)FindResource("AccGpu"),
                RenderTransform = row.Fill, RenderTransformOrigin = new Point(0, 0.5)
            });
            mid.Children.Add(track);
            Grid.SetColumn(mid, 1);
            grid.Children.Add(mid);

            // Seviye
            row.Slider = new Slider { Style = (Style)FindResource("BigSlider"), Height = 40, VerticalAlignment = VerticalAlignment.Center };
            row.Slider.ValueChanged += (_, e) =>
            {
                row.Value.Text = e.NewValue.ToString("0");
                if (row.Suppress) return;
                row.G.Volume = (float)(e.NewValue / 100);
                if (row.G.Muted && e.NewValue > 0) { row.G.Muted = false; UpdateAppMute(row); }
            };
            row.Slider.PreviewMouseWheel += Slider_Wheel;
            Grid.SetColumn(row.Slider, 2);
            grid.Children.Add(row.Slider);

            row.Value = new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            Grid.SetColumn(row.Value, 3);
            grid.Children.Add(row.Value);

            row.MuteIcon = new TextBlock { Style = (Style)FindResource("Icon"), Text = "", FontSize = 16 };
            row.Mute = new Button { Style = (Style)FindResource("Key"), Height = 42, Padding = new Thickness(0), Content = row.MuteIcon, ToolTip = "Sessize al" };
            row.Mute.Click += (_, _) => { row.G.Muted = !row.G.Muted; UpdateAppMute(row); };
            Grid.SetColumn(row.Mute, 4);
            grid.Children.Add(row.Mute);

            row.Root = grid;
            return row;
        }

        void UpdateAppMute(AppRow row)
        {
            bool m = row.G.Muted;
            row.MuteIcon.Text = m ? "" : "";
            row.Mute.Background = m ? (Brush)FindResource("AccTemp") : (Brush)FindResource("KeyBg");
            row.MuteIcon.Foreground = m ? (Brush)FindResource("Bg") : (Brush)FindResource("Text");
        }

        void UpdateAppMeters()
        {
            var now = DateTime.Now;
            foreach (var r in _appRows.Values)
            {
                float peak = r.G.Peak;
                if (peak > 0.004f) r.LastHeard = now;
                // dB ölçeği (−50 dB … 0 dB): kısık sesler de görünür
                double level = peak <= 0.003 ? 0 : Math.Clamp(1 + 20 * Math.Log10(peak) / 50.0, 0, 1);
                r.Shown = Math.Max(level, r.Shown * 0.8);
                r.Fill.ScaleX = Math.Clamp(r.Shown, 0, 1);
            }
        }

        // ---------- Mikrofon (widget) ----------

        bool _suppressMic;

        void UpdateMic()
        {
            bool has = _audio.HasMic;
            float v = _audio.MicVolume;
            bool muted = _audio.MicMuted;
            if (!MicSlider.IsMouseCaptureWithin)
            {
                _suppressMic = true;
                MicSlider.Value = Math.Round(v * 100);
                _suppressMic = false;
            }
            MicSlider.IsEnabled = has;
            MicValue.Text = has ? Math.Round(v * 100).ToString("0") : "—";
            MicName.Text = has ? _audio.MicName ?? "" : "Mikrofon bulunamadı";
            MicMuteIcon.Text = muted ? "" : "";
            MicMuteBtn.Background = muted ? (Brush)FindResource("AccTemp") : (Brush)FindResource("KeyBg");
            MicMuteIcon.Foreground = muted ? (Brush)FindResource("Bg") : (Brush)FindResource("Text");
            MicMuteBtn.ToolTip = muted ? "Mikrofonu aç" : "Mikrofonu kapat";
            MicValue.Foreground = muted ? (Brush)FindResource("Text3") : (Brush)FindResource("Text");
            if (_sheetMode == "mic") UpdateMicSheetValues();
        }

        void MicSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressMic || !IsLoaded) return;
            _audio.MicVolume = (float)(e.NewValue / 100.0);
            if (_audio.MicMuted && e.NewValue > 0) _audio.MicMuted = false;
            UpdateMic();
        }

        void MicMute_Click(object sender, RoutedEventArgs e) { _audio.MicMuted = !_audio.MicMuted; UpdateMic(); }
        void MicDown_Click(object sender, RoutedEventArgs e) => MicSlider.Value = Math.Max(0, MicSlider.Value - 5);
        void MicUp_Click(object sender, RoutedEventArgs e) => MicSlider.Value = Math.Min(100, MicSlider.Value + 5);
        void MicSettings_Click(object sender, RoutedEventArgs e) => OpenMicSheet();

        // ---------- Mikrofon penceresi ----------

        StackPanel _micDevPanel;
        Slider _micSheetSlider;
        TextBlock _micSheetValue, _micSheetMuteIcon, _micSheetHint;
        Button _micSheetMute;
        Border _micFillBar, _micHold;
        double _micShown, _micHoldVal;
        DateTime _micHoldAt;

        void OpenMicSheet()
        {
            EnsureMeterTimers();
            _audio.RefreshMic();
            var body = new StackPanel();

            body.Children.Add(SectionLabel("GİRİŞ CİHAZI"));
            _micDevPanel = new StackPanel();
            body.Children.Add(new ScrollViewer { Content = _micDevPanel, MaxHeight = 200 });

            body.Children.Add(SectionLabel("HASSASİYET", 22));
            var sens = new Grid();
            sens.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sens.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            sens.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            _micSheetSlider = new Slider { Style = (Style)FindResource("BigSlider"), Foreground = (Brush)FindResource("AccMic") };
            _micSheetSlider.ValueChanged += (_, e) =>
            {
                _micSheetValue.Text = "%" + e.NewValue.ToString("0");
                if (_suppressMic) return;
                _audio.MicVolume = (float)(e.NewValue / 100.0);
                if (_audio.MicMuted && e.NewValue > 0) _audio.MicMuted = false;
                UpdateMic();
            };
            _micSheetSlider.PreviewMouseWheel += Slider_Wheel;
            sens.Children.Add(_micSheetSlider);
            _micSheetValue = new TextBlock { FontSize = 20, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            Grid.SetColumn(_micSheetValue, 1);
            sens.Children.Add(_micSheetValue);
            _micSheetMuteIcon = new TextBlock { Style = (Style)FindResource("Icon"), Text = "" };
            _micSheetMute = new Button { Style = (Style)FindResource("Key"), Height = 44, Padding = new Thickness(0), Content = _micSheetMuteIcon };
            _micSheetMute.Click += (_, _) => { _audio.MicMuted = !_audio.MicMuted; UpdateMic(); };
            Grid.SetColumn(_micSheetMute, 2);
            sens.Children.Add(_micSheetMute);
            body.Children.Add(sens);

            body.Children.Add(SectionLabel("ANLIK SES", 22));
            var meter = new Grid { Height = 26 };
            meter.Children.Add(new Border { CornerRadius = new CornerRadius(13), Background = (Brush)FindResource("Track") });
            var grad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(0x2D, 0xD4, 0xBF), 0));
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(0x34, 0xD3, 0x99), 0.55));
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(0xFB, 0xBF, 0x24), 0.8));
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(0xF8, 0x71, 0x71), 1));
            // Renk geçişi çubuğun tamamına göre sabit kalsın diye dolgu ölçeklenmez, kırpılır
            _micFillBar = new Border { CornerRadius = new CornerRadius(13), Background = grad, Clip = new RectangleGeometry(Rect.Empty) };
            meter.Children.Add(_micFillBar);
            _micHold = new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Opacity = 0.85, Margin = new Thickness(0, 4, 0, 4) };
            meter.Children.Add(_micHold);
            body.Children.Add(meter);
            _micSheetHint = new TextBlock
            {
                Style = (Style)FindResource("Sub"), FontSize = 13.5, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None, Margin = new Thickness(0, 10, 0, 0),
                Text = "Konuşunca çubuk dolmalı. Çok az doluyorsa hassasiyeti artır, sürekli kırmızıya vuruyorsa azalt."
            };
            body.Children.Add(_micSheetHint);

            OpenSheet("Mikrofon", "", "", (Brush)FindResource("AccMic"), body, 820, 700, CloseMicSheet, "mic");
            BuildMicDevices();
            UpdateMicSheetValues();
            if (!_audio.StartMicMeter()) _micSheetHint.Text = "Mikrofon dinlenemedi. Windows Ayarlar > Gizlilik > Mikrofon'da masaüstü uygulamalarına izin verildiğinden emin ol.";
            _meterTimer.Start();
        }

        void CloseMicSheet()
        {
            _audio.StopMicMeter();
            _micDevPanel = null;
        }

        void BuildMicDevices()
        {
            if (_micDevPanel == null) return;
            _micDevPanel.Children.Clear();
            var list = _audio.GetInputDevices();
            if (list.Count == 0)
            {
                _micDevPanel.Children.Add(new TextBlock { Text = "Bağlı mikrofon yok", Style = (Style)FindResource("Sub"), FontSize = 15 });
                return;
            }
            var acc = (Brush)FindResource("AccMic");
            foreach (var d in list)
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = "", FontSize = 20, Foreground = d.IsDefault ? acc : (Brush)FindResource("Text2") });
                var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                names.Children.Add(new TextBlock { Text = d.Name, FontSize = 15.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                if (!string.IsNullOrEmpty(d.ShortName)) names.Children.Add(new TextBlock { Text = d.ShortName, FontSize = 12.5, Foreground = (Brush)FindResource("Text2"), TextTrimming = TextTrimming.CharacterEllipsis });
                Grid.SetColumn(names, 1);
                g.Children.Add(names);
                if (d.IsDefault)
                {
                    var on = new TextBlock { Text = "Kullanılıyor", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = acc, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) };
                    Grid.SetColumn(on, 2);
                    g.Children.Add(on);
                }
                var b = new Button
                {
                    Style = (Style)FindResource("Key"), Height = 58, Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(14, 0, 14, 0),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = g
                };
                if (d.IsDefault) { b.BorderBrush = acc; b.BorderThickness = new Thickness(1.5); }
                string id = d.Id;
                b.Click += (_, _) =>
                {
                    if (id == _audio.MicId) return;
                    _audio.SetDefault(id);
                    _audio.RefreshMic();
                    BuildMicDevices();
                    UpdateMic();
                };
                _micDevPanel.Children.Add(b);
            }
        }

        void UpdateMicSheetValues()
        {
            if (_micSheetSlider == null || _sheetMode != "mic") return;
            if (!_micSheetSlider.IsMouseCaptureWithin)
            {
                _suppressMic = true;
                _micSheetSlider.Value = Math.Round(_audio.MicVolume * 100);
                _suppressMic = false;
            }
            _micSheetValue.Text = "%" + _micSheetSlider.Value.ToString("0");
            bool muted = _audio.MicMuted;
            _micSheetMuteIcon.Text = muted ? "" : "";
            _micSheetMute.Background = muted ? (Brush)FindResource("AccTemp") : (Brush)FindResource("KeyBg");
            _micSheetMuteIcon.Foreground = muted ? (Brush)FindResource("Bg") : (Brush)FindResource("Text");
            _micSheetMute.ToolTip = muted ? "Mikrofonu aç" : "Mikrofonu kapat";
        }

        void UpdateMicMeter()
        {
            if (_micFillBar == null) return;
            // Konuşma seviyesi genelde düşüktür; dB ölçeğinde göster (−60 dB … 0 dB)
            float peak = _audio.TakeMicPeak();
            double level = peak <= 0.001 ? 0 : Math.Clamp(1 + 20 * Math.Log10(peak) / 60.0, 0, 1);
            _micShown = Math.Max(level, _micShown * 0.85);
            double w = _micFillBar.ActualWidth, h = _micFillBar.ActualHeight;
            _micFillBar.Clip = new RectangleGeometry(new Rect(0, 0, _micShown * w, h));
            var now = DateTime.Now;
            if (level >= _micHoldVal || (now - _micHoldAt).TotalSeconds > 1.2) { _micHoldVal = level; _micHoldAt = now; }
            _micHold.Margin = new Thickness(Math.Max(0, _micHoldVal * w - 3), 4, 0, 4);
            _micHold.Visibility = _micHoldVal > 0.01 ? Visibility.Visible : Visibility.Hidden;
        }
    }
}
