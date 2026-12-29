using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Domain.Services;
using Xunit;

namespace KuyumcuAI.Tests;

public class GoldMathEngineTests
{
    private readonly GoldMathEngine _math = new();

    [Fact]
    public void CalculateSaleLine_22KBurmaWithWorkmanship_ComputesExactHasAndTl()
    {
        var input = new SaleLineInput(
            "Adana Burma 20g",
            GoldCategory.BurmaBilezik,
            PurityKarat.Ayar22,
            20m,
            0.916m,
            2,
            0.018m,
            0m);

        var result = _math.CalculateSaleLine(input, hasSellRate: 3485m);

        Assert.Equal(40m, result.TotalGram);
        Assert.Equal(36.6400m, result.PureHasGram);
        Assert.Equal(0.7200m, result.WorkmanshipHasGram);
        Assert.Equal(37.3600m, result.TotalHasWithWorkmanship);
        Assert.Equal(130199.60m, result.LineTotalTl);
    }

    [Fact]
    public void CalculateSwapSummary_14KScrapVs22KBurma_ComputesNetPayableAndProfit()
    {
        var sales = new[]
        {
            new SaleLineInput("Burma 20g", GoldCategory.BurmaBilezik, PurityKarat.Ayar22, 20m, 0.916m, 1, 0.018m, 0m)
        };
        var tradeIns = new[]
        {
            new TradeInLineInput("14K Hurda", PurityKarat.Ayar14, 18.4m, 0.585m, 0m)
        };

        var swap = _math.CalculateSwapSummary(sales, tradeIns, hasSellRate: 3485m, hasBuyRate: 3440m, usdRate: 38.75m);

        Assert.Equal(TransactionType.Takas, swap.TransactionType);
        Assert.Equal(18.6800m, swap.TotalSaleHasWithWorkmanship);
        Assert.Equal(10.7640m, swap.TotalTradeInHas);
        Assert.Equal(7.9160m, swap.NetHasDifference);
        Assert.True(swap.NetPayableTl > 0m);
        Assert.True(swap.EstimatedProfitTl > 0m);
    }

    [Fact]
    public void CalculateSaleLine_SarrafiyeOverridePrice_UsesFixedPiecePrice()
    {
        var input = new SaleLineInput(
            "Darphane Çeyrek Altın",
            GoldCategory.Sarrafiye,
            PurityKarat.Ayar22,
            1.75m,
            0.916m,
            2,
            0m,
            0m,
            UnitOverridePriceTl: 5790m);

        var result = _math.CalculateSaleLine(input, hasSellRate: 3485m);

        Assert.Equal(11580m, result.LineTotalTl);
        Assert.Equal(3.50m, result.TotalGram);
    }

    [Fact]
    public void CalculateSwapSummary_FixedWorkmanshipTl_ComputesExactProfitWithoutPennyDrift()
    {
        var sales = new[]
        {
            new SaleLineInput("14K Yüzük", GoldCategory.Taki14K, PurityKarat.Ayar14, 3.5m, 0.585m, 1, 0m, 1200m)
        };

        var swap = _math.CalculateSwapSummary(sales, Array.Empty<TradeInLineInput>(), hasSellRate: 3485m, hasBuyRate: 3440m, usdRate: 38.75m);

        Assert.Equal(1200.00m, swap.EstimatedProfitTl);
    }

    [Fact]
    public void CalculateSwapSummary_PureTradeInOnly_ComputesSpreadProfit()
    {
        var tradeIns = new[]
        {
            new TradeInLineInput("24K Külçe Hurda", PurityKarat.Ayar24, 10m, 1.000m, 0m)
        };

        var swap = _math.CalculateSwapSummary(Array.Empty<SaleLineInput>(), tradeIns, hasSellRate: 3500m, hasBuyRate: 3450m, usdRate: 38.75m);

        Assert.Equal(TransactionType.AlimHurda, swap.TransactionType);
        Assert.True(swap.NetPayableTl < 0m);
        Assert.Equal(500.00m, swap.EstimatedProfitTl);
    }

    [Fact]
    public void CalculateSaleLine_NegativeRate_ClampsToZero()
    {
        var input = new SaleLineInput("Burma", GoldCategory.BurmaBilezik, PurityKarat.Ayar22, 10m, 0.916m, 1, 0.018m, 0m);
        var result = _math.CalculateSaleLine(input, hasSellRate: -100m);
        Assert.Equal(0m, result.LineTotalTl);
    }

    [Fact]
    public void CalculateSwapSummary_SarrafiyeOverridePrice_ShowsPieceMarginProfitAboveZero()
    {
        var sales = new[]
        {
            new SaleLineInput("Darphane Çeyrek Altın", GoldCategory.Sarrafiye, PurityKarat.Ayar22, 1.75m, 0.916m, 1, 0m, 0m, UnitOverridePriceTl: 6000m)
        };

        var swap = _math.CalculateSwapSummary(sales, Array.Empty<TradeInLineInput>(), hasSellRate: 3485m, hasBuyRate: 3440m, usdRate: 38.75m);

        Assert.Equal(6000.00m, swap.NetPayableTl);
        Assert.Equal(413.54m, swap.EstimatedProfitTl);
    }

    [Fact]
    public void CalculateSwapSummary_MixedSwapWithExcessScrap_IncludesAllScrapSpreadProfit()
    {
        var sales = new[]
        {
            new SaleLineInput("Burma 10g", GoldCategory.BurmaBilezik, PurityKarat.Ayar22, 10m, 0.916m, 1, 0m, 0m)
        };
        var tradeIns = new[]
        {
            new TradeInLineInput("24K Külçe Hurda", PurityKarat.Ayar24, 20m, 1.000m, 0m)
        };

        var swap = _math.CalculateSwapSummary(sales, tradeIns, hasSellRate: 3500m, hasBuyRate: 3450m, usdRate: 38.75m);

        // Spread profit applies to full 20g traded-in has (20 * 50 = 1000 TL), not capped at 9.16g sale pure has
        Assert.Equal(1000.00m, swap.EstimatedProfitTl);
    }
}
