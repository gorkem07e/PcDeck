using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PcDeck.Controls;
using PcDeck.Services;

namespace PcDeck
{
    // CD player: CD view in the media widget + floating CD window + settings.
    // The design follows the genre of the current track (automatic) or is chosen in the settings.
    public partial class MainWindow
    {
        readonly GenreService _genres = new();
        CdPlayerWindow _cdWin;
        CdView _tileCd;
        MediaInfo _lastMedia;
        string _genreKey, _genre = "";
        bool _genreBusy;

        bool CdInUse => _settings.CdWindow || _settings.MediaStyle == "cd" || _sheetMode == "player";

        void InitCdPlayer()
        {
            _tileCd = new CdView { Visibility = Visibility.Collapsed };
            CoverGrid.Children.Add(_tileCd);
            ApplyMediaStyle();
            UpdateCdToggle();
        }

        string CurrentTheme() => _settings.CdTheme is null or "auto"
            ? GenreService.ThemeFor(_genre, _lastMedia?.Title)
            : _settings.CdTheme;

        /// <summary>After every media read: updates the CD views and the window, and looks up the genre if needed.</summary>
        void OnMediaInfo(MediaInfo m)
        {
            _lastMedia = m;
            if (m.HasSession)
            {
                string key = GenreService.Key(m.Artist, m.Title);
                if (key != _genreKey)
                {
                    _genreKey = key;
                    _netCover = null;
                    _genre = _genres.TryGetCached(m.Artist, m.Title, out var c) ? c.Genre : "";
                }
                if (CdInUse)
                {
                    if (!_genres.TryGetCached(m.Artist, m.Title, out var e))
                    {
                        if (!_genreBusy) _ = LookupGenre(m.Artist, m.Title, key);
                    }
                    // If the player provides no cover (Spotify sometimes does not), get it from the internet
                    else if (m.Cover == null && _netCover == null && !_artBusy && e.Art.Length > 0) _ = LoadArt(e.Art, key);
                }
                if (m.Cover == null && _netCover != null) m.Cover = _netCover;
            }
            UpdateCdWindowVisibility();
            string theme = CurrentTheme();
            foreach (var v in new[] { _tileCd, _cdWin?.View })
            {
                if (v == null) continue;
                v.SetTheme(theme);
                v.SetGenre(_genre);
                v.SetTrack(m.HasSession ? m.Cover : null, m.HasSession ? m.Title : "", m.HasSession ? m.Artist : "");
                v.SetPlaying(m.HasSession && m.IsPlaying);
            }
            _cdWin?.SetInfo(m.HasSession ? m.Title : null, m.Artist, m.IsPlaying);
        }

        async Task LookupGenre(string artist, string title, string key)
        {
            _genreBusy = true;
            try
            {
                var e = await _genres.GetAsync(artist, title);
                if (key != _genreKey) return;
                _genre = e.Genre;
                _genreBusy = false;
                if (_lastMedia != null) OnMediaInfo(_lastMedia);
                if (_sheetMode == "player") UpdatePlayerStatus();
            }
            catch { }
            finally { _genreBusy = false; }
        }

        System.Windows.Media.Imaging.BitmapImage _netCover;
        bool _artBusy;

        async Task LoadArt(string url, string key)
        {
            _artBusy = true;
            try
            {
                var b = await _genres.GetArtAsync(url);
                if (key != _genreKey || b == null) return;
                _netCover = b;
                if (_lastMedia == null) return;
                _lastMedia.Cover ??= b;
                _artBusy = false;
                OnMediaInfo(_lastMedia);
                if (_settings.MediaStyle != "cd") SetCover(_lastMedia.CoverKey, _lastMedia.Cover);
            }
            catch { }
            finally { _artBusy = false; }
        }

        /// <summary>Development: if PCDECK_CDSHOT=folder, saves every design with the current cover as PNG.</summary>
        void DebugCdShots()
        {
            if (Environment.GetEnvironmentVariable("PCDECK_CDSHOT") is not string dir || dir.Length == 0) return;
            System.IO.Directory.CreateDirectory(dir);
            foreach (var (id, _, _) in CdView.Themes)
            {
                var v = new CdView { Static = true, Width = 600, Height = 600 };
                v.SetTheme(id);
                v.SetGenre(_genre);
                if (_lastMedia?.HasSession == true) v.SetTrack(_lastMedia.Cover, _lastMedia.Title, _lastMedia.Artist);
                var host = new Border { Background = new SolidColorBrush(Color.FromRgb(0x08, 0x08, 0x0A)), Child = v };
                host.Measure(new Size(600, 600));
                host.Arrange(new Rect(0, 0, 600, 600));
                host.UpdateLayout();
                var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(600, 600, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(host);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                using var fs = System.IO.File.Create(System.IO.Path.Combine(dir, id + ".png"));
                enc.Save(fs);
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "genre.txt"), $"{_lastMedia?.Artist} | {_lastMedia?.Title} | {_genre} | {CurrentTheme()}");
        }

        // ---------- Floating window ----------

        void UpdateCdWindowVisibility()
        {
            var m = _lastMedia;
            bool want = _settings.CdWindow && m?.HasSession == true && (!_settings.CdOnlySpotify || m.IsSpotify);
            if (want)
            {
                if (_cdWin == null) CreateCdWindow();
                if (!_cdWin.IsVisible) _cdWin.Show();
            }
            else if (_cdWin?.IsVisible == true) _cdWin.Hide();
        }

        void CreateCdWindow()
        {
            _cdWin = new CdPlayerWindow(_settings.CdSize, _settings.CdTopmost);
            _cdWin.Place(_settings.CdX, _settings.CdY);
            _cdWin.PrevRequested += async () => { await _media.Previous(); await Task.Delay(400); await UpdateMedia(); };
            _cdWin.PlayRequested += async () => { await _media.PlayPause(); await Task.Delay(250); await UpdateMedia(); };
            _cdWin.NextRequested += async () => { await _media.Next(); await Task.Delay(400); await UpdateMedia(); };
            _cdWin.CloseRequested += () => SetCdWindow(false);
            _cdWin.Changed += () =>
            {
                _settings.CdX = _cdWin.Left;
                _settings.CdY = _cdWin.Top;
                _settings.CdSize = _cdWin.Width;
                _settings.CdTopmost = _cdWin.Topmost;
                _settings.Save();
            };
            if (_lastMedia != null)
            {
                var v = _cdWin.View;
                v.SetTheme(CurrentTheme());
                v.SetGenre(_genre);
                v.SetTrack(_lastMedia.Cover, _lastMedia.Title, _lastMedia.Artist);
                v.SetPlaying(_lastMedia.IsPlaying);
                _cdWin.SetInfo(_lastMedia.Title, _lastMedia.Artist, _lastMedia.IsPlaying);
            }
        }

        void SetCdWindow(bool on)
        {
            _settings.CdWindow = on;
            _settings.Save();
            UpdateCdToggle();
            if (_lastMedia != null) OnMediaInfo(_lastMedia);
            else UpdateCdWindowVisibility();
            if (_sheetMode == "player") UpdatePlayerStatus();
        }

        void CloseCdWindow()
        {
            if (_cdWin == null) return;
            _cdWin.Close();
            _cdWin = null;
        }

        void CdToggle_Click(object sender, RoutedEventArgs e) => SetCdWindow(!_settings.CdWindow);

        void UpdateCdToggle()
        {
            bool on = _settings.CdWindow;
            CdToggleBtn.Background = on ? (Brush)FindResource("AccMedia") : (Brush)FindResource("KeyBg");
            var fg = on ? (Brush)FindResource("Bg") : (Brush)FindResource("Text2");
            CdToggleRing.Stroke = CdToggleHole.Stroke = fg;
            CdToggleBtn.ToolTip = on ? "CD oynatıcıyı kapat" : "Ekranda CD oynatıcı aç";
        }

        // ---------- Widget view ----------

        void ApplyMediaStyle()
        {
            bool cd = _settings.MediaStyle == "cd";
            _tileCd.Visibility = cd ? Visibility.Visible : Visibility.Collapsed;
            CoverImage.Visibility = cd ? Visibility.Collapsed : Visibility.Visible;
            CoverPlaceholder.Visibility = cd || CoverImage.Background != null ? Visibility.Collapsed : Visibility.Visible;
            CoverBox.Background = cd ? Brushes.Transparent : new SolidColorBrush(Color.FromRgb(0x1F, 0x22, 0x2A));
            CoverBox.Width = CoverBox.Height = cd ? 262 : 230;
            CoverBox.Margin = cd ? new Thickness(-14, -16, -8, -16) : new Thickness(0);
            if (cd && _lastMedia != null) OnMediaInfo(_lastMedia);
        }

        // ---------- Settings window ----------

        TextBlock _playerStatus;
        WrapPanel _themeWrap;
        StackPanel _styleRow;

        void MediaSettings_Click(object sender, RoutedEventArgs e) => OpenPlayerSheet();

        void OpenPlayerSheet()
        {
            var body = new StackPanel();
            body.Children.Add(SwitchRow("Ekranda CD oynatıcı",
                "Müzik çalarken ekranda dönen bir CD belirir. Sürükleyerek taşı, fare tekerleğiyle büyüt/küçült, çift tıkla durdur/oynat.",
                _settings.CdWindow, v => SetCdWindow(v)));
            body.Children.Add(SwitchRow("Yalnızca Spotify çalarken",
                "Kapalıysa YouTube, tarayıcı veya başka bir oynatıcı çalarken de görünür.",
                _settings.CdOnlySpotify, v => { _settings.CdOnlySpotify = v; _settings.Save(); UpdateCdWindowVisibility(); }));
            body.Children.Add(SwitchRow("Her zaman üstte",
                "CD oynatıcı diğer pencerelerin üstünde kalır.",
                _settings.CdTopmost, v => { _settings.CdTopmost = v; _settings.Save(); _cdWin?.SetTopmost(v); }));

            body.Children.Add(SectionLabel("WİDGET GÖRÜNÜMÜ", 18));
            _styleRow = new StackPanel { Orientation = Orientation.Horizontal };
            body.Children.Add(_styleRow);
            BuildStyleRow();

            body.Children.Add(SectionLabel("TASARIM", 22));
            _playerStatus = new TextBlock { Style = (Style)FindResource("Sub"), FontSize = 14, Margin = new Thickness(0, -4, 0, 10), TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None };
            body.Children.Add(_playerStatus);
            _themeWrap = new WrapPanel { Margin = new Thickness(-6, 0, -6, 0) };
            body.Children.Add(_themeWrap);
            BuildThemeButtons();
            UpdatePlayerStatus();

            OpenSheet("Oynatıcı", "CD oynatıcı ve görünüm", "", (Brush)FindResource("AccMedia"),
                new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 1010, 960,
                () => { _playerStatus = null; _themeWrap = null; _styleRow = null; }, "player");
            if (_lastMedia != null) OnMediaInfo(_lastMedia); // look up the genre now if it has not been looked up yet
            UpdatePlayerStatus();
        }

        FrameworkElement SwitchRow(string title, string sub, bool value, Action<bool> set)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sp = new StackPanel { Margin = new Thickness(0, 0, 20, 0) };
            sp.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold });
            sp.Children.Add(new TextBlock { Text = sub, Style = (Style)FindResource("Sub"), FontSize = 13.5, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None, Margin = new Thickness(0, 3, 0, 0) });
            g.Children.Add(sp);
            var sw = new ToggleButton { Style = (Style)FindResource("Switch"), Background = (Brush)FindResource("AccMedia"), IsChecked = value, VerticalAlignment = VerticalAlignment.Center };
            sw.Click += (_, _) => set(sw.IsChecked == true);
            Grid.SetColumn(sw, 1);
            g.Children.Add(sw);
            return g;
        }

        void BuildStyleRow()
        {
            if (_styleRow == null) return;
            _styleRow.Children.Clear();
            foreach (var (id, name, glyph) in new[] { ("classic", "Klasik", ""), ("cd", "CD", "") })
            {
                bool sel = _settings.MediaStyle == id;
                var b = new Button
                {
                    Style = (Style)FindResource("Key"), Width = 190, Height = 64, Margin = new Thickness(0, 0, 12, 0),
                    BorderBrush = sel ? (Brush)FindResource("AccMedia") : Brushes.Transparent, BorderThickness = new Thickness(2)
                };
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = glyph, FontSize = 18, Foreground = sel ? (Brush)FindResource("AccMedia") : (Brush)FindResource("Text2") });
                sp.Children.Add(new TextBlock { Text = name, FontSize = 16, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
                b.Content = sp;
                b.Click += (_, _) =>
                {
                    _settings.MediaStyle = id;
                    _settings.Save();
                    ApplyMediaStyle();
                    BuildStyleRow();
                };
                _styleRow.Children.Add(b);
            }
        }

        void BuildThemeButtons()
        {
            if (_themeWrap == null) return;
            _themeWrap.Children.Clear();
            string sel = _settings.CdTheme ?? "auto";
            _themeWrap.Children.Add(ThemeButton("auto", "Otomatik", "Müziğin türüne göre", sel == "auto", CurrentTheme()));
            foreach (var (id, name, genres) in CdView.Themes)
                _themeWrap.Children.Add(ThemeButton(id, name, genres, sel == id, id));
        }

        Button ThemeButton(string id, string name, string sub, bool selected, string previewTheme)
        {
            var b = new Button
            {
                Style = (Style)FindResource("Key"), Width = 178, Height = 196, Margin = new Thickness(6), Padding = new Thickness(8),
                BorderBrush = selected ? (Brush)FindResource("AccMedia") : Brushes.Transparent, BorderThickness = new Thickness(2),
                ToolTip = sub
            };
            var sp = new StackPanel();
            var preview = new CdView { Static = true, Width = 116, Height = 116, HorizontalAlignment = HorizontalAlignment.Center };
            preview.SetTheme(previewTheme);
            preview.SetGenre(id == "auto" ? _genre : "");
            if (_lastMedia?.HasSession == true) preview.SetTrack(_lastMedia.Cover, _lastMedia.Title, _lastMedia.Artist);
            sp.Children.Add(preview);
            sp.Children.Add(new TextBlock { Text = name, FontSize = 16, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) });
            sp.Children.Add(new TextBlock { Text = sub, Style = (Style)FindResource("Sub"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) });
            b.Content = sp;
            b.Click += (_, _) =>
            {
                _settings.CdTheme = id;
                _settings.Save();
                if (_lastMedia != null) OnMediaInfo(_lastMedia);
                BuildThemeButtons();
                UpdatePlayerStatus();
            };
            return b;
        }

        void UpdatePlayerStatus()
        {
            if (_playerStatus == null) return;
            string theme = CdView.ThemeName(CurrentTheme());
            if (_lastMedia?.HasSession != true)
                _playerStatus.Text = "Şu an çalan bir şey yok. Otomatik modda tasarım çalan şarkının türüne göre seçilir.";
            else if (_settings.CdTheme is null or "auto")
                _playerStatus.Text = _genreBusy ? $"“{_lastMedia.Title}” için tür aranıyor…"
                    : string.IsNullOrEmpty(_genre) ? $"“{_lastMedia.Title}” için tür bulunamadı → {theme}"
                    : $"Şu an: {_genre} → {theme}";
            else _playerStatus.Text = $"Sabit tasarım: {theme}. Türe göre değişmesi için Otomatik'i seç.";
            // The preview on the Automatic card changes with the genre
            if (_themeWrap?.Children.Count > 0 && _themeWrap.Children[0] is Button ab && ab.Content is StackPanel sp && sp.Children[0] is CdView pv)
            {
                pv.SetTheme(GenreService.ThemeFor(_genre, _lastMedia?.Title));
                pv.SetGenre(_genre);
            }
        }
    }
}
