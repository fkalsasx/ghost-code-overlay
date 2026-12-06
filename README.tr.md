<div align="center">

<img src="assets/banner.jpg" alt="GhostCodeOverlay — OBS'te Görünmeyen Satır İçi Kod Teleprompter'ı" width="100%" />

# GhostCodeOverlay

**OBS kayıtlarında ve canlı ekran paylaşımlarında %100 görünmeyen, doğrudan aktif kod satırının üzerinde akan Windows kod teleprompter'ı.**

[🇬🇧 English](README.md) · **🇹🇷 Türkçe**

</div>

---

## 🎬 Canlı Demo (Senin Monitörün vs. OBS / Ekran Paylaşımı)

<div align="center">
  <img src="assets/demo.gif" alt="GhostCodeOverlay Canlı Demo — Senin Monitörün vs OBS" width="100%" />
</div>

---

## ✨ Neler Yapar?

Canlı kodlama yayını, YouTube eğitim videosu veya teknik sunum yaparken ikinci monitöre göz kaydırmadan doğrudan VS Code / Visual Studio / Notepad kod satırının tam üzerinde akan, **OBS, Discord, Zoom, Teams, Google Meet ve tarayıcı ekran paylaşımlarında kesinlikle görünmeyen** şeffaf hayalet kod katmanıdır.

- **🛡️ Garanti Tam Koruma (`WDA_EXCLUDEFROMCAPTURE 0x11`):**
  - Ana kod katmanı, köşe kontrol şeridi ve dahili kod editörü daha **ilk kare ekrana çizilmeden** yakalama korumasına alınır.
  - **1 saniyelik Fail-Closed Koruma Bekçisi:** Windows/DWM/GPU sıfırlamasında koruma düşerse anında yeniden kilitler; koruma sağlanamazsa pencereyi otomatik gizler.
  - `Alt+Tab`, `Win+Tab` ve görev çubuğu önizlemelerinde görünmez (`WS_EX_TOOLWINDOW`).
- **🎯 3 Katmanlı Otomatik Satır & İmleç Bulucu:**
  - `UI Automation (TextPattern)` → `Win32 Caret` → `MSAA OBJID_CARET` sırasıyla aktif kod satırını (boş satırlar dahil) otomatik tespit eder.
- **✨ Sıfır Üst Üste Binme & Geriye Kaymama:**
  - Yazdığın harfler anında silinir; kalan kısım `FormattedText` genişliği ve canlı `CaretX + 2px` korumasıyla imlecinin önünde çakılı durur, asla üst üste binmez ve asla geriye kaymaz.
  - Yüksek kontrastlı söz dizimi renklendirmesi ve ince yarı şeffaf şeridiyle hem koyu hem açık temalarda jilet gibi okunur.
- **⌨️ Satır Yaz & Bekle Senkronu:**
  - Sakin insan temposunda satırı yazar ve **`▍ ↵`** ile seni bekler; satırı yazıp **`Enter`**'a bastığında otomatik bir alt satıra iner.
- **🌐 Otomatik Türkçe / İngilizce Arayüz:**
  - Türkçe Windows'ta otomatik Türkçe, diğer sistemlerde İngilizce açılır; `⚙` ayarlarından tek tıkla `TR / EN` değiştirilebilir.

---

## 🚀 Kurulum & Çalıştırma

### Tek Tıkla Başlat (Kaynak Koddan)
[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) kurulu Windows 10 (2004+) / Windows 11 sistemde:

```powershell
dotnet build -c Release
.\Baslat.bat
```

Tek dosya `.exe` sürümü paketlemek için:

```powershell
powershell -ExecutionPolicy Bypass -File .\build-release.ps1
```

---

## ⌨️ Global Kısayollar

VS Code içinde yazarken (tıklama geçirgen modda) her yerden çalışır:

| Kısayol | İşlev |
|---|---|
| **`F5`** | Editördeki aktif kod satırını bul ve tam üstüne oturt |
| **`Enter`** / **`F2`** | Sonraki satıra geç (yazıp `Enter`'a basınca otomatik geçer) |
| **`F6`** / **`Alt + P`** | Duraklat / Devam Et |
| **`F7`** / **`F8`** | Yazma hızını azalt / artır (`0.20x` – `3.00x`) |
| **`F4`** / **`Alt + G`** | Elle Taşı & Hizala aç / kilitle |
| **`Alt + ↑ ↓ ← →`** | 1 piksel ince hizalama |
| **`F3`** | Sağ üstteki minik kontrol şeridini gizle / göster |
| **`F1`** / **`Alt + H`** | Her şeyi gizle / göster |
| **`Alt + V`** | Panodaki (kopyaladığın) kodu anında yazmaya başla |
| **`Alt + R`** | Baştan yaz |
| **`F10`** / **`Alt + Q`** | **Uygulamayı kapat** |

> **İpucu:** Uygulamanın yanına kendi `code.txt` dosyanı koyarsan açılışta otomatik olarak onu yükler.

## 📄 Lisans

[MIT License](LICENSE)
