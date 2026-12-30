using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PcDeck.Services
{
    /// <summary>Başlat menüsü uygulamaları, kabuk simgeleri ve web sitesi logoları.</summary>
    public static class ShellIcons
    {
        static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PcDeck");

        static Task<T> RunSta<T>(Func<T> f)
        {
            var tcs = new TaskCompletionSource<T>();
            var th = new Thread(() =>
            {
                try { tcs.SetResult(f()); }
                catch (Exception ex) { tcs.SetException(ex); }
            }) { IsBackground = true };
            th.SetApartmentState(ApartmentState.STA);
            th.Start();
            return tcs.Task;
        }

        /// <summary>shell:AppsFolder içindeki tüm uygulamalar: (görünen ad, ayrıştırma adı).</summary>
        public static Task<List<(string Name, string Parsing)>> ListAppsAsync() => RunSta(() =>
        {
            var list = new List<(string, string)>();
            try
            {
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                dynamic items = sh.NameSpace("shell:AppsFolder").Items();
                int n = items.Count;
                for (int i = 0; i < n; i++)
                {
                    dynamic it = items.Item(i);
                    string name = it.Name, path = it.Path;
                    if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(path)) list.Add((name, path));
                    Marshal.ReleaseComObject(it);
                }
                Marshal.ReleaseComObject(items);
                Marshal.ReleaseComObject(sh);
            }
            catch { }
            return list;
        });

        // ---------- Kabuk öğesi simgesi ----------

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm);
        }

        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER
        {
            public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
            public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DIBSECTION { public BITMAP dsBm; public BITMAPINFOHEADER dsBmih; public uint f0, f1, f2; public IntPtr dshSection; public uint dsOffset; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);

        [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, out DIBSECTION ds);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);

        /// <summary>"shell:AppsFolder\..." veya dosya yolu için simge (şeffaflık korunur).</summary>
        public static Task<BitmapSource> ShellImageAsync(string parsingName, int size = 96) => RunSta(() =>
        {
            if (SHCreateItemFromParsingName(parsingName, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out var f) != 0 || f == null) return null;
            try
            {
                // SIIGBF_ICONONLY
                if (f.GetImage(new SIZE { cx = size, cy = size }, 0x4, out var hbm) != 0 || hbm == IntPtr.Zero) return null;
                try { return FromHBitmap(hbm); }
                finally { DeleteObject(hbm); }
            }
            finally { Marshal.ReleaseComObject(f); }
        });

        static BitmapSource FromHBitmap(IntPtr hbm)
        {
            if (GetObject(hbm, Marshal.SizeOf<DIBSECTION>(), out var ds) != 0 && ds.dsBm.bmBits != IntPtr.Zero && ds.dsBm.bmBitsPixel == 32)
            {
                int w = ds.dsBm.bmWidth, h = ds.dsBm.bmHeight, stride = ds.dsBm.bmWidthBytes;
                var px = new byte[stride * h];
                Marshal.Copy(ds.dsBm.bmBits, px, 0, px.Length);
                if (ds.dsBmih.biHeight > 0) // alttan yukarı DIB: satırları çevir
                {
                    var row = new byte[stride];
                    for (int y = 0; y < h / 2; y++)
                    {
                        Buffer.BlockCopy(px, y * stride, row, 0, stride);
                        Buffer.BlockCopy(px, (h - 1 - y) * stride, px, y * stride, stride);
                        Buffer.BlockCopy(row, 0, px, (h - 1 - y) * stride, stride);
                    }
                }
                bool hasAlpha = false;
                for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { hasAlpha = true; break; }
                var bmp = BitmapSource.Create(w, h, 96, 96, hasAlpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, px, stride);
                bmp.Freeze();
                return bmp;
            }
            var src = Imaging.CreateBitmapSourceFromHBitmap(hbm, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }

        // ---------- Web sitesi logosu (bir kez indirilir, önbelleğe alınır) ----------

        static readonly HttpClient Http = CreateHttp();

        static HttpClient CreateHttp()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) PcDeck/1.0");
            return c;
        }

        public static async Task<BitmapSource> SiteIconAsync(string url)
        {
            string host;
            try { host = new Uri(url).Host; } catch { return null; }
            string domain = host.StartsWith("www.") ? host[4..] : host;
            string dir = Path.Combine(Dir, "icons");
            string file = Path.Combine(dir, domain + ".png");

            if (!File.Exists(file))
            {
                string[] sources =
                {
                    $"https://{host}/apple-touch-icon.png",
                    $"https://www.google.com/s2/favicons?domain={domain}&sz=128",
                };
                foreach (var src in sources)
                {
                    try
                    {
                        var bytes = await Http.GetByteArrayAsync(src);
                        var img = Decode(bytes);
                        if (img == null || (src != sources[^1] && img.PixelWidth < 48)) continue;
                        Directory.CreateDirectory(dir);
                        await File.WriteAllBytesAsync(file, bytes);
                        break;
                    }
                    catch { }
                }
            }
            try { return File.Exists(file) ? Decode(await File.ReadAllBytesAsync(file)) : null; }
            catch { return null; }
        }

        static BitmapSource Decode(byte[] bytes)
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = new MemoryStream(bytes);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }
    }
}
