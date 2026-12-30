using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace PcDeck.Services
{
    public sealed class MacroItem
    {
        /// <summary>What to launch: a file path, "shell:AppsFolder\..." or an address such as "steam://...".</summary>
        public string Path { get; set; }
        public string Name { get; set; }
        /// <summary>Its ID if it was chosen from the ready-made list (steam, youtube…).</summary>
        public string Preset { get; set; }
        /// <summary>Address for website keys; opens in Opera.</summary>
        public string Url { get; set; }
        /// <summary>Icon source ("shell:AppsFolder\..."). Path is used if this is empty.</summary>
        public string Icon { get; set; }
    }

    public sealed class TileLayout
    {
        public string Id { get; set; }
        /// <summary>Top left cell on the full-screen grid (column / row).</summary>
        public int X { get; set; }
        public int Y { get; set; }
        public int W { get; set; }
        public int H { get; set; }
        /// <summary>Widgets removed in EDIT mode stay in the list but are hidden.</summary>
        public bool Hidden { get; set; }
    }

    /// <summary>Window of a widget detached from the dashboard. Kept after closing, so the widget reopens in its old place when detached again.</summary>
    public sealed class WidgetWindowInfo
    {
        public string Id { get; set; }
        public bool Open { get; set; }
        /// <summary>Top left corner of the window (screen pixels).</summary>
        public double X { get; set; }
        public double Y { get; set; }
        public double Scale { get; set; } = 1;
        /// <summary>Design size of the widget and its number of cells in the dashboard.</summary>
        public double W { get; set; } = 250;
        public double H { get; set; } = 252;
        public int CellsW { get; set; } = 2;
        public int CellsH { get; set; } = 2;
        public bool Topmost { get; set; } = true;
    }

    public sealed class AppSettings
    {
        public List<WidgetWindowInfo> WidgetWindows { get; set; } = new();
        /// <summary>The dashboard is hidden and only detached widgets are on screen (the same state returns at startup).</summary>
        public bool WidgetsOnly { get; set; }

        /// <summary>Device name of the monitor the app opens on (such as \\.\DISPLAY2). If empty, the first non-primary monitor is used.</summary>
        public string MonitorDevice { get; set; } = "";
        public string PingHost { get; set; } = "1.1.1.1";
        public bool Topmost { get; set; } = false;
        /// <summary>Position of the window on the screen: full, left, right, top, bottom, tl, tr, bl, br, l3, c3, r3, l23, r23.</summary>
        public string WindowMode { get; set; } = "full";
        /// <summary>Macro keys, in order. An empty slot is null. When the tile shrinks, the last ones are hidden but not deleted.</summary>
        public List<MacroItem> Macros { get; set; } = new();
        /// <summary>Order and sizes of the tiles (on the 12-column grid). Default layout if empty.</summary>
        public List<TileLayout> Layout { get; set; }
        /// <summary>2: widgets have free positions (X/Y). Older layouts are placed automatically once.</summary>
        public int LayoutVersion { get; set; }

        /// <summary>Whether the floating CD player is on.</summary>
        public bool CdWindow { get; set; }
        /// <summary>Show the CD player only while Spotify is playing.</summary>
        public bool CdOnlySpotify { get; set; } = true;
        public bool CdTopmost { get; set; } = true;
        /// <summary>Position and size of the CD player (null: bottom right of the main screen).</summary>
        public double? CdX { get; set; }
        public double? CdY { get; set; }
        public double CdSize { get; set; } = 380;
        /// <summary>View of the media widget: classic or cd.</summary>
        public string MediaStyle { get; set; } = "classic";
        /// <summary>CD design: auto (follows the music genre) or a theme ID.</summary>
        public string CdTheme { get; set; } = "auto";

        // Keyboard light (AJAZZ AK820)
        public int KbMode { get; set; } = 3;
        public int KbBrightness { get; set; } = 4;   // 1..4
        public int KbSpeed { get; set; } = 4;        // 1..5
        public bool KbOn { get; set; } = true;
        public bool KbOffOnLock { get; set; }
        public bool KbOffOnIdle { get; set; }
        public int KbIdleMinutes { get; set; } = 5;
        /// <summary>Night mode: brightness drops to "Low" between these times (minutes of the day).</summary>
        public bool KbNight { get; set; }
        public int KbNightStart { get; set; } = 23 * 60;
        public int KbNightEnd { get; set; } = 8 * 60;

        /// <summary>Switch to the game layout when a full-screen game opens.</summary>
        public bool GameModeAuto { get; set; } = true;
        public List<TileLayout> GameLayout { get; set; }

        /// <summary>When minimized, hide in the system tray instead of the taskbar.</summary>
        public bool TrayOnMinimize { get; set; } = true;

        // Sticky note window
        public bool NoteOpen { get; set; }
        public double? NoteX { get; set; }
        public double? NoteY { get; set; }
        public double NoteW { get; set; } = 640;
        public double NoteH { get; set; } = 620;
        public bool NoteTopmost { get; set; } = true;
        public bool NoteBarHidden { get; set; }
        /// <summary>"L" / "R" if the note is minimized to the edge, otherwise empty.</summary>
        public string NoteDock { get; set; }
        public double NoteDockTop { get; set; }

        public static string Dir => Environment.GetEnvironmentVariable("PCDECK_SETTINGS_DIR") is string d && d.Length > 0
            ? d : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PcDeck");
        static string FilePath => Path.Combine(Dir, "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
                    s.Macros ??= new List<MacroItem>();
                    s.WidgetWindows ??= new List<WidgetWindowInfo>();
                    s.WidgetWindows.RemoveAll(w => string.IsNullOrEmpty(w?.Id) || !(w.W > 20) || !(w.H > 20) || w.CellsW < 1 || w.CellsH < 1);
                    return s;
                }
            }
            catch { }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }
    }
}
