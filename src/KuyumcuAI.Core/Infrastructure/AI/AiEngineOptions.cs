namespace KuyumcuAI.Core.Infrastructure.AI;

public class AiEngineOptions
{
    public bool PreferOllamaWhenAvailable { get; set; } = false;
    public string OwnerDisplayName { get; set; } = "Utku Bey";
    public string OllamaEndpoint { get; set; } = "http://localhost:11434";
    public string OllamaModel { get; set; } = "qwen2.5:7b";
    public bool LastCallUsedOllama { get; set; } = false;
    public bool LastCallUsedEmbeddedLlm { get; set; } = false;
    public string ActiveModeLabel =>
        PreferOllamaWhenAvailable && LastCallUsedOllama
            ? $"Yerel Ollama ({OllamaModel})"
            : LastCallUsedEmbeddedLlm
                ? "Gürsoy NİSA · Qwen2.5-3B"
                : "Gürsoy Kuyumculuk NİSA";
}

