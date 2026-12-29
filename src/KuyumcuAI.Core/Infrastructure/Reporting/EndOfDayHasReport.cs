using System.Drawing;
using DevExpress.Drawing;
using DevExpress.Drawing.Printing;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Services;

namespace KuyumcuAI.Core.Infrastructure.Reporting;

public class EndOfDayHasReport : GursoyReportBase
{
    public override string ReportDocumentTitle => "Gün Sonu Has Altın ve Kasa Mutabakat Raporu";

    public EndOfDayHasReport(List<SaleTransaction> transactions, HedgeStatusReport hedge, decimal hasSellRate)
    {
        InitializeStandardPage(40, 40, 40, 40);

        var now = DateTime.Now;
        var gold = Color.FromArgb(166, 124, 24);
        var dark = Color.FromArgb(24, 21, 18);
        var muted = Color.FromArgb(110, 102, 92);

        var header = new ReportHeaderBand { HeightF = 100 };
        header.Controls.AddRange(new XRControl[]
        {
            new XRLabel
            {
                Text = "GÜN SONU HAS ALTIN & KASA MUTABAKAT RAPORU",
                Font = ReportFonts.SegoeBold16,
                ForeColor = gold,
                BoundsF = new RectangleF(0, 0, 720, 32)
            },
            new XRLabel
            {
                Text = $"Rapor Tarihi: {now:dd.MM.yyyy HH:mm}  |  Anlık Has Satış Kuru: {hasSellRate:N2} ₺",
                Font = ReportFonts.SegoeRegular10,
                ForeColor = dark,
                BoundsF = new RectangleF(0, 36, 720, 24)
            },
            new XRLine { ForeColor = gold, LineWidth = 2, BoundsF = new RectangleF(0, 70, 720, 4) }
        });

        var detail = new DetailBand();
        var todayTx = transactions.Where(t => t.CreatedAt.Date == now.Date).ToList();
        var cashDrawerTl = todayTx.Where(t => !string.Equals(t.PaymentMethod, "Cari Hesaba Yaz", StringComparison.OrdinalIgnoreCase)).Sum(t => t.TotalTl);
        var nakitTl = todayTx.Where(t => t.PaymentMethod == "Nakit TL").Sum(t => t.TotalTl);
        var posTl = todayTx.Where(t => t.PaymentMethod == "Kredi Kartı POS").Sum(t => t.TotalTl);
        var havaleTl = todayTx.Where(t => t.PaymentMethod == "Havale / EFT").Sum(t => t.TotalTl);
        var usdTl = todayTx.Where(t => t.PaymentMethod == "USD Nakit").Sum(t => t.TotalTl);
        var parcaliTl = todayTx.Where(t => t.PaymentMethod.StartsWith("Parçalı", StringComparison.OrdinalIgnoreCase)).Sum(t => t.TotalTl);
        var cariTl = todayTx.Where(t => t.PaymentMethod == "Cari Hesaba Yaz").Sum(t => t.TotalTl);
        var totalProfitTl = todayTx.Sum(t => t.EstimatedProfitTl);

        var summaryText =
            $"1. HAS ALTIN POZİSYON ÖZETİ (HEDGE)\n" +
            $"   • Bugün Satılan Has: {hedge.SoldHasToday:N3} gr\n" +
            $"   • Bugün Alınan Hurda Has: {hedge.BoughtHasToday:N3} gr\n" +
            $"   • Net Açık Pozisyon: {hedge.NetOpenHasPosition:+0.000;-0.000;0.000} gr ({hedge.RiskLevel})\n" +
            $"   • AI Risk Değerlendirmesi: {hedge.Recommendation}\n\n" +
            $"2. KASA ÖZETİ ({todayTx.Count} İşlem)\n" +
            $"   • Toplam Net Kasa Tahsilatı (Cari Hariç): {cashDrawerTl:N2} ₺\n" +
            $"   • Kırılım: Nakit {nakitTl:N0} ₺  |  POS {posTl:N0} ₺  |  Havale {havaleTl:N0} ₺  |  USD Karşılığı {usdTl:N0} ₺  |  Parçalı {parcaliTl:N0} ₺\n" +
            $"   • Cari / Veresiye (Kasa Dışı): {cariTl:N2} ₺\n" +
            $"   • Tahmini İşçilik + Makas Kârı: {totalProfitTl:N2} ₺";

        int estimatedSummaryLines = ReportFonts.EstimateLines(summaryText, 88);
        float summaryHeight = Math.Max(260f, estimatedSummaryLines * 19f + 22f);

        detail.Controls.Add(new XRLabel
        {
            Text = summaryText,
            Font = ReportFonts.SegoeRegular9_8,
            Multiline = true,
            WordWrap = true,
            CanGrow = true,
            BoundsF = new RectangleF(0, 10, 720, summaryHeight)
        });

        var listSource = todayTx.Count > 0
            ? todayTx.OrderByDescending(t => t.CreatedAt).ToList()
            : transactions.OrderByDescending(t => t.CreatedAt).ToList();

        float y = 10f + summaryHeight + 16f;
        detail.Controls.Add(new XRLabel
        {
            Text = todayTx.Count > 0 ? $"BUGÜNKÜ TÜM İŞLEMLER ({listSource.Count} Kayıt)" : $"TÜM İŞLEMLER LİSTESİ ({listSource.Count} Kayıt)",
            Font = ReportFonts.SegoeBold11,
            ForeColor = gold,
            BoundsF = new RectangleF(0, y, 720, 24)
        });
        y += 28;

        if (listSource.Count == 0)
        {
            detail.Controls.Add(new XRLabel
            {
                Text = "Kayıtlı işlem bulunmamaktadır.",
                Font = ReportFonts.SegoeRegular9_5,
                ForeColor = muted,
                BoundsF = new RectangleF(0, y, 720, 24)
            });
            y += 26;
        }
        else
        {
            foreach (var tx in listSource)
            {
                var lineText = $"{tx.CreatedAt:dd.MM HH:mm} | {tx.ReceiptNo} | {tx.CustomerName} | {tx.PaymentMethod} | Net Has: {tx.NetHasDiff:+0.00;-0.00;0} gr";
                int lineCount = ReportFonts.EstimateLines(lineText, 78);
                float rowH = Math.Max(20f, lineCount * 15f + 5f);

                detail.Controls.Add(new XRLabel
                {
                    Text = lineText,
                    Font = ReportFonts.SegoeRegular8_8,
                    Multiline = true,
                    WordWrap = true,
                    CanGrow = true,
                    BoundsF = new RectangleF(0, y, 550, rowH)
                });
                detail.Controls.Add(new XRLabel
                {
                    Text = $"{tx.TotalTl:N2} ₺",
                    Font = ReportFonts.SegoeBold8_8,
                    TextAlignment = TextAlignment.TopRight,
                    BoundsF = new RectangleF(555, y, 165, rowH)
                });
                y += rowH + 2f;
            }
        }

        detail.HeightF = Math.Max(340f, y + 20f);

        Bands.AddRange(new Band[] { header, detail, ReportFonts.CreatePageFooter(muted) });
    }
}
