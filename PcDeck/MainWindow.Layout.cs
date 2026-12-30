using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using PcDeck.Services;

namespace PcDeck
{
    // Widget düzeni: 12 sütunlu ızgarada her widget'ın kendi konumu (X/Y) ve boyutu (W/H) vardır; birbirlerini itmezler.
    // Tam ekranda hepsi tek ekranda gösterilir (satır çoksa satırlar basıklaşır).
    // Pencere küçükken (yarım/çeyrek…) sığmazlarsa okuma sırasıyla dizilip sayfalara bölünür (altta sayfa noktaları).
    // Normal modda widget'ın boş bir yerinden tutup sürükleyince bırakılan hücreye taşınır (ya da bırakılan widget'la yer
    // değiştirir); EDIT modunda köşeden boyutlandırılır, sol üstteki kırmızı tuşla kaldırılır, üstteki + ile geri eklenir.
    public partial class MainWindow
    {
        const int Cols = 12;
        const int MaxH = 6;
        const double CellW = 128;  // en küçük sütun genişliği (tasarım birimi)
        const double CellH = 132;  // en küçük satır yüksekliği

        sealed record TileDef(string Id, string Name, string Glyph, string Accent, int W, int H, int MinW, int MinH);

        static readonly TileDef[] TileDefs =
        {
            new("fps", "FPS", "", "AccFps", 2, 2, 2, 2),
            new("ping", "Ping", "", "AccPing", 2, 2, 2, 2),
            new("cpu", "İşlemci", "", "AccCpu", 2, 2, 2, 2),
            new("gpu", "Ekran kartı", "", "AccGpu", 2, 2, 2, 2),
            new("ram", "RAM", "", "AccRam", 2, 2, 2, 2),
            new("temp", "Sıcaklık", "", "AccTemp", 2, 2, 2, 2),
            new("media", "Medya", "", "AccMedia", 5, 2, 4, 2),
            new("volume", "Ses", "", "AccVol", 2, 2, 2, 2),
            new("mic", "Mikrofon", "", "AccMic", 2, 2, 2, 2),
            new("output", "Çıkış cihazı", "", "AccVol", 3, 2, 3, 2),
            new("macros", "Makro tuşları", "", "AccFps", 4, 2, 1, 1),
            new("bright", "Parlaklık", "", "AccBright", 4, 2, 3, 2),
            new("wifi", "Wi-Fi", "", "AccWifi", 2, 2, 2, 2),
            new("bt", "Bluetooth", "", "AccBt", 2, 2, 2, 2),
        };

        sealed class TileHost
        {
            public TileDef Def;
            public Grid Host;
            public Border Tile;
            public Grid Cover;
            public Border Grip;
            public Border Remove;
            public TextBlock SizeText;
            public Button Detach;       // "ayrı pencerede göster"
            public Border Placeholder;  // widget ayrı penceredeyken yerinde duran kutu
            public Border Shown => Placeholder ?? Tile;
        }

        enum DragMode { None, Pending, Move, Resize }

        readonly Dictionary<string, TileHost> _tiles = new();
        readonly Dictionary<string, (int Row, int Col, int W, int H, int Page)> _place = new();
        List<TileLayout> _layout;
        bool _editMode;
        bool _free;  // true: widget'lar kendi konumlarında (tam ekran); false: sırayla dizilmiş, sayfalı
        int _cols = Cols, _rows = MaxH, _page, _pageCount = 1;
        DateTime _lastWheelPage;

        TileHost _press, _dropTarget;
        DragMode _drag;
        Point _pressPt;      // pencere koordinatı
        double _pressScale;  // basıldığı andaki pano → pencere ölçeği
        int _startW, _startH;
        TranslateTransform _dragT;
        Border _ghost;       // sürüklerken bırakılacak yerin önizlemesi
        (int X, int Y, string SwapWith)? _dropCell;

        void InitLayout()
        {
            foreach (var tile in Board.Children.OfType<Border>().ToList())
            {
                var def = TileDefs.FirstOrDefault(d => d.Id == tile.Tag as string);
                if (def == null) continue;
                Board.Children.Remove(tile);
                var h = CreateHost(def, tile);
                _tiles[def.Id] = h;
                Board.Children.Add(h.Host);
            }
            _ghost = new Border
            {
                Margin = new Thickness(6), CornerRadius = new CornerRadius(22), BorderThickness = new Thickness(2),
                IsHitTestVisible = false, Visibility = Visibility.Collapsed
            };
            Panel.SetZIndex(_ghost, 50);
            Board.Children.Add(_ghost);
            Board.MouseWheel += Board_Wheel;
            _layout = MergeLayout(_settings.Layout, _settings.LayoutVersion);
            _settings.Layout = _layout;
            _settings.LayoutVersion = 2;
            ApplyLayout();
        }

        // ---------- Konum yardımcıları (tam ekran ızgarası) ----------

        static bool Overlap(TileLayout a, int x, int y, int w, int h) => a.X < x + w && x < a.X + a.W && a.Y < y + h && y < a.Y + a.H;

        static (int X, int Y) FindFree(IEnumerable<TileLayout> others, int w, int h)
        {
            var list = others.ToList();
            for (int y = 0; ; y++)
                for (int x = 0; x + w <= Cols; x++)
                    if (!list.Any(o => Overlap(o, x, y, w, h))) return (x, y);
        }

        /// <summary>Verilen alan başka bir görünür widget'la çakışıyor mu (ya da ızgaradan taşıyor mu)?</summary>
        bool Collides(string id, int x, int y, int w, int h, string ignore = null) =>
            x < 0 || y < 0 || x + w > Cols ||
            _layout.Any(l => !l.Hidden && l.Id != id && l.Id != ignore && Overlap(l, x, y, w, h));

        /// <summary>Listeyi sırayla, ilk boş yere yerleştirir (eski düzenleri ve varsayılanı konumlandırmak için).</summary>
        static void AutoPlace(List<TileLayout> list)
        {
            var placed = new List<TileLayout>();
            foreach (var l in list.Where(l => !l.Hidden))
            {
                (l.X, l.Y) = FindFree(placed, l.W, l.H);
                placed.Add(l);
            }
        }

        static List<TileLayout> DefaultLayout()
        {
            var list = TileDefs.Select(d => new TileLayout { Id = d.Id, W = d.W, H = d.H }).ToList();
            AutoPlace(list);
            return list;
        }

        static List<TileLayout> MergeLayout(List<TileLayout> saved, int version)
        {
            if (saved == null || saved.Count == 0) return DefaultLayout();
            var list = new List<TileLayout>();
            foreach (var l in saved)
            {
                var def = TileDefs.FirstOrDefault(d => d.Id == l?.Id);
                if (def == null || list.Any(x => x.Id == def.Id)) continue;
                list.Add(new TileLayout
                {
                    Id = def.Id, X = Math.Max(0, l.X), Y = Math.Max(0, l.Y),
                    W = Math.Clamp(l.W, def.MinW, Cols), H = Math.Clamp(l.H, def.MinH, MaxH), Hidden = l.Hidden
                });
            }
            if (version < 2)
            {
                // Sonradan eklenen mikrofon: eski varsayılan düzende sesin yanına sığdır
                if (!list.Any(x => x.Id == "mic"))
                {
                    int vol = list.FindIndex(x => x.Id == "volume");
                    var media = list.FirstOrDefault(x => x.Id == "media");
                    var output = list.FirstOrDefault(x => x.Id == "output");
                    if (media is { W: 6 } && output is { W: 4 }) { media.W = 5; output.W = 3; }
                    list.Insert(vol >= 0 ? vol + 1 : list.Count, new TileLayout { Id = "mic", W = 2, H = 2 });
                }
                AutoPlace(list); // eski sıralı düzen bir kez konumlara çevrilir (görünüm aynı kalır)
            }
            else
            {
                // Bozuk/çakışan kayıtları düzelt
                var ok = new List<TileLayout>();
                foreach (var l in list.Where(l => !l.Hidden))
                {
                    if (l.X + l.W > Cols) l.X = Cols - l.W;
                    if (ok.Any(o => Overlap(o, l.X, l.Y, l.W, l.H))) (l.X, l.Y) = FindFree(ok, l.W, l.H);
                    ok.Add(l);
                }
            }
            // Yeni widget'lar ilk boş yere
            foreach (var def in TileDefs.Where(d => !list.Any(x => x.Id == d.Id)))
            {
                var l = new TileLayout { Id = def.Id, W = def.W, H = def.H };
                (l.X, l.Y) = FindFree(list.Where(x => !x.Hidden), l.W, l.H);
                list.Add(l);
            }
            return list;
        }

        TileLayout LayoutOf(string id) => _layout.First(l => l.Id == id);

        /// <summary>Makro ızgarasının o anki (ekrana sığdırılmış) boyutu.</summary>
        (int W, int H) MacroSize()
        {
            if (_widgets.TryGetValue("macros", out var w)) return (w.Info.CellsW, w.Info.CellsH);
            if (_place.TryGetValue("macros", out var p)) return (p.W, p.H);
            var l = LayoutOf("macros");
            return (l.W, l.H);
        }

        (double W, double H) BoardArea()
        {
            double w = double.IsNaN(Root.Width) ? 1600 : Root.Width;
            double h = double.IsNaN(Root.Height) ? 900 : Root.Height;
            return (w - 40 + 12, h - 34 - 62);
        }

        // ---------- Yerleşim ----------

        /// <summary>Küçük pencere: widget'ları okuma sırasıyla (üstten alta, soldan sağa) sayfa sayfa dizer.</summary>
        int Pack(int cols, int rows)
        {
            _place.Clear();
            var pages = new List<bool[,]>();
            foreach (var l in _layout.Where(l => !l.Hidden && _tiles.ContainsKey(l.Id)).OrderBy(l => l.Y).ThenBy(l => l.X))
            {
                int w = Math.Min(l.W, cols), h = Math.Min(l.H, rows);
                for (int p = 0; ; p++)
                {
                    if (p == pages.Count) pages.Add(new bool[rows, cols]);
                    var occ = pages[p];
                    int fr = -1, fc = -1;
                    for (int r = 0; r + h <= rows && fr < 0; r++)
                        for (int c = 0; c + w <= cols; c++)
                        {
                            bool free = true;
                            for (int y = r; y < r + h && free; y++)
                                for (int x = c; x < c + w; x++) if (occ[y, x]) { free = false; break; }
                            if (free) { fr = r; fc = c; break; }
                        }
                    if (fr < 0) continue;
                    for (int y = fr; y < fr + h; y++) for (int x = fc; x < fc + w; x++) occ[y, x] = true;
                    _place[l.Id] = (fr, fc, w, h, p);
                    break;
                }
            }
            return Math.Max(1, pages.Count);
        }

        void ApplyLayout()
        {
            var (bw, bh) = BoardArea();
            int cols = Math.Clamp((int)Math.Floor(bw / CellW), 2, Cols);
            int cap = Math.Clamp((int)Math.Floor(bh / CellH), 2, MaxH);
            var visible = _layout.Where(l => !l.Hidden && _tiles.ContainsKey(l.Id)).ToList();
            int used = visible.Count == 0 ? 0 : visible.Max(l => l.Y + l.H);
            int rows, pages = 1;

            // Tam ekranda (ya da kendi düzeni zaten sığıyorsa) herkes kendi yerinde, tek sayfa
            _free = IsFullMode || (cols == Cols && used <= cap);
            if (_free)
            {
                cols = Cols;
                rows = Math.Max(cap, used); // fazla satır varsa satırlar basıklaşır, sayfa yok
                _place.Clear();
                foreach (var l in visible) _place[l.Id] = (l.Y, l.X, l.W, l.H, 0);
            }
            else
            {
                rows = cap;
                pages = Pack(cols, rows);
                if (pages > 1)
                {
                    // Sayfa noktalarına yer aç
                    int r2 = Math.Clamp((int)Math.Floor((bh - 30) / CellH), 2, MaxH);
                    if (r2 != rows) { rows = r2; pages = Pack(cols, rows); }
                }
                // Kullanılmayan alt satırları at: widget'lar yüksekliği doldursun (en fazla %50 uzayarak).
                // EDIT modunda tam kapasite kalır ki widget'lar büyütülebilsin.
                if (!_editMode)
                {
                    int u = _place.Count == 0 ? rows : _place.Values.Max(p => p.Row + p.H);
                    while (u < rows && (bh - (pages > 1 ? 30 : 0)) / u > CellH * 1.5) u++;
                    rows = Math.Max(2, Math.Min(rows, u));
                }
            }
            _cols = cols; _rows = rows; _pageCount = pages;
            _page = Math.Clamp(_page, 0, pages - 1);

            if (Board.ColumnDefinitions.Count != cols)
            {
                Board.ColumnDefinitions.Clear();
                for (int c = 0; c < cols; c++) Board.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }
            if (Board.RowDefinitions.Count != rows)
            {
                Board.RowDefinitions.Clear();
                for (int r = 0; r < rows; r++) Board.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            }

            foreach (var t in _tiles.Values)
            {
                if (_place.TryGetValue(t.Def.Id, out var p))
                {
                    Grid.SetRow(t.Host, p.Row);
                    Grid.SetColumn(t.Host, p.Col);
                    Grid.SetColumnSpan(t.Host, p.W);
                    Grid.SetRowSpan(t.Host, p.H);
                    t.SizeText.Text = $"{p.W} × {p.H}";
                }
            }
            UpdatePageVisibility();

            var (mw, mh) = MacroSize();
            if (mw != _macroCols || mh != _macroRows) BuildMacros();
            UpdateValueScale();
        }

        // Büyük (3+ satır) kutularda ana sayı da büyüsün
        void UpdateValueScale()
        {
            var map = new (string Id, FrameworkElement Value)[]
            {
                ("fps", FpsValue), ("ping", PingValue), ("cpu", CpuValue), ("gpu", GpuValue), ("ram", RamValue),
                ("volume", VolValue), ("mic", MicValue), ("temp", CpuTempValue), ("temp", GpuTempValue),
            };
            foreach (var (id, v) in map)
            {
                if (v?.Parent is not FrameworkElement host) continue;
                double s = 1;
                // Ayrı penceredeki widget panelin düzeninden (oyun modu, pencere boyutu) etkilenmez
                if (_widgets.TryGetValue(id, out var win))
                    s = win.Info.CellsH >= 3 ? (win.Info.CellsW >= 4 ? 1.7 : 1.45) : 1;
                else if (_place.TryGetValue(id, out var p))
                {
                    double h = p.H * (_free ? 6.0 / _rows : 1);  // basık satırlar sayılmaz
                    s = h >= 3 ? (p.W >= 4 ? 1.7 : 1.45) : 1;
                }
                host.LayoutTransform = s == 1 ? Transform.Identity : new ScaleTransform(s, s);
                // Geniş sıcaklık kutusunda etiket ve fan yazısı da büyüsün
                if (id == "temp" && (v == CpuTempValue ? CpuFanText : GpuFanText).Parent is FrameworkElement side)
                    side.LayoutTransform = s > 1.5 ? new ScaleTransform(1.35, 1.35) : Transform.Identity;
                if (id == "ping") SpeedRow.LayoutTransform = s > 1.5 ? new ScaleTransform(1.5, 1.5) : Transform.Identity;
            }
        }

        void UpdatePageVisibility()
        {
            foreach (var t in _tiles.Values)
                t.Host.Visibility = _place.TryGetValue(t.Def.Id, out var p) && p.Page == _page ? Visibility.Visible : Visibility.Collapsed;

            PageDots.Children.Clear();
            PageDots.Visibility = _pageCount > 1 ? Visibility.Visible : Visibility.Collapsed;
            if (_pageCount <= 1) return;
            for (int i = 0; i < _pageCount; i++)
            {
                int page = i;
                var dot = new Border
                {
                    Width = 26, Height = 22, Background = Brushes.Transparent, Cursor = Cursors.Hand,
                    ToolTip = $"Sayfa {i + 1}",
                    Child = new Ellipse
                    {
                        Width = 10, Height = 10,
                        Fill = i == _page ? (Brush)FindResource("AccCpu") : new SolidColorBrush(Color.FromRgb(0x3A, 0x3F, 0x4B))
                    }
                };
                dot.MouseLeftButtonUp += (_, _) => SetPage(page);
                PageDots.Children.Add(dot);
            }
        }

        void SetPage(int page)
        {
            page = Math.Clamp(page, 0, _pageCount - 1);
            if (page == _page) return;
            _page = page;
            UpdatePageVisibility();
        }

        void Board_Wheel(object sender, MouseWheelEventArgs e)
        {
            // Kaydırılabilir listeler ve kaydırıcılar olayı kendileri tüketir; boş alanda sayfa değiştir
            if (_pageCount <= 1 || (DateTime.Now - _lastWheelPage).TotalMilliseconds < 350) return;
            _lastWheelPage = DateTime.Now;
            SetPage(_page + (e.Delta < 0 ? 1 : -1));
            e.Handled = true;
        }

        void PageDots_Wheel(object sender, MouseWheelEventArgs e) => Board_Wheel(sender, e);

        // ---------- Widget kabı (EDIT katmanı) ----------

        TileHost CreateHost(TileDef def, Border tile)
        {
            var accent = (Brush)FindResource("AccFps");
            var host = new Grid { Margin = new Thickness(6) };
            host.Children.Add(tile);

            var cover = new Grid
            {
                Visibility = Visibility.Collapsed,
                Background = new SolidColorBrush(Color.FromArgb(0x66, 0x0B, 0x0C, 0x10)),
                Cursor = Cursors.SizeAll
            };
            cover.Children.Add(new Rectangle
            {
                RadiusX = 22, RadiusY = 22,
                Stroke = accent, StrokeThickness = 2,
                StrokeDashArray = new DoubleCollection { 5, 3 },
                IsHitTestVisible = false
            });
            var sizeText = new TextBlock { FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            label.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = "", FontSize = 17, Foreground = accent });
            label.Children.Add(sizeText);
            cover.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x10, 0x12, 0x18)),
                BorderBrush = (Brush)FindResource("TileBorder"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 8, 14, 8),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Child = label
            });
            var grip = new Border
            {
                Width = 44, Height = 44,
                Background = accent,
                CornerRadius = new CornerRadius(14, 0, 22, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Cursor = Cursors.SizeNWSE,
                ToolTip = "Boyutlandır",
                Child = new TextBlock
                {
                    Style = (Style)FindResource("Icon"), Text = "", FontSize = 17,
                    Foreground = (Brush)FindResource("Bg"),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            cover.Children.Add(grip);
            var remove = new Border
            {
                Width = 34, Height = 34,
                CornerRadius = new CornerRadius(17),
                Background = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44)),
                BorderBrush = (Brush)FindResource("Bg"),
                BorderThickness = new Thickness(2),
                Margin = new Thickness(-8, -8, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Cursor = Cursors.Hand,
                ToolTip = "Kaldır",
                Child = new TextBlock
                {
                    Style = (Style)FindResource("Icon"), Text = "", FontSize = 14, FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            cover.Children.Add(remove);
            host.Children.Add(cover);

            var t = new TileHost { Def = def, Host = host, Tile = tile, Cover = cover, Grip = grip, Remove = remove, SizeText = sizeText };
            t.Detach = CreateDetachButton(t);
            host.Children.Insert(1, t.Detach); // düzenleme katmanının altında
            host.PreviewMouseLeftButtonDown += (_, e) => TileDown(t, e);
            host.PreviewMouseMove += (_, e) => TileMove(t, e);
            host.PreviewMouseLeftButtonUp += (_, e) => TileUp(t, e);
            // Olay kabarcıklanır: içteki bir öğenin yakalamayı bırakması sürüklemeyi iptal etmesin
            host.LostMouseCapture += (_, e) => { if (e.OriginalSource == host && _press == t && _drag is DragMode.Move or DragMode.Resize) EndDrag(commit: false); };
            return t;
        }

        /// <summary>Normal modda tıklanabilir/kaydırılabilir öğelerden sürükleme başlatılmaz.</summary>
        static bool IsInteractive(object source, DependencyObject stop)
        {
            var d = source as DependencyObject;
            while (d != null && d != stop)
            {
                if (d is ButtonBase or Slider or Thumb or ScrollBar or TextBoxBase or PasswordBox or ProgressBar) return true;
                d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        // ---------- Sürükleme / boyutlandırma ----------

        void BeginPress(TileHost t, MouseEventArgs e)
        {
            _press = t;
            _pressPt = e.GetPosition(this);
            var tr = Board.TransformToAncestor(this);
            _pressScale = Math.Max(0.01, (tr.Transform(new Point(1, 0)) - tr.Transform(new Point(0, 0))).X);
        }

        /// <summary>Basıldığı yerden bu yana fare ne kadar kaydı (pano birimleriyle).</summary>
        Vector PressDelta(MouseEventArgs e) => (e.GetPosition(this) - _pressPt) / _pressScale;

        double ColW => Board.ActualWidth / _cols;
        double RowH => Board.ActualHeight / _rows;

        void TileDown(TileHost t, MouseButtonEventArgs e)
        {
            if (_drag != DragMode.None) return;
            if (_editMode)
            {
                e.Handled = true;
                if (IsInside(e.OriginalSource, t.Remove)) { RemoveTile(t); return; }
                BeginPress(t, e);
                _drag = IsInside(e.OriginalSource, t.Grip) ? DragMode.Resize : DragMode.Pending;
                var l = LayoutOf(t.Def.Id);
                _startW = l.W; _startH = l.H;
                t.Host.CaptureMouse();
                return;
            }
            if (IsInteractive(e.OriginalSource, t.Host)) return;
            BeginPress(t, e);
            _drag = DragMode.Pending;
        }

        void TileMove(TileHost t, MouseEventArgs e)
        {
            if (_press != t || _drag == DragMode.None) return;
            if (e.LeftButton != MouseButtonState.Pressed) { EndDrag(commit: false); return; }
            var p = e.GetPosition(Board);
            var d = PressDelta(e);

            if (_drag == DragMode.Pending)
            {
                if ((e.GetPosition(this) - _pressPt).Length < 10) return;
                Panel.SetZIndex(t.Host, 100);
                t.Host.Opacity = 0.85;
                t.Host.RenderTransform = _dragT = new TranslateTransform();
                _drag = DragMode.Move;
                // Yakalama anında WPF yeni bir fare hareketi gönderir (bu işleyiciye yeniden girer); hazırlık önce yapıldı
                if (!t.Host.IsMouseCaptured) t.Host.CaptureMouse();
            }

            if (_drag == DragMode.Move && _dragT != null)
            {
                _dragT.X = d.X;
                _dragT.Y = d.Y;
                UpdateDropPreview(t, p, d);
            }
            else if (_drag == DragMode.Resize)
            {
                var l = LayoutOf(t.Def.Id);
                int maxW = _free ? Cols - l.X : Math.Min(_cols, Cols - l.X);
                int w = Math.Clamp(_startW + (int)Math.Round(d.X / ColW), Math.Min(t.Def.MinW, maxW), maxW);
                int h = Math.Clamp(_startH + (int)Math.Round(d.Y / RowH), t.Def.MinH, MaxH);
                // Başka bir widget'a çarpıyorsa o yönde büyümez (diğerleri yerinden oynamaz)
                if (Collides(l.Id, l.X, l.Y, w, h))
                {
                    if (!Collides(l.Id, l.X, l.Y, w, l.H)) h = l.H;
                    else if (!Collides(l.Id, l.X, l.Y, l.W, h)) w = l.W;
                    else { w = l.W; h = l.H; }
                }
                if (w != l.W || h != l.H)
                {
                    l.W = w; l.H = h;
                    ApplyLayout();
                    if (_place.TryGetValue(t.Def.Id, out var np) && np.Page != _page) { _page = np.Page; UpdatePageVisibility(); }
                }
            }
            e.Handled = true;
        }

        /// <summary>Bırakılacak yeri hesaplar ve önizler: boş hücre → taşı, başka widget → (sığarsa) yer değiştir.</summary>
        void UpdateDropPreview(TileHost t, Point p, Vector d)
        {
            var l = LayoutOf(t.Def.Id);
            (int X, int Y, string SwapWith)? cell = null;
            bool valid = false;
            int gx = 0, gy = 0, gw = l.W, gh = l.H;

            var under = HitTile(p, t);
            if (_free)
            {
                var pl = _place[l.Id];
                int nx = Math.Clamp(pl.Col + (int)Math.Round(d.X / ColW), 0, Cols - l.W);
                int ny = Math.Clamp(pl.Row + (int)Math.Round(d.Y / RowH), 0, Math.Max(0, _rows - 1));
                if (!Collides(l.Id, nx, ny, l.W, l.H)) { cell = (nx, ny, null); valid = true; (gx, gy) = (nx, ny); }
            }
            if (!valid && under != null)
            {
                var o = LayoutOf(under.Def.Id);
                // Yer değiştirme: ikisi de diğerinin yerine üçüncü bir widget'a çarpmadan sığmalı
                bool fits = !Collides(l.Id, o.X, o.Y, l.W, l.H, o.Id) && !Collides(o.Id, l.X, l.Y, o.W, o.H, l.Id)
                            && !Overlap(new TileLayout { X = o.X, Y = o.Y, W = l.W, H = l.H }, l.X, l.Y, o.W, o.H);
                if (fits) { cell = (o.X, o.Y, o.Id); valid = true; }
                if (_free) (gx, gy) = (o.X, o.Y);
            }
            _dropCell = valid ? cell : null;

            // Önizleme
            if (!_free)
            {
                _ghost.Visibility = Visibility.Collapsed;
                SetDropTarget(under, valid);
                return;
            }
            SetDropTarget(null, true);
            bool show = valid || under != null;
            _ghost.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;
            var c = valid ? Color.FromRgb(0x22, 0xD3, 0xEE) : Color.FromRgb(0xEF, 0x44, 0x44);
            _ghost.Background = new SolidColorBrush(Color.FromArgb(0x30, c.R, c.G, c.B));
            _ghost.BorderBrush = new SolidColorBrush(c);
            Grid.SetColumn(_ghost, gx);
            Grid.SetRow(_ghost, Math.Min(gy, _rows - 1));
            Grid.SetColumnSpan(_ghost, Math.Min(gw, Cols - gx));
            Grid.SetRowSpan(_ghost, Math.Max(1, Math.Min(gh, _rows - Math.Min(gy, _rows - 1))));
        }

        void TileUp(TileHost t, MouseButtonEventArgs e)
        {
            if (_press != t) return;
            bool dragged = _drag is DragMode.Move or DragMode.Resize;
            EndDrag(commit: true);
            // Sürüklemeden sonra widget'ın kendi tıklaması (Wi-Fi/BT paneli) çalışmasın
            if (dragged || _editMode) e.Handled = true;
        }

        void EndDrag(bool commit)
        {
            var t = _press;
            var mode = _drag;
            var cell = _dropCell;
            _drag = DragMode.None;
            _press = null;
            _dropCell = null;
            SetDropTarget(null, true);
            if (_ghost != null) _ghost.Visibility = Visibility.Collapsed;
            if (t == null) return;

            if (mode == DragMode.Move)
            {
                t.Host.RenderTransform = null;
                t.Host.Opacity = 1;
                Panel.SetZIndex(t.Host, 0);
                _dragT = null;
                if (commit && cell is { } c)
                {
                    var l = LayoutOf(t.Def.Id);
                    if (c.SwapWith != null)
                    {
                        var o = LayoutOf(c.SwapWith);
                        (o.X, o.Y) = (l.X, l.Y);
                    }
                    (l.X, l.Y) = (c.X, c.Y);
                }
            }
            if (t.Host.IsMouseCaptured) t.Host.ReleaseMouseCapture();
            if (mode is DragMode.Move or DragMode.Resize)
            {
                ApplyLayout();
                _settings.Save();
            }
        }

        TileHost HitTile(Point p, TileHost self)
        {
            foreach (var t in _tiles.Values)
            {
                if (t == self || t.Host.Visibility != Visibility.Visible) continue;
                var r = t.Host.TransformToAncestor(Board).TransformBounds(new Rect(t.Host.RenderSize));
                if (r.Contains(p)) return t;
            }
            return null;
        }

        void SetDropTarget(TileHost t, bool valid)
        {
            if (_dropTarget != null && _dropTarget != t) { _dropTarget.Shown.ClearValue(Border.BorderBrushProperty); _dropTarget.Shown.ClearValue(Border.BorderThicknessProperty); }
            _dropTarget = t;
            if (t != null)
            {
                t.Shown.BorderBrush = valid ? (Brush)FindResource("AccFps") : new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
                t.Shown.BorderThickness = new Thickness(2);
            }
        }

        // ---------- EDIT modu ----------

        void SetEditMode(bool on)
        {
            if (_drag != DragMode.None) EndDrag(commit: false);
            _editMode = on;
            foreach (var t in _tiles.Values) t.Cover.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            // Düzenleme modunda üst çubukta "Bitti" tuşu görünür; modu açmak ayarlar menüsünden.
            EditBtn.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            EditBtn.Background = (Brush)FindResource("AccFps");
            EditIcon.Foreground = (Brush)FindResource("Bg");
            if (!on) _settings.Save();
            ResetLayoutBtn.Visibility = AddWidgetBtn.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            ApplyLayout();
        }

        void EditBtn_Click(object sender, RoutedEventArgs e) => SetEditMode(!_editMode);

        void ResetLayout_Click(object sender, RoutedEventArgs e)
        {
            if (_gameActive) { _gameLayout = DefaultGameLayout(); _settings.GameLayout = _gameLayout; _layout = _gameLayout; }
            else { _layout = DefaultLayout(); _settings.Layout = _layout; }
            _page = 0;
            ApplyLayout();
            _settings.Save();
        }

        void RemoveTile(TileHost t)
        {
            AttachWidget(t.Def.Id, showPanel: false); // ayrı penceredeyse önce o kapansın
            LayoutOf(t.Def.Id).Hidden = true;
            ApplyLayout();
            _settings.Save();
        }

        // ---------- Widget ekle ----------

        void AddWidget_Click(object sender, RoutedEventArgs e) => OpenWidgetSheet();

        void OpenWidgetSheet()
        {
            var hidden = _layout.Where(l => l.Hidden).Select(l => TileDefs.First(d => d.Id == l.Id)).ToList();
            var body = new Grid();
            if (hidden.Count == 0)
            {
                body.Children.Add(new TextBlock
                {
                    Text = "Tüm widget'lar zaten panelde. Kaldırmak için widget'ın sol üstündeki kırmızı tuşa bas.",
                    Style = (Style)FindResource("Sub"), FontSize = 15, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None
                });
            }
            else
            {
                var wrap = new WrapPanel { Margin = new Thickness(-6, 0, -6, 0) };
                foreach (var def in hidden)
                {
                    var b = new Button { Style = (Style)FindResource("Key"), Width = 172, Height = 124, Margin = new Thickness(6), ToolTip = "Widget ekle" };
                    var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    sp.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = def.Glyph, FontSize = 32, Foreground = (Brush)FindResource(def.Accent), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) });
                    sp.Children.Add(new TextBlock { Text = def.Name, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center });
                    b.Content = sp;
                    b.Click += (_, _) => AddTile(def.Id);
                    wrap.Children.Add(b);
                }
                body.Children.Add(new ScrollViewer { Content = wrap });
            }
            OpenSheet("Widget ekle", hidden.Count == 0 ? "" : "Eklemek istediğin widget'a dokun", "", (Brush)FindResource("AccFps"), body, 820, 520);
        }

        void AddTile(string id)
        {
            var l = LayoutOf(id);
            // Eski yeri boşsa oraya, değilse ilk boş yere
            if (Collides(id, l.X, l.Y, l.W, l.H)) (l.X, l.Y) = FindFree(_layout.Where(x => !x.Hidden && x.Id != id), l.W, l.H);
            l.Hidden = false;
            ApplyLayout();
            if (_place.TryGetValue(id, out var p)) { _page = p.Page; UpdatePageVisibility(); }
            _settings.Save();
            if (_layout.Any(x => x.Hidden)) OpenWidgetSheet(); else CloseSheet();
        }
    }
}
