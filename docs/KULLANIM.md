# PcDeck kullanım kılavuzu

[← README](../README.tr.md) · [English](USAGE.md)

## Çalıştırma

- Açılışta yönetici izni ister (UAC). Reddedersen kısıtlı modda açılır: FPS ve CPU sıcaklığı görünmez, geri kalan her şey çalışır.
- `--no-elevate` parametresiyle izin istemeden açılır.
- Uygulama birincil olmayan monitörde tam ekran açılır. Üst sağdaki monitör tuşu onu sonraki ekrana taşır; seçim kaydedilir.
- Ayarlar: `%AppData%\PcDeck\settings.json` (ping adresi `PingHost`, varsayılan `1.1.1.1`).
- Derleme ve yayınlama komutları: [README](../README.tr.md#derleme)
- Geliştirme: `PCDECK_TEST=1` açık olan örneğe dokunmadan ikinci kopya çalıştırır; `PCDECK_SETTINGS_DIR` ayar klasörünü değiştirir.
  Arayüzde beklenmedik bir hata olursa panel kapanmaz, `%AppData%\PcDeck\error.log` dosyasına yazılır.

## Düzeni değiştirme

- **Taşıma:** Bir widget'ı boş bir yerinden (tuş/kaydırıcı olmayan bir noktadan) tutup sürükle. Bırakılacak yer
  önizlenir: boş hücreye bırakırsan oraya taşınır, başka bir widget'ın üstüne bırakırsan (sığıyorlarsa) yer değiştirirler.
  Widget'ların 12 sütunlu ızgarada kendi konumları vardır; birini taşımak/küçültmek diğerlerini oynatmaz.
- **Boyut:** Üstteki kalem tuşuna bas. Her widget'ın sağ alt köşesindeki tutamaçtan sürükleyerek boyutlandır
  (ortada boyut, ör. `3 × 2` yazar); başka bir widget'a çarpan yöne büyümez. EDIT modunda widget'ın her yerinden tutup
  taşıyabilirsin. Tik tuşu ile çık, **Sıfırla** varsayılan düzene döner. Esc de EDIT modundan çıkar.
- **Widget ekle/kaldır:** EDIT modunda her widget'ın sol üstündeki kırmızı **−** tuşu onu kaldırır; üst çubuktaki **+** tuşu
  kaldırılanları geri ekler.
- **Pencere boyutu:** Üst çubuktaki ızgara tuşu; tam ekran, yarım, çeyrek, üçte bir ve üçte iki seçenekleri (Windows 11
  ekran bölmeleri gibi). Tam ekranda tüm widget'lar tek ekranda gösterilir (6 satırdan fazlaysa satırlar basıklaşır).
  Küçük pencerede widget'lar okuma sırasıyla dizilir, sığmayanlar sayfalara bölünür. Sayfalar alttaki noktalardan,
  fare tekerleğiyle veya ←/→ tuşlarıyla değiştirilir.
- Düzen `settings.json` içindeki `Layout` (gizlenenler `Hidden`) ve `WindowMode` alanlarına kaydedilir.

## Ses ve mikrofon

- **Ses** widget'ındaki ayar tuşu uygulama ses seviyelerini açar: her uygulamanın ayrı seviyesi, sessize alma ve canlı
  seviye çubuğu. O an ses çıkaranlar en üstte.
- **Mikrofon** widget'ı: hassasiyet (Windows giriş seviyesi), sessiz, ±5. Ayar tuşu mikrofon penceresini açar:
  giriş cihazı seçimi, hassasiyet ve anlık ses çubuğu. Ölçüm için mikrofon yalnızca bu pencere açıkken dinlenir
  (kayıt yapılmaz; Windows görev çubuğunda mikrofon simgesi görünür).

## CD oynatıcı

- Medya widget'ının sağ üstündeki **CD tuşu** ekranda gezen CD oynatıcıyı açar/kapatır. Müzik çalarken kapak fotoğrafı
  diske basılı bir CD döner; müzik durunca yavaşlayıp durur. Sürükleyerek taşı, fare tekerleğiyle büyüt/küçült,
  çift tıkla durdur/oynat. Üzerine gelince şarkı adı ve ileri/geri tuşları belirir; sağ tık: Her zaman üstte / Kapat.
  Konum ve boyut kaydedilir.
- **Ayar tuşu** (CD tuşunun yanında): ekranda CD oynatıcı, yalnızca Spotify çalarken göster, her zaman üstte,
  widget görünümü (**Klasik** ya da **CD**) ve tasarım seçimi.
- Tasarımlar: Ateş (rap/hip-hop), Diken (metal/trap/phonk/punk), Testere (rock), Krom (elektronik/dance),
  Sıvı (indie/alternatif), Altın (caz/blues/soul/klasik), Holo (pop), Bakır (türkü/halk/dünya).
  **Otomatik** seçiliyken tasarım çalan şarkının türüne göre değişir.
- Tür, Spotify Windows'a vermediği için şarkı adı ve sanatçıyla iTunes arama servisinden (bulunamazsa Deezer'dan)
  alınır; yalnızca CD özelliği kullanılırken sorulur ve `genres.json` dosyasına önbelleğe alınır. Oynatıcı kapak
  vermezse kapak da aynı yerden alınır.
- Geliştirme: `PCDECK_CDSHOT=<klasör>` her tasarımı o anki şarkıyla PNG'ye çizer; `PCDECK_NOTHUMB=1` oynatıcının
  kapağını yok sayar (internetten kapak yedeğini denemek için).

## Klavye ışığı (AJAZZ AK820)

Sağ üstteki ayarlar tuşu (⚙) küçük bir menü açar: Widget'ları düzenle, Her zaman üstte, Sonraki ekrana taşı ve Klavye ışığı. Üst çubuk sağdan sola: Kapat, Pencere boyutu, Simge durumuna küçült, Ayarlar.

"Klavye ışığı" ekranı kablolu, tek renkli AK820'yi (USB `1A2C:9605`) yönetir:

- 20 ışık modu, animasyonlu önizlemeleriyle (Sabit, Özel, Animasyon, Tuşa basınca grupları). "Özel" mod, klavyede Fn ile kaydettiğin tuş düzenini açar.
- Işık aç/kapa, 4 kademe parlaklık, 5 kademe hız.
- Otomatik: ekran kilitlenince ya da belirli süre boşta kalınca ışığı kapatır, dönünce açar.
- Klavye ayarı kendi hafızasına yazar; çıkarıp takınca da kalır.
- Gece modu: seçtiğin saatler arasında (varsayılan 23:00–08:00) parlaklık "Düşük"e iner, sonra geri döner.

Komut: 8 baytlık feature report, MI_01 / kullanım sayfası 0xFF01: `07 FF FF <mod-1> <parlaklık 0–4, 0 = kapalı> <hız-1> 00 00`. Başka komut gönderilmez. Klavye o anki ayarı bildirmediği için Fn tuşlarıyla yapılan değişiklikler panelde görünmez. Bilgisayardan tuş tuş ışık bu firmware'de çalışmıyor.

## Oyun modu

Tam ekran bir oyun 3 saniye önde kalınca panel ayrı bir oyun düzenine geçer (FPS, ping, sıcaklık, işlemci, ekran kartı, RAM, ses; sayılar büyük). Oyun kapanınca normal düzene döner. Üst çubukta oyun kolu tuşu belirir; basınca o oyun için normal düzene dönülür. Oyun modundayken "Widget'ları düzenle" oyun düzenini düzenler. Tarayıcılar, video oynatıcılar ve oyun başlatıcıları oyun sayılmaz. Ayarlar menüsünden kapatılabilir.

## Sistem tepsisi

Küçültünce panel görev çubuğu yerine saatin yanındaki tepsiye gizlenir (ayarlar menüsünden kapatılabilir). Tepsi simgesine tıklamak paneli açar/gizler; sağ tık menüsünde klavye ışığı aç/kapa, oyun modu ve çıkış var.

## Yenile (F5)

Üst çubuktaki yenile tuşu veya F5: makro tuşlarını, parlaklık ekranlarını, ses aygıtlarını, Wi-Fi/Bluetooth durumunu, medyayı ve klavye bağlantısını baştan okur.

## Not kağıdı

Üst çubukta ayarlar tuşunun solundaki not tuşu (veya tepsi menüsü) masaüstünde gezen bir not kağıdı açar/kapatır.

- Başlıktan tutup ekranın her yerine sürüklenir, sağ alt köşeden boyutlandırılır; raptiye "her zaman üstte" yapar.
- **Yazı:** yazı tipi, punto, kalın / italik / altı çizili / üstü çizili, fosforlu işaretleme (5 renk), yazı rengi, madde işaretleri, numaralı liste, tıklanınca işaretlenen yapılacak kutuları (☐ / ☑).
- **Çizim:** kalem (7 renk, 3 kalınlık), fosforlu kalem, silgi; Ctrl+Z ile geri alma.
- **Sayfalar:** ‹ › ile gezilir, + ile yeni sayfa eklenir, çöp kutusu sayfayı siler (iki kez basarak onay).
- Sağ üstteki ^ ile araç çubuğu gizlenir; gizliyken ortadaki aşağı ok tekrar açar.
- Kapatma tuşunun solundaki küçültme tuşu notu yakın olduğu kenara (sağ/sol) yapışık bir sekmeye çevirir; üzerine gelince dışarı kayar, tıklayınca açılır, sürükleyerek kenar boyunca taşınır.
- İçerik `notes.json`'da kalır; kapatıp açınca ve uygulama yeniden başlayınca geri gelir. Yalnızca fırça simgeli "Sayfayı temizle" (iki kez bas) siler.

## Ayrı widget pencereleri

Bir widget'ın üzerine gelince sağ üstte çıkan "ayrı pencerede göster" tuşu onu kendi penceresine taşır, panel tepsiye gizlenir. Üzerine gelince çıkan şeritte + (başka widget ayır), raptiye (her zaman üstte) ve panele geri koy tuşları vardır; sağ alt köşeden büyür. Tepsi menüsündeki "Ayrı widget'lar" listesinden de ayrılıp geri konabilir. Panel açıkken, panelin üstüne denk gelen ayrı widget'lar gizlenir. Konumlar hatırlanır.

## Makro tuşları

- Tuş sayısı makro kutucuğunun boyutu kadardır (4 × 2 → 8 tuş). Kutucuk küçülünce sondaki tuşlar gizlenir ama silinmez.
- Boş tuşa tıklayınca hazır liste açılır: Steam, Opera, Discord, Epic Games, Attack Shark X6, SteelSeries GG, Spotify, Claude,
  YouTube, Kick, HBO Max, EA app, VALORANT, Counter-Strike 2. Yüklü olmayanlar soluk görünür.
  "Başka bir uygulama seç…" dosya seçiciyi açar.
- YouTube, Kick ve HBO Max tuşları sitenin logosunu gösterir ve siteyi Opera'da açar (Opera yoksa varsayılan tarayıcıda).
  Logolar ilk kullanımda bir kez indirilir: `%AppData%\PcDeck\icons`.
- Tuşları tutup sürükleyerek yerlerini değiştir. Sağ tık: Değiştir / Kaldır.

## Notlar

- **İndirme / yükleme**: Ping kutusundaki değerler internete çıkan ağ kartının Windows sayaçlarından okunur, veri harcamaz.
  Kutunun sağ üstündeki tuş hız testini başlatır (tekrar basınca durdurur): Cloudflare'ın test sunucusundan yaklaşık 8 sn
  indirir, 8 sn yükler; sonuç 1 dakika görünür. Kendiliğinden çalışmaz; sürerken ping yükselir.
- **Fan hızları**: MSI laptoplarda sıcaklık kutusunda işlemci ve ekran kartı fanının devri görünür (MSI'ın WMI arayüzünden yalnızca okunur, yönetici izni gerekir). Desteklenmeyen bilgisayarlarda bu satır görünmez.
- **CPU sıcaklığı**: LibreHardwareMonitor, Intel/AMD sensörleri için **PawnIO** sürücüsünü kullanır (https://pawnio.eu).
  Kurulu değilse yaklaşık ACPI değeri gösterilir ya da hiç gösterilmez.
- **FPS**: Ön planda olan son uygulamanın (panelin kendisi hariç) FPS'i. RivaTuner (RTSS / MSI Afterburner) açıksa
  onun değeri, değilse DirectX Present olayları (ETW, PresentMon'un yöntemi) kullanılır. ETW yolu DX9–DX12 oyunları ve
  DXGI üzerinden sunan Vulkan/OpenGL oyunları için çalışır; diğerleri için RTSS gerekir.
- **Wi-Fi**: Ağ listesi sadece yenile tuşuna basınca taranır (sürekli tarama oyunda ping sıçramasına yol açar).
  Ağ adlarını görmek için Windows 11'de Ayarlar > Gizlilik > Konum > "Masaüstü uygulamalarının konuma erişmesine izin ver" açık olmalı.
- **Bluetooth**: Kulaklık/hoparlörler doğrudan bağlanır/ayrılır. Diğer cihazlara tıklayınca Bluetooth ayarları açılır.
- **Parlaklık**: Laptop ekranı WMI ile, harici monitörler DDC/CI ile ayarlanır (monitörün menüsünden DDC/CI açık olmalı).

## Logo

Üç logo hazır: `PcDeck\Assets\logo-a/b/c` (.ico, .png, .svg). Hangisinin kullanılacağı `PcDeck.csproj` içindeki
`<PcDeckLogo>c</PcDeckLogo>` satırıyla seçilir; değiştirip yeniden derleyince exe ve görev çubuğu simgesi birlikte değişir.
Logoları yeniden üretmek/düzenlemek için: `powershell -ExecutionPolicy Bypass -File PcDeck\Assets\make-icons.ps1`

## UAC sormadan Windows ile başlatma (isteğe bağlı)

Yönetici PowerShell'de, yolu kendi exe yolunla değiştirerek:

```powershell
schtasks /create /tn PcDeck /sc onlogon /rl highest /tr "\"C:\yol\PcDeck.exe\""
```
