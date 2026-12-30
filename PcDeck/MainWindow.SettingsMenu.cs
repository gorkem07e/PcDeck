using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace PcDeck
{
    // Small menu opened by the settings button at the top right.
    public partial class MainWindow
    {
        void SettingsBtn_Click(object sender, RoutedEventArgs e)
        {
            if (SettingsMenu.Visibility == Visibility.Visible) { CloseSettingsMenu(); return; }
            BuildSettingsMenu();
            SettingsMenu.Visibility = Visibility.Visible;
            SettingsBtn.Background = (Brush)FindResource("KeyPress");
        }

        void SettingsBackdrop_Click(object sender, MouseButtonEventArgs e) => CloseSettingsMenu();

        void CloseSettingsMenu()
        {
            SettingsMenu.Visibility = Visibility.Collapsed;
            SettingsBtn.ClearValue(BackgroundProperty);
        }

        void BuildSettingsMenu()
        {
            var p = SettingsMenuPanel;
            p.Children.Clear();
            p.Children.Add(MenuRow("", "AccFps", "Widget'ları düzenle", null, () => { CloseSettingsMenu(); SetEditMode(true); }));

            var pin = new ToggleButton { Style = (Style)FindResource("Switch"), Background = (Brush)FindResource("AccFps"), IsChecked = Topmost, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
            p.Children.Add(MenuRow("", "AccFps", "Her zaman üstte", pin, () => { ToggleTopmost(); pin.IsChecked = Topmost; }));

            int mons = Services.Native.GetMonitors().Count;
            var monRow = MenuRow("", "AccCpu", "Sonraki ekrana taşı", Hint(mons < 2 ? "tek ekran" : $"{mons} ekran"), () => { CloseSettingsMenu(); MoveToNextMonitor(); });
            monRow.IsEnabled = mons >= 2;
            p.Children.Add(monRow);

            var game = new ToggleButton { Style = (Style)FindResource("Switch"), Background = (Brush)FindResource("AccFps"), IsChecked = _settings.GameModeAuto, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
            p.Children.Add(MenuRow("", "AccFps", _gameActive ? "Oyun modu · aktif" : "Oyun modu", game, () =>
            {
                _settings.GameModeAuto = !_settings.GameModeAuto; _settings.Save(); game.IsChecked = _settings.GameModeAuto;
                if (!_settings.GameModeAuto) SetGameMode(false);
                _tray?.Refresh();
            }));
            var tray = new ToggleButton { Style = (Style)FindResource("Switch"), Background = (Brush)FindResource("AccFps"), IsChecked = _settings.TrayOnMinimize, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
            p.Children.Add(MenuRow("", "AccCpu", "Küçültünce tepsiye gizle", tray, () => { _settings.TrayOnMinimize = !_settings.TrayOnMinimize; _settings.Save(); tray.IsChecked = _settings.TrayOnMinimize; }));

#if !SHARE
            p.Children.Add(new Border { Height = 1, Background = (Brush)FindResource("TileBorder"), Margin = new Thickness(10, 6, 10, 6) });
            p.Children.Add(MenuRow("", "AccBright", "Klavye ışığı", Hint(KbMenuHint()), () => { CloseSettingsMenu(); OpenKeyboardSheet(); }));
#endif
        }

        TextBlock Hint(string text) => new() { Text = text, Style = (Style)FindResource("Sub"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };

        Button MenuRow(string glyph, string accent, string text, FrameworkElement right, Action click)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = glyph, FontSize = 19, Foreground = (Brush)FindResource(accent) });
            var t = new TextBlock { Text = text, FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            if (right != null) { Grid.SetColumn(right, 2); g.Children.Add(right); }
            var b = new Button { Style = (Style)FindResource("RowButton"), Height = 54, Padding = new Thickness(12, 0, 12, 0), Content = g, Margin = new Thickness(0, 1, 0, 1), BorderThickness = new Thickness(0) };
            b.Click += (_, _) => click();
            return b;
        }
    }
}
