using System;
using System.Windows;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace PcDeck
{
    // System tray icon: when minimized, the dashboard hides in the tray instead of the taskbar.
    public partial class MainWindow
    {
        TrayIcon _tray;

        void InitTray()
        {
            _tray = new TrayIcon(this);
            StateChanged += (_, _) =>
            {
                if (WindowState == WindowState.Minimized && _settings.TrayOnMinimize) Hide();
                _tray.Refresh();
            };
            IsVisibleChanged += (_, _) => _tray.Refresh();
        }

        void DisposeTray()
        {
            _tray?.Dispose();
            _tray = null;
        }

        bool PanelShown => IsVisible && WindowState != WindowState.Minimized;

        void ShowPanel() => BringToFront();

        void TogglePanel()
        {
            if (PanelShown) { if (_settings.TrayOnMinimize) Hide(); else WindowState = WindowState.Minimized; }
            else ShowPanel();
        }

        sealed class TrayIcon : IDisposable
        {
            readonly MainWindow _w;
            readonly Forms.NotifyIcon _icon;
            readonly Forms.ToolStripMenuItem _show, _note, _game, _tray, _widgets;
#if !SHARE
            readonly Forms.ToolStripMenuItem _kb;
#endif
            Forms.ContextMenuStrip _widgetMenu;

            public TrayIcon(MainWindow w)
            {
                _w = w;
                var menu = new Forms.ContextMenuStrip { Renderer = new DarkRenderer(), ShowImageMargin = false, ShowCheckMargin = true, Font = new Drawing.Font("Segoe UI", 10f) };
                _show = Item("Paneli gizle", () => _w.TogglePanel());
                _note = Item("Not kağıdı", () => _w.ToggleNote());
#if !SHARE
                _kb = Item("Klavye ışığı", () => _w.KbTogglePower());
#endif
                _game = Item("Oyun modu (otomatik)", () => { _w._settings.GameModeAuto = !_w._settings.GameModeAuto; _w._settings.Save(); Refresh(); });
                _tray = Item("Küçültünce tepsiye gizle", () => { _w._settings.TrayOnMinimize = !_w._settings.TrayOnMinimize; _w._settings.Save(); Refresh(); });
                _widgets = new Forms.ToolStripMenuItem("Ayrı widget'lar") { Padding = new Forms.Padding(4, 6, 4, 6) };
                if (_widgets.DropDown is Forms.ToolStripDropDownMenu dd) { dd.Renderer = new DarkRenderer(); dd.ShowImageMargin = false; dd.ShowCheckMargin = true; }
                FillWidgetItems(_widgets.DropDownItems);
                menu.Items.Add(_show);
                menu.Items.Add(_widgets);
                menu.Items.Add(new Forms.ToolStripSeparator());
                menu.Items.Add(_note);
#if !SHARE
                menu.Items.Add(_kb);
#endif
                menu.Items.Add(_game);
                menu.Items.Add(_tray);
                menu.Items.Add(new Forms.ToolStripSeparator());
                menu.Items.Add(Item("Çıkış", () => _w.Close()));
                menu.Opening += (_, _) => { FillWidgetItems(_widgets.DropDownItems); Refresh(); };

                Drawing.Icon ico = null;
                try { ico = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath); } catch { }
                _icon = new Forms.NotifyIcon { Icon = ico ?? Drawing.SystemIcons.Application, Text = "PcDeck", ContextMenuStrip = menu, Visible = true };
                _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) _w.Dispatcher.BeginInvoke(_w.TogglePanel); };
                Refresh();
            }

            Forms.ToolStripMenuItem Item(string text, Action click)
            {
                var it = new Forms.ToolStripMenuItem(text) { Padding = new Forms.Padding(4, 6, 4, 6) };
                it.Click += (_, _) => _w.Dispatcher.BeginInvoke(click);
                return it;
            }

            // Widget list: checked ones are in a separate window; clicking detaches them or puts them back in the dashboard
            void FillWidgetItems(Forms.ToolStripItemCollection items)
            {
                var old = new Forms.ToolStripItem[items.Count];
                items.CopyTo(old, 0);
                items.Clear();
                foreach (var o in old) o.Dispose();
                foreach (var def in TileDefs)
                {
                    bool open = _w._widgets.ContainsKey(def.Id);
                    if (!open && _w._settings.Layout?.Find(l => l.Id == def.Id)?.Hidden != false) continue; // removed from the dashboard
                    var it = Item(def.Name, () => _w.ToggleWidget(def.Id));
                    it.Checked = open;
                    items.Add(it);
                }
                if (_w._widgets.Count == 0) return;
                items.Add(new Forms.ToolStripSeparator());
                items.Add(Item("Hepsini panele geri koy", _w.AttachAllWidgets));
            }

            /// <summary>The + button in a detached widget window: opens the list next to the mouse.</summary>
            public void ShowWidgetMenu()
            {
                _widgetMenu ??= new Forms.ContextMenuStrip { Renderer = new DarkRenderer(), ShowImageMargin = false, ShowCheckMargin = true, Font = new Drawing.Font("Segoe UI", 10f) };
                FillWidgetItems(_widgetMenu.Items);
                _widgetMenu.Show(Forms.Cursor.Position);
            }

            public void Refresh()
            {
                var s = _w._settings;
                _widgets.Text = _w._widgets.Count > 0 ? $"Ayrı widget'lar ({_w._widgets.Count})" : "Ayrı widget'lar";
                _show.Text = _w.PanelShown ? "Paneli gizle" : "Paneli göster";
                _note.Text = _w._noteWin != null ? "Not kağıdını kapat" : "Not kağıdını aç";
#if !SHARE
                _kb.Text = "Klavye ışığı: " + (s.KbOn ? "Açık" : "Kapalı");
#endif
                _game.Text = "Oyun modu (otomatik)" + (_w._gameActive ? " · aktif" : "");
                _game.Checked = s.GameModeAuto;
                _tray.Checked = s.TrayOnMinimize;
                _icon.Text = _w._gameActive ? "PcDeck · oyun modu" : "PcDeck";
            }

            public void Dispose()
            {
                _icon.Visible = false;
                _icon.Dispose();
                _widgetMenu?.Dispose();
            }

            sealed class DarkRenderer : Forms.ToolStripProfessionalRenderer
            {
                public DarkRenderer() : base(new DarkColors()) { RoundedEdges = false; }
                protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
                {
                    e.TextColor = Drawing.Color.FromArgb(0xF2, 0xF4, 0xF8);
                    base.OnRenderItemText(e);
                }
                protected override void OnRenderArrow(Forms.ToolStripArrowRenderEventArgs e)
                {
                    e.ArrowColor = Drawing.Color.FromArgb(0xA0, 0xA6, 0xB4);
                    base.OnRenderArrow(e);
                }
                protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e)
                {
                    var r = e.ImageRectangle;
                    using var pen = new Drawing.Pen(Drawing.Color.FromArgb(0x22, 0xD3, 0xEE), 2f);
                    e.Graphics.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    e.Graphics.DrawLines(pen, new[] { new Drawing.PointF(r.Left + 3, r.Top + r.Height / 2f), new Drawing.PointF(r.Left + r.Width / 2.6f, r.Bottom - 4), new Drawing.PointF(r.Right - 3, r.Top + 4) });
                }
            }

            sealed class DarkColors : Forms.ProfessionalColorTable
            {
                static readonly Drawing.Color Bg = Drawing.Color.FromArgb(0x17, 0x19, 0x20), Hover = Drawing.Color.FromArgb(0x28, 0x2C, 0x36), Line = Drawing.Color.FromArgb(0x30, 0x34, 0x40);
                public override Drawing.Color ToolStripDropDownBackground => Bg;
                public override Drawing.Color ImageMarginGradientBegin => Bg;
                public override Drawing.Color ImageMarginGradientMiddle => Bg;
                public override Drawing.Color ImageMarginGradientEnd => Bg;
                public override Drawing.Color MenuBorder => Line;
                public override Drawing.Color MenuItemBorder => Hover;
                public override Drawing.Color MenuItemSelected => Hover;
                public override Drawing.Color MenuItemSelectedGradientBegin => Hover;
                public override Drawing.Color MenuItemSelectedGradientEnd => Hover;
                public override Drawing.Color SeparatorDark => Line;
                public override Drawing.Color SeparatorLight => Bg;
                public override Drawing.Color CheckBackground => Bg;
                public override Drawing.Color CheckSelectedBackground => Hover;
                public override Drawing.Color CheckPressedBackground => Hover;
            }
        }
    }
}
