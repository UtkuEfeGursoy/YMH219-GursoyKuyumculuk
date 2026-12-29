using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Interfaces;
using KuyumcuAI.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace KuyumcuAI.Core.Infrastructure.Rates;

public record ParsedApiRate(string Code, decimal BuyPrice, decimal SellPrice, decimal ChangePercent = 0m);

public class LiveRateService : ILiveRateService
{
    private const string TruncgilV4BaseUrl = "https://finans.truncgil.com/v4/today.json";
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");

    private readonly IDbContextFactory<KuyumcuDbContext> _dbFactory;
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly object _lock = new();
    private readonly object _lifecycleLock = new();
    private readonly SemaphoreSlim _fetchGate = new(1, 1);
    private List<GoldRate> _cached = new();
    private long _cachedAtUtcTicks;
    private long _cacheVersion;
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(30);
    private CancellationTokenSource? _autoRefreshCts;
    private Task? _autoRefreshTask;
    private int _pendingBackgroundTasks;
    private int _activeOps;
    private int _resourcesDisposed;
    private volatile bool _stopComplete;
    private volatile bool _disposed;

    private volatile bool _isLiveApiConnected;
    private volatile string _lastSyncLabel = "Canlı Kur Bağlanıyor...";
    private volatile string _lastError = string.Empty;
    private volatile string _apiUpdateDate = "";
    private long _lastApiSyncTicks;
    private int _disposeState;

    public event Action? OnRatesUpdated;
    public bool IsLiveApiConnected { get => _isLiveApiConnected; private set => _isLiveApiConnected = value; }
    public string LastSyncLabel { get => _lastSyncLabel; private set => _lastSyncLabel = value; }
    public string LastError { get => _lastError; private set => _lastError = value; }
    public string ApiUpdateDate { get => _apiUpdateDate; private set => _apiUpdateDate = value; }
    public DateTime? LastApiSyncTime
    {
        get
        {
            var ticks = Interlocked.Read(ref _lastApiSyncTicks);
            return ticks > 0 ? new DateTime(ticks, DateTimeKind.Utc) : null;
        }
        private set => Interlocked.Exchange(ref _lastApiSyncTicks, value?.ToUniversalTime().Ticks ?? 0L);
    }
    public ConcurrentDictionary<string, decimal> ChangePercents { get; } = new();

    public LiveRateService(IDbContextFactory<KuyumcuDbContext> dbFactory, HttpClient? http = null)
    {
        _dbFactory = dbFactory;
        if (http is null)
        {
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            _ownsHttp = true;
        }
        else
        {
            _http = http;
            _ownsHttp = false;
        }
    }

    public void StartAutoRefresh(TimeSpan? interval = null)
    {
        if (_disposed) return;
        StopAutoRefresh();
        var period = interval ?? TimeSpan.FromSeconds(5);
        var cts = new CancellationTokenSource();
        var ct = cts.Token;

        lock (_lifecycleLock)
        {
            if (_disposed)
            {
                cts.Dispose();
                return;
            }
            Interlocked.Increment(ref _pendingBackgroundTasks);
            _autoRefreshCts = cts;
            _autoRefreshTask = Task.Run(async () =>
            {
                try
                {
                    await RunAutoRefreshTickAsync(ct);

                    using var timer = new PeriodicTimer(period);
                    while (await timer.WaitForNextTickAsync(ct))
                    {
                        await RunAutoRefreshTickAsync(ct);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    // Normal shutdown
                }
                catch (Exception ex)
                {
                    MarkOffline($"Otomatik kur yenileme hatası: {ex.Message}");
                }
            }, CancellationToken.None);
        }
    }

    private async Task RunAutoRefreshTickAsync(CancellationToken ct)
    {
        try
        {
            await FetchLiveRatesFromApiAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            MarkOffline($"Kur yenileme zaman aşımı: {ex.Message}");
        }
        catch (Exception ex)
        {
            MarkOffline($"Kur yenileme hatası: {ex.Message}");
        }
    }

    public void StopAutoRefresh()
    {
        CancellationTokenSource? cts;
        Task? task;
        lock (_lifecycleLock)
        {
            cts = _autoRefreshCts;
            task = _autoRefreshTask;
            _autoRefreshCts = null;
            _autoRefreshTask = null;
        }

        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException ex)
            {
                LastError = $"Kur zamanlayıcı iptal uyarısı: {ex.Message}";
            }
        }

        if (task is null)
        {
            SafeDisposeCts(cts);
            return;
        }

        // Never block the caller/UI thread waiting for an in-flight HTTP request to unwind
        if (task.IsCompleted)
        {
            SafeDisposeCts(cts);
            Interlocked.Decrement(ref _pendingBackgroundTasks);
        }
        else
        {
            task.ContinueWith(t =>
            {
                if (t.IsFaulted && t.Exception is not null)
                {
                    var nonCanceled = t.Exception.Flatten().InnerExceptions
                        .FirstOrDefault(e => e is not OperationCanceledException);
                    if (nonCanceled is not null)
                        LastError = $"Kur yenileme durdurma hatası: {nonCanceled.Message}";
                }
                SafeDisposeCts(cts);
                Interlocked.Decrement(ref _pendingBackgroundTasks);
                if (_disposed)
                    TryDisposeResources();
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    private void SafeDisposeCts(CancellationTokenSource? cts)
    {
        if (cts is null) return;
        try
        {
            cts.Dispose();
        }
        catch (ObjectDisposedException ex)
        {
            LastError = $"CTS kapatma uyarısı: {ex.Message}";
        }
    }

    private void TryDisposeResources()
    {
        if (!_disposed || !_stopComplete)
            return;
        if (Volatile.Read(ref _pendingBackgroundTasks) != 0 || Volatile.Read(ref _activeOps) != 0)
            return;
        if (Interlocked.Exchange(ref _resourcesDisposed, 1) != 0)
            return;

        if (_ownsHttp)
        {
            try { _http.Dispose(); }
            catch (ObjectDisposedException ex) { LastError = ex.Message; }
        }

        try { _fetchGate.Dispose(); }
        catch (ObjectDisposedException ex) { LastError = ex.Message; }
    }

    public async Task<bool> FetchLiveRatesFromApiAsync(CancellationToken ct = default)
    {
        Interlocked.Increment(ref _activeOps);
        bool notifyUpdated = false;
        bool result = false;
        bool gateAcquired = false;
        try
        {
            if (_disposed) return false;
            gateAcquired = await _fetchGate.WaitAsync(0, ct);
            if (!gateAcquired)
                return false;

            if (_disposed) return false;

            var url = $"{TruncgilV4BaseUrl}?_={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", "AtelierGoldPOS/1.0");
            req.Headers.TryAddWithoutValidation("Cache-Control", "no-cache, no-store");
            req.Headers.TryAddWithoutValidation("Pragma", "no-cache");

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(4));

            using var resp = await _http.SendAsync(req, cts.Token);
            if (!resp.IsSuccessStatusCode)
            {
                notifyUpdated = MarkOfflineCore($"Kur API HTTP hatası: {(int)resp.StatusCode} {resp.ReasonPhrase}".Trim());
            }
            else
            {
                var json = await resp.Content.ReadAsStringAsync(cts.Token);
                var parsed = ParseTruncgilJson(json, out var apiDate);
                if (parsed.Count == 0)
                {
                    notifyUpdated = MarkOfflineCore("Kur API yanıtından geçerli kur verisi ayrıştırılamadı.");
                }
                else
                {
                    bool anyValueChanged = !IsLiveApiConnected;
                    bool dbDirty = false;
                    int appliedCount = 0;
                    await using var db = await _dbFactory.CreateDbContextAsync(ct);
                    var existing = await db.GoldRates.ToListAsync(ct);
                    foreach (var item in parsed)
                    {
                        if (item.BuyPrice <= 0m || item.SellPrice <= 0m || item.BuyPrice > item.SellPrice)
                            continue;

                        var entity = existing.FirstOrDefault(r => r.Code == item.Code);
                        if (entity is null) continue;

                        var nextBuy = decimal.Round(item.BuyPrice, 2);
                        var nextSell = decimal.Round(item.SellPrice, 2);

                        // Circuit breaker once connected: reject >15% anomalous single-tick spikes on buy or sell
                        if (IsLiveApiConnected &&
                            ((entity.SellPrice > 0m && Math.Abs(nextSell - entity.SellPrice) / entity.SellPrice > 0.15m) ||
                             (entity.BuyPrice > 0m && Math.Abs(nextBuy - entity.BuyPrice) / entity.BuyPrice > 0.15m)))
                        {
                            continue;
                        }

                        var nextSpread = nextBuy > 0m
                            ? decimal.Round((nextSell - nextBuy) / nextBuy * 100m, 2)
                            : 0m;

                        ChangePercents[item.Code] = item.ChangePercent;
                        if (entity.BuyPrice != nextBuy || entity.SellPrice != nextSell || entity.SpreadPercent != nextSpread)
                        {
                            if (entity.BuyPrice != nextBuy || entity.SellPrice != nextSell)
                                anyValueChanged = true;

                            entity.BuyPrice = nextBuy;
                            entity.SellPrice = nextSell;
                            entity.SpreadPercent = nextSpread;
                            entity.UpdatedAt = DateTime.UtcNow;
                            dbDirty = true;
                        }
                        appliedCount++;
                    }

                    if (appliedCount == 0)
                    {
                        notifyUpdated = MarkOfflineCore("Kur API verileri yerel kur tanımlarıyla eşleşmedi veya devre kesici tarafından reddedildi.");
                    }
                    else
                    {
                        if (dbDirty)
                            await db.SaveChangesAsync(ct);

                        SetCachedRates(existing);

                        var syncedAtUtc = DateTime.UtcNow;
                        IsLiveApiConnected = true;
                        ApiUpdateDate = apiDate;
                        LastApiSyncTime = syncedAtUtc;
                        LastSyncLabel = $"CANLI · {syncedAtUtc.ToLocalTime():HH:mm:ss}";
                        LastError = string.Empty;
                        notifyUpdated = anyValueChanged;
                        result = true;
                    }
                }
            }
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            notifyUpdated = MarkOfflineCore($"Kur isteği zaman aşımına uğradı: {ex.Message}");
            result = false;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            notifyUpdated = MarkOfflineCore(ex.Message);
            result = false;
        }
        finally
        {
            if (gateAcquired)
            {
                try { _fetchGate.Release(); }
                catch (ObjectDisposedException ex) { LastError = ex.Message; }
            }
            Interlocked.Decrement(ref _activeOps);
            if (_disposed)
                TryDisposeResources();
        }

        if (notifyUpdated)
            InvokeRatesUpdated();

        return result;
    }

    private void InvokeRatesUpdated()
    {
        var handler = OnRatesUpdated;
        if (handler is null) return;

        foreach (var subscriber in handler.GetInvocationList())
        {
            try
            {
                ((Action)subscriber)();
            }
            catch (Exception ex)
            {
                LastError = $"Kur güncelleme abonesi hatası: {ex.Message}";
            }
        }
    }

    private bool MarkOfflineCore(string? errorMessage = null)
    {
        var previousError = LastError;
        var nextError = errorMessage ?? previousError;
        LastError = nextError;
        bool wasConnected = IsLiveApiConnected;
        IsLiveApiConnected = false;
        LastSyncLabel = LastApiSyncTime.HasValue
            ? $"Son Kur · {LastApiSyncTime.Value.ToLocalTime():HH:mm:ss}"
            : "Çevrimdışı · Kayıtlı Kur";
        return wasConnected || !string.Equals(previousError, nextError, StringComparison.Ordinal);
    }

    private void MarkOffline(string? errorMessage = null)
    {
        if (MarkOfflineCore(errorMessage))
            InvokeRatesUpdated();
    }

    public static List<ParsedApiRate> ParseTruncgilJson(string json)
        => ParseTruncgilJson(json, out _);

    public static List<ParsedApiRate> ParseTruncgilJson(string json, out string updateDate)
    {
        updateDate = string.Empty;
        var results = new List<ParsedApiRate>();
        if (string.IsNullOrWhiteSpace(json)) return results;

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (root.TryGetProperty("Update_Date", out var ud) && ud.ValueKind == JsonValueKind.String)
            updateDate = ud.GetString() ?? string.Empty;

        // Supports both truncgil v4 keys (HAS, YIA, Buying/Selling) and v3 keys (gram-has-altin, Alış/Satış)
        var map = new (string[] ApiKeys, string Code)[]
        {
            (new[] { "HAS", "gram-has-altin", "GRA", "gram-altin" }, "HAS"),
            (new[] { "YIA", "22-ayar-bilezik" }, "AYAR22"),
            (new[] { "14AYARALTIN", "14-ayar-altin" }, "AYAR14"),
            (new[] { "CEYREKALTIN", "ceyrek-altin" }, "CEYREK"),
            (new[] { "YARIMALTIN", "yarim-altin" }, "YARIM"),
            (new[] { "TAMALTIN", "tam-altin" }, "TAM"),
            (new[] { "ATAALTIN", "ata-altin" }, "ATA"),
            (new[] { "USD" }, "USD"),
            (new[] { "EUR" }, "EUR")
        };

        foreach (var (apiKeys, code) in map)
        {
            foreach (var key in apiKeys)
            {
                if (!root.TryGetProperty(key, out var node) || node.ValueKind != JsonValueKind.Object)
                    continue;

                var buy = TryReadDecimal(node, "Buying") ?? TryReadDecimal(node, "Alış") ?? TryReadDecimal(node, "Alis");
                var sell = TryReadDecimal(node, "Selling") ?? TryReadDecimal(node, "Satış") ?? TryReadDecimal(node, "Satis");
                var chg = TryReadDecimal(node, "Change") ?? TryReadChangePercent(node, "Change") ?? TryReadChangePercent(node, "Değişim") ?? 0m;

                if (buy.HasValue && sell.HasValue && buy.Value > 0m && sell.Value > 0m && buy.Value <= sell.Value)
                {
                    results.Add(new ParsedApiRate(code, buy.Value, sell.Value, chg));
                    break;
                }
            }
        }

        return results;
    }

    private static decimal? TryReadDecimal(JsonElement obj, string propName)
    {
        if (!obj.TryGetProperty(propName, out var prop)) return null;
        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDecimal(out var num)) return num;
        if (prop.ValueKind == JsonValueKind.String)
        {
            var raw = prop.GetString()?.Trim();
            if (string.IsNullOrEmpty(raw)) return null;

            // If dot decimal without comma (e.g. "6093.33", "51.1934"), parse invariant first so TrCulture doesn't multiply by 100
            if (raw.Contains('.') && !raw.Contains(','))
            {
                var lastDot = raw.LastIndexOf('.');
                var fracLen = raw.Length - lastDot - 1;
                if (fracLen is >= 1 and <= 4 &&
                    decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var invVal))
                {
                    return invVal;
                }
            }

            if (decimal.TryParse(raw, NumberStyles.Number, TrCulture, out var val))
                return val;
        }
        return null;
    }

    private static decimal? TryReadChangePercent(JsonElement obj, string propName)
    {
        if (!obj.TryGetProperty(propName, out var prop) || prop.ValueKind != JsonValueKind.String) return null;
        var raw = prop.GetString()?.Replace("%", "").Trim();
        if (string.IsNullOrEmpty(raw)) return null;
        if (raw.Contains('.') && !raw.Contains(',') &&
            decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var invVal))
        {
            return invVal;
        }
        return decimal.TryParse(raw, NumberStyles.Number, TrCulture, out var val) ? val : null;
    }

    private void SetCachedRates(IEnumerable<GoldRate> rates)
    {
        var snapshot = rates.OrderBy(r => r.Id).Select(CloneRate).ToList();
        lock (_lock)
        {
            _cached = snapshot;
            Interlocked.Exchange(ref _cachedAtUtcTicks, DateTime.UtcNow.Ticks);
            Interlocked.Increment(ref _cacheVersion);
        }
    }

    public async Task<List<GoldRate>> GetRatesAsync(bool forceRefresh = false)
    {
        if (!forceRefresh)
        {
            var cachedAt = Interlocked.Read(ref _cachedAtUtcTicks);
            var isFresh = cachedAt > 0 && (DateTime.UtcNow.Ticks - cachedAt) <= CacheTtl.Ticks;
            if (isFresh)
            {
                lock (_lock)
                {
                    if (_cached.Count > 0)
                        return _cached.Select(CloneRate).ToList();
                }
            }
        }

        var observedVersion = Interlocked.Read(ref _cacheVersion);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var list = await db.GoldRates.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
        lock (_lock)
        {
            if (forceRefresh || Interlocked.Read(ref _cacheVersion) == observedVersion)
            {
                _cached = list.Select(CloneRate).ToList();
                Interlocked.Exchange(ref _cachedAtUtcTicks, DateTime.UtcNow.Ticks);
                Interlocked.Increment(ref _cacheVersion);
            }
        }
        return list.Select(CloneRate).ToList();
    }

    public async Task<GoldRate?> GetRateAsync(string code)
    {
        var rates = await GetRatesAsync();
        return rates.FirstOrDefault(r => string.Equals(r.Code, code, StringComparison.OrdinalIgnoreCase));
    }

    public async Task UpdateRateAsync(string code, decimal buyPrice, decimal sellPrice)
    {
        if (buyPrice <= 0m || sellPrice <= 0m || buyPrice > sellPrice)
            throw new ArgumentOutOfRangeException(nameof(buyPrice), "Alış ve satış kurları pozitif ve alış <= satış olmalıdır.");

        Interlocked.Increment(ref _activeOps);
        bool changed = false;
        bool gateAcquired = false;
        try
        {
            if (_disposed) return;

            await _fetchGate.WaitAsync();
            gateAcquired = true;
            if (_disposed) return;

            await using var db = await _dbFactory.CreateDbContextAsync();
            var rate = await db.GoldRates.FirstOrDefaultAsync(r => r.Code == code);
            if (rate is null) return;

            var nextBuy = decimal.Round(buyPrice, 2);
            var nextSell = decimal.Round(sellPrice, 2);
            var nextSpread = nextBuy > 0m ? decimal.Round((nextSell - nextBuy) / nextBuy * 100m, 2) : 0m;

            if (rate.BuyPrice == nextBuy && rate.SellPrice == nextSell && rate.SpreadPercent == nextSpread)
                return;

            rate.BuyPrice = nextBuy;
            rate.SellPrice = nextSell;
            rate.SpreadPercent = nextSpread;
            rate.UpdatedAt = DateTime.UtcNow;

            await db.SaveChangesAsync();
            lock (_lock)
            {
                if (_cached.Count > 0)
                {
                    var idx = _cached.FindIndex(r => r.Code == rate.Code);
                    if (idx >= 0)
                        _cached[idx] = CloneRate(rate);
                    else
                        _cached.Add(CloneRate(rate));
                    _cached = _cached.OrderBy(r => r.Id).ToList();
                    Interlocked.Exchange(ref _cachedAtUtcTicks, DateTime.UtcNow.Ticks);
                }
                Interlocked.Increment(ref _cacheVersion);
            }
            changed = true;
        }
        finally
        {
            if (gateAcquired)
            {
                try { _fetchGate.Release(); }
                catch (ObjectDisposedException ex) { LastError = ex.Message; }
            }
            Interlocked.Decrement(ref _activeOps);
            if (_disposed)
                TryDisposeResources();
        }

        if (changed)
            InvokeRatesUpdated();
    }

    private static GoldRate CloneRate(GoldRate r) => new()
    {
        Id = r.Id,
        Code = r.Code,
        DisplayName = r.DisplayName,
        BuyPrice = r.BuyPrice,
        SellPrice = r.SellPrice,
        SpreadPercent = r.SpreadPercent,
        UpdatedAt = r.UpdatedAt
    };

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposeState, 1) != 0) return;
        _disposed = true;
        StopAutoRefresh();
        _stopComplete = true;
        TryDisposeResources();
    }
}
