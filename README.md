<div align="center">

# GÜRSOY KUYUMCULUK

### İnternet kesilse bile durmayan, kur sıçramasında sermayeyi koruyan ve Türkçe konuşan kuyumculuk sistemi — **tek kuruş API maliyeti olmadan.**

![.NET 10](https://img.shields.io/badge/.NET-10.0-18345C?style=for-the-badge)
![DevExpress](https://img.shields.io/badge/DevExpress-26.1.6-D4AF37?style=for-the-badge)
![SQLite + EF Core](https://img.shields.io/badge/SQLite%20%2B%20EF%20Core-10-3465A4?style=for-the-badge)
![Tests](https://img.shields.io/badge/xUnit%20Test-91%20%2F%2091%20PASS-16A34A?style=for-the-badge)
![Local AI](https://img.shields.io/badge/OpenN%C4%B0SA-100%25%20Yerel%20AI-6D28D9?style=for-the-badge)

**Fırat Üniversitesi · Teknoloji Fakültesi · Yazılım Mühendisliği Bölümü**  
**YMH219 – Nesne Tabanlı Programlama Dönem Projesi (2026)** · Geliştiren: **250542005 Utku Efe GÜRSOY**

[**Kurulumu İndir (`setup/`)**](https://github.com/UtkuEfeGursoy/YMH219-GursoyKuyumculuk/tree/main/setup) · [**Release `v1.0.0`**](https://github.com/UtkuEfeGursoy/YMH219-GursoyKuyumculuk/releases/tag/v1.0.0) · [**YMH219 Raporu (`.docx`)**](docs/YMH219_NTP_Proje_Raporu_Gursoy_Kuyumculuk.docx)

</div>

---

> **"Kuyumcuda hata payı kuruş değil, gramdır."**  
> Bir Excel tablosundaki yanlış milyem, parçalı ödemedeki unutulan cari pay ya da gün sonunda fark edilmeyen açık has pozisyonu — tek bir günde haftalık kârı silebilir.  
> **Gürsoy Kuyumculuk**, sıradan bir CRUD ödevi değil; gerçek bir kuyumcu tezgahının en kritik 6 kayıp noktasını yazılım güvencesiyle kapatan lüks bir masaüstü sistemdir.

---

## İlk Bakışta Uygulama

![Gürsoy Kuyumculuk — Altın Satış ve Hurda Takas POS Ekranı](docs/screenshots/01_altin_satis_pos.png)

| Yönetim Özeti & Açık Has Riski | Müşteri Canlı Kur Vitrini (2. Ekran) |
| :---: | :---: |
| ![Yönetim Özeti Dashboard](docs/screenshots/02_yonetim_ozeti_dashboard.png) | ![Müşteri Vitrin Ekranı](docs/screenshots/08_musteri_vitrin_ekrani.png) |

---

## Eski Yöntem vs. Gürsoy Kuyumculuk

İnsanlar yazılım değil, **daha az risk ve daha hızlı kasa** satın alır.

| Kuyumcunun Gerçek Sorunu | Eski / Klasik Yöntem | Gürsoy Kuyumculuk ile Sonuç |
| :--- | :--- | :--- |
| **Açık has erimesi** | Gün sonunda defter/hesap makinesiyle fark edilir | Canlı **Net Has Farkı** + `%2` kur hareketi risk uyarısı (`HedgeAnalyzer`) |
| **Hurda takas & yuvarlama hatası** | `float/double` veya elde yuvarlama ile sapma | `decimal` + `MidpointRounding.AwayFromZero` (`N4` Has / `N2` TL) |
| **Cumartesi kasa kuyruğu** | Tek sepet, barkod karışıklığı, yavaş ekran | **Çoklu isimli bekletilen sepet** + `Nakit/POS/Havale/Cari` parçalı ödeme + `F9/F10/F12` |
| **İptal sonrası bozulan cari bakiye** | Sadece fiş silinir, cari borç havada kalır | Atomik `BeginTransactionAsync` + `IPT-*` **tüm hareketlerin** birebir ters kaydı |
| **İnternet kesintisi veya API sıçraması** | Yanlış fiyatla satış veya uygulama donması | **`%15` devre kesici**, çevrimdışı önbellek, sahte fallback **yok** |
| **Bulut AI maliyeti & veri gizliliği** | Aylık dolar API faturası, müşteri verisi dışarıda | **`%100` yerel OpenNİSA**: `LLamaSharp` CPU + `Whisper.net` STT + `Piper` Ezgi Türkçe ses |

---

## 6 Çekirdek Modül (Tek Tezgah, Sıfır Karmaşa)

- **Altın Satış & Hurda Takas (POS):** 60 FPS çift tamponlu C# GDI+ animasyonlu vitrin (`GoldShowcaseControl`), barkod okutma, otomatik `Has / Milyem / İşçilik / Fire` hesabı ve anında `Kuru Kilitle (F10)`.
- **İkinci Ekran Müşteri Vitrini:** Her 5 saniyede bir canlı `finans.truncgil.com/v4/today.json` kurlarını artış/düşüş yönü, son güncelleme saati ve aktif sepet tutarıyla ikinci monitöre tam ekran (kiosk) yansıtır.
- **Stok & Barkod Yönetimi:** Kritik stok uyarısı (`3`), maliyet/işçilik sütunları, pasif ürün filtresi ve kilidi, yönetici PIN onaylı `-1 Stok` / `Stok Düzelt` / `Sil`.
- **Cari Hesaplar & Toptancı Muhasebesi:** `Has / TL / USD` bakiyeleri, `TL ↔ Has` (`N4`) çift yönlü kur dönüştürücü, açılış/devir mutabakat fark uyarısı, yürüyen bakiye sütunları ve PIN onaylı ters kayıt.
- **Emanet & Tamir Atölyesi:** 4 aşamalı iş akışı (`Teslim Alındı → Atölyede → Teslime Hazır → Teslim Edildi`), geri adım onayı, soft-cancel (`[İPTAL: ...]`) ve QR kodlu müşteri teslim fişi.
- **OpenNİSA Yerel Sesli Asistan:** *"Bugünkü ciro nedir?"*, *"20 gr 22 ayar burma ekle"*, *"Son satırı sil"* (onay kapılı) komutlarını **`Hey Nisa`** uyandırma kelimesiyle anlar; `<live_context>` sınır etiketleriyle uydurma fiyat üretmez ve 45 sn TTL onaylı indirim koruması içerir.

---

## 5 Profesyonel PDF Çıktısı (`DevExpress XtraReport`)

1. **`TradeInReceiptReport`** — Satış & Hurda Takas Belgesi (Satış/Hurda ara toplamları, tek imza bloğu, KVKK Md.10/11 özeti)
2. **`GoldCertificateReport`** — Ayar ve Orijinallik Sertifikası (`InvariantCulture` HMAC-SHA256 `|SIG:` QR doğrulaması)
3. **`AccountStatementReport`** — Cari Hesap Ekstresi (Açılış/Devir, yürüyen `Has / TL / USD` `N4` bakiye, fark uyarısı)
4. **`CustodialTicketReport`** — Emanet ve Tamir Teslim Fişi (QR kod, kırmızı `İPTAL EDİLDİ` rozeti, personel adı gizleme)
5. **`EndOfDayHasReport`** — Gün Sonu Has Altın & Kasa Mutabakat Raporu

Örnek çıktılar: [`docs/ornek_raporlar/`](docs/ornek_raporlar/)

---

## Mimari & OOP Tasarımı (YMH219)

| UML Sınıf ve OOP Mimarisi | SQLite ER Diyagramı (11 Tablo) |
| :---: | :---: |
| ![UML Sınıf Diyagramı](docs/diagrams/03_uml_class.png) | ![Veritabanı ER Diyagramı](docs/diagrams/07_er_diyagrami.png) |

| OOP İlkesi | Projedeki Gerçek Karşılığı |
| :--- | :--- |
| **Soyut Sınıf (`abstract`)** | `BaseEntity` (11 varlık sınıfının atası) · `GursoyReportBase : XtraReport` (5 PDF raporunun atası) |
| **Arayüz (`interface`)** | `IAtelierView` · `ILiveRateService` · `IGoldPricingService` · `IChatClient` |
| **Kalıtım & Çok Biçimlilik** | `override IsValid()`, `override GetEntitySummary()`, `override ReportDocumentTitle` |
| **Kapsülleme & Güvenlik** | Rol bazlı ayrı tuzlu `PBKDF2-SHA256` (100k), `FixedTimeEquals`, kalıcı `auth_lock.json`, `volatile`/kilitli durumlar |
| **Koleksiyon & Generics** | `List<T>`, `ConcurrentDictionary<K,V>`, `LinkedList<T>` (40 kayıtlık LRU TTS önbelleği), `IDbContextFactory<T>` |
| **Katmanlı Mimari** | `KuyumcuAI.Core` (`Domain`, `Infrastructure`, `OpenNisa`) · `KuyumcuAI.Desktop` · `KuyumcuAI.Tests` |

---

## 30 Saniyede Çalıştır

### Seçenek 1 — Hazır Kurulum (`.exe`)
1. [**`setup/`**](https://github.com/UtkuEfeGursoy/YMH219-GursoyKuyumculuk/tree/main/setup) klasöründen veya [**Release `v1.0.0`**](https://github.com/UtkuEfeGursoy/YMH219-GursoyKuyumculuk/releases/tag/v1.0.0) sayfasından `GursoyKuyumculuk_Setup.exe` (+ `.dll` & `.runtimeconfig.json`) ya da `GursoyKuyumculuk_Setup_v1.0.0.zip` paketini indirin.
2. **`GursoyKuyumculuk_Setup.exe`** dosyasına çift tıklayın; ilk açılışta SQLite veritabanı ve örnek veriler otomatik oluşur.

### Seçenek 2 — Kaynak Koddan Derleme
```powershell
git clone https://github.com/UtkuEfeGursoy/YMH219-GursoyKuyumculuk.git
cd YMH219-GursoyKuyumculuk
dotnet test tests/KuyumcuAI.Tests/KuyumcuAI.Tests.csproj   # 91/91 PASS
dotnet run --project src/KuyumcuAI.Desktop/KuyumcuAI.Desktop.csproj
```

> **Demo Giriş PIN'leri** *(yalnızca `#if DEBUG` derlemesinde hızlı giriş butonları görünür)*:  
> Yönetici: **`1234`** · Kasiyer: **`0000`**

---

## Kullanılan Teknoloji Yığını

| Katman | Teknoloji |
| :--- | :--- |
| Platform & Dil | Visual Studio 2026 · C# 14 · `.NET 10.0` (`net10.0-windows10.0.19041.0`) |
| Arayüz & Rapor | DevExpress WinForms `26.1.6` (`GridControl`, `ChartControl`, `XtraReport`, `AIChatControl`) |
| Veritabanı | `SQLite` + `Entity Framework Core 10` (11 ilişkili tablo, `DeleteBehavior.Restrict`) |
| Yapay Zeka & Ses | `LLamaSharp 1.1.2` (CPU) · `Whisper.net 1.9.6` · `NAudio 2.2.1` · `Piper VITS FP32` |
| Görsel Motor & Test | Çift tamponlu C# GDI+ (`DeviceDpi` ölçekli) · `xUnit 2.9` (**91 / 91 PASS**) |

---

## Dürüst Kapsam Notu & Akademik Dürüstlük

Güven şeffaflıktan gelir — bu bir dönem projesi olduğu için kapsam dışındaki başlıkları açıkça belirtiyoruz:
- Belgeler yasal **Bilgi Fişi** niteliğindedir; gerçek GİB e-Fatura/mali mühür ve fiziksel RS-232 terazi entegrasyonu kapsam dışıdır.
- DevExpress `26.1.6` bileşenleri 30 günlük deneme lisansı kapsamında kullanılmıştır (derlemede **0 hata**, yalnızca `DX1000` lisans bildirimi bulunur).
- Büyük `.onnx` / `.gguf` yapay zeka modelleri ve çalışma zamanı `.db` dosyaları repo hijyeni için `.gitignore` ile hariç tutulmuştur.
- **Akademik Dürüstlük Beyanı:** Yapay zeka hem ürün içi özellik (OpenNİSA) hem de geliştirme/inceleme/dokümantasyon sürecinde yardımcı araç olarak kullanılmıştır; tüm mimari kararlar, testler ve canlı duman testleri doğrulanarak teslim edilmiştir.

---

<div align="center">

**Beğendiyseniz yıldız bırakabilirsiniz** · Sorular ve detaylı dokümantasyon için: [**YMH219 Proje Raporu (`.docx`)**](docs/YMH219_NTP_Proje_Raporu_Gursoy_Kuyumculuk.docx)

</div>
