<p align="center">
  <img src="PcDeck/Assets/logo-c.png" width="96" alt="PcDeck logo">
</p>

<h1 align="center">PcDeck</h1>

<p align="center">
  A second-monitor dashboard for Windows: system stats, media, sound, brightness, wireless and macro keys on one screen.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-10%202004%2B%20%7C%2011-0078D4" alt="Windows 10 2004+ and 11">
  <img src="https://img.shields.io/badge/.NET-8-512BD4" alt=".NET 8">
  <img src="https://img.shields.io/badge/UI-WPF-22D3EE" alt="WPF">
</p>

<p align="center">
  <b>English</b> · <a href="README.tr.md">Türkçe</a>
</p>

![PcDeck dashboard](docs/ekran.png)

> The interface of the app is in Turkish.

## Download

**[Download PcDeck-Lite.exe](https://github.com/gorkem07e/PcDeck/releases/latest/download/PcDeck-Lite.exe)** (about 80 MB, no installation needed)

1. The exe is not signed, so Windows may show a warning: **More info → Run anyway**.
2. Choose **Yes** when asked for administrator permission; FPS and CPU temperature need it.

All versions: [Releases](https://github.com/gorkem07e/PcDeck/releases)

## Features

- **System stats:** FPS, ping, live download/upload speed, CPU, GPU, RAM, temperatures, and fan speeds on supported MSI laptops
- **Speed test:** runs inside the dashboard, no browser needed
- **Media:** controls and cover art for the current track, plus a CD player that floats on the desktop
- **Sound:** master volume, per-app volume, microphone and output device selection
- **Brightness:** laptop screen and external monitors that support DDC/CI
- **Wi-Fi and Bluetooth:** turn on/off, connect to networks and audio devices
- **Macro keys:** open apps and websites with one press
- **Sticky note:** multi-page notes, to-do lists and drawing
- **Detached widget windows:** pull any widget out of the dashboard and place it anywhere on the screen
- **Game mode:** switches to a layout with large numbers when a full-screen game starts
- **Editable layout:** move, resize, add and remove widgets

Details: [User guide](docs/USAGE.md)

## Requirements

- 64-bit Windows 11, or Windows 10 version 2004 (19041) or later
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) to build
- Administrator permission for FPS and CPU temperature (if declined, the dashboard opens in limited mode)
- Optional [PawnIO](https://pawnio.eu) driver for accurate CPU temperature

Some values depend on the hardware. An unsupported value stays empty or is hidden.

## Building

```powershell
git clone https://github.com/gorkem07e/PcDeck.git
cd PcDeck
dotnet build PcDeck -c Release
.\PcDeck\bin\Release\net8.0-windows10.0.19041.0\win-x64\PcDeck.exe
```

Single-file exe (requires the .NET 8 Desktop Runtime on the computer it runs on):

```powershell
dotnet publish PcDeck -c Release -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o PcDeck-uygulama
```

Shareable build that needs no .NET installation and leaves out the keyboard light section:

```powershell
dotnet publish PcDeck -c Release -p:Share=true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o PcDeck-paylasim
```

## Privacy

- Settings and notes stay on your computer, in the `%AppData%\PcDeck` folder. PcDeck collects no usage data.
- Ping uses the address `1.1.1.1` by default.
- The speed test connects to Cloudflare's test server only when you press its button.
- While the CD player is in use, the track and artist name are sent to iTunes, and to Deezer if nothing is found there, to look up the genre and cover art.
- The icons of the YouTube, Kick and HBO Max keys are downloaded from the internet once.

## Libraries used

- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)
- [NAudio](https://github.com/naudio/NAudio)
- [Microsoft.Diagnostics.Tracing.TraceEvent](https://github.com/microsoft/perfview)
- [System.Management](https://www.nuget.org/packages/System.Management)

PcDeck is not affiliated with MSI, AJAZZ, Spotify or any other brand mentioned here.
