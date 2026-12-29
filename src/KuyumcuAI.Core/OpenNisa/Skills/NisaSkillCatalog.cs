namespace KuyumcuAI.Core.OpenNisa.Skills;

public sealed record NisaSkill(
    string Id,
    string Name,
    string Description,
    IReadOnlyList<string> ToolNames,
    bool IsEnabled);

/// <summary>
/// OpenNİSA Skills primitive: groups executable tools into modular,
/// toggleable jewelry skill packs.
/// </summary>
public sealed class NisaSkillCatalog
{
    private readonly object _lock = new();
    private readonly List<NisaSkill> _skills = new()
    {
        new NisaSkill(
            "pos-sales",
            "Kasa & Takas Operasyonları",
            "Sepete ürün/hurda ekleme, kur kilidi, sepet bekletme, iskonto ve ödeme şekli kontrolü.",
            new[] { "add_to_cart", "lock_rate", "hold_cart", "set_discount", "set_payment", "clear_cart" },
            true),
        new NisaSkill(
            "hedge-risk",
            "Canlı Kur & Has Riski",
            "Günlük brifing, canlı altın/döviz kurları, açık has pozisyonu ve gözcü risk taraması.",
            new[] { "morning_briefing", "live_rates", "hedge_analysis", "monitor_scan" },
            true),
        new NisaSkill(
            "crm-custodial",
            "Cari, Emanet & Stok",
            "Müşteri/toptancı bakiye sorgulama, kritik stok denetimi ve vadesi yaklaşan emanet takibi.",
            new[] { "customer_balance", "critical_stock", "custodial_summary" },
            true),
        new NisaSkill(
            "navigation-ui",
            "Ekran & Müşteri Panosu",
            "Uygulama içi ekran geçişleri ve ikinci müşteri canlı kur ekranını açma.",
            new[] { "open_screen", "open_customer_display" },
            true)
    };

    public IReadOnlyList<NisaSkill> GetAllSkills()
    {
        lock (_lock) return _skills.ToList();
    }

    public bool IsToolEnabled(string toolName)
    {
        lock (_lock)
        {
            var skill = _skills.FirstOrDefault(s =>
                s.ToolNames.Contains(toolName, StringComparer.OrdinalIgnoreCase));
            return skill is null || skill.IsEnabled;
        }
    }

    public bool SetSkillEnabled(string skillId, bool enabled)
    {
        lock (_lock)
        {
            var idx = _skills.FindIndex(s => string.Equals(s.Id, skillId, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) return false;
            _skills[idx] = _skills[idx] with { IsEnabled = enabled };
            return true;
        }
    }
}
