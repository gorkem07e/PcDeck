using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using PcDeck.Services;

namespace PcDeck
{
    // Download/upload in the ping box: normally the current usage; the button runs a speed test and shows its result.
    public partial class MainWindow
    {
        readonly NetSpeedService _net = new();
        CancellationTokenSource _speedTest;  // set while a test is running
        DateTime _speedHoldUntil;            // the result (or error) stays on screen until this moment
        string _pingNote = "";

        bool SpeedBusy => _speedTest != null || DateTime.Now < _speedHoldUntil;

        static string Mbps(double? v) => v is not double d ? "—" : d.ToString(d < 9.95 ? "0.0" : "0", Tr);

        void OnNetSpeed(double? down, double? up)
        {
            if (SpeedBusy) return;
            DownValue.Text = Mbps(down);
            UpValue.Text = Mbps(up);
            DownValue.Foreground = UpValue.Foreground = White;
            SetPingSub(null);
        }

        /// <summary>Bottom line: the speed test message if there is one, otherwise jitter / loss.</summary>
        void SetPingSub(string test)
        {
            PingSub.Text = test ?? _pingNote;
            PingSub.Foreground = (Brush)FindResource(test != null ? "AccPing" : "Text2");
        }

        async void SpeedTest_Click(object sender, RoutedEventArgs e)
        {
            if (_speedTest != null) { _speedTest.Cancel(); return; }
            var cts = _speedTest = new CancellationTokenSource();
            _speedHoldUntil = default;
            SpeedTestIcon.Text = "\uE71A";
            SpeedTestBtn.ToolTip = "Testi durdur";
            DownValue.Text = UpValue.Text = "—";
            DownValue.Foreground = UpValue.Foreground = Amber;
            SetPingSub("Test başlıyor…");

            string tip = null;
            try
            {
                var (down, up) = await Task.Run(() => SpeedTest.RunAsync((phase, mbps, part) => Dispatcher.BeginInvoke(() =>
                {
                    if (_speedTest != cts || cts.IsCancellationRequested) return;
                    (phase == SpeedPhase.Download ? DownValue : UpValue).Text = Mbps(mbps > 0 ? mbps : null);
                    SetPingSub($"{(phase == SpeedPhase.Download ? "İndirme" : "Yükleme")} testi %{part * 100:0}");
                }), cts.Token));
                DownValue.Text = Mbps(down);
                UpValue.Text = Mbps(up);
                SetPingSub($"Hız testi sonucu · {DateTime.Now:HH:mm}");
                tip = $"Hız testi (son: ↓ {Mbps(down)}  ↑ {Mbps(up)} Mbps, {DateTime.Now:HH:mm})";
                _speedHoldUntil = DateTime.Now.AddSeconds(60);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested) { SetPingSub(null); }
            catch (Exception ex)
            {
                DownValue.Text = UpValue.Text = "—";
                SetPingSub(ex is SpeedTestException ? ex.Message : ex is HttpRequestException ? "Test sunucusuna bağlanılamadı" : "Hız testi yapılamadı");
                _speedHoldUntil = DateTime.Now.AddSeconds(8);
            }
            finally
            {
                _speedTest = null;
                cts.Dispose();
                SpeedTestIcon.Text = "\uEC4A";
                SpeedTestBtn.ToolTip = tip ?? "Hız testi";
            }
        }
    }
}
