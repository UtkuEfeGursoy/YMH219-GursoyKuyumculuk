using System.Text.RegularExpressions;

namespace KuyumcuAI.Core.Infrastructure.AI;

/// <summary>
/// Platform-agnostic command parsing helpers for ATELIER NİSA wake-word stripping
/// and multi-step compound command decomposition.
/// </summary>
public static class NisaCommandHelper
{
    private static readonly Regex ActionVerbRegex = new(
        @"\b(ekle|ac|goster|git|gec|getir|bak|kilitle|beklet|temizle|bosalt|sifirla|iskonto|indirim|sat|dus|koy|at|yaz|gecir|sil|onayla|sec|kopyala)\b",
        RegexOptions.Compiled);

    private static readonly Regex BareSonraRegex = new(
        @"(?<!\b(?:bundan|daha|biraz|hemen|ondan|az|birkac|birkaç|gun|gün|saat|hafta|ay|yil|yıl|dakika|saniye|ten|tan|den|dan)\s+)\bsonra\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static (bool Triggered, string Command) ExtractWakeWordCommand(string transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript))
            return (false, string.Empty);

        var trimmed = transcript.Trim();
        var norm = TurkishJewelryCommandParser.NormalizeTurkish(trimmed);
        var match = Regex.Match(norm, @"\b(hey\s+nisa|merhaba\s+nisa|alo\s+nisa|nisa)\b");
        if (!match.Success)
            return (false, string.Empty);

        var origMatch = Regex.Match(
            trimmed,
            @"\b(?:hey\s+n[iıİI]sa|merhaba\s+n[iıİI]sa|alo\s+n[iıİI]sa|n[iıİI]sa)\b[\s,.:;!?\-]*",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        var cmd = origMatch.Success
            ? trimmed[(origMatch.Index + origMatch.Length)..].Trim()
            : trimmed[(match.Index + match.Length)..].Trim();

        return (true, cmd);
    }

    public static IReadOnlyList<string> SplitCompoundCommand(string rawCommand)
    {
        if (string.IsNullOrWhiteSpace(rawCommand))
            return Array.Empty<string>();

        var primary = Regex.Split(
                rawCommand.Trim(),
                @"\s*(?:;|\bve\s+sonra\b|\bardindan\b|\bardından\b)\s*",
                RegexOptions.IgnoreCase)
            .Select(s => s.Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();

        var result = new List<string>();
        foreach (var part in primary)
        {
            var sonraParts = BareSonraRegex.Split(part)
                .Select(s => s.Trim())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();

            var segments = sonraParts.Count >= 2 && sonraParts.Count(HasActionVerb) >= 2
                ? sonraParts
                : new List<string> { part };

            foreach (var seg in segments)
            {
                if (seg.Contains(','))
                {
                    var subParts = seg.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    var actionHits = subParts.Count(HasActionVerb);
                    if (subParts.Length >= 2 && actionHits >= 2)
                    {
                        foreach (var sp in subParts)
                            result.AddRange(SplitOnConjunctionIfMultiAction(sp));
                        continue;
                    }
                }
                result.AddRange(SplitOnConjunctionIfMultiAction(seg));
            }
        }

        return result;
    }

    private static bool HasActionVerb(string text)
        => ActionVerbRegex.IsMatch(TurkishJewelryCommandParser.NormalizeTurkish(text));

    private static IReadOnlyList<string> SplitOnConjunctionIfMultiAction(string part)
    {
        var veParts = Regex.Split(part, @"\s+\bve\b\s+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            .Select(s => s.Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();

        if (veParts.Count < 2)
            return new[] { part };

        var hasAction = veParts.Select(HasActionVerb).ToArray();
        if (hasAction.Count(x => x) < 2)
            return new[] { part };

        var grouped = new List<string>();
        var pending = new List<string>();
        for (int i = 0; i < veParts.Count; i++)
        {
            pending.Add(veParts[i]);
            if (hasAction[i])
            {
                grouped.Add(string.Join(" ve ", pending));
                pending.Clear();
            }
        }

        if (pending.Count > 0)
        {
            if (grouped.Count > 0)
                grouped[^1] = $"{grouped[^1]} ve {string.Join(" ve ", pending)}";
            else
                grouped.Add(string.Join(" ve ", pending));
        }

        return grouped;
    }

    /// <summary>
    /// Parses Turkish currency budget expressions such as "100 bin liraya",
    /// "1,5 milyon tl", "50.000 TL" or "25000 lira" into a decimal TL amount.
    /// </summary>
    public static decimal? ParseTurkishBudgetTl(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var norm = TurkishJewelryCommandParser.NormalizeTurkish(text);

        decimal total = 0m;
        bool matchedScale = false;
        int tailStart = 0;

        // "1,5 milyon" / "2 milyon"
        var milMatch = Regex.Match(norm, @"(\d+(?:[.,]\d+)?)\s*milyon\b");
        if (milMatch.Success &&
            decimal.TryParse(milMatch.Groups[1].Value.Replace(',', '.'), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var milVal) &&
            milVal > 0m)
        {
            total += milVal * 1_000_000m;
            matchedScale = true;
            tailStart = milMatch.Index + milMatch.Length;
        }

        // "100 bin" / "75,5 bin" or compound "... 1 milyon 250 bin"
        Match binMatch;
        if (milMatch.Success)
        {
            binMatch = Regex.Match(norm[tailStart..], @"^\s*(?:ve\s+)?(\d+(?:[.,]\d+)?)\s*bin\b");
        }
        else
        {
            binMatch = Regex.Match(norm, @"(\d+(?:[.,]\d+)?)\s*bin\b");
        }

        if (binMatch.Success &&
            decimal.TryParse(binMatch.Groups[1].Value.Replace(',', '.'), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var binVal) &&
            binVal > 0m)
        {
            total += binVal * 1_000m;
            matchedScale = true;
            tailStart = (milMatch.Success ? tailStart : 0) + binMatch.Index + binMatch.Length;
        }

        if (matchedScale)
        {
            var remMatch = Regex.Match(
                norm[tailStart..],
                @"^\s*(?:ve\s+)?(\d{1,3}(?:\.\d{3})+(?:,\d{1,2})?|\d+(?:[.,]\d{1,2})?)\s*(?:(?:tl|lira\w*)\b|₺(?!\w))");
            if (remMatch.Success &&
                TryParseTurkishNumber(remMatch.Groups[1].Value, out var remVal) &&
                remVal > 0m && remVal < 1_000m)
            {
                total += remVal;
            }
            return decimal.Round(total, 2);
        }

        // "50.000 tl" / "125000 lira" / "20.500,50 tl" / "50000₺"
        var tlMatch = Regex.Match(norm, @"(\d{1,3}(?:\.\d{3})+(?:,\d{1,2})?|\d+(?:[.,]\d{1,2})?)\s*(?:(?:tl|lira\w*)\b|₺(?!\w))");
        if (tlMatch.Success && TryParseTurkishNumber(tlMatch.Groups[1].Value, out var tlVal) && tlVal > 0m)
        {
            return decimal.Round(tlVal, 2);
        }

        return null;
    }

    private static bool TryParseTurkishNumber(string raw, out decimal value)
    {
        string normalizedNum;
        if (raw.Contains('.') && raw.Contains(','))
            normalizedNum = raw.Replace(".", "").Replace(',', '.');
        else if (Regex.IsMatch(raw, @"^\d{1,3}(?:\.\d{3})+$"))
            normalizedNum = raw.Replace(".", "");
        else
            normalizedNum = raw.Replace(',', '.');

        return decimal.TryParse(
            normalizedNum,
            System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture,
            out value);
    }
}
