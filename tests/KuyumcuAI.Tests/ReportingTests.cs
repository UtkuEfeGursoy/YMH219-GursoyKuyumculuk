using DevExpress.XtraReports.UI;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Domain.Services;
using KuyumcuAI.Core.Infrastructure.Reporting;
using Xunit;

namespace KuyumcuAI.Tests;

public class ReportingTests
{
    private static IEnumerable<XRControl> FlattenControls(IEnumerable<XRControl> controls)
    {
        foreach (var ctrl in controls)
        {
            yield return ctrl;
            foreach (var child in FlattenControls(ctrl.Controls.Cast<XRControl>()))
                yield return child;
        }
    }

    private static List<string> GetAllLabelTexts(XtraReport report)
    {
        var all = new List<string>();
        foreach (Band band in report.Bands)
        {
            foreach (var lbl in FlattenControls(band.Controls.Cast<XRControl>()).OfType<XRLabel>())
            {
                if (!string.IsNullOrEmpty(lbl.Text))
                    all.Add(lbl.Text);
            }
        }
        return all;
    }

    [Fact]
    public void AccountStatementReport_WithMovements_CreatesDocument()
    {
        var account = new Account
        {
            Id = 1,
            Name = "Ahmet Yılmaz",
            Type = AccountType.Musteri,
            Phone = "0532 000 00 00",
            HasBalance = 10.5m,
            TlBalance = 2500m,
            UsdBalance = -100m,
            Notes = "VIP müşteri"
        };
        var movements = new List<AccountMovement>
        {
            new()
            {
                Id = 1,
                AccountId = 1,
                Date = DateTime.Now.AddDays(-2),
                Description = "TL->Has Bağlama",
                HasDelta = 10.5m,
                TlDelta = 0m,
                UsdDelta = 0m
            },
            new()
            {
                Id = 2,
                AccountId = 1,
                Date = DateTime.Now,
                Description = "Nakit tahsilat",
                HasDelta = 0m,
                TlDelta = 2500m,
                UsdDelta = -100m
            }
        };

        using var report = new AccountStatementReport(account, movements);
        report.CreateDocument();

        Assert.True(report.Pages.Count >= 1);
        var texts = GetAllLabelTexts(report);
        Assert.Contains(texts, t => t.Contains("CARİ HESAP EKSTRESİ"));
        Assert.Contains(texts, t => t.Contains("Ahmet Yılmaz"));
    }

    [Fact]
    public void AccountStatementReport_EmptyMovements_CreatesDocumentWithEmptyMessage()
    {
        var account = new Account
        {
            Id = 2,
            Name = "Yeni Toptancı",
            Type = AccountType.Toptanci
        };

        using var report = new AccountStatementReport(account, new List<AccountMovement>());
        report.CreateDocument();

        Assert.True(report.Pages.Count >= 1);
        var texts = GetAllLabelTexts(report);
        Assert.Contains(texts, t => t.Contains("Kayıtlı cari hareket bulunmamaktadır."));
    }

    [Fact]
    public void CustodialTicketReport_CreatesDocumentWithQrAndFields()
    {
        var order = new CustodialOrder
        {
            Id = 7,
            OrderNo = "EMN-2026-007",
            OrderKind = "Tamir / Ölçü",
            CustomerName = "Ayşe Demir",
            Phone = "0555 111 22 33",
            Karat = PurityKarat.Ayar22,
            Gram = 14.25m,
            DepositTl = 3500m,
            DepositHas = 1.00m,
            DueDate = DateTime.Today.AddDays(5),
            Status = CustodialStatus.Atolyede,
            Description = "Yüzük küçültme ve cila işlemi yapılacak."
        };

        using var report = new CustodialTicketReport(order);
        report.CreateDocument();

        Assert.True(report.Pages.Count >= 1);
        var texts = GetAllLabelTexts(report);
        Assert.Contains(texts, t => t.Contains("EMN-2026-007"));
        Assert.Contains(texts, t => t.Contains("Ayşe Demir"));
        var hasQr = report.Bands.Cast<Band>()
            .SelectMany(b => FlattenControls(b.Controls.Cast<XRControl>()))
            .OfType<XRBarCode>()
            .Any();
        Assert.True(hasQr);
    }

    [Fact]
    public void TradeInReceiptReport_WithTradeIn_RendersGiderPusulasiAndCreatesDocument()
    {
        var tx = new SaleTransaction
        {
            ReceiptNo = "FIS-2026-9001",
            CreatedAt = DateTime.Now,
            CustomerName = "Mehmet Kaya",
            PaymentMethod = "Nakit TL",
            HasSellRateUsed = 3500m,
            HasBuyRateUsed = 3450m,
            TotalSaleHas = 18.68m,
            TotalTradeInHas = 10.76m,
            NetHasDiff = 7.92m,
            TotalTl = 28246m,
            TotalUsd = 730m,
            SaleLines = new List<SaleLine>
            {
                new()
                {
                    ProductName = "22 Ayar Adana Burma",
                    Gram = 20m,
                    Milyem = 0.916m,
                    Quantity = 1,
                    TotalHasWithWorkmanship = 18.68m,
                    LineTotalTl = 65380m
                }
            },
            TradeInLines = new List<TradeInLine>
            {
                new()
                {
                    Description = "14 Ayar Hurda",
                    Gram = 18.4m,
                    Milyem = 0.585m,
                    ScrapDeductionMilyem = 0m,
                    EffectiveHasGram = 10.764m,
                    LineTotalTl = 37135.8m
                }
            }
        };

        using var report = new TradeInReceiptReport(tx);
        report.CreateDocument();

        Assert.True(report.Pages.Count >= 1);
        var texts = GetAllLabelTexts(report);
        Assert.Contains(texts, t => t.Contains("GİDER PUSULASI"));
        Assert.Contains(texts, t => t.Contains("T.C. Kimlik No"));
    }

    [Fact]
    public void EndOfDayHasReport_EmptyTransactions_CreatesDocumentWithEmptyMessage()
    {
        var analyzer = new HedgeAnalyzer();
        var emptyTxs = new List<SaleTransaction>();
        var hedge = analyzer.Analyze(emptyTxs, 3500m, DateTime.Today);

        using var report = new EndOfDayHasReport(emptyTxs, hedge, 3500m);
        report.CreateDocument();

        Assert.True(report.Pages.Count >= 1);
        var texts = GetAllLabelTexts(report);
        Assert.Contains(texts, t => t.Contains("Kayıtlı işlem bulunmamaktadır."));
        Assert.Contains(report.Bands.Cast<Band>(), b => b is PageFooterBand);
    }

    [Fact]
    public void GoldCertificateReport_QrUsesInvariantCultureAndValidHmacSignature()
    {
        var prevCulture = System.Globalization.CultureInfo.CurrentCulture;
        var prevUiCulture = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            var tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
            System.Globalization.CultureInfo.CurrentCulture = tr;
            System.Globalization.CultureInfo.CurrentUICulture = tr;

            var product = new Product
            {
                Barcode = "KYM-22B-020",
                Name = "Adana Burma Bilezik 20 gr",
                Category = GoldCategory.BurmaBilezik,
                Karat = PurityKarat.Ayar22,
                Milyem = 0.916m,
                Gram = 20.50m
            };

            using var report = new GoldCertificateReport(product, "Test Müşteri");
            report.CreateDocument();

            var qr = report.Bands.Cast<Band>()
                .SelectMany(b => FlattenControls(b.Controls.Cast<XRControl>()))
                .OfType<XRBarCode>()
                .Single();

            Assert.Contains("|0.916|", qr.Text);
            Assert.Contains("|20.50g|", qr.Text);
            Assert.Contains("|SIG:", qr.Text);

            var idx = qr.Text.LastIndexOf("|SIG:", StringComparison.Ordinal);
            Assert.True(idx > 0);
            var basePayload = qr.Text[..idx];
            var actualSig = qr.Text[(idx + "|SIG:".Length)..];
            Assert.Equal(12, actualSig.Length);
            Assert.Equal(GoldCertificateReport.ComputeQrSignature(basePayload), actualSig);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = prevCulture;
            System.Globalization.CultureInfo.CurrentUICulture = prevUiCulture;
        }
    }

    [Fact]
    public void AccountStatementReport_IncludesRunningUsdBalanceColumnAndPageFooter()
    {
        var account = new Account
        {
            Id = 10,
            Name = "USD Test Cari",
            Type = AccountType.Toptanci,
            HasBalance = 0m,
            TlBalance = 0m,
            UsdBalance = 350m
        };
        var movements = new List<AccountMovement>
        {
            new() { Id = 1, AccountId = 10, Date = DateTime.Now.AddDays(-2), Description = "İlk USD tahsilat", UsdDelta = 500m },
            new() { Id = 2, AccountId = 10, Date = DateTime.Now.AddDays(-1), Description = "USD ödeme", UsdDelta = -150m }
        };

        using var report = new AccountStatementReport(account, movements);
        report.CreateDocument();

        var texts = GetAllLabelTexts(report);
        Assert.Contains(texts, t => t == "Bakiye USD");
        Assert.Contains(texts, t => t.Contains("+500"));
        Assert.Contains(texts, t => t.Contains("+350"));
        Assert.Contains(report.Bands.Cast<Band>(), b => b is PageFooterBand);
    }

    [Fact]
    public void CustodialTicketReport_CancelledOrder_UsesInvariantQrHidesActorNameAndShowsBadge()
    {
        var prevCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
            var order = new CustodialOrder
            {
                Id = 99,
                OrderNo = "EMN-2026-099",
                OrderKind = "Tamir / Ölçü",
                CustomerName = "Ali Veli",
                Karat = PurityKarat.Ayar22,
                Gram = 12.75m,
                DueDate = new DateTime(2026, 12, 31),
                Status = CustodialStatus.TeslimAlindi,
                Description = "Kelepçe tamiri\n[İPTAL: 2026-12-28 14:30 | Mağaza Müdürü | Müşteri vazgeçti]"
            };

            using var report = new CustodialTicketReport(order);
            report.CreateDocument();

            var texts = GetAllLabelTexts(report);
            Assert.Contains(texts, t => t == "İPTAL EDİLDİ");
            Assert.Contains(texts, t => t.Contains("2026-12-28 14:30") && t.Contains("Müşteri vazgeçti"));
            Assert.DoesNotContain(texts, t => t.Contains("Mağaza Müdürü"));

            var qr = report.Bands.Cast<Band>()
                .SelectMany(b => FlattenControls(b.Controls.Cast<XRControl>()))
                .OfType<XRBarCode>()
                .Single();
            Assert.Contains("|12.75g|", qr.Text);
            Assert.Contains("|20261231", qr.Text);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = prevCulture;
        }
    }

    [Fact]
    public void TradeInReceiptReport_WithTradeIn_HasSubtotalsKvkkSingleSignatureBlockAndFooter()
    {
        var tx = new SaleTransaction
        {
            ReceiptNo = "FIS-2026-9002",
            CreatedAt = DateTime.Now,
            CustomerName = "Zeynep Ak",
            PaymentMethod = "Nakit TL",
            HasSellRateUsed = 3500m,
            HasBuyRateUsed = 3450m,
            TotalSaleHas = 18.68m,
            TotalTradeInHas = 10.76m,
            NetHasDiff = 7.92m,
            TotalTl = 28246m,
            TotalUsd = 730m,
            SaleLines = new List<SaleLine>
            {
                new() { ProductName = "22 Ayar Adana Burma", Gram = 20m, Milyem = 0.916m, Quantity = 1, TotalHasWithWorkmanship = 18.68m, LineTotalTl = 65380m }
            },
            TradeInLines = new List<TradeInLine>
            {
                new() { Description = "14 Ayar Hurda", Gram = 18.4m, Milyem = 0.585m, EffectiveHasGram = 10.764m, LineTotalTl = 37135.8m }
            }
        };

        using var report = new TradeInReceiptReport(tx);
        report.CreateDocument();

        var texts = GetAllLabelTexts(report);
        Assert.Contains(texts, t => t.Contains("Satış Ara Toplamı"));
        Assert.Contains(texts, t => t.Contains("Hurda / Takas Ara Toplamı"));
        Assert.Contains(texts, t => t.Contains("KVKK Md.10"));
        Assert.Contains(texts, t => t.Contains("GİDER PUSULASI"));
        Assert.Contains(texts, t => t.Contains("T.C. Kimlik No"));
        Assert.DoesNotContain(texts, t => t == "Müşteri İmza");
        Assert.Single(texts, t => t == "Yetkili Kaşe & İmza");
        Assert.Contains(report.Bands.Cast<Band>(), b => b is PageFooterBand);
    }

    [Fact]
    public void AccountStatementReport_FormatsHasBalancesWithFourDecimals()
    {
        var account = new Account
        {
            Id = 20,
            Name = "Hassas Has Test Cari",
            Type = AccountType.Musteri,
            HasBalance = 12.3456m,
            TlBalance = 0m,
            UsdBalance = 0m
        };
        var movements = new List<AccountMovement>
        {
            new()
            {
                Id = 1,
                AccountId = 20,
                Date = DateTime.Now,
                Description = "N4 hassasiyet kontrolü",
                HasDelta = 12.3456m
            }
        };

        using var report = new AccountStatementReport(account, movements);
        report.CreateDocument();

        var texts = GetAllLabelTexts(report);
        Assert.Contains(texts, t => t.Contains("12") && t.Contains("3456"));
        Assert.Contains(texts, t => t.EndsWith("3456 gr"));
    }

    [Fact]
    public void TradeInReceiptReport_IncludesKvkkDataControllerRetentionAndArticle11Rights()
    {
        var tx = new SaleTransaction
        {
            ReceiptNo = "FIS-2026-9003",
            CreatedAt = DateTime.Now,
            CustomerName = "Elif Yıldız",
            PaymentMethod = "Nakit TL",
            HasSellRateUsed = 3500m,
            HasBuyRateUsed = 3450m,
            TotalTl = 10000m,
            TotalUsd = 260m,
            SaleLines = new List<SaleLine>
            {
                new() { ProductName = "Çeyrek Altın", Gram = 1.75m, Milyem = 0.916m, Quantity = 1, TotalHasWithWorkmanship = 1.603m, LineTotalTl = 10000m }
            }
        };

        using var report = new TradeInReceiptReport(tx);
        report.CreateDocument();

        var texts = GetAllLabelTexts(report);
        var kvkkLabel = Assert.Single(texts, t => t.Contains("KVKK Md.10"));
        Assert.Contains("veri sorumlusu", kvkkLabel, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Gürsoy Kuyumculuk", kvkkLabel);
        Assert.Contains("yasal saklama süresi", kvkkLabel, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("KVKK Md.11", kvkkLabel);
    }
}
