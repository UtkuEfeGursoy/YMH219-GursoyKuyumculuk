using System.Drawing;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DevExpress.Drawing;
using DevExpress.Drawing.Printing;
using DevExpress.XtraPrinting;
using DevExpress.XtraPrinting.BarCode;
using DevExpress.XtraReports.UI;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;

namespace KuyumcuAI.Core.Infrastructure.Reporting;

public class CustodialTicketReport : GursoyReportBase
{
    public override string ReportDocumentTitle => "Emanet ve Tamir Teslim Fişi";
    private static readonly Regex CancelStampRegex = new(@"\[İPTAL:\s*([^\]]+)\]", RegexOptions.Compiled);

    public CustodialTicketReport(CustodialOrder order)
    {
        InitializeStandardPage(40, 40, 40, 40);

        var gold = Color.FromArgb(166, 124, 24);
        var dark = Color.FromArgb(24, 21, 18);
        var muted = Color.FromArgb(110, 102, 92);
        var danger = Color.FromArgb(180, 50, 40);
        var creamBg = Color.FromArgb(253, 250, 243);

        var isCancelled = !string.IsNullOrEmpty(order.Description) &&
                          order.Description.Contains("[İPTAL:", StringComparison.Ordinal);

        var statusLabel = isCancelled
            ? "İPTAL EDİLDİ"
            : order.Status switch
            {
                CustodialStatus.TeslimAlindi => "Teslim Alındı",
                CustodialStatus.Atolyede => "Atölyede",
                CustodialStatus.Hazir => "Teslime Hazır",
                CustodialStatus.TeslimEdildi => "Teslim Edildi",
                _ => order.Status.ToString()
            };

        var descriptionText = SanitizeDescriptionForCustomer(order.Description);
        int descLines = Math.Max(2, ReportFonts.EstimateLines(descriptionText, 56));
        float descHeight = Math.Max(46f, descLines * 18.5f + 16f);
        float panelHeight = 468f + descHeight;

        var detail = new DetailBand { HeightF = panelHeight + 24f };

        var ticketPanel = new XRPanel
        {
            Borders = BorderSide.All,
            BorderColor = gold,
            BorderWidth = 2.5f,
            BackColor = creamBg,
            CanGrow = true,
            BoundsF = new RectangleF(0, 8, 720, panelHeight)
        };

        ticketPanel.Controls.AddRange(new XRControl[]
        {
            new XRLabel
            {
                Text = "GÜRSOY KUYUMCULUK",
                Font = ReportFonts.GeorgiaBold18,
                ForeColor = gold,
                BoundsF = new RectangleF(24, 20, 440, 32)
            },
            new XRLabel
            {
                Text = "EMANET, KAPORA VE ATÖLYE TESLİM FİŞİ",
                Font = ReportFonts.SegoeBold10_5,
                ForeColor = dark,
                BoundsF = new RectangleF(24, 54, 440, 22)
            },
            new XRLabel
            {
                Text = $"Fiş No: {order.OrderNo}\nDüzenleme: {order.CreatedAt:dd.MM.yyyy HH:mm}",
                Font = ReportFonts.SegoeBold9_5,
                ForeColor = dark,
                TextAlignment = TextAlignment.TopRight,
                Multiline = true,
                BoundsF = new RectangleF(460, 20, 236, 36)
            },
            new XRLabel
            {
                Text = $"Durum: {statusLabel}",
                Font = ReportFonts.SegoeBold9_5,
                ForeColor = isCancelled ? danger : dark,
                TextAlignment = TextAlignment.TopRight,
                BoundsF = new RectangleF(460, 56, 236, 22)
            },
            new XRLine
            {
                ForeColor = gold,
                LineWidth = 1.8f,
                BoundsF = new RectangleF(24, 86, 672, 4)
            }
        });

        var depositText = order.DepositHas > 0m
            ? $"{order.DepositTl:N0} ₺  ({order.DepositHas:N3} gr Has)"
            : $"{order.DepositTl:N0} ₺";

        float y = 104f;
        AddFieldRow(ticketPanel, ref y, "Müşteri Adı Soyadı", order.CustomerName, dark, muted);
        AddFieldRow(ticketPanel, ref y, "Telefon", string.IsNullOrWhiteSpace(order.Phone) ? "-" : order.Phone, dark, muted);
        AddFieldRow(ticketPanel, ref y, "İşlem Türü", string.IsNullOrWhiteSpace(order.OrderKind) ? "Emanet" : order.OrderKind, dark, muted);
        AddFieldRow(ticketPanel, ref y, "Ayar / Milyem", $"{order.Karat.ToTurkishLabel()} ({order.Karat.StandardMilyem():0.###})", dark, muted);
        AddFieldRow(ticketPanel, ref y, "Teslim Alınan Gram", $"{order.Gram:N2} gr", dark, muted);
        AddFieldRow(ticketPanel, ref y, "Alınan Kapora", depositText, dark, muted);
        AddFieldRow(ticketPanel, ref y, "Taahhüt Teslim Tarihi", order.DueDate.ToString("dd.MM.yyyy"), gold, muted, valueBold: true);

        var qrPayload = string.Create(
            CultureInfo.InvariantCulture,
            $"GURSOY-KUYUMCULUK|EMN|{SafeQr(order.OrderNo)}|{SafeQr(order.CustomerName)}|{SafeQr(order.Karat.ToTurkishLabel())}|{order.Gram:0.00}g|{order.DueDate:yyyyMMdd}");

        ticketPanel.Controls.Add(new XRBarCode
        {
            Symbology = new QRCodeGenerator(),
            Text = qrPayload,
            ShowText = false,
            AutoModule = true,
            BoundsF = new RectangleF(542, 108, 140, 140)
        });
        ticketPanel.Controls.Add(new XRLabel
        {
            Text = "Kayıt Doğrulama QR",
            Font = ReportFonts.SegoeRegular8_2,
            ForeColor = muted,
            TextAlignment = TextAlignment.MiddleCenter,
            BoundsF = new RectangleF(542, 250, 140, 18)
        });

        if (isCancelled)
        {
            ticketPanel.Controls.Add(new XRLabel
            {
                Text = "İPTAL EDİLDİ",
                Font = ReportFonts.SegoeBold10,
                ForeColor = danger,
                BackColor = Color.FromArgb(254, 242, 242),
                Borders = BorderSide.All,
                BorderColor = danger,
                BorderWidth = 1.8f,
                TextAlignment = TextAlignment.MiddleCenter,
                BoundsF = new RectangleF(542, 271, 140, 24)
            });
        }
        else if (order.Status == CustodialStatus.TeslimEdildi)
        {
            ticketPanel.Controls.Add(new XRLabel
            {
                Text = "TESLİM EDİLDİ",
                Font = ReportFonts.SegoeBold10,
                ForeColor = Color.FromArgb(22, 128, 76),
                BackColor = Color.FromArgb(232, 248, 238),
                Borders = BorderSide.All,
                BorderColor = Color.FromArgb(22, 128, 76),
                BorderWidth = 1.8f,
                TextAlignment = TextAlignment.MiddleCenter,
                BoundsF = new RectangleF(542, 271, 140, 24)
            });
        }

        // Guarantee description starts cleanly below the QR / status badge column
        y = Math.Max(y + 12f, 306f);
        ticketPanel.Controls.Add(new XRLabel
        {
            Text = "AÇIKLAMA / YAPILACAK İŞLEM",
            Font = ReportFonts.SegoeBold8_8,
            ForeColor = gold,
            BoundsF = new RectangleF(24, y, 500, 18)
        });
        y += 22f;

        var descBox = new XRPanel
        {
            Borders = BorderSide.All,
            BorderColor = Color.FromArgb(214, 200, 170),
            BorderWidth = 1f,
            BackColor = Color.White,
            CanGrow = true,
            BoundsF = new RectangleF(24, y, 672, descHeight)
        };
        descBox.Controls.Add(new XRLabel
        {
            Text = descriptionText,
            Font = ReportFonts.SegoeRegular9_5,
            ForeColor = dark,
            Multiline = true,
            WordWrap = true,
            CanGrow = true,
            BoundsF = new RectangleF(10, 6, 652, descHeight - 12f)
        });
        ticketPanel.Controls.Add(descBox);
        y += descHeight + 28f;

        var sigContainer = new XRPanel
        {
            Borders = BorderSide.None,
            BackColor = Color.Transparent,
            BoundsF = new RectangleF(24, y, 672, 104f)
        };

        var custSigBox = new XRPanel
        {
            Borders = BorderSide.All,
            BorderColor = Color.FromArgb(200, 188, 165),
            BorderWidth = 1f,
            BackColor = Color.White,
            BoundsF = new RectangleF(0, 0, 320, 74)
        };
        custSigBox.Controls.Add(new XRLabel
        {
            Text = "Müşteri Teslim İmzası",
            Font = ReportFonts.SegoeBold8_5,
            ForeColor = muted,
            TextAlignment = TextAlignment.TopCenter,
            BoundsF = new RectangleF(8, 6, 304, 18)
        });
        custSigBox.Controls.Add(new XRLabel
        {
            Text = order.CustomerName,
            Font = ReportFonts.SegoeRegular8_5,
            ForeColor = dark,
            TextAlignment = TextAlignment.BottomCenter,
            BoundsF = new RectangleF(8, 48, 304, 18)
        });

        var shopSigBox = new XRPanel
        {
            Borders = BorderSide.All,
            BorderColor = gold,
            BorderWidth = 1f,
            BackColor = Color.White,
            BoundsF = new RectangleF(352, 0, 320, 74)
        };
        shopSigBox.Controls.Add(new XRLabel
        {
            Text = "Yetkili Kaşe & İmza",
            Font = ReportFonts.SegoeBold8_5,
            ForeColor = gold,
            TextAlignment = TextAlignment.TopCenter,
            BoundsF = new RectangleF(8, 6, 304, 18)
        });
        shopSigBox.Controls.Add(new XRLabel
        {
            Text = "Gürsoy Kuyumculuk",
            Font = ReportFonts.SegoeRegular8_5,
            ForeColor = dark,
            TextAlignment = TextAlignment.BottomCenter,
            BoundsF = new RectangleF(8, 48, 304, 18)
        });

        sigContainer.Controls.Add(custSigBox);
        sigContainer.Controls.Add(shopSigBox);
        sigContainer.Controls.Add(new XRLabel
        {
            Text = "Bu teslim fişi emanet veya tamir ürünün teslimi sırasında ibraz edilmelidir. Gürsoy Kuyumculuk",
            Font = ReportFonts.SegoeItalic8,
            ForeColor = muted,
            TextAlignment = TextAlignment.MiddleCenter,
            BoundsF = new RectangleF(0, 82, 672, 20)
        });

        ticketPanel.Controls.Add(sigContainer);
        ticketPanel.HeightF = y + sigContainer.HeightF + 16f;
        detail.HeightF = ticketPanel.HeightF + 24f;

        detail.Controls.Add(ticketPanel);
        Bands.AddRange(new Band[] { detail, ReportFonts.CreatePageFooter(muted) });
    }

    public static string SanitizeDescriptionForCustomer(string? rawDescription)
    {
        if (string.IsNullOrWhiteSpace(rawDescription))
            return "-";

        // Format written by app: "[İPTAL: yyyy-MM-dd HH:mm | ActorName | Reason]"
        // Hide internal staff name (segment index 1), keeping date and reason only.
        var sanitized = CancelStampRegex.Replace(rawDescription, match =>
        {
            var inner = match.Groups[1].Value;
            var parts = inner.Split('|', StringSplitOptions.TrimEntries);
            if (parts.Length >= 3)
            {
                var datePart = parts[0];
                var reasonPart = string.Join(" | ", parts.Skip(2)).Trim();
                return string.IsNullOrEmpty(reasonPart)
                    ? $"[İPTAL: {datePart}]"
                    : $"[İPTAL: {datePart} | {reasonPart}]";
            }
            if (parts.Length == 2)
                return $"[İPTAL: {parts[0]}]";
            return $"[İPTAL: {inner.Trim()}]";
        });

        return string.IsNullOrWhiteSpace(sanitized) ? "-" : sanitized.Trim();
    }

    private static string SafeQr(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (ch == '|') sb.Append('/');
            else if (ch is '\r' or '\n') sb.Append(' ');
            else if (!char.IsControl(ch)) sb.Append(ch);
        }
        return sb.ToString().Trim();
    }

    private static void AddFieldRow(XRPanel panel, ref float y, string label, string value, Color valueColor, Color labelColor, bool valueBold = false)
    {
        var displayValue = $":  {value}";
        int estLines = ReportFonts.EstimateLines(displayValue, 42);
        float rowHeight = Math.Max(22f, estLines * 16f + 6f);

        panel.Controls.Add(new XRLabel
        {
            Text = label,
            Font = ReportFonts.SegoeBold9_2,
            ForeColor = labelColor,
            BoundsF = new RectangleF(24, y, 165, rowHeight)
        });
        panel.Controls.Add(new XRLabel
        {
            Text = displayValue,
            Font = valueBold ? ReportFonts.SegoeBold9_8 : ReportFonts.SegoeRegular9_8,
            ForeColor = valueColor,
            WordWrap = true,
            CanGrow = true,
            BoundsF = new RectangleF(192, y, 336, rowHeight)
        });
        y += rowHeight + 2f;
    }
}
