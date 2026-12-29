using System.Drawing;
using DevExpress.Drawing;
using DevExpress.Drawing.Printing;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;

namespace KuyumcuAI.Core.Infrastructure.Reporting;

public class AccountStatementReport : GursoyReportBase
{
    public override string ReportDocumentTitle => "Cari Hesap Ekstresi";

    public AccountStatementReport(Account account, List<AccountMovement>? movements = null)
    {
        InitializeStandardPage(40, 40, 40, 40);

        var now = DateTime.Now;
        var gold = Color.FromArgb(166, 124, 24);
        var dark = Color.FromArgb(24, 21, 18);
        var muted = Color.FromArgb(110, 102, 92);
        var green = Color.FromArgb(22, 128, 76);
        var red = Color.FromArgb(180, 50, 40);
        var creamBg = Color.FromArgb(253, 250, 243);
        var zebraBg = Color.FromArgb(248, 246, 241);

        var typeLabel = account.Type switch
        {
            AccountType.Musteri => "Müşteri",
            AccountType.Toptanci => "Toptancı",
            AccountType.Atolye => "Atölye",
            _ => account.Type.ToString()
        };

        var allMovements = movements ?? account.Movements;
        var sumHas = allMovements.Sum(m => m.HasDelta);
        var sumTl = allMovements.Sum(m => m.TlDelta);
        var sumUsd = allMovements.Sum(m => m.UsdDelta);

        var diffHas = account.HasBalance - sumHas;
        var diffTl = account.TlBalance - sumTl;
        var diffUsd = account.UsdBalance - sumUsd;
        var hasDiscrepancy = diffHas != 0m || diffTl != 0m || diffUsd != 0m;

        var ordered = allMovements
            .OrderBy(m => m.Date)
            .ThenBy(m => m.Id)
            .ToList();

        var headerBand = new ReportHeaderBand { HeightF = 110 };
        headerBand.Controls.AddRange(new XRControl[]
        {
            new XRLabel
            {
                Text = "GÜRSOY KUYUMCULUK",
                Font = ReportFonts.SegoeBold18,
                ForeColor = gold,
                BoundsF = new RectangleF(0, 0, 440, 32)
            },
            new XRLabel
            {
                Text = "CARİ HESAP EKSTRESİ",
                Font = ReportFonts.SegoeBold11_5,
                ForeColor = dark,
                BoundsF = new RectangleF(0, 34, 440, 22)
            },
            new XRLabel
            {
                Text = $"Ekstre Tarihi: {now:dd.MM.yyyy HH:mm}\nCari Tipi: {typeLabel}\nTelefon: {(string.IsNullOrWhiteSpace(account.Phone) ? "-" : account.Phone)}",
                Font = ReportFonts.SegoeRegular9_5,
                ForeColor = dark,
                TextAlignment = TextAlignment.TopRight,
                Multiline = true,
                BoundsF = new RectangleF(440, 0, 280, 74)
            },
            new XRLine
            {
                ForeColor = gold,
                LineWidth = 2,
                BoundsF = new RectangleF(0, 88, 720, 4)
            }
        });

        var detailBand = new DetailBand();
        float y = 8f;

        var nameText = $"Cari Adı / Ünvanı: {account.Name}";
        var nameLines = ReportFonts.EstimateLines(nameText, 78);
        var nameHeight = Math.Max(24f, nameLines * 17f + 6f);
        var balLabelY = 10f + nameHeight + 6f;
        var balValueY = balLabelY + 17f;
        float summaryInnerY = balValueY + 31f;

        float noteHeight = 0f;
        if (!string.IsNullOrWhiteSpace(account.Notes))
        {
            var noteLines = ReportFonts.EstimateLines($"Not: {account.Notes}", 96);
            noteHeight = Math.Max(18f, noteLines * 14f + 4f);
        }

        float summaryHeight = summaryInnerY + 6f;
        if (noteHeight > 0f) summaryHeight += noteHeight + 4f;
        if (hasDiscrepancy) summaryHeight += 42f;

        var summaryPanel = new XRPanel
        {
            Borders = BorderSide.All,
            BorderColor = hasDiscrepancy ? red : gold,
            BorderWidth = 1.5f,
            BackColor = creamBg,
            CanGrow = true,
            BoundsF = new RectangleF(0, y, 720, summaryHeight)
        };

        summaryPanel.Controls.AddRange(new XRControl[]
        {
            new XRLabel
            {
                Text = nameText,
                Font = ReportFonts.SegoeBold11_5,
                ForeColor = dark,
                WordWrap = true,
                CanGrow = true,
                BoundsF = new RectangleF(14, 10, 692, nameHeight)
            },
            new XRLabel
            {
                Text = "HAS BAKİYE (gr)",
                Font = ReportFonts.SegoeBold8,
                ForeColor = muted,
                BoundsF = new RectangleF(14, balLabelY, 220, 16)
            },
            new XRLabel
            {
                Text = $"{account.HasBalance:+#,##0.0000;-#,##0.0000;0.0000} gr",
                Font = ReportFonts.SegoeBold12,
                ForeColor = BalanceColor(account.HasBalance, green, red, muted),
                BoundsF = new RectangleF(14, balValueY, 220, 24)
            },
            new XRLabel
            {
                Text = "TL BAKİYE (₺)",
                Font = ReportFonts.SegoeBold8,
                ForeColor = muted,
                BoundsF = new RectangleF(250, balLabelY, 220, 16)
            },
            new XRLabel
            {
                Text = $"{account.TlBalance:+#,##0.00;-#,##0.00;0.00} ₺",
                Font = ReportFonts.SegoeBold12,
                ForeColor = BalanceColor(account.TlBalance, green, red, muted),
                BoundsF = new RectangleF(250, balValueY, 220, 24)
            },
            new XRLabel
            {
                Text = "USD BAKİYE ($)",
                Font = ReportFonts.SegoeBold8,
                ForeColor = muted,
                BoundsF = new RectangleF(486, balLabelY, 220, 16)
            },
            new XRLabel
            {
                Text = $"{account.UsdBalance:+#,##0.00;-#,##0.00;0.00} $",
                Font = ReportFonts.SegoeBold12,
                ForeColor = BalanceColor(account.UsdBalance, green, red, muted),
                BoundsF = new RectangleF(486, balValueY, 220, 24)
            }
        });

        if (noteHeight > 0f)
        {
            summaryPanel.Controls.Add(new XRLabel
            {
                Text = $"Not: {account.Notes}",
                Font = ReportFonts.SegoeItalic8_8,
                ForeColor = muted,
                Multiline = true,
                WordWrap = true,
                CanGrow = true,
                BoundsF = new RectangleF(14, summaryInnerY, 692, noteHeight)
            });
            summaryInnerY += noteHeight + 4f;
        }

        if (hasDiscrepancy)
        {
            summaryPanel.Controls.Add(new XRLabel
            {
                Text = $"UYARI: Cari bakiye ile hareket toplamı arasında açılış/devir farkı bulunmaktadır: Has {diffHas:+#,##0.0000;-#,##0.0000;0.0000} gr | TL {diffTl:+#,##0.00;-#,##0.00;0.00} ₺ | USD {diffUsd:+#,##0.00;-#,##0.00;0.00} $",
                Font = ReportFonts.SegoeBold8_2,
                ForeColor = red,
                BackColor = Color.FromArgb(254, 242, 242),
                Borders = BorderSide.All,
                BorderColor = Color.FromArgb(220, 160, 155),
                BorderWidth = 0.8f,
                TextAlignment = TextAlignment.MiddleLeft,
                Padding = new PaddingInfo(6, 6, 2, 2),
                Multiline = true,
                WordWrap = true,
                CanGrow = true,
                BoundsF = new RectangleF(14, summaryInnerY + 2f, 692, 34f)
            });
        }

        detailBand.Controls.Add(summaryPanel);
        y += summaryPanel.HeightF + 18f;

        detailBand.Controls.Add(new XRLabel
        {
            Text = $"CARİ HAREKET DÖKÜMÜ ({ordered.Count} Kayıt)",
            Font = ReportFonts.SegoeBold10_5,
            ForeColor = gold,
            BoundsF = new RectangleF(0, y, 720, 22)
        });
        y += 26f;

        if (ordered.Count == 0)
        {
            detailBand.Controls.Add(new XRLabel
            {
                Text = "Kayıtlı cari hareket bulunmamaktadır.",
                Font = ReportFonts.SegoeRegular9_5,
                ForeColor = muted,
                BoundsF = new RectangleF(0, y, 720, 24)
            });
            y += 28f;
            if (hasDiscrepancy)
            {
                detailBand.Controls.Add(new XRLabel
                {
                    Text = $"Açılış / Devir Bakiyesi (Hareket Dışı Fark): Has {diffHas:+#,##0.0000;-#,##0.0000;0.0000} gr  |  TL {diffTl:+#,##0.00;-#,##0.00;0.00} ₺  |  USD {diffUsd:+#,##0.00;-#,##0.00;0.00} $",
                    Font = ReportFonts.SegoeBold8_8,
                    ForeColor = red,
                    Multiline = true,
                    WordWrap = true,
                    CanGrow = true,
                    BoundsF = new RectangleF(0, y, 720, 22)
                });
                y += 26f;
            }
            detailBand.Controls.Add(new XRLabel
            {
                Text = "Bakiye İşaret Açıklaması: (+) Alacağımız  /  (-) Borcumuz",
                Font = ReportFonts.SegoeItalic8_8,
                ForeColor = muted,
                BoundsF = new RectangleF(0, y, 720, 20)
            });
            y += 26f;
        }
        else
        {
            // Column layout summing inside 720pt:
            // Tarih(4,78) Açıklama(84,150) Has(236,62) TL(300,72) USD(374,60) Bak.Has(436,88) Bak.TL(526,98) Bak.USD(626,90)
            var colHeaderBg = new XRPanel
            {
                BackColor = Color.FromArgb(241, 234, 218),
                Borders = BorderSide.Bottom,
                BorderColor = gold,
                BorderWidth = 1.2f,
                BoundsF = new RectangleF(0, y, 720, 26)
            };
            colHeaderBg.Controls.AddRange(new XRControl[]
            {
                new XRLabel { Text = "Tarih", Font = ReportFonts.SegoeBold7_4, ForeColor = dark, TextAlignment = TextAlignment.MiddleLeft, BoundsF = new RectangleF(4, 2, 78, 22) },
                new XRLabel { Text = "Açıklama", Font = ReportFonts.SegoeBold7_4, ForeColor = dark, TextAlignment = TextAlignment.MiddleLeft, BoundsF = new RectangleF(84, 2, 150, 22) },
                new XRLabel { Text = "Has (gr)", Font = ReportFonts.SegoeBold7_4, ForeColor = dark, TextAlignment = TextAlignment.MiddleRight, BoundsF = new RectangleF(236, 2, 62, 22) },
                new XRLabel { Text = "TL (₺)", Font = ReportFonts.SegoeBold7_4, ForeColor = dark, TextAlignment = TextAlignment.MiddleRight, BoundsF = new RectangleF(300, 2, 72, 22) },
                new XRLabel { Text = "USD ($)", Font = ReportFonts.SegoeBold7_4, ForeColor = dark, TextAlignment = TextAlignment.MiddleRight, BoundsF = new RectangleF(374, 2, 60, 22) },
                new XRLabel { Text = "Bakiye Has", Font = ReportFonts.SegoeBold7_4, ForeColor = gold, TextAlignment = TextAlignment.MiddleRight, BoundsF = new RectangleF(436, 2, 88, 22) },
                new XRLabel { Text = "Bakiye TL", Font = ReportFonts.SegoeBold7_4, ForeColor = gold, TextAlignment = TextAlignment.MiddleRight, BoundsF = new RectangleF(526, 2, 98, 22) },
                new XRLabel { Text = "Bakiye USD", Font = ReportFonts.SegoeBold7_4, ForeColor = gold, TextAlignment = TextAlignment.MiddleRight, BoundsF = new RectangleF(626, 2, 90, 22) }
            });
            detailBand.Controls.Add(colHeaderBg);
            y += 28f;

            decimal runningHas = diffHas;
            decimal runningTl = diffTl;
            decimal runningUsd = diffUsd;

            var openingPanel = new XRPanel
            {
                BackColor = hasDiscrepancy ? Color.FromArgb(254, 242, 242) : creamBg,
                Borders = BorderSide.Bottom,
                BorderColor = hasDiscrepancy ? red : Color.FromArgb(214, 200, 170),
                BorderWidth = 0.9f,
                BoundsF = new RectangleF(0, y, 720, 22f)
            };
            openingPanel.Controls.AddRange(new XRControl[]
            {
                new XRLabel
                {
                    Text = "—",
                    Font = ReportFonts.SegoeBold7_2,
                    ForeColor = muted,
                    TextAlignment = TextAlignment.MiddleLeft,
                    BoundsF = new RectangleF(4, 2, 78, 18)
                },
                new XRLabel
                {
                    Text = hasDiscrepancy ? "Açılış / Devir (Fark)" : "Açılış / Devir Bakiyesi",
                    Font = ReportFonts.SegoeBold7_2,
                    ForeColor = hasDiscrepancy ? red : dark,
                    TextAlignment = TextAlignment.MiddleLeft,
                    BoundsF = new RectangleF(84, 2, 150, 18)
                },
                new XRLabel
                {
                    Text = $"{diffHas:+#,##0.0000;-#,##0.0000;0.0000}",
                    Font = diffHas != 0m ? ReportFonts.SegoeBold7_2 : ReportFonts.SegoeRegular7_2,
                    ForeColor = BalanceColor(diffHas, green, red, muted),
                    TextAlignment = TextAlignment.MiddleRight,
                    BoundsF = new RectangleF(236, 2, 62, 18)
                },
                new XRLabel
                {
                    Text = $"{diffTl:+#,##0.00;-#,##0.00;0.00}",
                    Font = diffTl != 0m ? ReportFonts.SegoeBold7_2 : ReportFonts.SegoeRegular7_2,
                    ForeColor = BalanceColor(diffTl, green, red, muted),
                    TextAlignment = TextAlignment.MiddleRight,
                    BoundsF = new RectangleF(300, 2, 72, 18)
                },
                new XRLabel
                {
                    Text = $"{diffUsd:+#,##0.00;-#,##0.00;0.00}",
                    Font = diffUsd != 0m ? ReportFonts.SegoeBold7_2 : ReportFonts.SegoeRegular7_2,
                    ForeColor = BalanceColor(diffUsd, green, red, muted),
                    TextAlignment = TextAlignment.MiddleRight,
                    BoundsF = new RectangleF(374, 2, 60, 18)
                },
                new XRLabel
                {
                    Text = $"{runningHas:+#,##0.0000;-#,##0.0000;0.0000}",
                    Font = ReportFonts.SegoeBold7_2,
                    ForeColor = BalanceColor(runningHas, green, red, muted),
                    TextAlignment = TextAlignment.MiddleRight,
                    BoundsF = new RectangleF(436, 2, 88, 18)
                },
                new XRLabel
                {
                    Text = $"{runningTl:+#,##0.00;-#,##0.00;0.00}",
                    Font = ReportFonts.SegoeBold7_2,
                    ForeColor = BalanceColor(runningTl, green, red, muted),
                    TextAlignment = TextAlignment.MiddleRight,
                    BoundsF = new RectangleF(526, 2, 98, 18)
                },
                new XRLabel
                {
                    Text = $"{runningUsd:+#,##0.00;-#,##0.00;0.00}",
                    Font = ReportFonts.SegoeBold7_2,
                    ForeColor = BalanceColor(runningUsd, green, red, muted),
                    TextAlignment = TextAlignment.MiddleRight,
                    BoundsF = new RectangleF(626, 2, 90, 18)
                }
            });
            detailBand.Controls.Add(openingPanel);
            y += 22f;

            for (int i = 0; i < ordered.Count; i++)
            {
                var m = ordered[i];
                runningHas += m.HasDelta;
                runningTl += m.TlDelta;
                runningUsd += m.UsdDelta;

                var desc = string.IsNullOrWhiteSpace(m.Description) ? "-" : m.Description.Trim();
                int estLines = ReportFonts.EstimateLines(desc, 22);
                float rowH = Math.Max(22f, estLines * 14f + 8f);

                var rowPanel = new XRPanel
                {
                    BackColor = i % 2 == 1 ? zebraBg : Color.White,
                    Borders = BorderSide.Bottom,
                    BorderColor = Color.FromArgb(228, 222, 210),
                    BorderWidth = 0.7f,
                    CanGrow = true,
                    BoundsF = new RectangleF(0, y, 720, rowH)
                };

                rowPanel.Controls.AddRange(new XRControl[]
                {
                    new XRLabel
                    {
                        Text = m.Date.ToString("dd.MM.yyyy HH:mm"),
                        Font = ReportFonts.SegoeRegular7_2,
                        ForeColor = dark,
                        TextAlignment = TextAlignment.MiddleLeft,
                        BoundsF = new RectangleF(4, 2, 78, rowH - 4f)
                    },
                    new XRLabel
                    {
                        Text = desc,
                        Font = ReportFonts.SegoeRegular7_4,
                        ForeColor = dark,
                        Multiline = true,
                        WordWrap = true,
                        CanGrow = true,
                        TextAlignment = TextAlignment.MiddleLeft,
                        BoundsF = new RectangleF(84, 2, 150, rowH - 4f)
                    },
                    new XRLabel
                    {
                        Text = $"{m.HasDelta:+#,##0.0000;-#,##0.0000;0.0000}",
                        Font = m.HasDelta != 0m ? ReportFonts.SegoeBold7_2 : ReportFonts.SegoeRegular7_2,
                        ForeColor = BalanceColor(m.HasDelta, green, red, muted),
                        TextAlignment = TextAlignment.MiddleRight,
                        BoundsF = new RectangleF(236, 2, 62, rowH - 4f)
                    },
                    new XRLabel
                    {
                        Text = $"{m.TlDelta:+#,##0.00;-#,##0.00;0.00}",
                        Font = m.TlDelta != 0m ? ReportFonts.SegoeBold7_2 : ReportFonts.SegoeRegular7_2,
                        ForeColor = BalanceColor(m.TlDelta, green, red, muted),
                        TextAlignment = TextAlignment.MiddleRight,
                        BoundsF = new RectangleF(300, 2, 72, rowH - 4f)
                    },
                    new XRLabel
                    {
                        Text = $"{m.UsdDelta:+#,##0.00;-#,##0.00;0.00}",
                        Font = m.UsdDelta != 0m ? ReportFonts.SegoeBold7_2 : ReportFonts.SegoeRegular7_2,
                        ForeColor = BalanceColor(m.UsdDelta, green, red, muted),
                        TextAlignment = TextAlignment.MiddleRight,
                        BoundsF = new RectangleF(374, 2, 60, rowH - 4f)
                    },
                    new XRLabel
                    {
                        Text = $"{runningHas:+#,##0.0000;-#,##0.0000;0.0000}",
                        Font = ReportFonts.SegoeBold7_2,
                        ForeColor = BalanceColor(runningHas, green, red, muted),
                        TextAlignment = TextAlignment.MiddleRight,
                        BoundsF = new RectangleF(436, 2, 88, rowH - 4f)
                    },
                    new XRLabel
                    {
                        Text = $"{runningTl:+#,##0.00;-#,##0.00;0.00}",
                        Font = ReportFonts.SegoeBold7_2,
                        ForeColor = BalanceColor(runningTl, green, red, muted),
                        TextAlignment = TextAlignment.MiddleRight,
                        BoundsF = new RectangleF(526, 2, 98, rowH - 4f)
                    },
                    new XRLabel
                    {
                        Text = $"{runningUsd:+#,##0.00;-#,##0.00;0.00}",
                        Font = ReportFonts.SegoeBold7_2,
                        ForeColor = BalanceColor(runningUsd, green, red, muted),
                        TextAlignment = TextAlignment.MiddleRight,
                        BoundsF = new RectangleF(626, 2, 90, rowH - 4f)
                    }
                });

                detailBand.Controls.Add(rowPanel);
                y += rowH;
            }

            y += 6f;
            var totalPanel = new XRPanel
            {
                BackColor = creamBg,
                Borders = BorderSide.Top | BorderSide.Bottom,
                BorderColor = gold,
                BorderWidth = 1.2f,
                BoundsF = new RectangleF(0, y, 720, 26f)
            };
            totalPanel.Controls.AddRange(new XRControl[]
            {
                new XRLabel
                {
                    Text = "HAREKET TOPLAMI / KAPANIŞ BAKİYESİ",
                    Font = ReportFonts.SegoeBold7_4,
                    ForeColor = dark,
                    TextAlignment = TextAlignment.MiddleLeft,
                    BoundsF = new RectangleF(4, 2, 230, 22)
                },
                new XRLabel
                {
                    Text = $"{sumHas:+#,##0.0000;-#,##0.0000;0.0000}",
                    Font = ReportFonts.SegoeBold7_2,
                    ForeColor = BalanceColor(sumHas, green, red, muted),
                    TextAlignment = TextAlignment.MiddleRight,
                    BoundsF = new RectangleF(236, 2, 62, 22)
                },
                new XRLabel
                {
                    Text = $"{sumTl:+#,##0.00;-#,##0.00;0.00}",
                    Font = ReportFonts.SegoeBold7_2,
                    ForeColor = BalanceColor(sumTl, green, red, muted),
                    TextAlignment = TextAlignment.MiddleRight,
                    BoundsF = new RectangleF(300, 2, 72, 22)
                },
                new XRLabel
                {
                    Text = $"{sumUsd:+#,##0.00;-#,##0.00;0.00}",
                    Font = ReportFonts.SegoeBold7_2,
                    ForeColor = BalanceColor(sumUsd, green, red, muted),
                    TextAlignment = TextAlignment.MiddleRight,
                    BoundsF = new RectangleF(374, 2, 60, 22)
                },
                new XRLabel
                {
                    Text = $"{runningHas:+#,##0.0000;-#,##0.0000;0.0000}",
                    Font = ReportFonts.SegoeBold7_2,
                    ForeColor = BalanceColor(runningHas, green, red, muted),
                    TextAlignment = TextAlignment.MiddleRight,
                    BoundsF = new RectangleF(436, 2, 88, 22)
                },
                new XRLabel
                {
                    Text = $"{runningTl:+#,##0.00;-#,##0.00;0.00}",
                    Font = ReportFonts.SegoeBold7_2,
                    ForeColor = BalanceColor(runningTl, green, red, muted),
                    TextAlignment = TextAlignment.MiddleRight,
                    BoundsF = new RectangleF(526, 2, 98, 22)
                },
                new XRLabel
                {
                    Text = $"{runningUsd:+#,##0.00;-#,##0.00;0.00}",
                    Font = ReportFonts.SegoeBold7_2,
                    ForeColor = BalanceColor(runningUsd, green, red, muted),
                    TextAlignment = TextAlignment.MiddleRight,
                    BoundsF = new RectangleF(626, 2, 90, 22)
                }
            });
            detailBand.Controls.Add(totalPanel);
            y += 30f;
        }

        detailBand.HeightF = Math.Max(300f, y + 18f);

        var footerBand = new ReportFooterBand { HeightF = 110 };
        footerBand.Controls.AddRange(new XRControl[]
        {
            new XRLine { ForeColor = Color.FromArgb(190, 180, 160), BoundsF = new RectangleF(40, 44, 240, 2) },
            new XRLabel
            {
                Text = "Cari Hesap Sahibi / Mutabakat İmza",
                Font = ReportFonts.SegoeBold8_8,
                ForeColor = dark,
                TextAlignment = TextAlignment.MiddleCenter,
                BoundsF = new RectangleF(40, 48, 240, 20)
            },
            new XRLine { ForeColor = Color.FromArgb(190, 180, 160), BoundsF = new RectangleF(440, 44, 240, 2) },
            new XRLabel
            {
                Text = "Gürsoy Kuyumculuk Yetkili Kaşe & İmza",
                Font = ReportFonts.SegoeBold8_8,
                ForeColor = gold,
                TextAlignment = TextAlignment.MiddleCenter,
                BoundsF = new RectangleF(440, 48, 240, 20)
            },
            new XRLabel
            {
                Text = "Bu ekstre bilgilendirme amaçlıdır. Bakiye mutabakatı için 7 iş günü içinde iletişime geçiniz. Gürsoy Kuyumculuk",
                Font = ReportFonts.SegoeItalic8_2,
                ForeColor = muted,
                TextAlignment = TextAlignment.MiddleCenter,
                BoundsF = new RectangleF(0, 78, 720, 22)
            }
        });

        Bands.AddRange(new Band[] { headerBand, detailBand, footerBand, ReportFonts.CreatePageFooter(muted) });
    }

    private static Color BalanceColor(decimal value, Color positive, Color negative, Color zero)
        => value > 0m ? positive : value < 0m ? negative : zero;
}
