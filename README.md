<p align="center">
  <img src="PcDeck/Assets/logo-c.png" width="96" alt="PcDeck logosu">
</p>

<h1 align="center">PcDeck</h1>

<p align="center">
  Windows için ikinci monitör paneli: sistem değerleri, medya, ses, parlaklık, kablosuz ve makro tuşları tek ekranda.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-10%202004%2B%20%7C%2011-0078D4" alt="Windows 10 2004+ ve 11">
  <img src="https://img.shields.io/badge/.NET-8-512BD4" alt=".NET 8">
  <img src="https://img.shields.io/badge/aray%C3%BCz-WPF-22D3EE" alt="WPF">
</p>

![PcDeck paneli](docs/ekran.png)

> **English:** PcDeck is a second-monitor dashboard for Windows built with WPF and .NET 8. It shows FPS, ping, network
> speed, temperatures and CPU/GPU/RAM usage, and controls media, volume, brightness, Wi-Fi, Bluetooth and app shortcuts.
> The interface is in Turkish.

## İndir

**[PcDeck-Lite.exe'yi indir](https://github.com/gorkem07e/PcDeck/releases/latest/download/PcDeck-Lite.exe)** (yaklaşık 80 MB, kurulum gerekmez, klavye ışığı bölümü yok)

1. Exe imzasız olduğu için Windows uyarı gösterebilir: **Ek bilgi → Yine de çalıştır**.
2. FPS ve işlemci sıcaklığı için yönetici iznine **Evet** de.

Tüm sürümler: [Releases](https://github.com/gorkem07e/PcDeck/releases)

## Özellikler

- **Sistem değerleri:** FPS, ping, anlık indirme/yükleme, işlemci, ekran kartı, RAM, sıcaklıklar ve desteklenen MSI laptoplarda fan hızları
- **Hız testi:** tarayıcı açmadan, panelin içinde
- **Medya:** çalan şarkının kontrolü ve kapağı, ekranda gezen CD oynatıcı
- **Ses:** ana ses, uygulama bazında ses, mikrofon ve çıkış cihazı seçimi
- **Parlaklık:** laptop ekranı ve DDC/CI destekleyen harici monitörler
- **Wi-Fi ve Bluetooth:** açma/kapama, ağlara ve ses cihazlarına bağlanma
- **Makro tuşları:** uygulama ve siteleri tek tuşla açma
- **Not kağıdı:** sayfalı notlar, yapılacaklar listesi ve çizim
- **Ayrı widget pencereleri:** istediğin widget'ı panelden ayırıp ekranın istediğin yerine koyma
- **Oyun modu:** tam ekran oyun açılınca büyük rakamlı düzene geçiş
- **Düzenlenebilir yerleşim:** widget'ları taşıma, boyutlandırma, ekleme ve kaldırma
- **Klavye ışığı:** kablolu, tek renkli AJAZZ AK820 için

Ayrıntılar: [Kullanım kılavuzu](docs/KULLANIM.md)

## Gereksinimler

- 64 bit Windows 11 ya da Windows 10 sürüm 2004 (19041) ve üzeri
- Derlemek için [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- FPS ve işlemci sıcaklığı için yönetici izni (reddedilirse panel kısıtlı modda açılır)
- Doğru işlemci sıcaklığı için isteğe bağlı [PawnIO](https://pawnio.eu) sürücüsü

Bazı değerler donanıma bağlıdır. Desteklenmeyen bir değer boş kalır ya da gizlenir.

## Derleme

```powershell
git clone https://github.com/gorkem07e/PcDeck.git
cd PcDeck
dotnet build PcDeck -c Release
.\PcDeck\bin\Release\net8.0-windows10.0.19041.0\win-x64\PcDeck.exe
```

Tek dosyalık exe (çalıştığı bilgisayarda .NET 8 Desktop Runtime gerekir):

```powershell
dotnet publish PcDeck -c Release -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o PcDeck-uygulama
```

.NET kurulumu gerektirmeyen, klavye ışığı içermeyen paylaşım sürümü:

```powershell
dotnet publish PcDeck -c Release -p:Share=true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o PcDeck-paylasim
```

## Gizlilik

- Ayarlar ve notlar yalnızca bilgisayarında, `%AppData%\PcDeck` klasöründe durur. PcDeck kullanım verisi toplamaz.
- Ping için varsayılan olarak `1.1.1.1` adresi kullanılır.
- Hız testi yalnızca tuşa basınca Cloudflare'ın test sunucusuna bağlanır.
- CD oynatıcı kullanılırken şarkı ve sanatçı adı, tür ve kapak bulmak için iTunes'a, orada bulunamazsa Deezer'a gönderilir.
- YouTube, Kick ve HBO Max tuşlarının simgeleri bir kez internetten indirilir.

## Kullanılan kütüphaneler

- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)
- [NAudio](https://github.com/naudio/NAudio)
- [Microsoft.Diagnostics.Tracing.TraceEvent](https://github.com/microsoft/perfview)
- [System.Management](https://www.nuget.org/packages/System.Management)

PcDeck; MSI, AJAZZ, Spotify ya da burada adı geçen diğer markalarla bağlantılı değildir.
