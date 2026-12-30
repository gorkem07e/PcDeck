using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows;

namespace PcDeck
{
    public partial class App : Application
    {
        public static bool IsAdmin { get; } = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        // Tek örnek: ilk açılan uygulama bu olayı oluşturur ve bekler; ikinci açılış olayı tetikleyip kapanır.
        const string ShowEventName = @"Local\PcDeck.Show";
        static EventWaitHandle _showEvent;

        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);

        protected override void OnStartup(StartupEventArgs e)
        {
            // Zaten açıksa: açık olanı öne getir ve çık (UAC sorulmaz)
            // PCDECK_TEST=1: geliştirme sırasında açık olan örneğe dokunmadan ikinci bir kopya çalıştırmak için
            bool test = Environment.GetEnvironmentVariable("PCDECK_TEST") == "1";
            if (!test && SignalExistingInstance()) { Shutdown(); return; }

            // CPU sıcaklığı ve FPS ölçümü yönetici izni ister. Gerekirse kendini yönetici olarak yeniden başlat.
            // --no-elevate ile izin istemeden (kısıtlı) çalışır.
            if (!IsAdmin && !e.Args.Contains("--no-elevate"))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
                    {
                        UseShellExecute = true,
                        Verb = "runas",
                        Arguments = string.Join(" ", e.Args.Append("--no-elevate"))
                    });
                    Shutdown();
                    return;
                }
                catch
                {
                    // Kullanıcı UAC'yi reddetti: kısıtlı modda devam
                }
            }

            if (!test) try
            {
                // Yönetici olarak çalışsak da aynı kullanıcının yönetici olmayan ikinci açılışı olayı tetikleyebilsin
                var sec = new EventWaitHandleSecurity();
                sec.AddAccessRule(new EventWaitHandleAccessRule(WindowsIdentity.GetCurrent().User,
                    EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify, AccessControlType.Allow));
                _showEvent = EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, ShowEventName, out bool created, sec);
                if (!created) { _showEvent.Set(); Shutdown(); return; }
            }
            catch { /* tek örnek denetimi olmadan devam */ }

            // Arayüzdeki beklenmedik bir hata paneli kapatmasın: kaydet ve devam et
            DispatcherUnhandledException += (_, ex) =>
            {
                try
                {
                    string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PcDeck");
                    System.IO.Directory.CreateDirectory(dir);
                    System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "error.log"), $"{DateTime.Now:s} {ex.Exception}\n\n");
                }
                catch { }
                ex.Handled = true;
            };

            // Panel saniyede bir güncellenir; GPU ile çizmeye gerek yok. Yazılımla çizim ekran kartı
            // sürücüsünün ~75 MB belleğini kurtarır ve laptoplarda harici GPU'yu uyandırmaz.
            if (Environment.GetEnvironmentVariable("PCDECK_GPU") != "1")
                System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

            base.OnStartup(e);
            var win = new MainWindow();
            win.Show();

            if (_showEvent != null)
            {
                new Thread(() =>
                {
                    while (_showEvent.WaitOne())
                        win.Dispatcher.BeginInvoke(win.BringToFront);
                }) { IsBackground = true, Name = "SingleInstance" }.Start();
            }
        }

        static bool SignalExistingInstance()
        {
            try
            {
                if (EventWaitHandleAcl.TryOpenExisting(ShowEventName, EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize, out var ev))
                {
                    AllowSetForegroundWindow(-1); // açık olan pencerenin öne gelmesine izin ver
                    ev.Set();
                    ev.Dispose();
                    return true;
                }
            }
            catch (UnauthorizedAccessException) { return true; } // var ama erişemiyoruz: yine de ikinciyi açma
            catch { }
            return false;
        }
    }
}
