using System.Diagnostics;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Progress;
using AlphaKids.Infrastructure.Audio;
using Raylib_cs;

namespace AlphaKids.Game.Audio;

/// <summary>
/// Motor de Voz 100% Baseado em Manifesto Pré-Gravado (ISO Fase 0 / WBS 0.3 — REQ-ARC-002, REQ-AUD-001..005).
/// Substitui definitivamente todo o TTS sintetizado (SAPI5 / WinRT OneCore / Piper ONNX):
/// <list type="bullet">
///   <item>Carrega fonemas e sílabas curtas (<c>resident_ram</c> WAV PCM16) com latência &lt; 5 ms e falas longas por streaming OGG Vorbis;</item>
///   <item>Amostra <see cref="CurrentSpeechAmplitude"/> em O(1) a 60 Hz do campo <c>lipSyncEnvelope60Hz</c> (0% DSP CPU, 0 B/frame GC);</item>
///   <item>Aplica anti-spam (<c>debounce</c> 180 ms), fila de prioridade e micro-fade de 15 ms na interrupção sem cliques;</item>
///   <item>Opera <c>MissingAudioFallback</c> determinístico durante o desenvolvimento (mantém legenda, envelope suave e registro de pendências).</item>
/// </list>
/// </summary>
public sealed class ManifestSpeechService : ISpeechService
{
    private const int MaxQueueSize = 8;
    private const float FadeOutDurationSec = 0.015f;

    private static readonly IReadOnlyList<VoicePersona> SupportedPersonas =
    [
        VoicePersona.LalaJovem,
        VoicePersona.LucasJovem,
        VoicePersona.BiaSuave,
    ];

    private readonly AudioManifestCatalog _catalog;
    private readonly Dictionary<string, Sound> _residentSounds = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _missingLoggedIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<QueuedVoiceItem> _queue = new(MaxQueueSize);

    private VoicePersona _persona = VoicePersona.LalaJovem;
    private string? _voiceName;
    private SpeechSpeed _speed = SpeechSpeed.Normal;
    private float _volume = 1f;
    private bool _enabled = true;
    private string? _currentSubtitle;
    private long _subtitleSequence;

    private AudioClipSpec? _activeClip;
    private ActivePlaybackKind _activeKind = ActivePlaybackKind.None;
    private Sound _activeSound;
    private Music _activeMusic;
    private float _activeElapsedSec;
    private float _activeDurationSec;
    private float _fadeOutRemainingSec;
    private QueuedVoiceItem? _pendingAfterFade;

    private string? _lastTriggeredKey;
    private long _lastTriggeredTimestamp;
    private int _fallbackCount;
    private bool _disposed;

    public ManifestSpeechService(AudioManifestCatalog catalog)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    public AudioManifestCatalog Catalog => _catalog;
    public bool IsAvailable => _catalog.TotalClips > 0;
    public bool IsSpeaking => !_disposed && _activeKind != ActivePlaybackKind.None;

    public bool Enabled
    {
        get => _enabled;
        set
        {
            _enabled = value;
            if (!value)
                StopPlaybackOnly();
        }
    }

    public VoicePersona Persona
    {
        get => _persona;
        set
        {
            _persona = Enum.IsDefined(value) ? value : VoicePersona.LalaJovem;
            _voiceName = null;
        }
    }

    public IReadOnlyList<VoicePersona> AvailableDistinctPersonas => SupportedPersonas;

    public string VoiceName => _voiceName ??= VoicePersonaCatalog.Get(_persona).DisplayName;

    public string EngineName => "Manifesto Pré-Gravado ISO 1.0 (Zero TTS)";

    public SpeechSpeed Speed
    {
        get => _speed;
        set => _speed = Enum.IsDefined(value) ? value : SpeechSpeed.Normal;
    }

    public float Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0f, 1f);
            ApplyActiveGain(1f);
        }
    }

    public float CurrentSpeechAmplitude
    {
        get
        {
            if (_disposed || _activeKind == ActivePlaybackKind.None || !_enabled)
                return 0f;

            if (_activeClip is not null)
                return _activeClip.SampleLipSyncAmplitude(_activeElapsedSec);

            // Clipe dinâmico sem entrada no manifesto durante dev: envelope suave
            if (_activeElapsedSec >= _activeDurationSec)
                return 0f;
            return 0.35f + (0.28f * MathF.Sin(_activeElapsedSec * 20f));
        }
    }

    public string? CurrentSubtitle => _currentSubtitle;
    public long SubtitleSequence => _subtitleSequence;
    public int MissingFallbackCount => _fallbackCount;
    public IReadOnlyCollection<string> MissingLoggedClipIds => _missingLoggedIds;

    public SpeechDiagnosticsSnapshot GetDiagnostics() => new(
        PrimaryEngine: EngineName,
        DistinctVoiceCount: SupportedPersonas.Count,
        ClosedBankClipCount: _catalog.MasteredClipCount,
        NeuralOnnxReady: false,
        NeuralOnnxModelLabel: $"Catálogo ISO ({_catalog.MasteredClipCount}/{_catalog.TotalClips} gravados)",
        FallbackCount: _fallbackCount);

    /// <summary>Reproduz um clipe explícito pelo ID normativo (ex.: <c>"VOX-FON-010"</c>, <c>"VOX-LET-F"</c>, <c>"VOX-MAP-001"</c>).</summary>
    public void SpeakClipId(string clipId, bool interrupt = true)
    {
        if (_disposed || string.IsNullOrWhiteSpace(clipId))
            return;

        if (_catalog.TryGetById(clipId, out var clip))
            DispatchResolved(clip, clip.TranscriptPtBr, interrupt, forcePlayWhenMuted: false);
        else
            Speak(clipId, interrupt);
    }

    /// <summary>Reproduz uma variação sem repetição consecutiva de um grupo de feedback (ex.: <c>"fdb_correct_first"</c> — REQ-AUD-002).</summary>
    public void SpeakVariationGroup(string variationGroup, bool interrupt = true)
    {
        if (_disposed || string.IsNullOrWhiteSpace(variationGroup))
            return;

        if (_catalog.TryPickVariation(variationGroup, out var clip))
            DispatchResolved(clip, clip.TranscriptPtBr, interrupt, forcePlayWhenMuted: false);
    }

    public void Speak(string text, bool interrupt = true)
    {
        if (_disposed)
            return;

        var cleanSubtitle = SubtitleTextSanitizer.SanitizeDisplaySubtitle(text);
        if (cleanSubtitle.Length == 0)
            return;

        _catalog.TryResolveUtterance(cleanSubtitle, _persona, out var resolvedClip);
        DispatchResolved(resolvedClip, resolvedClip?.TranscriptPtBr is { Length: > 0 } t ? t : cleanSubtitle, interrupt, forcePlayWhenMuted: false);
    }

    public void SpeakPreview(VoicePersona persona, bool forceWhenMuted = true)
    {
        if (_disposed)
            return;

        var desc = VoicePersonaCatalog.Get(persona);
        _catalog.TryResolveUtterance(desc.PreviewPhrase, persona, out var clip);
        DispatchResolved(clip, desc.PreviewPhrase, interrupt: true, forcePlayWhenMuted: forceWhenMuted);
    }

    public void Stop()
    {
        _queue.Clear();
        _pendingAfterFade = null;
        _fadeOutRemainingSec = 0f;
        StopPlaybackOnly();
        _currentSubtitle = null;
    }

    /// <summary>Avança streaming OGG, micro-fades de 15 ms, fila de locuções e temporizador do fallback seguro (0 B/frame GC).</summary>
    public void Update(float dt)
    {
        if (_disposed || dt <= 0f || !float.IsFinite(dt))
            return;

        if (_fadeOutRemainingSec > 0f)
        {
            _fadeOutRemainingSec = MathF.Max(0f, _fadeOutRemainingSec - dt);
            ApplyActiveGain(_fadeOutRemainingSec / FadeOutDurationSec);

            if (_fadeOutRemainingSec <= 0f)
            {
                StopActiveBackendImmediate();
                if (_pendingAfterFade is { } next)
                {
                    _pendingAfterFade = null;
                    StartItemImmediate(next);
                }
            }

            return;
        }

        if (_activeKind == ActivePlaybackKind.None)
        {
            if (_queue.Count > 0)
                StartItemImmediate(_queue.Dequeue());
            return;
        }

        _activeElapsedSec += dt;

        var finished = false;
        switch (_activeKind)
        {
            case ActivePlaybackKind.ResidentSound:
                if (!IsAudioDeviceReadySafe() || !Raylib.IsSoundPlaying(_activeSound) || _activeElapsedSec >= _activeDurationSec + 0.15f)
                    finished = true;
                break;

            case ActivePlaybackKind.StreamMusic:
                if (IsAudioDeviceReadySafe())
                {
                    Raylib.UpdateMusicStream(_activeMusic);
                    if (!Raylib.IsMusicStreamPlaying(_activeMusic) || _activeElapsedSec >= _activeDurationSec + 0.15f)
                        finished = true;
                }
                else
                {
                    finished = true;
                }

                break;

            case ActivePlaybackKind.VirtualFallback:
                if (_activeElapsedSec >= _activeDurationSec)
                    finished = true;
                break;
        }

        if (finished)
        {
            StopActiveBackendImmediate();
            if (_queue.Count > 0)
                StartItemImmediate(_queue.Dequeue());
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _queue.Clear();
        _pendingAfterFade = null;
        StopActiveBackendImmediate();

        if (IsAudioDeviceReadySafe())
        {
            foreach (var snd in _residentSounds.Values)
                Raylib.UnloadSound(snd);
        }

        _residentSounds.Clear();
    }

    private void DispatchResolved(AudioClipSpec? clip, string displaySubtitle, bool interrupt, bool forcePlayWhenMuted)
    {
        var debounceKey = clip?.Id ?? displaySubtitle;
        var debounceWindowMs = clip?.DebounceMs ?? 180;
        var nowTicks = Stopwatch.GetTimestamp();
        if (string.Equals(_lastTriggeredKey, debounceKey, StringComparison.Ordinal))
        {
            var elapsedMs = (nowTicks - _lastTriggeredTimestamp) * 1000.0 / Stopwatch.Frequency;
            if (elapsedMs < debounceWindowMs)
                return;
        }

        _lastTriggeredKey = debounceKey;
        _lastTriggeredTimestamp = nowTicks;

        // Legenda acessível WCAG AAA atualiza sempre, mesmo com narração muda (REQ-ACC-003)!
        _currentSubtitle = displaySubtitle;
        _subtitleSequence++;

        if (!_enabled && !forcePlayWhenMuted)
            return;

        var item = new QueuedVoiceItem(clip, displaySubtitle);

        if (_activeKind == ActivePlaybackKind.None)
        {
            StartItemImmediate(item);
            return;
        }

        var policy = interrupt
            ? AudioInterruptPolicy.CancelPreviousFade15Ms
            : (clip?.InterruptPolicy ?? AudioInterruptPolicy.EnqueueIfBusy);

        if (policy == AudioInterruptPolicy.DropIfBusy)
            return;

        if (policy == AudioInterruptPolicy.EnqueueIfBusy && !interrupt)
        {
            if (_queue.Count < MaxQueueSize)
                _queue.Enqueue(item);
            return;
        }

        // Cancelamento suave com micro-rampa de 15 ms para zero estalo acústico (REQ-AUD-004)
        _queue.Clear();
        if (_activeKind is ActivePlaybackKind.ResidentSound or ActivePlaybackKind.StreamMusic && IsAudioDeviceReadySafe())
        {
            _pendingAfterFade = item;
            _fadeOutRemainingSec = FadeOutDurationSec;
        }
        else
        {
            StopActiveBackendImmediate();
            StartItemImmediate(item);
        }
    }

    private void StartItemImmediate(QueuedVoiceItem item)
    {
        _activeClip = item.Clip;
        _activeElapsedSec = 0f;

        var rateMult = VoicePersonaCatalog.ComputeEffectiveRate(_persona, _speed);
        var baseDurationSec = item.Clip is not null
            ? Math.Max(0.12f, item.Clip.DurationMs / 1000f)
            : Math.Max(1.6f, item.Subtitle.Length / 14f);
        _activeDurationSec = baseDurationSec / Math.Max(0.75f, rateMult);

        if (item.Clip is not null && IsAudioDeviceReadySafe() && _catalog.TryResolveExistingAudioFile(item.Clip, out var fullPath))
        {
            try
            {
                if (item.Clip.LoadStrategy == AudioLoadStrategy.ResidentRam
                    || fullPath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                {
                    if (!_residentSounds.TryGetValue(item.Clip.Id, out var snd))
                    {
                        snd = Raylib.LoadSound(fullPath);
                        _residentSounds[item.Clip.Id] = snd;
                    }

                    _activeSound = snd;
                    Raylib.SetSoundVolume(_activeSound, _volume);
                    Raylib.SetSoundPitch(_activeSound, rateMult);
                    Raylib.PlaySound(_activeSound);
                    _activeKind = ActivePlaybackKind.ResidentSound;
                    return;
                }

                var music = Raylib.LoadMusicStream(fullPath);
                music.Looping = false;
                _activeMusic = music;
                Raylib.SetMusicVolume(_activeMusic, _volume);
                Raylib.SetMusicPitch(_activeMusic, rateMult);
                Raylib.PlayMusicStream(_activeMusic);
                _activeKind = ActivePlaybackKind.StreamMusic;
                return;
            }
            catch
            {
                // Degrada com segurança para o fallback determinístico abaixo (REQ-AUD-005).
            }
        }

        // Fallback seguro de desenvolvimento para clipes ainda pendentes de gravação (REQ-AUD-005)
        _fallbackCount++;
        if (item.Clip is not null)
            _missingLoggedIds.Add(item.Clip.Id);
        _activeKind = ActivePlaybackKind.VirtualFallback;
    }

    private void StopPlaybackOnly()
    {
        _queue.Clear();
        _pendingAfterFade = null;
        _fadeOutRemainingSec = 0f;
        StopActiveBackendImmediate();
    }

    private void StopActiveBackendImmediate()
    {
        if (IsAudioDeviceReadySafe())
        {
            if (_activeKind == ActivePlaybackKind.ResidentSound)
            {
                Raylib.StopSound(_activeSound);
            }
            else if (_activeKind == ActivePlaybackKind.StreamMusic)
            {
                Raylib.StopMusicStream(_activeMusic);
                Raylib.UnloadMusicStream(_activeMusic);
            }
        }

        _activeSound = default;
        _activeMusic = default;
        _activeClip = null;
        _activeElapsedSec = 0f;
        _activeDurationSec = 0f;
        _activeKind = ActivePlaybackKind.None;
    }

    private void ApplyActiveGain(float fadeMultiplier)
    {
        if (!IsAudioDeviceReadySafe())
            return;

        var g = Math.Clamp(_volume * fadeMultiplier, 0f, 1f);
        if (_activeKind == ActivePlaybackKind.ResidentSound)
            Raylib.SetSoundVolume(_activeSound, g);
        else if (_activeKind == ActivePlaybackKind.StreamMusic)
            Raylib.SetMusicVolume(_activeMusic, g);
    }

    private static bool IsAudioDeviceReadySafe()
    {
        try
        {
            return Raylib.IsWindowReady() && Raylib.IsAudioDeviceReady();
        }
        catch
        {
            return false;
        }
    }

    private enum ActivePlaybackKind : byte
    {
        None = 0,
        ResidentSound = 1,
        StreamMusic = 2,
        VirtualFallback = 3,
    }

    private readonly record struct QueuedVoiceItem(AudioClipSpec? Clip, string Subtitle);
}
