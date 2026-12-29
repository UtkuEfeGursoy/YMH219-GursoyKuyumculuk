using KuyumcuAI.Core.Domain.Entities;

namespace KuyumcuAI.Core.Domain.Services;

public enum HedgeRiskLevel
{
    Dengeli = 0,
    Dikkat = 1,
    Kritik = 2
}

public record HedgeStatusReport(
    decimal SoldHasToday,
    decimal BoughtHasToday,
    decimal NetOpenHasPosition,
    decimal PotentialExposure2PercentTl,
    decimal RecommendedWholesalerOrderHas,
    HedgeRiskLevel RiskLevel,
    string Headline,
    string Recommendation);

public class HedgeAnalyzer
{
    public HedgeStatusReport Analyze(IEnumerable<SaleTransaction> transactions, decimal currentHasSellRate, DateTime? referenceDate = null)
    {
        var txList = transactions.ToList();
        var day = (referenceDate ?? DateTime.Today).Date;
        var todaysTx = txList.Where(t => t.CreatedAt.Date == day).ToList();

        var soldHas = decimal.Round(todaysTx.Sum(t => t.TotalSaleHas - t.TotalWorkmanshipHas), 4, MidpointRounding.AwayFromZero);
        var boughtHas = decimal.Round(todaysTx.Sum(t => t.TotalTradeInHas), 4, MidpointRounding.AwayFromZero);
        var openHas = decimal.Round(soldHas - boughtHas, 4, MidpointRounding.AwayFromZero);

        var safeSellRate = currentHasSellRate > 0m ? currentHasSellRate : 0m;
        var absOpen = Math.Abs(openHas);
        var exposure2Pct = safeSellRate > 0m
            ? decimal.Round(absOpen * safeSellRate * 0.02m, 2, MidpointRounding.AwayFromZero)
            : 0m;

        var risk = absOpen switch
        {
            >= 30m => HedgeRiskLevel.Kritik,
            >= 12m => HedgeRiskLevel.Dikkat,
            _ => HedgeRiskLevel.Dengeli
        };

        string headline;
        string recommendation;

        if (openHas >= 12m)
        {
            headline = $"{openHas:N2} gr Has Açık Pozisyon (Kur Riski)";
            recommendation = $"Bugün {soldHas:N2} gr has çıkışı ve {boughtHas:N2} gr hurda geri alımı yapıldı. " +
                             $"Altın %2 yükselirse ~{exposure2Pct:N0} ₺ sermaye erimesi oluşur. " +
                             $"Toptancıdan en az {openHas:N2} gr has bağlamanız önerilir.";
        }
        else if (openHas <= -12m)
        {
            headline = $"{absOpen:N2} gr Fazla Has Stoku (Düşüş Riski)";
            recommendation = $"Bugün satıştan {absOpen:N2} gr daha fazla hurda alımı yapıldı. " +
                             $"Fiyat düşüşüne karşı toptancıya has bozdurma veya gram/külçe çıkışı değerlendirilebilir.";
        }
        else
        {
            headline = $"Has Pozisyonu Dengeli ({openHas:+0.##;-0.##;0} gr)";
            recommendation = "Günlük satılan has ile geri alınan hurda has dengede. Ek hedge bağlantısına acil ihtiyaç yok.";
        }

        var olderTx = txList.Where(t => t.CreatedAt.Date < day).ToList();
        if (olderTx.Count > 0)
        {
            var allUpToDay = txList.Where(t => t.CreatedAt.Date <= day).ToList();
            var cumSoldHas = decimal.Round(allUpToDay.Sum(t => t.TotalSaleHas - t.TotalWorkmanshipHas), 4, MidpointRounding.AwayFromZero);
            var cumBoughtHas = decimal.Round(allUpToDay.Sum(t => t.TotalTradeInHas), 4, MidpointRounding.AwayFromZero);
            var cumOpenHas = decimal.Round(cumSoldHas - cumBoughtHas, 4, MidpointRounding.AwayFromZero);
            var oldestDate = olderTx.Min(t => t.CreatedAt.Date);
            var daySpan = Math.Max(1, (day - oldestDate).Days + 1);
            var cumExposure2Pct = safeSellRate > 0m
                ? decimal.Round(Math.Abs(cumOpenHas) * safeSellRate * 0.02m, 2, MidpointRounding.AwayFromZero)
                : 0m;

            recommendation += $" Çok günlük kümülatif ({daySpan} gün, {oldestDate:dd.MM.yyyy}–{day:dd.MM.yyyy}): " +
                              $"Net {cumOpenHas:+0.00;-0.00;0.00} gr açık has pozisyonu (Satış {cumSoldHas:N2} gr / Hurda {cumBoughtHas:N2} gr, " +
                              $"%2 kur hareketi etkisi ~{cumExposure2Pct:N0} ₺).";
        }

        return new HedgeStatusReport(
            soldHas,
            boughtHas,
            openHas,
            exposure2Pct,
            openHas > 0m ? openHas : 0m,
            risk,
            headline,
            recommendation);
    }
}

