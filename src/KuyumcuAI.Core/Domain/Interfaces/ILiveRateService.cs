using KuyumcuAI.Core.Domain.Entities;

namespace KuyumcuAI.Core.Domain.Interfaces;

/// <summary>
/// Canlı altın ve döviz kuru servisi için soyutlama arayüzü (Interface / Dependency Inversion).
/// </summary>
public interface ILiveRateService : IDisposable
{
    event Action? OnRatesUpdated;
    bool IsLiveApiConnected { get; }
    string LastSyncLabel { get; }
    string LastError { get; }
    DateTime? LastApiSyncTime { get; }

    Task<List<GoldRate>> GetRatesAsync(bool forceRefresh = false);
    Task<bool> FetchLiveRatesFromApiAsync(CancellationToken ct = default);
    void StartAutoRefresh(TimeSpan? interval = null);
    void StopAutoRefresh();
}
