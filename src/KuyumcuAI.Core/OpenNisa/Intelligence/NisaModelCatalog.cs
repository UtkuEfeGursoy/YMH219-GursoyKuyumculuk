using KuyumcuAI.Core.Infrastructure.AI;
using KuyumcuAI.Core.OpenNisa.Engine;

namespace KuyumcuAI.Core.OpenNisa.Intelligence;

public sealed record NisaModelSpec(
    string Id,
    string DisplayName,
    double MinRamGb,
    bool SupportsToolCalling,
    string Tier,
    string? LocalGgufFileName = null);

/// <summary>
/// OpenNİSA Intelligence layer: hardware-aware local model catalog
/// mirroring OpenJarvis's model registry primitive.
/// </summary>
public static class NisaModelCatalog
{
    public static IReadOnlyList<NisaModelSpec> AllModels { get; } = new[]
    {
        new NisaModelSpec("nisa-cpu-native", "Gürsoy NİSA Dahili Motor", 0, true, "Anlık / Sıfır Kurulum"),
        new NisaModelSpec("qwen2.5:1.5b", "Qwen 2.5 1.5B (Ollama)", 4, true, "Hafif Donanım"),
        new NisaModelSpec("gemma2:2b", "Gemma 2 2B (Ollama)", 6, false, "Hafif Sohbet"),
        new NisaModelSpec("qwen2.5:3b", "Qwen 2.5 3B Instruct (Yerel GGUF)", 8, true, "Orta Donanım / Yerel GGUF", NisaLocalLlmEngine.DefaultModelFileName),
        new NisaModelSpec("llama3.2:3b", "Llama 3.2 3B (Ollama)", 8, true, "Orta Donanım"),
        new NisaModelSpec("qwen2.5:7b", "Qwen 2.5 7B (Ollama)", 16, true, "Güçlü Donanım")
    };

    public static IReadOnlyList<NisaModelSpec> GetRecommendedModels(double ramGb) =>
        AllModels
            .Where(m => m.MinRamGb <= ramGb)
            .OrderByDescending(m => m.SupportsToolCalling)
            .ThenByDescending(m => m.MinRamGb)
            .ToList();

    public static NisaModelSpec GetBestModelForCurrentHardware()
    {
        var hw = NisaEngineAdvisor.DetectCurrentHardware();
        return GetRecommendedModels(hw.TotalRamGb)
            .FirstOrDefault(m => m.Id == hw.RecommendedOllamaModel)
            ?? AllModels[0];
    }
}
