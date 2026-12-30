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

        // Single instance: the first copy creates this event and waits on it; a second launch signals the event and exits.
        const string ShowEventName = @"Local\PcDeck.Show";
        static EventWaitHandle _showEvent;

        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);

        protected override void OnStartup(StartupEventArgs e)
        {
            // Already running: bring the open copy to the front and exit (no UAC prompt)
            // PCDECK_TEST=1: run a second copy during development without touching the one that is open
            bool test = Environment.GetEnvironmentVariable("PCDECK_TEST") == "1";
            if (!test && SignalExistingInstance()) { Shutdown(); return; }

            // CPU temperature and FPS measurement need administrator rights. Restart as administrator if necessary.
            // With --no-elevate it runs without asking (limited mode).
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
                    // The user declined UAC: continue in limited mode
                }
            }

            if (!test) try
            {
                // Even if we run as administrator, let a non-elevated second launch by the same user signal the event
                var sec = new EventWaitHandleSecurity();
                sec.AddAccessRule(new EventWaitHandleAccessRule(WindowsIdentity.GetCurrent().User,
                    EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify, AccessControlType.Allow));
                _showEvent = EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, ShowEventName, out bool created, sec);
                if (!created) { _showEvent.Set(); Shutdown(); return; }
            }
            catch { /* continue without the single-instance check */ }

            // An unexpected interface error should not close the dashboard: log it and continue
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

            // The dashboard updates once a second, so GPU rendering is not needed. Software rendering saves
            // ~75 MB of graphics driver memory and does not wake the discrete GPU on laptops.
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
                    AllowSetForegroundWindow(-1); // allow the open window to come to the front
                    ev.Set();
                    ev.Dispose();
                    return true;
                }
            }
            catch (UnauthorizedAccessException) { return true; } // it exists but we cannot access it: still do not open a second copy
            catch { }
            return false;
        }
    }
}
