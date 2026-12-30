using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace PcDeck.Controls
{
    // Klavye ışık modunun animasyonlu önizlemesi (75% düzen, beyaz ışık).
    public sealed class KbPreview : FrameworkElement
    {
        public int Mode { get; set; } = 1;
        public int Level { get; set; } = 4;   // 0 = kapalı, 1..4
        public int Speed { get; set; } = 4;   // 1..5
        public bool Animate { get; set; } = true;
        public double KeyRadius { get; set; } = 2.5;

        // Satır satır tuş genişlikleri (birim); her satır 15 birim
        static readonly double[][] Rows =
        {
            new double[] { 1,1,1,1,1,1,1,1,1,1,1,1,1,1,1 },
            new double[] { 1.5,1,1,1,1,1,1,1,1,1,1,1,1,1.5 },
            new double[] { 1.75,1,1,1,1,1,1,1,1,1,1,1,2.25 },
            new double[] { 2.25,1,1,1,1,1,1,1,1,1,1,1.75,1 },
            new double[] { 1.25,1.25,1.25,6.25,1,1,1,1,1 },
        };

        struct KeyInfo { public double X0, W, Cx, Cy; public int Row, Idx, N; public bool Edge, Wasd; }
        static readonly List<KeyInfo> Keys = BuildKeys();

        static List<KeyInfo> BuildKeys()
        {
            var list = new List<KeyInfo>();
            for (int r = 0; r < Rows.Length; r++)
            {
                double x = 0;
                for (int i = 0; i < Rows[r].Length; i++)
                {
                    double w = Rows[r][i];
                    bool wasd = (r == 1 && i == 2) || (r == 2 && i is 1 or 2 or 3) || (r == 3 && i == 12) || (r == 4 && i >= 6);
                    list.Add(new KeyInfo
                    {
                        X0 = x, W = w, Cx = (x + w / 2) / 15.0, Cy = (r + 0.5) / 5.0, Row = r, Idx = i, N = list.Count,
                        Edge = r == 0 || r == 4 || i == 0 || i == Rows[r].Length - 1, Wasd = wasd
                    });
                    x += w;
                }
            }
            return list;
        }

        // ---------- ortak animasyon saati ----------
        static readonly List<WeakReference<KbPreview>> Live = new();
        static DispatcherTimer _clock;
        static readonly DateTime T0 = DateTime.Now;

        public KbPreview()
        {
            Loaded += (_, _) =>
            {
                Live.Add(new WeakReference<KbPreview>(this));
                if (_clock == null)
                {
                    _clock = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
                    _clock.Tick += (_, _) =>
                    {
                        for (int i = Live.Count - 1; i >= 0; i--)
                        {
                            if (!Live[i].TryGetTarget(out var p) || !p.IsLoaded) { Live.RemoveAt(i); continue; }
                            if (p.Animate && p.IsVisible) p.InvalidateVisual();
                        }
                        if (Live.Count == 0) { _clock.Stop(); _clock = null; }
                    };
                }
                if (!_clock.IsEnabled) _clock.Start();
            };
            Unloaded += (_, _) => Live.RemoveAll(w => !w.TryGetTarget(out var p) || p == this);
        }

        static readonly Brush[] Shades = MakeShades();
        static Brush[] MakeShades()
        {
            var off = Color.FromRgb(0x2B, 0x2F, 0x3A);
            var on = Color.FromRgb(0xF4, 0xF7, 0xFF);
            var a = new Brush[33];
            for (int i = 0; i <= 32; i++)
            {
                double k = i / 32.0;
                var c = Color.FromRgb((byte)(off.R + (on.R - off.R) * k), (byte)(off.G + (on.G - off.G) * k), (byte)(off.B + (on.B - off.B) * k));
                var b = new SolidColorBrush(c); b.Freeze(); a[i] = b;
            }
            return a;
        }
        static readonly Brush CaseBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1C)));
        static readonly Pen CasePen = FrozenPen(new Pen(new SolidColorBrush(Color.FromRgb(0x30, 0x34, 0x40)), 1));
        static Brush Frozen(Brush b) { b.Freeze(); return b; }
        static Pen FrozenPen(Pen p) { p.Freeze(); return p; }

        protected override void OnRender(DrawingContext dc)
        {
            double W = ActualWidth, H = ActualHeight;
            if (W < 10 || H < 10) return;
            double pad = Math.Max(3, W * 0.025);
            dc.DrawRoundedRectangle(CaseBrush, CasePen, new Rect(0.5, 0.5, W - 1, H - 1), KeyRadius * 2.2, KeyRadius * 2.2);
            double uw = (W - pad * 2) / 15.0, uh = (H - pad * 2) / 5.0, gap = Math.Max(1, uw * 0.12);
            double t = (DateTime.Now - T0).TotalSeconds;
            double lvl = Level <= 0 ? 0 : 0.25 + 0.75 * (Level / 4.0);
            foreach (var k in Keys)
            {
                double v = Level <= 0 ? 0 : Math.Clamp(Value(Mode, k, t, Speed), 0, 1) * lvl;
                var r = new Rect(pad + k.X0 * uw + gap / 2, pad + k.Row * uh + gap / 2, k.W * uw - gap, uh - gap);
                dc.DrawRoundedRectangle(Shades[(int)Math.Round(v * 32)], null, r, KeyRadius, KeyRadius);
            }
        }

        static double Frac(double x) => x - Math.Floor(x);
        static double Comet(double u, double len = 0.22) { double f = Frac(-u); return Math.Max(0, 1 - f / len); }
        static double Hash(int a, int b) { uint h = (uint)(a * 374761393 + b * 668265263); h = (h ^ (h >> 13)) * 1274126177; return (h & 0xFFFF) / 65535.0; }

        static double Value(int mode, KeyInfo k, double t, int speed)
        {
            double sp = 0.35 + 0.25 * (speed - 1);
            double x = k.Cx, y = k.Cy;
            switch (mode)
            {
                case 1: return 1;
                case 2: return k.Wasd ? 1 : 0;
                case 3: return 0.5 - 0.5 * Math.Cos(t * sp * 1.8);
                case 4:
                {
                    double ang = Math.Atan2((y - 0.5) * 0.45, x - 0.5);
                    return Math.Pow(0.5 + 0.5 * Math.Cos(2 * ang - t * sp * 2.2), 3);
                }
                case 5: return 0.5 + 0.5 * Math.Sin(2 * Math.PI * (x - t * sp * 0.3));
                case 6: return Math.Pow(0.5 + 0.5 * Math.Sin(2 * Math.PI * (Math.Abs(x - 0.5) * 2 - t * sp * 0.45)), 2);
                case 7: return Comet(x - t * sp * 0.3, 0.35);
                case 8: return Math.Pow(0.5 + 0.5 * Math.Sin(2 * Math.PI * (Math.Abs(x - 0.5) * 2 + t * sp * 0.45)), 2);
                case 9: case 10: case 11: case 12:
                {
                    double period = 1.1 / (0.6 + sp * 0.4), v = mode == 12 ? 0.45 : 0;
                    int n = (int)Math.Floor(t / period);
                    for (int j = n - 2; j <= n; j++)
                    {
                        var p = Keys[(int)(Hash(j, 7) * Keys.Count) % Keys.Count];
                        double age = t - j * period;
                        if (age < 0) continue;
                        double e = mode switch
                        {
                            10 => p.Row == k.Row ? Math.Max(0, 1 - age * 1.4) : 0,
                            11 => p.N == k.N ? Math.Max(0, 1 - age * 1.2) : 0,
                            _ => Ring(p, k, age, sp),
                        };
                        v = Math.Max(v, e);
                    }
                    return v;
                }
                case 13: case 14:
                {
                    if (!k.Edge) return 0.05;
                    double ang = Math.Atan2((y - 0.5) * 0.35, x - 0.5) / (2 * Math.PI) + 0.5;
                    double h = t * sp * 0.35 * (mode == 13 ? 1 : -1);
                    return Comet(mode == 13 ? ang - h : -ang + h, 0.3);
                }
                case 15:
                {
                    double d = Math.Min((x + y) / 2, ((1 - x) + (1 - y)) / 2);
                    double p = Frac(t * sp * 0.25) * 0.6;
                    return d < p ? Math.Max(0.25, 1 - (p - d) * 3) : 0;
                }
                case 16:
                {
                    double pos = (k.Row + (k.Row % 2 == 0 ? x : 1 - x)) / 5.0;
                    return Comet(pos - t * sp * 0.12, 0.12);
                }
                case 17:
                {
                    int f = (int)Math.Floor(t * sp * 4);
                    double a = Hash(k.N, f), b = Hash(k.N, f + 1), m = Frac(t * sp * 4);
                    double v = a + (b - a) * m;
                    return v > 0.55 ? (v - 0.55) / 0.45 : 0;
                }
                case 18:
                {
                    double xs = k.Row % 2 == 0 ? x : 1 - x;
                    return Comet(xs - t * sp * 0.3 - k.Row * 0.17, 0.3);
                }
                case 19:
                {
                    double c = t * sp * 0.25;
                    bool left = ((int)Math.Floor(c)) % 2 == 0;
                    double d = left ? (x + y) / 2 : ((1 - x) + y) / 2;
                    double p = Frac(c) * 1.3;
                    return d < p ? Math.Max(0, 1 - (p - d) * 2.2) : 0;
                }
                case 20:
                {
                    double amp = 0.5 + 0.42 * Math.Sin(2 * Math.PI * (x * 1.4 + t * sp * 0.35));
                    return (1 - y) <= amp ? 1 : 0.06;
                }
            }
            return 1;
        }

        static double Ring(KeyInfo p, KeyInfo k, double age, double sp)
        {
            double dx = (k.Cx - p.Cx) * 3, dy = (k.Cy - p.Cy);
            double d = Math.Sqrt(dx * dx + dy * dy);
            double r = age * (0.9 + sp * 0.6);
            return Math.Max(0, 1 - Math.Abs(d - r) * 5) * Math.Max(0, 1 - age * 0.6);
        }
    }
}
