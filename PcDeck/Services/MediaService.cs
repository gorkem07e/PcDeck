using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Windows.Media.Control;

namespace PcDeck.Services
{
    public sealed class MediaInfo
    {
        public bool HasSession;
        public string Title, Artist, Album, AppName;
        public bool IsSpotify;
        public bool IsPlaying;
        public double PositionSec, DurationSec;
        public BitmapImage Cover;
        public string CoverKey;
    }

    /// <summary>Windows'un medya oturumları (Spotify, YouTube, VLC...) üzerinden çalan medyayı okur ve kontrol eder.</summary>
    public sealed class MediaService
    {
        GlobalSystemMediaTransportControlsSessionManager _mgr;
        // Test: PCDECK_NOTHUMB=1 oynatıcının kapağını yok sayar (internetten kapak yedeğini denemek için)
        static readonly bool NoThumb = Environment.GetEnvironmentVariable("PCDECK_NOTHUMB") == "1";
        string _lastCoverKey;
        BitmapImage _lastCover;

        public async Task InitAsync()
        {
            try { _mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); } catch { _mgr = null; }
        }

        GlobalSystemMediaTransportControlsSession Session
        {
            get { try { return _mgr?.GetCurrentSession(); } catch { return null; } }
        }

        public async Task<MediaInfo> ReadAsync()
        {
            var info = new MediaInfo();
            var s = Session;
            if (s == null) return info;
            try
            {
                info.HasSession = true;
                info.AppName = PrettyApp(s.SourceAppUserModelId);
                info.IsSpotify = s.SourceAppUserModelId?.Contains("Spotify", StringComparison.OrdinalIgnoreCase) == true;
                var pb = s.GetPlaybackInfo();
                info.IsPlaying = pb?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

                var tl = s.GetTimelineProperties();
                if (tl != null && tl.EndTime > TimeSpan.Zero)
                {
                    var pos = tl.Position;
                    if (info.IsPlaying && tl.LastUpdatedTime.Year > 2000)
                        pos += DateTimeOffset.Now - tl.LastUpdatedTime; // son güncellemeden bu yana geçen süre
                    info.DurationSec = (tl.EndTime - tl.StartTime).TotalSeconds;
                    info.PositionSec = Math.Clamp(pos.TotalSeconds, 0, info.DurationSec);
                }

                var props = await s.TryGetMediaPropertiesAsync();
                if (props != null)
                {
                    info.Title = props.Title;
                    info.Artist = string.IsNullOrEmpty(props.Artist) ? props.AlbumArtist : props.Artist;
                    info.Album = props.AlbumTitle;
                    string key = s.SourceAppUserModelId + "|" + props.Title + "|" + props.Artist;
                    if (key == _lastCoverKey) info.Cover = _lastCover;
                    else if (props.Thumbnail != null && !NoThumb)
                    {
                        try
                        {
                            using var ras = await props.Thumbnail.OpenReadAsync();
                            using var src = ras.AsStreamForRead();
                            var ms = new MemoryStream();
                            await src.CopyToAsync(ms);
                            ms.Position = 0;
                            var bmp = new BitmapImage();
                            bmp.BeginInit();
                            bmp.CacheOption = BitmapCacheOption.OnLoad;
                            bmp.StreamSource = ms;
                            bmp.EndInit();
                            bmp.Freeze();
                            _lastCover = bmp;
                        }
                        catch { _lastCover = null; }
                        _lastCoverKey = key;
                        info.Cover = _lastCover;
                    }
                    else { _lastCoverKey = null; _lastCover = null; } // kapak bazen birkaç saniye sonra gelir: sonraki okumada yine dene
                    info.CoverKey = key;
                }
            }
            catch { }
            return info;
        }

        static string PrettyApp(string aumid)
        {
            if (string.IsNullOrEmpty(aumid)) return "";
            var a = aumid;
            int bang = a.IndexOf('!');
            if (bang >= 0) a = a.Substring(bang + 1);
            if (a.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) a = a[..^4];
            if (aumid.Contains("Spotify", StringComparison.OrdinalIgnoreCase)) return "Spotify";
            if (a.Equals("App", StringComparison.OrdinalIgnoreCase)) a = aumid.Split('_')[0].Split('.')[^1];
            return a switch
            {
                "chrome" => "Chrome",
                "msedge" => "Edge",
                "MSEdge" => "Edge",
                "firefox" => "Firefox",
                "vlc" => "VLC",
                _ => a
            };
        }

        public async Task PlayPause() { try { await Session?.TryTogglePlayPauseAsync(); } catch { } }
        public async Task Next() { try { await Session?.TrySkipNextAsync(); } catch { } }
        public async Task Previous() { try { await Session?.TrySkipPreviousAsync(); } catch { } }
        public async Task Seek(double seconds)
        {
            try { await Session?.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(seconds).Ticks); } catch { }
        }
    }
}
