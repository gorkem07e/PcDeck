using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PcDeck.Services;

namespace PcDeck
{
    // Detached widget windows: the button shown on hover moves a widget to its own window and the dashboard hides in the tray.
    // Any number of widgets can be detached; a "put back" box stays in their place in the dashboard.
    public partial class MainWindow
    {
        readonly Dictionary<string, WidgetWindow> _widgets = new();
        bool _autoShown;  // the dashboard was opened only to show a window (network list, settings…); it hides again when that closes

        bool _exiting;

        void InitWidgets()
        {
            bool widgetsOnly = _settings.WidgetsOnly;
            Closing += (_, _) => _exiting = true;
            IsVisibleChanged += (_, _) => OnPanelShownChanged();
            StateChanged += (_, _) => OnPanelShownChanged();
            Loaded += (_, _) =>
            {
                foreach (var i in _settings.WidgetWindows.Where(i => i.Open).ToList())
                    if (_tiles.ContainsKey(i.Id)) OpenWidgetWindow(i, activate: false);
                    else i.Open = false;
                // If only widgets were on screen when the app last closed, it opens the same way
                if (widgetsOnly && _widgets.Count > 0) Dispatcher.BeginInvoke(DispatcherPriority.Background, Hide);
            };
        }

        void OnPanelShownChanged()
        {
            if (_exiting) return;
            UpdateWidgetVisibility();
            bool only = !PanelShown && _widgets.Count > 0;
            if (IsLoaded && only != _settings.WidgetsOnly) { _settings.WidgetsOnly = only; _settings.Save(); }
        }

        /// <summary>While the dashboard is open, detached widgets that overlap it are hidden (so they do not cover it); they return when it hides.</summary>
        void UpdateWidgetVisibility()
        {
            bool shown = GetWindowRect(new WindowInteropHelper(this).Handle, out var a) && PanelShown;
            foreach (var w in _widgets.Values)
            {
                bool covers = shown && GetWindowRect(new WindowInteropHelper(w).Handle, out var b)
                              && b.Left < a.Right && a.Left < b.Right && b.Top < a.Bottom && a.Top < b.Bottom;
                if (covers) { if (w.IsVisible) w.Hide(); }
                else if (!w.IsVisible) w.Show();
            }
        }

        /// <summary>The "separate window" button at the top right of a widget, visible on hover.</summary>
        Button CreateDetachButton(TileHost t)
        {
            // On widgets that have their own button/switch at the top right, it goes to the left of that
            var margin = t.Def.Id switch
            {
                "ping" or "ram" or "volume" or "mic" => new Thickness(0, 10, 55, 0),
                "media" => new Thickness(0, 16, 101, 0),
                "wifi" or "bt" => new Thickness(0, 10, 83, 0),
                "macros" => new Thickness(0, -4, -4, 0),
                _ => new Thickness(0, 10, 13, 0)
            };
            var b = new Button
            {
                Style = (Style)FindResource("Key"), Width = 36, Height = 32, Padding = new Thickness(0), Margin = margin,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Visibility = Visibility.Collapsed, ToolTip = "Ayrı pencerede göster",
                Content = new TextBlock { Style = (Style)FindResource("Icon"), Text = "\uE8A7", FontSize = 14, Foreground = (Brush)FindResource("Text2") }
            };
            b.Click += (_, _) => DetachWidget(t.Def.Id);
            t.Host.MouseEnter += (_, _) => { if (!_editMode && !_widgets.ContainsKey(t.Def.Id)) b.Visibility = Visibility.Visible; };
            t.Host.MouseLeave += (_, _) => b.Visibility = Visibility.Collapsed;
            return b;
        }

        void ToggleWidget(string id)
        {
            if (_widgets.ContainsKey(id)) AttachWidget(id); else DetachWidget(id);
        }

        void DetachWidget(string id)
        {
            if (_widgets.ContainsKey(id) || !_tiles.TryGetValue(id, out var t)) return;
            if (_editMode) SetEditMode(false);

            var info = _settings.WidgetWindows.FirstOrDefault(i => i.Id == id);
            bool known = info != null;
            if (!known) _settings.WidgetWindows.Add(info = new WidgetWindowInfo { Id = id });

            // Size: as it currently is in the dashboard, but large enough for the content even with shortened rows
            bool placed = _place.TryGetValue(id, out var p);
            var l = LayoutOf(id);
            int cw = placed ? p.W : l.W, ch = placed ? p.H : l.H;
            info.CellsW = cw;
            info.CellsH = ch;
            info.W = Math.Round(Math.Max(placed ? ColW * cw : 0, cw * CellW) - 12);
            info.H = Math.Round(Math.Max(placed ? RowH * ch : 0, ch * CellH) - 12);

            // When detached for the first time (or if its old place is no longer on screen) it opens where it was in the dashboard
            var o = Board.PointToScreen(new Point(0, 0));
            double px = Math.Max(0.1, (Board.PointToScreen(new Point(1000, 0)).X - o.X) / 1000);
            if (!known) info.Scale = px / VisualTreeHelper.GetDpi(this).DpiScaleX;
            if (!known || !OnScreen(info))
            {
                double s = info.Scale * VisualTreeHelper.GetDpi(this).DpiScaleX; // pixels / design units
                double x = o.X + ((placed ? p.Col * ColW : 0) + 6) * px, y = o.Y + ((placed ? p.Row * RowH : 0) + 6) * px;
                // Keep it from going under the taskbar or off the screen
                if (_monitor is { } m)
                {
                    x = Math.Max(m.WorkArea.Left + 6, Math.Min(x, m.WorkArea.Right - info.W * s - 6));
                    y = Math.Max(m.WorkArea.Top + 6, Math.Min(y, m.WorkArea.Bottom - info.H * s - 6));
                }
                info.X = Math.Round(x);
                info.Y = Math.Round(y - WidgetWindow.StripPixels(s));
            }

            OpenWidgetWindow(info, activate: true);
            _autoShown = false;
            if (PanelShown) Hide();
            _settings.Save();
        }

        static bool OnScreen(WidgetWindowInfo i)
        {
            double s = i.Scale, x = i.X + i.W * s / 2, y = i.Y + i.H * s / 2;
            return Native.GetMonitors().Any(m => x > m.Bounds.Left && x < m.Bounds.Right && y > m.Bounds.Top && y < m.Bounds.Bottom);
        }

        void OpenWidgetWindow(WidgetWindowInfo info, bool activate)
        {
            var t = _tiles[info.Id];
            if (!OnScreen(info) && Native.GetMonitors().FirstOrDefault(m => m.IsPrimary) is { } pm)
            {
                info.X = pm.WorkArea.Left + 40;
                info.Y = pm.WorkArea.Top + 40;
            }
            t.Host.Children.Remove(t.Tile);
            t.Placeholder = CreatePlaceholder(t);
            t.Host.Children.Insert(0, t.Placeholder);
            t.Detach.Visibility = Visibility.Collapsed;

            var w = new WidgetWindow(info, t.Tile, t.Def.Name, this, src => IsInteractive(src, null)) { ShowActivated = activate };
            _widgets[info.Id] = w;
            info.Open = true;
            w.Changed += _settings.Save;
            w.ReturnRequested += () => AttachWidget(info.Id);
            w.MenuRequested += () => _tray?.ShowWidgetMenu();
            w.KeyDown += (_, e) => { if (e.Key == Key.F5) { RefreshAll(); e.Handled = true; } };
            w.Show();
            w.ShowActivated = false; // later shows must not steal the focus
            if (!activate) UpdateWidgetVisibility(); // if the dashboard is visible at startup, do not cover it
            ApplyLayout();
            _tray?.Refresh();
        }

        /// <summary>Puts the widget back in the dashboard; if it was the last detached one, the dashboard opens too.</summary>
        void AttachWidget(string id, bool showPanel = true)
        {
            if (!_widgets.Remove(id, out var w)) return;
            var t = _tiles[id];
            w.Info.Open = false;
            w.ReleaseTile();
            t.Host.Children.Remove(t.Placeholder);
            t.Placeholder = null;
            t.Host.Children.Insert(0, t.Tile);
            ApplyLayout();
            _settings.Save();
            _tray?.Refresh();
            if (showPanel && _widgets.Count == 0 && !PanelShown) ShowPanel();
        }

        void AttachAllWidgets()
        {
            foreach (var id in _widgets.Keys.ToList()) AttachWidget(id);
        }

        Border CreatePlaceholder(TileHost t)
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = t.Def.Glyph, FontSize = 26, Foreground = (Brush)FindResource("Text3"), HorizontalAlignment = HorizontalAlignment.Center });
            sp.Children.Add(new TextBlock { Text = t.Def.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Text2"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) });
            sp.Children.Add(new TextBlock { Text = "Ayrı pencerede", FontSize = 13, Foreground = (Brush)FindResource("Text3"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 12) });
            var b = new Button { Style = (Style)FindResource("Key"), Height = 38, Padding = new Thickness(18, 0, 18, 0), HorizontalAlignment = HorizontalAlignment.Center, Content = new TextBlock { Text = "Geri al", FontSize = 14 } };
            b.Click += (_, _) => AttachWidget(t.Def.Id);
            sp.Children.Add(b);
            return new Border
            {
                Style = (Style)FindResource("Tile"), Background = (Brush)FindResource("Bg"), Padding = new Thickness(10),
                Child = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = sp }
            };
        }

        void CloseWidgetsOnExit()
        {
            _autoShown = false;
            foreach (var w in _widgets.Values) w.ForceClose(); // Open stays true: they open detached again on the next launch
            _widgets.Clear();
        }

        // ---------- Windows opened while the dashboard is hidden (Wi-Fi list, sound settings, macro picker…) ----------

        bool PopupOpen => Sheet.Visibility == Visibility.Visible || Picker.Visibility == Visibility.Visible || _overlayMode != null;

        void EnsurePanelForPopup()
        {
            if (!PanelShown) { ShowPanel(); _autoShown = true; }
            else if (_widgets.Values.Any(w => w.IsActive)) Activate();
        }

        void HidePanelAfterPopup()
        {
            if (!_autoShown) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (!_autoShown || PopupOpen) return;
                _autoShown = false;
                if (_widgets.Count > 0) Hide();
            });
        }
    }
}
