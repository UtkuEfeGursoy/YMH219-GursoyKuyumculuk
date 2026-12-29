using System.Globalization;
using System.Text.RegularExpressions;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace KuyumcuAI.Core.Infrastructure.AI;

/// <summary>
/// Self-learning memory engine that continuously learns from completed store transactions
/// and natural Turkish preferences spoken/typed by the jeweler, with zero manual forms.
/// </summary>
public sealed record NisaLearningStats(int TotalRules, int AutonomousRules, int TotalTraces, double AvgLatencyMs);

public class AutonomousMemoryService
{
    public const string AutonomousCategory = "OtonomHafiza";

    private const string TitleSalesHabit = "Otonom Öğrenim: Satış ve İşçilik Alışkanlığı";
    private const string TitleScrapBalance = "Otonom Öğrenim: Hurda ve Takas Dengesi";
    private const string TitleCustomerTrend = "Otonom Öğrenim: Müşteri ve Cari Eğilimleri";

    private readonly IDbContextFactory<KuyumcuDbContext> _dbFactory;

    public AutonomousMemoryService(IDbContextFactory<KuyumcuDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public async Task<int> AnalyzeAndLearnFromStoreHistoryAsync(CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);

        var txs = await db.SaleTransactions
            .AsNoTracking()
            .Include(t => t.SaleLines)
            .Include(t => t.TradeInLines)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync(ct);

        var accounts = await db.Accounts.AsNoTracking().ToListAsync(ct);
        var openOrders = await db.CustodialOrders.AsNoTracking().CountAsync(o => o.Status != CustodialStatus.TeslimEdildi, ct);

        int updated = 0;

        // Exclude void/reversal entries (IPT-*) and their corresponding original voided receipts
        var voidedReceiptNos = txs
            .Where(t => t.ReceiptNo.StartsWith("IPT-", StringComparison.OrdinalIgnoreCase) && t.ReceiptNo.Length > 4)
            .Select(t => t.ReceiptNo[4..])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var activeTxs = txs
            .Where(t => !t.ReceiptNo.StartsWith("IPT-", StringComparison.OrdinalIgnoreCase)
                        && !voidedReceiptNos.Contains(t.ReceiptNo))
            .ToList();
        var saleLines = activeTxs.SelectMany(t => t.SaleLines).ToList();
        var tradeInLines = activeTxs.SelectMany(t => t.TradeInLines).ToList();

        if (activeTxs.Count > 0)
        {
            var topCatGroup = saleLines
                .GroupBy(l => l.Category)
                .OrderByDescending(g => g.Sum(x => x.TotalHasWithWorkmanship))
                .FirstOrDefault();

            var topProductGroup = saleLines
                .GroupBy(l => l.ProductName)
                .OrderByDescending(g => g.Sum(x => x.Quantity))
                .FirstOrDefault();

            var totalSaleGram = saleLines.Sum(l => Math.Max(0m, l.Gram * Math.Max(1, l.Quantity)));
            var avgWorkMilyem = totalSaleGram > 0m
                ? saleLines.Sum(l => l.WorkmanshipMilyem * Math.Max(0m, l.Gram * Math.Max(1, l.Quantity))) / totalSaleGram
                : 0m;
            var avgTicketTl = activeTxs.Average(t => Math.Abs(t.TotalTl));

            var salesContent =
                $"Son {activeTxs.Count} aktif işlem analiz edildi. " +
                (topCatGroup is not null
                    ? $"En çok has çıkışı '{topCatGroup.Key.ToTurkishLabel()}' kategorisinde ({topCatGroup.Sum(x => x.TotalHasWithWorkmanship):N2} gr). "
                    : string.Empty) +
                (topProductGroup is not null
                    ? $"En sık satılan ürün: '{topProductGroup.Key}' ({topProductGroup.Sum(x => x.Quantity)} adet). "
                    : string.Empty) +
                $"Gerçekleşen ortalama işçilik: {avgWorkMilyem * 1000m:N1} milyem ({avgWorkMilyem:0.000}). " +
                $"Ortalama fiş hacmi: {avgTicketTl:N0} ₺.";

            await UpsertAutonomousRuleAsync(
                db,
                TitleSalesHabit,
                "en cok satan, ortalama iscilik, satis aliskanligi, analiz, ozet",
                salesContent,
                topCatGroup?.Key,
                null,
                avgWorkMilyem > 0m ? decimal.Round(avgWorkMilyem, 4) : null,
                ct);
            updated++;

            var totalSoldHas = activeTxs.Sum(t => Math.Max(0m, t.TotalSaleHas - t.TotalWorkmanshipHas));
            var totalScrapHas = activeTxs.Sum(t => Math.Max(0m, t.TotalTradeInHas));
            var coveragePct = totalSoldHas > 0m ? (totalScrapHas / totalSoldHas) * 100m : 0m;
            var topScrapKarat = tradeInLines
                .GroupBy(t => t.Karat)
                .OrderByDescending(g => g.Sum(x => x.Gram))
                .FirstOrDefault();

            var scrapContent =
                $"Toplam satılan saf has: {totalSoldHas:N2} gr, geri alınan hurda has: {totalScrapHas:N2} gr " +
                $"(doğal hurda karşılama oranı: %{coveragePct:N1}). " +
                (topScrapKarat is not null
                    ? $"Müşterilerin en sık getirdiği hurda ayarı: {topScrapKarat.Key.ToTurkishLabel()} ({topScrapKarat.Sum(x => x.Gram):N2} gr). "
                    : "Henüz hurda girişi kaydedilmedi. ") +
                (coveragePct < 50m
                    ? "Öneri: Hurda girişi satışın yarısının altında; düzenli toptancı has bağlama kritik önemde."
                    : "Öneri: Doğal hurda geri alımı açık pozisyonu sağlıklı biçimde dengeliyor.");

            await UpsertAutonomousRuleAsync(
                db,
                TitleScrapBalance,
                "hurda dengesi, takas orani, karsilama, ayar, hedge",
                scrapContent,
                null,
                topScrapKarat?.Key,
                null,
                ct);
            updated++;
        }

        var topPay = activeTxs
            .GroupBy(t => string.IsNullOrWhiteSpace(t.PaymentMethod) ? "Diğer" : t.PaymentMethod)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();

        var vipCustomer = activeTxs
            .Where(t => !t.CustomerName.Contains("Perakende", StringComparison.OrdinalIgnoreCase))
            .GroupBy(t => t.CustomerName)
            .OrderByDescending(g => g.Sum(x => Math.Abs(x.TotalTl)))
            .FirstOrDefault();

        var hasReceivable = accounts.Where(a => a.HasBalance > 0).Sum(a => a.HasBalance);
        var hasPayable = accounts.Where(a => a.HasBalance < 0).Sum(a => Math.Abs(a.HasBalance));
        var tlReceivable = accounts.Where(a => a.TlBalance > 0).Sum(a => a.TlBalance);
        var tlPayable = accounts.Where(a => a.TlBalance < 0).Sum(a => Math.Abs(a.TlBalance));

        var custContent =
            $"Kayıtlı cari sayısı: {accounts.Count}, açık emanet/tamir: {openOrders} adet. " +
            (topPay is not null ? $"En yaygın ödeme yöntemi: '{topPay.Key}' ({topPay.Count()} işlem). " : string.Empty) +
            (vipCustomer is not null ? $"En yüksek cirolu müşteri: '{vipCustomer.Key}' ({vipCustomer.Sum(x => Math.Abs(x.TotalTl)):N0} ₺). " : string.Empty) +
            $"Cari özet — Has Alacak: +{hasReceivable:N2} gr / Borç: -{hasPayable:N2} gr | TL Alacak: +{tlReceivable:N0} ₺ / Borç: -{tlPayable:N0} ₺.";

        await UpsertAutonomousRuleAsync(
            db,
            TitleCustomerTrend,
            "musteri egilimi, odeme yontemi, cari ozet, vip, emanet",
            custContent,
            null,
            null,
            null,
            ct);
        updated++;

        await db.SaveChangesAsync(ct);
        return updated;
    }

    public async Task<(bool Learned, string Confirmation, AiKnowledgeRule? Rule)> TryLearnPreferenceFromUtteranceAsync(
        string utterance,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(utterance))
            return (false, string.Empty, null);

        var norm = TurkishJewelryCommandParser.NormalizeTurkish(utterance);
        bool hasMemoryTrigger =
            norm.Contains("unutma") ||
            norm.Contains("aklinda tut") ||
            norm.Contains("bundan sonra") ||
            norm.Contains("her zaman") ||
            norm.Contains("kural olarak") ||
            Regex.IsMatch(norm, @"\biscilig\w*\s+\d+(?:[.,]\d+)?\s*milyem\s+(?:olsun|yap|uygula|kalsin)\b");

        if (!hasMemoryTrigger)
            return (false, string.Empty, null);

        // Extract optional workmanship milyem (skipping purity values >= 500 like 916/585)
        var workMilyem = ExtractWorkmanshipMilyem(norm);

        // Detect product/subject keyword and alias metadata
        var (subject, keyword, cat, karat) = DetectSubject(norm);
        var cleanUtterance = utterance.Trim();
        var title = $"Otonom Tercih: {subject}";

        var content = workMilyem.HasValue
            ? $"{subject} için güncel tercih edilen işçilik {workMilyem.Value * 1000m:0.#} milyem ({workMilyem.Value:0.000}) olarak kaydedildi. Kaynak ifade: \"{cleanUtterance}\""
            : $"Kaydedilen dükkan tercihi: \"{cleanUtterance}\"";

        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var rule = await UpsertAutonomousRuleAsync(db, title, keyword, content, cat, karat, workMilyem, ct);
        await db.SaveChangesAsync(ct);

        var confirm = workMilyem.HasValue
            ? $"Anlaşıldı efendim. {subject} işçiliğini {workMilyem.Value * 1000m:0.#} milyem olarak otonom hafızama kaydettim; bundan sonraki hesaplarda ve sesli eklemelerde otomatik uygulayacağım."
            : $"Anlaşıldı efendim. \"{cleanUtterance}\" bilgisini otonom hafızama kaydettim.";

        return (true, confirm, rule);
    }

    public async Task<(bool Learned, string Confirmation, AiKnowledgeRule? Rule)> TryLearnCorrectionFromUtteranceAsync(
        string utterance,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(utterance))
            return (false, string.Empty, null);

        var norm = TurkishJewelryCommandParser.NormalizeTurkish(utterance);
        bool hasExplicitCorrection =
            norm.Contains("yanlis anladin") ||
            norm.Contains("duzelt") ||
            Regex.IsMatch(norm, @"\bdegil\b.*\b(?:olsun|olacak|yap|uygula)\b") ||
            Regex.IsMatch(norm, @"\b(?:olsun|olacak|yap|uygula)\b.*\bdegil\b");

        bool hasBareNo = Regex.IsMatch(norm, @"\bhayir\b");
        bool hasCartActionVerb = Regex.IsMatch(norm, @"\b(ekle|ekleyin|sat|sepete|sepet|koy|cikart|cikar|kaldir|sil|dus|getir|ac|goster|hesapla)\b");
        bool hasPersistenceIntent = Regex.IsMatch(norm, @"\b(olsun|olacak|kaydet|guncelle|kural|hafiza|unutma|bundan sonra|her zaman)\b");
        bool hasCorrectionContext = Regex.IsMatch(norm, @"\b(olsun|olacak|kaydet|guncelle|uygula|degil|yerine|milyem|kural|hafiza|demek istedim)\b");

        // Do not swallow POS cart commands like "hayır 22 ayar değil 14 ayar ekle" as memory rules
        if (hasCartActionVerb && !hasPersistenceIntent)
            return (false, string.Empty, null);

        bool hasCorrectionTrigger = hasExplicitCorrection || (hasBareNo && hasCorrectionContext);

        if (!hasCorrectionTrigger)
            return (false, string.Empty, null);

        // Handle both prefix negation ("14 ayar değil 22 ayar olsun") and
        // trailing negation ("22 ayar olsun, 14 ayar değil") so rejected values are never saved.
        var targetNorm = ExtractCorrectionTargetSegment(norm);

        var workMilyem = ExtractWorkmanshipMilyem(targetNorm);

        PurityKarat? correctedKarat = null;
        var kMatch = Regex.Match(targetNorm, @"\b(24|22|18|14|8)\s*ayar\b");
        if (kMatch.Success)
        {
            correctedKarat = kMatch.Groups[1].Value switch
            {
                "24" => PurityKarat.Ayar24,
                "22" => PurityKarat.Ayar22,
                "18" => PurityKarat.Ayar18,
                "14" => PurityKarat.Ayar14,
                "8" => PurityKarat.Ayar8,
                _ => null
            };
        }

        if (!workMilyem.HasValue && !correctedKarat.HasValue)
            return (false, string.Empty, null);

        var (subject, keyword, cat, detectedKarat) = DetectSubject(norm);
        var finalKarat = correctedKarat ?? detectedKarat;
        var cleanUtterance = utterance.Trim();
        var title = $"Otonom Tercih: {subject}";

        var parts = new List<string>();
        if (finalKarat.HasValue) parts.Add($"ayar {finalKarat.Value.ToTurkishLabel()}");
        if (workMilyem.HasValue) parts.Add($"işçilik {workMilyem.Value * 1000m:0.#} milyem ({workMilyem.Value:0.000})");

        var content = $"{subject} için kullanıcı düzeltmesiyle güncellendi: {string.Join(", ", parts)}. Kaynak ifade: \"{cleanUtterance}\"";

        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        bool onlyKaratChanged = !workMilyem.HasValue && correctedKarat.HasValue;
        var rule = await UpsertAutonomousRuleAsync(
            db,
            title,
            keyword,
            content,
            cat,
            finalKarat,
            workMilyem,
            ct,
            preserveExistingWorkmanship: onlyKaratChanged);
        db.AiInteractionTraces.Add(new AiInteractionTrace
        {
            CreatedAt = DateTime.Now,
            UserUtterance = cleanUtterance,
            ResolvedAction = "CorrectionLearned",
            EngineUsed = "NISA-Memory",
            LatencyMs = 0,
            Succeeded = true,
            CorrectionNote = $"{subject}: {string.Join(", ", parts)}"
        });
        await db.SaveChangesAsync(ct);

        var confirm = $"Düzeltmeniz için teşekkürler efendim. NİSA hafızasını güncelledim: {subject} için {string.Join(" ve ", parts)} olarak kaydedildi.";
        return (true, confirm, rule);
    }

    public async Task RecordInteractionTraceAsync(
        string utterance,
        string resolvedAction,
        string engineUsed,
        long latencyMs,
        bool succeeded = true,
        string? correctionNote = null,
        CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        db.AiInteractionTraces.Add(new AiInteractionTrace
        {
            CreatedAt = DateTime.Now,
            UserUtterance = utterance.Length > 500 ? utterance[..500] : utterance,
            ResolvedAction = resolvedAction.Length > 120 ? resolvedAction[..120] : resolvedAction,
            EngineUsed = engineUsed.Length > 60 ? engineUsed[..60] : engineUsed,
            LatencyMs = Math.Max(0, latencyMs),
            Succeeded = succeeded,
            CorrectionNote = correctionNote
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<NisaLearningStats> GetLearningStatsAsync(CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var totalRules = await db.AiKnowledgeRules.CountAsync(r => r.IsActive, ct);
        var autonomousRules = await db.AiKnowledgeRules.CountAsync(r => r.IsActive && r.Category == AutonomousCategory, ct);
        var totalTraces = await db.AiInteractionTraces.CountAsync(ct);
        var avgLatency = totalTraces > 0
            ? await db.AiInteractionTraces.AverageAsync(t => (double)t.LatencyMs, ct)
            : 0d;

        return new NisaLearningStats(totalRules, autonomousRules, totalTraces, Math.Round(avgLatency, 1));
    }

    private static string ExtractCorrectionTargetSegment(string norm)
    {
        var degilMatches = Regex.Matches(norm, @"\bdegil\b");
        if (degilMatches.Count == 0)
            return norm;

        var lastDegil = degilMatches[^1];
        var after = norm[(lastDegil.Index + lastDegil.Length)..].Trim();
        var before = norm[..lastDegil.Index].Trim();

        bool afterHasValue = Regex.IsMatch(after, @"\b\d+(?:[.,]\d+)?\s*(?:ayar|milyem)\b");
        if (afterHasValue)
            return after;

        // Trailing negation: e.g. "22 ayar olsun, 14 ayar değil" or "25 milyem olsun 18 milyem değil"
        var trimmedBefore = Regex.Replace(before, @"\b\d+(?:[.,]\d+)?\s*(?:ayar|milyem)\s*$", string.Empty).Trim(' ', ',', ';', '-');
        if (Regex.IsMatch(trimmedBefore, @"\b\d+(?:[.,]\d+)?\s*(?:ayar|milyem)\b"))
            return trimmedBefore;

        return after.Length > 0 ? after : before;
    }

    private static decimal? ExtractWorkmanshipMilyem(string norm)
    {
        foreach (Match m in Regex.Matches(norm, @"(\d+(?:[.,]\d+)?)\s*milyem\b"))
        {
            if (!decimal.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedM) || parsedM <= 0m)
                continue;

            // Ignore purity milyem values (e.g. 995, 916, 750, 585, 333 or 0.916, 0.585)
            var normalized = parsedM >= 1m ? parsedM / 1000m : parsedM;
            if (parsedM >= 500m || normalized >= 0.500m)
                continue;

            return decimal.Round(Math.Clamp(normalized, 0.001m, 0.499m), 4);
        }

        return null;
    }

    private static (string Subject, string Keywords, GoldCategory? Cat, PurityKarat? Karat) DetectSubject(string norm)
    {
        if (norm.Contains("ajda")) return ("Ajda Bilezik", "ajda, ajda bilezik", GoldCategory.BurmaBilezik, PurityKarat.Ayar22);
        if (norm.Contains("trabzon") || norm.Contains("hasir")) return ("Trabzon Hasırı", "trabzon, hasir, mega hasir", GoldCategory.BurmaBilezik, PurityKarat.Ayar22);
        if (norm.Contains("sarnel") || norm.Contains("kibrit")) return ("Şarnel Bilezik", "sarnel, kibrit copu", GoldCategory.BurmaBilezik, PurityKarat.Ayar22);
        if (norm.Contains("halep") || norm.Contains("antep")) return ("Halep Burma Bilezik", "halep burma, halep", GoldCategory.BurmaBilezik, PurityKarat.Ayar22);
        if (norm.Contains("uclu burma") || norm.Contains("3lu burma")) return ("Üçlü Burma Bilezik", "uclu burma, 3lu burma", GoldCategory.BurmaBilezik, PurityKarat.Ayar22);
        if (norm.Contains("mega")) return ("Mega Bilezik", "mega, mega bilezik, mega burma", GoldCategory.BurmaBilezik, PurityKarat.Ayar22);
        if (norm.Contains("adana") || norm.Contains("burma") || norm.Contains("bilezik")) return ("Adana Burma Bilezik", "adana burma, burma, bilezik", GoldCategory.BurmaBilezik, PurityKarat.Ayar22);
        if (norm.Contains("gremse") || norm.Contains("iki bucukluk")) return ("Gremse Altın", "gremse, iki bucukluk", GoldCategory.Sarrafiye, PurityKarat.Ayar22);
        if (norm.Contains("besibiryerde") || norm.Contains("besli")) return ("Beşibiryerde", "besibiryerde, besli", GoldCategory.Sarrafiye, PurityKarat.Ayar22);
        if (norm.Contains("resat") || norm.Contains("hamit")) return ("Reşat Altını", "resat, hamit", GoldCategory.Sarrafiye, PurityKarat.Ayar22);
        if (norm.Contains("ceyrek")) return ("Çeyrek Altın", "ceyrek, kucuk altin", GoldCategory.Sarrafiye, PurityKarat.Ayar22);
        if (norm.Contains("yarim")) return ("Yarım Altın", "yarim, yarim altin", GoldCategory.Sarrafiye, PurityKarat.Ayar22);
        if (Regex.IsMatch(norm, @"\bata\b")) return ("Ata Lira", "ata, ata lira", GoldCategory.Sarrafiye, PurityKarat.Ayar22);
        if (Regex.IsMatch(norm, @"\btam\b") || norm.Contains("ziynet")) return ("Tam Altın", "tam, ziynet", GoldCategory.Sarrafiye, PurityKarat.Ayar22);
        if (norm.Contains("dorika")) return ("Dorika Takı", "dorika, italyan zincir", GoldCategory.Taki14K, PurityKarat.Ayar14);
        if (norm.Contains("su yolu") || norm.Contains("suyolu")) return ("Su Yolu Takı", "su yolu, suyolu", GoldCategory.Taki14K, PurityKarat.Ayar14);
        if (norm.Contains("kelepce")) return ("Kelepçe Bileklik", "kelepce, kelepce bileklik", GoldCategory.Taki14K, PurityKarat.Ayar14);
        if (norm.Contains("tektas") || norm.Contains("baget") || norm.Contains("yuzuk")) return ("14K Yüzük / Tektaş", "tektas, baget, yuzuk", GoldCategory.Taki14K, PurityKarat.Ayar14);
        if (norm.Contains("kulce") || norm.Contains("gram altin")) return ("24K Külçe / Gram", "kulce, gram altin, 24 ayar", GoldCategory.KulceGram, PurityKarat.Ayar24);
        if (norm.Contains("hurda")) return ("Hurda Politikası", "hurda, bozdurma, takas", GoldCategory.HurdaBozdurma, PurityKarat.Ayar14);

        var cleaned = Regex.Replace(norm, @"\b(unutma|aklinda|tut|bundan|sonra|her|zaman|kural|olarak|jarvis|nisa|hayir|degil|duzelt|yanlis|anladin|efendim)\b", " ").Trim();
        var tokens = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => t.Length >= 3).Take(4).ToList();
        var label = tokens.Count > 0 ? CultureInfo.GetCultureInfo("tr-TR").TextInfo.ToTitleCase(string.Join(" ", tokens.Take(3))) : "Genel Dükkan Tercihi";
        var kw = tokens.Count > 0 ? string.Join(", ", tokens) : "tercih, kural";
        return (label, kw, null, null);
    }

    private static async Task<AiKnowledgeRule> UpsertAutonomousRuleAsync(
        KuyumcuDbContext db,
        string title,
        string keywords,
        string content,
        GoldCategory? aliasCat,
        PurityKarat? aliasKarat,
        decimal? aliasWorkMilyem,
        CancellationToken ct,
        bool preserveExistingWorkmanship = false)
    {
        var existing = await db.AiKnowledgeRules
            .FirstOrDefaultAsync(r => r.Title == title, ct);

        if (existing is not null)
        {
            existing.Category = AutonomousCategory;
            existing.TriggerKeywords = keywords;
            existing.Content = content;
            existing.AliasCategory = aliasCat ?? existing.AliasCategory;
            existing.AliasKarat = aliasKarat ?? existing.AliasKarat;
            if (aliasWorkMilyem.HasValue)
                existing.AliasWorkmanshipMilyem = aliasWorkMilyem.Value;
            else if (!preserveExistingWorkmanship)
                existing.AliasWorkmanshipMilyem = null;
            existing.IsActive = true;
            existing.CreatedAt = DateTime.Now;
            return existing;
        }

        var rule = new AiKnowledgeRule
        {
            Title = title,
            Category = AutonomousCategory,
            TriggerKeywords = keywords,
            Content = content,
            AliasCategory = aliasCat,
            AliasKarat = aliasKarat,
            AliasWorkmanshipMilyem = aliasWorkMilyem,
            IsActive = true,
            CreatedAt = DateTime.Now
        };
        db.AiKnowledgeRules.Add(rule);
        return rule;
    }
}
