using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using PcDeck.Services;

namespace PcDeck
{
    // Sticky note: the note button in the top bar opens/closes it; notes stay in notes.json.
    public partial class MainWindow
    {
        NoteWindow _noteWin;
        NoteData _notes;
        DispatcherTimer _noteSaveTimer;

        void InitNotes()
        {
            if (_settings.NoteOpen) Loaded += (_, _) => SetNote(true);
        }

        void NoteBtn_Click(object sender, RoutedEventArgs e) => ToggleNote();

        // If it is minimized to the edge, open it instead of closing; a note opened with the button is always a full window
        public void ToggleNote()
        {
            if (_noteWin?.DockSide != null) { _noteWin.Restore(); return; }
            if (_noteWin == null) _settings.NoteDock = null;
            SetNote(_noteWin == null);
        }

        void SetNote(bool open)
        {
            if (open && _noteWin == null)
            {
                _notes ??= NoteData.Load();
                _noteWin = new NoteWindow(_notes, _settings);
                _noteWin.Changed += QueueNoteSettings;
                _noteWin.CloseRequested += () => SetNote(false);
                _noteWin.Show();
                _noteWin.Activate();
            }
            else if (!open && _noteWin != null)
            {
                StoreNoteSettings();
                var w = _noteWin;
                _noteWin = null;
                w.Close(); // saves while closing
            }
            if (_settings.NoteOpen != open) { _settings.NoteOpen = open; _settings.Save(); }
            UpdateNoteBtn();
            _tray?.Refresh();
        }

        void QueueNoteSettings()
        {
            if (_noteSaveTimer == null)
            {
                _noteSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
                _noteSaveTimer.Tick += (_, _) => { _noteSaveTimer.Stop(); StoreNoteSettings(); };
            }
            _noteSaveTimer.Stop();
            _noteSaveTimer.Start();
        }

        void StoreNoteSettings()
        {
            if (_noteWin == null) return;
            var r = _noteWin.NormalBounds;
            _settings.NoteX = r.X;
            _settings.NoteY = r.Y;
            _settings.NoteW = r.Width;
            _settings.NoteH = r.Height;
            _settings.NoteTopmost = _noteWin.PinnedTopmost;
            _settings.NoteDock = _noteWin.DockSide;
            _settings.NoteDockTop = _noteWin.DockSide != null ? _noteWin.DockTop : 0;
            _settings.Save();
        }

        void UpdateNoteBtn()
        {
            bool on = _noteWin != null;
            NoteBtn.Background = on ? (Brush)FindResource("AccPing") : (Brush)FindResource("KeyBg");
            NoteIcon.Foreground = on ? (Brush)FindResource("Bg") : (Brush)FindResource("Text");
        }

        void CloseNotesOnExit()
        {
            if (_noteWin == null) return;
            StoreNoteSettings();
            _noteWin.SaveNow();
            _noteWin.Close();
            _noteWin = null; // The NoteOpen setting stays true: the note opens again on the next launch
        }
    }
}
