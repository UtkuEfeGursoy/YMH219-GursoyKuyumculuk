using System.Globalization;
using System.Text.RegularExpressions;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Domain.Services;

namespace KuyumcuAI.Core.Infrastructure.AI;

public record ParsedPosCommand(
    List<SaleLineInput> SaleItems,
    List<TradeInLineInput> TradeInItems,
    string SummaryText,
    double Confidence);

public partial class TurkishJewelryCommandParser
{
    public ParsedPosCommand Parse(string input, IEnumerable<AiKnowledgeRule>? customRules = null)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return new ParsedPosCommand(new(), new(), "Komut boş.", 0.0);
        }

        var normalized = NormalizeTurkish(input);
        var rules = customRules?.Where(r => r.IsActive).ToList() ?? new List<AiKnowledgeRule>();

        // Split sentence into clauses on ',', '+', 've', 'ile', 'ayrica', ';'
        var clauses = SplitClauses(normalized);
        // Check global workmanship override only if there is a standalone workmanship clause
        var pureWorkClauses = clauses.Where(c => IsPureWorkmanshipClause(c.Trim())).ToList();
        decimal? globalWorkMilyem = pureWorkClauses
            .Select(ExtractWorkmanshipMilyem)
            .FirstOrDefault(v => v.HasValue);
        decimal? globalWorkTl = pureWorkClauses
            .Select(ExtractWorkmanshipTl)
            .FirstOrDefault(v => v.HasValue);

        var saleItems = new List<SaleLineInput>();
        var tradeInItems = new List<TradeInLineInput>();
        var missingGramItems = new List<string>();

        bool trailingTradeInIntent = clauses.Count > 1 &&
            ContainsAnyWord(clauses[^1], "hurda", "bozdur", "bozduracak", "getirdi", "verdi") &&
            !ContainsAnyWord(clauses[^1], "alacak", "istiyor", "satis", "ekle");

        foreach (var rawClause in clauses)
        {
            var clause = rawClause.Trim();
            if (string.IsNullOrWhiteSpace(clause)) continue;

            // Skip standalone workmanship clause if it has no product/gram
            if (IsPureWorkmanshipClause(clause)) continue;

            bool hasTradeInSignal = ContainsAnyWord(clause, "hurda", "bozdur", "bozduracak", "eski", "getirdi", "verdi", "alim");
            bool hasPurchaseVerb = ContainsAnyWord(clause, "alacak", "istiyor", "satis", "ekle");
            bool hasProductNoun = ContainsAnyWord(clause, "burma", "hasir", "bilezik", "ceyrek", "yarim", "tam", "cumhuriyet", "ata", "kulce", "tektas", "yuzuk", "kolye", "kelepce")
                                  || Regex.IsMatch(clause, @"\bgram altin\b");

            bool isTradeIn = hasTradeInSignal || (trailingTradeInIntent && !hasPurchaseVerb && !hasProductNoun);
            bool isExplicitSale = hasPurchaseVerb || (!hasTradeInSignal && hasProductNoun);

            // Check custom taught rules/aliases
            var matchedRule = FindMatchingAliasRule(clause, rules);

            int qty = ExtractQuantity(clause);
            decimal gram = ExtractGram(clause);
            PurityKarat? explicitKarat = ExtractKarat(clause);
            decimal? clauseWorkMilyem = ExtractWorkmanshipMilyem(clause) ?? globalWorkMilyem;
            decimal? clauseWorkTl = ExtractWorkmanshipTl(clause) ?? globalWorkTl;

            if (isTradeIn && !hasPurchaseVerb)
            {
                if (gram <= 0m) continue;
                var karat = explicitKarat ?? matchedRule?.AliasKarat ?? PurityKarat.Ayar14;
                var milyem = karat.StandardMilyem();
                var g = gram * qty;
                tradeInItems.Add(new TradeInLineInput(
                    $"{karat.ToTurkishLabel()} Hurda",
                    karat,
                    g,
                    milyem,
                    0m));
                continue;
            }

            // Otherwise treat as sale item if product/rule/gram detected
            if (isExplicitSale || matchedRule is not null || gram > 0m)
            {
                var (name, cat, defaultKarat, defaultGram, defaultWorkMilyem) = ResolveProductTemplate(clause, matchedRule);
                var finalKarat = explicitKarat ?? defaultKarat;
                var finalMilyem = finalKarat.StandardMilyem();
                var finalGram = gram > 0m ? gram : defaultGram;
                var finalWorkMilyem = clauseWorkMilyem ?? defaultWorkMilyem;
                var finalWorkTl = clauseWorkTl ?? 0m;

                if (finalGram <= 0m)
                {
                    if (matchedRule is not null || hasProductNoun)
                        missingGramItems.Add(name);
                    continue;
                }

                saleItems.Add(new SaleLineInput(
                    name,
                    cat,
                    finalKarat,
                    finalGram,
                    finalMilyem,
                    qty,
                    finalWorkMilyem,
                    finalWorkTl));
            }
        }

        // Apply global workmanship override if user stated it in a standalone workmanship clause
        if ((globalWorkMilyem.HasValue || globalWorkTl.HasValue) && saleItems.Count > 0)
        {
            for (int i = 0; i < saleItems.Count; i++)
            {
                var s = saleItems[i];
                saleItems[i] = s with
                {
                    WorkmanshipMilyem = globalWorkMilyem ?? s.WorkmanshipMilyem,
                    WorkmanshipTl = globalWorkTl ?? s.WorkmanshipTl
                };
            }
        }

        var parts = new List<string>();
        if (saleItems.Count > 0)
            parts.Add($"Satış: {string.Join(", ", saleItems.Select(s => $"{s.Quantity}x {s.ProductName} ({s.Gram:0.##}g)"))}");
        if (tradeInItems.Count > 0)
            parts.Add($"Hurda Alım: {string.Join(", ", tradeInItems.Select(t => $"{t.Gram:0.##}g {t.Karat.ToTurkishLabel()}"))}");
        if (missingGramItems.Count > 0)
            parts.Add($"Gramaj gerekli (eklenmedi): {string.Join(", ", missingGramItems.Distinct())}");

        var confidence = (saleItems.Count + tradeInItems.Count) > 0 ? 0.92 : 0.15;
        var summary = parts.Count > 0
            ? string.Join(" | ", parts)
            : "Komuttan ürün veya gramaj algılanamadı. Örnek: '18.4 gr 14 ayar hurda getirdi, 2 adet 20 gr 22 ayar adana burma + 1 çeyrek alacak'";

        return new ParsedPosCommand(saleItems, tradeInItems, summary, confidence);
    }

    private static (string Name, GoldCategory Cat, PurityKarat Karat, decimal Gram, decimal WorkMilyem) ResolveProductTemplate(
        string clause, AiKnowledgeRule? rule)
    {
        if (rule?.AliasCategory is not null)
        {
            var rCat = rule.AliasCategory.Value;
            var rKarat = rule.AliasKarat ?? (rCat == GoldCategory.KulceGram ? PurityKarat.Ayar24 : rCat == GoldCategory.Taki14K ? PurityKarat.Ayar14 : PurityKarat.Ayar22);
            var rWork = rule.AliasWorkmanshipMilyem ?? 0.018m;
            return (rule.Title, rCat, rKarat, GetFixedPieceGram(clause), rWork);
        }

        if (ContainsAnyWord(clause, "trabzon", "hasir"))
            return ("Trabzon Hasır Bilezik", GoldCategory.BurmaBilezik, PurityKarat.Ayar22, 0m, 0.035m);

        if (ContainsAnyWord(clause, "ajda"))
            return ("Ajda Bilezik", GoldCategory.BurmaBilezik, PurityKarat.Ayar22, 0m, 0.022m);

        if (ContainsAnyWord(clause, "sarnel"))
            return ("Şarnel Bilezik", GoldCategory.BurmaBilezik, PurityKarat.Ayar22, 0m, 0.020m);

        if (ContainsAnyWord(clause, "adana", "burma", "bilezik"))
            return ("Adana Burma Bilezik", GoldCategory.BurmaBilezik, PurityKarat.Ayar22, 0m, 0.018m);

        if (ContainsAnyWord(clause, "gremse") || Regex.IsMatch(clause, @"\biki bucukluk\b"))
            return ("Gremse (İki Buçukluk) Altın", GoldCategory.Sarrafiye, PurityKarat.Ayar22, 17.50m, 0.020m);

        if (ContainsAnyWord(clause, "besibiryerde", "besli"))
            return ("Beşibiryerde (Beşli Ziynet)", GoldCategory.Sarrafiye, PurityKarat.Ayar22, 35.00m, 0.022m);

        if (ContainsAnyWord(clause, "resat", "hamit"))
            return ("Reşat Altını", GoldCategory.Sarrafiye, PurityKarat.Ayar22, 7.20m, 0.030m);

        if (ContainsAnyWord(clause, "ceyrek"))
            return ("Darphane Çeyrek Altın", GoldCategory.Sarrafiye, PurityKarat.Ayar22, 1.75m, 0.025m);

        if (ContainsAnyWord(clause, "yarim"))
            return ("Darphane Yarım Altın", GoldCategory.Sarrafiye, PurityKarat.Ayar22, 3.50m, 0.022m);

        if (ContainsAnyWord(clause, "ata"))
            return ("Ata Lira Cumhuriyet Altını", GoldCategory.Sarrafiye, PurityKarat.Ayar22, 7.21m, 0.022m);

        if (ContainsAnyWord(clause, "tam", "cumhuriyet"))
            return ("Darphane Tam Altın", GoldCategory.Sarrafiye, PurityKarat.Ayar22, 7.00m, 0.020m);

        if (Regex.IsMatch(clause, @"\bgram altin\b"))
            return ("24 Ayar Gram Altın", GoldCategory.KulceGram, PurityKarat.Ayar24, 1.00m, 0.005m);

        if (ContainsAnyWord(clause, "kulce", "has") || Regex.IsMatch(clause, @"\b24 ayar\b"))
            return ("24 Ayar Külçe / Gram Altın", GoldCategory.KulceGram, PurityKarat.Ayar24, 0m, 0.005m);

        if (ContainsAnyWord(clause, "tektas", "yuzuk", "kolye", "kelepce") || Regex.IsMatch(clause, @"\b14 ayar\b"))
            return ("14 Ayar Fantezi Takı", GoldCategory.Taki14K, PurityKarat.Ayar14, 0m, 0.070m);

        return ("22 Ayar Altın Ürün", GoldCategory.BurmaBilezik, PurityKarat.Ayar22, 0m, 0.018m);
    }

    private static decimal GetFixedPieceGram(string clause)
    {
        if (ContainsAnyWord(clause, "gremse") || Regex.IsMatch(clause, @"\biki bucukluk\b")) return 17.50m;
        if (ContainsAnyWord(clause, "besibiryerde", "besli")) return 35.00m;
        if (ContainsAnyWord(clause, "resat", "hamit")) return 7.20m;
        if (ContainsAnyWord(clause, "ceyrek")) return 1.75m;
        if (ContainsAnyWord(clause, "yarim")) return 3.50m;
        if (ContainsAnyWord(clause, "ata")) return 7.21m;
        if (ContainsAnyWord(clause, "tam", "cumhuriyet")) return 7.00m;
        if (Regex.IsMatch(clause, @"\bgram altin\b")) return 1.00m;
        return 0m;
    }

    private static AiKnowledgeRule? FindMatchingAliasRule(string clause, List<AiKnowledgeRule> rules)
    {
        var ordered = rules
            .Where(x => x.AliasCategory.HasValue)
            .OrderByDescending(x => x.Category == AutonomousMemoryService.AutonomousCategory)
            .ThenByDescending(x => x.CreatedAt);

        foreach (var r in ordered)
        {
            var keywords = r.TriggerKeywords.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (keywords.Any(k =>
                {
                    var nk = NormalizeTurkish(k);
                    return !string.IsNullOrWhiteSpace(nk) && Regex.IsMatch(clause, $@"\b{Regex.Escape(nk)}\b");
                }))
            {
                return r;
            }
        }
        return null;
    }

    private static List<string> SplitClauses(string normalized)
    {
        var protectedStr = Regex.Replace(normalized, @"(\d),(\d)", "$1.$2");
        protectedStr = Regex.Replace(protectedStr, @"\s+(?:ve|ile|ayrica)\s+", "|");
        protectedStr = protectedStr.Replace(",", "|").Replace("+", "|").Replace(";", "|");
        return protectedStr.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }

    private static bool ContainsAnyWord(string clause, params string[] words)
    {
        foreach (var w in words)
        {
            if (Regex.IsMatch(clause, $@"\b{Regex.Escape(w)}\b"))
                return true;
        }
        return false;
    }

    private static bool IsPureWorkmanshipClause(string clause)
    {
        return ContainsAnyWord(clause, "iscilik") &&
               !ContainsAnyWord(clause, "burma", "hurda", "ceyrek", "yarim", "tam", "ata", "kulce", "yuzuk", "trabzon", "gram", "gr");
    }

    private static int ExtractQuantity(string clause)
    {
        var m = Regex.Match(clause, @"(\d+)\s*(?:adet|tane|ad\.?|x)\b");
        if (m.Success && int.TryParse(m.Groups[1].Value, out var q) && q > 0) return q;

        // Pattern like "1 ceyrek", "2 yarim", "1 tam", "2 ata"
        var mCoin = Regex.Match(clause, @"\b(\d+)\s*(?:ceyrek|yarim|tam|ata)\b");
        if (mCoin.Success && int.TryParse(mCoin.Groups[1].Value, out var qc) && qc > 0) return qc;

        return 1;
    }

    private static decimal ExtractGram(string clause)
    {
        var m = Regex.Match(clause, @"(\d+(?:[.,]\d+)?)\s*(?:'?(?:ser|sar)\s*)?(?:gr|gram)\b");
        if (m.Success && TryParseDecimal(m.Groups[1].Value, out var g)) return g;
        return 0m;
    }

    private static PurityKarat? ExtractKarat(string clause)
    {
        var m = Regex.Match(clause, @"\b(24|22|18|14|8)\s*(?:ayar|k)\b");
        if (m.Success && int.TryParse(m.Groups[1].Value, out var k))
        {
            return k switch
            {
                24 => PurityKarat.Ayar24,
                22 => PurityKarat.Ayar22,
                18 => PurityKarat.Ayar18,
                14 => PurityKarat.Ayar14,
                8 => PurityKarat.Ayar8,
                _ => null
            };
        }
        return null;
    }

    private static decimal? ExtractWorkmanshipMilyem(string clause)
    {
        var m = Regex.Match(clause, @"(?:iscilik\s*)?(\d+(?:[.,]\d+)?)\s*milyem");
        if (m.Success && TryParseDecimal(m.Groups[1].Value, out var val))
        {
            // User says "18 milyem" meaning 0.018
            return val >= 1m ? val / 1000m : val;
        }
        return null;
    }

    private static decimal? ExtractWorkmanshipTl(string clause)
    {
        var m = Regex.Match(clause, @"iscilik\s*(\d+(?:[.,]\d+)?)\s*tl");
        if (m.Success && TryParseDecimal(m.Groups[1].Value, out var val)) return val;
        return null;
    }

    private static bool TryParseDecimal(string raw, out decimal value)
    {
        return decimal.TryParse(raw.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out value);
    }

    public static string NormalizeTurkish(string text)
    {
        return text.ToLowerInvariant()
            .Replace('ı', 'i')
            .Replace('İ', 'i')
            .Replace('ğ', 'g')
            .Replace('ü', 'u')
            .Replace('ş', 's')
            .Replace('ö', 'o')
            .Replace('ç', 'c');
    }
}

