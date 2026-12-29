using KuyumcuAI.Core.Domain.Services;

namespace KuyumcuAI.Core.Domain.Interfaces;

/// <summary>
/// Has altın, işçilik, hurda takas ve kâr hesaplamaları için arayüz sözleşmesi.
/// </summary>
public interface IGoldPricingService
{
    decimal RoundHas(decimal value);
    decimal RoundMoney(decimal value);
    decimal CalculateHas(decimal gram, decimal milyem);
    SaleLineResult CalculateSaleLine(SaleLineInput input, decimal hasSellRate);
    TradeInLineResult CalculateTradeInLine(TradeInLineInput input, decimal hasBuyRate);
    SwapSummaryResult CalculateSwapSummary(
        IEnumerable<SaleLineInput> saleInputs,
        IEnumerable<TradeInLineInput> tradeInInputs,
        decimal hasSellRate,
        decimal hasBuyRate,
        decimal usdRate);
}
