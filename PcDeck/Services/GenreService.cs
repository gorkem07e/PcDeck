using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace PcDeck.Services
{
    /// <summary>
    /// Finds the genre of the current track (and its cover if the player provides none). Spotify does not pass the genre to
    /// Windows, so the iTunes search service (no key needed) is asked with track name + artist, then Deezer if nothing is found.
    /// The result is cached on disk and not requested again for the same track.
    /// </summary>
    public sealed class GenreService
    {
        public sealed class Entry
        {
            public string Genre { get; set; } = "";
            public string Art { get; set; } = "";
        }

        static readonly HttpClient Http = CreateHttp();
        readonly ConcurrentDictionary<string, Entry> _cache = new();
        readonly Dictionary<string, BitmapImage> _art = new();
        readonly string _file = Path.Combine(AppSettings.Dir, "genres.json");

        static HttpClient CreateHttp()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("PcDeck/1.0");
            return c;
        }

        public GenreService()
        {
            try
            {
                if (File.Exists(_file))
                    foreach (var kv in JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(_file)) ?? new())
                        if (kv.Value != null) _cache[kv.Key] = kv.Value;
            }
            catch { }
        }

        public static string Key(string artist, string title) => (Norm(artist) + "|" + Norm(title)).Trim('|');

        public bool TryGetCached(string artist, string title, out Entry e) => _cache.TryGetValue(Key(artist, title), out e);

        /// <summary>Returns the genre and cover address; empty strings for what was not found.</summary>
        public async Task<Entry> GetAsync(string artist, string title)
        {
            string key = Key(artist, title);
            if (key.Length == 0) return new Entry();
            if (_cache.TryGetValue(key, out var e)) return e;

            string first = FirstArtist(artist);
            string cleanTitle = CleanTitle(title);
            e = await FromItunes(first, cleanTitle) ?? await FromDeezer(first, cleanTitle) ?? new Entry();
            if (e.Genre.Length == 0 && !string.IsNullOrEmpty(first)) e.Genre = await FromItunesArtist(first) ?? "";
            _cache[key] = e;
            Save();
            return e;
        }

        /// <summary>Downloads the cover image (kept in memory).</summary>
        public async Task<BitmapImage> GetArtAsync(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            if (_art.TryGetValue(url, out var b)) return b;
            try
            {
                var bytes = await Http.GetByteArrayAsync(url);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = new MemoryStream(bytes);
                bmp.EndInit();
                bmp.Freeze();
                if (_art.Count > 30) _art.Clear();
                _art[url] = bmp;
                return bmp;
            }
            catch (Exception ex)
            {
                if (Environment.GetEnvironmentVariable("PCDECK_DEBUG") is string dbg && dbg.Length > 0)
                    try { File.AppendAllText(dbg, "art: " + ex.GetType().Name + " " + ex.Message + "\n"); } catch { }
                return null;
            }
        }

        void Save()
        {
            try
            {
                Directory.CreateDirectory(AppSettings.Dir);
                File.WriteAllText(_file, JsonSerializer.Serialize(_cache.ToDictionary(k => k.Key, k => k.Value)));
            }
            catch { }
        }

        // ---------- Sources ----------

        static async Task<Entry> FromItunes(string artist, string title)
        {
            try
            {
                string term = Uri.EscapeDataString((artist + " " + title).Trim());
                var json = await Http.GetStringAsync($"https://itunes.apple.com/search?term={term}&media=music&entity=song&limit=10&country=TR");
                using var doc = JsonDocument.Parse(json);
                Entry fallback = null;
                foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
                {
                    string g = r.TryGetProperty("primaryGenreName", out var pg) ? pg.GetString() : null;
                    if (string.IsNullOrEmpty(g)) continue;
                    string art = r.TryGetProperty("artworkUrl100", out var au) ? au.GetString()?.Replace("100x100bb", "600x600bb") ?? "" : "";
                    var e = new Entry { Genre = g, Art = art };
                    string an = r.TryGetProperty("artistName", out var a) ? a.GetString() : "";
                    if (Similar(an, artist)) return e;
                    fallback ??= e;
                }
                return string.IsNullOrEmpty(artist) ? fallback : null;
            }
            catch { return null; }
        }

        static async Task<string> FromItunesArtist(string artist)
        {
            try
            {
                var json = await Http.GetStringAsync($"https://itunes.apple.com/search?term={Uri.EscapeDataString(artist)}&media=music&entity=musicArtist&limit=5&country=TR");
                using var doc = JsonDocument.Parse(json);
                foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
                {
                    string an = r.TryGetProperty("artistName", out var a) ? a.GetString() : "";
                    if (Similar(an, artist) && r.TryGetProperty("primaryGenreName", out var pg)) return pg.GetString();
                }
            }
            catch { }
            return null;
        }

        static async Task<Entry> FromDeezer(string artist, string title)
        {
            try
            {
                string q = Uri.EscapeDataString($"artist:\"{artist}\" track:\"{title}\"");
                var json = await Http.GetStringAsync($"https://api.deezer.com/search?q={q}&limit=5");
                using var doc = JsonDocument.Parse(json);
                foreach (var r in doc.RootElement.GetProperty("data").EnumerateArray())
                {
                    if (!r.TryGetProperty("album", out var al) || !al.TryGetProperty("id", out var id)) continue;
                    string art = al.TryGetProperty("cover_xl", out var cx) ? cx.GetString() ?? "" : "";
                    var aj = await Http.GetStringAsync($"https://api.deezer.com/album/{id.GetInt64()}");
                    using var ad = JsonDocument.Parse(aj);
                    string genre = "";
                    if (ad.RootElement.TryGetProperty("genres", out var gs) && gs.TryGetProperty("data", out var data))
                        genre = string.Join(", ", data.EnumerateArray().Select(x => x.GetProperty("name").GetString()).Where(x => !string.IsNullOrEmpty(x)));
                    return new Entry { Genre = genre, Art = art };
                }
            }
            catch { }
            return null;
        }

        // ---------- Genre → design ----------

        /// <summary>Maps a genre name to a CD design. "liquid" for unknown genres.</summary>
        public static string ThemeFor(string genre, string title = null)
        {
            string g = (genre ?? "").ToLower(new CultureInfo("tr-TR")) + " " + (genre ?? "").ToLowerInvariant();
            string t = (title ?? "").ToLower(new CultureInfo("tr-TR"));
            bool Has(params string[] k) => k.Any(g.Contains);

            if (Has("metal", "hardcore", "punk", "phonk", "drill", "trap", "grime", "industrial")) return "thorn";
            if (Has("hip-hop", "hip hop", "hiphop", "rap")) return "fire";
            if (Has("folk", "halk", "türkü", "turku", "arabesk", "arabesque", "fasıl", "fasil", "sanat", "world", "anatol", "özgün", "ozgun", "dünya")) return "copper";
            if (t.Contains("türkü") || t.Contains("turku")) return "copper";
            if (Has("indie", "alternative", "alternatif", "lo-fi", "lofi", "singer", "songwriter", "ambient", "shoegaze", "dream")) return "liquid";
            if (Has("jazz", "caz", "blues", "soul", "r&b", "rnb", "classical", "klasik", "swing", "lounge", "bossa", "funk", "easy listening")) return "gold";
            if (Has("electro", "elektronik", "dance", "house", "techno", "edm", "trance", "dubstep", "drum", "bass", "synth")) return "chrome";
            if (Has("rock", "grunge")) return "saw";
            if (Has("pop", "latin", "reggaeton")) return "holo";
            return "liquid";
        }

        // ---------- Helpers ----------

        static string FirstArtist(string a)
        {
            if (string.IsNullOrWhiteSpace(a)) return "";
            foreach (var sep in new[] { ",", " & ", " feat", " ft.", " x ", ";", " ve " })
            {
                int i = a.IndexOf(sep, StringComparison.OrdinalIgnoreCase);
                if (i > 0) a = a[..i];
            }
            return a.Trim();
        }

        static string CleanTitle(string t)
        {
            if (string.IsNullOrWhiteSpace(t)) return "";
            // Drop suffixes such as "Song - Remastered 2011" and "Song (feat. X)"
            foreach (var sep in new[] { " - ", " (", " [" })
            {
                int i = t.IndexOf(sep, StringComparison.Ordinal);
                if (i > 0) t = t[..i];
            }
            return t.Trim();
        }

        static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var d = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var c in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsLetterOrDigit(c)) sb.Append(c == 'ı' ? 'i' : c);
            }
            return sb.ToString();
        }

        static bool Similar(string a, string b)
        {
            string x = Norm(a), y = Norm(b);
            if (x.Length == 0 || y.Length == 0) return false;
            return x.Contains(y) || y.Contains(x);
        }
    }
}
