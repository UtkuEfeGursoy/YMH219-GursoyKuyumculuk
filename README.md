# Gürsoy Kuyumculuk — Yapay Zeka Destekli Kuyumculuk Yönetim ve Satış Sistemi

**Fırat Üniversitesi · Teknoloji Fakültesi · Yazılım Mühendisliği Bölümü**  
**YMH219 – Nesne Tabanlı Programlama · Dönem Projesi (2026)**

**Gürsoy Kuyumculuk**, kuyumcu mağazaları için **C# (.NET 10.0)**, **DevExpress WinForms 26.1.6**, **Entity Framework Core + SQLite** ve yerel **OpenNİSA** yapay zeka asistanı ile geliştirilmiş, **%100 yerel çalışan** lüks masaüstü (`.exe`) yönetim ve satış sistemidir.

---

## Ekran Görüntüleri ve Mimari

### Altın Satış & Hurda Takas (POS)
![Altın Satış ve Hurda Takas POS Ekranı](docs/screenshots/01_altin_satis_pos.png)

### Yönetim Özeti (Dashboard) & Müşteri Vitrin Ekranı
| Yönetim Özeti & Has Altın Riski | İkinci Ekran Müşteri Vitrini |
| :---: | :---: |
| ![Yönetim Özeti Dashboard](docs/screenshots/02_yonetim_ozeti_dashboard.png) | ![Müşteri Vitrin Ekranı](docs/screenshots/08_musteri_vitrin_ekrani.png) |

### UML Sınıf Diyagramı & Veritabanı ER Şeması
| UML Sınıf ve OOP Mimarisi | SQLite ER Diyagramı (11 Tablo) |
| :---: | :---: |
| ![UML Sınıf Diyagramı](docs/diagrams/03_uml_class.png) | ![Veritabanı ER Diyagramı](docs/diagrams/07_er_diyagrami.png) |

---

## Öne Çıkan Özellikler

- **Hızlı Altın Satış & Hurda Takas (POS):** Barkod okutma, animasyonlu C# GDI+ altın vitrini (`GoldShowcaseControl`), otomatik `Has / Milyem / İşçilik / Fire` hesabı, çoklu isimli kalıcı bekletilen sepetler (`held_carts.json`), `Nakit + POS + Havale/EFT + Cari` kuruşlu (`N2`, `AwayFromZero`) parçalı ödeme ve `F9/F10/F12` kısayolları.
- **Canlı Kur Takibi & İkinci Ekran (Müşteri Vitrini):** Her 5 saniyede bir `finans.truncgil.com/v4/today.json` üzerinden Has Altın, 22 Ayar, 14 Ayar, Sarrafiye, USD ve EUR kurlarını günceller; `%15` devre kesici ve çevrimdışı önbellek korumasıyla `CustomerDisplayForm` ekranını eşzamanlı ve titremesiz yeniler.
- **Stok & Envanter Yönetimi:** Kritik stok uyarısı, pasif ürün filtresi ve kilidi, maliyet/işçilik takibi, yönetici PIN korumalı `-1 Stok` / `Stok Düzelt` / `Sil` işlemleri ve tam denetim izi (`AuditLog`).
- **Cari Hesaplar & Toptancı Muhasebesi:** Has / TL / USD bakiyeli cari takibi, `TL ↔ Has` (`N4`, `AwayFromZero`) çift yönlü kur dönüştürücü, açılış/devir mutabakat fark uyarısı, yürüyen bakiye sütunları ve PIN onaylı ters kayıt (iptal).
- **Emanet & Tamir Atölyesi:** 4 aşamalı iş akışı (`Teslim Alındı → Atölyede → Teslime Hazır → Teslim Edildi`), geri adım/onay mekanizması, şema uyumlu soft-cancel (`[İPTAL: ...]`), gecikme vurgusu ve QR kodlu teslim fişi.
- **5 Profesyonel PDF Rapor (DevExpress XtraReport):**
  1. `TradeInReceiptReport` — Satış ve Hurda Takas Belgesi / Gider Pusulası (Bilgi Fişi, KVKK Md.10/11)
  2. `GoldCertificateReport` — Ayar ve Orijinallik Sertifikası (HMAC-SHA256 `SIG:` QR)
  3. `AccountStatementReport` — Cari Hesap Ekstresi (Açılış/Devir, Yürüyen `Has/TL/USD`, Mutabakat)
  4. `CustodialTicketReport` — Emanet ve Tamir Teslim Fişi (QR + İPTAL Rozeti)
  5. `EndOfDayHasReport` — Gün Sonu Has Altın & Kasa Mutabakat Raporu
- **OpenNİSA Yerel Yapay Zeka & Sesli Asistan:** GPU veya bulut API anahtarı gerektirmeyen yerel mimari (`NisaPromptBuilder`, `NisaLocalLlmEngine`, `AutonomousMemoryService`, `JarvisActionDispatcher`, `NisaMonitorOperative`, `Whisper.net` STT ve `Piper` FP32 nöral Türkçe kadın sesi **Ezgi**).
- **Rol Tabanlı Güvenlik & Denetim İzi:** Rol bazlı ayrı tuzlu `PBKDF2-SHA256` (100.000 iterasyon) + `CryptographicOperations.FixedTimeEquals`, 5 denemede 30 sn kalıcı kilitleme (`auth_lock.json`), UTC zaman damgalı `AuditLogs` ve `app_errors.log`.

---

## Kullanılan Teknolojiler

| Katman | Teknoloji |
|---|---|
| Geliştirme Ortamı | Visual Studio 2026 & C# 14 |
| Çerçeve | .NET 10.0 (`net10.0-windows10.0.19041.0`) |
| Arayüz & Raporlama | DevExpress WinForms 26.1.6 (`GridControl`, `ChartControl`, `XtraReport`, `AIChatControl`) |
| Veritabanı | SQLite + Entity Framework Core 10 (11 ilişkili tablo) |
| Yapay Zeka & Ses | OpenNİSA (`LLamaSharp` CPU GGUF, `Whisper.net` STT, `Piper` VITS Türkçe TTS) |
| Özel Görsel Motor | Çift tamponlu C# GDI+ (`GoldShowcaseControl`, `JarvisOrbControl`) |
| Birim Test | xUnit (**91 test** — Core, Finans, Rapor, Güvenlik, AI & OOP) |

---

## Nesne Tabanlı Programlama (OOP) Yapısı

- **Soyut Sınıflar (`abstract class`):** `BaseEntity` (tüm 11 EF Core varlığının atası) ve `GursoyReportBase : XtraReport` (tüm 5 PDF raporunun atası).
- **Arayüzler (`interface`):** `IAtelierView`, `ILiveRateService`, `IGoldPricingService`, `IChatClient`.
- **Kalıtım & Çok Biçimlilik:** `Product`, `Account`, `CustodialOrder` vb. sınıflarda `override IsValid(...)` ve `override GetEntitySummary()`; 5 raporda `override ReportDocumentTitle`.
- **Kapsülleme & Doğrulama:** `SessionContext`, `LiveRateService`, `BaseEntity.IsValid(...)`, private gate/kilit alanları ve `readonly` koleksiyonlar.
- **Koleksiyonlar & Generics:** `List<T>`, `Dictionary<K,V>`, `ConcurrentDictionary<K,V>`, `LinkedList<T>` (LRU TTS önbelleği), `IDbContextFactory<KuyumcuDbContext>`.
- **Katmanlı Mimari:** `KuyumcuAI.Core` (`Domain`, `Infrastructure`, `OpenNisa`) · `KuyumcuAI.Desktop` (`Forms`, `Views`, `Controls`, `Services`, `Security`, `Theme`) · `KuyumcuAI.Tests`.

---

## Kurulum ve Çalıştırma

### Gereksinimler
- Windows 10/11 (x64)
- .NET 10.0 SDK
- DevExpress 26.1.6 (Visual Studio 2026 Unified Installer veya yerel NuGet akışı)

### Kaynak Koddan Çalıştırma
```powershell
dotnet restore AiDestekliKuyumculukSistemi.sln
dotnet build AiDestekliKuyumculukSistemi.sln
dotnet run --project src/KuyumcuAI.Desktop/KuyumcuAI.Desktop.csproj
```

### Birim Testleri Çalıştırma
```powershell
dotnet test tests/KuyumcuAI.Tests/KuyumcuAI.Tests.csproj
```

### Kurulum Paketi (`.exe`) İndirme ve Oluşturma
Hazır kurulum dosyasını (`GursoyKuyumculuk_Setup.exe` / `GursoyKuyumculuk_Setup_v1.0.0.zip`) doğrudan **GitHub Releases (`v1.0.0`)** sayfasından indirebilirsiniz:  
**https://github.com/UtkuEfeGursoy/YMH219-GursoyKuyumculuk/releases/tag/v1.0.0**

Kaynak koddan yayın paketi oluşturmak için:
```powershell
dotnet publish src/KuyumcuAI.Desktop/KuyumcuAI.Desktop.csproj -c Release -r win-x64 --self-contained false -o setup/payload
```
Sunum akışı, NuGet paket listesi ve hocanın sorabileceği 20 soru-cevap: **[docs/Sunum_ve_Hoca_Soru_Cevap_Rehberi.pdf](docs/Sunum_ve_Hoca_Soru_Cevap_Rehberi.pdf)**

> **Demo Giriş PIN'leri (Yalnızca Debug derlemesinde hızlı giriş butonlarıyla görünür):**  
> Yönetici: `1234` · Kasiyer: `0000`

---

## Klasör Yapısı

```text
AiDestekliKuyumculukSistemi/
├── src/
│   ├── KuyumcuAI.Core/           # Domain, EF Core, LiveRateService, XtraReport, OpenNİSA
│   └── KuyumcuAI.Desktop/        # WinForms/DevExpress UI, GDI+ kontroller, Ses/AI, Security
├── tests/
│   └── KuyumcuAI.Tests/          # xUnit birim testleri (91 test)
├── docs/
│   ├── YMH219_NTP_Proje_Raporu_Gursoy_Kuyumculuk.docx
│   ├── Sunum_ve_Hoca_Soru_Cevap_Rehberi.pdf
│   ├── diagrams/                 # Gantt, 5 UML diyagramı ve ER şeması (PNG)
│   ├── screenshots/              # Tüm ekranların gerçek görüntüleri (PNG)
│   └── ornek_raporlar/           # Üretilmiş 5 örnek PDF rapor çıktısı
├── setup/
│   └── GursoyKuyumculuk.iss      # Inno Setup betiği (hazır .exe → GitHub Releases v1.0.0)
└── README.md
```

---

## Güvenlik ve Akademik Dürüstlük Notu
- Repoya veritabanı dosyası (`*.db`), API anahtarı, `.onnx`/`.gguf` model dosyaları veya çalışma zamanı günlükleri yüklenmez (`.gitignore` ile hariç tutulmuştur).
- Geliştirme ve dokümantasyon sürecinde yapay zeka destekli kodlama araçlarından yararlanılmıştır; tüm mimari tasarım, test, doğrulama ve raporlama ayrıntıları yazılı raporda belirtilmiştir.
