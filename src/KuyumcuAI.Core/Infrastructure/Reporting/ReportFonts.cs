using System.Drawing;
using DevExpress.Drawing;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;

namespace KuyumcuAI.Core.Infrastructure.Reporting;

internal static class ReportFonts
{
    public static readonly DXFont GeorgiaBold20 = new("Georgia", 20f, DXFontStyle.Bold);
    public static readonly DXFont GeorgiaBold18 = new("Georgia", 18f, DXFontStyle.Bold);

    public static readonly DXFont SegoeBold18 = new("Segoe UI", 18f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold16 = new("Segoe UI", 16f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold13 = new("Segoe UI", 13f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold12 = new("Segoe UI", 12f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold11_5 = new("Segoe UI", 11.5f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold11 = new("Segoe UI", 11f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold10_5 = new("Segoe UI", 10.5f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold10_2 = new("Segoe UI", 10.2f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold10 = new("Segoe UI", 10f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold9_8 = new("Segoe UI", 9.8f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold9_5 = new("Segoe UI", 9.5f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold9_2 = new("Segoe UI", 9.2f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold9 = new("Segoe UI", 9f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold8_8 = new("Segoe UI", 8.8f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold8_6 = new("Segoe UI", 8.6f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold8_5 = new("Segoe UI", 8.5f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold8_2 = new("Segoe UI", 8.2f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold8 = new("Segoe UI", 8f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold7_6 = new("Segoe UI", 7.6f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold7_4 = new("Segoe UI", 7.4f, DXFontStyle.Bold);
    public static readonly DXFont SegoeBold7_2 = new("Segoe UI", 7.2f, DXFontStyle.Bold);

    public static readonly DXFont SegoeRegular10_5 = new("Segoe UI", 10.5f);
    public static readonly DXFont SegoeRegular10 = new("Segoe UI", 10f);
    public static readonly DXFont SegoeRegular9_8 = new("Segoe UI", 9.8f);
    public static readonly DXFont SegoeRegular9_5 = new("Segoe UI", 9.5f);
    public static readonly DXFont SegoeRegular9 = new("Segoe UI", 9f);
    public static readonly DXFont SegoeRegular8_8 = new("Segoe UI", 8.8f);
    public static readonly DXFont SegoeRegular8_5 = new("Segoe UI", 8.5f);
    public static readonly DXFont SegoeRegular8_2 = new("Segoe UI", 8.2f);
    public static readonly DXFont SegoeRegular7_8 = new("Segoe UI", 7.8f);
    public static readonly DXFont SegoeRegular7_4 = new("Segoe UI", 7.4f);
    public static readonly DXFont SegoeRegular7_2 = new("Segoe UI", 7.2f);

    public static readonly DXFont SegoeItalic8_8 = new("Segoe UI", 8.8f, DXFontStyle.Italic);
    public static readonly DXFont SegoeItalic8_2 = new("Segoe UI", 8.2f, DXFontStyle.Italic);
    public static readonly DXFont SegoeItalic8 = new("Segoe UI", 8f, DXFontStyle.Italic);
    public static readonly DXFont SegoeItalic7_6 = new("Segoe UI", 7.6f, DXFontStyle.Italic);

    public const string StoreMetaLine = "Gürsoy Kuyumculuk  |  Adres: ________________  |  Tel: ________________  |  VKN: __________";

    public static PageFooterBand CreatePageFooter(Color mutedColor, float width = 720f)
    {
        var band = new PageFooterBand { HeightF = 28f };
        band.Controls.Add(new XRPageInfo
        {
            PageInfo = PageInfo.NumberOfTotal,
            TextFormatString = "Sayfa {0} / {1}",
            Font = SegoeRegular8_2,
            ForeColor = mutedColor,
            TextAlignment = TextAlignment.MiddleRight,
            BoundsF = new RectangleF(Math.Max(0f, width - 200f), 4f, Math.Min(200f, width), 20f)
        });
        return band;
    }

    public static int EstimateLines(string text, int charsPerLine)
    {
        if (string.IsNullOrEmpty(text)) return 1;
        var safeCols = Math.Max(8, charsPerLine);
        var lines = 0;
        foreach (var line in text.Split('\n'))
        {
            lines += Math.Max(1, (int)Math.Ceiling(line.Length / (double)safeCols));
        }
        return Math.Max(1, lines);
    }
}
