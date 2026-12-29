using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using NAudio.Wave;
using Whisper.net;
using Whisper.net.Ggml;
using WinSpeech = Windows.Media.SpeechSynthesis;

namespace KuyumcuAI.Desktop.Services;

public enum JarvisVoiceState
{
    Idle,
    StandbyWakeWord,
    DownloadingModel,
    Listening,
    Thinking,
    Speaking
}

/// <summary>
/// Fully local/offline Turkish voice engine (Gürsoy Kuyumculuk NİSA) combining NAudio mic capture
/// (with smart VAD + optional "Hey Nisa" wake word + continuation window + barge-in),
/// Whisper.net Base STT, and Windows OneCore Turkish TTS (preferring female Turkish voice).
/// </summary>
public sealed class JarvisVoiceService : IDisposable
{
    private const int SampleRate = 16000;
    private const float SpeechThreshold = 0.028f;
    private static readonly TimeSpan SilenceStopDelay = TimeSpan.FromMilliseconds(1250);
    private static readonly TimeSpan MaxRecordDuration = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan FollowUpTimeout = TimeSpan.FromSeconds(6.5);
    private static readonly TimeSpan WakeChunkMaxDuration = TimeSpan.FromSeconds(4.5);

    private readonly string _modelPath = Path.Combine(AppContext.BaseDirectory, "models", "ggml-base.bin");
    private readonly SemaphoreSlim _modelGate = new(1, 1);
    private readonly SemaphoreSlim _speakGate = new(1, 1);
    private readonly SemaphoreSlim _transcribeGate = new(1, 1);
    private readonly SemaphoreSlim _chimeLock = new(1, 1);
    private readonly object _audioLock = new();
    private readonly NisaNeuralTtsClient _neuralTts = new();

    private CancellationTokenSource? _speechCts;
    private long _speechEpoch;
    private int _activeOps;
    private int _disposeState;
    private int _resourcesDisposed;

    private WhisperFactory? _whisperFactory;
    private WhisperProcessor? _whisperProcessor;
    private WaveInEvent? _waveIn;
    private MemoryStream? _pcmStream;
    private WaveOutEvent? _waveOut;
    private MemoryStream? _ttsStream;
    private WaveStream? _ttsReader;
    private WinSpeech.SpeechSynthesizer? _synthesizer;

    private DateTime _recordStartUtc;
    private DateTime _lastSpeechUtc;
    private bool _heardSpeech;
    private bool _stopping;
    private bool _isWakeListening;
    private bool _isFollowUpListening;
    private bool _speechInterrupted;
    private volatile bool _disposed;

    public JarvisVoiceState State { get; private set; } = JarvisVoiceState.Idle;
    public string StatusText { get; private set; } = "HAZIR";
    public bool VoiceReplyEnabled { get; set; } = true;
    public string PreferredVoice { get; set; } = "piper-ezgi";
    public bool ContinuousModeEnabled { get; set; } = true;
    public bool WakeWordEnabled { get; private set; }
    public string LastTtsEngineUsed { get; private set; } = "Piper Nöral (Ezgi)";
    public string LastTtsError => _neuralTts.LastError;

    public JarvisVoiceService()
    {
        _neuralTts.StatusMessageChanged += msg =>
        {
            if (!_disposed)
                SetState(JarvisVoiceState.DownloadingModel, msg);
        };
    }
    public string LastTranscript { get; private set; } = string.Empty;
    public string LastSpokenText { get; private set; } = string.Empty;

    public event Action<JarvisVoiceState, string>? StateChanged;
    public event Action<float>? AudioLevelChanged;
    public event Action<string>? TranscriptReady;
    public event Action<string>? WakeWordTriggered;

    public async Task StartAutoWakeWordIfAvailableAsync()
    {
        if (_disposed) return;
        if (WaveInEvent.DeviceCount <= 0) return;

        // Enable standby "Hey Nisa" automatically without blocking startup if model is absent
        if (!File.Exists(_modelPath) || new FileInfo(_modelPath).Length < 10_000_000)
            return;

        await SetWakeWordEnabledAsync(true);
    }

    public Task PlayWakeChimeAsync()
    {
        if (_disposed) return Task.CompletedTask;
        return Task.Run(async () =>
        {
            if (_disposed) return;
            Interlocked.Increment(ref _activeOps);
            bool acquired = false;
            try
            {
                if (_disposed) return;
                acquired = await _chimeLock.WaitAsync(0);
                if (!acquired || _disposed) return;

                // Synthesize a gentle two-tone gold chime (587 Hz D5 -> 880 Hz A5, 180ms total)
                const int sr = 16000;
                const int toneSamples = sr * 90 / 1000;
                var pcm = new byte[toneSamples * 2 * 2];
                for (int i = 0; i < toneSamples * 2; i++)
                {
                    bool second = i >= toneSamples;
                    int localIdx = second ? i - toneSamples : i;
                    double freq = second ? 880.0 : 587.33;
                    double env = Math.Sin(Math.PI * localIdx / toneSamples);
                    short sample = (short)(Math.Sin(2.0 * Math.PI * freq * localIdx / sr) * env * 5200.0);
                    pcm[i * 2] = (byte)(sample & 0xFF);
                    pcm[i * 2 + 1] = (byte)((sample >> 8) & 0xFF);
                }

                using var wav = new MemoryStream(BuildWavBytes(pcm, sr, 16, 1));
                using var reader = new WaveFileReader(wav);
                using var player = new WaveOutEvent();
                var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                player.PlaybackStopped += (_, _) => done.TrySetResult(true);
                player.Init(reader);
                player.Play();
                await Task.WhenAny(done.Task, Task.Delay(350));
            }
            catch (ObjectDisposedException)
            {
                // Disposed while playing wake chime
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[JarvisVoiceService] PlayWakeChimeAsync failed: {ex.Message}");
            }
            finally
            {
                if (acquired)
                {
                    try { _chimeLock.Release(); }
                    catch (ObjectDisposedException) { }
                }
                Interlocked.Decrement(ref _activeOps);
                if (_disposed)
                    TryDisposeNativeResources();
            }
        });
    }

    public static (bool Triggered, string Command) ExtractWakeWordCommand(string transcript) =>
        KuyumcuAI.Core.Infrastructure.AI.NisaCommandHelper.ExtractWakeWordCommand(transcript);

    public async Task SetWakeWordEnabledAsync(bool enabled)
    {
        if (_disposed) return;
        WakeWordEnabled = enabled;

        if (enabled)
        {
            if (State == JarvisVoiceState.Idle)
                await StartWakeWordStandbyAsync();
        }
        else if (State == JarvisVoiceState.StandbyWakeWord)
        {
            StopRecorderSilently();
            SetState(JarvisVoiceState.Idle, "HAZIR");
        }
    }

    public async Task ToggleListeningAsync()
    {
        if (_disposed) return;

        if (State == JarvisVoiceState.Listening)
        {
            await StopRecordingAndTranscribeAsync();
            return;
        }

        if (State == JarvisVoiceState.Speaking)
        {
            // Barge-in: immediately cancel current speech & synthesis and open microphone
            CancelCurrentSpeech();
            await StartListeningAsync();
            return;
        }

        if (State is JarvisVoiceState.DownloadingModel or JarvisVoiceState.Thinking)
            return;

        await StartListeningAsync();
    }

    public void SetThinking(string status = "DÜŞÜNÜYOR")
    {
        if (_disposed) return;
        CancelCurrentSpeech();
        SetState(JarvisVoiceState.Thinking, status);
    }

    public void SetIdle(string status = "HAZIR")
    {
        if (_disposed) return;
        CancelCurrentSpeech();
        if (WakeWordEnabled)
        {
            _ = StartWakeWordStandbyAsync();
            return;
        }
        SetState(JarvisVoiceState.Idle, status);
    }

    public async Task StartListeningAsync(bool isFollowUp = false)
    {
        if (_disposed) return;
        CancelCurrentSpeech();

        if (WaveInEvent.DeviceCount <= 0)
        {
            SetState(JarvisVoiceState.Idle, "Mikrofon bulunamadı (Yazılı komut kullanabilirsiniz)");
            return;
        }

        var ready = await EnsureWhisperLoadedAsync();
        if (!ready)
            return;

        BeginMicCapture(isWakeMode: false, isFollowUp: isFollowUp);
    }

    private async Task StartWakeWordStandbyAsync()
    {
        if (_disposed || !WakeWordEnabled) return;
        if (WaveInEvent.DeviceCount <= 0)
        {
            WakeWordEnabled = false;
            SetState(JarvisVoiceState.Idle, "Mikrofon bulunamadı (\"Hey Nisa\" kapatıldı)");
            return;
        }

        var ready = await EnsureWhisperLoadedAsync();
        if (!ready || _disposed || !WakeWordEnabled)
            return;

        BeginMicCapture(isWakeMode: true, isFollowUp: false);
    }

    private void BeginMicCapture(bool isWakeMode, bool isFollowUp)
    {
        try
        {
            lock (_audioLock)
            {
                CleanupRecorder_NoLock();
                _pcmStream = new MemoryStream();
                _recordStartUtc = DateTime.UtcNow;
                _lastSpeechUtc = DateTime.UtcNow;
                _heardSpeech = false;
                _stopping = false;
                _isWakeListening = isWakeMode;
                _isFollowUpListening = isFollowUp;

                _waveIn = new WaveInEvent
                {
                    WaveFormat = new WaveFormat(SampleRate, 16, 1),
                    BufferMilliseconds = 80
                };
                _waveIn.DataAvailable += OnMicDataAvailable;
                _waveIn.RecordingStopped += OnMicStopped;
                _waveIn.StartRecording();
            }

            if (isWakeMode)
                SetState(JarvisVoiceState.StandbyWakeWord, "HEY NİSA BEKLİYOR...");
            else if (isFollowUp)
                SetState(JarvisVoiceState.Listening, "Sizi dinliyorum... (Devam komutu)");
            else
                SetState(JarvisVoiceState.Listening, "DİNLİYOR... Konuşabilirsiniz");
        }
        catch (Exception ex)
        {
            CleanupRecorder();
            SetState(JarvisVoiceState.Idle, $"Mikrofon başlatılamadı: {ex.Message}");
        }
    }

    private void OnMicDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (_stopping || _disposed) return;

        float sumSq = 0f;
        int sampleCount = e.BytesRecorded / 2;
        for (int i = 0; i < e.BytesRecorded - 1; i += 2)
        {
            short sample = BitConverter.ToInt16(e.Buffer, i);
            float norm = sample / 32768f;
            sumSq += norm * norm;
        }
        float rms = sampleCount > 0 ? MathF.Sqrt(sumSq / sampleCount) : 0f;
        float uiLevel = Math.Clamp(rms * 6.5f, 0f, 1f);
        AudioLevelChanged?.Invoke(uiLevel);

        bool shouldStop = false;
        lock (_audioLock)
        {
            _pcmStream?.Write(e.Buffer, 0, e.BytesRecorded);
            var now = DateTime.UtcNow;
            if (rms >= SpeechThreshold)
            {
                _heardSpeech = true;
                _lastSpeechUtc = now;
            }

            var elapsed = now - _recordStartUtc;
            if (_isWakeListening)
            {
                if (_heardSpeech && (now - _lastSpeechUtc) >= TimeSpan.FromMilliseconds(950))
                {
                    _stopping = true;
                    shouldStop = true;
                }
                else if (elapsed >= WakeChunkMaxDuration)
                {
                    // Rotate silent standby buffer without hammering Whisper
                    if (!_heardSpeech)
                    {
                        _pcmStream?.SetLength(0);
                        _recordStartUtc = now;
                    }
                    else
                    {
                        _stopping = true;
                        shouldStop = true;
                    }
                }
            }
            else if (_isFollowUpListening && !_heardSpeech && elapsed >= FollowUpTimeout)
            {
                _stopping = true;
                shouldStop = true;
            }
            else if (elapsed >= MaxRecordDuration ||
                     (_heardSpeech && (now - _lastSpeechUtc) >= SilenceStopDelay))
            {
                _stopping = true;
                shouldStop = true;
            }
        }

        if (shouldStop)
            _ = Task.Run(StopRecordingAndTranscribeAsync);
    }

    private void OnMicStopped(object? sender, StoppedEventArgs e)
    {
        AudioLevelChanged?.Invoke(0f);
        if (e.Exception is null || _disposed) return;

        CleanupRecorder();
        WakeWordEnabled = false;
        SetState(JarvisVoiceState.Idle, $"Mikrofon hatası: {e.Exception.Message}");
    }

    private void StopRecorderSilently()
    {
        lock (_audioLock)
        {
            if (_waveIn is null) return;
            _stopping = true;
            try { _waveIn.StopRecording(); } catch { }
            CleanupRecorder_NoLock();
        }
        AudioLevelChanged?.Invoke(0f);
    }

    public async Task StopRecordingAndTranscribeAsync()
    {
        byte[] pcmBytes;
        bool wasWakeMode;
        bool wasFollowUp;
        bool heardSpeech;
        lock (_audioLock)
        {
            if (_waveIn is null) return;
            _stopping = true;
            wasWakeMode = _isWakeListening;
            wasFollowUp = _isFollowUpListening;
            heardSpeech = _heardSpeech;
            try { _waveIn.StopRecording(); } catch { }
            pcmBytes = _pcmStream?.ToArray() ?? Array.Empty<byte>();
            CleanupRecorder_NoLock();
        }

        AudioLevelChanged?.Invoke(0f);

        if (wasFollowUp && !heardSpeech)
        {
            ReturnToRest("HAZIR");
            return;
        }

        if (pcmBytes.Length < SampleRate * 2 / 4) // < 0.25s audio
        {
            if (wasWakeMode)
            {
                if (WakeWordEnabled && !_disposed)
                    await StartWakeWordStandbyAsync();
                else
                    SetState(JarvisVoiceState.Idle, "HAZIR");
            }
            else
            {
                ReturnToRest("Ses algılanmadı");
            }
            return;
        }

        if (!wasWakeMode)
            SetState(JarvisVoiceState.Thinking, "Sözünüz çözümleniyor...");

        try
        {
            var wavBytes = BuildWavBytes(pcmBytes, SampleRate, 16, 1);
            var text = await Task.Run(() => TranscribeWavAsync(wavBytes, skipIfBusy: wasWakeMode));
            var cleaned = CleanTranscript(text);

            if (wasWakeMode)
            {
                var (triggered, wakeCmd) = ExtractWakeWordCommand(cleaned);
                if (!triggered)
                {
                    if (WakeWordEnabled && !_disposed)
                        await StartWakeWordStandbyAsync();
                    else if (!_disposed)
                        SetState(JarvisVoiceState.Idle, "HAZIR");
                    return;
                }

                await PlayWakeChimeAsync();
                WakeWordTriggered?.Invoke(wakeCmd);

                if (string.IsNullOrWhiteSpace(wakeCmd))
                {
                    await SpeakAsync("Dinliyorum efendim.", openFollowUpWindow: true);
                    return;
                }

                LastTranscript = wakeCmd;
                SetState(JarvisVoiceState.Thinking, "Sözünüz çözümleniyor...");
                TranscriptReady?.Invoke(wakeCmd);
                return;
            }

            if (string.IsNullOrWhiteSpace(cleaned))
            {
                ReturnToRest("Anlaşılamadı, tekrar deneyin");
                return;
            }

            LastTranscript = cleaned;
            TranscriptReady?.Invoke(cleaned);
        }
        catch (Exception ex)
        {
            if (wasWakeMode)
            {
                if (WakeWordEnabled && !_disposed)
                    await StartWakeWordStandbyAsync();
                else if (!_disposed)
                    SetState(JarvisVoiceState.Idle, "HAZIR");
            }
            else
            {
                ReturnToRest($"Ses çözümleme hatası: {ex.Message}");
            }
        }
    }

    private void ReturnToRest(string idleStatus)
    {
        if (_disposed) return;
        if (WakeWordEnabled)
            _ = StartWakeWordStandbyAsync();
        else
            SetState(JarvisVoiceState.Idle, idleStatus);
    }

    private async Task<string> TranscribeWavAsync(byte[] wavBytes, bool skipIfBusy = false)
    {
        if (_disposed) return string.Empty;

        Interlocked.Increment(ref _activeOps);
        bool gateAcquired = false;
        try
        {
            if (_disposed) return string.Empty;
            gateAcquired = await _transcribeGate.WaitAsync(skipIfBusy ? 0 : Timeout.Infinite);
            if (!gateAcquired || _disposed) return string.Empty;

            var factory = Volatile.Read(ref _whisperFactory);
            if (factory is null) return string.Empty;

            if (_whisperProcessor is null)
            {
                _whisperProcessor = factory.CreateBuilder()
                    .WithLanguage("tr")
                    .WithPrompt("Gürsoy Kuyumculuk Nisa, hey nisa, iyi günler, günaydın, adana burma, ajda bilezik, trabzon hasırı, çeyrek, yarım, tam, gremse, beşibiryerde, ata lira, reşat, hurda, iskonto, has altın, milyem, kasa, müşteri ekranı, kuru kilitle, sepeti beklet, cari bakiye, kritik stok, emanet, son fiş, son satırı sil, teklifi kopyala, günlük ciro, tüm kurlar")
                    .Build();
            }

            using var ms = new MemoryStream(wavBytes);
            var sb = new StringBuilder();
            await foreach (var segment in _whisperProcessor.ProcessAsync(ms))
            {
                if (_disposed) break;
                sb.Append(segment.Text);
                sb.Append(' ');
            }
            return sb.ToString().Trim();
        }
        catch (ObjectDisposedException)
        {
            return string.Empty;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[JarvisVoiceService] TranscribeWavAsync failed: {ex.Message}");
            try { _whisperProcessor?.Dispose(); } catch { }
            _whisperProcessor = null;
            throw;
        }
        finally
        {
            if (gateAcquired)
            {
                try { _transcribeGate.Release(); }
                catch (ObjectDisposedException) { }
            }
            Interlocked.Decrement(ref _activeOps);
            if (_disposed)
                TryDisposeNativeResources();
        }
    }

    private async Task<bool> EnsureWhisperLoadedAsync()
    {
        if (_disposed) return false;
        if (Volatile.Read(ref _whisperFactory) is not null) return true;

        Interlocked.Increment(ref _activeOps);
        bool acquired = false;
        try
        {
            if (_disposed) return false;
            await _modelGate.WaitAsync();
            acquired = true;
            if (_disposed) return false;
            if (Volatile.Read(ref _whisperFactory) is not null) return true;

            var dir = Path.GetDirectoryName(_modelPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            if (!File.Exists(_modelPath) || new FileInfo(_modelPath).Length < 10_000_000)
            {
                SetState(JarvisVoiceState.DownloadingModel, "Türkçe ses modeli indiriliyor (~142 MB, tek sefer)...");
                var tmpPath = _modelPath + ".part";
                try
                {
                    await using var modelStream = await WhisperGgmlDownloader.Default.GetGgmlModelAsync(GgmlType.Base);
                    await using (var fs = File.Create(tmpPath))
                    {
                        await modelStream.CopyToAsync(fs);
                    }
                    File.Move(tmpPath, _modelPath, overwrite: true);
                }
                catch
                {
                    try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                    throw;
                }
            }

            if (_disposed) return false;
            SetState(JarvisVoiceState.Thinking, "Ses motoru hazırlanıyor...");
            var created = await Task.Run(() => WhisperFactory.FromPath(_modelPath));
            if (_disposed)
            {
                created.Dispose();
                return false;
            }
            Volatile.Write(ref _whisperFactory, created);
            return true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
        catch (Exception ex)
        {
            if (!_disposed)
                SetState(JarvisVoiceState.Idle, $"Ses modeli yüklenemedi: {ex.Message}");
            return false;
        }
        finally
        {
            if (acquired)
            {
                try { _modelGate.Release(); }
                catch (ObjectDisposedException) { }
            }
            Interlocked.Decrement(ref _activeOps);
            if (_disposed)
                TryDisposeNativeResources();
        }
    }

    public async Task SpeakAsync(string text, bool openFollowUpWindow = false)
    {
        if (_disposed || !VoiceReplyEnabled || string.IsNullOrWhiteSpace(text))
        {
            if (!_disposed && State != JarvisVoiceState.Listening)
            {
                if (openFollowUpWindow && ContinuousModeEnabled && WaveInEvent.DeviceCount > 0)
                    await StartListeningAsync(isFollowUp: true);
                else
                    ReturnToRest("HAZIR");
            }
            return;
        }

        var spoken = SanitizeForSpeech(text);
        if (string.IsNullOrWhiteSpace(spoken))
        {
            ReturnToRest("HAZIR");
            return;
        }

        // Cancel any previous in-flight synthesis/playback AND mute mic to prevent self-echo
        CancelCurrentSpeech();
        StopRecorderSilently();

        var myEpoch = Interlocked.Increment(ref _speechEpoch);
        using var myCts = new CancellationTokenSource();
        CancellationTokenSource? prevCts;
        lock (_audioLock)
        {
            prevCts = _speechCts;
            _speechCts = myCts;
        }
        try { prevCts?.Cancel(); } catch { }

        bool acquired = false;
        bool shouldFollowUp = false;
        bool shouldReturnToRest = false;
        Interlocked.Increment(ref _activeOps);

        try
        {
            if (_disposed) return;
            await _speakGate.WaitAsync(myCts.Token);
            acquired = true;

            if (_disposed || myEpoch != Volatile.Read(ref _speechEpoch) || myCts.IsCancellationRequested)
                return;

            LastSpokenText = spoken;
            _speechInterrupted = false;
            StopPlaybackOnly();
            SetState(JarvisVoiceState.Speaking, "KONUŞUYOR...");

            MemoryStream? buffer = null;

            if (string.Equals(PreferredVoice, "piper-ezgi", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(PreferredVoice, "piper-ilkiz", StringComparison.OrdinalIgnoreCase))
            {
                var wavBytes = await _neuralTts.SynthesizeWavAsync(spoken, PreferredVoice, myCts.Token);
                if (_disposed || myEpoch != Volatile.Read(ref _speechEpoch) || myCts.IsCancellationRequested)
                    return;

                if (wavBytes is { Length: > 1024 })
                {
                    buffer = new MemoryStream(wavBytes);
                    bool isIlkiz = string.Equals(PreferredVoice, "piper-ilkiz", StringComparison.OrdinalIgnoreCase);
                    LastTtsEngineUsed = isIlkiz ? "Piper Nöral (İlkiz)" : "Piper Nöral (Ezgi)";
                    SetState(JarvisVoiceState.Speaking, isIlkiz ? "KONUŞUYOR... (İlkiz)" : "KONUŞUYOR... (Ezgi)");
                }
            }

            if (buffer is null)
            {
                if (!string.IsNullOrWhiteSpace(_neuralTts.LastError))
                    Debug.WriteLine($"[JarvisVoiceService] Piper TTS fallback ({PreferredVoice}): {_neuralTts.LastError}");
                if (_disposed || myEpoch != Volatile.Read(ref _speechEpoch) || myCts.IsCancellationRequested)
                    return;

                _synthesizer ??= CreateTurkishSynthesizer();
                using var synthStream = await _synthesizer.SynthesizeTextToStreamAsync(spoken);
                if (_disposed || myEpoch != Volatile.Read(ref _speechEpoch) || myCts.IsCancellationRequested)
                    return;

                buffer = new MemoryStream();
                await synthStream.AsStreamForRead().CopyToAsync(buffer, myCts.Token);
                buffer.Position = 0;
                LastTtsEngineUsed = "Windows Sesi";
                SetState(JarvisVoiceState.Speaking, "KONUŞUYOR...");
            }

            if (_disposed || myEpoch != Volatile.Read(ref _speechEpoch) || myCts.IsCancellationRequested)
            {
                buffer.Dispose();
                return;
            }

            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_audioLock)
            {
                if (_disposed || myEpoch != Volatile.Read(ref _speechEpoch) || myCts.IsCancellationRequested)
                {
                    buffer.Dispose();
                    return;
                }
                StopPlaybackOnly_NoLock();
                _ttsStream = buffer;
                _ttsReader = new WaveFileReader(_ttsStream);
                _waveOut = new WaveOutEvent();
                _waveOut.PlaybackStopped += (_, _) => tcs.TrySetResult(true);
                _waveOut.Init(_ttsReader);
                _waveOut.Play();
            }

            // Animate gentle speaking level while playing
            while (!tcs.Task.IsCompleted && !_disposed && !_speechInterrupted && myEpoch == Volatile.Read(ref _speechEpoch))
            {
                var wave = 0.28f + 0.34f * MathF.Abs(MathF.Sin(Environment.TickCount64 * 0.012f));
                AudioLevelChanged?.Invoke(wave);
                await Task.WhenAny(tcs.Task, Task.Delay(70, myCts.Token));
            }

            bool completedNormally = !_speechInterrupted && !_disposed && myEpoch == Volatile.Read(ref _speechEpoch);
            if (completedNormally && openFollowUpWindow && ContinuousModeEnabled && WaveInEvent.DeviceCount > 0)
                shouldFollowUp = true;
            else if (completedNormally)
                shouldReturnToRest = true;
        }
        catch (OperationCanceledException)
        {
            // Cancelled intentionally by newer speech or barge-in
        }
        catch (ObjectDisposedException)
        {
            // Service disposed during active speech operation
        }
        catch
        {
            if (!_disposed && myEpoch == Volatile.Read(ref _speechEpoch))
                shouldReturnToRest = true;
        }
        finally
        {
            lock (_audioLock)
            {
                if (_speechCts == myCts)
                    _speechCts = null;
            }

            if (myEpoch == Volatile.Read(ref _speechEpoch))
            {
                StopPlaybackOnly();
                AudioLevelChanged?.Invoke(0f);
            }

            if (acquired)
            {
                try { _speakGate.Release(); }
                catch (ObjectDisposedException) { }
            }
            Interlocked.Decrement(ref _activeOps);
            if (_disposed)
                TryDisposeNativeResources();
        }

        // Run follow-up listening / rest transition strictly AFTER releasing _speakGate
        if (shouldFollowUp && !_disposed && myEpoch == Volatile.Read(ref _speechEpoch))
        {
            // Wait 450 ms so speaker echo dies out before reopening the microphone
            await Task.Delay(450);
            if (!_disposed && !_speechInterrupted && myEpoch == Volatile.Read(ref _speechEpoch))
                await StartListeningAsync(isFollowUp: true);
        }
        else if (shouldReturnToRest && !_disposed && myEpoch == Volatile.Read(ref _speechEpoch))
        {
            await Task.Delay(250);
            if (!_disposed && !_speechInterrupted && myEpoch == Volatile.Read(ref _speechEpoch))
                ReturnToRest("HAZIR");
        }
    }

    private void CancelCurrentSpeech()
    {
        Interlocked.Increment(ref _speechEpoch);
        _speechInterrupted = true;
        CancellationTokenSource? cts;
        lock (_audioLock)
        {
            cts = _speechCts;
            StopPlaybackOnly_NoLock();
        }
        try { cts?.Cancel(); } catch { }
        AudioLevelChanged?.Invoke(0f);
    }

    public void StopSpeaking()
    {
        CancelCurrentSpeech();
        if (State == JarvisVoiceState.Speaking)
            ReturnToRest("HAZIR");
    }

    private void StopPlaybackOnly()
    {
        lock (_audioLock)
        {
            StopPlaybackOnly_NoLock();
        }
    }

    private void StopPlaybackOnly_NoLock()
    {
        try { _waveOut?.Stop(); } catch { }
        _waveOut?.Dispose();
        _waveOut = null;
        _ttsReader?.Dispose();
        _ttsReader = null;
        _ttsStream?.Dispose();
        _ttsStream = null;
    }

    private static WinSpeech.SpeechSynthesizer CreateTurkishSynthesizer()
    {
        var synth = new WinSpeech.SpeechSynthesizer();
        var voices = WinSpeech.SpeechSynthesizer.AllVoices;
        var trVoice = voices.FirstOrDefault(v =>
                v.DisplayName.Contains("Yelda", StringComparison.OrdinalIgnoreCase) ||
                v.DisplayName.Contains("Emel", StringComparison.OrdinalIgnoreCase) ||
                v.DisplayName.Contains("Seda", StringComparison.OrdinalIgnoreCase))
            ?? voices.FirstOrDefault(v =>
                v.Language.StartsWith("tr", StringComparison.OrdinalIgnoreCase) &&
                v.Gender == WinSpeech.VoiceGender.Female)
            ?? voices.FirstOrDefault(v =>
                v.DisplayName.Contains("Tolga", StringComparison.OrdinalIgnoreCase))
            ?? voices.FirstOrDefault(v =>
                v.Language.StartsWith("tr", StringComparison.OrdinalIgnoreCase));

        if (trVoice is not null)
            synth.Voice = trVoice;

        return synth;
    }

    private static string SanitizeForSpeech(string text)
    {
        var clean = Regex.Replace(text, @"#{1,6}\s*", "");
        clean = clean.Replace("**", "").Replace("*", "").Replace("`", "").Replace(">", "");
        clean = clean.Replace("₺", " lira ").Replace("·", ", ").Replace("|", ", ");
        clean = Regex.Replace(clean, @"\s+", " ").Trim();
        if (clean.Length <= 340)
            return clean;

        var window = clean[..340];
        var sentenceEnd = Math.Max(
            Math.Max(window.LastIndexOf(". ", StringComparison.Ordinal), window.LastIndexOf("! ", StringComparison.Ordinal)),
            window.LastIndexOf("? ", StringComparison.Ordinal));
        if (sentenceEnd >= 120)
            return window[..(sentenceEnd + 1)].TrimEnd();

        var lastSpace = window.LastIndexOf(' ');
        if (lastSpace > 0)
        {
            var cut = window[..lastSpace].TrimEnd(',', ';', ':', ' ');
            return cut.EndsWith('.') || cut.EndsWith('!') || cut.EndsWith('?') ? cut : cut + ".";
        }

        return window + ".";
    }

    private static string CleanTranscript(string raw)
    {
        var s = raw.Trim();
        if (s.Contains("[BLANK_AUDIO]", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("(sessiz)", StringComparison.OrdinalIgnoreCase) ||
            s.StartsWith('[') && s.EndsWith(']'))
        {
            return string.Empty;
        }
        return Regex.Replace(s, @"\s+", " ").Trim();
    }

    private static byte[] BuildWavBytes(byte[] pcmData, int sampleRate, short bitsPerSample, short channels)
    {
        using var ms = new MemoryStream(44 + pcmData.Length);
        using var bw = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true);
        int byteRate = sampleRate * channels * (bitsPerSample / 8);
        short blockAlign = (short)(channels * (bitsPerSample / 8));

        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + pcmData.Length);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1);
        bw.Write(channels);
        bw.Write(sampleRate);
        bw.Write(byteRate);
        bw.Write(blockAlign);
        bw.Write(bitsPerSample);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(pcmData.Length);
        bw.Write(pcmData);
        bw.Flush();
        return ms.ToArray();
    }

    private void SetState(JarvisVoiceState next, string status)
    {
        State = next;
        StatusText = status;
        StateChanged?.Invoke(next, status);
    }

    private void CleanupRecorder()
    {
        lock (_audioLock)
        {
            CleanupRecorder_NoLock();
        }
    }

    private void CleanupRecorder_NoLock()
    {
        if (_waveIn is not null)
        {
            _waveIn.DataAvailable -= OnMicDataAvailable;
            _waveIn.RecordingStopped -= OnMicStopped;
            _waveIn.Dispose();
            _waveIn = null;
        }
        _pcmStream?.Dispose();
        _pcmStream = null;
    }

    private void TryDisposeNativeResources()
    {
        if (!_disposed || Volatile.Read(ref _activeOps) != 0)
            return;
        if (Interlocked.Exchange(ref _resourcesDisposed, 1) != 0)
            return;

        try { _synthesizer?.Dispose(); } catch (ObjectDisposedException) { }
        try { _neuralTts.Dispose(); } catch (ObjectDisposedException) { }
        try { Interlocked.Exchange(ref _whisperProcessor, null)?.Dispose(); } catch (ObjectDisposedException) { }
        try { Interlocked.Exchange(ref _whisperFactory, null)?.Dispose(); } catch (ObjectDisposedException) { }
        try { _speakGate.Dispose(); } catch (ObjectDisposedException) { }
        try { _modelGate.Dispose(); } catch (ObjectDisposedException) { }
        try { _transcribeGate.Dispose(); } catch (ObjectDisposedException) { }
        try { _chimeLock.Dispose(); } catch (ObjectDisposedException) { }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposeState, 1) != 0) return;
        _disposed = true;
        CleanupRecorder();
        CancelCurrentSpeech();
        TryDisposeNativeResources();
    }
}
