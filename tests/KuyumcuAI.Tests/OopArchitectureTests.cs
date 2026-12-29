using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Domain.Interfaces;
using KuyumcuAI.Core.Domain.Services;
using KuyumcuAI.Core.Infrastructure.Rates;
using KuyumcuAI.Core.Infrastructure.Reporting;
using Xunit;

namespace KuyumcuAI.Tests;

public class OopArchitectureTests
{
    [Fact]
    public void Entities_InheritFromBaseEntity_AndSupportPolymorphicSummaryAndValidation()
    {
        BaseEntity validProduct = new Product
        {
            Id = 1,
            Barcode = "KYM-22B-001",
            Name = "Adana Burma Bilezik",
            Category = GoldCategory.BurmaBilezik,
            Karat = PurityKarat.Ayar22,
            Milyem = 0.916m,
            Gram = 20m,
            StockQuantity = 5
        };
        BaseEntity invalidOrder = new CustodialOrder
        {
            Id = 2,
            OrderNo = "EM-001",
            CustomerName = "",
            Gram = 0m
        };

        Assert.True(validProduct.IsValid(out var pErr), pErr);
        Assert.Contains("Adana Burma", validProduct.GetEntitySummary());

        Assert.False(invalidOrder.IsValid(out var oErr));
        Assert.False(string.IsNullOrWhiteSpace(oErr));
    }

    [Fact]
    public void GoldMathEngine_ImplementsIGoldPricingService()
    {
        IGoldPricingService pricing = new GoldMathEngine();
        Assert.Equal(18.3200m, pricing.CalculateHas(20m, 0.916m));
    }

    [Fact]
    public void Reports_InheritFromGursoyReportBase_WithDistinctTitles()
    {
        var prod = new Product { Barcode = "KYM-1", Name = "Gram Altın", Karat = PurityKarat.Ayar24, Milyem = 0.995m, Gram = 1m };
        var order = new CustodialOrder { OrderNo = "EM-1", CustomerName = "Test", Gram = 5m };
        var acc = new Account { Name = "Test Cari", Type = AccountType.Musteri };
        var tx = new SaleTransaction { ReceiptNo = "FIS-1", CustomerName = "Test", HasSellRateUsed = 3500m };
        var hedge = new HedgeAnalyzer().Analyze(new List<SaleTransaction>(), 3500m);

        GursoyReportBase[] reports =
        [
            new GoldCertificateReport(prod),
            new CustodialTicketReport(order),
            new AccountStatementReport(acc),
            new TradeInReceiptReport(tx),
            new EndOfDayHasReport(new List<SaleTransaction>(), hedge, 3500m)
        ];

        var titles = reports.Select(r => r.ReportDocumentTitle).ToHashSet();
        Assert.Equal(5, titles.Count);
        Assert.All(reports, r =>
        {
            Assert.Contains("Gürsoy Kuyumculuk", r.GetReportMetadata());
            r.Dispose();
        });
    }

    [Fact]
    public void LiveRateService_ImplementsILiveRateService()
    {
        Assert.True(typeof(ILiveRateService).IsAssignableFrom(typeof(LiveRateService)));
    }
}
