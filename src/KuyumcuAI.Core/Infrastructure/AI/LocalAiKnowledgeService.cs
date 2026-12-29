using System.Text;
using System.Text.RegularExpressions;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Services;
using KuyumcuAI.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace KuyumcuAI.Core.Infrastructure.AI;

public class LocalAiKnowledgeService
{
    private readonly IDbContextFactory<KuyumcuDbContext> _dbFactory;
    private readonly HedgeAnalyzer _hedgeAnalyzer;

    public LocalAiKnowledgeService(IDbContextFactory<KuyumcuDbContext> dbFactory, HedgeAnalyzer hedgeAnalyzer)
    {
        _dbFactory = dbFactory;
        _hedgeAnalyzer = hedgeAnalyzer;
    }

    public async Task<List<AiKnowledgeRule>> GetRulesAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.AiKnowledgeRules
            .OrderByDescending(r => r.Category == AutonomousMemoryService.AutonomousCategory)
            .ThenByDescending(r => r.CreatedAt)
            .ToListAsync();
    }

    public async Task<AiKnowledgeRule> SaveRuleAsync(AiKnowledgeRule rule)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (rule.Id == 0)
        {
            rule.CreatedAt = DateTime.Now;
            db.AiKnowledgeRules.Add(rule);
        }
        else
        {
            db.AiKnowledgeRules.Update(rule);
        }
        await db.SaveChangesAsync();
        return rule;
    }

    public async Task DeleteRuleAsync(int id)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var item = await db.AiKnowledgeRules.FindAsync(id);
        if (item is not null)
        {
            db.AiKnowledgeRules.Remove(item);
            await db.SaveChangesAsync();
        }
    }

    /// <summary>
    /// Pure C# local keyword & token overlap RAG matcher (zero GPU / zero internet required).
    /// </summary>
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "ve", "ile", "bir", "bu", "su", "ne", "tl", "gr", "icin", "gibi", "daha", "cok", "mi", "mu", "mı"
    };

    public async Task<List<AiKnowledgeRule>> SearchRelevantRulesAsync(string query, int topK = 3)
    {
        var rules = (await GetRulesAsync()).Where(r => r.IsActive).ToList();
        if (string.IsNullOrWhiteSpace(query) || rules.Count == 0) return new();

        var qNorm = TurkishJewelryCommandParser.NormalizeTurkish(query);
        var qTokenArray = Tokenize(qNorm)
            .Where(t => t.Length >= 2 && !StopWords.Contains(t))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var scored = rules.Select(r =>
        {
            var titleNorm = TurkishJewelryCommandParser.NormalizeTurkish(r.Title);
            var kwNorm = TurkishJewelryCommandParser.NormalizeTurkish(r.TriggerKeywords);
            var bodyNorm = TurkishJewelryCommandParser.NormalizeTurkish(r.Content);

            var titleTokens = Tokenize(titleNorm);
            var kwTokens = Tokenize(kwNorm);
            var bodyTokens = Tokenize(bodyNorm);

            double score = 0;
            foreach (var kw in kwNorm.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (kw.Length <= 3)
                {
                    if (Regex.IsMatch(qNorm, $@"\b{Regex.Escape(kw)}\b")) score += 5.0;
                }
                else if (qNorm.Contains(kw, StringComparison.Ordinal))
                {
                    score += 5.0;
                }
                else
                {
                    var phraseTokens = Tokenize(kw);
                    if (phraseTokens.Length > 0 && phraseTokens.All(kt => MatchesToken(qNorm, qTokenArray, kt)))
                        score += 4.5;
                }
            }
            foreach (var tok in qTokenArray)
            {
                if (MatchesToken(titleNorm, titleTokens, tok)) score += 3.0;
                if (MatchesToken(kwNorm, kwTokens, tok)) score += 2.5;
                if (MatchesToken(bodyNorm, bodyTokens, tok)) score += 1.0;
            }
            return (Rule: r, Score: score);
        })
        .Where(x => x.Score > 0)
        .OrderByDescending(x => x.Score)
        .Take(topK)
        .Select(x => x.Rule)
        .ToList();

        return scored;
    }

    private static string[] Tokenize(string normalized) =>
        normalized.Split(new[] { ' ', ',', '.', '?', '!', ';', ':', '-', '/', '(', ')', '"', '\'' }, StringSplitOptions.RemoveEmptyEntries);

    private static bool MatchesToken(string textNorm, string[] textTokens, string token)
    {
        if (token.Length <= 3)
            return Regex.IsMatch(textNorm, $@"\b{Regex.Escape(token)}\b");

        if (Regex.IsMatch(textNorm, $@"\b{Regex.Escape(token)}\b"))
            return true;

        var stem4 = token[..4];
        foreach (var w in textTokens)
        {
            if (w.Length < 4) continue;
            if (w.StartsWith(token, StringComparison.Ordinal) || token.StartsWith(w, StringComparison.Ordinal))
                return true;
            if (w.StartsWith(stem4, StringComparison.Ordinal) &&
                CommonPrefixLength(w, token) >= Math.Max(4, Math.Min(w.Length, token.Length) - 1))
                return true;
        }
        return false;
    }

    private static int CommonPrefixLength(string a, string b)
    {
        int len = Math.Min(a.Length, b.Length);
        int i = 0;
        while (i < len && a[i] == b[i]) i++;
        return i;
    }

    public async Task<string> BuildLiveStoreContextPromptAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var rates = await db.GoldRates.AsNoTracking().ToListAsync();
        var hasSell = rates.FirstOrDefault(r => r.Code == "HAS")?.SellPrice ?? 3485m;
        var since = DateTime.Today.AddDays(-14);
        var txs = await db.SaleTransactions.AsNoTracking().Where(t => t.CreatedAt >= since).ToListAsync();
        var hedge = _hedgeAnalyzer.Analyze(txs, hasSell);
        var lowStock = await db.Products.AsNoTracking().Where(p => p.IsActive && p.StockQuantity <= p.CriticalStockLevel).ToListAsync();
        var rules = await db.AiKnowledgeRules.AsNoTracking().Where(r => r.IsActive).ToListAsync();
        var accounts = await db.Accounts.AsNoTracking().ToListAsync();
        var openOrders = await db.CustodialOrders.AsNoTracking().CountAsync(o => o.Status != Domain.Enums.CustodialStatus.TeslimEdildi);

        var hasReceivable = accounts.Where(a => a.HasBalance > 0).Sum(a => a.HasBalance);
        var hasPayable = accounts.Where(a => a.HasBalance < 0).Sum(a => Math.Abs(a.HasBalance));
        var tlReceivable = accounts.Where(a => a.TlBalance > 0).Sum(a => a.TlBalance);
        var tlPayable = accounts.Where(a => a.TlBalance < 0).Sum(a => Math.Abs(a.TlBalance));
        var usdReceivable = accounts.Where(a => a.UsdBalance > 0).Sum(a => a.UsdBalance);
        var usdPayable = accounts.Where(a => a.UsdBalance < 0).Sum(a => Math.Abs(a.UsdBalance));

        var sb = new StringBuilder();
        sb.AppendLine("Sen NİSA — Gürsoy Kuyumculuk'un akıllı yapay zeka asistanısın. Tüm hesaplamaları has altın (milyem) matematiğine göre yaparsın ve sistemdeki tüm ekranları bilirsin.");
        sb.AppendLine("### Canlı Dükkan Kurları");
        foreach (var r in rates)
            sb.AppendLine($"- {r.DisplayName} ({r.Code}): Alış {r.BuyPrice:N2} ₺ / Satış {r.SellPrice:N2} ₺");

        sb.AppendLine("### Günlük Has Pozisyonu");
        sb.AppendLine($"- {hedge.Headline}: {hedge.Recommendation}");
        sb.AppendLine($"- Bekleyen Emanet/Tamir Sayısı: {openOrders}");

        sb.AppendLine("### Cari Alacak / Borç Özeti (+ Alacak / - Borç)");
        sb.AppendLine($"- Has Altın: Alacak +{hasReceivable:N2} gr | Borç -{hasPayable:N2} gr | Net {(hasReceivable - hasPayable):+0.00;-0.00;0.00} gr");
        sb.AppendLine($"- TL: Alacak +{tlReceivable:N2} ₺ | Borç -{tlPayable:N2} ₺ | Net {(tlReceivable - tlPayable):+#,##0.00;-#,##0.00;0.00} ₺");
        sb.AppendLine($"- USD: Alacak +{usdReceivable:N2} $ | Borç -{usdPayable:N2} $ | Net {(usdReceivable - usdPayable):+#,##0.00;-#,##0.00;0.00} $");

        if (lowStock.Count > 0)
        {
            sb.AppendLine("### Kritik Stokta Olan Ürünler");
            foreach (var p in lowStock)
                sb.AppendLine($"- {p.Name} ({p.Barcode}): {p.StockQuantity} adet (Kritik eşik: {p.CriticalStockLevel})");
        }

        if (rules.Count > 0)
        {
            var autoRules = rules.Where(r => r.Category == AutonomousMemoryService.AutonomousCategory).ToList();
            var masterRules = rules.Where(r => r.Category != AutonomousMemoryService.AutonomousCategory).ToList();

            if (autoRules.Count > 0)
            {
                sb.AppendLine("### Otonom Öğrenilen Dükkan Hafızası (Öncelikli)");
                foreach (var rule in autoRules)
                    sb.AppendLine($"- [OTONOM] {rule.Title}: {rule.Content}");
            }

            if (masterRules.Count > 0)
            {
                sb.AppendLine("### Hazır Kuyumculuk Uzmanlık Havuzu");
                foreach (var rule in masterRules)
                    sb.AppendLine($"- [{rule.Category}] {rule.Title}: {rule.Content}");
            }
        }

        return sb.ToString();
    }

    public async Task<string> ExportOllamaModelfileAsync(string baseModel = "qwen2.5:7b")
    {
        var safeModel = !string.IsNullOrWhiteSpace(baseModel) && Regex.IsMatch(baseModel.Trim(), @"^[a-zA-Z0-9._:/-]+$")
            ? baseModel.Trim()
            : "qwen2.5:7b";
        var context = await BuildLiveStoreContextPromptAsync();
        var escaped = context
            .Replace("\r\n", "\n")
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\"\"\"", "\\\"\\\"\\\"");
        return $"FROM {safeModel}\nPARAMETER temperature 0.2\nSYSTEM \"\"\"\n{escaped}\n\"\"\"\n";
    }
}

