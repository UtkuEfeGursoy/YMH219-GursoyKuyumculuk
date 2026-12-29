using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Domain.Interfaces;

namespace KuyumcuAI.Core.Domain.Services;

public record SaleLineInput(
    string ProductName,
    GoldCategory Category,
    PurityKarat Karat,
    decimal Gram,
    decimal Milyem,
    int Quantity,
    decimal WorkmanshipMilyem,
    decimal WorkmanshipTl,
    int? ProductId = null,
    decimal? UnitOverridePriceTl = null);

public record SaleLineResult(
    SaleLineInput Input,
    decimal TotalGram,
    decimal PureHasGram,
    decimal WorkmanshipHasGram,
    decimal TotalHasWithWorkmanship,
    decimal LineTotalTl);

public record TradeInLineInput(
    string Description,
    PurityKarat Karat,
    decimal Gram,
    decimal Milyem,
    decimal ScrapDeductionMilyem = 0m);

public record TradeInLineResult(
    TradeInLineInput Input,
    decimal NetMilyem,
    decimal EffectiveHasGram,
    decimal LineTotalTl);

public record SwapSummaryResult(
    IReadOnlyList<SaleLineResult> Sales,
    IReadOnlyList<TradeInLineResult> TradeIns,
    decimal TotalSalePureHas,
    decimal TotalWorkmanshipHas,
    decimal TotalSaleHasWithWorkmanship,
    decimal TotalTradeInHas,
    decimal NetHasDifference,
    decimal NetPayableTl,
    decimal NetPayableUsd,
    decimal EstimatedProfitHas,
    decimal EstimatedProfitTl,
    TransactionType TransactionType);

public class GoldMathEngine : IGoldPricingService
{
    public decimal RoundHas(decimal value) => decimal.Round(value, 4, MidpointRounding.AwayFromZero);
    public decimal RoundMoney(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    public decimal CalculateHas(decimal gram, decimal milyem)
    {
        if (gram <= 0m || milyem <= 0m) return 0m;
        return RoundHas(gram * milyem);
    }

    public SaleLineResult CalculateSaleLine(SaleLineInput input, decimal hasSellRate)
    {
        hasSellRate = Math.Max(0m, hasSellRate);
        var qty = Math.Max(1, input.Quantity);
        var totalGram = RoundHas(Math.Max(0m, input.Gram) * qty);
        var pureHas = RoundHas(totalGram * Math.Max(0m, input.Milyem));
        var workmanshipHasFromMilyem = RoundHas(totalGram * Math.Max(0m, input.WorkmanshipMilyem));
        var workmanshipHasFromTl = hasSellRate > 0m && input.WorkmanshipTl > 0m
            ? RoundHas((input.WorkmanshipTl * qty) / hasSellRate)
            : 0m;

        var totalWorkmanshipHas = RoundHas(workmanshipHasFromMilyem + workmanshipHasFromTl);
        var totalHas = RoundHas(pureHas + totalWorkmanshipHas);
        var lineTl = input.UnitOverridePriceTl.HasValue && input.UnitOverridePriceTl.Value > 0m
            ? RoundMoney(input.UnitOverridePriceTl.Value * qty)
            : RoundMoney((pureHas + workmanshipHasFromMilyem) * hasSellRate + Math.Max(0m, input.WorkmanshipTl) * qty);

        return new SaleLineResult(input, totalGram, pureHas, totalWorkmanshipHas, totalHas, lineTl);
    }

    public TradeInLineResult CalculateTradeInLine(TradeInLineInput input, decimal hasBuyRate)
    {
        hasBuyRate = Math.Max(0m, hasBuyRate);
        var netMilyem = Math.Max(0m, input.Milyem - Math.Max(0m, input.ScrapDeductionMilyem));
        var effectiveHas = RoundHas(Math.Max(0m, input.Gram) * netMilyem);
        var lineTl = RoundMoney(effectiveHas * hasBuyRate);
        return new TradeInLineResult(input, netMilyem, effectiveHas, lineTl);
    }

    public SwapSummaryResult CalculateSwapSummary(
        IEnumerable<SaleLineInput> saleInputs,
        IEnumerable<TradeInLineInput> tradeInInputs,
        decimal hasSellRate,
        decimal hasBuyRate,
        decimal usdRate)
    {
        hasSellRate = Math.Max(0m, hasSellRate);
        hasBuyRate = Math.Max(0m, hasBuyRate);
        var sales = saleInputs.Select(s => CalculateSaleLine(s, hasSellRate)).ToList();
        var tradeIns = tradeInInputs.Select(t => CalculateTradeInLine(t, hasBuyRate)).ToList();

        var totalSalePureHas = RoundHas(sales.Sum(s => s.PureHasGram));
        var totalWorkmanshipHas = RoundHas(sales.Sum(s => s.WorkmanshipHasGram));
        var totalSaleHas = RoundHas(sales.Sum(s => s.TotalHasWithWorkmanship));
        var totalTradeInHas = RoundHas(tradeIns.Sum(t => t.EffectiveHasGram));
        var netHasDiff = RoundHas(totalSaleHas - totalTradeInHas);

        var totalSaleTl = RoundMoney(sales.Sum(s => s.LineTotalTl));
        var totalTradeInTl = RoundMoney(tradeIns.Sum(t => t.LineTotalTl));
        var netPayableTl = RoundMoney(totalSaleTl - totalTradeInTl);
        var netPayableUsd = usdRate > 0m ? RoundMoney(netPayableTl / usdRate) : 0m;

        // Profit originates from workmanship/piece margin plus buy/sell spread on all traded-in gold.
        // Preserve sign so below-cost sales and inverted spreads are never masked as zero profit.
        // When sell rate is unavailable (<= 0), return 0m profit instead of fabricating workmanship has profit.
        decimal estimatedProfitTl;
        decimal estimatedProfitHas;
        if (hasSellRate <= 0m)
        {
            estimatedProfitTl = 0m;
            estimatedProfitHas = 0m;
        }
        else
        {
            var spreadBaseHas = totalTradeInHas;
            var spreadProfitTl = RoundMoney(spreadBaseHas * (hasSellRate - hasBuyRate));
            var workmanshipProfitTl = RoundMoney(sales.Sum(s =>
                s.Input.UnitOverridePriceTl is > 0m
                    ? s.LineTotalTl - RoundMoney(s.PureHasGram * hasSellRate)
                    : RoundHas(s.TotalGram * Math.Max(0m, s.Input.WorkmanshipMilyem)) * hasSellRate
                      + Math.Max(0m, s.Input.WorkmanshipTl) * Math.Max(1, s.Input.Quantity)));
            estimatedProfitTl = RoundMoney(spreadProfitTl + workmanshipProfitTl);
            estimatedProfitHas = RoundHas(estimatedProfitTl / hasSellRate);
        }

        var txType = sales.Count > 0 && tradeIns.Count > 0
            ? TransactionType.Takas
            : tradeIns.Count > 0
                ? TransactionType.AlimHurda
                : TransactionType.Satis;

        return new SwapSummaryResult(
            sales,
            tradeIns,
            totalSalePureHas,
            totalWorkmanshipHas,
            totalSaleHas,
            totalTradeInHas,
            netHasDiff,
            netPayableTl,
            netPayableUsd,
            estimatedProfitHas,
            estimatedProfitTl,
            txType);
    }
}

