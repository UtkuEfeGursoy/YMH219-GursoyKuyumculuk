using DevExpress.Drawing;
using DevExpress.Drawing.Printing;
using DevExpress.XtraReports.UI;

namespace KuyumcuAI.Core.Infrastructure.Reporting;

/// <summary>
/// Gürsoy Kuyumculuk'un tüm DevExpress XtraReport çıktıları için soyut temel rapor sınıfı.
/// Ortak A4 sayfa düzeni, kenar boşlukları, alt bilgi bandı ve belge kimliğini merkezileştirir.
/// </summary>
public abstract class GursoyReportBase : XtraReport
{
    /// <summary>
    /// Her rapor sınıfının kendi başlığını sağladığı soyut özellik (Polymorphism).
    /// </summary>
    public abstract string ReportDocumentTitle { get; }

    /// <summary>
    /// Rapor oluşturulma zamanı (UTC tabanlı yerel görünüm için ortak alan).
    /// </summary>
    public DateTime GeneratedAt { get; } = DateTime.Now;

    /// <summary>
    /// Standart A4 sayfa ayarını ve kenar boşluklarını uygular.
    /// </summary>
    protected void InitializeStandardPage(int marginLeft = 40, int marginRight = 40, int marginTop = 40, int marginBottom = 40)
    {
        PaperKind = DXPaperKind.A4;
        Margins = new DXMargins(marginLeft, marginRight, marginTop, marginBottom);
    }

    /// <summary>
    /// Belgenin kısa meta özetini döndürür.
    /// </summary>
    public virtual string GetReportMetadata() =>
        $"Gürsoy Kuyumculuk | {ReportDocumentTitle} | {GeneratedAt:dd.MM.yyyy HH:mm}";
}
