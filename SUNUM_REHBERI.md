# Gürsoy Kuyumculuk — Sunum ve Canlı Demo Rehberi

Bu proje **%100 yerel çalışan saf C# (.NET 10.0 + DevExpress WinForms 26.1.6)** masaüstü (`.exe`) kuyumculuk yönetim ve satış sistemidir.

## 1. Sunum Akışı Önerisi (5–7 Dakika)
1. **Giriş ve Güvenlik (`SessionContext`):** Debug modda hızlı demo giriş butonları ile **Yönetici (`1234`)** olarak giriş yapın (Kasiyer: `0000`, %5 iskonto sınırı, 5 denemede 30 sn kalıcı kilit).
2. **Altın Satış & Hurda Takas (`GoldPosView`):**
   - Sol paneldeki animasyonlu C# GDI+ vitrinden (`GoldShowcaseControl`) **22 Ayar Adana Burma** seçip sepete ekleyin.
   - Barkod ile ürün ekleyin (`KYM-22B-020`), **Hurda Takas** satırı ekleyip **Net Has Farkı** ve **Tahmini Kâr** hesabını gösterin.
   - **Müşteri Ekranı** butonuna basarak ikinci vitrin ekranında (`CustomerDisplayForm`) canlı kur ve sepet senkronizasyonunu gösterin.
   - **Sepet Beklet** ile çoklu isimli bekletilen sepetleri (`held_carts.json`) ve **Parçalı Ödeme** (`Nakit + POS + Havale + Cari`, `N2 AwayFromZero`) ekranını gösterin.
3. **Stok, Cari ve Emanet/Tamir:**
   - `InventoryView`: kritik stok uyarısı, pasif ürün filtresi ve PIN onaylı `-1` / `Stok Düzelt`.
   - `AccountsView`: `TL ↔ Has` (`N4`) dönüştürücü, yürüyen bakiye ve `Ters Kayıt`.
   - `CustodialOrdersView`: 4 aşamalı iş akışı, soft-cancel ve QR kodlu PDF teslim fişi.
4. **Raporlar ve PDF Çıktıları (`ReportsView`):**
   - 5 XtraReport çıktısından örnekleri açın (`docs/ornek_raporlar/` altında da hazır).
   - **Güvenli Fiş İptali (`IPT-*`)**: parçalı cari payı dahil tüm `AccountMovement` kayıtlarının otomatik terslendiğini vurgulayın.
5. **OpenNİSA Yapay Zeka & Sesli Asistan (`AiStudioView`):**
   - `"Bugünkü ciro ve kâr nedir?"`, `"20 gr 22 ayar burma ekle"`, `"Son satırı sil"` (onay kapılı) veya **Hey Nisa** sesli komutunu canlı gösterin.
6. **OOP & Test Kanıtı:**
   - `BaseEntity`, `GursoyReportBase`, `ILiveRateService`, `IGoldPricingService`, `IAtelierView` yapılarını ve `dotnet test` (**91/91 PASS**) çıktısını gösterin.

## 2. Çalıştırma & Paketleme
```powershell
dotnet run --project src/KuyumcuAI.Desktop/KuyumcuAI.Desktop.csproj
dotnet test tests/KuyumcuAI.Tests/KuyumcuAI.Tests.csproj
```
Kurulum dosyası: **`setup/GursoyKuyumculuk_Setup.exe`**
