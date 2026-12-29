using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace KuyumcuAI.Desktop.Services;

/// <summary>
/// Fully local, open-source Piper VITS neural TTS engine supporting two Turkish female neural voices:
/// - "piper-ezgi" (default): dcx514ai/piper-tr-turkish-tts-medium ep218_fp32 (speaker 1 = Ezgi, warm &amp; natural)
/// - "piper-ilkiz": ilkeraktuna/piper-tts-tr-ilkiz-medium (İlkiz)
/// Downloads runtime + model once into models/piper, then runs 100% offline with zero API keys.
/// </summary>
public sealed class NisaNeuralTtsClient : IDisposable
{
    private const string PiperZipUrl = "https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip";

    private const string EzgiOnnxUrl = "https://huggingface.co/dcx514ai/piper-tr-turkish-tts-medium/resolve/main/onnx/ep218_fp32.onnx";
    private const string EzgiConfigUrl = "https://huggingface.co/dcx514ai/piper-tr-turkish-tts-medium/resolve/main/onnx/ep218_fp32.onnx.json";

    private const string IlkizOnnxUrl = "https://huggingface.co/ilkeraktuna/piper-tts-tr-ilkiz-medium/resolve/main/ilkiz.onnx";
    private const string IlkizConfigUrl = "https://huggingface.co/ilkeraktuna/piper-tts-tr-ilkiz-medium/resolve/main/ilkiz.onnx.json";

    private const int MaxCacheEntries = 40;

    private readonly string _piperRoot = Path.Combine(AppContext.BaseDirectory, "models", "piper");
    private readonly SemaphoreSlim _setupGate = new(1, 1);
    private readonly SemaphoreSlim _cacheGate = new(1, 1);
    private readonly Dictionary<string, LinkedListNode<(string Key, byte[] Wav)>> _cacheMap = new(StringComparer.Ordinal);
    private readonly LinkedList<(string Key, byte[] Wav)> _cacheOrder = new();
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(3) };
    private string? _piperExePath;
    private volatile bool _disposed;
    private int _disposeState;
    private int _activeOps;
    private int _resourcesDisposed;

    public string LastError { get; private set; } = string.Empty;
    public event Action<string>? StatusMessageChanged;

    public static string NormalizeTurkishForSpeech(string raw)
    {
        var s = raw.Trim();
        s = s.Replace("₺", " lira ").Replace("·", ", ").Replace("|", ", ");
        s = Regex.Replace(s, @"%\s*(\d+)", "yüzde $1");
        s = Regex.Replace(s, @"(?<=\d)\.(?=\d{3}(?!\d))", string.Empty); // 1.234.567 -> 1234567
        s = Regex.Replace(s, @"\bgr\b", " gram ", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s;
    }

    public async Task<byte[]?> SynthesizeWavAsync(string text, string voiceProfile = "piper-ezgi", CancellationToken ct = default)
    {
        if (_disposed || string.IsNullOrWhiteSpace(text))
            return null;

        var isİlkiz = string.Equals(voiceProfile, "piper-ilkiz", StringComparison.OrdinalIgnoreCase);
        var normalized = NormalizeTurkishForSpeech(text);
        var cacheKey = $"{(isİlkiz ? "ilkiz" : "ezgi")}|{normalized}";

        Interlocked.Increment(ref _activeOps);
        try
        {
            if (_disposed) return null;

            var cached = await TryGetCachedAsync(cacheKey, ct);
            if (cached is not null)
                return cached;

            LastError = string.Empty;
            var modelInfo = await EnsureVoiceReadyAsync(isİlkiz, ct);
            if (modelInfo is null)
                return null;

            var (exePath, modelPath, configPath, speakerArgs, prosodyArgs) = modelInfo.Value;
            var tempWav = Path.Combine(Path.GetTempPath(), $"nisa_tts_{Guid.NewGuid():N}.wav");
            try
            {
                var piperDir = Path.GetDirectoryName(exePath) ?? _piperRoot;
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = $"--model \"{modelPath}\" --config \"{configPath}\" {speakerArgs} --output_file \"{tempWav}\" {prosodyArgs}",
                    WorkingDirectory = piperDir,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                    CreateNoWindow = true,
                    UseShellExecute = false
                };

                using var proc = new Process { StartInfo = psi };
                if (!proc.Start())
                {
                    LastError = "piper.exe başlatılamadı.";
                    return null;
                }

                using var runCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                runCts.CancelAfter(TimeSpan.FromSeconds(18));

                var outTask = proc.StandardOutput.ReadToEndAsync();
                var errTask = proc.StandardError.ReadToEndAsync();

                try
                {
                    await proc.StandardInput.WriteLineAsync(normalized.AsMemory(), runCts.Token);
                    proc.StandardInput.Close();
                    await proc.WaitForExitAsync(runCts.Token);
                }
                catch (OperationCanceledException)
                {
                    try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
                    try { await Task.WhenAll(outTask, errTask).WaitAsync(TimeSpan.FromSeconds(2)); } catch { }
                    LastError = ct.IsCancellationRequested ? "Ses üretimi iptal edildi." : "Ses üretimi zaman aşımına uğradı.";
                    return null;
                }
                catch
                {
                    try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
                    throw;
                }

                await Task.WhenAll(outTask, errTask);
                var stderr = await errTask;
                if (proc.ExitCode != 0 || !File.Exists(tempWav))
                {
                    LastError = $"piper exit={proc.ExitCode}: {stderr}".Trim();
                    Debug.WriteLine($"[NisaNeuralTtsClient] {LastError}");
                    return null;
                }

                var wavBytes = await File.ReadAllBytesAsync(tempWav, ct);
                if (wavBytes.Length <= 1024)
                {
                    LastError = $"WAV verisi çok küçük: {wavBytes.Length} byte";
                    return null;
                }

                if (normalized.Length <= 140 && !_disposed)
                    await CacheAsync(cacheKey, wavBytes, ct);

                return wavBytes;
            }
            finally
            {
                try { if (File.Exists(tempWav)) File.Delete(tempWav); } catch { }
            }
        }
        catch (ObjectDisposedException)
        {
            LastError = "Ses istemcisi kapatıldı.";
            return null;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Debug.WriteLine($"[NisaNeuralTtsClient] SynthesizeWavAsync failed: {ex.Message}");
            return null;
        }
        finally
        {
            Interlocked.Decrement(ref _activeOps);
            if (_disposed)
                TryDisposeResources();
        }
    }

    private async Task<(string Exe, string Model, string Config, string SpeakerArgs, string ProsodyArgs)?> EnsureVoiceReadyAsync(
        bool isİlkiz,
        CancellationToken ct)
    {
        var modelFile = isİlkiz ? "ilkiz.onnx" : "ep218_fp32.onnx";
        var configFile = isİlkiz ? "ilkiz.onnx.json" : "ep218_fp32.onnx.json";
        var modelUrl = isİlkiz ? IlkizOnnxUrl : EzgiOnnxUrl;
        var configUrl = isİlkiz ? IlkizConfigUrl : EzgiConfigUrl;
        var speakerArgs = isİlkiz ? string.Empty : "--speaker 1";
        var prosodyArgs = isİlkiz
            ? "--length_scale 1.03 --noise_scale 0.58 --noise_w 0.70"
            : "--length_scale 1.04 --noise_scale 0.55 --noise_w 0.65";

        var modelPath = Path.Combine(_piperRoot, modelFile);
        var configPath = Path.Combine(_piperRoot, configFile);

        await _setupGate.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(_piperRoot);

            _piperExePath = FindPiperExe();
            if (string.IsNullOrEmpty(_piperExePath))
            {
                StatusMessageChanged?.Invoke("Nöral ses motoru indiriliyor (~22 MB, tek sefer)...");
                var zipPath = Path.Combine(_piperRoot, "piper_windows_amd64.zip");
                await DownloadFileAsync(PiperZipUrl, zipPath, ct);
                ZipFile.ExtractToDirectory(zipPath, _piperRoot, overwriteFiles: true);
                try { File.Delete(zipPath); } catch { }

                _piperExePath = FindPiperExe();
                if (string.IsNullOrEmpty(_piperExePath))
                {
                    LastError = "İndirilen zip içinde piper.exe bulunamadı.";
                    return null;
                }
            }

            if (!File.Exists(modelPath) || new FileInfo(modelPath).Length < 10_000_000)
            {
                var label = isİlkiz ? "İlkiz (~63 MB)" : "Ezgi (~73 MB)";
                StatusMessageChanged?.Invoke($"Doğal Türkçe kadın sesi {label} indiriliyor...");
                await DownloadFileAsync(modelUrl, modelPath, ct);
            }

            if (!File.Exists(configPath) || new FileInfo(configPath).Length < 100)
            {
                await DownloadFileAsync(configUrl, configPath, ct);
            }

            SanitizePiperConfigJson(configPath);

            return (_piperExePath, modelPath, configPath, speakerArgs, prosodyArgs);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            return null;
        }
        finally
        {
            _setupGate.Release();
        }
    }

    private static void SanitizePiperConfigJson(string configPath)
    {
        try
        {
            var raw = File.ReadAllText(configPath, Encoding.UTF8);
            var root = JsonNode.Parse(raw) as JsonObject;
            if (root?["phoneme_id_map"] is not JsonObject phonemeMap) return;

            var multiKeys = phonemeMap
                .Select(kv => kv.Key)
                .Where(k => k.EnumerateRunes().Count() > 1)
                .ToList();

            if (multiKeys.Count == 0) return;

            foreach (var key in multiKeys)
                phonemeMap.Remove(key);

            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };
            File.WriteAllText(configPath, root.ToJsonString(options), new UTF8Encoding(false));
        }
        catch
        {
            // Keep original config if parsing fails
        }
    }

    private string? FindPiperExe()
    {
        var nested = Path.Combine(_piperRoot, "piper", "piper.exe");
        if (File.Exists(nested)) return nested;

        var direct = Path.Combine(_piperRoot, "piper.exe");
        if (File.Exists(direct)) return direct;

        return null;
    }

    private async Task DownloadFileAsync(string url, string destination, CancellationToken ct)
    {
        var tmp = destination + ".part";
        try
        {
            using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(tmp);
            await src.CopyToAsync(dst, ct);
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            throw;
        }
        File.Move(tmp, destination, overwrite: true);
    }

    private async Task<byte[]?> TryGetCachedAsync(string key, CancellationToken ct)
    {
        if (_disposed) return null;
        bool acquired = false;
        try
        {
            await _cacheGate.WaitAsync(ct);
            acquired = true;
            if (_cacheMap.TryGetValue(key, out var node))
            {
                _cacheOrder.Remove(node);
                _cacheOrder.AddFirst(node);
                return node.Value.Wav;
            }
            return null;
        }
        catch (ObjectDisposedException)
        {
            return null;
        }
        finally
        {
            if (acquired)
            {
                try { _cacheGate.Release(); }
                catch (ObjectDisposedException) { }
            }
        }
    }

    private async Task CacheAsync(string key, byte[] wav, CancellationToken ct)
    {
        if (_disposed) return;
        bool acquired = false;
        try
        {
            await _cacheGate.WaitAsync(ct);
            acquired = true;
            if (_cacheMap.TryGetValue(key, out var existingNode))
            {
                existingNode.Value = (key, wav);
                _cacheOrder.Remove(existingNode);
                _cacheOrder.AddFirst(existingNode);
                return;
            }

            while (_cacheMap.Count >= MaxCacheEntries && _cacheOrder.Last is { } lruNode)
            {
                _cacheOrder.RemoveLast();
                _cacheMap.Remove(lruNode.Value.Key);
            }

            var newNode = _cacheOrder.AddFirst((key, wav));
            _cacheMap[key] = newNode;
        }
        catch (ObjectDisposedException)
        {
            // Ignore cache update during dispose
        }
        finally
        {
            if (acquired)
            {
                try { _cacheGate.Release(); }
                catch (ObjectDisposedException) { }
            }
        }
    }

    private void TryDisposeResources()
    {
        if (!_disposed || Volatile.Read(ref _activeOps) != 0)
            return;
        if (Interlocked.Exchange(ref _resourcesDisposed, 1) != 0)
            return;

        try { _http.Dispose(); } catch (ObjectDisposedException) { }
        try { _setupGate.Dispose(); } catch (ObjectDisposedException) { }
        try { _cacheGate.Dispose(); } catch (ObjectDisposedException) { }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposeState, 1) != 0) return;
        _disposed = true;
        TryDisposeResources();
    }
}
