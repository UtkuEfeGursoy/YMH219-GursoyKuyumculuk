using System.Diagnostics;
using System.Net.Http;
using System.Text;
using LLama;
using LLama.Common;
using LLama.Sampling;

namespace KuyumcuAI.Core.OpenNisa.Engine;

/// <summary>
/// Embedded local LLM runtime powered by LLamaSharp (llama.cpp CPU) running
/// Qwen2.5-3B-Instruct Q4_K_M natively inside .NET 10 with zero Python, Ollama, or API keys.
/// </summary>
public sealed class NisaLocalLlmEngine : IDisposable
{
    public const string DefaultModelFileName = "qwen2.5-3b-instruct-q4_k_m.gguf";
    public const string DefaultModelDownloadUrl =
        "https://huggingface.co/Qwen/Qwen2.5-3B-Instruct-GGUF/resolve/main/qwen2.5-3b-instruct-q4_k_m.gguf";
    public const int MaxPromptChars = 3500;

    private static readonly byte[] GgufMagic = "GGUF"u8.ToArray();

    private readonly string _modelsDir;
    private readonly string _modelPath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(30) };

    private LLamaWeights? _weights;
    private ModelParams? _modelParams;
    private volatile bool _disposed;
    private int _disposeState;
    private int _activeOps;
    private int _resourcesDisposed;

    public string ModelPath => _modelPath;
    public bool IsModelDownloaded =>
        File.Exists(_modelPath) &&
        new FileInfo(_modelPath).Length > 500_000_000L &&
        HasValidGgufHeader(_modelPath);
    public bool IsLoaded => Volatile.Read(ref _weights) is not null;
    public string StatusLabel { get; private set; } = "Model henüz indirilmedi";
    public string LastError { get; private set; } = string.Empty;

    public event Action<string>? StatusChanged;

    public NisaLocalLlmEngine(string? modelsDirectory = null)
    {
        _modelsDir = modelsDirectory ?? Path.Combine(AppContext.BaseDirectory, "models", "llm");
        _modelPath = Path.Combine(_modelsDir, DefaultModelFileName);
        if (IsModelDownloaded)
            StatusLabel = "Qwen2.5-3B hazır (yerel)";
    }

    public async Task<bool> EnsureModelDownloadedAsync(CancellationToken ct = default)
    {
        if (_disposed) return false;
        if (IsModelDownloaded)
        {
            UpdateStatus("Qwen2.5-3B hazır (yerel)");
            return true;
        }

        Interlocked.Increment(ref _activeOps);
        bool acquired = false;
        try
        {
            if (_disposed) return false;
            await _gate.WaitAsync(ct);
            acquired = true;
            if (_disposed) return false;

            if (IsModelDownloaded)
            {
                UpdateStatus("Qwen2.5-3B hazır (yerel)");
                return true;
            }

            Directory.CreateDirectory(_modelsDir);
            var tmpPath = _modelPath + ".part";
            LastError = string.Empty;
            UpdateStatus("Qwen2.5-3B zekası indiriliyor (%0)...");

            try
            {
                using var resp = await _http.GetAsync(DefaultModelDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
                resp.EnsureSuccessStatusCode();
                var totalBytes = resp.Content.Headers.ContentLength ?? 0L;

                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(tmpPath);

                var buffer = new byte[128 * 1024];
                long readTotal = 0;
                int lastPct = -1;
                int read;
                while ((read = await src.ReadAsync(buffer, ct)) > 0)
                {
                    if (_disposed) throw new OperationCanceledException();
                    await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                    readTotal += read;
                    if (totalBytes > 0)
                    {
                        var pct = (int)(readTotal * 100L / totalBytes);
                        if (pct != lastPct && (pct % 2 == 0 || pct == 100))
                        {
                            lastPct = pct;
                            var mb = readTotal / (1024d * 1024d);
                            var totalMb = totalBytes / (1024d * 1024d);
                            UpdateStatus($"Qwen2.5-3B indiriliyor (%{pct} · {mb:0}/{totalMb:0} MB)");
                        }
                    }
                }
            }
            catch
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch (Exception delEx) { Debug.WriteLine($"[NisaLocalLlmEngine] tmp delete failed: {delEx.Message}"); }
                throw;
            }

            if (!HasValidGgufHeader(tmpPath))
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch (Exception delEx) { Debug.WriteLine($"[NisaLocalLlmEngine] invalid tmp delete failed: {delEx.Message}"); }
                LastError = "İndirilen model dosyası geçerli GGUF başlığına sahip değil.";
                UpdateStatus("Model dosyası doğrulanamadı (GGUF hatası)");
                return false;
            }

            File.Move(tmpPath, _modelPath, overwrite: true);
            UpdateStatus("Qwen2.5-3B hazır (yerel)");
            return true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Debug.WriteLine($"[NisaLocalLlmEngine] EnsureModelDownloadedAsync failed: {ex.Message}");
            UpdateStatus($"Model indirilemedi: {ex.Message}");
            return false;
        }
        finally
        {
            if (acquired)
            {
                try { _gate.Release(); }
                catch (ObjectDisposedException) { }
            }
            Interlocked.Decrement(ref _activeOps);
            if (_disposed)
                TryDisposeResources();
        }
    }

    public async Task<string?> GenerateReplyAsync(
        string systemPrompt,
        IReadOnlyList<(string Role, string Content)> history,
        string userMessage,
        CancellationToken ct = default)
    {
        var sanitizedUserMessage = SanitizeChatMlInput(userMessage);
        if (_disposed || !IsModelDownloaded || string.IsNullOrWhiteSpace(sanitizedUserMessage))
            return null;

        Interlocked.Increment(ref _activeOps);
        bool acquired = false;
        try
        {
            if (_disposed) return null;
            await _gate.WaitAsync(ct);
            acquired = true;
            if (_disposed) return null;

            if (_weights is null || _modelParams is null)
            {
                UpdateStatus("Qwen2.5-3B belleğe yükleniyor...");
                _modelParams = new ModelParams(_modelPath)
                {
                    ContextSize = 4096,
                    GpuLayerCount = 0,
                    Threads = Math.Clamp(Environment.ProcessorCount / 2, 4, 8)
                };
                var loaded = await Task.Run(() => LLamaWeights.LoadFromFile(_modelParams), ct);
                if (_disposed)
                {
                    loaded.Dispose();
                    return null;
                }
                _weights = loaded;
                UpdateStatus("Qwen2.5-3B aktif (yerel CPU)");
            }

            var prompt = BuildChatMlPrompt(systemPrompt, history, sanitizedUserMessage);
            var executor = new StatelessExecutor(_weights, _modelParams);
            var inferenceParams = new InferenceParams
            {
                MaxTokens = 320,
                AntiPrompts = new List<string> { "<|im_end|>", "<|endoftext|>", "<|im_start|>" },
                SamplingPipeline = new DefaultSamplingPipeline
                {
                    Temperature = 0.55f,
                    TopP = 0.90f
                }
            };

            var sb = new StringBuilder();
            await foreach (var token in executor.InferAsync(prompt, inferenceParams, ct))
            {
                if (_disposed) return null;
                sb.Append(token);
            }

            var reply = sb.ToString()
                .Replace("<|im_end|>", string.Empty)
                .Replace("<|endoftext|>", string.Empty)
                .Trim();

            return string.IsNullOrWhiteSpace(reply) ? null : reply;
        }
        catch (ObjectDisposedException)
        {
            return null;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Debug.WriteLine($"[NisaLocalLlmEngine] GenerateReplyAsync failed: {ex.Message}");
            UpdateStatus($"Yerel LLM hatası: {ex.Message}");
            return null;
        }
        finally
        {
            if (acquired)
            {
                try { _gate.Release(); }
                catch (ObjectDisposedException) { }
            }
            Interlocked.Decrement(ref _activeOps);
            if (_disposed)
                TryDisposeResources();
        }
    }

    private static string BuildChatMlPrompt(
        string systemPrompt,
        IReadOnlyList<(string Role, string Content)> history,
        string userMessage)
    {
        var safeUser = SanitizeChatMlInput(userMessage);
        var safeSystem = SanitizeChatMlInput(systemPrompt);
        const string sysPrefix = "<|im_start|>system\n";
        const string sysSuffix = "\n<|im_end|>\n";
        const string userPrefix = "<|im_start|>user\n";
        const string userSuffix = "\n<|im_end|>\n<|im_start|>assistant\n";
        const int minSystemChars = 1400;

        int framingChars = sysPrefix.Length + sysSuffix.Length + userPrefix.Length + userSuffix.Length;
        int totalContentBudget = Math.Max(0, MaxPromptChars - framingChars);
        int reservedSystemChars = Math.Min(safeSystem.Length, Math.Min(minSystemChars, totalContentBudget));
        int maxUserChars = Math.Max(0, totalContentBudget - reservedSystemChars);
        if (safeUser.Length > maxUserChars)
            safeUser = safeUser[..maxUserChars];

        var userBlock = $"{userPrefix}{safeUser}{userSuffix}";
        int budgetForSysAndHist = Math.Max(0, MaxPromptChars - sysPrefix.Length - sysSuffix.Length - userBlock.Length);

        var recentHistory = history.TakeLast(6)
            .Select(h => (
                Role: string.Equals(h.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" : "user",
                Content: SanitizeChatMlInput(h.Content)))
            .Where(h => !string.IsNullOrWhiteSpace(h.Content))
            .Select(h => $"<|im_start|>{h.Role}\n{h.Content}\n<|im_end|>\n")
            .ToList();

        // Keep at least reservedSystemChars for system rules + <live_context>, and allow history only from surplus budget
        int historyReserve = recentHistory.Count > 0 && budgetForSysAndHist > reservedSystemChars
            ? Math.Min(recentHistory.Sum(x => x.Length), Math.Min(budgetForSysAndHist / 3, budgetForSysAndHist - reservedSystemChars))
            : 0;
        int sysCap = Math.Max(0, budgetForSysAndHist - historyReserve);
        if (safeSystem.Length > sysCap)
            safeSystem = TruncatePreservingContextEnd(safeSystem, sysCap);

        int remainingForHistory = Math.Max(0, budgetForSysAndHist - safeSystem.Length);
        var keptHistory = new List<string>();
        for (int i = recentHistory.Count - 1; i >= 0; i--)
        {
            if (recentHistory[i].Length <= remainingForHistory)
            {
                keptHistory.Add(recentHistory[i]);
                remainingForHistory -= recentHistory[i].Length;
            }
            else
            {
                break;
            }
        }
        keptHistory.Reverse();

        var sb = new StringBuilder(MaxPromptChars);
        sb.Append(sysPrefix);
        sb.Append(safeSystem);
        sb.Append(sysSuffix);
        foreach (var h in keptHistory)
            sb.Append(h);
        sb.Append(userBlock);
        return sb.ToString();
    }

    private static string TruncatePreservingContextEnd(string text, int maxLen)
    {
        if (maxLen <= 0) return string.Empty;
        if (text.Length <= maxLen) return text;

        const string closingTag = "</live_context>";
        if (text.Contains("<live_context>", StringComparison.OrdinalIgnoreCase) &&
            text.Contains(closingTag, StringComparison.OrdinalIgnoreCase) &&
            maxLen > closingTag.Length + 4)
        {
            var inner = text[..(maxLen - closingTag.Length - 1)].TrimEnd();
            if (!inner.Contains(closingTag, StringComparison.OrdinalIgnoreCase))
                return $"{inner}\n{closingTag}";
        }

        return text[..maxLen].TrimEnd();
    }

    public static string SanitizeChatMlInput(string? input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        return input
            .Replace("<|im_start|>", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("<|im_end|>", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("<|endoftext|>", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Trim();
    }

    public static bool HasValidGgufHeader(string filePath)
    {
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (fs.Length < GgufMagic.Length) return false;
            Span<byte> header = stackalloc byte[4];
            var read = fs.Read(header);
            return read == GgufMagic.Length && header.SequenceEqual(GgufMagic);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NisaLocalLlmEngine] HasValidGgufHeader failed: {ex.Message}");
            return false;
        }
    }

    private void UpdateStatus(string status)
    {
        StatusLabel = status;
        StatusChanged?.Invoke(status);
    }

    private void TryDisposeResources()
    {
        if (!_disposed || Volatile.Read(ref _activeOps) != 0)
            return;
        if (Interlocked.Exchange(ref _resourcesDisposed, 1) != 0)
            return;

        try { Interlocked.Exchange(ref _weights, null)?.Dispose(); } catch (ObjectDisposedException) { }
        try { _http.Dispose(); } catch (ObjectDisposedException) { }
        try { _gate.Dispose(); } catch (ObjectDisposedException) { }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposeState, 1) != 0) return;
        _disposed = true;
        TryDisposeResources();
    }
}
