using System.Text;
using KuyumcuAI.Core.OpenNisa.Skills;

namespace KuyumcuAI.Core.OpenNisa.Tools;

public sealed record NisaToolDescriptor(string Name, string SkillId, string Description, string ParametersHint);

public sealed record NisaReActStep(string Thought, string Action, string Observation, long ElapsedMs);

public sealed record NisaAgentResponse(
    string DisplayMarkdown,
    string SpokenText,
    bool ExecutedAction,
    bool KeepListening,
    string EngineUsed,
    IReadOnlyList<NisaReActStep> Steps,
    string? NextSuggestion);

/// <summary>
/// OpenNİSA Tool Registry: publishes typed tool schemas for deterministic execution
/// and local LLM (Ollama) tool-calling system prompts.
/// </summary>
public sealed class NisaToolRegistry
{
    private readonly NisaSkillCatalog _skills;

    private static readonly IReadOnlyList<NisaToolDescriptor> Tools = new[]
    {
        new NisaToolDescriptor("add_to_cart", "pos-sales", "Satış veya hurda takas satırını aktif sepete ekler.", "{ item, gram, quantity, karat }"),
        new NisaToolDescriptor("lock_rate", "pos-sales", "POS kur kilidini açar veya kapatır.", "{ locked: bool }"),
        new NisaToolDescriptor("hold_cart", "pos-sales", "Aktif sepeti beklemeye alır veya geri çağırır.", "{ hold: bool }"),
        new NisaToolDescriptor("set_discount", "pos-sales", "Aktif sepete TL iskonto uygular.", "{ amountTl: decimal }"),
        new NisaToolDescriptor("set_payment", "pos-sales", "Ödeme yöntemini değiştirir (Nakit, POS, Havale, USD, Parçalı, Cari).", "{ method: string }"),
        new NisaToolDescriptor("clear_cart", "pos-sales", "Aktif sepeti temizler.", "{}"),
        new NisaToolDescriptor("morning_briefing", "hedge-risk", "Canlı kurlar, günlük satış, kritik stok ve emanet özetini verir.", "{}"),
        new NisaToolDescriptor("live_rates", "hedge-risk", "Has altın ve çeyrek altın canlı alış/satış kurlarını okur.", "{ code: 'HAS'|'CEYREK' }"),
        new NisaToolDescriptor("hedge_analysis", "hedge-risk", "Net has açık/kapalı pozisyon riskini analiz eder.", "{}"),
        new NisaToolDescriptor("monitor_scan", "hedge-risk", "7/24 gözcü risk taramasını anında çalıştırır.", "{}"),
        new NisaToolDescriptor("customer_balance", "crm-custodial", "İsme göre müşteri/toptancı cari Has/TL/USD bakiyesini sorgular.", "{ customerName: string }"),
        new NisaToolDescriptor("critical_stock", "crm-custodial", "Kritik seviyedeki ürünleri listeler.", "{}"),
        new NisaToolDescriptor("custodial_summary", "crm-custodial", "Açık ve vadesi yaklaşan emanet/tamir kayıtlarını özetler.", "{}"),
        new NisaToolDescriptor("open_screen", "navigation-ui", "İlgili ekranı açar (pos, dashboard, inventory, accounts, custodial, reports).", "{ screenKey: string }"),
        new NisaToolDescriptor("open_customer_display", "navigation-ui", "Müşteri canlı kur ekranını açar.", "{}")
    };

    public NisaToolRegistry(NisaSkillCatalog skills)
    {
        _skills = skills;
    }

    public IReadOnlyList<NisaToolDescriptor> GetAllTools() => Tools;

    public IReadOnlyList<NisaToolDescriptor> GetEnabledTools() =>
        Tools.Where(t => _skills.IsToolEnabled(t.Name)).ToList();

    public string BuildToolSchemaPrompt()
    {
        var enabled = GetEnabledTools();
        if (enabled.Count == 0) return string.Empty;

        var sb = new StringBuilder();
        sb.AppendLine("### Aktif Araç Şemaları (OpenNİSA Tools)");
        foreach (var t in enabled)
            sb.AppendLine($"- `{t.Name}` ({t.SkillId}): {t.Description} Parametre: `{t.ParametersHint}`");
        return sb.ToString().TrimEnd();
    }
}
