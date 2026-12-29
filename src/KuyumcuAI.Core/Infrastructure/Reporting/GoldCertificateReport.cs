using System.Drawing;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DevExpress.Drawing;
using DevExpress.Drawing.Printing;
using DevExpress.XtraPrinting;
using DevExpress.XtraPrinting.BarCode;
using DevExpress.XtraReports.UI;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;

namespace KuyumcuAI.Core.Infrastructure.Reporting;

public class GoldCertificateReport : GursoyReportBase
{
    public override string ReportDocumentTitle => "Ayar ve Orijinallik Sertifikası";
    private static readonly byte[] HmacKeyBytes = ResolveHmacKey();

    private static byte[] ResolveHmacKey()
    {
        var envKey = Environment.GetEnvironmentVariable("KUYUMCU_CERT_HMAC_KEY");
        if (!string.IsNullOrWhiteSpace(envKey))
            return Encoding.UTF8.GetBytes(envKey);

        // NOTE: Fallback key is strictly for local development/demo environments.
        // Set the KUYUMCU_CERT_HMAC_KEY environment variable in production deployments.
        return Encoding.UTF8.GetBytes("GursoyKuyumculuk:CertQR:v1");
    }

    public static string ComputeQrSignature(string payload)
    {
        using var hmac = new HMACSHA256(HmacKeyBytes);
        var digest = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(digest)[..12];
    }

    public GoldCertificateReport(Product product, string customerName = "Değerli Müşterimiz")
    {
        InitializeStandardPage(45, 45, 45, 45);

        var now = DateTime.Now;
        var gold = Color.FromArgb(178, 134, 28);
        var charcoal = Color.FromArgb(25, 22, 18);
        var muted = Color.FromArgb(110, 102, 92);
        var isBullionOrMint = product.Category is GoldCategory.Sarrafiye or GoldCategory.KulceGram;
        var certTitle = isBullionOrMint
            ? "ORİJİNALLİK VE AYAR GARANTİ SERTİFİKASI"
            : "AYAR VE GRAM BEYAN BELGESİ";
        var certStatement = isBullionOrMint
            ? $"Sayın {customerName},\n\n" +
              $"Aşağıda teknik özellikleri belirtilen ürünün belirtilen ayar ve gramajda " +
              $"olduğunu, Darphane/TSE ve Rafineri güvencesiyle onaylarız."
            : $"Sayın {customerName},\n\n" +
              $"Aşağıda teknik özellikleri belirtilen mücevherat / altın ürününün belirtilen ayar ve gramajda " +
              $"olduğunu işbu Ayar ve Gram Beyan Belgesi ile beyan ve onaylarız.";
        var certNo = $"SRT-{now:yyyyMMdd}-{(string.IsNullOrWhiteSpace(product.Barcode) ? "0000" : product.Barcode.Trim())}";

        var baseQrPayload = string.Create(
            CultureInfo.InvariantCulture,
            $"GURSOY-KUYUMCULUK|{SafeQr(certNo)}|{SafeQr(product.Barcode)}|{SafeQr(product.Name)}|{product.Milyem:0.####}|{product.Gram:0.00}g|{now:yyyyMMdd}");
        var qrText = $"{baseQrPayload}|SIG:{ComputeQrSignature(baseQrPayload)}";

        var specsText = $"Ürün Adı:  {product.Name}\n" +
                        $"Barkod / Seri No:  {product.Barcode}\n" +
                        $"Kategori:  {product.Category.ToTurkishLabel()}\n" +
                        $"Ayar / Milyem:  {product.Karat.ToTurkishLabel()} ({product.Milyem:0.####})\n" +
                        $"Brüt Ağırlık:  {product.Gram:N2} gram\n" +
                        $"Düzenleme Tarihi:  {now:dd.MM.yyyy}";

        float statementH = Math.Max(75f, ReportFonts.EstimateLines(certStatement, 68) * 18f + 12f);
        float specsY = 125f + statementH + 18f;
        float specsH = Math.Max(165f, ReportFonts.EstimateLines(specsText, 42) * 20f + 14f);
        float qrBottomY = specsY + 170f;
        float footerY = Math.Max(specsY + specsH, qrBottomY) + 34f;
        float panelHeight = footerY + 96f;

        var detail = new DetailBand { HeightF = panelHeight + 34f };

        var borderPanel = new XRPanel
        {
            Borders = BorderSide.All,
            BorderColor = gold,
            BorderWidth = 3,
            BackColor = Color.FromArgb(253, 250, 243),
            CanGrow = true,
            BoundsF = new RectangleF(0, 10, 710, panelHeight)
        };

        borderPanel.Controls.AddRange(new XRControl[]
        {
            new XRLabel
            {
                Text = "GÜRSOY KUYUMCULUK",
                Font = ReportFonts.GeorgiaBold20,
                ForeColor = gold,
                TextAlignment = TextAlignment.MiddleCenter,
                BoundsF = new RectangleF(20, 28, 670, 36)
            },
            new XRLabel
            {
                Text = certTitle,
                Font = ReportFonts.SegoeBold12,
                ForeColor = charcoal,
                TextAlignment = TextAlignment.MiddleCenter,
                BoundsF = new RectangleF(20, 68, 670, 26)
            },
            new XRLine
            {
                ForeColor = gold,
                LineWidth = 1.5f,
                BoundsF = new RectangleF(80, 104, 550, 4)
            },
            new XRLabel
            {
                Text = certStatement,
                Font = ReportFonts.SegoeRegular10_5,
                ForeColor = charcoal,
                Multiline = true,
                WordWrap = true,
                CanGrow = true,
                TextAlignment = TextAlignment.TopCenter,
                BoundsF = new RectangleF(45, 125, 620, statementH)
            },
            new XRLabel
            {
                Text = specsText,
                Font = ReportFonts.SegoeBold11,
                ForeColor = charcoal,
                Multiline = true,
                WordWrap = true,
                CanGrow = true,
                BoundsF = new RectangleF(55, specsY, 420, specsH)
            },
            new XRBarCode
            {
                Symbology = new QRCodeGenerator(),
                Text = qrText,
                ShowText = false,
                AutoModule = true,
                BoundsF = new RectangleF(515, specsY + 5f, 140, 140)
            },
            new XRLabel
            {
                Text = "Dijital Doğrulama QR",
                Font = ReportFonts.SegoeRegular8_5,
                ForeColor = Color.Gray,
                TextAlignment = TextAlignment.MiddleCenter,
                BoundsF = new RectangleF(515, specsY + 150f, 140, 20)
            },
            new XRLabel
            {
                Text = $"Sertifika No: {certNo}",
                Font = ReportFonts.SegoeBold9_2,
                ForeColor = Color.FromArgb(90, 82, 70),
                TextAlignment = TextAlignment.MiddleLeft,
                BoundsF = new RectangleF(55, footerY + 4f, 360, 24)
            },
            new XRLine
            {
                ForeColor = gold,
                LineWidth = 1.2f,
                BoundsF = new RectangleF(460, footerY, 210, 2)
            },
            new XRLabel
            {
                Text = "Yetkili Kaşe & İmza",
                Font = ReportFonts.SegoeBold9_5,
                ForeColor = gold,
                TextAlignment = TextAlignment.MiddleCenter,
                BoundsF = new RectangleF(460, footerY + 6f, 210, 26)
            },
            new XRLine
            {
                ForeColor = Color.FromArgb(220, 208, 180),
                LineWidth = 1f,
                BoundsF = new RectangleF(45, footerY + 50f, 620, 2)
            },
            new XRLabel
            {
                Text = ReportFonts.StoreMetaLine,
                Font = ReportFonts.SegoeRegular7_8,
                ForeColor = muted,
                TextAlignment = TextAlignment.MiddleCenter,
                BoundsF = new RectangleF(20, footerY + 58f, 670, 22)
            }
        });

        detail.Controls.Add(borderPanel);
        Bands.AddRange(new Band[] { detail, ReportFonts.CreatePageFooter(muted, 710f) });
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
}
