namespace KuyumcuAI.Core.Infrastructure.AI;

public sealed record HardwareProfile(int CpuCores, double TotalRamGb, string RecommendedOllamaModel, string TierLabel);

/// <summary>
/// OpenJarvis-inspired Intelligence + Engine advisor that inspects local hardware
/// and recommends the optimal offline model tier for zero-config deployment.
/// </summary>
public static class NisaEngineAdvisor
{
    public static HardwareProfile DetectCurrentHardware()
    {
        var cores = Math.Max(1, Environment.ProcessorCount);
        var memBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        return RecommendForMemoryBytes(cores, memBytes);
    }

    public static HardwareProfile RecommendForMemoryBytes(int cpuCores, long totalMemoryBytes)
    {
        var cores = Math.Max(1, cpuCores);
        var ramGb = Math.Round(totalMemoryBytes / (1024d * 1024d * 1024d), 1);

        if (ramGb < 8.0)
            return new HardwareProfile(cores, ramGb, "qwen2.5:1.5b", "Hafif Donanım · Dahili NİSA CPU + 1.5B");

        if (ramGb < 16.0)
            return new HardwareProfile(cores, ramGb, "qwen2.5:3b", "Orta Donanım · Dahili NİSA CPU + 3B");

        return new HardwareProfile(cores, ramGb, "qwen2.5:7b", "Güçlü Donanım · Dahili NİSA CPU + 7B");
    }
}
