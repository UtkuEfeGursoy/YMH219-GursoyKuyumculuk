using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Infrastructure.AI;
using KuyumcuAI.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace KuyumcuAI.Core.OpenNisa.Learning;

public sealed record OptimizationReport(
    int AnalyzedTraces,
    int DistinctIntents,
    double AvgLatencyMs,
    double SuccessRatePct,
    string TopIntent,
    string Summary);

/// <summary>
/// OpenNİSA Learning &amp; Trace Optimizer primitive: inspects recorded
/// AiInteractionTraces, computes efficiency metrics, and persists an
/// autonomous optimization summary back into OtonomHafiza.
/// </summary>
public sealed class NisaTraceOptimizer
{
    public const string OptimizationRuleTitle = "Otonom Öğrenim: OpenNİSA Trace Optimizasyonu";

    public async Task<OptimizationReport> OptimizeFromTracesAsync(
        IDbContextFactory<KuyumcuDbContext> dbFactory,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var traces = await db.AiInteractionTraces
            .AsNoTracking()
            .OrderByDescending(t => t.CreatedAt)
            .Take(200)
            .ToListAsync(ct);

        if (traces.Count == 0)
        {
            return new OptimizationReport(
                0, 0, 0, 100, "Yok",
                "Henüz optimize edilecek etkileşim izi birikmedi. Komut verdikçe NİSA kendini iyileştirecektir.");
        }

        var distinctIntents = traces
            .Select(t => t.ResolvedAction)
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        var topGroup = traces
            .Where(t => !string.IsNullOrWhiteSpace(t.ResolvedAction))
            .GroupBy(t => t.ResolvedAction, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();

        var topIntent = topGroup?.Key ?? "Genel";
        var avgLatency = Math.Round(traces.Average(t => (double)t.LatencyMs), 1);
        var successRate = Math.Round(traces.Count(t => t.Succeeded) * 100.0 / traces.Count, 1);
        var corrections = traces.Count(t => !string.IsNullOrWhiteSpace(t.CorrectionNote));

        var summary =
            $"Son {traces.Count} etkileşim izi optimize edildi. " +
            $"Başarı oranı: %{successRate:0.#}, ortalama yanıt süresi: {avgLatency:0.#} ms, " +
            $"farklı niyet sayısı: {distinctIntents}, kullanıcı düzeltmesi: {corrections}. " +
            $"En sık kullanılan araç: '{topIntent}' ({topGroup?.Count() ?? 0} kez).";

        var existing = await db.AiKnowledgeRules
            .FirstOrDefaultAsync(r => r.Title == OptimizationRuleTitle, ct);

        if (existing is not null)
        {
            existing.Category = AutonomousMemoryService.AutonomousCategory;
            existing.TriggerKeywords = "optimizasyon, trace, iz, performans, nisa";
            existing.Content = summary;
            existing.IsActive = true;
            existing.CreatedAt = DateTime.Now;
        }
        else
        {
            db.AiKnowledgeRules.Add(new AiKnowledgeRule
            {
                Title = OptimizationRuleTitle,
                Category = AutonomousMemoryService.AutonomousCategory,
                TriggerKeywords = "optimizasyon, trace, iz, performans, nisa",
                Content = summary,
                IsActive = true,
                CreatedAt = DateTime.Now
            });
        }

        await db.SaveChangesAsync(ct);
        return new OptimizationReport(traces.Count, distinctIntents, avgLatency, successRate, topIntent, summary);
    }
}
