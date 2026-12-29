namespace KuyumcuAI.Core.Domain.Entities;

public class AiInteractionTrace : BaseEntity
{
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public string UserUtterance { get; set; } = string.Empty;
    public string ResolvedAction { get; set; } = string.Empty;
    public string EngineUsed { get; set; } = "NISA-FastPath";
    public long LatencyMs { get; set; }
    public bool Succeeded { get; set; } = true;
    public string? CorrectionNote { get; set; }

    public override string GetEntitySummary() =>
        $"[{EngineUsed}] {ResolvedAction} ({LatencyMs} ms, {(Succeeded ? "Başarılı" : "Hata")})";
}
