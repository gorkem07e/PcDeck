using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PcDeck.Controls
{
    /// <summary>
    /// CD with the cover art printed on it, spinning during playback. 600×600 design area, scaled with a Viewbox.
    /// Layers: back (case) → spinning disc → fixed reflection → front ornaments → animated effects (flames, sparkle).
    /// </summary>
    public sealed class CdView : Viewbox
    {
        public const double S = 600;

        public static readonly (string Id, string Name, string Genres)[] Themes =
        {
            ("fire", "Ateş", "Rap · Hip-hop"),
            ("thorn", "Diken", "Metal · Trap · Phonk · Punk"),
            ("saw", "Testere", "Rock"),
            ("chrome", "Krom", "Elektronik · Dance"),
            ("liquid", "Sıvı", "Indie · Alternatif"),
            ("gold", "Altın", "Caz · Blues · Soul · Klasik"),
            ("holo", "Holo", "Pop"),
            ("copper", "Bakır", "Türkü · Halk · Dünya"),
        };

        public static string ThemeName(string id) => Themes.FirstOrDefault(t => t.Id == id).Name ?? id;

        readonly Grid _root = new() { Width = S, Height = S };
        readonly Canvas _back = new(), _spin = new(), _shine = new(), _front = new(), _fx = new();
        readonly RotateTransform _rot = new();
        readonly DispatcherTimer _timer;
        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly List<Action<double>> _anim = new();
        double _last, _speed;
        ImageSource _cover;
        string _title = "", _artist = "", _genre = "", _theme = "liquid";
        bool _playing;

        /// <summary>Preview: the timer does not run and the disc does not spin.</summary>
        public bool Static { get; set; }
        /// <summary>Revolutions per minute during playback.</summary>
        public double Rpm { get; set; } = 12;
        public string Theme => _theme;

        public CdView()
        {
            Stretch = Stretch.Uniform;
            foreach (var c in new[] { _back, _spin, _shine, _front, _fx })
            {
                c.Width = S; c.Height = S;
                _root.Children.Add(c);
            }
            _fx.IsHitTestVisible = false;
            _shine.IsHitTestVisible = false;
            _spin.RenderTransform = _rot;
            // Static layers are drawn once and cached; only the angle of the spinning texture changes each frame
            foreach (var c in new[] { _back, _spin, _shine, _front }) c.CacheMode = new BitmapCache(1.5);
            Child = _root;

            _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
            _timer.Tick += (_, _) => Frame();
            IsVisibleChanged += (_, _) => UpdateTimer();
            Loaded += (_, _) => UpdateTimer();
            Unloaded += (_, _) => _timer.Stop();
            Rebuild();
        }

        // ---------- Public interface ----------

        public void SetTrack(ImageSource cover, string title, string artist)
        {
            title ??= ""; artist ??= "";
            if (ReferenceEquals(cover, _cover) && title == _title && artist == _artist) return;
            _cover = cover; _title = title; _artist = artist;
            Rebuild();
        }

        public void SetGenre(string genre)
        {
            genre ??= "";
            if (genre == _genre) return;
            _genre = genre;
            Rebuild();
        }

        public void SetTheme(string theme)
        {
            if (string.IsNullOrEmpty(theme) || theme == _theme) return;
            _theme = theme;
            Rebuild();
        }

        public void SetPlaying(bool playing)
        {
            _playing = playing;
            UpdateTimer();
        }

        void UpdateTimer()
        {
            bool run = !Static && IsLoaded && IsVisible;
            if (run && !_timer.IsEnabled) { _last = _clock.Elapsed.TotalSeconds; _timer.Start(); }
            else if (!run) _timer.Stop();
        }

        void Frame()
        {
            double t = _clock.Elapsed.TotalSeconds;
            double dt = Math.Clamp(t - _last, 0, 0.2);
            _last = t;
            double target = _playing ? Rpm * 6 : 0; // degrees/s
            _speed += (target - _speed) * Math.Min(1, dt * 2.2);
            if (!_playing && _speed < 0.8) _speed = 0;
            if (_speed > 0) _rot.Angle = (_rot.Angle + _speed * dt) % 360;
            foreach (var a in _anim) a(t);
        }

        // ---------- Setup ----------

        Point _center = new(S / 2, S / 2);

        void Rebuild()
        {
            foreach (var c in new[] { _back, _spin, _shine, _front, _fx })
            {
                c.Children.Clear();
                c.Effect = null;
            }
            _anim.Clear();
            var rnd = new Random(_theme.Aggregate(9173, (h, ch) => h * 31 + ch) & 0x7fffffff); // same pattern on every launch
            switch (_theme)
            {
                case "fire": BuildFire(rnd); break;
                case "thorn": BuildThorn(rnd); break;
                case "saw": BuildSaw(rnd); break;
                case "chrome": BuildChrome(rnd); break;
                case "gold": BuildGold(rnd); break;
                case "holo": BuildHolo(rnd); break;
                case "copper": BuildCopper(rnd); break;
                default: BuildLiquid(rnd); break;
            }
            _rot.CenterX = _center.X;
            _rot.CenterY = _center.Y;
            double t0 = _clock.Elapsed.TotalSeconds;
            foreach (var a in _anim) a(t0);
        }

        // ================= THEMES =================

        // Indie / alternative: transparent case, iridescent disc that flows like liquid
        void BuildLiquid(Random rnd)
        {
            ClearCase(new Rect(38, 38, 524, 524), C("#E8F0FF"), 0, hinge: true);
            var c = _center = new Point(316, 300);
            double r = 226;
            DiscBase(c, r, 0.62, false, Fallback("#3A4660", "#0E1118"));
            var liquid = Circle(_spin, c, r, new ImageBrush(LiquidBmp.Value) { Stretch = Stretch.Fill });
            liquid.Opacity = 0.95;
            Grooves(c, r);
            Hub(c, r, B("#E0101216"), dark: true);
            Shine(c, r, RainbowBmp.Value, 0.35, null);
            ArcText(_spin, Upper(_artist) + "  •  " + _title + "  •  ", c, r * 0.885, 10, B("#C8FFFFFF"), 200, "Consolas");
            Text(_front, "SIDE A", 60, 540, 11, B("#80FFFFFF"), "Consolas", FontWeights.Bold);
            Text(_front, Trim(_genre, 28).ToUpperInvariant(), 330, 540, 11, B("#60FFFFFF"), "Consolas", FontWeights.Normal, 200, TextAlignment.Right);
        }

        // Electronic: transparent mini-disc case, silver chrome spikes, green marble label
        void BuildChrome(Random rnd)
        {
            ClearCase(new Rect(52, 62, 496, 486), C("#DCE6EE"), 0, hinge: false);
            Text(_back, "▲  PLAY THIS SIDE", 160, 82, 13, B("#E6FFFFFF"), "Bahnschrift", FontWeights.SemiBold);
            Text(_back, "PCDECK", 420, 104, 26, B("#F0FFFFFF"), "Georgia", FontWeights.Bold);
            var c = _center = new Point(292, 326);
            double r = 212;
            DiscBase(c, r, 1, false, Fallback("#5B7BB0", "#1A2030"));
            Grooves(c, r);
            Hub(c, r, B("#C0E8ECF0"), dark: false);
            Shine(c, r, RainbowBmp.Value, 0.6, null);
            ArcText(_spin, "RECORDABLE · " + Upper(_title) + " · ", c, r * 0.31, 9, B("#B0303438"), 0, "Consolas");

            // green marble label (shutter)
            var tag = new Border
            {
                Width = 168, Height = 122, CornerRadius = new CornerRadius(6),
                Background = Marble("#7E9B78", "#4F6B4B", "#A4BE9C"),
                BorderBrush = B("#2F4530"), BorderThickness = new Thickness(2),
                Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 4, Opacity = 0.6 }
            };
            var inner = new Border
            {
                Margin = new Thickness(9), CornerRadius = new CornerRadius(4),
                BorderBrush = B("#5A7A56"), BorderThickness = new Thickness(1.5),
                Child = new Viewbox
                {
                    Margin = new Thickness(8), Stretch = Stretch.Uniform,
                    Child = new TextBlock
                    {
                        Text = Upper(Trim(FirstWord(_artist), 12)), FontFamily = new FontFamily("Bahnschrift"), FontWeight = FontWeights.Bold,
                        Foreground = B("#3B5638"),
                        Effect = new DropShadowEffect { Color = Colors.White, BlurRadius = 0, ShadowDepth = 1.2, Direction = 300, Opacity = 0.55 }
                    }
                }
            };
            tag.Child = inner;
            At(_front, tag, 408, 262);

            Text(_front, "SA COATING", 88, 470, 15, B("#D8FFFFFF"), "Bahnschrift", FontWeights.Bold);
            Text(_front, "ADVANCE", 88, 488, 15, B("#D8FFFFFF"), "Bahnschrift", FontWeights.Bold);

            var silver = new[] { "#2A2E35", "#8E959E", "#F6F8FA" };
            Chrome(_front, Tribal(rnd, new Point(120, 120), -12, 1.0), silver, 30);
            Chrome(_front, Tribal(rnd, new Point(470, 520), 172, 1.0), silver, 210);
            Chrome(_front, Tribal(rnd, new Point(540, 170), 95, 0.55), silver, 120);
            Chrome(_front, Tribal(rnd, new Point(70, 440), -95, 0.5), silver, 300);
        }

        // Jazz / blues / soul / classical: gold disc, shining case, golden ivy
        void BuildGold(Random rnd)
        {
            var gold = C("#FFC857");
            ClearCase(new Rect(78, 88, 448, 448), gold, 0.75, hinge: true);
            var c = _center = new Point(306, 312);
            double r = 200;
            DiscBase(c, r, 0.85, false, Fallback("#E9B44C", "#5A3A08"));
            Grooves(c, r);
            Hub(c, r, B("#D0C08A3A"), dark: false);
            Shine(c, r, RainbowBmp.Value, 0.65, Color.FromArgb(0x5C, 0xE6, 0xA5, 0x2E));
            ArcText(_spin, _title + "   ✦   " + _artist + "   ✦   ", c, r * 0.885, 11, B("#E0FFF1C4"), 0, "Georgia");

            var ivy = new Canvas { Width = S, Height = S };
            var vineBrush = B("#E8B04A");
            var vines = new[]
            {
                new[] { new Point(50, 190), new Point(150, 80), new Point(330, 140), new Point(470, 95), new Point(560, 160) },
                new[] { new Point(560, 160), new Point(600, 280), new Point(540, 380), new Point(590, 470), new Point(540, 580) },
                new[] { new Point(70, 300), new Point(40, 400), new Point(140, 470), new Point(90, 560) },
            };
            var leafBrush = Metal("#7A4E0A", "#D9A441", "#FFF0B8", 50);
            foreach (var v in vines)
            {
                var path = new Path { Data = Spline(v), Stroke = vineBrush, StrokeThickness = 2.4 };
                ivy.Children.Add(path);
                var geo = path.Data.GetFlattenedPathGeometry();
                for (double f = 0.04; f < 1; f += 0.085 + rnd.NextDouble() * 0.06)
                {
                    geo.GetPointAtFractionLength(f, out var p, out var tan);
                    double side = rnd.Next(2) == 0 ? -1 : 1;
                    double ang = Math.Atan2(tan.Y, tan.X) * 180 / Math.PI + side * (50 + rnd.NextDouble() * 50);
                    double size = 15 + rnd.NextDouble() * 15;
                    var pos = p + Dir(ang) * size * 0.9;
                    ivy.Children.Add(new Path { Data = new LineGeometry(p, pos), Stroke = vineBrush, StrokeThickness = 1.3 });
                    Leaf(ivy, pos, size, ang + 90, leafBrush);
                }
            }
            ivy.Effect = new DropShadowEffect { Color = C("#FFB938"), BlurRadius = 22, ShadowDepth = 0, Opacity = 0.9 };
            _front.Children.Add(ivy);
        }

        // Rap / hip-hop: burning case, flames, label and sparks
        void BuildFire(Random rnd)
        {
            ClearCase(new Rect(40, 62, 524, 500), C("#D9B08C"), 0, hinge: false);
            // charred left edge
            var shade = new Rectangle
            {
                Width = 524, Height = 500, RadiusX = 12, RadiusY = 12,
                Fill = new LinearGradientBrush(new GradientStopCollection
                {
                    new(C("#E0050302"), 0), new(C("#90100805"), 0.18), new(C("#00000000"), 0.55)
                }, new Point(0, 0.5), new Point(1, 0.5))
            };
            At(_back, shade, 40, 62);

            var c = _center = new Point(300, 336);
            double r = 222;
            DiscBase(c, r, 1, false, Fallback("#B8692A", "#1A0B05"));
            Grooves(c, r);
            Hub(c, r, B("#E0141010"), dark: true);
            Shine(c, r, RainbowBmp.Value, 0.32, Color.FromArgb(0x48, 0xC2, 0x6A, 0x14));
            Circle(_shine, c, r, new RadialGradientBrush(new GradientStopCollection
            {
                new(C("#00000000"), 0.6), new(C("#90140802"), 1)
            }));
            ArcText(_spin, "PARENTAL · " + Upper(_title) + " · ", c, r * 0.88, 10, B("#B0FFE2C0"), 30, "Consolas");

            // price tag
            var label = new Canvas { Width = 172, Height = 108, Background = B("#F1ECE0"), RenderTransform = new RotateTransform(-2) };
            label.Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 2, Opacity = 0.5 };
            Text(label, Upper(Trim(_artist, 22)), 10, 8, 12, B("#1A1A1A"), "Consolas", FontWeights.Bold);
            for (int i = 0; i < 30; i++)
            {
                double w = rnd.Next(1, 4);
                label.Children.Add(new Rectangle { Width = w, Height = 26, Fill = B("#1A1A1A") });
                Canvas.SetLeft(label.Children[^1], 10 + i * 3.6); Canvas.SetTop(label.Children[^1], 28);
            }
            string tt = Upper(Trim(_title, 12));
            for (int i = 0; i < 3; i++) Text(label, $"{tt,-12} ₺22,22", 10, 58 + i * 15, 11, B("#202020"), "Consolas", FontWeights.Bold);
            At(_front, label, 386, 92);
            // burn mark on the label
            Circle(_front, new Point(536, 108), 34, new RadialGradientBrush(new GradientStopCollection
            {
                new(C("#FFFFE08A"), 0), new(C("#FFFF8A1E"), 0.3), new(C("#F0401406"), 0.62), new(C("#00100804"), 1)
            }));
            // dark shutter
            var shutter = new Border
            {
                Width = 168, Height = 128, CornerRadius = new CornerRadius(4),
                Background = new LinearGradientBrush(C("#3A3A3D"), C("#1C1C1E"), 90),
                BorderBrush = B("#0E0E0F"), BorderThickness = new Thickness(2),
                Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 3, Opacity = 0.6 },
                Child = new Viewbox
                {
                    Margin = new Thickness(18), Child = new TextBlock
                    {
                        Text = string.IsNullOrEmpty(_genre) ? "♪" : Upper(Trim(_genre.Split(',')[0], 12)),
                        Foreground = B("#5E5E63"), FontFamily = new FontFamily("Segoe Script"), FontWeight = FontWeights.Bold
                    }
                }
            };
            At(_front, shutter, 420, 300);
            // charred edge
            var edge = new StreamGeometry();
            using (var g = edge.Open())
            {
                g.BeginFigure(new Point(30, 60), true, true);
                var pts = new List<Point>();
                for (double y = 60; y <= 570; y += 7) pts.Add(new Point(58 + rnd.NextDouble() * 14 + Math.Sin(y / 37) * 12 + Math.Sin(y / 11) * 4, y));
                pts.Add(new Point(30, 570));
                g.PolyLineTo(pts, true, true);
            }
            edge.Freeze();
            _front.Children.Add(new Path
            {
                Data = edge, Fill = B("#F0090504"), Stroke = B("#FF8A3A"), StrokeThickness = 1.2,
                Effect = new DropShadowEffect { Color = C("#FF6A00"), BlurRadius = 16, ShadowDepth = 0, Opacity = 1 }
            });

            // flames (animated)
            var glow = new Ellipse
            {
                Width = 260, Height = 560,
                Fill = new RadialGradientBrush(new GradientStopCollection { new(C("#80FF7A1A"), 0), new(C("#00FF5A00"), 1) })
            };
            At(_fx, glow, -70, 40);
            _anim.Add(t => glow.Opacity = 0.75 + 0.25 * Math.Sin(t * 6.3) * Math.Sin(t * 2.1));
            // large blurred flames behind (glow), sharp tongues in front
            var haze = new Canvas { Width = S, Height = S, Effect = new BlurEffect { Radius = 20 }, Opacity = 0.9 };
            _fx.Children.Add(haze);
            // Long, thin, curling tongues licking up from the bottom left corner of the case; the ones behind are longer
            var tongues = new (double X, double Y, double H, double W)[]
            {
                (66, 620, 400, 80), (30, 612, 300, 60), (108, 616, 250, 56), (50, 560, 330, 54),
                (88, 520, 260, 44), (40, 470, 250, 42), (76, 420, 190, 34), (54, 370, 150, 28)
            };
            foreach (var (x, y, h, w) in tongues)
            {
                var b0 = new Point(x + rnd.NextDouble() * 8, y);
                double ph = rnd.NextDouble() * 10, tilt = 0.04 + rnd.NextDouble() * 0.1;
                Flame(haze, b0, h * 1.1, w * 1.8, ph, tilt);
                Flame(_fx, b0, h, w, ph, tilt);
            }
            for (int i = 0; i < 4; i++)
            {
                var b0 = new Point(514 + rnd.NextDouble() * 40, 134 - rnd.NextDouble() * 8);
                double ph = rnd.NextDouble() * 10;
                Flame(haze, b0, 70, 34, ph, 0.05, SmallFlame.Value);
                Flame(_fx, b0, 34 + rnd.NextDouble() * 34, 14 + rnd.NextDouble() * 10, ph, 0.05, SmallFlame.Value);
            }
            Embers(rnd, 18, 40, 140, 580, 120);
            Embers(rnd, 6, 500, 70, 130, 40);
        }

        // Metal / trap / phonk / punk: black square, red brush stroke, symmetrical dark chrome spikes
        void BuildThorn(Random rnd)
        {
            var sq = new Rectangle { Width = 472, Height = 472, RadiusX = 6, RadiusY = 6, Fill = B("#0D0D0F"), Stroke = B("#26262A"), StrokeThickness = 2 };
            At(_back, sq, 64, 64);
            var c = _center = new Point(300, 300);
            double r = 228;
            DiscBase(c, r, 0.8, false, Fallback("#3A0A10", "#050505"));
            Circle(_spin, c, r, new RadialGradientBrush(new GradientStopCollection { new(C("#30000000"), 0.4), new(C("#C0000000"), 1) }));
            // red brush ring
            for (int i = 0; i < 26; i++)
            {
                double rr = r * (0.8 + rnd.NextDouble() * 0.18);
                double a0 = rnd.NextDouble() * 360, sweep = 25 + rnd.NextDouble() * 80;
                _spin.Children.Add(new Path
                {
                    Data = Arc(c, rr, a0, sweep), Stroke = new SolidColorBrush(Color.FromArgb((byte)rnd.Next(150, 240), 0xE8, 0x1C, 0x3A)),
                    StrokeThickness = 4 + rnd.NextDouble() * 14,
                    StrokeDashArray = new DoubleCollection { 2 + rnd.NextDouble() * 6, 0.3 + rnd.NextDouble(), 1 + rnd.NextDouble() * 3, 0.4 }
                });
            }
            Grooves(c, r);
            Hub(c, r, B("#E00A0A0C"), dark: true);
            ArcText(_spin, Upper(_artist) + " · " + Upper(_title) + " · ALL RIGHTS RESERVED · ", c, r * 0.7, 10, B("#D8C6F432"), 0, "Consolas", fill: true);
            Text(_spin, "33⅓ RPM", c.X + 86, c.Y - 9, 13, B("#C6F432"), "Bahnschrift", FontWeights.Bold);
            Shine(c, r, RainbowBmp.Value, 0.15, null);

            var black = new[] { "#000000", "#2A2A30", "#C2C6CE" };
            var a = Tribal(rnd, new Point(250, 250), 225, 1.05);
            var b2 = Tribal(rnd, new Point(300, 200), 270, 0.7);
            foreach (var (sx, sy) in new[] { (1, 1), (-1, 1), (1, -1), (-1, -1) })
            {
                var tr = new ScaleTransform(sx, sy, 300, 300);
                Chrome(_front, a, black, 40, tr);
                if (sy == 1) Chrome(_front, b2, black, 80, tr);
            }
            var side = Tribal(rnd, new Point(200, 300), 180, 0.6);
            Chrome(_front, side, black, 10, null);
            Chrome(_front, side, black, 10, new ScaleTransform(-1, 1, 300, 300));
        }

        // Rock: the disc turns into a saw blade with molten chrome on its edge
        void BuildSaw(Random rnd)
        {
            var c = _center = new Point(300, 300);
            double rIn = 258, rOut = 294;
            // teeth
            int teeth = 42;
            var sg = new StreamGeometry();
            using (var g = sg.Open())
            {
                double step = 2 * Math.PI / teeth;
                g.BeginFigure(Polar(c, rIn, 0), true, true);
                var pts = new List<Point>();
                for (int i = 0; i < teeth; i++)
                {
                    double a = i * step;
                    pts.Add(Polar(c, rIn + 4, a + step * 0.12));
                    pts.Add(Polar(c, rOut, a + step * 0.62));
                    pts.Add(Polar(c, rIn + 10, a + step * 0.72));
                    pts.Add(Polar(c, rIn, a + step));
                }
                g.PolyLineTo(pts, true, true);
            }
            sg.Freeze();
            _spin.Children.Add(new Path { Data = sg, Fill = Metal("#2E3136", "#A4A9B0", "#F2F4F6", 30), Stroke = B("#1A1C1F"), StrokeThickness = 1.5 });

            double r = rIn;
            DiscBase(c, r, 1, true, Fallback("#9A9EA6", "#2A2C30"));
            Circle(_spin, c, r, new ImageBrush(BrushedBmp.Value) { Stretch = Stretch.Fill }).Opacity = 0.55;
            // molten chrome ring (with drips)
            var melt = new StreamGeometry { FillRule = FillRule.EvenOdd };
            using (var g = melt.Open())
            {
                g.BeginFigure(Polar(c, r, 0), true, true);
                var outer = new List<Point>();
                for (int i = 1; i <= 180; i++) outer.Add(Polar(c, r, i * Math.PI / 90));
                g.PolyLineTo(outer, true, true);
                var drip = Smooth(rnd, 360, 7);
                g.BeginFigure(Polar(c, r - 26, 0), true, true);
                var inner = new List<Point>();
                for (int i = 1; i <= 360; i++)
                {
                    double d = Math.Max(0, drip[i % 360]);
                    inner.Add(Polar(c, r - 24 - 8 * Math.Sin(i * 0.31) - d * 46, i * Math.PI / 180));
                }
                g.PolyLineTo(inner, true, true);
            }
            melt.Freeze();
            _spin.Children.Add(new Path
            {
                Data = melt, Fill = Metal("#050506", "#3A3B40", "#E4E7EC", 60), Stroke = B("#60FFFFFF"), StrokeThickness = 1,
                Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 3, Opacity = 0.8 }
            });
            // print
            var title = new Viewbox
            {
                Width = 330, Height = 120, Stretch = Stretch.Uniform,
                Child = new TextBlock
                {
                    Text = Upper(Trim(_title, 18)), FontFamily = new FontFamily("Impact, Bahnschrift"), Foreground = B("#B0FFFFFF"),
                    Effect = new DropShadowEffect { BlurRadius = 3, ShadowDepth = 2, Opacity = 0.6 }
                }
            };
            At(_spin, title, c.X - 165, c.Y - 190);
            Text(_spin, Upper(Trim(_artist, 26)) + "        SINGLE", c.X - 120, c.Y + 70, 10, B("#C0FFFFFF"), "Consolas", FontWeights.Normal);
            Text(_spin, Upper(Trim(_genre, 26)), c.X - 120, c.Y + 92, 10, B("#A0FFFFFF"), "Consolas", FontWeights.Normal);
            Text(_spin, DateTime.Now.Year.ToString(), c.X + 70, c.Y + 116, 10, B("#C0FFFFFF"), "Consolas", FontWeights.Normal);
            Circle(_spin, c, 42, B("#000000"));
            Circle(_spin, c, 42, null, B("#70FFFFFF"), 1.5);
            Shine(c, r, MonoSheenBmp.Value, 0.5, null);
        }

        // Pop: pink holographic case, chrome hearts and stars
        void BuildHolo(Random rnd)
        {
            ClearCase(new Rect(50, 50, 500, 500), C("#FFB8E8"), 0.45, hinge: true);
            var c = _center = new Point(304, 300);
            double r = 218;
            DiscBase(c, r, 1, false, Fallback("#FF9ADF", "#6B4BD8"));
            Grooves(c, r);
            Hub(c, r, B("#C0FFE6F6"), dark: false);
            Shine(c, r, HoloBmp.Value, 0.85, Color.FromArgb(0x22, 0xFF, 0x8A, 0xD8));
            ArcText(_spin, "♡ " + _title + " ♡ " + _artist + " ", c, r * 0.885, 12, B("#E8FFFFFF"), 0, "Segoe UI Semibold");

            var pink = new[] { "#6B2B55", "#E39AC9", "#FFF0FA" };
            Chrome(_front, Heart(new Point(98, 470), 52), pink, 40);
            Chrome(_front, Heart(new Point(520, 96), 38), pink, 40);
            Chrome(_front, Heart(new Point(540, 520), 26), pink, 40);
            var stars = new[] { (new Point(100, 110), 40.0), (new Point(500, 450), 30.0), (new Point(160, 540), 22.0), (new Point(560, 300), 24.0), (new Point(420, 70), 18.0), (new Point(64, 300), 20.0) };
            foreach (var (p, size) in stars)
            {
                var path = new Path { Data = Sparkle(p, size), Fill = Metal(pink[0], pink[1], pink[2], 60), Stroke = B("#80FFFFFF"), StrokeThickness = 1 };
                var sc = new ScaleTransform(1, 1, p.X, p.Y);
                path.RenderTransform = sc;
                _fx.Children.Add(path);
                double ph = rnd.NextDouble() * 6;
                _anim.Add(t => { double k = 0.8 + 0.25 * Math.Sin(t * 2.4 + ph); sc.ScaleX = sc.ScaleY = k; path.Opacity = 0.65 + 0.35 * Math.Sin(t * 2.4 + ph); });
            }
            var tb = Text(_front, "✧ " + Trim(_title, 30).ToLowerInvariant() + " ✧", 80, 556, 16, B("#FFFFFFFF"), "Segoe UI Semibold", FontWeights.SemiBold, 440, TextAlignment.Center);
            tb.Effect = new DropShadowEffect { Color = C("#FF5FC8"), BlurRadius = 12, ShadowDepth = 0, Opacity = 1 };
        }

        // Turkish folk / folk / world: copper frame, kilim pattern, Seljuk star
        void BuildCopper(Random rnd)
        {
            var frame = new Rectangle
            {
                Width = 504, Height = 504, RadiusX = 10, RadiusY = 10,
                Fill = new RadialGradientBrush(C("#2A170D"), C("#120A06")),
                Stroke = Metal("#4A1E0C", "#B8653A", "#FFD2A8", 40), StrokeThickness = 7,
                Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.7 }
            };
            At(_back, frame, 48, 48);
            // kilim border
            var red = B("#A33A22"); var cream = B("#E8D3A9"); var wine = B("#6E1C1C");
            for (int side = 0; side < 4; side++)
            {
                for (int i = 0; i < 13; i++)
                {
                    double f = 92 + i * 34.6;
                    var p = side switch { 0 => new Point(f, 68), 1 => new Point(532, f), 2 => new Point(f, 532), _ => new Point(68, f) };
                    var fill = i % 3 == 0 ? red : i % 3 == 1 ? cream : wine;
                    _back.Children.Add(new Path { Data = Diamond(p, 9), Fill = fill });
                    _back.Children.Add(new Path { Data = Diamond(p, 14), Stroke = B("#80B8653A"), StrokeThickness = 1 });
                }
            }
            foreach (var p in new[] { new Point(68, 68), new Point(532, 68), new Point(68, 532), new Point(532, 532) })
                Chrome(_back, Star8(p, 20), new[] { "#4A1E0C", "#B8653A", "#FFD2A8" }, 40);

            var c = _center = new Point(300, 300);
            double r = 196;
            DiscBase(c, r, 0.95, false, Fallback("#C27A47", "#3A1A0A"));
            Grooves(c, r);
            Hub(c, r, B("#D02A170D"), dark: true);
            Chrome(_spin, Star8(c, r * 0.31), new[] { "#4A1E0C", "#B8653A", "#FFD2A8" }, 40);
            Circle(_spin, c, r * 0.2, B("#2A170D"));
            for (int i = 0; i < 16; i++) Circle(_spin, Polar(c, r * 0.25, i * Math.PI / 8), 2.2, cream);
            Circle(_spin, c, r * 0.075, B("#F0060302"), B("#80FFD2A8"), 1.2);
            Shine(c, r, RainbowBmp.Value, 0.3, Color.FromArgb(0x30, 0xB8, 0x65, 0x3A));
            ArcText(_spin, _title + "  •  " + _artist + "  •  ", c, r * 0.885, 12, B("#E8F2DFC0"), 0, "Georgia");
        }

        // ================= SHARED PARTS =================

        static Brush Fallback(string a, string b) => new RadialGradientBrush(C(a), C(b)) { GradientOrigin = new Point(0.35, 0.3) };

        void DiscBase(Point c, double r, double coverOpacity, bool gray, Brush fallback)
        {
            Circle(_spin, c, r, new RadialGradientBrush(C("#D8DCE2"), C("#7C838C")));
            var cov = Circle(_spin, c, r, CoverBrush(gray) ?? fallback);
            cov.Opacity = _cover == null ? 1 : coverOpacity;
            if (_cover == null)
            {
                var note = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 64, Foreground = B("#50FFFFFF") };
                At(_spin, note, c.X - 32, c.Y - r * 0.68);
            }
        }

        Brush CoverBrush(bool gray)
        {
            if (_cover is not BitmapSource bs) return null;
            BitmapSource src = bs;
            if (gray)
            {
                try { var g = new FormatConvertedBitmap(bs, PixelFormats.Gray8, null, 0); g.Freeze(); src = g; } catch { }
            }
            var ib = new ImageBrush(src) { Stretch = Stretch.UniformToFill };
            ib.Freeze();
            return ib;
        }

        void Grooves(Point c, double r)
        {
            foreach (var f in new[] { 0.985, 0.94, 0.62, 0.36 })
                Circle(_spin, c, r * f, null, B("#26FFFFFF"), 1);
        }

        void Hub(Point c, double r, Brush ring, bool dark)
        {
            Circle(_spin, c, r * 0.34, ring, B("#55FFFFFF"), 1.2);
            Circle(_spin, c, r * 0.27, null, B("#35FFFFFF"), 1);
            Circle(_spin, c, r * 0.2, dark ? B("#30FFFFFF") : B("#50FFFFFF"), B("#60FFFFFF"), 1);
            Circle(_spin, c, r * 0.16, null, B("#30FFFFFF"), 0.8);
            Circle(_spin, c, r * 0.075, B("#F0050506"), B("#70FFFFFF"), 1.2);
            if (dark)
                for (int i = 0; i < 4; i++) Circle(_spin, Polar(c, r * 0.125, i * Math.PI / 2 + Math.PI / 4), r * 0.014, B("#E0000000"));
        }

        /// <summary>Light reflection that does not spin (the rainbow stays in place while the CD turns) + color tint.</summary>
        void Shine(Point c, double r, BitmapSource sheen, double opacity, Color? tint)
        {
            if (tint is Color tc) Circle(_shine, c, r, new SolidColorBrush(tc));
            var s = Circle(_shine, c, r, new ImageBrush(sheen) { Stretch = Stretch.Fill });
            s.Opacity = opacity;
            Circle(_shine, c, r, null, B("#55FFFFFF"), 1.5);
        }

        /// <summary>Transparent plastic CD case.</summary>
        void ClearCase(Rect r, Color tint, double glow, bool hinge)
        {
            var outer = new Rectangle
            {
                Width = r.Width, Height = r.Height, RadiusX = 16, RadiusY = 16,
                Fill = new LinearGradientBrush(new GradientStopCollection
                {
                    new(A(tint, 0x2A), 0), new(A(tint, 0x0C), 0.5), new(A(tint, 0x1E), 1)
                }, new Point(0, 0), new Point(1, 1)),
                Stroke = new SolidColorBrush(A(tint, 0xB0)), StrokeThickness = 2.5
            };
            if (glow > 0) outer.Effect = new DropShadowEffect { Color = tint, BlurRadius = 34, ShadowDepth = 0, Opacity = glow };
            At(_back, outer, r.X, r.Y);
            var bevel = new Rectangle
            {
                Width = r.Width - 24, Height = r.Height - 24, RadiusX = 10, RadiusY = 10,
                Stroke = new SolidColorBrush(A(tint, 0x55)), StrokeThickness = 1.5
            };
            At(_back, bevel, r.X + 12, r.Y + 12);
            // corner notches
            foreach (var (x, y, dx, dy) in new[] { (r.Left + 30, r.Top + 22, 1, 0), (r.Right - 30, r.Top + 22, -1, 0), (r.Left + 30, r.Bottom - 22, 1, 0), (r.Right - 30, r.Bottom - 22, -1, 0) })
                _back.Children.Add(new Path { Data = new LineGeometry(new Point(x, y), new Point(x + dx * 40, y + dy * 40)), Stroke = new SolidColorBrush(A(tint, 0x70)), StrokeThickness = 2 });
            // hinge
            if (hinge)
            {
                var tab = new Rectangle { Width = 52, Height = 130, RadiusX = 9, RadiusY = 9, Stroke = new SolidColorBrush(A(tint, 0xA0)), StrokeThickness = 2, Fill = new SolidColorBrush(A(tint, 0x18)) };
                At(_back, tab, r.Left - 6, r.Top + r.Height / 2 - 65);
                var d = new Rectangle { Width = 22, Height = 56, RadiusX = 6, RadiusY = 6, Stroke = new SolidColorBrush(A(tint, 0x90)), StrokeThickness = 2 };
                At(_back, d, r.Left + 10, r.Top + r.Height / 2 - 28);
            }
            // shine
            var glare = new Path
            {
                Data = new PathGeometry(new[] { new PathFigure(new Point(r.Left + r.Width * 0.55, r.Top), new PathSegment[]
                {
                    new LineSegment(new Point(r.Left + r.Width * 0.75, r.Top), false),
                    new LineSegment(new Point(r.Left + r.Width * 0.25, r.Bottom), false),
                    new LineSegment(new Point(r.Left + r.Width * 0.05, r.Bottom), false)
                }, true) }),
                Fill = new LinearGradientBrush(Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0x16, 255, 255, 255), 0),
                Clip = new RectangleGeometry(r, 16, 16)
            };
            _shine.Children.Add(glare);
            _shine.Children.Add(new Path { Data = new LineGeometry(new Point(r.Left + 20, r.Top + 1.5), new Point(r.Right - 20, r.Top + 1.5)), Stroke = B("#60FFFFFF"), StrokeThickness = 1 });
        }

        void Chrome(Canvas c, Geometry g, string[] metal, double angle, Transform tr = null)
        {
            var p = new Path
            {
                Data = g, Fill = Metal(metal[0], metal[1], metal[2], angle),
                Stroke = B("#50FFFFFF"), StrokeThickness = 0.8,
                Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 5, Direction = 290, Opacity = 0.75 },
                RenderTransform = tr
            };
            c.Children.Add(p);
        }

        void Flame(Canvas c, Point b, double h, double w, double phase, double tilt, Brush fill = null)
        {
            var path = new Path { Fill = fill ?? FlameBrush.Value, Opacity = 0.92 };
            c.Children.Add(path);
            _anim.Add(t =>
            {
                double sway = Math.Sin(t * 2.7 + phase) * w * 0.7 + Math.Sin(t * 6.9 + phase * 2) * w * 0.25;
                double hh = h * (0.84 + 0.12 * Math.Sin(t * 4.6 + phase * 1.7) + 0.05 * Math.Sin(t * 11 + phase));
                path.Data = FlameGeo(b, hh, w, sway, tilt);
            });
        }

        static Geometry FlameGeo(Point b, double h, double w, double sway, double tilt)
        {
            // S-shaped tongue: the body bends one way and the tip the other; the tip is very thin
            var tip = new Point(b.X + sway + tilt * h, b.Y - h);
            double mid = -sway * 0.45;
            var sg = new StreamGeometry();
            using (var g = sg.Open())
            {
                g.BeginFigure(new Point(b.X - w / 2, b.Y), true, true);
                g.BezierTo(new Point(b.X - w * 0.62 + mid * 0.3, b.Y - h * 0.2), new Point(b.X - w * 0.12 + mid, b.Y - h * 0.5), new Point(b.X + mid * 0.6 + sway * 0.4 - w * 0.03, b.Y - h * 0.78), true, true);
                g.QuadraticBezierTo(new Point(tip.X - w * 0.02, b.Y - h * 0.93), tip, true, true);
                g.QuadraticBezierTo(new Point(tip.X + w * 0.03, b.Y - h * 0.9), new Point(b.X + mid * 0.6 + sway * 0.4 + w * 0.06, b.Y - h * 0.74), true, true);
                g.BezierTo(new Point(b.X + w * 0.14 + mid, b.Y - h * 0.46), new Point(b.X + w * 0.64 + mid * 0.3, b.Y - h * 0.18), new Point(b.X + w / 2, b.Y), true, true);
                g.QuadraticBezierTo(new Point(b.X, b.Y + w * 0.35), new Point(b.X - w / 2, b.Y), true, true);
            }
            sg.Freeze();
            return sg;
        }

        static readonly Lazy<Brush> FlameBrush = new(() =>
        {
            // One (absolute) gradient shared by all tongues: white-yellow at the base, then orange → red → fades out towards the top
            var b = new LinearGradientBrush(new GradientStopCollection
            {
                new(C("#FFFFF4C8"), 0), new(C("#FFFFC23A"), 0.16), new(C("#F8FF7A12"), 0.4), new(C("#C0E8360A"), 0.66), new(C("#00901000"), 1)
            }, new Point(0, 610), new Point(0, 170)) { MappingMode = BrushMappingMode.Absolute };
            b.Freeze(); return b;
        });

        // Small fire on the label: each tongue fades over its own length
        static readonly Lazy<Brush> SmallFlame = new(() =>
        {
            var b = new LinearGradientBrush(new GradientStopCollection
            {
                new(C("#FFFFF0B0"), 0), new(C("#FFFFA030"), 0.3), new(C("#C0E8400A"), 0.7), new(C("#00A01000"), 1)
            }, new Point(0.5, 1), new Point(0.5, 0));
            b.Freeze(); return b;
        });

        void Embers(Random rnd, int n, double x0, double w, double yStart, double speed)
        {
            for (int i = 0; i < n; i++)
            {
                var e = new Ellipse { Width = 2 + rnd.NextDouble() * 3, Height = 2 + rnd.NextDouble() * 3, Fill = B(rnd.Next(2) == 0 ? "#FFFFC060" : "#FFFF7A20") };
                _fx.Children.Add(e);
                double ph = rnd.NextDouble(), x = x0 + rnd.NextDouble() * w, spd = 0.25 + rnd.NextDouble() * 0.35, span = yStart - 40;
                _anim.Add(t =>
                {
                    double life = (t * spd + ph) % 1;
                    Canvas.SetLeft(e, x + Math.Sin(t * 2.3 + ph * 9) * 10 + life * 30);
                    Canvas.SetTop(e, yStart - life * Math.Min(span, speed * 4));
                    e.Opacity = Math.Sin(life * Math.PI);
                });
            }
        }

        void Leaf(Canvas c, Point p, double size, double rot, Brush fill)
        {
            // Ivy leaf: heart-shaped base, three wide pointed lobes (the middle one long), shallow notches.
            // Half outline (right side, tip up), then mirrored. Unit: leaf length.
            var half = new[]
            {
                (0.00, -1.00), (0.14, -0.78), (0.26, -0.56), (0.34, -0.46), (0.52, -0.50), (0.74, -0.46),
                (0.68, -0.30), (0.62, -0.12), (0.48, 0.04), (0.30, 0.12), (0.12, 0.10)
            };
            var outline = half.Select(h => new Point(h.Item1, h.Item2))
                .Concat(new[] { new Point(0, 0.0) })
                .Concat(half.Reverse().Select(h => new Point(-h.Item1, h.Item2)).SkipLast(1))
                .Select(q => new Point(p.X + q.X * size * 1.1, p.Y + (q.Y + 0.42) * size * 1.15)).ToList();
            var g = ClosedSpline(outline);
            var tr = new RotateTransform(rot, p.X, p.Y);
            c.Children.Add(new Path { Data = g, Fill = fill, Stroke = B("#A06A3E08"), StrokeThickness = 0.8, RenderTransform = tr });
            // veins: from the stem point to the tips of the three lobes
            var stem = new Point(p.X, p.Y + 0.42 * size * 1.15);
            var veins = new GeometryGroup();
            foreach (var (vx, vy) in new[] { (0.0, -0.92), (0.66, -0.44), (-0.66, -0.44), (0.42, 0.0), (-0.42, 0.0) })
                veins.Children.Add(new LineGeometry(stem, new Point(p.X + vx * size * 1.1 * 0.85, p.Y + (vy + 0.42) * size * 1.15 * 0.9)));
            c.Children.Add(new Path { Data = veins, Stroke = B("#906A3E08"), StrokeThickness = 0.9, RenderTransform = tr });
        }

        // ---------- Geometry ----------

        static Vector Dir(double deg) { double a = deg * Math.PI / 180; return new Vector(Math.Cos(a), Math.Sin(a)); }
        static double Deg(Vector v) => Math.Atan2(v.Y, v.X) * 180 / Math.PI;
        static Point Polar(Point c, double r, double rad) => new(c.X + Math.Cos(rad) * r, c.Y + Math.Sin(rad) * r);

        static Point Bez(Point a, Point c, Point b, double t) => new(
            (1 - t) * (1 - t) * a.X + 2 * (1 - t) * t * c.X + t * t * b.X,
            (1 - t) * (1 - t) * a.Y + 2 * (1 - t) * t * c.Y + t * t * b.Y);
        static Vector BezT(Point a, Point c, Point b, double t) => 2 * (1 - t) * (c - a) + 2 * t * (b - c);

        /// <summary>Curved spike with a sharp tip.</summary>
        static void Spike(StreamGeometryContext g, Point p0, double dirDeg, double len, double w0, double bend)
        {
            const int N = 18;
            var d = Dir(dirDeg);
            var n = new Vector(-d.Y, d.X);
            var left = new List<Point>(); var right = new List<Point>();
            for (int i = 0; i <= N; i++)
            {
                double t = (double)i / N;
                var P = p0 + d * len * t + n * bend * len * t * t;
                var T = d * len + n * 2 * bend * len * t;
                T.Normalize();
                var nn = new Vector(-T.Y, T.X);
                double w = w0 * 0.5 * Math.Pow(1 - t, 1.15);
                left.Add(P + nn * w); right.Add(P - nn * w);
            }
            right.Reverse();
            g.BeginFigure(left[0], true, true);
            g.PolyLineTo(left.Skip(1).Concat(right.Skip(1)).ToList(), true, true);
        }

        /// <summary>Curved blade, pointed at both ends and thick in the middle.</summary>
        static void Blade(StreamGeometryContext g, Point a, Point c, Point b, double w)
        {
            const int N = 30;
            var left = new List<Point>(); var right = new List<Point>();
            for (int i = 0; i <= N; i++)
            {
                double t = (double)i / N;
                var P = Bez(a, c, b, t);
                var T = BezT(a, c, b, t);
                T.Normalize();
                var nn = new Vector(-T.Y, T.X);
                double ww = w * 0.5 * Math.Pow(Math.Sin(Math.PI * t), 0.75);
                left.Add(P + nn * ww); right.Add(P - nn * ww);
            }
            right.Reverse();
            g.BeginFigure(left[0], true, true);
            g.PolyLineTo(left.Skip(1).Concat(right.Skip(1)).ToList(), true, true);
        }

        /// <summary>Chrome "tribal" ornament: a main blade with curved spikes growing out of it.</summary>
        static Geometry Tribal(Random rnd, Point o, double dir, double s)
        {
            var sg = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var g = sg.Open())
            {
                double len = 300 * s;
                var d = Dir(dir);
                var n = new Vector(-d.Y, d.X);
                var a = o - d * len * 0.2;
                var b = o + d * len * 0.8;
                var ctrl = o + d * len * 0.3 + n * (rnd.NextDouble() * 2 - 1) * len * 0.28;
                double w = 34 * s;
                Blade(g, a, ctrl, b, w);
                int k = 5 + rnd.Next(3);
                for (int i = 0; i < k; i++)
                {
                    double t = 0.12 + 0.76 * (i + rnd.NextDouble() * 0.6) / k;
                    var P = Bez(a, ctrl, b, t);
                    double td = Deg(BezT(a, ctrl, b, t));
                    int side = rnd.Next(2) == 0 ? -1 : 1;
                    double ang = td + side * (28 + rnd.NextDouble() * 52);
                    double sl = len * (0.18 + rnd.NextDouble() * 0.3);
                    double lw = w * Math.Pow(Math.Sin(Math.PI * t), 0.75) * 0.95;
                    double bend = side * (0.12 + rnd.NextDouble() * 0.35);
                    Spike(g, P, ang, sl, lw, bend);
                    if (rnd.NextDouble() < 0.55)
                    {
                        var mid = P + Dir(ang) * sl * 0.42 + new Vector(-Dir(ang).Y, Dir(ang).X) * bend * sl * 0.18;
                        Spike(g, mid, ang - side * (35 + rnd.NextDouble() * 30), sl * 0.45, lw * 0.5, -side * 0.3);
                    }
                }
                var endT = BezT(a, ctrl, b, 0.97);
                Spike(g, Bez(a, ctrl, b, 0.9), Deg(endT) + 25, len * 0.16, w * 0.35, 0.6);
                var startT = BezT(a, ctrl, b, 0.03);
                Spike(g, Bez(a, ctrl, b, 0.1), Deg(startT) + 180 - 25, len * 0.14, w * 0.35, -0.6);
            }
            sg.Freeze();
            return sg;
        }

        static Geometry Heart(Point c, double size)
        {
            var pts = new List<Point>();
            for (int i = 0; i < 80; i++)
            {
                double t = i * Math.PI * 2 / 80;
                double x = 16 * Math.Pow(Math.Sin(t), 3);
                double y = 13 * Math.Cos(t) - 5 * Math.Cos(2 * t) - 2 * Math.Cos(3 * t) - Math.Cos(4 * t);
                pts.Add(new Point(c.X + x * size / 32, c.Y - y * size / 32));
            }
            var g = new StreamGeometry();
            using (var ctx = g.Open()) { ctx.BeginFigure(pts[0], true, true); ctx.PolyLineTo(pts.Skip(1).ToList(), true, true); }
            g.Freeze();
            return g;
        }

        static Geometry Sparkle(Point c, double size)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(c.X, c.Y - size), true, true);
                ctx.QuadraticBezierTo(c, new Point(c.X + size, c.Y), true, true);
                ctx.QuadraticBezierTo(c, new Point(c.X, c.Y + size), true, true);
                ctx.QuadraticBezierTo(c, new Point(c.X - size, c.Y), true, true);
                ctx.QuadraticBezierTo(c, new Point(c.X, c.Y - size), true, true);
            }
            g.Freeze();
            return g;
        }

        static Geometry Diamond(Point c, double r)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(c.X, c.Y - r), true, true);
                ctx.PolyLineTo(new[] { new Point(c.X + r, c.Y), new Point(c.X, c.Y + r), new Point(c.X - r, c.Y) }, true, true);
            }
            g.Freeze();
            return g;
        }

        /// <summary>Eight-pointed (Seljuk) star.</summary>
        static Geometry Star8(Point c, double r)
        {
            var pts = new List<Point>();
            for (int i = 0; i < 16; i++) pts.Add(Polar(c, i % 2 == 0 ? r : r * 0.74, i * Math.PI / 8 - Math.PI / 2));
            var g = new StreamGeometry();
            using (var ctx = g.Open()) { ctx.BeginFigure(pts[0], true, true); ctx.PolyLineTo(pts.Skip(1).ToList(), true, true); }
            g.Freeze();
            return g;
        }

        static Geometry Arc(Point c, double r, double startDeg, double sweepDeg)
        {
            double a0 = startDeg * Math.PI / 180, a1 = (startDeg + sweepDeg) * Math.PI / 180;
            var fig = new PathFigure { StartPoint = Polar(c, r, a0) };
            fig.Segments.Add(new ArcSegment(Polar(c, r, a1), new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise, true));
            var g = new PathGeometry(new[] { fig });
            g.Freeze();
            return g;
        }

        static Geometry Spline(Point[] pts)
        {
            var fig = new PathFigure { StartPoint = pts[0] };
            for (int i = 1; i < pts.Length; i++)
            {
                var p0 = pts[Math.Max(0, i - 2)]; var p1 = pts[i - 1]; var p2 = pts[i]; var p3 = pts[Math.Min(pts.Length - 1, i + 1)];
                var c1 = p1 + (p2 - p0) / 6; var c2 = p2 - (p3 - p1) / 6;
                fig.Segments.Add(new BezierSegment(c1, c2, p2, true));
            }
            var g = new PathGeometry(new[] { fig });
            g.Freeze();
            return g;
        }

        /// <summary>Closed smooth curve through the points (Catmull-Rom).</summary>
        static Geometry ClosedSpline(IList<Point> pts)
        {
            int n = pts.Count;
            var fig = new PathFigure { StartPoint = pts[0], IsClosed = true, IsFilled = true };
            for (int i = 0; i < n; i++)
            {
                var p0 = pts[(i - 1 + n) % n]; var p1 = pts[i]; var p2 = pts[(i + 1) % n]; var p3 = pts[(i + 2) % n];
                fig.Segments.Add(new BezierSegment(p1 + (p2 - p0) / 6, p2 - (p3 - p1) / 6, p2, true));
            }
            var g = new PathGeometry(new[] { fig });
            g.Freeze();
            return g;
        }

        static double[] Smooth(Random rnd, int n, int passes)
        {
            var a = new double[n];
            for (int i = 0; i < n; i++) a[i] = rnd.NextDouble() < 0.05 ? 1 : rnd.NextDouble() * 0.15;
            for (int p = 0; p < passes; p++)
            {
                var b = new double[n];
                for (int i = 0; i < n; i++) b[i] = (a[(i + n - 1) % n] + a[i] * 2 + a[(i + 1) % n]) / 4;
                a = b;
            }
            double max = a.Max();
            return a.Select(x => x / max - 0.15).ToArray();
        }

        // ---------- Placement helpers ----------

        static T At<T>(Canvas c, T e, double x, double y) where T : UIElement
        {
            Canvas.SetLeft(e, x); Canvas.SetTop(e, y);
            c.Children.Add(e);
            return e;
        }

        static Ellipse Circle(Canvas c, Point p, double r, Brush fill, Brush stroke = null, double th = 0)
            => At(c, new Ellipse { Width = 2 * r, Height = 2 * r, Fill = fill, Stroke = stroke, StrokeThickness = th }, p.X - r, p.Y - r);

        static TextBlock Text(Canvas c, string s, double x, double y, double size, Brush fg, string font, FontWeight weight, double width = double.NaN, TextAlignment align = TextAlignment.Left)
            => At(c, new TextBlock
            {
                Text = s ?? "", FontSize = size, Foreground = fg, FontFamily = new FontFamily(font), FontWeight = weight,
                Width = width, TextAlignment = align, TextTrimming = TextTrimming.CharacterEllipsis
            }, x, y);

        /// <summary>Text along a circle (the print on the disc; makes the motion visible while it spins).</summary>
        static void ArcText(Canvas c, string text, Point center, double r, double size, Brush fg, double startDeg, string font, bool fill = false)
        {
            if (string.IsNullOrWhiteSpace(text.Replace("•", "").Replace("·", ""))) return;
            var tf = new Typeface(font);
            var ff = new FontFamily(font);
            double ang = startDeg;
            string s = text;
            int guard = 0;
            while (guard++ < 400)
            {
                foreach (char ch in s)
                {
                    var ft = new FormattedText(ch.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, size, fg, 1.0);
                    double w = Math.Max(ft.WidthIncludingTrailingWhitespace, size * 0.3);
                    double da = w / r * 180 / Math.PI;
                    if (ang + da - startDeg > 356) return;
                    double a = (ang + da / 2) * Math.PI / 180;
                    var pos = new Point(center.X + Math.Sin(a) * r, center.Y - Math.Cos(a) * r);
                    var tb = new TextBlock
                    {
                        Text = ch.ToString(), FontFamily = ff, FontSize = size, Foreground = fg,
                        Width = w, Height = size * 1.35, TextAlignment = TextAlignment.Center,
                        RenderTransform = new RotateTransform(ang + da / 2, w / 2, size * 0.68)
                    };
                    At(c, tb, pos.X - w / 2, pos.Y - size * 0.68);
                    ang += da;
                }
                if (!fill) return;
            }
        }

        // ---------- Color ----------

        static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        static Color A(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
        static SolidColorBrush B(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }

        /// <summary>Uppercases text containing Turkish characters with Turkish rules (i→İ), other text with English rules.</summary>
        static string Upper(string s)
        {
            s ??= "";
            bool tr = s.IndexOfAny("ğĞıİşŞ".ToCharArray()) >= 0;
            return s.ToUpper(tr ? new CultureInfo("tr-TR") : CultureInfo.InvariantCulture);
        }
        static string Trim(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length <= n ? s : s[..(n - 1)] + "…";
        static string FirstWord(string s) => string.IsNullOrWhiteSpace(s) ? "♪" : s.Split(',', '&')[0].Trim();

        /// <summary>Shiny metal gradient (chrome / gold / copper).</summary>
        static Brush Metal(string dark, string mid, string light, double angle)
        {
            var d = Dir(angle) * 0.5;
            var b = new LinearGradientBrush { StartPoint = new Point(0.5 - d.X, 0.5 - d.Y), EndPoint = new Point(0.5 + d.X, 0.5 + d.Y) };
            Color k = C(dark), m = C(mid), l = C(light);
            foreach (var (col, off) in new[] { (m, 0.0), (l, 0.12), (k, 0.27), (m, 0.38), (Colors.White, 0.47), (l, 0.53), (k, 0.7), (m, 0.84), (l, 1.0) })
                b.GradientStops.Add(new GradientStop(col, off));
            b.Freeze();
            return b;
        }

        static Brush Marble(string a, string b, string c)
        {
            var br = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            foreach (var (col, off) in new[] { (C(c), 0.0), (C(a), 0.2), (C(b), 0.42), (C(c), 0.55), (C(a), 0.7), (C(b), 0.9), (C(a), 1.0) })
                br.GradientStops.Add(new GradientStop(col, off));
            br.Freeze();
            return br;
        }

        // ---------- Generated textures ----------

        static readonly Lazy<BitmapSource> RainbowBmp = new(() => MakeSheen(1.0, 2.2, 0.85));
        static readonly Lazy<BitmapSource> HoloBmp = new(() => MakeSheen(1.4, 3.5, 0.7, extra: true));
        static readonly Lazy<BitmapSource> MonoSheenBmp = new(() => MakeSheen(0.9, 0, 0));
        static readonly Lazy<BitmapSource> LiquidBmp = new(MakeLiquid);
        static readonly Lazy<BitmapSource> BrushedBmp = new(MakeBrushed);

        static double Sm(double a, double b, double x) { double t = Math.Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }

        static (double R, double G, double B) Hsv(double h, double s, double v)
        {
            h = (h % 1 + 1) % 1 * 6;
            int i = (int)Math.Floor(h);
            double f = h - i, p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f));
            return i switch { 0 => (v, t, p), 1 => (q, v, p), 2 => (p, v, t), 3 => (p, q, v), 4 => (t, p, v), _ => (v, p, q) };
        }

        static BitmapSource Create(int n, Func<double, double, double, double, (double R, double G, double B, double A)> f)
        {
            var px = new byte[n * n * 4];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    double dx = (x + 0.5) / n * 2 - 1, dy = (y + 0.5) / n * 2 - 1;
                    double rr = Math.Sqrt(dx * dx + dy * dy);
                    if (rr > 1) continue;
                    var (r, g, b, a) = f(dx, dy, rr, Math.Atan2(dy, dx));
                    a = Math.Clamp(a, 0, 1);
                    int i = (y * n + x) * 4;
                    px[i] = (byte)(Math.Clamp(b, 0, 1) * a * 255);
                    px[i + 1] = (byte)(Math.Clamp(g, 0, 1) * a * 255);
                    px[i + 2] = (byte)(Math.Clamp(r, 0, 1) * a * 255);
                    px[i + 3] = (byte)(a * 255);
                }
            var bmp = BitmapSource.Create(n, n, 96, 96, PixelFormats.Pbgra32, null, px, n * 4);
            bmp.Freeze();
            return bmp;
        }

        /// <summary>Rainbow reflection on the CD surface (two opposite wedges of light).</summary>
        static BitmapSource MakeSheen(double strength, double hueSpread, double sat, bool extra = false) => Create(420, (dx, dy, rr, ang) =>
        {
            double s1 = Math.Pow(Math.Max(0, Math.Cos(2 * (ang - 0.55))), 9);
            double s2 = Math.Pow(Math.Max(0, Math.Cos(2 * (ang + 0.95))), 24) * 0.6;
            double s3 = extra ? Math.Pow(Math.Max(0, Math.Cos(3 * (ang + 0.2))), 14) * 0.5 : 0;
            double inner = Sm(0.33, 0.39, rr) * (1 - Sm(0.975, 1.0, rr));
            double s = (s1 + s2 + s3) * strength * inner;
            var (r, g, b) = Hsv(rr * hueSpread + ang * 0.06 + 0.1, sat, 1);
            double white = Math.Pow(Math.Max(0, Math.Cos(2 * (ang - 0.55) + 0.2)), 70) * 0.75 * inner;
            double a = s * 0.85 + white;
            if (a <= 0.001) return (0, 0, 0, 0);
            double k = s * 0.85 / a;
            return (r * k + (1 - k), g * k + (1 - k), b * k + (1 - k), a);
        });

        /// <summary>Iridescent lines that flow like liquid.</summary>
        static BitmapSource MakeLiquid() => Create(420, (x, y, rr, ang) =>
        {
            double f = Math.Sin(5.0 * x + 2.4 * Math.Sin(3.1 * y + 1.7 * Math.Sin(2.3 * x)))
                       + 0.7 * Math.Sin(4.2 * y + 2.0 * Math.Sin(3.7 * x + 0.5));
            double band = Math.Abs(Math.Sin(f * 2.6));
            double line = Math.Pow(1 - band, 5);
            var (r, g, b) = Hsv(f * 0.18 + 0.55, 0.5, 1);
            double edge = Sm(0.3, 0.37, rr) * (1 - Sm(0.965, 1.0, rr));
            double a = (line * 0.85 + 0.07) * edge;
            return (r * 0.6 + 0.4, g * 0.6 + 0.4, b * 0.6 + 0.4, a);
        });

        /// <summary>Brushed steel (circular lines).</summary>
        static BitmapSource MakeBrushed()
        {
            var rnd = new Random(42);
            int m = 2048;
            var noise = new double[m];
            for (int i = 0; i < m; i++) noise[i] = rnd.NextDouble();
            for (int p = 0; p < 2; p++)
            {
                var b = new double[m];
                for (int i = 0; i < m; i++) b[i] = (noise[(i + m - 1) % m] + noise[i] + noise[(i + 1) % m]) / 3;
                noise = b;
            }
            return Create(512, (x, y, rr, ang) =>
            {
                int idx = (int)((ang + Math.PI) / (2 * Math.PI) * m) % m;
                double g = 0.42 + noise[idx] * 0.3 + 0.04 * Math.Sin(rr * 300);
                return (g, g, g * 1.02, 1);
            });
        }
    }
}
