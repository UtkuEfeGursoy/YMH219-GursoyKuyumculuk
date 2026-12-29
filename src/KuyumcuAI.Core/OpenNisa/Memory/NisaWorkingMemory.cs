using System.Text;
using System.Text.RegularExpressions;
using KuyumcuAI.Core.Infrastructure.AI;

namespace KuyumcuAI.Core.OpenNisa.Memory;

public sealed record NisaTurn(string UserText, string AssistantSummary, string ToolUsed, DateTime TimestampUtc);

/// <summary>
/// OpenNİSA Memory ("Second Brain") layer: holds rolling working context,
/// resolves Turkish coreferences ("onun bakiyesi", "onu sepete ekle"),
/// and produces compressed prompt summaries.
/// </summary>
public sealed class NisaWorkingMemory
{
    private const int MaxTurns = 10;
    private static readonly TimeSpan ContextTtl = TimeSpan.FromMinutes(30);
    private readonly object _lock = new();
    private readonly List<NisaTurn> _turns = new();
    private DateTime _lastUpdatedUtc = DateTime.MinValue;

    public string? LastCustomerName { get; private set; }
    public string? LastProductQuery { get; private set; }
    public string? LastCategory { get; private set; }
    public decimal? LastCalculatedTl { get; private set; }

    public IReadOnlyList<NisaTurn> RecentTurns
    {
        get
        {
            lock (_lock)
            {
                PruneExpired_NoLock(DateTime.UtcNow);
                return _turns.ToList();
            }
        }
    }

    public void RecordTurn(
        string userText,
        string assistantSummary,
        string toolUsed,
        string? customerName = null,
        string? productQuery = null,
        string? category = null,
        decimal? calculatedTl = null)
    {
        lock (_lock)
        {
            var now = DateTime.UtcNow;
            PruneExpired_NoLock(now);

            _turns.Add(new NisaTurn(userText, assistantSummary, toolUsed, now));
            if (_turns.Count > MaxTurns)
                _turns.RemoveRange(0, _turns.Count - MaxTurns);

            _lastUpdatedUtc = now;
            if (!string.IsNullOrWhiteSpace(customerName)) LastCustomerName = customerName.Trim();
            if (!string.IsNullOrWhiteSpace(productQuery)) LastProductQuery = productQuery.Trim();
            if (!string.IsNullOrWhiteSpace(category)) LastCategory = category.Trim();
            if (calculatedTl.HasValue) LastCalculatedTl = calculatedTl.Value;
        }
    }

    public string ResolveCoreferences(string utterance)
    {
        if (string.IsNullOrWhiteSpace(utterance)) return utterance;
        var norm = TurkishJewelryCommandParser.NormalizeTurkish(utterance);

        string? customer;
        string? product;
        lock (_lock)
        {
            PruneExpired_NoLock(DateTime.UtcNow);
            customer = LastCustomerName;
            product = LastProductQuery;
        }

        var resolved = utterance.Trim();

        // Customer pronoun resolution
        if (!string.IsNullOrWhiteSpace(customer))
        {
            if (Regex.IsMatch(norm, @"\b(onun|ona|bu musteri|bu musterinin|bu cari|bu carinin)\b"))
            {
                resolved = Regex.Replace(
                    resolved,
                    @"\b(onun|ona|bu müşteri|bu müşterinin|bu musteri|bu musterinin|bu cari|bu carinin)\b",
                    customer,
                    RegexOptions.IgnoreCase);
            }
        }

        // Product pronoun resolution
        if (!string.IsNullOrWhiteSpace(product))
        {
            if (Regex.IsMatch(norm, @"\b(onu|bunu|bunun|bundan|ayni urun|aynisini)\b") &&
                (norm.Contains("ekle") || norm.Contains("sat") || norm.Contains("hesap") || norm.Contains("fiyat") || norm.Contains("koy")))
            {
                resolved = Regex.Replace(
                    resolved,
                    @"\b(onu|bunu|bunun|bundan|aynı ürün|ayni urun|aynısını|aynisini)\b",
                    product,
                    RegexOptions.IgnoreCase);
            }
        }

        return resolved;
    }

    public string GetCompressedContextSummary()
    {
        lock (_lock)
        {
            PruneExpired_NoLock(DateTime.UtcNow);
            if (_turns.Count == 0 && LastCustomerName is null && LastProductQuery is null)
                return string.Empty;

            var sb = new StringBuilder();
            sb.AppendLine("### Aktif Konuşma Hafızası (OpenNİSA Working Memory)");
            if (!string.IsNullOrWhiteSpace(LastCustomerName))
                sb.AppendLine($"- Son Anılan Müşteri/Cari: {LastCustomerName}");
            if (!string.IsNullOrWhiteSpace(LastProductQuery))
                sb.AppendLine($"- Son Anılan Ürün: {LastProductQuery}");
            if (LastCalculatedTl.HasValue)
                sb.AppendLine($"- Son Hesaplanan Tutar: {LastCalculatedTl.Value:N0} ₺");

            foreach (var t in _turns.TakeLast(3))
                sb.AppendLine($"- [{t.ToolUsed}] \"{t.UserText}\" → {Truncate(t.AssistantSummary, 90)}");

            return sb.ToString().TrimEnd();
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _turns.Clear();
            LastCustomerName = null;
            LastProductQuery = null;
            LastCategory = null;
            LastCalculatedTl = null;
            _lastUpdatedUtc = DateTime.MinValue;
        }
    }

    private void PruneExpired_NoLock(DateTime nowUtc)
    {
        _turns.RemoveAll(t => (nowUtc - t.TimestampUtc) > ContextTtl);
        if (_lastUpdatedUtc != DateTime.MinValue && (nowUtc - _lastUpdatedUtc) > ContextTtl)
        {
            LastCustomerName = null;
            LastProductQuery = null;
            LastCategory = null;
            LastCalculatedTl = null;
            _lastUpdatedUtc = DateTime.MinValue;
        }
    }

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..max] + "...";
}
