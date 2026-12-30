using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using PcDeck.Services;

namespace PcDeck
{
    /// <summary>
    /// Window of a single widget detached from the dashboard. The widget itself (the live element) is moved here; it is dragged by an
    /// empty spot and scales proportionally from the bottom right corner. On hover a small button strip appears above it (below it at the top of the screen).
    /// </summary>
    public sealed class WidgetWindow : Window
    {
        const double Strip = 40;   // height of the button strip (design units); fully transparent when not in use
        const double MinScale = 0.5, MaxScale = 3;

        public WidgetWindowInfo Info { get; }
        public event Action ReturnRequested, MenuRequested, Changed;

        readonly Grid _slot;
        readonly Border _bar, _grip;
        readonly TextBlock _pinIcon;
        readonly Func<object, bool> _interactive;
        bool _forceClose, _pressed, _dragged;
        CursorPoint _pressPt;
        Native.RECT _startRect;

        public WidgetWindow(WidgetWindowInfo info, FrameworkElement tile, string name, Window owner, Func<object, bool> interactive)
        {
            Info = info;
            _interactive = interactive;
            Title = "PcDeck · " + name;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Topmost = info.Topmost;
            FontFamily = owner.FontFamily;
            Foreground = owner.Foreground;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);

            var root = new Grid { Width = info.W, Height = info.H + 2 * Strip };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Strip) });
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Strip) });

            _slot = new Grid();
            _slot.Children.Add(tile);
            Grid.SetRow(_slot, 1);
            root.Children.Add(_slot);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            buttons.Children.Add(MakeButton("\uE710", "Başka widget ayır", () => MenuRequested?.Invoke(), out _));
            buttons.Children.Add(MakeButton("", "Her zaman üstte", TogglePin, out _pinIcon));
            buttons.Children.Add(MakeButton("\uE73F", "Panele geri koy", () => ReturnRequested?.Invoke(), out _));
            // The outer container is almost transparent but clickable, so moving from the widget to the buttons does not count as leaving the window
            _bar = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 14, 0),
                Visibility = Visibility.Collapsed,
                Child = new Border
                {
                    Height = 36, CornerRadius = new CornerRadius(12), Padding = new Thickness(3, 0, 3, 0),
                    Background = (Brush)Application.Current.FindResource("TileBg"),
                    BorderBrush = (Brush)Application.Current.FindResource("TileBorder"), BorderThickness = new Thickness(1),
                    Child = buttons
                }
            };
            root.Children.Add(_bar);

            _grip = new Border
            {
                Width = 24, Height = 24, Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                Cursor = Cursors.SizeNWSE, ToolTip = "Boyutlandır", Visibility = Visibility.Collapsed,
                Child = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M 13,5 L 5,13 M 14,10 L 10,14"),
                    Stroke = (Brush)Application.Current.FindResource("Text2"), StrokeThickness = 1.6,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
                }
            };
            Grid.SetRow(_grip, 1);
            root.Children.Add(_grip);
            InitGrip();

            Content = new Viewbox { Stretch = Stretch.Fill, Child = root };
            ApplyScale();
            UpdatePin();

            MouseEnter += (_, _) => ShowChrome(true);
            MouseLeave += (_, _) => { if (!_grip.IsMouseCaptured && !_pressed) ShowChrome(false); };
            LostMouseCapture += (_, e) => { if (e.OriginalSource == this && _pressed) EndDrag(); };
            PreviewMouseLeftButtonDown += OnDown;
            PreviewMouseMove += OnMove;
            PreviewMouseLeftButtonUp += OnUp;
            SourceInitialized += (_, _) => Native.SetWindowPos(Handle, IntPtr.Zero, (int)Info.X, (int)Info.Y, 0, 0, 0x0001 | 0x0004 | 0x0010);
        }

        IntPtr Handle => new WindowInteropHelper(this).Handle;

        /// <summary>How far below the top left of the window the widget sits at this scale (screen pixels).</summary>
        public static double StripPixels(double pixelScale) => Strip * pixelScale;

        /// <summary>Takes the widget out of the window (to put it back in the dashboard) and closes the window.</summary>
        public void ReleaseTile()
        {
            _slot.Children.Clear();
            ForceClose();
        }

        public void ForceClose()
        {
            _forceClose = true;
            Close();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            // Alt+F4: the widget must not get lost, it returns to the dashboard
            if (!_forceClose)
            {
                e.Cancel = true;
                Dispatcher.BeginInvoke(() => ReturnRequested?.Invoke());
            }
            base.OnClosing(e);
        }

        void ApplyScale()
        {
            Info.Scale = Math.Clamp(Info.Scale, MinScale, MaxScale);
            Width = Info.W * Info.Scale;
            Height = (Info.H + 2 * Strip) * Info.Scale;
        }

        // ---------- Button strip ----------

        void ShowChrome(bool on)
        {
            if (on)
            {
                // If the window is against the top of the screen, show the strip below
                bool below = GetWindowRect(Handle, out var r) && r.Top < MonitorTop(r) - 2;
                Grid.SetRow(_bar, below ? 2 : 0);
                _bar.VerticalAlignment = VerticalAlignment.Stretch;
                _bar.Padding = below ? new Thickness(0, 4, 0, 0) : new Thickness(0, 0, 0, 4);
            }
            _bar.Visibility = _grip.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }

        static int MonitorTop(Native.RECT r)
        {
            int cx = (r.Left + r.Right) / 2, cy = (r.Top + r.Bottom) / 2;
            var m = Native.GetMonitors().FirstOrDefault(m => cx >= m.Bounds.Left && cx < m.Bounds.Right && cy >= m.Bounds.Top && cy < m.Bounds.Bottom);
            return m?.Bounds.Top ?? int.MinValue + 10;
        }

        void TogglePin()
        {
            Topmost = Info.Topmost = !Info.Topmost;
            UpdatePin();
            Changed?.Invoke();
        }

        void UpdatePin()
        {
            _pinIcon.Text = Info.Topmost ? "\uE840" : "\uE718";
            _pinIcon.Foreground = (Brush)Application.Current.FindResource(Info.Topmost ? "AccPing" : "Text2");
        }

        static Button MakeButton(string glyph, string tip, Action click, out TextBlock icon)
        {
            icon = new TextBlock
            {
                Style = (Style)Application.Current.FindResource("Icon"), Text = glyph, FontSize = 14,
                Foreground = (Brush)Application.Current.FindResource("Text2"), HorizontalAlignment = HorizontalAlignment.Center
            };
            var b = new Button
            {
                Style = (Style)Application.Current.FindResource("Key"), Width = 34, Height = 28, Padding = new Thickness(0),
                Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center, Content = icon, ToolTip = tip
            };
            b.Click += (_, _) => click();
            return b;
        }

        // ---------- Moving ----------

        void OnDown(object sender, MouseButtonEventArgs e)
        {
            _dragged = false;
            _pressed = e.OriginalSource is DependencyObject d && !_grip.IsMouseOver && !_interactive(d);
            GetCursorPos(out _pressPt);
            GetWindowRect(Handle, out _startRect);
            // In a fast drag the mouse can leave the window before the first move arrives: capture on press.
            // SubTree: without a drag, the click still goes to the widget itself (Wi-Fi/BT list).
            if (_pressed) Mouse.Capture(this, CaptureMode.SubTree);
        }

        // Our own move code instead of DragMove: Windows does not allow placing the window against the top of the screen
        void OnMove(object sender, MouseEventArgs e)
        {
            if (!_pressed) return;
            if (e.LeftButton != MouseButtonState.Pressed) { EndDrag(); return; }
            if (!GetCursorPos(out var p)) return;
            int dx = p.X - _pressPt.X, dy = p.Y - _pressPt.Y;
            if (!_dragged)
            {
                if (Math.Abs(dx) + Math.Abs(dy) < 6) return;
                _dragged = true;
            }
            Native.SetWindowPos(Handle, IntPtr.Zero, _startRect.Left + dx, _startRect.Top + dy, 0, 0, 0x0001 | 0x0004 | 0x0010);
            e.Handled = true;
        }

        void OnUp(object sender, MouseButtonEventArgs e)
        {
            // The release at the end of a drag must not count as the widget's own click (Wi-Fi/BT list)
            if (_dragged) e.Handled = true;
            EndDrag();
        }

        void EndDrag()
        {
            bool was = _dragged;
            _pressed = _dragged = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (!was) return;
            StorePosition();
            ShowChrome(IsMouseOver); // strip above or below depending on the new position
        }

        void StorePosition()
        {
            if (!GetWindowRect(Handle, out var r)) return;
            Info.X = r.Left;
            Info.Y = r.Top;
            Changed?.Invoke();
        }

        // ---------- Resizing (proportional) ----------

        void InitGrip()
        {
            Point start = default;
            double s0 = 1;
            _grip.MouseLeftButtonDown += (_, e) => { start = PointToScreen(e.GetPosition(this)); s0 = Info.Scale; _grip.CaptureMouse(); e.Handled = true; };
            _grip.MouseMove += (_, e) =>
            {
                if (!_grip.IsMouseCaptured) return;
                var d = PointToScreen(e.GetPosition(this)) - start;
                double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
                Info.Scale = s0 + (d.X / Info.W + d.Y / Info.H) / 2 / dpi;
                ApplyScale();
            };
            _grip.MouseLeftButtonUp += (_, e) =>
            {
                if (!_grip.IsMouseCaptured) return;
                _grip.ReleaseMouseCapture();
                StorePosition();
                if (!IsMouseOver) ShowChrome(false);
                e.Handled = true;
            };
        }

        [StructLayout(LayoutKind.Sequential)] struct CursorPoint { public int X, Y; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out CursorPoint p);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Native.RECT r);
    }
}
