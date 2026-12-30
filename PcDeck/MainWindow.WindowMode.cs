using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using PcDeck.Services;

namespace PcDeck
{
    // Position of the window on the screen (like Windows 11 snap layouts) and the scale of its content.
    // The scale is always fixed to the monitor's full screen: when the window shrinks, widgets are split into pages instead of shrinking.
    public partial class MainWindow
    {
        sealed record WinMode(string Id, string Name, double X, double Y, double W, double H);

        static readonly WinMode[][] WindowModeGroups =
        {
            new WinMode[]
            {
                new("full", "Tam ekran", 0, 0, 1, 1),
                new("left", "Sol yarı", 0, 0, .5, 1),
                new("right", "Sağ yarı", .5, 0, .5, 1),
                new("top", "Üst yarı", 0, 0, 1, .5),
                new("bottom", "Alt yarı", 0, .5, 1, .5),
            },
            new WinMode[]
            {
                new("tl", "Sol üst", 0, 0, .5, .5),
                new("tr", "Sağ üst", .5, 0, .5, .5),
                new("bl", "Sol alt", 0, .5, .5, .5),
                new("br", "Sağ alt", .5, .5, .5, .5),
            },
            new WinMode[]
            {
                new("l3", "Sol üçte bir", 0, 0, 1 / 3.0, 1),
                new("c3", "Orta üçte bir", 1 / 3.0, 0, 1 / 3.0, 1),
                new("r3", "Sağ üçte bir", 2 / 3.0, 0, 1 / 3.0, 1),
                new("l23", "Sol üçte iki", 0, 0, 2 / 3.0, 1),
                new("r23", "Sağ üçte iki", 1 / 3.0, 0, 2 / 3.0, 1),
            },
        };

        static readonly string[] WindowModeGroupNames = { "TAM VE YARIM", "ÇEYREK", "ÜÇTE BİR" };

        static WinMode FindMode(string id) => WindowModeGroups.SelectMany(g => g).FirstOrDefault(m => m.Id == id) ?? WindowModeGroups[0][0];

        MonitorInfo _monitor;

        bool IsFullMode => FindMode(_settings.WindowMode).Id == "full";

        void PlaceOnMonitor(MonitorInfo m)
        {
            if (m == null) return;
            _monitor = m;
            var hwnd = new WindowInteropHelper(this).Handle;
            var mode = FindMode(_settings.WindowMode);
            WindowState = WindowState.Normal;
            // Move to the target monitor first (its DPI is applied there)
            Native.SetWindowPos(hwnd, IntPtr.Zero, m.Bounds.Left + 50, m.Bounds.Top + 50, 800, 450, 0x0004 | 0x0010);
            if (mode.Id == "full")
                WindowState = WindowState.Maximized;
            else
            {
                var wa = m.WorkArea;
                int x = wa.Left + (int)Math.Round(wa.Width * mode.X), y = wa.Top + (int)Math.Round(wa.Height * mode.Y);
                int r = wa.Left + (int)Math.Round(wa.Width * (mode.X + mode.W)), b = wa.Top + (int)Math.Round(wa.Height * (mode.Y + mode.H));
                Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, r - x, b - y, 0x0004 | 0x0010);
            }
            UpdateRootSize();
        }

        /// <summary>Scales the content to the monitor's full screen; in a small window the design area shrinks too (split into pages).</summary>
        void UpdateRootSize()
        {
            var m = _monitor ?? PickMonitor();
            if (m == null || ActualWidth < 50 || ActualHeight < 50) return;
            var dpi = VisualTreeHelper.GetDpi(this);
            double mw = m.Bounds.Width / dpi.DpiScaleX, mh = m.Bounds.Height / dpi.DpiScaleY;
            double s = Math.Max(0.3, Math.Min(mw / 1600, mh / 900));
            double w = Math.Round(ActualWidth / s), h = Math.Round(ActualHeight / s);
            if (Math.Abs(Root.Width - w) < 0.5 && Math.Abs(Root.Height - h) < 0.5) return;
            Root.Width = w;
            Root.Height = h;
            if (_layout != null) ApplyLayout();
        }

        void WindowMode_Click(object sender, RoutedEventArgs e) => OpenWindowModeSheet();

        void OpenWindowModeSheet()
        {
            var body = new StackPanel();
            var cur = FindMode(_settings.WindowMode).Id;
            var accent = (Brush)FindResource("AccCpu");
            for (int gi = 0; gi < WindowModeGroups.Length; gi++)
            {
                body.Children.Add(SectionLabel(WindowModeGroupNames[gi], gi == 0 ? 0 : 14));
                var wrap = new WrapPanel { Margin = new Thickness(-5, 0, -5, 0) };
                foreach (var mode in WindowModeGroups[gi])
                {
                    bool on = mode.Id == cur;
                    // Small screen preview: the selected area is highlighted
                    const double pw = 104, ph = 60;
                    var canvas = new Canvas { Width = pw, Height = ph };
                    var part = new Rectangle
                    {
                        Width = Math.Max(2, pw * mode.W - 6), Height = Math.Max(2, ph * mode.H - 6),
                        RadiusX = 4, RadiusY = 4,
                        Fill = on ? accent : new SolidColorBrush(Color.FromRgb(0x4B, 0x52, 0x63))
                    };
                    Canvas.SetLeft(part, pw * mode.X + 3);
                    Canvas.SetTop(part, ph * mode.Y + 3);
                    canvas.Children.Add(part);
                    var screen = new Border
                    {
                        Width = pw + 4, Height = ph + 4, CornerRadius = new CornerRadius(7),
                        Background = (Brush)FindResource("Bg"),
                        BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x3F, 0x4B)), BorderThickness = new Thickness(2),
                        Child = canvas, HorizontalAlignment = HorizontalAlignment.Center
                    };
                    var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    sp.Children.Add(screen);
                    sp.Children.Add(new TextBlock
                    {
                        Text = mode.Name, FontSize = 13.5, Margin = new Thickness(0, 9, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
                        Foreground = on ? accent : (Brush)FindResource("Text2"), FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal
                    });
                    var b = new Button { Style = (Style)FindResource("Key"), Width = 146, Height = 122, Margin = new Thickness(5), Content = sp, ToolTip = mode.Name };
                    if (on) { b.BorderBrush = accent; b.BorderThickness = new Thickness(2); }
                    string id = mode.Id;
                    b.Click += (_, _) =>
                    {
                        _settings.WindowMode = id;
                        _settings.Save();
                        CloseSheet();
                        _page = 0;
                        PlaceOnMonitor(PickMonitor());
                    };
                    wrap.Children.Add(b);
                }
                body.Children.Add(wrap);
            }
            OpenSheet("Pencere boyutu", "Panel ekranın hangi bölümünde dursun? Sığmayan widget'lar sayfalara bölünür.",
                "", (Brush)FindResource("AccCpu"), body, 840, 640);
        }
    }
}
