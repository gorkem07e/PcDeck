using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PcDeck.Services;

namespace PcDeck
{
    // Macro keys: as many keys as the tile size (W × H), drag to rearrange,
    // ready-made app list and website keys that open in Opera.
    public partial class MainWindow
    {
        int _macroCols, _macroRows;

        // ---------- Ready-made apps ----------

        sealed record PresetDef(string Id, string Name, string Match = null, string Url = null, string Launch = null);

        static readonly PresetDef[] Presets =
        {
            new("steam", "Steam", @"^Steam$"),
            new("opera", "Opera", @"^Opera(?!.*(Uninstall|Kaldır|Update|Güncelle))"),
            new("discord", "Discord", @"^Discord$"),
            new("epic", "Epic Games", @"^Epic Games Launcher"),
            new("x6", "Attack Shark X6", @"Attack\s*Shark.*X6"),
            new("ssgg", "SteelSeries GG", @"^SteelSeries GG$"),
            new("spotify", "Spotify", @"^Spotify$"),
            new("claude", "Claude", @"^Claude$"),
            new("youtube", "YouTube", Url: "https://www.youtube.com"),
            new("kick", "Kick", Url: "https://kick.com"),
            new("hbomax", "HBO Max", Url: "https://www.hbomax.com"),
            new("ea", "EA app", @"^EA( app| Desktop)?$"),
            new("valorant", "VALORANT", @"^VALORANT$"),
            new("cs2", "Counter-Strike 2", @"^Counter-Strike( 2| Global Offensive)$", Launch: "steam://rungameid/730"),
        };

        static (string Name, string Parsing) FindApp(List<(string Name, string Parsing)> apps, string pattern) =>
            apps.FirstOrDefault(a => Regex.IsMatch(a.Name, pattern, RegexOptions.IgnoreCase));

        /// <summary>Links a ready-made item to the app on this computer; null if it is not installed.</summary>
        static MacroItem ResolvePreset(PresetDef p, List<(string Name, string Parsing)> apps)
        {
            if (p.Url != null) return new MacroItem { Name = p.Name, Preset = p.Id, Url = p.Url, Path = p.Url };
            var app = FindApp(apps, p.Match);
            if (app.Name == null && p.Id == "cs2") app = FindApp(apps, @"^Steam$"); // If there is no CS2 shortcut, open it through Steam
            if (app.Name == null) return null;
            string icon = @"shell:AppsFolder\" + app.Parsing;
            bool direct = app.Parsing.Contains("://") || (System.IO.Path.IsPathRooted(app.Parsing) && File.Exists(app.Parsing));
            return new MacroItem { Name = p.Name, Preset = p.Id, Icon = icon, Path = p.Launch ?? (direct ? app.Parsing : icon) };
        }

        // ---------- Keys ----------

        void BuildMacros()
        {
            var (w, h) = MacroSize();
            _macroCols = w;
            _macroRows = h;
            int n = w * h;
            while (_settings.Macros.Count < n) _settings.Macros.Add(null);
            MacroGrid.Columns = w;
            MacroGrid.Rows = h;
            MacroGrid.Children.Clear();
            for (int i = 0; i < n; i++) MacroGrid.Children.Add(CreateMacroKey(i));
        }

        Button CreateMacroKey(int i)
        {
            var item = _settings.Macros[i];
            var btn = new Button
            {
                Style = (Style)FindResource("Key"),
                Margin = new Thickness(5),
                Padding = new Thickness(6),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            btn.Click += (_, _) =>
            {
                var m = _settings.Macros[i];
                if (m == null) OpenPicker(i); else LaunchMacro(m);
            };

            if (item == null)
            {
                btn.Background = Brushes.Transparent;
                btn.BorderBrush = (Brush)FindResource("TileBorder");
                btn.BorderThickness = new Thickness(1.5);
                btn.Content = new TextBlock
                {
                    Style = (Style)FindResource("Icon"),
                    Text = "",
                    FontSize = 24,
                    Foreground = (Brush)FindResource("Text3"),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                btn.ToolTip = "Uygulama ekle";
                return btn;
            }

            btn.Content = MacroContent(item, 46, 12.5);
            btn.ToolTip = item.Name + "  (sürükle: taşı · sağ tık: değiştir / kaldır)";

            var menu = new ContextMenu();
            var change = new MenuItem { Header = "Değiştir…" };
            change.Click += (_, _) => OpenPicker(i);
            var remove = new MenuItem { Header = "Kaldır" };
            remove.Click += (_, _) => { _settings.Macros[i] = null; _settings.Save(); BuildMacros(); };
            menu.Items.Add(change);
            menu.Items.Add(remove);
            btn.ContextMenu = menu;
            return btn;
        }

        /// <summary>Icon + name.</summary>
        StackPanel MacroContent(MacroItem item, double iconSize, double fontSize)
        {
            var img = new Image { Width = iconSize, Height = iconSize, Margin = new Thickness(0, 2, 0, 7), HorizontalAlignment = HorizontalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            if (!string.IsNullOrEmpty(item.Url)) img.Clip = new RectangleGeometry(new Rect(0, 0, iconSize, iconSize), iconSize * 0.22, iconSize * 0.22);
            var name = new TextBlock
            {
                Text = item.Name,
                FontSize = fontSize,
                Foreground = (Brush)FindResource("Text2"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(img);
            sp.Children.Add(name);
            _ = LoadMacroIconAsync(img, item);
            return sp;
        }

        // ---------- Dragging keys to rearrange them ----------

        int _mPress = -1, _mTarget = -1;
        Point _mPt;
        bool _mDragging;
        TranslateTransform _mT;

        void InitMacroDrag()
        {
            MacroGrid.PreviewMouseLeftButtonDown += MacroDown;
            MacroGrid.PreviewMouseMove += MacroMove;
            MacroGrid.PreviewMouseLeftButtonUp += MacroUp;
            // The event bubbles: the key releasing its own capture must not cancel the drag
            MacroGrid.LostMouseCapture += (_, e) => { if (e.OriginalSource == MacroGrid && _mDragging) EndMacroDrag(commit: false); };
        }

        int MacroIndexOf(object source)
        {
            var d = source as DependencyObject;
            while (d != null)
            {
                if (d is UIElement u && VisualTreeHelper.GetParent(d) == MacroGrid) return MacroGrid.Children.IndexOf(u);
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return -1;
        }

        void MacroDown(object sender, MouseButtonEventArgs e)
        {
            if (_editMode) return;
            _mPress = MacroIndexOf(e.OriginalSource);
            _mPt = e.GetPosition(MacroGrid);
        }

        void MacroMove(object sender, MouseEventArgs e)
        {
            if (_mPress < 0) return;
            if (e.LeftButton != MouseButtonState.Pressed) { EndMacroDrag(commit: false); return; }
            var p = e.GetPosition(MacroGrid);
            var d = p - _mPt;
            var key = (UIElement)MacroGrid.Children[_mPress];
            if (!_mDragging)
            {
                if (d.Length < 8) return;
                Panel.SetZIndex(key, 10);
                key.Opacity = 0.85;
                key.RenderTransform = _mT = new TranslateTransform();
                _mDragging = true;
                MacroGrid.CaptureMouse(); // the key's own click is cancelled (capture may re-enter this handler)
            }
            if (_mT == null || _mPress < 0) return;
            _mT.X = d.X;
            _mT.Y = d.Y;

            int target = -1;
            for (int i = 0; i < MacroGrid.Children.Count; i++)
            {
                if (i == _mPress) continue;
                var c = (FrameworkElement)MacroGrid.Children[i];
                if (c.TransformToAncestor(MacroGrid).TransformBounds(new Rect(c.RenderSize)).Contains(p)) { target = i; break; }
            }
            if (target != _mTarget)
            {
                if (_mTarget >= 0) ((UIElement)MacroGrid.Children[_mTarget]).Opacity = 1;
                _mTarget = target;
                if (target >= 0) ((UIElement)MacroGrid.Children[target]).Opacity = 0.45;
            }
            e.Handled = true;
        }

        void MacroUp(object sender, MouseButtonEventArgs e)
        {
            if (_mDragging) { EndMacroDrag(commit: true); e.Handled = true; }
            else _mPress = -1;
        }

        void EndMacroDrag(bool commit)
        {
            int from = _mPress, to = _mTarget;
            bool was = _mDragging;
            _mDragging = false;
            _mPress = _mTarget = -1;
            _mT = null;
            if (MacroGrid.IsMouseCaptured) MacroGrid.ReleaseMouseCapture();
            if (!was) return;
            if (commit && from >= 0 && to >= 0)
            {
                (_settings.Macros[from], _settings.Macros[to]) = (_settings.Macros[to], _settings.Macros[from]);
                _settings.Save();
            }
            BuildMacros();
        }

        // ---------- App picker ----------

        int _pickIndex = -1;

        async void OpenPicker(int i)
        {
            _pickIndex = i;
            PickerPanel.Children.Clear();
            PickerStatus.Text = "Uygulamalar aranıyor…";
            Picker.Visibility = Visibility.Visible;
            EnsurePanelForPopup();

            var apps = await ShellIcons.ListAppsAsync();
            if (_pickIndex != i || Picker.Visibility != Visibility.Visible) return;
            PickerStatus.Text = "";

            foreach (var p in Presets)
            {
                var item = ResolvePreset(p, apps);
                var b = new Button
                {
                    Style = (Style)FindResource("Key"),
                    Width = 152, Height = 132,
                    Margin = new Thickness(6),
                    Padding = new Thickness(8),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch
                };
                if (item != null)
                {
                    b.Content = MacroContent(item, 52, 14);
                    b.ToolTip = p.Url != null ? "Opera'da " + p.Url + " açılır" : null;
                    b.Click += (_, _) => SetMacro(item);
                }
                else
                {
                    var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    sp.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = "", FontSize = 30, Foreground = (Brush)FindResource("Text3"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 12) });
                    sp.Children.Add(new TextBlock { Text = p.Name, FontSize = 14, Foreground = (Brush)FindResource("Text2"), HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                    sp.Children.Add(new TextBlock { Text = "Yüklü değil", FontSize = 11.5, Foreground = (Brush)FindResource("Text3"), HorizontalAlignment = HorizontalAlignment.Center });
                    b.Content = sp;
                    b.IsEnabled = false;
                    b.Opacity = 0.45;
                }
                PickerPanel.Children.Add(b);
            }
        }

        void SetMacro(MacroItem item)
        {
            if (_pickIndex < 0 || _pickIndex >= _settings.Macros.Count) return;
            _settings.Macros[_pickIndex] = item;
            _settings.Save();
            ClosePicker();
            BuildMacros();
        }

        void ClosePicker()
        {
            Picker.Visibility = Visibility.Collapsed;
            PickerPanel.Children.Clear();
            HidePanelAfterPopup();
        }

        void PickerBackdrop_Click(object sender, MouseButtonEventArgs e) => ClosePicker();
        void PickerClose_Click(object sender, RoutedEventArgs e) => ClosePicker();

        void PickerBrowse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Makro tuşu için uygulama seç",
                Filter = "Uygulamalar ve kısayollar|*.exe;*.lnk;*.url;*.bat;*.cmd|Tüm dosyalar|*.*",
                DereferenceLinks = false,
                InitialDirectory = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs")
            };
            if (dlg.ShowDialog(this) != true) return;
            SetMacro(new MacroItem { Path = dlg.FileName, Name = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName) });
        }

        // ---------- Launching ----------

        static void LaunchMacro(MacroItem m)
        {
            try
            {
                if (!string.IsNullOrEmpty(m.Url)) { OpenSite(m.Url); return; }
                // Start apps through Windows Explorer so they do not run as administrator when the dashboard does
                if (App.IsAdmin || m.Path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
                    Process.Start(new ProcessStartInfo("explorer.exe", "\"" + m.Path + "\"") { UseShellExecute = false });
                else
                    Process.Start(new ProcessStartInfo(m.Path) { UseShellExecute = true });
            }
            catch { }
        }

        static string FindOpera()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            foreach (var dir in new[] { System.IO.Path.Combine(local, "Programs", "Opera GX"), System.IO.Path.Combine(local, "Programs", "Opera"),
                                        System.IO.Path.Combine(pf, "Opera GX"), System.IO.Path.Combine(pf, "Opera") })
                foreach (var exe in new[] { "opera.exe", "launcher.exe" })
                {
                    var p = System.IO.Path.Combine(dir, exe);
                    if (File.Exists(p)) return p;
                }
            return null;
        }

        /// <summary>Opens the site in Opera (or in the default browser if Opera is not installed).</summary>
        static void OpenSite(string url)
        {
            string opera = FindOpera();
            if (opera == null)
            {
                if (App.IsAdmin) Process.Start(new ProcessStartInfo("explorer.exe", "\"" + url + "\"") { UseShellExecute = false });
                else Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                return;
            }
            if (!App.IsAdmin)
            {
                Process.Start(new ProcessStartInfo(opera, url) { UseShellExecute = false, WorkingDirectory = System.IO.Path.GetDirectoryName(opera) });
                return;
            }
            // In administrator mode: to open Opera as a normal user, create a shortcut with the address and run it through Explorer
            string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PcDeck", "links");
            Directory.CreateDirectory(dir);
            string lnk = System.IO.Path.Combine(dir, new Uri(url).Host + ".lnk");
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic sc = shell.CreateShortcut(lnk);
            sc.TargetPath = opera;
            sc.Arguments = url;
            sc.WorkingDirectory = System.IO.Path.GetDirectoryName(opera);
            sc.Save();
            Marshal.FinalReleaseComObject(sc);
            Marshal.FinalReleaseComObject(shell);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + lnk + "\"") { UseShellExecute = false });
        }

        // ---------- Icons ----------

        static async Task LoadMacroIconAsync(Image img, MacroItem m)
        {
            BitmapSource src = null;
            try
            {
                if (!string.IsNullOrEmpty(m.Url)) src = await ShellIcons.SiteIconAsync(m.Url);
                else if (!string.IsNullOrEmpty(m.Icon)) src = await ShellIcons.ShellImageAsync(m.Icon);
            }
            catch { }
            if (src != null) { img.Source = src; return; }
            if (string.IsNullOrEmpty(m.Url) && !string.IsNullOrEmpty(m.Path) && !m.Path.Contains("://") && !m.Path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
                await LoadIconAsync(img, m.Path);
        }

        /// <summary>Finds the target of a .lnk shortcut (so the icon has no shortcut arrow).</summary>
        static string ResolveShortcut(string path)
        {
            if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return path;
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic sc = shell.CreateShortcut(path);
                string target = sc.TargetPath;
                Marshal.FinalReleaseComObject(sc);
                Marshal.FinalReleaseComObject(shell);
                if (!string.IsNullOrEmpty(target) && File.Exists(target)) return target;
            }
            catch { }
            return path;
        }

        static async Task LoadIconAsync(Image img, string path)
        {
            path = await Task.Run(() => ResolveShortcut(path));
            try
            {
                var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(path);
                using var thumb = await file.GetThumbnailAsync(Windows.Storage.FileProperties.ThumbnailMode.SingleItem, 96,
                    Windows.Storage.FileProperties.ThumbnailOptions.ResizeThumbnail);
                if (thumb != null && thumb.Size > 0)
                {
                    var ms = new MemoryStream();
                    await thumb.AsStreamForRead().CopyToAsync(ms);
                    ms.Position = 0;
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    img.Source = bmp;
                    return;
                }
            }
            catch { }

            // Fallback: the shell's 32 px icon
            try
            {
                var info = new SHFILEINFO();
                if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), 0x100 /*SHGFI_ICON*/) != IntPtr.Zero && info.hIcon != IntPtr.Zero)
                {
                    var src = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    DestroyIcon(info.hIcon);
                    img.Source = src;
                }
            }
            catch { }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO info, uint size, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    }
}
