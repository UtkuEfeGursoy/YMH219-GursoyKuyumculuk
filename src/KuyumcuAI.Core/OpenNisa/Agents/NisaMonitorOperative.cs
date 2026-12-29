using System.Diagnostics;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Domain.Services;
using KuyumcuAI.Core.Infrastructure.AI;
using KuyumcuAI.Core.Infrastructure.Persistence;
using KuyumcuAI.Core.Infrastructure.Rates;
using Microsoft.EntityFrameworkCore;

namespace KuyumcuAI.Core.OpenNisa.Agents;

public sealed record OperativeAlert(DateTime CreatedAt, string Severity, string Category, string Message);

/// <summary>
/// OpenNİSA Continuous Monitor Operative (7/24 Kuyumcu Gözcüsü):
/// periodically watches gold price spikes, open has risk, critical inventory,
/// and due custodial/repair orders without flooding the UI.
/// </summary>
public sealed class NisaMonitorOperative : IDisposable
{
    private const int MaxRecentAlerts = 25;
    private static readonly TimeSpan DedupCooldown = TimeSpan.FromMinutes(10);

    private readonly IDbContextFactory<KuyumcuDbContext> _dbFactory;
    private readonly LiveRateService _rateService;
    private readonly HedgeAnalyzer _hedgeAnalyzer;

    private readonly object _lock = new();
    private readonly List<OperativeAlert> _recentAlerts = new();
    private readonly Dictionary<string, DateTime> _lastEmittedByKey = new(StringComparer.OrdinalIgnoreCase);

    private decimal? _lastObservedHasSell;
    private System.Threading.Timer? _timer;
    private int _scanning;
    private bool _disposed;

    public event Action<OperativeAlert>? AlertRaised;

    public NisaMonitorOperative(
        IDbContextFactory<KuyumcuDbContext> dbFactory,
        LiveRateService rateService,
        HedgeAnalyzer hedgeAnalyzer)
    {
        _dbFactory = dbFactory;
        _rateService = rateService;
        _hedgeAnalyzer = hedgeAnalyzer;
    }

    public IReadOnlyList<OperativeAlert> RecentAlerts
    {
        get
        {
            lock (_lock) return _recentAlerts.ToList();
        }
    }

    public void StartMonitoring(TimeSpan interval)
    {
        if (_disposed) return;
        _timer?.Dispose();
        _timer = new System.Threading.Timer(
            _ => _ = RunScheduledScanAsync(),
            null,
            TimeSpan.FromSeconds(5),
            interval);
    }

    public void StopMonitoring()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private async Task RunScheduledScanAsync()
    {
        if (_disposed || Interlocked.Exchange(ref _scanning, 1) == 1) return;
        try
        {
            await EvaluateStoreRisksAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NisaMonitorOperative] Scheduled scan failed: {ex.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _scanning, 0);
        }
    }

    public async Task<IReadOnlyList<OperativeAlert>> EvaluateStoreRisksAsync(
        decimal? overrideHasSell = null,
        bool bypassCooldown = false,
        CancellationToken ct = default)
    {
        var raised = new List<OperativeAlert>();
        var now = DateTime.Now;

        decimal hasSell;
        if (overrideHasSell.HasValue && overrideHasSell.Value > 0m)
        {
            hasSell = overrideHasSell.Value;
        }
        else
        {
            var rate = await _rateService.GetRateAsync("HAS");
            hasSell = rate?.SellPrice ?? 0m;
        }

        // 1. Sudden HAS rate jump/drop >= 1.5%
        if (hasSell > 0m)
        {
            decimal? prevHas;
            lock (_lock)
            {
                prevHas = _lastObservedHasSell;
                _lastObservedHasSell = hasSell;
            }

            if (prevHas.HasValue && prevHas.Value > 0m)
            {
                var pct = Math.Abs(hasSell - prevHas.Value) / prevHas.Value * 100m;
                if (pct >= 1.5m)
                {
                    var dir = hasSell > prevHas.Value ? "yükseldi" : "düştü";
                    TryEmit(
                        "rate-spike",
                        new OperativeAlert(now, "KRİTİK", "Kur Sıçraması",
                            $"Has altın %{pct:0.0} {dir} ({prevHas.Value:N0} → {hasSell:N0} ₺). Açık işlemleri kontrol edin."),
                        bypassCooldown,
                        raised);
                }
            }
        }

        await using var db = await _dbFactory.CreateDbContextAsync(ct);

        // 2. Critical stock products
        var lowStockCount = await db.Products.AsNoTracking()
            .CountAsync(p => p.IsActive && p.StockQuantity <= p.CriticalStockLevel, ct);
        if (lowStockCount > 0)
        {
            TryEmit(
                "low-stock",
                new OperativeAlert(now, "UYARI", "Kritik Stok",
                    $"{lowStockCount} aktif ürün kritik stok seviyesinde veya altında."),
                bypassCooldown,
                raised);
        }

        // 3. Due or overdue custodial / repair orders
        var dueCount = await db.CustodialOrders.AsNoTracking()
            .CountAsync(o => o.Status != CustodialStatus.TeslimEdildi && o.DueDate.Date <= DateTime.Today, ct);
        if (dueCount > 0)
        {
            TryEmit(
                "due-custodial",
                new OperativeAlert(now, "UYARI", "Emanet Termini",
                    $"Teslim tarihi bugün veya geçmiş olan {dueCount} emanet/tamir kaydı bekliyor."),
                bypassCooldown,
                raised);
        }

        // 4. 7-day open HAS exposure >= CriticalOpenHasGrams (exclude IPT-* reversals and their original voided receipts)
        var since = DateTime.Today.AddDays(-7);
        var windowTxs = await db.SaleTransactions.AsNoTracking()
            .Where(t => t.CreatedAt >= since)
            .ToListAsync(ct);
        var voidedReceiptNos = windowTxs
            .Where(t => t.ReceiptNo.StartsWith("IPT-", StringComparison.OrdinalIgnoreCase) && t.ReceiptNo.Length > 4)
            .Select(t => t.ReceiptNo[4..])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var recentTxs = windowTxs
            .Where(t => !t.ReceiptNo.StartsWith("IPT-", StringComparison.OrdinalIgnoreCase)
                        && !voidedReceiptNos.Contains(t.ReceiptNo))
            .ToList();
        if (recentTxs.Count > 0 && hasSell > 0m)
        {
            var hedge = _hedgeAnalyzer.Analyze(recentTxs, hasSell);
            if (Math.Abs(hedge.NetOpenHasPosition) >= MasterJewelryCorpus.CriticalOpenHasGrams)
            {
                TryEmit(
                    "has-exposure",
                    new OperativeAlert(now, "KRİTİK", "Açık Has Riski",
                        $"Son 7 günlük net has pozisyonu {hedge.NetOpenHasPosition:+0.00;-0.00;0.00} gr ({hedge.Headline}). Has bağlama önerilir."),
                    bypassCooldown,
                    raised);
            }
        }

        return raised;
    }

    private void TryEmit(string key, OperativeAlert alert, bool bypassCooldown, List<OperativeAlert> batch)
    {
        lock (_lock)
        {
            if (!bypassCooldown &&
                _lastEmittedByKey.TryGetValue(key, out var last) &&
                (alert.CreatedAt - last) < DedupCooldown)
            {
                return;
            }
            _lastEmittedByKey[key] = alert.CreatedAt;
            _recentAlerts.Insert(0, alert);
            if (_recentAlerts.Count > MaxRecentAlerts)
                _recentAlerts.RemoveRange(MaxRecentAlerts, _recentAlerts.Count - MaxRecentAlerts);
        }

        batch.Add(alert);
        AlertRaised?.Invoke(alert);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopMonitoring();
    }
}
