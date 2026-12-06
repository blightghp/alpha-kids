using System.Runtime.Versioning;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>
/// Next-generation Brazilian Portuguese speech service for Alpha Kids v2.0 (ADR-0004).
/// Features:
/// - Three distinct, youthful, fluent voice personas (Lalá Jovem, Lucas Jovem, Bia Suave);
/// - Layered synthesis backend: Windows OneCore WinRT (Maria + Daniel + Natural voices) -> SAPI5 fallback;
/// - Real-time studio DSP sculpting (<see cref="VoiceProsodyDsp"/>: silence trimming, youthful presence EQ, RMS limiter);
/// - 64-utterance in-memory LRU cache for 0 ms repeat latency;
/// - Dedicated background worker thread (never stalls 60 FPS game loop) + instant narration ON/OFF control.
/// </summary>
[SupportedOSPlatform("windows10.0.19041.0")]
public sealed class WindowsSpeechService : ISpeechService
{
    private const int MaxCacheEntries = 48;
    private const long MaxCacheBytes = 6 * 1024 * 1024; // 6 MB strict RAM ceiling for 8 GB RAM systems
    private const int MaxQueueLength = 12;

    private readonly object _sync = new();
    private readonly IVoiceSynthesizerBackend? _backend;
    private readonly IReadOnlyList<VoicePersona> _distinctPersonas;
    private readonly WinMmWavePlayer _player = new();
    private readonly Queue<UtteranceRequest> _queue = new();
    private readonly AutoResetEvent _signal = new(false);
    private readonly Dictionary<CacheKey, LinkedListNode<CacheEntry>> _cacheMap = [];
    private readonly LinkedList<CacheEntry> _cacheOrder = new();
    private readonly Thread? _worker;

    private long _cacheTotalBytes;

    private CancellationTokenSource _utteranceCts = new();
    private SpeechSpeed _speed = SpeechSpeed.Normal;
    private VoicePersona _persona = VoicePersona.LalaJovem;
    private float _volume = 1f;
    private bool _enabled = true;
    private string? _currentSubtitle;
    private long _subtitleSequence;
    private volatile bool _isSpeaking;
    private volatile bool _disposed;

    public WindowsSpeechService()
        : this(CreateDefaultBackend(dataRoot: null))
    {
    }

    public WindowsSpeechService(string? dataRoot)
        : this(CreateDefaultBackend(dataRoot))
    {
    }

    /// <summary>Internal/test constructor allowing injection of a custom <see cref="IVoiceSynthesizerBackend"/>.</summary>
    public WindowsSpeechService(IVoiceSynthesizerBackend? backend)
    {
        _backend = backend is { IsAvailable: true } ? backend : null;
        IsAvailable = _backend is not null;
        _distinctPersonas = ResolveDistinctPersonas(_backend);

        if (IsAvailable)
        {
            _worker = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Name = "AlphaKids.SpeechWorker",
            };
            _worker.Start();
        }
    }

    public bool IsAvailable { get; }

    public bool IsSpeaking => !_disposed && (_isSpeaking || _player.IsPlaying);

    public IReadOnlyList<VoicePersona> AvailableDistinctPersonas => _distinctPersonas;

    public float CurrentSpeechAmplitude => _disposed ? 0f : _player.CurrentAmplitude;

    public SpeechDiagnosticsSnapshot GetDiagnostics()
    {
        if (_backend is LayeredVoiceBackend layered)
            return layered.GetDiagnostics();

        return new SpeechDiagnosticsSnapshot(
            PrimaryEngine: EngineName,
            DistinctVoiceCount: _distinctPersonas.Count,
            ClosedBankClipCount: 0,
            NeuralOnnxReady: false,
            NeuralOnnxModelLabel: "(não instalado)",
            FallbackCount: 0);
    }

    public bool Enabled
    {
        get
        {
            lock (_sync)
            {
                return _enabled;
            }
        }
        set
        {
            var shouldStop = false;
            lock (_sync)
            {
                _enabled = value;
                if (!value)
                {
                    shouldStop = true;
                }
            }

            if (shouldStop)
            {
                Stop();
            }
        }
    }

    public VoicePersona Persona
    {
        get
        {
            lock (_sync)
            {
                return _persona;
            }
        }
        set
        {
            lock (_sync)
            {
                _persona = Enum.IsDefined(value) ? value : VoicePersona.LalaJovem;
            }
        }
    }

    public string VoiceName
    {
        get
        {
            if (!IsAvailable || _backend is null)
            {
                return "(sem voz instalada)";
            }

            VoicePersona p;
            lock (_sync)
            {
                p = _persona;
            }

            return _backend.GetVoiceDisplayName(p);
        }
    }

    public string EngineName => _backend?.BackendName ?? "(indisponível)";

    public SpeechSpeed Speed
    {
        get
        {
            lock (_sync)
            {
                return _speed;
            }
        }
        set
        {
            lock (_sync)
            {
                _speed = value;
            }
        }
    }

    public float Volume
    {
        get
        {
            lock (_sync)
            {
                return _volume;
            }
        }
        set
        {
            var clamped = Math.Clamp(value, 0f, 1f);
            lock (_sync)
            {
                _volume = clamped;
            }
        }
    }

    public string? CurrentSubtitle
    {
        get
        {
            lock (_sync)
            {
                return _currentSubtitle;
            }
        }
    }

    public long SubtitleSequence
    {
        get
        {
            lock (_sync)
            {
                return _subtitleSequence;
            }
        }
    }

    public void Speak(string text, bool interrupt = true)
    {
        if (_disposed || string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var display = SsmlProsodyBuilder.BuildDisplaySubtitle(text);
        if (display.Length == 0)
        {
            return;
        }

        VoicePersona persona;
        SpeechSpeed speed;
        bool shouldSpeakAudio;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            // Always update synchronized subtitle even when muted or TTS backend is unavailable
            _currentSubtitle = display;
            _subtitleSequence++;
            shouldSpeakAudio = IsAvailable && _enabled;
            persona = _persona;
            speed = _speed;
        }

        if (shouldSpeakAudio)
        {
            EnqueueRequest(text, display, persona, speed, interrupt);
        }
    }

    public void SpeakPreview(VoicePersona persona, bool forceWhenMuted = true)
    {
        if (_disposed)
        {
            return;
        }

        var descriptor = VoicePersonaCatalog.Get(persona);
        var display = SsmlProsodyBuilder.BuildDisplaySubtitle(descriptor.PreviewPhrase);
        SpeechSpeed speed;
        bool shouldSpeakAudio;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _currentSubtitle = display;
            _subtitleSequence++;
            shouldSpeakAudio = IsAvailable && (forceWhenMuted || _enabled);
            speed = _speed;
        }

        if (shouldSpeakAudio)
        {
            EnqueueRequest(descriptor.PreviewPhrase, display, persona, speed, interrupt: true);
        }
    }

    public void Stop()
    {
        if (_disposed)
        {
            return;
        }

        CancellationTokenSource oldCts;
        lock (_sync)
        {
            _queue.Clear();
            oldCts = _utteranceCts;
            _utteranceCts = new CancellationTokenSource();
            _isSpeaking = false;
            _currentSubtitle = null;
        }

        try
        {
            oldCts.Cancel();
            oldCts.Dispose();
        }
        catch
        {
            // Never throw from Stop.
        }

        _player.Stop();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _isSpeaking = false;

        CancellationTokenSource oldCts;
        lock (_sync)
        {
            _queue.Clear();
            oldCts = _utteranceCts;
        }

        try
        {
            oldCts.Cancel();
        }
        catch
        {
            // Ignore cancellation failure.
        }

        _player.Dispose();
        try
        {
            _signal.Set();
        }
        catch
        {
            // Ignore signal failure.
        }

        try
        {
            _worker?.Join(TimeSpan.FromMilliseconds(350));
        }
        catch
        {
            // Never hang on shutdown.
        }

        try
        {
            oldCts.Dispose();
            _signal.Dispose();
            _backend?.Dispose();
        }
        catch
        {
            // Never throw during disposal.
        }
    }

    private void EnqueueRequest(string rawText, string displaySubtitle, VoicePersona persona, SpeechSpeed speed, bool interrupt)
    {
        var clean = SsmlProsodyBuilder.PreprocessForSpeech(rawText);
        if (clean.Length == 0)
        {
            return;
        }

        CancellationTokenSource? toCancel = null;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            if (interrupt)
            {
                _queue.Clear();
                toCancel = _utteranceCts;
                _utteranceCts = new CancellationTokenSource();
            }
            else if (_queue.Count >= MaxQueueLength)
            {
                _queue.Dequeue();
            }

            _queue.Enqueue(new UtteranceRequest(clean, displaySubtitle, persona, speed, _utteranceCts.Token));
        }

        if (toCancel is not null)
        {
            try
            {
                toCancel.Cancel();
                toCancel.Dispose();
            }
            catch
            {
                // Ignore cancel failure.
            }

            _player.Stop();
        }

        try
        {
            _signal.Set();
        }
        catch
        {
            // Ignore signal failure after disposal race.
        }
    }

    private void WorkerLoop()
    {
        while (!_disposed)
        {
            UtteranceRequest? next = null;
            float volume = 1f;

            lock (_sync)
            {
                if (_queue.Count > 0)
                {
                    next = _queue.Dequeue();
                    volume = _volume;
                }
            }

            if (next is null)
            {
                try
                {
                    _signal.WaitOne(120);
                }
                catch
                {
                    return;
                }

                continue;
            }

            if (_disposed || next.Token.IsCancellationRequested)
            {
                continue;
            }

            try
            {
                lock (_sync)
                {
                    _currentSubtitle = next.DisplaySubtitle;
                    _isSpeaking = true;
                }

                var wav = GetOrSynthesizeProcessedWav(next.Text, next.Persona, next.Speed);
                if (wav is not null && !_disposed && !next.Token.IsCancellationRequested)
                {
                    _player.PlayBlocking(wav, volume, next.Token);
                }
            }
            catch
            {
                // Contract: speech worker must never crash the host process.
            }
            finally
            {
                lock (_sync)
                {
                    _isSpeaking = _queue.Count > 0 && !_disposed;
                }
            }
        }
    }

    private byte[]? GetOrSynthesizeProcessedWav(string cleanText, VoicePersona persona, SpeechSpeed speed)
    {
        var key = new CacheKey(cleanText, persona, speed);

        lock (_sync)
        {
            if (_cacheMap.TryGetValue(key, out var existing))
            {
                _cacheOrder.Remove(existing);
                _cacheOrder.AddFirst(existing);
                return existing.Value.WavBytes;
            }
        }

        if (_backend is null || _disposed)
        {
            return null;
        }

        var raw = _backend.Synthesize(cleanText, persona, speed);
        if (raw is null || raw.WavBytes.Length < 44)
        {
            return null;
        }

        var sculpted = VoiceProsodyDsp.ProcessWav(raw.WavBytes, persona);

        // Cache short-to-medium utterances (<= 160 chars, <= 192 KB) within strict 6 MB RAM budget
        if (cleanText.Length <= 160 && sculpted.Length <= 196_608)
        {
            lock (_sync)
            {
                if (!_cacheMap.ContainsKey(key))
                {
                    var node = new LinkedListNode<CacheEntry>(new CacheEntry(key, sculpted));
                    _cacheOrder.AddFirst(node);
                    _cacheMap[key] = node;
                    _cacheTotalBytes += sculpted.Length;

                    while ((_cacheOrder.Count > MaxCacheEntries || _cacheTotalBytes > MaxCacheBytes)
                        && _cacheOrder.Last is { } oldest)
                    {
                        _cacheOrder.RemoveLast();
                        _cacheMap.Remove(oldest.Value.Key);
                        _cacheTotalBytes = Math.Max(0, _cacheTotalBytes - oldest.Value.WavBytes.Length);
                    }
                }
            }
        }

        return sculpted;
    }

    private static IReadOnlyList<VoicePersona> ResolveDistinctPersonas(IVoiceSynthesizerBackend? backend)
    {
        if (backend is null || !backend.IsAvailable)
            return [VoicePersona.LalaJovem];

        if (backend is LayeredVoiceBackend layered)
            return layered.GetAvailableDistinctPersonas();

        var list = new List<VoicePersona>(3);
        foreach (var desc in VoicePersonaCatalog.All)
        {
            if (backend.HasDistinctVoiceFor(desc.Persona))
                list.Add(desc.Persona);
        }

        if (list.Count == 0)
            list.Add(VoicePersona.LalaJovem);

        return list;
    }

    private static IVoiceSynthesizerBackend? CreateDefaultBackend(string? dataRoot)
    {
        IVoiceSynthesizerBackend? osFallback = null;
        try
        {
            var oneCore = new WinRtOneCoreSpeechBackend();
            if (oneCore.IsAvailable)
            {
                osFallback = oneCore;
            }
            else
            {
                oneCore.Dispose();
            }
        }
        catch
        {
            // Fall through to SAPI5 backend.
        }

        if (osFallback is null)
        {
            try
            {
                var sapi = new Sapi5SpeechBackend();
                if (sapi.IsAvailable)
                {
                    osFallback = sapi;
                }
                else
                {
                    sapi.Dispose();
                }
            }
            catch
            {
                // No Windows TTS backend available.
            }
        }

        var closedBank = ClosedAudioBankStore.LoadDefault(dataRoot);
        PiperOnnxVoiceBackend? neural = null;
        try
        {
            var candidate = new PiperOnnxVoiceBackend(dataRoot);
            if (candidate.IsAvailable)
                neural = candidate;
            else
                candidate.Dispose();
        }
        catch
        {
            // Optional local ONNX pack unavailable.
        }

        var layered = new LayeredVoiceBackend(closedBank, neural, osFallback);
        if (layered.IsAvailable)
            return layered;

        layered.Dispose();
        return null;
    }

    private sealed record UtteranceRequest(string Text, string DisplaySubtitle, VoicePersona Persona, SpeechSpeed Speed, CancellationToken Token);
    private readonly record struct CacheKey(string Text, VoicePersona Persona, SpeechSpeed Speed);
    private readonly record struct CacheEntry(CacheKey Key, byte[] WavBytes);
}
