using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PcDeck
{
    // Yenile (F5): makro tuşlarını, ekranları, ses aygıtlarını, kablosuz durumunu, medyayı ve klavyeyi baştan okur.
    public partial class MainWindow
    {
        bool _refreshing;

        void RefreshBtn_Click(object sender, RoutedEventArgs e) => RefreshAll();

        async void RefreshAll()
        {
            if (_refreshing) return;
            _refreshing = true;
            var spin = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(700)) { RepeatBehavior = RepeatBehavior.Forever };
            RefreshIcon.RenderTransform.BeginAnimation(RotateTransform.AngleProperty, spin);
            try
            {
                if (SettingsMenu.Visibility == Visibility.Visible) CloseSettingsMenu();
                ApplyLayout();
                BuildMacros();
                DiscoverBrightness();
                if (!Off.Contains("audio"))
                {
                    _audio.RefreshDefault();
                    RefreshAudioDevices(force: true);
                    UpdateVolume();
                    _audio.RefreshMic();
                    UpdateMic();
                }
#if !SHARE
                _ = Task.Run(() => _kb.Refresh());
#endif
                if (!Off.Contains("media")) await UpdateMedia();
                UpdateRadioSwitches();
                if (!Off.Contains("wifi")) await UpdateWifiCurrent();
                if (!Off.Contains("bt")) await UpdateBt();
                UpdateStatus();
                await Task.Delay(500);
            }
            catch { }
            finally
            {
                RefreshIcon.RenderTransform.BeginAnimation(RotateTransform.AngleProperty, null);
                _refreshing = false;
            }
        }
    }
}
