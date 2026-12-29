using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Domain.Services;
using KuyumcuAI.Core.Infrastructure.AI;
using KuyumcuAI.Core.Infrastructure.Persistence;
using KuyumcuAI.Core.Infrastructure.Rates;
using KuyumcuAI.Core.OpenNisa.Agents;
using KuyumcuAI.Core.OpenNisa.Intelligence;
using KuyumcuAI.Core.OpenNisa.Learning;
using KuyumcuAI.Core.OpenNisa.Memory;
using KuyumcuAI.Core.OpenNisa.Prompt;
using KuyumcuAI.Core.OpenNisa.Skills;
using Microsoft.Extensions.AI;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KuyumcuAI.Tests;

public class AutonomousJarvisTests
{
    [Fact]
    public async Task MasterJewelryCorpus_Has35PlusRules_AndSeedsIdempotently()
    {
        var masterRules = MasterJewelryCorpus.GetMasterRules();
        Assert.True(masterRules.Count >= 35, $"Expected >= 35 master rules, got {masterRules.Count}");

        var dbPath = Path.Combine(Path.GetTempPath(), $"kuyumcu_master_{Guid.NewGuid():N}.db");
        try
        {
            var services = new ServiceCollection();
            services.AddDbContextFactory<KuyumcuDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
            await using var sp = services.BuildServiceProvider();
            var dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();

            await SeedData.EnsureSeededAsync(dbFactory);
            await SeedData.EnsureSeededAsync(dbFactory);

            await using var db = await dbFactory.CreateDbContextAsync();
            Assert.Equal(masterRules.Count, await db.AiKnowledgeRules.CountAsync());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath))
            {
                try { File.Delete(dbPath); } catch { }
            }
        }
    }

    [Fact]
    public async Task AutonomousMemoryService_LearnsFromStoreHistory_AndUpsertsNaturalPreference()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"kuyumcu_auto_{Guid.NewGuid():N}.db");
        try
        {
            var services = new ServiceCollection();
            services.AddDbContextFactory<KuyumcuDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
            services.AddSingleton<AutonomousMemoryService>();
            await using var sp = services.BuildServiceProvider();
            var dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
            await SeedData.EnsureSeededAsync(dbFactory);

            var memory = sp.GetRequiredService<AutonomousMemoryService>();
            var learnedCount = await memory.AnalyzeAndLearnFromStoreHistoryAsync();
            Assert.True(learnedCount >= 3);

            var pref = await memory.TryLearnPreferenceFromUtteranceAsync("Unutma, Ajda bilezik işçiliği 24 milyem olsun");
            Assert.True(pref.Learned);
            Assert.NotNull(pref.Rule);
            Assert.Equal(AutonomousMemoryService.AutonomousCategory, pref.Rule!.Category);
            Assert.Equal(0.024m, pref.Rule.AliasWorkmanshipMilyem);

            // Verify autonomous preference overrides master default (0.022m -> 0.024m) in parser
            await using var db = await dbFactory.CreateDbContextAsync();
            var activeRules = await db.AiKnowledgeRules.AsNoTracking().Where(r => r.IsActive).ToListAsync();
            var parser = new TurkishJewelryCommandParser();
            var parsed = parser.Parse("1 adet 15 gr ajda bilezik alacak", activeRules);

            Assert.Single(parsed.SaleItems);
            Assert.Equal(0.024m, parsed.SaleItems[0].WorkmanshipMilyem);

            // Verify updating same preference replaces rather than duplicating
            var pref2 = await memory.TryLearnPreferenceFromUtteranceAsync("Bundan sonra Ajda bilezik işçiliği 26 milyem olsun");
            Assert.True(pref2.Learned);
            var ajdaAutoCount = await db.AiKnowledgeRules.CountAsync(r => r.Title == "Otonom Tercih: Ajda Bilezik");
            Assert.Equal(1, ajdaAutoCount);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath))
            {
                try { File.Delete(dbPath); } catch { }
            }
        }
    }

    [Theory]
    [InlineData("1 adet gremse alacak", 17.50)]
    [InlineData("2 adet beşibiryerde alacak", 35.00)]
    [InlineData("1 adet reşat alacak", 7.20)]
    public void Parser_SupportsNewFixedWeightSarrafiyePieces(string command, double expectedGram)
    {
        var parser = new TurkishJewelryCommandParser();
        var result = parser.Parse(command);

        Assert.Single(result.SaleItems);
        Assert.Equal(GoldCategory.Sarrafiye, result.SaleItems[0].Category);
        Assert.Equal((decimal)expectedGram, result.SaleItems[0].Gram);
    }

    [Theory]
    [InlineData(4, 6L * 1024 * 1024 * 1024, "qwen2.5:1.5b")]
    [InlineData(8, 12L * 1024 * 1024 * 1024, "qwen2.5:3b")]
    [InlineData(16, 32L * 1024 * 1024 * 1024, "qwen2.5:7b")]
    public void NisaEngineAdvisor_RecommendsTierByRam(int cores, long ramBytes, string expectedModel)
    {
        var profile = NisaEngineAdvisor.RecommendForMemoryBytes(cores, ramBytes);
        Assert.Equal(expectedModel, profile.RecommendedOllamaModel);
        Assert.Equal(cores, profile.CpuCores);
    }

    [Fact]
    public async Task AutonomousMemory_RecordsInteractionTraceAndStats()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"kuyumcu_trace_{Guid.NewGuid():N}.db");
        try
        {
            var services = new ServiceCollection();
            services.AddDbContextFactory<KuyumcuDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
            services.AddSingleton<AutonomousMemoryService>();
            await using var sp = services.BuildServiceProvider();
            var dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
            await SeedData.EnsureSeededAsync(dbFactory);

            var memory = sp.GetRequiredService<AutonomousMemoryService>();
            await memory.RecordInteractionTraceAsync("Günaydın Nisa", "MorningBriefing", "NISA-Tool", 40);
            await memory.RecordInteractionTraceAsync("Kuru kilitle", "LockRate", "NISA-Tool", 80);

            var stats = await memory.GetLearningStatsAsync();
            Assert.True(stats.TotalRules >= 35);
            Assert.Equal(2, stats.TotalTraces);
            Assert.Equal(60.0, stats.AvgLatencyMs);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath))
            {
                try { File.Delete(dbPath); } catch { }
            }
        }
    }

    [Fact]
    public async Task AutonomousMemory_LearnsFromNaturalCorrection()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"kuyumcu_corr_{Guid.NewGuid():N}.db");
        try
        {
            var services = new ServiceCollection();
            services.AddDbContextFactory<KuyumcuDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
            services.AddSingleton<AutonomousMemoryService>();
            await using var sp = services.BuildServiceProvider();
            var dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
            await SeedData.EnsureSeededAsync(dbFactory);

            var memory = sp.GetRequiredService<AutonomousMemoryService>();
            var corr = await memory.TryLearnCorrectionFromUtteranceAsync("Hayır, ajda bilezik 22 ayar değil 25 milyem olsun");

            Assert.True(corr.Learned);
            Assert.NotNull(corr.Rule);
            Assert.Equal(0.025m, corr.Rule!.AliasWorkmanshipMilyem);
            Assert.Contains("NİSA", corr.Confirmation);

            await using var db = await dbFactory.CreateDbContextAsync();
            Assert.Equal(1, await db.AiInteractionTraces.CountAsync(t => t.ResolvedAction == "CorrectionLearned"));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath))
            {
                try { File.Delete(dbPath); } catch { }
            }
        }
    }

    [Theory]
    [InlineData("Hey Nisa, kuru kilitle", true, "kuru kilitle")]
    [InlineData("Nisa 2 adet 20 gr burma ekle", true, "2 adet 20 gr burma ekle")]
    [InlineData("Merhaba Nisa", true, "")]
    [InlineData("bugün hava nasıl", false, "")]
    public void Nisa_ExtractWakeWordCommand_ParsesHeyNisaAndBareNisa(string transcript, bool expectedTriggered, string expectedCommand)
    {
        var (triggered, command) = NisaCommandHelper.ExtractWakeWordCommand(transcript);
        Assert.Equal(expectedTriggered, triggered);
        Assert.Equal(expectedCommand, command);
    }

    [Fact]
    public void Nisa_SplitCompoundCommand_SplitsMultiStepActions()
    {
        var steps1 = NisaCommandHelper.SplitCompoundCommand("2 adet 20 gr burma ekle ve sonra kuru kilitle; müşteri ekranını aç");
        Assert.Equal(3, steps1.Count);
        Assert.Equal("2 adet 20 gr burma ekle", steps1[0]);
        Assert.Equal("kuru kilitle", steps1[1]);
        Assert.Equal("müşteri ekranını aç", steps1[2]);

        var steps2 = NisaCommandHelper.SplitCompoundCommand("kuru kilitle, sepeti beklet");
        Assert.Equal(2, steps2.Count);

        var single = NisaCommandHelper.SplitCompoundCommand("Unutma, Ajda bilezik işçiliği 24 milyem olsun");
        Assert.Single(single);
    }

    [Fact]
    public void NisaWorkingMemory_ResolvesCustomerAndProductCoreferences()
    {
        var memory = new NisaWorkingMemory();
        memory.RecordTurn("Mehmet Karahan bakiyesi", "Has +10 gr", "QueryAccountBalance", customerName: "Mehmet Karahan");
        var resolvedCust = memory.ResolveCoreferences("onun bakiyesi ne kadar");
        Assert.Contains("Mehmet Karahan", resolvedCust);

        memory.RecordTurn("20 gr Adana Burma fiyat", "112000 TL", "CalcPrice", productQuery: "20 gr Adana Burma", calculatedTl: 112000m);
        var resolvedProd = memory.ResolveCoreferences("onu sepete ekle");
        Assert.Contains("20 gr Adana Burma", resolvedProd);

        var summary = memory.GetCompressedContextSummary();
        Assert.Contains("Mehmet Karahan", summary);
        Assert.Contains("20 gr Adana Burma", summary);
    }

    [Fact]
    public void NisaSkillCatalog_TogglesSkillsAndFiltersTools()
    {
        var catalog = new NisaSkillCatalog();
        Assert.True(catalog.IsToolEnabled("add_to_cart"));
        Assert.True(catalog.SetSkillEnabled("pos-sales", false));
        Assert.False(catalog.IsToolEnabled("add_to_cart"));
        Assert.True(catalog.IsToolEnabled("morning_briefing"));
        Assert.True(catalog.SetSkillEnabled("pos-sales", true));
        Assert.True(catalog.IsToolEnabled("add_to_cart"));
    }

    [Fact]
    public async Task NisaTraceOptimizer_AnalyzesTracesAndUpsertsOptimizationRule()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"kuyumcu_opt_{Guid.NewGuid():N}.db");
        try
        {
            var services = new ServiceCollection();
            services.AddDbContextFactory<KuyumcuDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
            services.AddSingleton<AutonomousMemoryService>();
            await using var sp = services.BuildServiceProvider();
            var dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
            await SeedData.EnsureSeededAsync(dbFactory);

            var memory = sp.GetRequiredService<AutonomousMemoryService>();
            await memory.RecordInteractionTraceAsync("kuru kilitle", "LockRate", "OpenNISA-Tool", 12, true);
            await memory.RecordInteractionTraceAsync("kuru kilitle", "LockRate", "OpenNISA-Tool", 18, true);
            await memory.RecordInteractionTraceAsync("kritik stok", "QueryCriticalStock", "OpenNISA-Tool", 30, true);

            var optimizer = new NisaTraceOptimizer();
            var report = await optimizer.OptimizeFromTracesAsync(dbFactory);

            Assert.Equal(3, report.AnalyzedTraces);
            Assert.Equal(2, report.DistinctIntents);
            Assert.Equal("LockRate", report.TopIntent);
            Assert.Equal(100.0, report.SuccessRatePct);
            Assert.Equal(20.0, report.AvgLatencyMs);

            await using var db = await dbFactory.CreateDbContextAsync();
            Assert.Equal(1, await db.AiKnowledgeRules.CountAsync(r => r.Title == NisaTraceOptimizer.OptimizationRuleTitle));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath))
            {
                try { File.Delete(dbPath); } catch { }
            }
        }
    }

    [Fact]
    public async Task NisaMonitorOperative_DetectsLowStockAndDueCustodialAlerts()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"kuyumcu_mon_{Guid.NewGuid():N}.db");
        try
        {
            var services = new ServiceCollection();
            services.AddDbContextFactory<KuyumcuDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
            services.AddSingleton(new HttpClient());
            services.AddSingleton<LiveRateService>();
            services.AddSingleton<HedgeAnalyzer>();
            await using var sp = services.BuildServiceProvider();
            var dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
            await SeedData.EnsureSeededAsync(dbFactory);

            using var monitor = new NisaMonitorOperative(
                dbFactory,
                sp.GetRequiredService<LiveRateService>(),
                sp.GetRequiredService<HedgeAnalyzer>());

            var first = await monitor.EvaluateStoreRisksAsync(overrideHasSell: 3500m, bypassCooldown: true);
            Assert.Contains(first, a => a.Category == "Kritik Stok");
            Assert.Contains(first, a => a.Category == "Emanet Termini");

            // >= 1.5% sudden gold move triggers rate-spike alert
            var second = await monitor.EvaluateStoreRisksAsync(overrideHasSell: 3600m, bypassCooldown: true);
            Assert.Contains(second, a => a.Category == "Kur Sıçraması");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath))
            {
                try { File.Delete(dbPath); } catch { }
            }
        }
    }

    [Fact]
    public void NisaModelCatalog_ReturnsHardwareAppropriateModels()
    {
        var lowRam = NisaModelCatalog.GetRecommendedModels(4.0);
        Assert.Contains(lowRam, m => m.Id == "nisa-cpu-native");
        Assert.Contains(lowRam, m => m.Id == "qwen2.5:1.5b");
        Assert.DoesNotContain(lowRam, m => m.Id == "qwen2.5:7b");

        var highRam = NisaModelCatalog.GetRecommendedModels(32.0);
        Assert.Contains(highRam, m => m.Id == "qwen2.5:7b");
    }

    [Theory]
    [InlineData(8, "Günaydın")]
    [InlineData(14, "İyi günler")]
    [InlineData(20, "İyi akşamlar")]
    [InlineData(2, "İyi geceler")]
    public void NisaPromptBuilder_ReturnsCorrectTurkishTimeGreeting(int hour, string expectedGreeting)
    {
        var dt = new DateTime(2026, 12, 27, hour, 30, 0);
        Assert.Equal(expectedGreeting, NisaPromptBuilder.GetTurkishTimeGreeting(dt));
        var sys = NisaPromptBuilder.BuildNisaSystemPrompt("Utku Bey", "", null, dt);
        Assert.Contains($"{expectedGreeting} Utku Bey", sys);
    }

    [Fact]
    public async Task LocalJewelryChatClient_GreetsUtkuBeyNaturallyOnMerhaba()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"kuyumcu_greet_{Guid.NewGuid():N}.db");
        try
        {
            var services = new ServiceCollection();
            services.AddDbContextFactory<KuyumcuDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
            services.AddSingleton(new HttpClient());
            services.AddSingleton<AiEngineOptions>();
            services.AddSingleton<KuyumcuAI.Core.Domain.Services.GoldMathEngine>();
            services.AddSingleton<HedgeAnalyzer>();
            services.AddSingleton<TurkishJewelryCommandParser>();
            services.AddSingleton<AutonomousMemoryService>();
            services.AddScoped<LocalAiKnowledgeService>();
            services.AddSingleton<LocalJewelryChatClient>();
            await using var sp = services.BuildServiceProvider();
            await SeedData.EnsureSeededAsync(sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>());

            var client = sp.GetRequiredService<LocalJewelryChatClient>();
            var resp = await client.GetResponseAsync(new[] { new ChatMessage(ChatRole.User, "merhaba") });
            Assert.NotNull(resp.Text);
            Assert.Contains("Utku Bey", resp.Text);
            Assert.Contains("NİSA", resp.Text);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath))
            {
                try { File.Delete(dbPath); } catch { }
            }
        }
    }

    [Theory]
    [InlineData("100 bin liraya kaç çeyrek alınır", 100000)]
    [InlineData("50.000 tl ile kaç gram 22 ayar alırım", 50000)]
    [InlineData("1,5 milyon tl altın yatırımı", 1500000)]
    [InlineData("25000 lira", 25000)]
    public void NisaCommandHelper_ParsesTurkishBudgetAmounts(string text, decimal expected)
    {
        var amount = NisaCommandHelper.ParseTurkishBudgetTl(text);
        Assert.Equal(expected, amount);
    }

    [Fact]
    public async Task AutonomousMemory_DegilEdgeCases_ExtractsOnlyFinalTargetValue()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"kuyumcu_degil_{Guid.NewGuid():N}.db");
        try
        {
            var services = new ServiceCollection();
            services.AddDbContextFactory<KuyumcuDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
            services.AddSingleton<AutonomousMemoryService>();
            await using var sp = services.BuildServiceProvider();
            var dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
            await SeedData.EnsureSeededAsync(dbFactory);

            var memory = sp.GetRequiredService<AutonomousMemoryService>();

            var milyemCorr = await memory.TryLearnCorrectionFromUtteranceAsync("Hayır, ajda bilezik 20 milyem değil 30 milyem olsun");
            Assert.True(milyemCorr.Learned);
            Assert.Equal(0.030m, milyemCorr.Rule?.AliasWorkmanshipMilyem);

            var multiDegil = await memory.TryLearnCorrectionFromUtteranceAsync("Hayır, ajda bilezik 14 ayar değil 22 ayar değil 18 ayar olsun");
            Assert.True(multiDegil.Learned);
            Assert.Equal(PurityKarat.Ayar18, multiDegil.Rule?.AliasKarat);

            var missingTarget = await memory.TryLearnCorrectionFromUtteranceAsync("Hayır, ajda bilezik 25 milyem değil olsun");
            Assert.False(missingTarget.Learned);

            var cartCommand = await memory.TryLearnCorrectionFromUtteranceAsync("Hayır, 14 ayar ekle");
            Assert.False(cartCommand.Learned);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath))
            {
                try { File.Delete(dbPath); } catch { }
            }
        }
    }
}
