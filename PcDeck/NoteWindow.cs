using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media.Effects;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PcDeck.Services;

namespace PcDeck
{
    /// <summary>
    /// Sticky note that floats on the desktop: formatted text (font, size, bold/italic/underline/strikethrough, highlight,
    /// text color, bullets), drawing with a pen / highlighter / eraser, multiple pages. Every change is saved.
    /// </summary>
    public sealed class NoteWindow : Window
    {
        public event Action Changed, CloseRequested;

        enum Tool { Text, Pen, Marker, Eraser }

        static readonly Color Accent = Color.FromRgb(0xF5, 0x9E, 0x0B);
        static readonly Color Ink = Color.FromRgb(0xED, 0xEF, 0xF4);
        static readonly string[] Fonts = { "Segoe UI Variable Text", "Segoe Print", "Ink Free", "Cascadia Code", "Georgia", "Comic Sans MS", "Bahnschrift", "Consolas" };
        static readonly Color[] TextColors = { Color.FromRgb(0xED, 0xEF, 0xF4), Color.FromRgb(0xFB, 0xBF, 0x24), Color.FromRgb(0x22, 0xD3, 0xEE), Color.FromRgb(0x34, 0xD3, 0x99), Color.FromRgb(0xF4, 0x72, 0xB6), Color.FromRgb(0xF8, 0x71, 0x71), Color.FromRgb(0xA7, 0x8B, 0xFA) };
        static readonly Color[] HiColors = { Color.FromArgb(0x90, 0xFA, 0xCC, 0x15), Color.FromArgb(0x88, 0x4A, 0xDE, 0x80), Color.FromArgb(0x90, 0xF4, 0x72, 0xB6), Color.FromArgb(0x90, 0x38, 0xBD, 0xF8), Color.FromArgb(0x90, 0xFB, 0x92, 0x3C) };
        static readonly Color[] PenColors = { Color.FromRgb(0xED, 0xEF, 0xF4), Color.FromRgb(0xFB, 0xBF, 0x24), Color.FromRgb(0x22, 0xD3, 0xEE), Color.FromRgb(0x34, 0xD3, 0x99), Color.FromRgb(0xF4, 0x72, 0xB6), Color.FromRgb(0xF8, 0x71, 0x71), Color.FromRgb(0x60, 0xA5, 0xFA) };
        static readonly Color[] MarkerColors = { Color.FromRgb(0xFA, 0xCC, 0x15), Color.FromRgb(0x4A, 0xDE, 0x80), Color.FromRgb(0xF4, 0x72, 0xB6), Color.FromRgb(0x38, 0xBD, 0xF8), Color.FromRgb(0xFB, 0x92, 0x3C) };

        readonly NoteData _data;
        readonly RichTextBox _rtb;
        readonly InkCanvas _ink;
        readonly ScrollViewer _scroll;
        readonly Grid _host;
        readonly TextBlock _pageText, _sizeText, _fontText;
        readonly WrapPanel _textTools, _penTools;
        readonly Button _pinBtn, _prevBtn, _nextBtn, _delPageBtn, _clearBtn;
        readonly Dictionary<Tool, Button> _toolBtns = new();
        readonly Button _boldBtn, _italicBtn, _underBtn, _strikeBtn, _bulletBtn, _numberBtn, _checkBtn;
        readonly Border _textColorBar, _hiColorBar;
        readonly List<(Border dot, Color c)> _penDots = new();
        readonly List<(Border dot, double w)> _sizeDots = new();
        readonly DispatcherTimer _saveTimer;

        Tool _tool = Tool.Text;
        Color _penColor = PenColors[0], _markerColor = MarkerColors[0], _hiColor = HiColors[0], _textColor = TextColors[1];
        double _penSize = 4;
        bool _loading, _inkUndoing;
        readonly Stack<(StrokeCollection added, StrokeCollection removed)> _inkUndo = new();
        Button _confirmBtn;
        DateTime _confirmUntil;
        readonly AppSettings _s;
        readonly Border _card;
        StackPanel _bar;
        Button _barShow;

        public NoteWindow(NoteData data, AppSettings s)
        {
            _data = data;
            Title = "PcDeck Not";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = s.NoteTopmost;
            Width = Math.Max(420, s.NoteW);
            Height = Math.Max(340, s.NoteH);
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
            Foreground = new SolidColorBrush(Ink);
            UseLayoutRounding = true;

            _s = s;
            var card = _card = new Border
            {
                Margin = new Thickness(14), CornerRadius = new CornerRadius(20),
                Background = new SolidColorBrush(Color.FromRgb(0x15, 0x17, 0x1D)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x2A, 0x2E, 0x38)), BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.6, Color = Colors.Black }
            };
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition());
            card.Child = grid;

            // ---------- Title: drag area, pages, pin, close ----------
            var head = new DockPanel { Margin = new Thickness(16, 10, 10, 6), Background = Brushes.Transparent, LastChildFill = false };
            head.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource is not DependencyObject d || FindButton(d) == null) { try { DragMove(); } catch { } Changed?.Invoke(); } };
            var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            title.Children.Add(Glyph("", 18, new SolidColorBrush(Accent)));
            title.Children.Add(new TextBlock { Text = "Not", FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(title);

            var right = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(right, Dock.Right);
            _prevBtn = Btn("", "Önceki sayfa", () => GoPage(_data.Page - 1), 34);
            _pageText = new TextBlock { FontSize = 13.5, Foreground = Sub, VerticalAlignment = VerticalAlignment.Center, MinWidth = 44, TextAlignment = TextAlignment.Center };
            _nextBtn = Btn("", "Sonraki sayfa", () => GoPage(_data.Page + 1), 34);
            right.Children.Add(_prevBtn);
            right.Children.Add(_pageText);
            right.Children.Add(_nextBtn);
            right.Children.Add(Btn("", "Yeni sayfa", AddPage, 34));
            _delPageBtn = Btn("", "Bu sayfayı sil", null, 34);
            _delPageBtn.Click += (_, _) => Confirm(_delPageBtn, DeletePage);
            right.Children.Add(_delPageBtn);
            right.Children.Add(new Border { Width = 1, Height = 22, Background = Line, Margin = new Thickness(8, 0, 8, 0) });
            _pinBtn = Btn("", "Her zaman üstte", () => { Topmost = !Topmost; UpdatePin(); Changed?.Invoke(); }, 34);
            right.Children.Add(_pinBtn);
            right.Children.Add(Btn("", "Kenara küçült", () => DockToEdge(), 34));
            right.Children.Add(Btn("", "Kapat", () => CloseRequested?.Invoke(), 34));
            head.Children.Add(right);
            grid.Children.Add(head);

            // ---------- Toolbar ----------
            var bar = new StackPanel { Margin = new Thickness(12, 0, 12, 8) };
            Grid.SetRow(bar, 1);
            var row1 = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 6) };
            bar.Children.Add(row1);
            var tools = new Border { CornerRadius = new CornerRadius(11), Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x28)), Padding = new Thickness(3), Margin = new Thickness(0, 0, 8, 4) };
            var tsp = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (t, g, tip) in new[] { (Tool.Text, "", "Yazı"), (Tool.Pen, "", "Kalem"), (Tool.Marker, "", "Fosforlu kalem"), (Tool.Eraser, "", "Silgi") })
            {
                var b = Btn(g, tip, () => SetTool(t), 36);
                _toolBtns[t] = b;
                tsp.Children.Add(b);
            }
            tools.Child = tsp;
            row1.Children.Add(tools);

            // Text tools
            _textTools = new WrapPanel { Margin = new Thickness(0) };
            _fontText = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 92 };
            var fontBtn = new Button { Style = KeyStyle, Height = 34, Padding = new Thickness(10, 0, 8, 0), ToolTip = "Yazı tipi", Margin = new Thickness(0, 0, 2, 0) };
            var fsp = new StackPanel { Orientation = Orientation.Horizontal };
            fsp.Children.Add(_fontText);
            fsp.Children.Add(Glyph("", 10, Sub, new Thickness(6, 1, 0, 0)));
            fontBtn.Content = fsp;
            fontBtn.Click += (_, _) => ShowFontMenu(fontBtn);
            _textTools.Children.Add(fontBtn);
            _textTools.Children.Add(Btn("", "Küçült", () => StepSize(-1), 30));
            _sizeText = new TextBlock { FontSize = 13.5, MinWidth = 26, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _textTools.Children.Add(_sizeText);
            _textTools.Children.Add(Btn("", "Büyüt", () => StepSize(1), 30));
            _textTools.Children.Add(Sep());
            _boldBtn = TextBtn("B", "Kalın (Ctrl+B)", () => EditingCommands.ToggleBold.Execute(null, _rtb), b => b.FontWeight = FontWeights.Bold);
            _italicBtn = TextBtn("I", "İtalik (Ctrl+I)", () => EditingCommands.ToggleItalic.Execute(null, _rtb), b => { b.FontStyle = FontStyles.Italic; b.FontFamily = new FontFamily("Georgia"); });
            _underBtn = TextBtn("U", "Altı çizili (Ctrl+U)", () => EditingCommands.ToggleUnderline.Execute(null, _rtb), b => b.TextDecorations = TextDecorations.Underline);
            _strikeBtn = TextBtn("S", "Üstü çizili", ToggleStrike, b => b.TextDecorations = TextDecorations.Strikethrough);
            foreach (var b in new[] { _boldBtn, _italicBtn, _underBtn, _strikeBtn }) _textTools.Children.Add(b);
            _textTools.Children.Add(Sep());
            (var hiBtn, _hiColorBar) = ColorBtn("", "Fosforlu işaretle", () => ApplyHighlight(_hiColor), b => ShowColorMenu(b, HiColors, c => { _hiColor = c; _hiColorBar.Background = new SolidColorBrush(Opaque(c)); ApplyHighlight(c, force: true); }, "İşareti kaldır", () => ApplyHighlight(null)));
            (var colBtn, _textColorBar) = ColorBtn("", "Yazı rengi", () => ApplyTextColor(_textColor), b => ShowColorMenu(b, TextColors, c => { _textColor = c; _textColorBar.Background = new SolidColorBrush(c); ApplyTextColor(c); }, null, null));
            _hiColorBar.Background = new SolidColorBrush(Opaque(_hiColor));
            _textColorBar.Background = new SolidColorBrush(_textColor);
            _textTools.Children.Add(hiBtn);
            _textTools.Children.Add(colBtn);
            _textTools.Children.Add(Sep());
            _bulletBtn = Btn("", "Madde işaretleri", () => EditingCommands.ToggleBullets.Execute(null, _rtb), 34);
            _numberBtn = TextBtn("1.", "Numaralı liste", () => EditingCommands.ToggleNumbering.Execute(null, _rtb), b => b.FontSize = 13);
            _textTools.Children.Add(_bulletBtn);
            _textTools.Children.Add(_numberBtn);
            _checkBtn = Btn("", "Yapılacak kutusu (açıkken Enter yeni kutu ekler, tekrar bas: kapat)", ToggleCheckbox, 34);
            _textTools.Children.Add(_checkBtn);
            bar.Children.Add(_textTools);

            // Pen tools
            _penTools = new WrapPanel { Margin = new Thickness(0), Visibility = Visibility.Collapsed };
            bar.Children.Add(_penTools);

            var common = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(common, Dock.Right);
            common.Children.Add(Btn("", "Geri al (Ctrl+Z)", Undo, 34));
            _clearBtn = BroomBtn(ClearTip);
            _clearBtn.Click += (_, _) => Confirm(_clearBtn, ClearPage);
            common.Children.Add(_clearBtn);
            common.Children.Add(new Border { Width = 1, Height = 22, Background = Line, Margin = new Thickness(6, 0, 4, 0) });
            common.Children.Add(Btn("\uE70E", "Ara\u00E7 \u00E7ubu\u011Funu gizle", () => SetBarHidden(true), 34));
            row1.Children.Add(common);
            grid.Children.Add(bar);
            _bar = bar;

            // While hidden: small down arrow in the middle; clicking it opens the toolbar
            _barShow = new Button { Style = KeyStyle, Width = 72, Height = 20, Padding = new Thickness(0), ToolTip = "Ara\u00E7 \u00E7ubu\u011Funu g\u00F6ster", HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -4, 0, 6), Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x28)), BorderThickness = new Thickness(0), Content = Glyph("\uE70D", 11, new SolidColorBrush(Ink)) };
            _barShow.Click += (_, _) => SetBarHidden(false);
            Grid.SetRow(_barShow, 1);
            grid.Children.Add(_barShow);
            SetBarHidden(s.NoteBarHidden, save: false);

            // ---------- Paper ----------
            var paper = new Border { CornerRadius = new CornerRadius(14), Margin = new Thickness(12, 0, 12, 12), Background = PaperBrush(), ClipToBounds = true };
            Grid.SetRow(paper, 2);
            _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            _scroll.SizeChanged += (_, _) => _host.MinHeight = _scroll.ViewportHeight;
            _scroll.PreviewMouseWheel += (_, e) => { _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset - e.Delta * 0.6); e.Handled = true; };
            _host = new Grid();
            _rtb = new RichTextBox
            {
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = new SolidColorBrush(Ink),
                CaretBrush = new SolidColorBrush(Accent), SelectionBrush = new SolidColorBrush(Accent), SelectionOpacity = 0.35,
                Padding = new Thickness(16, 14, 16, 40), AcceptsTab = true, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                FocusVisualStyle = null
            };
            SpellCheck.SetIsEnabled(_rtb, false);
            _rtb.TextChanged += (_, _) => { if (!_loading) QueueSave(); };
            _rtb.PreviewKeyDown += OnRtbKeyDown;
            _rtb.SelectionChanged += (_, _) => UpdateTextState();
            _rtb.PreviewMouseLeftButtonUp += (_, _) => ToggleCheckboxAtCaret();
            _ink = new InkCanvas { Background = Brushes.Transparent, IsHitTestVisible = false, Cursor = Cursors.Pen };
            _ink.Strokes.StrokesChanged += InkChanged;
            _ink.StrokeCollected += (_, _) => QueueSave();
            _host.Children.Add(_rtb);
            _host.Children.Add(_ink);
            _scroll.Content = _host;
            paper.Child = _scroll;
            grid.Children.Add(paper);

            // Resize handle (bottom right)
            var grip = new Border { Width = 26, Height = 26, Background = Brushes.Transparent, Cursor = Cursors.SizeNWSE, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 4, 4) };
            var gripDots = new TextBlock { Text = "⋰", FontSize = 15, Foreground = Sub, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(90) };
            grip.Child = gripDots;
            Grid.SetRow(grip, 2);
            grid.Children.Add(grip);
            WireResize(grip);

            Content = card;
            Place(s.NoteX, s.NoteY);
            LocationChanged += (_, _) => Changed?.Invoke();

            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveNow(); };

            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && _tool != Tool.Text) { Undo(); e.Handled = true; }
            };
            Closing += (_, _) => SaveNow();

            BuildPenTools();
            UpdatePin();
            LoadPage();
            SetTool(Tool.Text);
            Loaded += (_, _) =>
            {
                if (s.NoteDock is "L" or "R") DockToEdge(s.NoteDock, s.NoteDockTop);
                else _rtb.Focus();
            };
        }

        // ---------- Appearance helpers ----------

        static Brush Sub => new SolidColorBrush(Color.FromRgb(0x8A, 0x90, 0xA0));
        static Brush Line => new SolidColorBrush(Color.FromRgb(0x2A, 0x2E, 0x38));
        static Style KeyStyle => (Style)Application.Current.FindResource("Key");
        static Color Opaque(Color c) => Color.FromRgb(c.R, c.G, c.B);

        static Brush PaperBrush()
        {
            // Paper with faint dots
            var dots = new DrawingGroup();
            dots.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x1A, 0x1D, 0x24)), null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
            dots.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x2C, 0x30, 0x3B)), null, new EllipseGeometry(new Point(12, 12), 1.1, 1.1)));
            var b = new DrawingBrush(dots) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 24, 24), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
            b.Freeze();
            return b;
        }

        static TextBlock Glyph(string g, double size, Brush fg, Thickness? margin = null) => new()
        {
            Text = g, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size, VerticalAlignment = VerticalAlignment.Center,
            Foreground = fg ?? Brushes.Transparent, Margin = margin ?? new Thickness(0)
        };

        Button Btn(string glyph, string tip, Action click, double size)
        {
            var b = new Button { Style = KeyStyle, Width = size, Height = size, Padding = new Thickness(0), ToolTip = tip, Margin = new Thickness(1, 0, 1, 0), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            b.Content = Glyph(glyph, size > 32 ? 15 : 13, null);
            ((TextBlock)b.Content).Foreground = new SolidColorBrush(Ink);
            if (click != null) b.Click += (_, _) => click();
            return b;
        }

        const string ClearTip = "Sayfayı temizle: yazılar ve çizimler silinir, sayfa kalır";

        // ---------- Hiding / showing the toolbar ----------

        void SetBarHidden(bool hidden, bool save = true)
        {
            _bar.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
            _barShow.Visibility = hidden ? Visibility.Visible : Visibility.Collapsed;
            if (save && _s.NoteBarHidden != hidden) { _s.NoteBarHidden = hidden; Changed?.Invoke(); }
        }

        // ---------- Minimizing to the edge ----------

        const double TabW = 46, TabH = 150, TabPeek = 14;
        Border _tab;
        TranslateTransform _tabShift;
        Rect _normal;
        string _dockSide;
        bool _wasTopmost;

        /// <summary>Position/size when open, even while attached to the edge (for saving).</summary>
        public Rect NormalBounds => _dockSide == null ? new Rect(Left, Top, Width, Height) : _normal;
        public bool PinnedTopmost => _dockSide == null ? Topmost : _wasTopmost;
        public string DockSide => _dockSide;

        // Work area of the screen the window is on (DIP)
        Rect WorkAreaDip()
        {
            double sx = 1, sy = 1;
            if (PresentationSource.FromVisual(this)?.CompositionTarget is { } ct) { sx = ct.TransformToDevice.M11; sy = ct.TransformToDevice.M22; }
            var c = new System.Drawing.Point((int)((Left + Width / 2) * sx), (int)((Top + Height / 2) * sy));
            var wa = System.Windows.Forms.Screen.FromPoint(c).WorkingArea;
            return new Rect(wa.Left / sx, wa.Top / sy, wa.Width / sx, wa.Height / sy);
        }

        public void DockToEdge(string side = null, double? top = null)
        {
            if (_dockSide != null) return;
            SaveNow();
            ResetConfirm();
            var wa = WorkAreaDip();
            _normal = new Rect(Left, Top, Width, Height);
            side ??= Left + Width / 2 < wa.Left + wa.Width / 2 ? "L" : "R";
            _dockSide = side;
            _wasTopmost = Topmost;
            BuildTab(side == "L");
            Content = _tab;
            Topmost = true;
            Width = TabW;
            Height = TabH;
            Left = side == "L" ? wa.Left : wa.Right - TabW;
            Top = Math.Clamp(top ?? _normal.Top + 60, wa.Top, wa.Bottom - TabH);
            Changed?.Invoke();
        }

        public void Restore()
        {
            if (_dockSide == null) return;
            var wa = WorkAreaDip(); // the screen the tab is on (before the size changes)
            _dockSide = null;
            Content = _card;
            Width = _normal.Width;
            Height = _normal.Height;
            // Keep it on the screen when it opens from the edge
            Left = Math.Clamp(_normal.Left, wa.Left - 14, Math.Max(wa.Left, wa.Right - _normal.Width + 14));
            Top = Math.Clamp(_normal.Top, wa.Top - 14, Math.Max(wa.Top, wa.Bottom - _normal.Height + 14));
            Topmost = _wasTopmost;
            Activate();
            _rtb.Focus();
            Changed?.Invoke();
        }

        public double DockTop => Top;

        void BuildTab(bool left)
        {
            _tabShift = new TranslateTransform(left ? -TabPeek : TabPeek, 0);
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(Glyph("", 18, new SolidColorBrush(Accent)));
            ((TextBlock)sp.Children[0]).HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(new TextBlock
            {
                Text = "NOT", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Sub, Margin = new Thickness(0, 10, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center, LayoutTransform = new RotateTransform(left ? 90 : -90)
            });
            var bg = new SolidColorBrush(Color.FromRgb(0x15, 0x17, 0x1D));
            _tab = new Border
            {
                Width = TabW, Height = TabH - 10, VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = left ? new CornerRadius(0, 16, 16, 0) : new CornerRadius(16, 0, 0, 16),
                Background = bg, BorderBrush = new SolidColorBrush(Color.FromRgb(0x2A, 0x2E, 0x38)),
                BorderThickness = left ? new Thickness(0, 1, 1, 1) : new Thickness(1, 1, 0, 1),
                // center it in the visible part
                Padding = left ? new Thickness(TabPeek, 0, 0, 0) : new Thickness(0, 0, TabPeek, 0),
                RenderTransform = _tabShift, Cursor = Cursors.Hand, ToolTip = "Notu aç (sürükle: yukarı/aşağı taşı)"
            };
            _tab.Child = sp;

            void Slide(double to) => _tabShift.BeginAnimation(TranslateTransform.XProperty,
                new System.Windows.Media.Animation.DoubleAnimation(to, TimeSpan.FromMilliseconds(140)) { EasingFunction = new System.Windows.Media.Animation.QuadraticEase() });
            _tab.MouseEnter += (_, _) => { Slide(0); _tab.Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x28)); };
            _tab.MouseLeave += (_, _) => { if (!_tab.IsMouseCaptured) { Slide(left ? -TabPeek : TabPeek); _tab.Background = bg; } };

            // Click: open · drag: move up/down along the edge
            Point start = default; double top0 = 0; bool moved = false;
            _tab.MouseLeftButtonDown += (_, e) => { start = PointToScreen(e.GetPosition(this)); top0 = Top; moved = false; _tab.CaptureMouse(); e.Handled = true; };
            _tab.MouseMove += (_, e) =>
            {
                if (!_tab.IsMouseCaptured) return;
                var p = PointToScreen(e.GetPosition(this));
                double dy = (p.Y - start.Y) / VisualTreeHelper.GetDpi(this).DpiScaleY;
                if (!moved && Math.Abs(dy) < 5) return;
                moved = true;
                var wa = WorkAreaDip();
                Top = Math.Clamp(top0 + dy, wa.Top, wa.Bottom - TabH);
            };
            _tab.MouseLeftButtonUp += (_, _) =>
            {
                if (!_tab.IsMouseCaptured) return;
                _tab.ReleaseMouseCapture();
                if (moved) { _normal.Y += Top - top0; Changed?.Invoke(); }
                else Restore();
            };
        }

        static void SetFg(Button b, Brush fg)
        {
            if (b.Content is TextBlock t) t.Foreground = fg;
            else if (b.Content is Panel p) foreach (var c in p.Children.OfType<TextBlock>()) c.Foreground = fg;
            else if (b.Content is Viewbox { Child: Canvas cv }) foreach (var path in cv.Children.OfType<System.Windows.Shapes.Path>()) path.Fill = fg;
        }

        // Broom icon (drawn as a vector because the icon font has no suitable broom)
        Button BroomBtn(string tip)
        {
            var cv = new Canvas { Width = 24, Height = 24, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(28) };
            var fill = new SolidColorBrush(Ink);
            // handle
            cv.Children.Add(new System.Windows.Shapes.Path { Fill = fill, Data = Geometry.Parse("M10.6,1.2 A1.5,1.5 0 0 1 13.4,1.2 L13.6,9.2 L10.4,9.2 Z") });
            // collar
            cv.Children.Add(new System.Windows.Shapes.Path { Fill = fill, Data = Geometry.Parse("M7.6,10 L16.4,10 L16.8,12.2 L7.2,12.2 Z") });
            // bristles: widening body with a jagged end
            cv.Children.Add(new System.Windows.Shapes.Path { Fill = fill, Data = Geometry.Parse("M7.3,13 L16.7,13 C18.2,15.6 19.2,18.8 19.6,22.6 L17.9,21.2 L16.8,23.2 L15.3,21.4 L13.8,23.4 L12.3,21.4 L10.8,23.3 L9.3,21.3 L7.8,23.1 L6.4,21.2 L4.4,22.6 C4.8,18.8 5.8,15.6 7.3,13 Z") });
            var vb = new Viewbox { Width = 19, Height = 19, Child = cv };
            return new Button { Style = KeyStyle, Width = 34, Height = 34, Padding = new Thickness(0), Content = vb, ToolTip = tip, Margin = new Thickness(1, 0, 1, 0), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
        }

        Button TextBtn(string text, string tip, Action click, Action<TextBlock> style)
        {
            var t = new TextBlock { Text = text, FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            style(t);
            var b = new Button { Style = KeyStyle, Width = 34, Height = 34, Padding = new Thickness(0), Content = t, ToolTip = tip, Margin = new Thickness(1, 0, 1, 0), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            b.Click += (_, _) => { click(); _rtb.Focus(); UpdateTextState(); };
            return b;
        }

        // Applies when pressed; the arrow next to it picks the color
        (FrameworkElement, Border) ColorBtn(string glyph, string tip, Action apply, Action<FrameworkElement> pick)
        {
            var bar = new Border { Height = 3, Width = 16, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 2, 0, 0) };
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(Glyph(glyph, 14, new SolidColorBrush(Ink)));
            ((TextBlock)sp.Children[0]).HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(bar);
            var main = new Button { Style = KeyStyle, Width = 32, Height = 34, Padding = new Thickness(0), Content = sp, ToolTip = tip, Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            main.Click += (_, _) => { apply(); _rtb.Focus(); };
            var arrow = new Button { Style = KeyStyle, Width = 16, Height = 34, Padding = new Thickness(0), Content = Glyph("", 9, Sub), ToolTip = "Renk seç", Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            var wrap = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(1, 0, 3, 0) };
            arrow.Click += (_, _) => pick(wrap);
            wrap.Children.Add(main);
            wrap.Children.Add(arrow);
            return (wrap, bar);
        }

        static Border Sep() => new() { Width = 1, Height = 22, Background = Line, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };

        static DependencyObject FindButton(DependencyObject d)
        {
            while (d != null && d is not ButtonBase) d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return d;
        }

        Popup MakePopup(FrameworkElement target, UIElement content)
        {
            var p = new Popup
            {
                PlacementTarget = target, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 4,
                Child = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x28)), BorderBrush = Line, BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12), Padding = new Thickness(6), Child = content, Margin = new Thickness(0, 0, 8, 8),
                    Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = 0.5 }
                }
            };
            p.IsOpen = true;
            return p;
        }

        void ShowFontMenu(FrameworkElement target)
        {
            var sp = new StackPanel { MinWidth = 190 };
            Popup p = null;
            foreach (var f in Fonts)
            {
                var b = new Button { Style = (Style)Application.Current.FindResource("RowButton"), Height = 38, Padding = new Thickness(10, 0, 10, 0), BorderThickness = new Thickness(0) };
                b.Content = new TextBlock { Text = f.Replace(" Variable Text", ""), FontFamily = new FontFamily(f), FontSize = 15, Foreground = new SolidColorBrush(Ink), VerticalAlignment = VerticalAlignment.Center };
                b.Click += (_, _) =>
                {
                    p.IsOpen = false;
                    var ff = new FontFamily(f);
                    if (DocIsEmpty()) { _rtb.Document.FontFamily = ff; _data.Font = f; }
                    _rtb.Selection.ApplyPropertyValue(TextElement.FontFamilyProperty, ff);
                    _rtb.Focus();
                    UpdateTextState();
                    QueueSave();
                };
                sp.Children.Add(b);
            }
            p = MakePopup(target, sp);
        }

        void ShowColorMenu(FrameworkElement target, Color[] colors, Action<Color> pick, string clearText, Action clear)
        {
            var sp = new StackPanel();
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            Popup p = null;
            foreach (var c in colors)
            {
                var dot = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = new SolidColorBrush(Opaque(c)) };
                var b = new Button { Style = KeyStyle, Width = 34, Height = 34, Padding = new Thickness(0), Content = dot, Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
                b.Click += (_, _) => { p.IsOpen = false; pick(c); _rtb.Focus(); };
                row.Children.Add(b);
            }
            sp.Children.Add(row);
            if (clear != null)
            {
                var cb = new Button { Style = (Style)Application.Current.FindResource("RowButton"), Height = 34, Margin = new Thickness(0, 4, 0, 0), BorderThickness = new Thickness(0) };
                cb.Content = new TextBlock { Text = clearText, FontSize = 13.5, Foreground = new SolidColorBrush(Ink) };
                cb.Click += (_, _) => { p.IsOpen = false; clear(); _rtb.Focus(); };
                sp.Children.Add(cb);
            }
            p = MakePopup(target, sp);
        }

        // ---------- Text actions ----------

        bool DocIsEmpty() => new TextRange(_rtb.Document.ContentStart, _rtb.Document.ContentEnd).Text.Trim().Length == 0;

        void StepSize(int dir)
        {
            double cur = _rtb.Selection.GetPropertyValue(TextElement.FontSizeProperty) is double d ? d : _rtb.Document.FontSize;
            double[] steps = { 10, 11, 12, 13, 14, 16, 18, 20, 22, 24, 28, 32, 36, 42, 48, 56, 64 };
            double next = dir > 0 ? steps.FirstOrDefault(x => x > cur + 0.1, 64) : steps.LastOrDefault(x => x < cur - 0.1, 10);
            if (DocIsEmpty()) { _rtb.Document.FontSize = next; _data.FontSize = next; }
            _rtb.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, next);
            _rtb.Focus();
            UpdateTextState();
            QueueSave();
        }

        void ToggleStrike()
        {
            var cur = _rtb.Selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
            bool has = cur != null && cur.Any(d => d.Location == TextDecorationLocation.Strikethrough);
            var next = new TextDecorationCollection(cur?.Where(d => d.Location != TextDecorationLocation.Strikethrough) ?? Enumerable.Empty<TextDecoration>());
            if (!has) next.Add(TextDecorations.Strikethrough[0]);
            _rtb.Selection.ApplyPropertyValue(Inline.TextDecorationsProperty, next);
            QueueSave();
        }

        void ApplyHighlight(Color? c, bool force = false)
        {
            if (c is Color col && !force && _rtb.Selection.GetPropertyValue(TextElement.BackgroundProperty) is SolidColorBrush cur && cur.Color == col) c = null; // pressing the same color again removes it
            _rtb.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, c is Color x ? new SolidColorBrush(x) : null);
            QueueSave();
        }

        void ApplyTextColor(Color c)
        {
            _rtb.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, new SolidColorBrush(c));
            QueueSave();
        }

        const string Box = "☐", Checked = "☑";

        static bool IsCheckLine(Paragraph p)
        {
            if (p == null) return false;
            var t = new TextRange(p.ContentStart, p.ContentEnd).Text;
            return t.StartsWith(Box) || t.StartsWith(Checked);
        }

        // To-do box button: adds a box if the line has none (lines added with Enter also continue with a box), removes it if there is one
        void ToggleCheckbox()
        {
            var para = _rtb.CaretPosition.Paragraph;
            if (para == null)
            {
                para = new Paragraph();
                _rtb.Document.Blocks.Add(para);
            }
            if (IsCheckLine(para)) RemoveBox(para);
            else AddBox(para, moveCaret: new TextRange(para.ContentStart, para.ContentEnd).Text.Trim().Length == 0);
            _rtb.Focus();
            UpdateTextState();
            QueueSave();
        }

        // The box is a separate orange run; the space after it is normal text (so typed text is not orange)
        void AddBox(Paragraph para, bool moveCaret)
        {
            var box = new Run(Box) { Foreground = new SolidColorBrush(Accent) };
            var gap = new Run(" ");
            if (para.Inlines.FirstInline is Inline first) { para.Inlines.InsertBefore(first, box); para.Inlines.InsertAfter(box, gap); }
            else { para.Inlines.Add(box); para.Inlines.Add(gap); }
            if (moveCaret) _rtb.CaretPosition = gap.ContentEnd;
        }

        void RemoveBox(Paragraph para)
        {
            var range = new TextRange(para.ContentStart, para.ContentEnd);
            bool wasChecked = range.Text.StartsWith(Checked);
            // delete the first box character and the single space after it
            var run = para.Inlines.OfType<Run>().FirstOrDefault(r => r.Text.Length > 0);
            if (run == null) return;
            int i = run.Text.IndexOfAny(new[] { '☐', '☑' });
            if (i < 0) return;
            string rest = run.Text.Remove(i, 1);
            if (i < rest.Length && rest[i] == ' ') rest = rest.Remove(i, 1);
            else if (rest.Length == i && run.NextInline is Run next && next.Text.StartsWith(" ")) next.Text = next.Text.Substring(1);
            if (rest.Length == 0) para.Inlines.Remove(run); else run.Text = rest;
            if (wasChecked) new TextRange(para.ContentStart, para.ContentEnd).ApplyPropertyValue(Inline.TextDecorationsProperty, new TextDecorationCollection());
        }

        // Enter on a line with a box: the new line starts with a box too
        void OnRtbKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || (Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;
            if (!IsCheckLine(_rtb.CaretPosition.Paragraph)) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                var p = _rtb.CaretPosition.Paragraph;
                if (p == null || IsCheckLine(p)) return;
                // the new line must not inherit the strikethrough from the previous item
                new TextRange(p.ContentStart, p.ContentEnd).ApplyPropertyValue(Inline.TextDecorationsProperty, new TextDecorationCollection());
                AddBox(p, moveCaret: true);
                UpdateTextState();
            });
        }

        // Check / uncheck when the box is clicked
        void ToggleCheckboxAtCaret()
        {
            if (!_rtb.Selection.IsEmpty) return;
            var pos = _rtb.CaretPosition;
            foreach (var p in new[] { pos, pos.GetPositionAtOffset(-1) })
            {
                if (p?.Parent is not Run run) continue;
                string t = run.Text;
                int off = run.ContentStart.GetOffsetToPosition(p);
                int i = Math.Clamp(off, 0, Math.Max(0, t.Length - 1));
                foreach (int k in new[] { i, i - 1 })
                {
                    if (k < 0 || k >= t.Length) continue;
                    if (t[k] == '☐' || t[k] == '☑')
                    {
                        bool done = t[k] == '☐';
                        run.Text = t.Substring(0, k) + (done ? Checked : Box) + t.Substring(k + 1);
                        // strike through the text of the checked item
                        if (run.Parent is Paragraph para)
                        {
                            var range = new TextRange(run.ContentStart.GetPositionAtOffset(k + 1) ?? run.ContentEnd, para.ContentEnd);
                            range.ApplyPropertyValue(Inline.TextDecorationsProperty, done ? TextDecorations.Strikethrough : new TextDecorationCollection());
                        }
                        QueueSave();
                        return;
                    }
                }
            }
        }

        void UpdateTextState()
        {
            if (_boldBtn == null) return;
            var sel = _rtb.Selection;
            Mark(_boldBtn, sel.GetPropertyValue(TextElement.FontWeightProperty) is FontWeight w && w >= FontWeights.SemiBold);
            Mark(_italicBtn, sel.GetPropertyValue(TextElement.FontStyleProperty) is FontStyle st && st == FontStyles.Italic);
            var dec = sel.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
            Mark(_underBtn, dec != null && dec.Any(d => d.Location == TextDecorationLocation.Underline));
            Mark(_strikeBtn, dec != null && dec.Any(d => d.Location == TextDecorationLocation.Strikethrough));
            var list = _rtb.CaretPosition.Paragraph?.Parent as ListItem;
            var marker = (list?.Parent as List)?.MarkerStyle;
            Mark(_bulletBtn, marker != null && marker != TextMarkerStyle.Decimal);
            Mark(_numberBtn, marker == TextMarkerStyle.Decimal);
            Mark(_checkBtn, IsCheckLine(_rtb.CaretPosition.Paragraph));
            double size = sel.GetPropertyValue(TextElement.FontSizeProperty) is double d2 ? d2 : _rtb.Document.FontSize;
            _sizeText.Text = Math.Round(size).ToString();
            var ff = sel.GetPropertyValue(TextElement.FontFamilyProperty) as FontFamily ?? _rtb.Document.FontFamily;
            _fontText.Text = ff.Source.Split(',')[0].Replace(" Variable Text", "").Replace(" Variable Display", "");
            _fontText.FontFamily = ff;
        }

        static void Mark(Button b, bool on)
        {
            b.Background = on ? new SolidColorBrush(Color.FromArgb(0x33, Accent.R, Accent.G, Accent.B)) : Brushes.Transparent;
            if (b.Content is TextBlock t) t.Foreground = on ? new SolidColorBrush(Accent) : new SolidColorBrush(Ink);
        }

        // ---------- Drawing ----------

        void BuildPenTools()
        {
            _penTools.Children.Clear();
            _penDots.Clear();
            _sizeDots.Clear();
            var colors = _tool == Tool.Marker ? MarkerColors : PenColors;
            foreach (var c in colors)
            {
                var dot = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(c), BorderThickness = new Thickness(2) };
                var b = new Button { Style = KeyStyle, Width = 30, Height = 34, Padding = new Thickness(0), Content = dot, Background = Brushes.Transparent, BorderThickness = new Thickness(0), ToolTip = "Renk" };
                b.Click += (_, _) => { if (_tool == Tool.Marker) _markerColor = c; else _penColor = c; ApplyInkAttributes(); };
                _penDots.Add((dot, c));
                _penTools.Children.Add(b);
            }
            if (_tool == Tool.Pen)
            {
                _penTools.Children.Add(Sep());
                foreach (var w in new[] { 2.0, 4.0, 8.0 })
                {
                    var dot = new Border { Width = 6 + w * 1.5, Height = 6 + w * 1.5, CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(Ink) };
                    var b = new Button { Style = KeyStyle, Width = 32, Height = 34, Padding = new Thickness(0), Content = dot, Background = Brushes.Transparent, BorderThickness = new Thickness(0), ToolTip = "Kalınlık" };
                    b.Click += (_, _) => { _penSize = w; ApplyInkAttributes(); };
                    _sizeDots.Add((dot, w));
                    _penTools.Children.Add(b);
                }
            }
            ApplyInkAttributes();
        }

        void SetTool(Tool t)
        {
            bool rebuild = (t == Tool.Marker) != (_tool == Tool.Marker) || (t == Tool.Pen) != (_tool == Tool.Pen);
            _tool = t;
            foreach (var (k, b) in _toolBtns) Mark(b, k == t);
            _textTools.Visibility = t == Tool.Text ? Visibility.Visible : Visibility.Collapsed;
            _penTools.Visibility = t is Tool.Pen or Tool.Marker ? Visibility.Visible : Visibility.Collapsed;
            _ink.IsHitTestVisible = t != Tool.Text;
            _ink.EditingMode = t == Tool.Eraser ? InkCanvasEditingMode.EraseByPoint : InkCanvasEditingMode.Ink;
            _ink.EraserShape = new EllipseStylusShape(18, 18);
            _ink.Cursor = t == Tool.Eraser ? Cursors.Cross : Cursors.Pen;
            if (rebuild || _penTools.Children.Count == 0) BuildPenTools(); else ApplyInkAttributes();
            if (t == Tool.Text) _rtb.Focus();
        }

        void ApplyInkAttributes()
        {
            bool marker = _tool == Tool.Marker;
            var c = marker ? _markerColor : _penColor;
            _ink.DefaultDrawingAttributes = new DrawingAttributes
            {
                Color = c, Width = marker ? 18 : _penSize, Height = marker ? 18 : _penSize,
                IsHighlighter = marker, FitToCurve = true, StylusTip = marker ? StylusTip.Rectangle : StylusTip.Ellipse
            };
            foreach (var (dot, col) in _penDots) dot.BorderBrush = col == c ? new SolidColorBrush(Color.FromRgb(0x0B, 0x0C, 0x10)) : Brushes.Transparent;
            foreach (var (dot, col) in _penDots) dot.Margin = col == c ? new Thickness(0) : new Thickness(3);
            foreach (var (dot, w) in _sizeDots) dot.Background = new SolidColorBrush(w == _penSize ? Accent : Ink);
        }

        void InkChanged(object sender, StrokeCollectionChangedEventArgs e)
        {
            if (_loading) return;
            if (!_inkUndoing) _inkUndo.Push((e.Added, e.Removed));
            QueueSave();
        }

        void Undo()
        {
            if (_tool == Tool.Text)
            {
                if (_rtb.CanUndo) _rtb.Undo();
                return;
            }
            if (_inkUndo.Count == 0) return;
            var (added, removed) = _inkUndo.Pop();
            _inkUndoing = true;
            try
            {
                foreach (var s in added) _ink.Strokes.Remove(s);
                _ink.Strokes.Add(removed);
            }
            finally { _inkUndoing = false; }
        }

        // ---------- Pages and saving ----------

        void LoadPage()
        {
            _loading = true;
            try
            {
                var page = _data.Pages[_data.Page];
                var doc = new FlowDocument { FontFamily = new FontFamily(_data.Font), FontSize = _data.FontSize, PagePadding = new Thickness(0), LineHeight = double.NaN };
                var ps = new Style(typeof(Paragraph));
                ps.Setters.Add(new Setter(Block.MarginProperty, new Thickness(0, 0, 0, 3)));
                doc.Resources.Add(typeof(Paragraph), ps);
                var ls = new Style(typeof(List));
                ls.Setters.Add(new Setter(Block.MarginProperty, new Thickness(0, 0, 0, 3)));
                ls.Setters.Add(new Setter(List.PaddingProperty, new Thickness(22, 0, 0, 0)));
                doc.Resources.Add(typeof(List), ls);
                if (!string.IsNullOrEmpty(page.Xaml))
                {
                    try
                    {
                        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(page.Xaml));
                        new TextRange(doc.ContentStart, doc.ContentEnd).Load(ms, DataFormats.Xaml);
                    }
                    catch { }
                }
                _rtb.IsUndoEnabled = false;
                _rtb.Document = doc;
                _rtb.IsUndoEnabled = true;
                _ink.Strokes.StrokesChanged -= InkChanged;
                _ink.Strokes = new StrokeCollection();
                if (!string.IsNullOrEmpty(page.Ink))
                {
                    try
                    {
                        using var ms = new MemoryStream(Convert.FromBase64String(page.Ink));
                        _ink.Strokes = new StrokeCollection(ms);
                    }
                    catch { }
                }
                _ink.Strokes.StrokesChanged += InkChanged;
                _inkUndo.Clear();
                _scroll.ScrollToTop();
            }
            finally { _loading = false; }
            UpdatePages();
            UpdateTextState();
        }

        void StorePage()
        {
            var page = _data.Pages[_data.Page];
            var range = new TextRange(_rtb.Document.ContentStart, _rtb.Document.ContentEnd);
            if (range.Text.Trim().Length == 0 && !HasNonTextContent()) page.Xaml = null;
            else
            {
                using var ms = new MemoryStream();
                range.Save(ms, DataFormats.Xaml);
                page.Xaml = Encoding.UTF8.GetString(ms.ToArray());
            }
            if (_ink.Strokes.Count == 0) page.Ink = null;
            else
            {
                using var ms = new MemoryStream();
                _ink.Strokes.Save(ms);
                page.Ink = Convert.ToBase64String(ms.ToArray());
            }
        }

        bool HasNonTextContent() => _rtb.Document.Blocks.OfType<List>().Any();

        void QueueSave()
        {
            _saveTimer?.Stop();
            _saveTimer?.Start();
        }

        public void SaveNow()
        {
            _saveTimer?.Stop();
            StorePage();
            _data.Save();
        }

        void GoPage(int i)
        {
            if (i < 0 || i >= _data.Pages.Count || i == _data.Page) return;
            StorePage();
            _data.Page = i;
            LoadPage();
            _data.Save();
        }

        void AddPage()
        {
            StorePage();
            _data.Pages.Insert(_data.Page + 1, new NotePage());
            _data.Page++;
            LoadPage();
            _data.Save();
            _rtb.Focus();
        }

        void DeletePage()
        {
            if (_data.Pages.Count == 1) { ClearPage(); return; }
            _data.Pages.RemoveAt(_data.Page);
            _data.Page = Math.Min(_data.Page, _data.Pages.Count - 1);
            LoadPage();
            _data.Save();
        }

        void ClearPage()
        {
            _rtb.Document.Blocks.Clear();
            _ink.Strokes.Clear();
            _inkUndo.Clear();
            SaveNow();
        }

        void UpdatePages()
        {
            _pageText.Text = $"{_data.Page + 1} / {_data.Pages.Count}";
            _prevBtn.IsEnabled = _data.Page > 0;
            _nextBtn.IsEnabled = _data.Page < _data.Pages.Count - 1;
            _delPageBtn.Visibility = _data.Pages.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }

        // Actions such as delete: the first press turns red ("are you sure"), a second press within 3 s applies it
        void Confirm(Button b, Action act)
        {
            if (_confirmBtn == b && DateTime.Now < _confirmUntil)
            {
                ResetConfirm();
                act();
                return;
            }
            ResetConfirm();
            _confirmBtn = b;
            _confirmUntil = DateTime.Now.AddSeconds(3);
            b.Background = new SolidColorBrush(Color.FromArgb(0x38, 0xF8, 0x71, 0x71));
            SetFg(b, new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71)));
            if (b.Tag is TextBlock lbl) lbl.Text = "Emin misin?";
            b.ToolTip = "Emin misin? Tekrar bas";
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            t.Tick += (_, _) => { t.Stop(); if (_confirmBtn == b) ResetConfirm(); };
            t.Start();
        }

        void ResetConfirm()
        {
            if (_confirmBtn == null) return;
            _confirmBtn.Background = Brushes.Transparent;
            SetFg(_confirmBtn, new SolidColorBrush(Ink));
            if (_confirmBtn.Tag is TextBlock lbl) lbl.Text = "Temizle";
            _confirmBtn.ToolTip = _confirmBtn == _clearBtn ? ClearTip : "Bu sayfayı sil";
            _confirmBtn = null;
            UpdatePages();
        }

        void UpdatePin()
        {
            ((TextBlock)_pinBtn.Content).Text = Topmost ? "" : "";
            ((TextBlock)_pinBtn.Content).Foreground = new SolidColorBrush(Topmost ? Accent : Ink);
            _pinBtn.ToolTip = Topmost ? "Her zaman üstte (açık)" : "Her zaman üstte";
        }

        // ---------- Position / size ----------

        void Place(double? x, double? y)
        {
            var wa = SystemParameters.WorkArea;
            double l = x ?? wa.Left + (wa.Width - Width) / 2, t = y ?? wa.Top + (wa.Height - Height) / 2;
            l = Math.Clamp(l, SystemParameters.VirtualScreenLeft - Width + 120, SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 120);
            t = Math.Clamp(t, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 80);
            Left = l; Top = t;
        }

        void WireResize(FrameworkElement grip)
        {
            Point start = default; double w0 = 0, h0 = 0;
            grip.MouseLeftButtonDown += (_, e) => { start = PointToScreen(e.GetPosition(this)); w0 = Width; h0 = Height; grip.CaptureMouse(); e.Handled = true; };
            grip.MouseMove += (_, e) =>
            {
                if (!grip.IsMouseCaptured) return;
                var p = PointToScreen(e.GetPosition(this));
                var dpi = VisualTreeHelper.GetDpi(this);
                Width = Math.Max(420, w0 + (p.X - start.X) / dpi.DpiScaleX);
                Height = Math.Max(340, h0 + (p.Y - start.Y) / dpi.DpiScaleY);
            };
            grip.MouseLeftButtonUp += (_, _) => { if (grip.IsMouseCaptured) { grip.ReleaseMouseCapture(); Changed?.Invoke(); } };
        }
    }
}