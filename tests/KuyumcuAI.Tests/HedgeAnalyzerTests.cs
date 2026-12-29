using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Services;
using Xunit;

namespace KuyumcuAI.Tests;

public class HedgeAnalyzerTests
{
    private readonly HedgeAnalyzer _analyzer = new();

    [Fact]
    public void Analyze_HighOpenHasPosition_ReturnsKritikAndRecommendsWholesalerOrder()
    {
        var txs = new List<SaleTransaction>
        {
            new()
            {
                CreatedAt = DateTime.Today.AddHours(11),
                TotalSaleHas = 45m,
                TotalWorkmanshipHas = 1m,
                TotalTradeInHas = 8m
            }
        };

        var report = _analyzer.Analyze(txs, currentHasSellRate: 3500m, referenceDate: DateTime.Today);

        Assert.Equal(44m, report.SoldHasToday);
        Assert.Equal(8m, report.BoughtHasToday);
        Assert.Equal(36m, report.NetOpenHasPosition);
        Assert.Equal(HedgeRiskLevel.Kritik, report.RiskLevel);
        Assert.Equal(36m, report.RecommendedWholesalerOrderHas);
    }

    [Fact]
    public void Analyze_BalancedDay_ReturnsDengeli()
    {
        var txs = new List<SaleTransaction>
        {
            new()
            {
                CreatedAt = DateTime.Today.AddHours(14),
                TotalSaleHas = 20m,
                TotalWorkmanshipHas = 0.5m,
                TotalTradeInHas = 17m
            }
        };

        var report = _analyzer.Analyze(txs, currentHasSellRate: 3500m, referenceDate: DateTime.Today);

        Assert.Equal(HedgeRiskLevel.Dengeli, report.RiskLevel);
    }

    [Fact]
    public void Analyze_ExactPositiveBoundary12Grams_ReturnsDikkat()
    {
        var txs = new List<SaleTransaction>
        {
            new() { CreatedAt = DateTime.Today.AddHours(10), TotalSaleHas = 12m, TotalWorkmanshipHas = 0m, TotalTradeInHas = 0m }
        };

        var report = _analyzer.Analyze(txs, currentHasSellRate: 3500m, referenceDate: DateTime.Today);

        Assert.Equal(12m, report.NetOpenHasPosition);
        Assert.Equal(HedgeRiskLevel.Dikkat, report.RiskLevel);
        Assert.Contains("Açık Pozisyon", report.Headline, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Analyze_ExactNegativeBoundaryMinus12Grams_ReturnsDikkat()
    {
        var txs = new List<SaleTransaction>
        {
            new() { CreatedAt = DateTime.Today.AddHours(10), TotalSaleHas = 0m, TotalWorkmanshipHas = 0m, TotalTradeInHas = 12m }
        };

        var report = _analyzer.Analyze(txs, currentHasSellRate: 3500m, referenceDate: DateTime.Today);

        Assert.Equal(-12m, report.NetOpenHasPosition);
        Assert.Equal(HedgeRiskLevel.Dikkat, report.RiskLevel);
    }

    [Fact]
    public void Analyze_WithOlderTransactions_PreservesDailyThresholdAndAppendsCumulativeContext()
    {
        var txs = new List<SaleTransaction>
        {
            new()
            {
                CreatedAt = DateTime.Today.AddDays(-3).AddHours(15),
                TotalSaleHas = 15m,
                TotalWorkmanshipHas = 0m,
                TotalTradeInHas = 5m
            },
            new()
            {
                CreatedAt = DateTime.Today.AddHours(11),
                TotalSaleHas = 12m,
                TotalWorkmanshipHas = 0m,
                TotalTradeInHas = 0m
            }
        };

        var report = _analyzer.Analyze(txs, currentHasSellRate: 3500m, referenceDate: DateTime.Today);

        Assert.Equal(12m, report.SoldHasToday);
        Assert.Equal(0m, report.BoughtHasToday);
        Assert.Equal(12m, report.NetOpenHasPosition);
        Assert.Equal(HedgeRiskLevel.Dikkat, report.RiskLevel);
        Assert.Contains("Çok günlük kümülatif", report.Recommendation);
        Assert.Contains("+22", report.Recommendation);
    }

    [Fact]
    public void Analyze_BalancedTodayWithOlderUnhedgedSales_RemainsDengeliAndNotesCumulative()
    {
        var txs = new List<SaleTransaction>
        {
            new()
            {
                CreatedAt = DateTime.Today.AddDays(-2),
                TotalSaleHas = 25m,
                TotalWorkmanshipHas = 0m,
                TotalTradeInHas = 0m
            },
            new()
            {
                CreatedAt = DateTime.Today.AddHours(12),
                TotalSaleHas = 10m,
                TotalWorkmanshipHas = 0m,
                TotalTradeInHas = 10m
            }
        };

        var report = _analyzer.Analyze(txs, currentHasSellRate: 3500m, referenceDate: DateTime.Today);

        Assert.Equal(HedgeRiskLevel.Dengeli, report.RiskLevel);
        Assert.Equal(0m, report.NetOpenHasPosition);
        Assert.Contains("Çok günlük kümülatif", report.Recommendation);
        Assert.Contains("+25", report.Recommendation);
    }
}
