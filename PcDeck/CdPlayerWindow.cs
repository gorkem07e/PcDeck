using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PcDeck.Controls;

namespace PcDeck
{
    /// <summary>
    /// CD player that sits on the desktop with a transparent background. Drag to move, mouse wheel to resize.
    /// Hovering shows the track name and playback buttons at the bottom.
    /// </summary>
    public sealed class CdPlayerWindow : Window
    {
        public CdView View { get; } = new();
        public event Action PrevRequested, PlayRequested, NextRequested, CloseRequested, Changed;

        readonly Grid _overlay;
        readonly TextBlock _title, _artist, _playIcon;
        readonly MenuItem _topItem;

        public CdPlayerWindow(double size, bool topmost)
        {
            Title = "PcDeck CD";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = topmost;
            Width = Height = Math.Clamp(size, 200, 900);

            // Very faint background so the transparent corners can be dragged too
            var root = new Grid { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) };
            root.Children.Add(View);

            // Controls live in the 600×600 design area and scale with the CD
            _overlay = new Grid { Width = CdView.S, Height = CdView.S, Opacity = 0 };
            var bar = new Border
            {
                Width = 400, CornerRadius = new CornerRadius(26),
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x10, 0x12, 0x18)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1.5),
                Padding = new Thickness(22, 16, 22, 16),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 22)
            };
            var sp = new StackPanel();
            _title = new TextBlock { FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center };
            _artist = new TextBlock { FontSize = 18, Foreground = new SolidColorBrush(Color.FromRgb(0xA0, 0xA6, 0xB4)), TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 2, 0, 12) };
            sp.Children.Add(_title);
            sp.Children.Add(_artist);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            buttons.Children.Add(MakeButton("", 84, () => PrevRequested?.Invoke(), out _));
            buttons.Children.Add(MakeButton("", 110, () => PlayRequested?.Invoke(), out _playIcon, accent: true));
            buttons.Children.Add(MakeButton("", 84, () => NextRequested?.Invoke(), out _));
            sp.Children.Add(buttons);
            bar.Child = sp;
            _overlay.Children.Add(bar);

            var close = MakeButton("", 56, () => CloseRequested?.Invoke(), out _);
            close.Height = 56;
            close.ToolTip = "CD oynatıcıyı kapat";
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.VerticalAlignment = VerticalAlignment.Top;
            close.Margin = new Thickness(0, 18, 18, 0);
            _overlay.Children.Add(close);
            root.Children.Add(new Viewbox { Child = _overlay });
            Content = root;

            // Controls appear on hover
            MouseEnter += (_, _) => Fade(1);
            MouseLeave += (_, _) => Fade(0);

            root.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount == 2) { PlayRequested?.Invoke(); return; }
                try { DragMove(); } catch { }
                Changed?.Invoke();
            };
            MouseWheel += (_, e) =>
            {
                double old = Width;
                double n = Math.Clamp(old + (e.Delta > 0 ? 30 : -30), 200, 900);
                if (n == old) return;
                Left -= (n - old) / 2; Top -= (n - old) / 2;
                Width = Height = n;
                Changed?.Invoke();
            };

            var menu = new ContextMenu();
            _topItem = new MenuItem { Header = "Her zaman üstte", IsCheckable = true, IsChecked = topmost };
            _topItem.Click += (_, _) => { Topmost = _topItem.IsChecked; Changed?.Invoke(); };
            var closeItem = new MenuItem { Header = "Kapat" };
            closeItem.Click += (_, _) => CloseRequested?.Invoke();
            menu.Items.Add(_topItem);
            menu.Items.Add(closeItem);
            ContextMenu = menu;
        }

        public void SetTopmost(bool on) { Topmost = on; _topItem.IsChecked = on; }

        public void SetInfo(string title, string artist, bool playing)
        {
            _title.Text = string.IsNullOrEmpty(title) ? "Çalan bir şey yok" : title;
            _artist.Text = artist ?? "";
            _playIcon.Text = playing ? "" : "";
        }

        /// <summary>The window opens at its saved position (or the bottom right of the main screen), always inside a visible screen.</summary>
        public void Place(double? x, double? y)
        {
            var wa = SystemParameters.WorkArea;
            double l = x ?? wa.Right - Width - 28, t = y ?? wa.Bottom - Height - 28;
            double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
            double vr = vl + SystemParameters.VirtualScreenWidth, vb = vt + SystemParameters.VirtualScreenHeight;
            Left = Math.Clamp(l, vl - Width * 0.5, vr - Width * 0.5);
            Top = Math.Clamp(t, vt, vb - Height * 0.5);
        }

        void Fade(double to) => _overlay.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(180)));

        Button MakeButton(string glyph, double width, Action click, out TextBlock icon, bool accent = false)
        {
            icon = new TextBlock
            {
                Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 24,
                Foreground = accent ? new SolidColorBrush(Color.FromRgb(0x0B, 0x0C, 0x10)) : Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            var b = new Button
            {
                Style = (Style)Application.Current.FindResource("Key"), Width = width, Height = 64, Margin = new Thickness(6, 0, 6, 0),
                Content = icon
            };
            if (accent) b.Background = (Brush)Application.Current.FindResource("AccMedia");
            b.Click += (_, e) => { click(); e.Handled = true; };
            return b;
        }
    }
}
