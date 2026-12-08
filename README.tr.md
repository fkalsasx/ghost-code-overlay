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
  - Ana kod katmanı, köşe kontrol şeridi, dahili kod editörü, doğrulama penceresi **ve tüm açılır menü (Popup) / ipucu (ToolTip) pencereleri** yakalama korumasına alınır.
  - **1 saniyelik Fail-Closed Koruma Bekçisi:** Windows/DWM/GPU sıfırlamasında koruma düşerse anında yeniden kilitler; koruma sağlanamazsa pencereyi otomatik gizler.
  - `Alt+Tab`, `Win+Tab` ve görev çubuğu önizlemelerinde görünmez (`WS_EX_TOOLWINDOW`).
  - **Canlı Doğrulama Paneli (`🛡 Doğrula`):** Yayın öncesi tek tıkla 8 sistem kontrolü ve yan yana canlı `BitBlt` yakalama kanıtı.
- **🎯 3 Katmanlı Otomatik Satır & İmleç Bulucu:**
  - `UI Automation (TextPattern)` → `Win32 Caret` → `MSAA OBJID_CARET` sırasıyla aktif kod satırını (boş satırlar dahil) otomatik tespit eder.
- **✨ Sıfır Üst Üste Binme & Çift Monitör Uyumlu Satır Sarma:**
  - Yazdığın harfler anında silinir; kalan kısım `FormattedText` genişliği ve canlı `CaretX + 2px` korumasıyla imlecinin önünde çakılı durur, hızlı yazsan bile asla üst üste binmez ve asla geriye kaymaz.
  - 4 renk teması (`Cyber Cyan`, `Copilot Ghost`, `Matrix Neon`, `Warm Amber`), ayarlanabilir arka şerit opaklığı ve bulunduğun monitör kenarına göre otomatik satır sarma.
- **⌨️ Satır Yaz & Bekle + Anlık Satır & Geri Dönüş:**
  - Sakin insan temposunda satırı yazar ve **`▍ ↵`** ile seni bekler; dilersen **⚡ Anlık Satır** moduyla beklemeden tüm satırı anında gösterir.
  - Yanlışlıkla çift `Enter` bastığında **`⏮` / `Alt+B`** ile tek tuşta bir önceki satıra dönebilirsin; son yüklediğin kod oturumlar arasında otomatik hatırlanır (`last_script.txt`).
- **🔒 Akıllı Editör Kilidi & Sistem Tepsisi (System Tray):**
  - **Editör Dışında Oto-Gizle** özelliğiyle VS Code'dan Discord, OBS veya tarayıcıya geçtiğinde hayalet kod otomatik gizlenir ve yazdıkların kodu silmez; editöre döndüğün an kaldığın harften geri gelir.
  - Sistem tepsisi ikonu sayesinde `F3`/`F1` ile gizlenen paneli tek tıkla geri getirebilirsin.
- **🌐 6 Dilde Küresel Arayüz (`EN / TR / DE / ES / FR / RU`):**
  - Sistem dilini otomatik algılar; kontrol şeridindeki **`🌐`** butonuyla tek tıkla canlı dil değiştirilebilir. Ayarlarda tek tıkla **⚡ Oto Font** ve **↺ Varsayılan** sıfırlama bulunur.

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
| **`Alt + B`** | Önceki kod satırına geri dön (`⏮`) |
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
