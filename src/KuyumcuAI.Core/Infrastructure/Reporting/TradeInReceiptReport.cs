using System.Drawing;
using DevExpress.Drawing;
using DevExpress.Drawing.Printing;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;
using KuyumcuAI.Core.Domain.Entities;

namespace KuyumcuAI.Core.Infrastructure.Reporting;

public class TradeInReceiptReport : GursoyReportBase
{
    public override string ReportDocumentTitle => "Satış ve Hurda Takas Belgesi";

    public TradeInReceiptReport(SaleTransaction tx)
    {
        InitializeStandardPage(40, 40, 40, 40);

        var goldBrush = Color.FromArgb(166, 124, 24);
        var darkBrush = Color.FromArgb(24, 21, 18);
        var mutedBrush = Color.FromArgb(110, 102, 92);
        var dangerBrush = Color.FromArgb(180, 50, 40);
        var greenBrush = Color.FromArgb(40, 130, 80);

        var isReversal = !string.IsNullOrEmpty(tx.ReceiptNo) &&
                         tx.ReceiptNo.StartsWith("IPT-", StringComparison.OrdinalIgnoreCase);

        var headerBand = new ReportHeaderBand { HeightF = 128 };
        headerBand.Controls.AddRange(new XRControl[]
        {
            new XRLabel
            {
                Text = "GÜRSOY KUYUMCULUK",
                Font = ReportFonts.SegoeBold18,
                ForeColor = goldBrush,
                BoundsF = new RectangleF(0, 0, 425, 32)
            },
            new XRLabel
            {
                Text = isReversal
                    ? "SATIŞ VE HURDA TAKAS BELGESİ — İPTAL / TERS KAYIT"
                    : "SATIŞ VE HURDA TAKAS BELGESİ",
                Font = ReportFonts.SegoeBold10_2,
                ForeColor = isReversal ? dangerBrush : darkBrush,
                Multiline = true,
                WordWrap = true,
                CanGrow = true,
                BoundsF = new RectangleF(0, 34, 425, 36)
            },
            new XRLabel
            {
                Text = ReportFonts.StoreMetaLine,
                Font = ReportFonts.SegoeRegular7_4,
                ForeColor = mutedBrush,
                Multiline = true,
                WordWrap = true,
                BoundsF = new RectangleF(0, 74, 425, 28)
            },
            new XRLabel
            {
                Text = $"Fiş No: {tx.ReceiptNo}\nTarih: {tx.CreatedAt:dd.MM.yyyy HH:mm}\nMüşteri: {tx.CustomerName}\nÖdeme: {tx.PaymentMethod}",
                Font = ReportFonts.SegoeRegular9_5,
                ForeColor = darkBrush,
                TextAlignment = TextAlignment.TopRight,
                Multiline = true,
                WordWrap = true,
                CanGrow = true,
                BoundsF = new RectangleF(430, 0, 290, 92)
            },
            new XRLine
            {
                ForeColor = goldBrush,
                LineWidth = 2,
                BoundsF = new RectangleF(0, 108, 720, 4)
            }
        });

        var detailBand = new DetailBand { HeightF = 360 };
        float y = 10;

        detailBand.Controls.Add(new XRLabel
        {
            Text = "SATILAN ÜRÜNLER",
            Font = ReportFonts.SegoeBold10,
            ForeColor = goldBrush,
            BoundsF = new RectangleF(0, y, 720, 22)
        });
        y += 26;

        if (tx.SaleLines.Count == 0)
        {
            detailBand.Controls.Add(new XRLabel
            {
                Text = "Bu işlemde yeni ürün satışı bulunmamaktadır (Sadece Hurda Alım).",
                Font = ReportFonts.SegoeRegular9,
                ForeColor = mutedBrush,
                BoundsF = new RectangleF(0, y, 720, 20)
            });
            y += 26;
        }
        else
        {
            foreach (var s in tx.SaleLines)
            {
                var lineText = $"• {s.Quantity}× {s.ProductName} | {s.Gram:N2} gr · Milyem {s.Milyem:0.###} | Has+İşçilik: {s.TotalHasWithWorkmanship:N3} gr";
                var estLines = ReportFonts.EstimateLines(lineText, 72);
                var rowH = Math.Max(22f, estLines * 16f + 6f);

                detailBand.Controls.Add(new XRLabel
                {
                    Text = lineText,
                    Font = ReportFonts.SegoeRegular9_5,
                    Multiline = true,
                    WordWrap = true,
                    CanGrow = true,
                    BoundsF = new RectangleF(6, y, 540, rowH)
                });
                detailBand.Controls.Add(new XRLabel
                {
                    Text = $"{s.LineTotalTl:N2} ₺",
                    Font = ReportFonts.SegoeBold9_5,
                    TextAlignment = TextAlignment.TopRight,
                    BoundsF = new RectangleF(550, y, 170, rowH)
                });
                y += rowH + 2f;
            }

            var saleSubtotal = tx.SaleLines.Sum(s => s.LineTotalTl);
            detailBand.Controls.Add(new XRLine { ForeColor = Color.FromArgb(224, 216, 200), BoundsF = new RectangleF(360, y + 1, 360, 2) });
            y += 4;
            detailBand.Controls.Add(new XRLabel
            {
                Text = "Satış Ara Toplamı",
                Font = ReportFonts.SegoeBold9_2,
                ForeColor = mutedBrush,
                TextAlignment = TextAlignment.MiddleRight,
                BoundsF = new RectangleF(360, y, 184, 20)
            });
            detailBand.Controls.Add(new XRLabel
            {
                Text = $"{saleSubtotal:N2} ₺",
                Font = ReportFonts.SegoeBold9_5,
                ForeColor = darkBrush,
                TextAlignment = TextAlignment.MiddleRight,
                BoundsF = new RectangleF(550, y, 170, 20)
            });
            y += 24;
        }

        y += 12;
        detailBand.Controls.Add(new XRLabel
        {
            Text = "MÜŞTERİ HURDA / TAKAS KALEMLERİ",
            Font = ReportFonts.SegoeBold10,
            ForeColor = goldBrush,
            BoundsF = new RectangleF(0, y, 720, 22)
        });
        y += 26;

        if (tx.TradeInLines.Count == 0)
        {
            detailBand.Controls.Add(new XRLabel
            {
                Text = "Hurda / eski altın girişi bulunmamaktadır.",
                Font = ReportFonts.SegoeRegular9,
                ForeColor = mutedBrush,
                BoundsF = new RectangleF(0, y, 720, 20)
            });
            y += 26;
        }
        else
        {
            foreach (var t in tx.TradeInLines)
            {
                var firePart = t.ScrapDeductionMilyem > 0m ? $" · Fire: {t.ScrapDeductionMilyem:0.###}" : string.Empty;
                var lineText = $"• {t.Description} | {t.Gram:N2} gr · Milyem {t.Milyem:0.###}{firePart} | Net Has: {t.EffectiveHasGram:N3} gr";
                var estLines = ReportFonts.EstimateLines(lineText, 72);
                var rowH = Math.Max(22f, estLines * 16f + 6f);

                detailBand.Controls.Add(new XRLabel
                {
                    Text = lineText,
                    Font = ReportFonts.SegoeRegular9_5,
                    Multiline = true,
                    WordWrap = true,
                    CanGrow = true,
                    BoundsF = new RectangleF(6, y, 540, rowH)
                });
                var tradeInDisplayTl = -t.LineTotalTl;
                detailBand.Controls.Add(new XRLabel
                {
                    Text = $"{tradeInDisplayTl:+#,##0.00;-#,##0.00;0.00} ₺",
                    Font = ReportFonts.SegoeBold9_5,
                    ForeColor = tradeInDisplayTl < 0m ? dangerBrush : greenBrush,
                    TextAlignment = TextAlignment.TopRight,
                    BoundsF = new RectangleF(550, y, 170, rowH)
                });
                y += rowH + 2f;
            }

            var tradeInSubtotal = -tx.TradeInLines.Sum(t => t.LineTotalTl);
            detailBand.Controls.Add(new XRLine { ForeColor = Color.FromArgb(224, 216, 200), BoundsF = new RectangleF(360, y + 1, 360, 2) });
            y += 4;
            detailBand.Controls.Add(new XRLabel
            {
                Text = "Hurda / Takas Ara Toplamı",
                Font = ReportFonts.SegoeBold9_2,
                ForeColor = mutedBrush,
                TextAlignment = TextAlignment.MiddleRight,
                BoundsF = new RectangleF(360, y, 184, 20)
            });
            detailBand.Controls.Add(new XRLabel
            {
                Text = $"{tradeInSubtotal:+#,##0.00;-#,##0.00;0.00} ₺",
                Font = ReportFonts.SegoeBold9_5,
                ForeColor = tradeInSubtotal < 0m ? dangerBrush : greenBrush,
                TextAlignment = TextAlignment.MiddleRight,
                BoundsF = new RectangleF(550, y, 170, 20)
            });
            y += 24;
        }

        y += 16;
        detailBand.Controls.Add(new XRLine { ForeColor = Color.LightGray, BoundsF = new RectangleF(0, y, 720, 2) });
        y += 12;

        detailBand.Controls.Add(new XRLabel
        {
            Text = $"Has Satış Kuru: {tx.HasSellRateUsed:N2} ₺  |  Has Alış Kuru: {tx.HasBuyRateUsed:N2} ₺\n" +
                   $"Toplam Satış Has: {tx.TotalSaleHas:N3} gr  |  Hurda Has: {tx.TotalTradeInHas:N3} gr  |  Net Has Farkı: {tx.NetHasDiff:+0.000;-0.000;0.000} gr",
            Font = ReportFonts.SegoeRegular9_5,
            Multiline = true,
            WordWrap = true,
            CanGrow = true,
            BoundsF = new RectangleF(0, y, 470, 48)
        });

        var isRefundToCustomer = !isReversal && tx.TotalTl < 0m;
        var amountTitle = isReversal
            ? "İPTAL / TERS KAYIT"
            : isRefundToCustomer
                ? "MÜŞTERİYE ÖDENECEK TUTAR"
                : "NET ÖDENECEK TUTAR";
        var amountColor = isReversal ? dangerBrush : isRefundToCustomer ? greenBrush : goldBrush;
        var amountTlText = isReversal
            ? $"{tx.TotalTl:+#,##0.00;-#,##0.00;0.00} ₺"
            : $"{Math.Abs(tx.TotalTl):N2} ₺";
        var amountUsdText = isReversal
            ? $"({tx.TotalUsd:+#,##0.00;-#,##0.00;0.00} USD)"
            : $"(${Math.Abs(tx.TotalUsd):N2} USD)";
        detailBand.Controls.Add(new XRLabel
        {
            Text = $"{amountTitle}\n{amountTlText}\n{amountUsdText}",
            Font = ReportFonts.SegoeBold13,
            ForeColor = amountColor,
            Multiline = true,
            TextAlignment = TextAlignment.TopRight,
            BoundsF = new RectangleF(475, y - 4, 245, 70)
        });

        y += 72f;
        if (!string.IsNullOrWhiteSpace(tx.Notes) &&
            (tx.Notes.Contains("İskonto", StringComparison.OrdinalIgnoreCase) || tx.Notes.Contains("İPTAL", StringComparison.OrdinalIgnoreCase)))
        {
            var noteText = $"Not / İşlem Bilgisi: {tx.Notes}";
            var noteH = Math.Max(22f, ReportFonts.EstimateLines(noteText, 92) * 15f + 6f);
            detailBand.Controls.Add(new XRLabel
            {
                Text = noteText,
                Font = ReportFonts.SegoeBold9,
                ForeColor = mutedBrush,
                Multiline = true,
                WordWrap = true,
                CanGrow = true,
                BoundsF = new RectangleF(0, y, 720, noteH)
            });
            y += noteH + 6f;
        }

        bool hasTradeIn = tx.TradeInLines.Count > 0;
        if (hasTradeIn)
        {
            y += 10f;
            var expensePanel = new XRPanel
            {
                Borders = BorderSide.All,
                BorderColor = goldBrush,
                BorderWidth = 1.5f,
                BackColor = Color.FromArgb(253, 250, 243),
                CanGrow = true,
                BoundsF = new RectangleF(0, y, 720, 148)
            };

            expensePanel.Controls.AddRange(new XRControl[]
            {
                new XRLabel
                {
                    Text = "GİDER PUSULASI (Bilgi Fişi) / HURDA TESLİM BEYANI",
                    Font = ReportFonts.SegoeBold9_8,
                    ForeColor = goldBrush,
                    BoundsF = new RectangleF(14, 10, 692, 20)
                },
                new XRLabel
                {
                    Text = "Yukarıda dökümü yer alan hurda / eski altın kıymetlerinin şahsıma ait olduğunu, herhangi bir yasal kısıtlama bulunmadığını ve belirtilen tutar veya takas karşılığında Gürsoy Kuyumculuk'a teslim ettiğimi beyan ederim.",
                    Font = ReportFonts.SegoeRegular8_5,
                    ForeColor = darkBrush,
                    Multiline = true,
                    WordWrap = true,
                    CanGrow = true,
                    BoundsF = new RectangleF(14, 32, 692, 34)
                },
                new XRLabel
                {
                    Text = $"Teslim Eden Ad Soyad: {tx.CustomerName}\nT.C. Kimlik No: _________________________\nTelefon / Adres: _________________________",
                    Font = ReportFonts.SegoeRegular8_8,
                    ForeColor = darkBrush,
                    Multiline = true,
                    WordWrap = true,
                    CanGrow = true,
                    BoundsF = new RectangleF(14, 72, 370, 64)
                },
                new XRLine
                {
                    ForeColor = Color.FromArgb(180, 170, 150),
                    BoundsF = new RectangleF(402, 110, 140, 2)
                },
                new XRLabel
                {
                    Text = "Teslim Eden İmza",
                    Font = ReportFonts.SegoeBold8_2,
                    ForeColor = mutedBrush,
                    TextAlignment = TextAlignment.MiddleCenter,
                    BoundsF = new RectangleF(402, 114, 140, 18)
                },
                new XRLine
                {
                    ForeColor = goldBrush,
                    BoundsF = new RectangleF(560, 110, 146, 2)
                },
                new XRLabel
                {
                    Text = "Yetkili Kaşe & İmza",
                    Font = ReportFonts.SegoeBold8_2,
                    ForeColor = goldBrush,
                    TextAlignment = TextAlignment.MiddleCenter,
                    BoundsF = new RectangleF(560, 114, 146, 18)
                }
            });

            detailBand.Controls.Add(expensePanel);
            y += 158f;
        }

        detailBand.HeightF = Math.Max(340f, y + 14f);

        // Single unified signature block: when trade-in exists, signatures are inside GİDER PUSULASI above (no duplicate footer signatures)
        var footerBand = new ReportFooterBand { HeightF = hasTradeIn ? 94f : 176f };
        footerBand.Controls.Add(new XRLine { ForeColor = Color.LightGray, BoundsF = new RectangleF(0, 4, 720, 2) });

        float fy = 12f;
        if (!hasTradeIn)
        {
            footerBand.Controls.AddRange(new XRControl[]
            {
                new XRLabel
                {
                    Text = $"Müşteri / Ünvan: {tx.CustomerName}\nVKN / TCKN: _________________________\nAdres: ______________________________",
                    Font = ReportFonts.SegoeRegular8_5,
                    ForeColor = darkBrush,
                    Multiline = true,
                    WordWrap = true,
                    CanGrow = true,
                    BoundsF = new RectangleF(0, fy, 380, 62)
                },
                new XRLine
                {
                    ForeColor = Color.FromArgb(180, 170, 150),
                    BoundsF = new RectangleF(400, fy + 36, 150, 2)
                },
                new XRLabel
                {
                    Text = "Müşteri İmza",
                    Font = ReportFonts.SegoeBold8_2,
                    ForeColor = mutedBrush,
                    TextAlignment = TextAlignment.MiddleCenter,
                    BoundsF = new RectangleF(400, fy + 40, 150, 18)
                },
                new XRLine
                {
                    ForeColor = goldBrush,
                    BoundsF = new RectangleF(570, fy + 36, 150, 2)
                },
                new XRLabel
                {
                    Text = "Yetkili Kaşe & İmza",
                    Font = ReportFonts.SegoeBold8_2,
                    ForeColor = goldBrush,
                    TextAlignment = TextAlignment.MiddleCenter,
                    BoundsF = new RectangleF(570, fy + 40, 150, 18)
                }
            });
            fy += 74f;
        }

        footerBand.Controls.AddRange(new XRControl[]
        {
            new XRLabel
            {
                Text = "Bilgi Fişidir — Resmi Mali Belge (e-Fatura / VUK Gider Pusulası) Yerine Geçmez",
                Font = ReportFonts.SegoeBold8_6,
                ForeColor = darkBrush,
                TextAlignment = TextAlignment.MiddleCenter,
                BoundsF = new RectangleF(0, fy, 720, 20)
            },
            new XRLabel
            {
                Text = "Bu belge ayar ve gram garantisi kapsamındadır. Gürsoy Kuyumculuk",
                Font = ReportFonts.SegoeItalic8_2,
                ForeColor = mutedBrush,
                TextAlignment = TextAlignment.MiddleCenter,
                BoundsF = new RectangleF(0, fy + 22, 720, 18)
            },
            new XRLabel
            {
                Text = "KVKK Md.10 Aydınlatma Özeti: Veri sorumlusu Gürsoy Kuyumculuk tarafından kimlik ve işlem verileriniz yalnızca 5549 sayılı Kanun ve yasal kayıt yükümlülüğü kapsamında işlenir ve yasal saklama süresi boyunca muhafaza edilir. KVKK Md.11 hakları kapsamında bilgi talep etme, düzeltme ve silme başvurularınızı veri sorumlusuna iletebilirsiniz.",
                Font = ReportFonts.SegoeItalic7_6,
                ForeColor = mutedBrush,
                Multiline = true,
                WordWrap = true,
                CanGrow = true,
                TextAlignment = TextAlignment.MiddleCenter,
                BoundsF = new RectangleF(0, fy + 42, 720, 34)
            }
        });

        Bands.AddRange(new Band[] { headerBand, detailBand, footerBand, ReportFonts.CreatePageFooter(mutedBrush) });
    }
}
