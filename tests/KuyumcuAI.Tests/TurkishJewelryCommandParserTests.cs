using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Infrastructure.AI;
using Xunit;

namespace KuyumcuAI.Tests;

public class TurkishJewelryCommandParserTests
{
    private readonly TurkishJewelryCommandParser _parser = new();

    [Fact]
    public void Parse_ComplexTurkishSwapSentence_ExtractsScrapAndMultipleSales()
    {
        var cmd = "18.4 gr 14 ayar hurda getirdi, 2 adet 20 gr 22 ayar adana burma + 1 çeyrek alacak, işçilik 18 milyem";

        var result = _parser.Parse(cmd);

        Assert.Single(result.TradeInItems);
        Assert.Equal(18.4m, result.TradeInItems[0].Gram);
        Assert.Equal(PurityKarat.Ayar14, result.TradeInItems[0].Karat);

        Assert.Equal(2, result.SaleItems.Count);
        Assert.Equal(2, result.SaleItems[0].Quantity);
        Assert.Equal(20m, result.SaleItems[0].Gram);
        Assert.Equal(0.018m, result.SaleItems[0].WorkmanshipMilyem);
        Assert.Equal(GoldCategory.Sarrafiye, result.SaleItems[1].Category);
        Assert.Equal(1.75m, result.SaleItems[1].Gram);
    }

    [Fact]
    public void Parse_WithCustomTaughtRule_UsesTaughtWorkmanshipAndCategory()
    {
        var rules = new List<AiKnowledgeRule>
        {
            new()
            {
                Title = "Mega Hasır Bilezik",
                TriggerKeywords = "mega hasır,trabzon mega",
                Content = "Özel 22 ayar 35 milyem işçilik",
                AliasCategory = GoldCategory.BurmaBilezik,
                AliasKarat = PurityKarat.Ayar22,
                AliasWorkmanshipMilyem = 0.035m,
                IsActive = true
            }
        };

        var result = _parser.Parse("1 adet 30 gr mega hasır alacak", rules);

        Assert.Single(result.SaleItems);
        Assert.Equal("Mega Hasır Bilezik", result.SaleItems[0].ProductName);
        Assert.Equal(30m, result.SaleItems[0].Gram);
        Assert.Equal(0.035m, result.SaleItems[0].WorkmanshipMilyem);
    }

    [Fact]
    public void Parse_WordBoundarySafety_TamirAndYuzukDoNotTriggerTamOrYuzde()
    {
        var result = _parser.Parse("1 adet 3.5 gr 14 ayar yüzük tamir alacak");

        Assert.Single(result.SaleItems);
        Assert.Equal(GoldCategory.Taki14K, result.SaleItems[0].Category);
        Assert.Equal(3.5m, result.SaleItems[0].Gram);
    }

    [Fact]
    public void Parse_TradeInWithoutGram_DoesNotFabricateTenGrams()
    {
        var result = _parser.Parse("14 ayar hurda getirdi");

        Assert.Empty(result.TradeInItems);
        Assert.True(result.Confidence <= 0.2);
        Assert.False(string.IsNullOrWhiteSpace(result.SummaryText));
    }

    [Fact]
    public void Parse_TrailingTradeInIntent_PropagatesAcrossBothClauses()
    {
        var result = _parser.Parse("10 gr 14 ayar, 5 gr 22 ayar hurda getirdi");

        Assert.Empty(result.SaleItems);
        Assert.Equal(2, result.TradeInItems.Count);
        Assert.Equal(10m, result.TradeInItems[0].Gram);
        Assert.Equal(5m, result.TradeInItems[1].Gram);
    }

    [Fact]
    public void Parse_SaleWithoutGram_DoesNotFabricateDefaultWeight_AndFixedWeightStillWorks()
    {
        var result = _parser.Parse("1 adet 22 ayar adana burma + 1 çeyrek + 1 gram altın alacak");

        Assert.Equal(2, result.SaleItems.Count);
        Assert.All(result.SaleItems, s => Assert.True(s.Category == GoldCategory.Sarrafiye || s.Category == GoldCategory.KulceGram));
        Assert.Contains(result.SaleItems, s => s.ProductName.Contains("Çeyrek") && s.Gram == 1.75m);
        Assert.Contains(result.SaleItems, s => s.ProductName.Contains("Gram Altın") && s.Gram == 1.00m);
        Assert.Contains("Gramaj gerekli", result.SummaryText);
        Assert.Contains("Adana Burma", result.SummaryText);
    }

    [Fact]
    public void Parse_CustomRuleWithoutGram_DoesNotFabricateDefaultWeight()
    {
        var rules = new List<AiKnowledgeRule>
        {
            new()
            {
                Title = "Mega Hasır Bilezik",
                TriggerKeywords = "mega hasır",
                Content = "Özel 22 ayar",
                AliasCategory = GoldCategory.BurmaBilezik,
                AliasKarat = PurityKarat.Ayar22,
                AliasWorkmanshipMilyem = 0.035m,
                IsActive = true
            }
        };

        var result = _parser.Parse("1 adet mega hasır alacak", rules);

        Assert.Empty(result.SaleItems);
        Assert.Contains("Gramaj gerekli", result.SummaryText);
        Assert.Contains("Mega Hasır Bilezik", result.SummaryText);
    }

    [Fact]
    public void Parse_AliasRule_UsesWordBoundaryMatching()
    {
        var rules = new List<AiKnowledgeRule>
        {
            new()
            {
                Title = "Özel Ata Alias",
                TriggerKeywords = "ata",
                Content = "Özel alias",
                AliasCategory = GoldCategory.Sarrafiye,
                AliasKarat = PurityKarat.Ayar22,
                AliasWorkmanshipMilyem = 0.099m,
                IsActive = true
            }
        };

        var nonMatch = _parser.Parse("10 gr 22 ayar hata yüzük alacak", rules);
        Assert.Single(nonMatch.SaleItems);
        Assert.NotEqual("Özel Ata Alias", nonMatch.SaleItems[0].ProductName);
        Assert.NotEqual(0.099m, nonMatch.SaleItems[0].WorkmanshipMilyem);

        var exactMatch = _parser.Parse("2 adet ata alacak", rules);
        Assert.Single(exactMatch.SaleItems);
        Assert.Equal("Özel Ata Alias", exactMatch.SaleItems[0].ProductName);
        Assert.Equal(0.099m, exactMatch.SaleItems[0].WorkmanshipMilyem);
    }

    [Fact]
    public void Parse_StandaloneWorkmanshipTlClause_AppliesGloballyToSaleItems()
    {
        var result = _parser.Parse("20 gr 22 ayar adana burma + 1 çeyrek alacak, işçilik 1500 tl");

        Assert.Equal(2, result.SaleItems.Count);
        Assert.All(result.SaleItems, s => Assert.Equal(1500m, s.WorkmanshipTl));
    }

    [Fact]
    public void Parse_InlineWorkmanshipTlClause_DoesNotLeakToOtherSaleItems()
    {
        var result = _parser.Parse("20 gr 22 ayar adana burma işçilik 1500 tl + 1 çeyrek alacak");

        Assert.Equal(2, result.SaleItems.Count);
        Assert.Equal(1500m, result.SaleItems[0].WorkmanshipTl);
        Assert.Equal(0m, result.SaleItems[1].WorkmanshipTl);
    }
}
