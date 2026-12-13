using AlphaKids.Domain.Worlds;
using AlphaKids.Infrastructure.Audio;
using Raylib_cs;

namespace AlphaKids.Game.Audio;

/// <summary>
/// Motor de SFX, Ambiências e Trilhas Adaptativas em 3 Stems 100% Baseado em Manifesto Pré-Gravado
/// (ISO Fase 0 / WBS 0.3 — REQ-ARC-002, REQ-AUD-002, REQ-AUD-004, REQ-AUD-005).
/// Substitui definitivamente <c>ProceduralAudio</c> e <c>BrazilianMusicComposer</c>:
/// <list type="bullet">
///   <item>Reproduz SFX de madeira e pedagógicos pré-gravados (<c>resident_ram</c> WAV, latência &lt; 5 ms) com grupos anti-repetição;</item>
///   <item>Faz streaming OGG Vorbis do stem musical ativo + ambiência da ilha com residência única de bioma;</item>
///   <item>Aplica <c>auto-ducking</c> suave de -9 dB (ganho × 0,3548, ataque 120 ms, retorno 350 ms) enquanto houver fala ativa.</item>
/// </list>
/// </summary>
public sealed class ManifestSoundEffects : ISoundEffects
{
    /// <summary>Atenuação linear correspondente a -9,0 dB na trilha musical durante locução ativa (REQ-AUD-004).</summary>
    public const float VoiceDuckLinearMultiplier = 0.3548134f;

    private readonly AudioManifestCatalog _catalog;
    private readonly Dictionary<string, Sound> _loadedSfx = new(StringComparer.OrdinalIgnoreCase);

    private float _effectsVolume = 0.8f;
    private float _musicVolume = 0.35f;
    private bool _musicEnabled = true;
    private WorldTheme _activeTheme = WorldTheme.Praia;
    private MusicIntensityTier _activeIntensity = MusicIntensityTier.Stem3Full;

    private bool _hasMusicStream;
    private Music _musicStream;
    private string? _loadedMusicClipId;

    private bool _hasAmbienceStream;
    private Music _ambienceStream;
    private string? _loadedAmbienceClipId;

    private float _duckMultiplier = 1f;
    private bool _disposed;

    public ManifestSoundEffects(AudioManifestCatalog catalog)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        ReloadThemeStreams();
    }

    public WorldTheme ActiveMusicTheme => _activeTheme;
    public MusicIntensityTier ActiveMusicIntensity => _activeIntensity;
    public float CurrentDuckMultiplier => _duckMultiplier;

    public float EffectsVolume
    {
        get => _effectsVolume;
        set
        {
            _effectsVolume = Math.Clamp(value, 0f, 1f);
            if (IsAudioReadySafe())
            {
                foreach (var snd in _loadedSfx.Values)
                    Raylib.SetSoundVolume(snd, _effectsVolume);
            }
        }
    }

    public float MusicVolume
    {
        get => _musicVolume;
        set
        {
            _musicVolume = Math.Clamp(value, 0f, 1f);
            ApplyStreamVolumes();
        }
    }

    public bool MusicEnabled
    {
        get => _musicEnabled;
        set
        {
            _musicEnabled = value;
            if (!value)
                StopThemeStreams();
            else
                ReloadThemeStreams();
        }
    }

    public void SetMusicTheme(WorldTheme theme)
    {
        if (_activeTheme == theme && (_hasMusicStream || !IsAudioReadySafe()))
            return;

        _activeTheme = theme;
        ReloadThemeStreams();
    }

    public void SetMusicIntensity(MusicIntensityTier intensity)
    {
        if (_activeIntensity == intensity && (_hasMusicStream || !IsAudioReadySafe()))
            return;

        _activeIntensity = intensity;
        ReloadThemeStreams();
    }

    public void Play(SfxId sfx)
    {
        if (_disposed || _effectsVolume <= 0.001f)
            return;

        AudioClipSpec? clip = sfx switch
        {
            SfxId.Click => _catalog.TryPickVariation("sfx_ui_wood_tap", out var c) ? c : ResolveById("SFX-UI-001"),
            SfxId.Correct => _catalog.TryPickVariation("sfx_ped_correct", out var c) ? c : ResolveById("SFX-PED-001"),
            SfxId.TryAgain => ResolveById("SFX-PED-004"),
            SfxId.Sparkle => ResolveById("SFX-PED-006"),
            SfxId.Fanfare => ResolveById("SFX-PED-010"),
            SfxId.Unlock => ResolveById("SFX-PED-011"),
            SfxId.Whoosh => ResolveById("SFX-PED-012"),
            SfxId.Pop => ResolveById("SFX-MG-001"),
            SfxId.Drum => ResolveById("SFX-MG-005"),
            SfxId.Splash => ResolveById("SFX-MG-010"),
            SfxId.PageTurn => ResolveById("SFX-MG-011"),
            _ => ResolveById("SFX-UI-001"),
        };

        if (clip is not null)
            PlayClipSpec(clip);
    }

    /// <summary>Dispara qualquer SFX do manifesto diretamente pelo seu ID único (ex.: <c>"SFX-UI-005"</c>).</summary>
    public void PlayClipId(string clipId)
    {
        if (_disposed || _effectsVolume <= 0.001f || string.IsNullOrWhiteSpace(clipId))
            return;

        if (_catalog.TryGetById(clipId, out var clip))
            PlayClipSpec(clip);
    }

    public void Update(float dt = 1f / 60f, bool voiceActive = false)
    {
        if (_disposed || dt <= 0f || !float.IsFinite(dt))
            return;

        // Auto-ducking suave: ataque 120 ms para -9 dB quando voz fala, retorno 350 ms quando voz silencia (REQ-AUD-004)
        var targetDuck = voiceActive ? VoiceDuckLinearMultiplier : 1f;
        var speed = voiceActive ? (1f / 0.12f) : (1f / 0.35f);
        _duckMultiplier = MoveTowards(_duckMultiplier, targetDuck, (1f - VoiceDuckLinearMultiplier) * speed * dt);

        if (!_musicEnabled || !IsAudioReadySafe())
            return;

        ApplyStreamVolumes();

        if (_hasMusicStream)
            Raylib.UpdateMusicStream(_musicStream);
        if (_hasAmbienceStream)
            Raylib.UpdateMusicStream(_ambienceStream);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        UnloadThemeStreams();

        if (IsAudioReadySafe())
        {
            foreach (var snd in _loadedSfx.Values)
                Raylib.UnloadSound(snd);
        }

        _loadedSfx.Clear();
    }

    public static string MapThemeToMusicClipId(WorldTheme theme, MusicIntensityTier intensity)
    {
        var isl = theme switch
        {
            WorldTheme.Praia => 1,
            WorldTheme.Floresta => 2,
            WorldTheme.Arraial => 3,
            WorldTheme.Rio => 4,
            WorldTheme.Folclore => 5,
            _ => 1,
        };
        var stem = Math.Clamp((int)intensity, 1, 3);
        return $"MUS-ISL-0{isl}-S{stem}";
    }

    public static string MapThemeToAmbienceClipId(WorldTheme theme) => theme switch
    {
        WorldTheme.Praia => "AMB-ISL-01",
        WorldTheme.Floresta => "AMB-ISL-02",
        WorldTheme.Arraial => "AMB-ISL-03",
        WorldTheme.Rio => "AMB-ISL-04",
        WorldTheme.Folclore => "AMB-ISL-05",
        _ => "AMB-ISL-01",
    };

    private AudioClipSpec? ResolveById(string id) =>
        _catalog.TryGetById(id, out var clip) ? clip : null;

    private void PlayClipSpec(AudioClipSpec clip)
    {
        if (!IsAudioReadySafe() || !_catalog.TryResolveExistingAudioFile(clip, out var fullPath))
            return; // Fallback silencioso seguro enquanto o arquivo físico estiver pending_recording (REQ-AUD-005)

        try
        {
            if (!_loadedSfx.TryGetValue(clip.Id, out var snd))
            {
                snd = Raylib.LoadSound(fullPath);
                _loadedSfx[clip.Id] = snd;
            }

            Raylib.SetSoundVolume(snd, _effectsVolume);
            Raylib.PlaySound(snd);
        }
        catch
        {
            // Nunca interrompe o loop de 60 FPS por falha de codec opcional.
        }
    }

    private void ReloadThemeStreams()
    {
        if (_disposed || !_musicEnabled || !IsAudioReadySafe())
            return;

        var musicId = MapThemeToMusicClipId(_activeTheme, _activeIntensity);
        if (!string.Equals(_loadedMusicClipId, musicId, StringComparison.Ordinal))
        {
            UnloadSingleMusic(ref _hasMusicStream, ref _musicStream, ref _loadedMusicClipId);
            if (_catalog.TryGetById(musicId, out var mClip) && _catalog.TryResolveExistingAudioFile(mClip, out var mPath))
            {
                try
                {
                    _musicStream = Raylib.LoadMusicStream(mPath);
                    _musicStream.Looping = true;
                    Raylib.PlayMusicStream(_musicStream);
                    _hasMusicStream = true;
                    _loadedMusicClipId = musicId;
                }
                catch
                {
                    _hasMusicStream = false;
                }
            }
        }

        var ambId = MapThemeToAmbienceClipId(_activeTheme);
        if (!string.Equals(_loadedAmbienceClipId, ambId, StringComparison.Ordinal))
        {
            UnloadSingleMusic(ref _hasAmbienceStream, ref _ambienceStream, ref _loadedAmbienceClipId);
            if (_catalog.TryGetById(ambId, out var aClip) && _catalog.TryResolveExistingAudioFile(aClip, out var aPath))
            {
                try
                {
                    _ambienceStream = Raylib.LoadMusicStream(aPath);
                    _ambienceStream.Looping = true;
                    Raylib.PlayMusicStream(_ambienceStream);
                    _hasAmbienceStream = true;
                    _loadedAmbienceClipId = ambId;
                }
                catch
                {
                    _hasAmbienceStream = false;
                }
            }
        }

        ApplyStreamVolumes();
    }

    private void ApplyStreamVolumes()
    {
        if (!IsAudioReadySafe())
            return;

        var effMusic = Math.Clamp(_musicVolume * _duckMultiplier, 0f, 1f);
        if (_hasMusicStream)
            Raylib.SetMusicVolume(_musicStream, effMusic);

        var effAmb = Math.Clamp(_musicVolume * 0.72f * _duckMultiplier, 0f, 1f);
        if (_hasAmbienceStream)
            Raylib.SetMusicVolume(_ambienceStream, effAmb);
    }

    private void StopThemeStreams()
    {
        if (!IsAudioReadySafe())
            return;

        if (_hasMusicStream)
            Raylib.StopMusicStream(_musicStream);
        if (_hasAmbienceStream)
            Raylib.StopMusicStream(_ambienceStream);
    }

    private void UnloadThemeStreams()
    {
        UnloadSingleMusic(ref _hasMusicStream, ref _musicStream, ref _loadedMusicClipId);
        UnloadSingleMusic(ref _hasAmbienceStream, ref _ambienceStream, ref _loadedAmbienceClipId);
    }

    private static void UnloadSingleMusic(ref bool hasStream, ref Music stream, ref string? loadedId)
    {
        if (hasStream && IsAudioReadySafe())
        {
            Raylib.StopMusicStream(stream);
            Raylib.UnloadMusicStream(stream);
        }

        hasStream = false;
        stream = default;
        loadedId = null;
    }

    private static float MoveTowards(float current, float target, float maxDelta)
    {
        if (MathF.Abs(target - current) <= maxDelta)
            return target;
        return current + (MathF.Sign(target - current) * maxDelta);
    }

    private static bool IsAudioReadySafe()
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
}
