# PcDeck user guide

[← README](../README.md) · [Türkçe](KULLANIM.md)

The interface is in Turkish. Where it helps, this guide gives the on-screen label in parentheses.

## Running

- The app asks for administrator permission (UAC) at startup. If you decline, it opens in limited mode: FPS and CPU temperature are hidden, everything else works.
- With the `--no-elevate` parameter it opens without asking.
- The app opens full screen on a monitor that is not the primary one. The monitor button at the top right moves it to the next screen; the choice is saved.
- Settings: `%AppData%\PcDeck\settings.json` (ping address `PingHost`, default `1.1.1.1`).
- Build and publish commands: [README](../README.md#building)
- Development: `PCDECK_TEST=1` runs a second copy without touching the open one; `PCDECK_SETTINGS_DIR` changes the settings folder.
  If an unexpected interface error occurs, the dashboard stays open and the error is written to `%AppData%\PcDeck\error.log`.

## Changing the layout

- **Move:** Drag a widget by an empty spot (one without a button or slider). The drop position is previewed: drop it on
  an empty cell to move it there, or on another widget to swap the two if they fit. Widgets have their own positions on
  a 12-column grid; moving or shrinking one does not shift the others.
- **Resize:** Press the pencil button at the top. Drag the handle at the bottom right corner of a widget to resize it
  (the size, e.g. `3 × 2`, appears in the middle); it does not grow into another widget. In EDIT mode you can drag a
  widget from anywhere on it. Leave with the check button or Esc. **Reset** (Sıfırla) restores the default layout.
- **Add/remove widgets:** In EDIT mode the red **−** button at the top left of a widget removes it; the **+** button in
  the top bar adds removed widgets back.
- **Window size:** The grid button in the top bar offers full screen, half, quarter, one third and two thirds (like
  Windows 11 snap layouts). In full screen all widgets fit on one screen (rows get shorter when there are more than 6).
  In a small window the widgets are laid out in reading order and the ones that do not fit go to further pages. Change
  pages with the dots at the bottom, the mouse wheel or the ←/→ keys.
- The layout is saved in the `Layout` (hidden widgets: `Hidden`) and `WindowMode` fields of `settings.json`.

## Sound and microphone

- The settings button on the **Sound** (Ses) widget opens the app volumes: separate level, mute and live level bar for
  each app. Apps that are currently playing sound are at the top.
- **Microphone** (Mikrofon) widget: sensitivity (Windows input level), mute, ±5. Its settings button opens the microphone
  window: input device selection, sensitivity and a live level bar. The microphone is only listened to for metering while
  this window is open (nothing is recorded; Windows shows the microphone icon in the taskbar).

## CD player

- The **CD button** at the top right of the media widget turns the floating CD player on and off. While music plays, a CD
  with the cover art printed on it spins; when the music stops it slows down and stops. Drag to move, use the mouse wheel
  to resize, double-click to pause/play. Hovering shows the track name and the previous/next buttons; right-click offers
  Always on top / Close. Position and size are saved.
- **Settings button** (next to the CD button): show the CD player on screen, show it only while Spotify is playing,
  always on top, widget style (**Classic** (Klasik) or **CD**) and design selection.
- Designs: Fire (Ateş; rap/hip-hop), Thorn (Diken; metal/trap/phonk/punk), Saw (Testere; rock), Chrome (Krom;
  electronic/dance), Liquid (Sıvı; indie/alternative), Gold (Altın; jazz/blues/soul/classical), Holo (pop), Copper
  (Bakır; Turkish folk/folk/world). With **Automatic** (Otomatik) selected, the design follows the genre of the current track.
- Spotify does not pass the genre to Windows, so it is looked up by track and artist name in the iTunes search service (or
  Deezer if not found). It is only requested while the CD feature is in use, and cached in `genres.json`. If the player
  provides no cover art, the cover comes from the same place.
- Development: `PCDECK_CDSHOT=<folder>` renders every design with the current track to PNG; `PCDECK_NOTHUMB=1` ignores the
  player's cover art (to test the online fallback).

## Keyboard light (AJAZZ AK820)

The settings button (⚙) at the top right opens a small menu: Edit widgets, Always on top, Move to next screen and Keyboard light. The top bar from right to left: Close, Window size, Minimize, Settings.

The "Keyboard light" (Klavye ışığı) screen controls the wired, single-color AK820 (USB `1A2C:9605`):

- 20 light modes with animated previews (grouped as Static, Custom, Animation and On key press). "Custom" mode turns on the key layout you saved on the keyboard with Fn.
- Light on/off, 4 brightness levels, 5 speed levels.
- Automatic: turns the light off when the screen locks or after a set idle time, and back on when you return.
- The setting is written to the keyboard's own memory, so it survives unplugging.
- Night mode: brightness drops to "Low" between the hours you choose (default 23:00–08:00), then goes back.

Command: 8-byte feature report, MI_01 / usage page 0xFF01: `07 FF FF <mode-1> <brightness 0–4, 0 = off> <speed-1> 00 00`. No other command is sent. The keyboard does not report its current setting, so changes made with the Fn keys do not appear in the dashboard. Per-key lighting from the computer does not work on this firmware.

## Game mode

When a full-screen game stays in front for 3 seconds, the dashboard switches to a separate game layout (FPS, ping, temperature, CPU, GPU, RAM, sound; large numbers). It returns to the normal layout when the game closes. A gamepad button appears in the top bar; pressing it returns to the normal layout for that game. In game mode, "Edit widgets" edits the game layout. Browsers, video players and game launchers do not count as games. It can be turned off in the settings menu.

## System tray

When minimized, the dashboard hides in the tray next to the clock instead of the taskbar (can be turned off in the settings menu). Clicking the tray icon shows/hides the dashboard; the right-click menu has keyboard light on/off, game mode and exit.

## Refresh (F5)

The refresh button in the top bar or F5 re-reads the macro keys, brightness screens, audio devices, Wi-Fi/Bluetooth state, media and keyboard connection.

## Sticky note

The note button to the left of the settings button in the top bar (or the tray menu) opens/closes a sticky note that floats on the desktop.

- Drag it by the title bar to anywhere on the screen and resize it from the bottom right corner; the pin keeps it always on top.
- **Text:** font, size, bold / italic / underline / strikethrough, highlighting (5 colors), text color, bullets, numbered lists, to-do boxes you can tick (☐ / ☑).
- **Drawing:** pen (7 colors, 3 widths), highlighter, eraser; undo with Ctrl+Z.
- **Pages:** browse with ‹ ›, add a page with +, delete the page with the trash can (press twice to confirm).
- The ^ at the top right hides the toolbar; while hidden, the down arrow in the middle brings it back.
- The minimize button to the left of the close button turns the note into a tab attached to the nearest edge (right/left). It slides out when you hover over it, opens when clicked, and can be dragged along the edge.
- The content is kept in `notes.json` and comes back after closing the note or restarting the app. Only the brush button "Clear page" (Sayfayı temizle, press twice) erases it.

## Detached widget windows

The "show in separate window" button that appears at the top right when you hover over a widget moves it to its own window, and the dashboard hides in the tray. The strip that appears on hover has + (detach another widget), a pin (always on top) and a button to put it back in the dashboard; resize it from the bottom right corner. Widgets can also be detached and put back from the "Detached widgets" (Ayrı widget'lar) list in the tray menu. While the dashboard is open, detached widgets that overlap it are hidden. Positions are remembered.

## Macro keys

- The number of keys follows the size of the macro widget (4 × 2 → 8 keys). When the widget shrinks, the last keys are hidden but not deleted.
- Clicking an empty key opens a ready-made list: Steam, Opera, Discord, Epic Games, Attack Shark X6, SteelSeries GG, Spotify, Claude,
  YouTube, Kick, HBO Max, EA app, VALORANT, Counter-Strike 2. Apps that are not installed look faded.
  "Choose another app…" (Başka bir uygulama seç…) opens the file picker.
- The YouTube, Kick and HBO Max keys show the site's logo and open the site in Opera (or in the default browser if Opera is not installed).
  The logos are downloaded once, on first use: `%AppData%\PcDeck\icons`.
- Drag keys to rearrange them. Right-click: Change / Remove.

## Notes

- **Download / upload**: The values in the ping box are read from the Windows counters of the network adapter that goes online, so they use no data.
  The button at the top right of the box starts the speed test (press again to stop): it downloads from Cloudflare's test
  server for about 8 s and uploads for 8 s; the result stays visible for 1 minute. It never runs on its own; ping rises while it runs.
- **Fan speeds**: On MSI laptops the temperature box shows the CPU and GPU fan speeds (read-only, from MSI's WMI interface; needs administrator permission). The row is hidden on unsupported computers.
- **CPU temperature**: LibreHardwareMonitor uses the **PawnIO** driver for Intel/AMD sensors (https://pawnio.eu).
  Without it, an approximate ACPI value is shown, or none at all.
- **FPS**: The FPS of the last app in the foreground (other than the dashboard itself). If RivaTuner (RTSS / MSI Afterburner)
  is running, its value is used; otherwise DirectX Present events (ETW, the method PresentMon uses). The ETW method works for
  DX9–DX12 games and for Vulkan/OpenGL games that present through DXGI; others need RTSS.
- **Wi-Fi**: The network list is scanned only when you press the refresh button (constant scanning causes ping spikes in games).
  To see network names on Windows 11, Settings > Privacy > Location > "Let desktop apps access your location" must be on.
- **Bluetooth**: Headphones and speakers connect/disconnect directly. Clicking other devices opens the Bluetooth settings.
- **Brightness**: The laptop screen is adjusted through WMI and external monitors through DDC/CI (DDC/CI must be on in the monitor's menu).

## Logo

Three logos are included: `PcDeck\Assets\logo-a/b/c` (.ico, .png, .svg). The `<PcDeckLogo>c</PcDeckLogo>` line in
`PcDeck.csproj` selects which one is used; change it and rebuild, and the exe and taskbar icons change together.
To regenerate or edit the logos: `powershell -ExecutionPolicy Bypass -File PcDeck\Assets\make-icons.ps1`

## Starting with Windows without a UAC prompt (optional)

In an administrator PowerShell, replacing the path with the path of your own exe:

```powershell
schtasks /create /tn PcDeck /sc onlogon /rl highest /tr "\"C:\path\PcDeck.exe\""
```
