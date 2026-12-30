using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace PcDeck.Services
{
    public sealed class MacroItem
    {
        /// <summary>Çalıştırılacak hedef: dosya yolu, "shell:AppsFolder\..." veya "steam://..." gibi bir adres.</summary>
        public string Path { get; set; }
        public string Name { get; set; }
        /// <summary>Hazır listeden seçildiyse kimliği (steam, youtube…).</summary>
        public string Preset { get; set; }
        /// <summary>Web sitesi tuşları için adres; Opera'da açılır.</summary>
        public string Url { get; set; }
        /// <summary>Simge kaynağı ("shell:AppsFolder\..."). Boşsa Path kullanılır.</summary>
        public string Icon { get; set; }
    }

    public sealed class TileLayout
    {
        public string Id { get; set; }
        /// <summary>Tam ekran ızgarasındaki sol üst hücre (sütun / satır).</summary>
        public int X { get; set; }
        public int Y { get; set; }
        public int W { get; set; }
        public int H { get; set; }
        /// <summary>EDIT modunda kaldırılan widget'lar listede kalır, gizlenir.</summary>
        public bool Hidden { get; set; }
    }

    /// <summary>Panelden ayrılmış widget'ın penceresi. Kapanınca da kalır: aynı widget tekrar ayrılınca eski yerinde açılır.</summary>
    public sealed class WidgetWindowInfo
    {
        public string Id { get; set; }
        public bool Open { get; set; }
        /// <summary>Pencerenin sol üst köşesi (ekran pikseli).</summary>
        public double X { get; set; }
        public double Y { get; set; }
        public double Scale { get; set; } = 1;
        /// <summary>Widget'ın tasarım boyutu ve paneldeki hücre sayısı.</summary>
        public double W { get; set; } = 250;
        public double H { get; set; } = 252;
        public int CellsW { get; set; } = 2;
        public int CellsH { get; set; } = 2;
        public bool Topmost { get; set; } = true;
    }

    public sealed class AppSettings
    {
        public List<WidgetWindowInfo> WidgetWindows { get; set; } = new();
        /// <summary>Panel gizli, ekranda yalnızca ayrı widget'lar var (açılışta aynı durum geri gelir).</summary>
        public bool WidgetsOnly { get; set; }

        /// <summary>Uygulamanın açılacağı monitörün cihaz adı (\\.\DISPLAY2 gibi). Boşsa birincil olmayan ilk monitör seçilir.</summary>
        public string MonitorDevice { get; set; } = "";
        public string PingHost { get; set; } = "1.1.1.1";
        public bool Topmost { get; set; } = false;
        /// <summary>Pencerenin ekrandaki yeri: full, left, right, top, bottom, tl, tr, bl, br, l3, c3, r3, l23, r23.</summary>
        public string WindowMode { get; set; } = "full";
        /// <summary>Makro tuşları, sırayla. Boş yuva null. Kutucuk küçülünce sondakiler gizlenir ama silinmez.</summary>
        public List<MacroItem> Macros { get; set; } = new();
        /// <summary>Kutucukların sırası ve boyutları (12 sütunlu ızgarada). Boşsa varsayılan düzen.</summary>
        public List<TileLayout> Layout { get; set; }
        /// <summary>2: widget'ların serbest konumu (X/Y) var. Daha eski düzenler bir kez otomatik yerleştirilir.</summary>
        public int LayoutVersion { get; set; }

        /// <summary>Ekranda gezen CD oynatıcı açık mı.</summary>
        public bool CdWindow { get; set; }
        /// <summary>CD oynatıcı yalnızca Spotify çalarken görünsün.</summary>
        public bool CdOnlySpotify { get; set; } = true;
        public bool CdTopmost { get; set; } = true;
        /// <summary>CD oynatıcının konumu ve boyutu (null: ana ekranın sağ altı).</summary>
        public double? CdX { get; set; }
        public double? CdY { get; set; }
        public double CdSize { get; set; } = 380;
        /// <summary>Medya widget'ının görünümü: classic veya cd.</summary>
        public string MediaStyle { get; set; } = "classic";
        /// <summary>CD tasarımı: auto (müziğin türüne göre) ya da bir tema kimliği.</summary>
        public string CdTheme { get; set; } = "auto";

        // Klavye ışığı (AJAZZ AK820)
        public int KbMode { get; set; } = 3;
        public int KbBrightness { get; set; } = 4;   // 1..4
        public int KbSpeed { get; set; } = 4;        // 1..5
        public bool KbOn { get; set; } = true;
        public bool KbOffOnLock { get; set; }
        public bool KbOffOnIdle { get; set; }
        public int KbIdleMinutes { get; set; } = 5;
        /// <summary>Gece modu: bu saatler arasında parlaklık "Düşük"e iner (gün içindeki dakika).</summary>
        public bool KbNight { get; set; }
        public int KbNightStart { get; set; } = 23 * 60;
        public int KbNightEnd { get; set; } = 8 * 60;

        /// <summary>Tam ekran oyun açılınca oyun düzenine geç.</summary>
        public bool GameModeAuto { get; set; } = true;
        public List<TileLayout> GameLayout { get; set; }

        /// <summary>Küçültünce görev çubuğu yerine sistem tepsisine gizlen.</summary>
        public bool TrayOnMinimize { get; set; } = true;

        // Not kağıdı penceresi
        public bool NoteOpen { get; set; }
        public double? NoteX { get; set; }
        public double? NoteY { get; set; }
        public double NoteW { get; set; } = 640;
        public double NoteH { get; set; } = 620;
        public bool NoteTopmost { get; set; } = true;
        public bool NoteBarHidden { get; set; }
        /// <summary>Not kenara küçültüldüyse "L" / "R", değilse boş.</summary>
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
