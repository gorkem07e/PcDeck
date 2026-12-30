using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace PcDeck.Services
{
    /// <summary>Pages of the sticky note: formatted text (XAML) and drawing (ISF, base64). Stored in notes.json.</summary>
    public sealed class NotePage
    {
        public string Xaml { get; set; }
        public string Ink { get; set; }
    }

    public sealed class NoteData
    {
        public List<NotePage> Pages { get; set; } = new() { new NotePage() };
        public int Page { get; set; }
        public string Font { get; set; } = "Segoe UI Variable Text";
        public double FontSize { get; set; } = 16;

        static string FilePath => Path.Combine(AppSettings.Dir, "notes.json");

        public static NoteData Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var d = JsonSerializer.Deserialize<NoteData>(File.ReadAllText(FilePath));
                    if (d != null)
                    {
                        if (d.Pages == null || d.Pages.Count == 0) d.Pages = new() { new NotePage() };
                        d.Page = Math.Clamp(d.Page, 0, d.Pages.Count - 1);
                        return d;
                    }
                }
            }
            catch { }
            return new NoteData();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(AppSettings.Dir);
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(this));
                File.Move(tmp, FilePath, true);   // an interrupted write must not corrupt the old notes
            }
            catch { }
        }
    }
}
