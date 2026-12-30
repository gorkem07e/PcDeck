using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using PcDeck.Services;

namespace PcDeck
{
    // Game mode: when a full-screen game comes to the front the dashboard switches to a separate "game layout", and back when it closes.
    public partial class MainWindow
    {
        DispatcherTimer _gameTimer;
        List<TileLayout> _gameLayout;
        bool _gameActive;
        int _gamePid, _gameCandidatePid, _gameCandidateTicks, _gameDismissedPid;
        string _gameName;

        // Apps that do not count as games even in full screen
        static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "chrome", "msedge", "firefox", "opera", "opera_gx", "brave", "vivaldi", "iexplore", "arc",
            "vlc", "mpc-hc64", "mpc-hc", "mpc-be64", "mpc-be", "potplayermini64", "potplayermini", "wmplayer", "Microsoft.Media.Player", "Video.UI", "mpv", "kmplayer",
            "spotify", "discord", "teams", "ms-teams", "zoom", "slack", "whatsapp", "telegram",
            "powerpnt", "winword", "excel", "acrord32", "acrobat", "sumatrapdf",
            "obs64", "obs32", "mstsc", "vmconnect", "vmware", "virtualbox", "devenv", "code", "photoshop", "premiere pro", "afterfx",
            "applicationframehost", "shellexperiencehost", "searchhost", "startmenuexperiencehost", "lockapp", "textinputhost", "searchapp",
            "steamwebhelper", "epicgameslauncher", "eadesktop", "battle.net", "ubisoftconnect", "galaxyclient", "riotclientux", "riotclientservices",
            "pcdeck", "claude", "taskmgr", "snippingtool", "screenclippinghost",
        };

        void InitGameMode()
        {
            _gameLayout = LoadGameLayout();
            _settings.GameLayout = _gameLayout;
            _gameTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _gameTimer.Tick += (_, _) => GameTick();
            _gameTimer.Start();
        }

        static List<TileLayout> DefaultGameLayout()
        {
            var show = new Dictionary<string, (int X, int Y, int W, int H)>
            {
                ["fps"] = (0, 0, 4, 3), ["ping"] = (4, 0, 4, 3), ["temp"] = (8, 0, 4, 3),
                ["cpu"] = (0, 3, 3, 3), ["gpu"] = (3, 3, 3, 3), ["ram"] = (6, 3, 3, 3), ["volume"] = (9, 3, 3, 3),
            };
            return TileDefs.Select(d => show.TryGetValue(d.Id, out var p)
                ? new TileLayout { Id = d.Id, X = p.X, Y = p.Y, W = p.W, H = p.H }
                : new TileLayout { Id = d.Id, W = d.W, H = d.H, Hidden = true }).ToList();
        }

        List<TileLayout> LoadGameLayout()
        {
            var saved = _settings.GameLayout;
            if (saved == null || saved.Count == 0) return DefaultGameLayout();
            var known = saved.Where(l => l != null).Select(l => l.Id).ToHashSet();
            var list = MergeLayout(saved, 2);
            foreach (var l in list.Where(l => !known.Contains(l.Id))) l.Hidden = true; // widgets added later start hidden in the game layout
            return list;
        }

        void GameTick()
        {
            if (_gameActive)
            {
                if (!_settings.GameModeAuto || !ProcessAlive(_gamePid)) SetGameMode(false);
                return;
            }
            if (!_settings.GameModeAuto) return;
            int pid = FullscreenForegroundGame(out string name);
            if (pid == 0 || pid == _gameDismissedPid) { _gameCandidatePid = 0; _gameCandidateTicks = 0; return; }
            if (pid == _gameCandidatePid) _gameCandidateTicks++;
            else { _gameCandidatePid = pid; _gameCandidateTicks = 1; }
            if (_gameCandidateTicks >= 3) { _gamePid = pid; _gameName = name; SetGameMode(true); }
        }

        static bool ProcessAlive(int pid)
        {
            try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
            catch { return false; }
        }

        int FullscreenForegroundGame(out string name)
        {
            name = null;
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return 0;
            var self = new WindowInteropHelper(this).Handle;
            if (fg == self || _cdWin != null && fg == new WindowInteropHelper(_cdWin).Handle) return 0;
            GetWindowThreadProcessId(fg, out uint pid);
            if (pid == 0 || pid == (uint)Environment.ProcessId) return 0;
            if (!GetWindowRect(fg, out var r)) return 0;
            var mon = MonitorFromWindow(fg, 2);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(mon, ref mi)) return 0;
            var m = mi.rcMonitor;
            if (r.Left > m.Left || r.Top > m.Top || r.Right < m.Right || r.Bottom < m.Bottom) return 0;
            try
            {
                using var p = Process.GetProcessById((int)pid);
                name = p.ProcessName;
            }
            catch { return 0; }
            if (NotGames.Contains(name)) return 0;
            return (int)pid;
        }

        void SetGameMode(bool on)
        {
            if (on == _gameActive) return;
            if (!on && _gameActive) _gameDismissedPid = 0;
            _gameActive = on;
            if (_editMode) SetEditMode(false);
            CloseSettingsMenu();
            _layout = on ? _gameLayout : _settings.Layout;
            _page = 0;
            ApplyLayout();
            GameBtn.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            GameBtn.ToolTip = on ? $"Oyun modu: {_gameName} — normal düzene dön" : null;
            _tray?.Refresh();
        }

        // Gamepad button in the top bar: return to the normal layout for this game
        void GameBtn_Click(object sender, RoutedEventArgs e)
        {
            _gameDismissedPid = _gamePid;
            SetGameMode(false);
            _gameDismissedPid = _gamePid;
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
    }
}
