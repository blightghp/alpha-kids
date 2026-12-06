using System.Buffers.Binary;
using AlphaKids.Domain.Worlds;
using AlphaKids.Infrastructure.Audio;
using Raylib_cs;

namespace AlphaKids.Game.Audio;

/// <summary>
/// Synthesizes warm, child-friendly procedural sound effects and drives strict Single-Biome Residency
/// Brazilian atmospheric background themes (<see cref="BrazilianMusicComposer"/>) with smooth crossfades
/// and automatic voice ducking when narration speaks.
/// Gracefully becomes a no-op if the Raylib audio device is not ready.
/// </summary>
public sealed class ProceduralAudio : ISoundEffects
{
    private const int SampleRate = 44_100;
    private const double TwoPi = Math.PI * 2.0;

    private readonly Dictionary<SfxId, Sound> _sounds = [];
    private readonly bool _ready;
    private readonly object _swapLock = new();

    private bool _hasBgMusic;
    private Sound _bgMusic;
    private WorldTheme _activeTheme = WorldTheme.Praia;
    private WorldTheme _requestedTheme = WorldTheme.Praia;
    private MusicIntensityTier _activeIntensity = MusicIntensityTier.Stem3Full;
    private MusicIntensityTier _requestedIntensity = MusicIntensityTier.Stem3Full;
    private byte[]? _pendingThemeWav;
    private WorldTheme _pendingThemeId;
    private MusicIntensityTier _pendingIntensity;
    private bool _synthesizingTheme;

    private float _effectsVolume = 0.8f;
    private float _musicVolume = 0.35f;
    private bool _musicEnabled = true;
    private float _duckGain = 1f;
    private float _duckHoldRemaining;
    private float _transitionGain = 1f;
    private bool _disposed;

    public ProceduralAudio()
    {
        if (!IsAudioReady())
        {
            return;
        }

        _ready = true;

        LoadSfx(SfxId.Click, SynthClick());
        LoadSfx(SfxId.Pop, SynthPop());
        LoadSfx(SfxId.Correct, SynthCorrect());
        LoadSfx(SfxId.TryAgain, SynthTryAgain());
        LoadSfx(SfxId.Sparkle, SynthSparkle());
        LoadSfx(SfxId.Drum, SynthDrum());
        LoadSfx(SfxId.Whoosh, SynthWhoosh());
        LoadSfx(SfxId.Splash, SynthSplash());
        LoadSfx(SfxId.PageTurn, SynthPageTurn());
        LoadSfx(SfxId.Fanfare, SynthFanfare());
        LoadSfx(SfxId.Unlock, SynthUnlock());

        // Start asynchronously synthesizing the default Praia Bossa Nova theme so startup is instant
        BeginAsyncThemeSynthesis(WorldTheme.Praia, _requestedIntensity);
    }

    public WorldTheme ActiveMusicTheme => _requestedTheme;
    public MusicIntensityTier ActiveMusicIntensity => _requestedIntensity;

    public float EffectsVolume
    {
        get => _effectsVolume;
        set
        {
            _effectsVolume = Math.Clamp(value, 0f, 1f);
            if (!_ready || _disposed || !IsAudioReady())
            {
                return;
            }

            foreach (var sound in _sounds.Values)
            {
                Raylib.SetSoundVolume(sound, _effectsVolume);
            }
        }
    }

    public float MusicVolume
    {
        get => _musicVolume;
        set
        {
            _musicVolume = Math.Clamp(value, 0f, 1f);
            if (!_ready || _disposed || !_hasBgMusic || !IsAudioReady())
            {
                return;
            }

            ApplyEffectiveMusicVolume();
            if (_musicVolume <= 0.01f && IsSoundPlaying(_bgMusic))
            {
                Raylib.StopSound(_bgMusic);
            }
        }
    }

    public bool MusicEnabled
    {
        get => _musicEnabled;
        set
        {
            _musicEnabled = value;
            if (!_ready || _disposed || !_hasBgMusic || !IsAudioReady())
            {
                return;
            }

            if (!_musicEnabled && IsSoundPlaying(_bgMusic))
            {
                Raylib.StopSound(_bgMusic);
            }
        }
    }

    public void SetMusicTheme(WorldTheme theme)
    {
        if (_requestedTheme == theme && (_hasBgMusic || _synthesizingTheme))
        {
            return;
        }

        _requestedTheme = theme;
        if (!_ready || _disposed || !IsAudioReady())
        {
            return;
        }

        BeginAsyncThemeSynthesis(theme, _requestedIntensity);
    }

    public void SetMusicIntensity(MusicIntensityTier intensity)
    {
        if (_requestedIntensity == intensity && (_hasBgMusic || _synthesizingTheme))
        {
            return;
        }

        _requestedIntensity = intensity;
        if (!_ready || _disposed || !IsAudioReady())
        {
            return;
        }

        BeginAsyncThemeSynthesis(_requestedTheme, intensity);
    }

    public void Play(SfxId sfx)
    {
        if (!_ready || _disposed || _effectsVolume <= 0.001f || !IsAudioReady())
        {
            return;
        }

        if (_sounds.TryGetValue(sfx, out var sound))
        {
            Raylib.SetSoundVolume(sound, _effectsVolume);
            Raylib.PlaySound(sound);
        }
    }

    public void Update(float dt = 1f / 60f, bool voiceActive = false)
    {
        if (!_ready || _disposed || !IsAudioReady())
        {
            return;
        }

        dt = Math.Clamp(dt, 0.001f, 0.1f);

        // 1. Broadcast-grade sidechain voice ducking (-10 dB = 0.316x, 80 ms attack, 180 ms hold, 450 ms release)
        //    Gives narration absolute intelligibility priority over background music with zero word-gap pumping!
        if (voiceActive)
        {
            _duckHoldRemaining = 0.18f;
        }
        else if (_duckHoldRemaining > 0f)
        {
            _duckHoldRemaining = MathF.Max(0f, _duckHoldRemaining - dt);
        }

        var duckActive = voiceActive || _duckHoldRemaining > 0f;
        var targetDuck = duckActive ? 0.316f : 1.0f;
        var duckRate = duckActive ? 12.5f : 2.2f;
        _duckGain += (targetDuck - _duckGain) * MathF.Min(1f, dt * duckRate);

        // 2. Strict Single-Biome Audio Residency crossfade swap (honors both theme & 3-stem intensity!)
        var wantSwap = _requestedTheme != _activeTheme || _requestedIntensity != _activeIntensity || !_hasBgMusic;
        if (wantSwap)
        {
            if (_hasBgMusic && _transitionGain > 0.02f)
            {
                // Smooth 220 ms fade-out before unloading previous biome theme
                _transitionGain = MathF.Max(0f, _transitionGain - (dt * 4.5f));
            }
            else
            {
                byte[]? readyWav = null;
                WorldTheme readyId = _activeTheme;
                MusicIntensityTier readyInt = _activeIntensity;
                lock (_swapLock)
                {
                    if (_pendingThemeWav is not null && _pendingThemeId == _requestedTheme && _pendingIntensity == _requestedIntensity)
                    {
                        readyWav = _pendingThemeWav;
                        readyId = _pendingThemeId;
                        readyInt = _pendingIntensity;
                        _pendingThemeWav = null;
                    }
                }

                if (readyWav is not null)
                {
                    if (_hasBgMusic)
                    {
                        if (IsSoundPlaying(_bgMusic))
                            Raylib.StopSound(_bgMusic);
                        Raylib.UnloadSound(_bgMusic);
                        _hasBgMusic = false;
                    }

                    if (TryLoadSound(readyWav, out var newSound))
                    {
                        _bgMusic = newSound;
                        _hasBgMusic = true;
                        _activeTheme = readyId;
                        _activeIntensity = readyInt;
                        _transitionGain = 0f;
                    }
                }
            }
        }
        else if (_transitionGain < 1f)
        {
            // Smooth 320 ms fade-in for the newly loaded Brazilian biome theme
            _transitionGain = MathF.Min(1f, _transitionGain + (dt * 3.1f));
        }

        if (!_hasBgMusic)
        {
            return;
        }

        var shouldPlay = _musicEnabled && _musicVolume > 0.01f;
        var playing = IsSoundPlaying(_bgMusic);

        if (shouldPlay)
        {
            ApplyEffectiveMusicVolume();
            if (!playing)
            {
                Raylib.PlaySound(_bgMusic);
            }
        }
        else if (playing)
        {
            Raylib.StopSound(_bgMusic);
        }
    }

    private void ApplyEffectiveMusicVolume()
    {
        if (!_hasBgMusic) return;
        var eff = Math.Clamp(_musicVolume * _duckGain * _transitionGain * 0.82f, 0f, 1f);
        Raylib.SetSoundVolume(_bgMusic, eff);
    }

    private void BeginAsyncThemeSynthesis(WorldTheme theme, MusicIntensityTier intensity)
    {
        lock (_swapLock)
        {
            _synthesizingTheme = true;
            _pendingThemeWav = null;
        }

        _ = Task.Run(() =>
        {
            try
            {
                var wav = BrazilianMusicComposer.ComposeThemeWav(theme, intensity);
                lock (_swapLock)
                {
                    if (!_disposed && theme == _requestedTheme && intensity == _requestedIntensity)
                    {
                        _pendingThemeWav = wav;
                        _pendingThemeId = theme;
                        _pendingIntensity = intensity;
                    }

                    _synthesizingTheme = false;
                }
            }
            catch
            {
                lock (_swapLock)
                {
                    _synthesizingTheme = false;
                }
            }
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (!_ready || !IsAudioReady())
        {
            _sounds.Clear();
            return;
        }

        if (_hasBgMusic)
        {
            if (IsSoundPlaying(_bgMusic))
            {
                Raylib.StopSound(_bgMusic);
            }

            Raylib.UnloadSound(_bgMusic);
        }

        foreach (var sound in _sounds.Values)
        {
            if (IsSoundPlaying(sound))
            {
                Raylib.StopSound(sound);
            }

            Raylib.UnloadSound(sound);
        }

        _sounds.Clear();
    }

    private void LoadSfx(SfxId id, byte[] wavBytes)
    {
        if (TryLoadSound(wavBytes, out var sound))
        {
            Raylib.SetSoundVolume(sound, _effectsVolume);
            _sounds[id] = sound;
        }
    }

    private static bool TryLoadSound(byte[] wavBytes, out Sound sound)
    {
        var wave = Raylib.LoadWaveFromMemory(".wav", wavBytes);
        bool validWave = Raylib.IsWaveValid(wave);
        if (!validWave)
        {
            sound = default;
            return false;
        }

        sound = Raylib.LoadSoundFromWave(wave);
        Raylib.UnloadWave(wave);

        bool validSound = Raylib.IsSoundValid(sound);
        return validSound;
    }

    private static bool IsAudioReady() => Raylib.IsAudioDeviceReady();

    private static bool IsSoundPlaying(Sound sound) => Raylib.IsSoundPlaying(sound);

    // -------------------------------------------------------------------------
    // Procedural SFX Synthesizers (all gentle, warm, dyslexia/child-friendly)
    // -------------------------------------------------------------------------

    /// <summary>Soft wooden marimba tap (~45 ms).</summary>
    private static byte[] SynthClick()
    {
        var samples = CreateBuffer(0.045);
        for (var i = 0; i < samples.Length; i++)
        {
            var t = (double)i / SampleRate;
            var env = AttackEnvelope(t, 0.002) * Math.Exp(-t * 95.0);
            var wood = Math.Sin(TwoPi * 720.0 * t)
                + (0.28 * Math.Sin(TwoPi * 2160.0 * t) * Math.Exp(-t * 140.0));
            samples[i] = wood * env * 0.52;
        }

        ApplyEdgeFade(samples, 0.002, 0.006);
        return EncodeWav(samples);
    }

    /// <summary>Cheerful upward pitch-swept bubble pop (~90 ms).</summary>
    private static byte[] SynthPop()
    {
        const double duration = 0.090;
        var samples = CreateBuffer(duration);
        var phase = 0.0;

        for (var i = 0; i < samples.Length; i++)
        {
            var t = (double)i / SampleRate;
            var u = t / duration;
            var freq = 340.0 + (560.0 * Math.Pow(u, 0.72));
            phase += TwoPi * freq / SampleRate;

            var env = AttackEnvelope(t, 0.004) * Math.Sin(Math.PI * Math.Pow(1.0 - u, 0.65));
            samples[i] = (Math.Sin(phase) + (0.15 * Math.Sin(phase * 2.0))) * env * 0.58;
        }

        ApplyEdgeFade(samples, 0.003, 0.008);
        return EncodeWav(samples);
    }

    /// <summary>Bright major arpeggio chime C5-E5-G5-C6 (~450 ms).</summary>
    private static byte[] SynthCorrect()
    {
        var samples = CreateBuffer(0.45);
        ReadOnlySpan<double> notes = [523.25, 659.25, 783.99, 1046.50]; // C5, E5, G5, C6

        for (var n = 0; n < notes.Length; n++)
        {
            var start = n * 0.072;
            var dur = 0.45 - start;
            var amp = n == notes.Length - 1 ? 0.36 : 0.30;
            AddTone(samples, start, dur, notes[n], amp, attackSec: 0.006, decayRate: 8.5, harm2: 0.26, harm3: 0.07);
        }

        ApplyEdgeFade(samples, 0.003, 0.025);
        return EncodeWav(samples);
    }

    /// <summary>Warm, gentle descending marimba/woodwind "hmm" (G4 -> E4, ~280 ms, never harsh).</summary>
    private static byte[] SynthTryAgain()
    {
        var samples = CreateBuffer(0.28);
        AddWarmMarimba(samples, startSec: 0.00, durationSec: 0.145, freqHz: 392.00, amplitude: 0.36); // G4
        AddWarmMarimba(samples, startSec: 0.12, durationSec: 0.160, freqHz: 329.63, amplitude: 0.34); // E4

        ApplyEdgeFade(samples, 0.006, 0.025);
        return EncodeWav(samples);
    }

    /// <summary>Shimmering high pentatonic twinkle (~380 ms).</summary>
    private static byte[] SynthSparkle()
    {
        var samples = CreateBuffer(0.38);
        ReadOnlySpan<double> notes = [783.99, 880.00, 1046.50, 1318.51, 1567.98]; // G5, A5, C6, E6, G6

        for (var n = 0; n < notes.Length; n++)
        {
            var start = n * 0.052;
            var dur = 0.38 - start;
            AddTone(samples, start, dur, notes[n], 0.22, attackSec: 0.004, decayRate: 13.0, harm2: 0.22, harm3: 0.12);
        }

        ApplyEdgeFade(samples, 0.003, 0.020);
        return EncodeWav(samples);
    }

    /// <summary>Warm Brazilian alfaia/surdo drum thump (~180 ms).</summary>
    private static byte[] SynthDrum()
    {
        var samples = CreateBuffer(0.18);
        var rng = new Random(106);
        var phase = 0.0;
        var filteredNoise = 0.0;

        for (var i = 0; i < samples.Length; i++)
        {
            var t = (double)i / SampleRate;

            // Pitch-dropping warm drum body (158 Hz -> 72 Hz)
            var freq = 72.0 + (86.0 * Math.Exp(-t * 32.0));
            phase += TwoPi * freq / SampleRate;
            var bodyEnv = AttackEnvelope(t, 0.003) * Math.Exp(-t * 17.0);
            var body = (Math.Sin(phase) + (0.20 * Math.Sin(phase * 1.5))) * bodyEnv * 0.68;

            // Soft membrane snap during first 25 ms
            var white = (rng.NextDouble() * 2.0) - 1.0;
            filteredNoise += 0.14 * (white - filteredNoise);
            var snapEnv = Math.Exp(-t * 160.0);
            var snap = filteredNoise * snapEnv * 0.32;

            samples[i] = body + snap;
        }

        ApplyEdgeFade(samples, 0.002, 0.015);
        return EncodeWav(samples);
    }

    /// <summary>Gentle filtered breathy air sweep (~220 ms).</summary>
    private static byte[] SynthWhoosh()
    {
        const double duration = 0.22;
        var samples = CreateBuffer(duration);
        var rng = new Random(207);
        var lp1 = 0.0;
        var lp2 = 0.0;

        for (var i = 0; i < samples.Length; i++)
        {
            var t = (double)i / SampleRate;
            var u = t / duration;
            var bell = Math.Sin(Math.PI * u);

            var white = (rng.NextDouble() * 2.0) - 1.0;
            // Sweep filter brightness gently up then down
            var alpha = 0.04 + (0.22 * bell * bell);
            lp1 += alpha * (white - lp1);
            lp2 += alpha * (lp1 - lp2);

            samples[i] = lp2 * bell * 0.55;
        }

        ApplyEdgeFade(samples, 0.008, 0.018);
        return EncodeWav(samples);
    }

    /// <summary>Cheerful water droplet plink (~200 ms).</summary>
    private static byte[] SynthSplash()
    {
        var samples = CreateBuffer(0.20);
        var rng = new Random(308);

        // Primary droplet chirp (480 Hz -> 1140 Hz)
        AddDroplet(samples, startSec: 0.000, durationSec: 0.068, startFreq: 480.0, endFreq: 1140.0, amplitude: 0.44);
        // Secondary mini-droplet (720 Hz -> 1320 Hz)
        AddDroplet(samples, startSec: 0.075, durationSec: 0.055, startFreq: 720.0, endFreq: 1320.0, amplitude: 0.28);

        // Delicate water froth
        var lp = 0.0;
        for (var i = 0; i < samples.Length; i++)
        {
            var t = (double)i / SampleRate;
            var white = (rng.NextDouble() * 2.0) - 1.0;
            lp += 0.16 * (white - lp);
            var env = AttackEnvelope(t, 0.008) * Math.Exp(-t * 24.0);
            samples[i] += lp * env * 0.14;
        }

        ApplyEdgeFade(samples, 0.003, 0.015);
        return EncodeWav(samples);
    }

    /// <summary>Soft papery swish (~150 ms).</summary>
    private static byte[] SynthPageTurn()
    {
        const double duration = 0.15;
        var samples = CreateBuffer(duration);
        var rng = new Random(409);
        var prev = 0.0;
        var lp = 0.0;

        for (var i = 0; i < samples.Length; i++)
        {
            var t = (double)i / SampleRate;
            var u = t / duration;

            var white = (rng.NextDouble() * 2.0) - 1.0;
            // Gentle band-pass feel (high-pass difference then low-pass smoothing)
            var hp = white - (0.65 * prev);
            prev = white;
            lp += 0.20 * (hp - lp);

            // Twin-hump papery envelope (lift + settle)
            var hump1 = Math.Exp(-Math.Pow((u - 0.30) / 0.18, 2.0));
            var hump2 = 0.72 * Math.Exp(-Math.Pow((u - 0.70) / 0.20, 2.0));
            samples[i] = lp * (hump1 + hump2) * 0.38;
        }

        ApplyEdgeFade(samples, 0.006, 0.014);
        return EncodeWav(samples);
    }

    /// <summary>Joyful Brazilian celebratory chord progression C5-E5-G5-B5-C6 (~850 ms).</summary>
    private static byte[] SynthFanfare()
    {
        const double duration = 0.85;
        var samples = CreateBuffer(duration);

        // Rising celebratory arpeggio C5, E5, G5, B5, C6
        ReadOnlySpan<(double Start, double Freq, double Amp)> notes =
        [
            (0.00, 523.25, 0.28),  // C5
            (0.095, 659.25, 0.28), // E5
            (0.190, 783.99, 0.29), // G5
            (0.290, 987.77, 0.26), // B5
            (0.395, 1046.50, 0.34), // C6
        ];

        foreach (var (start, freq, amp) in notes)
        {
            AddTone(samples, start, duration - start, freq, amp, attackSec: 0.008, decayRate: 4.5, harm2: 0.25, harm3: 0.08);
        }

        // Warm celebratory C-major bloom chord underneath the peak
        AddTone(samples, 0.395, duration - 0.395, 261.63, 0.18, attackSec: 0.025, decayRate: 3.8, harm2: 0.15, harm3: 0.0); // C4
        AddTone(samples, 0.395, duration - 0.395, 523.25, 0.18, attackSec: 0.020, decayRate: 4.0, harm2: 0.18, harm3: 0.04); // C5
        AddTone(samples, 0.395, duration - 0.395, 659.25, 0.16, attackSec: 0.020, decayRate: 4.2, harm2: 0.16, harm3: 0.04); // E5
        AddTone(samples, 0.395, duration - 0.395, 783.99, 0.16, attackSec: 0.020, decayRate: 4.2, harm2: 0.16, harm3: 0.04); // G5

        ApplyEdgeFade(samples, 0.004, 0.045);
        return EncodeWav(samples, gain: 0.92);
    }

    /// <summary>Magical rising pentatonic harp flourish (~650 ms).</summary>
    private static byte[] SynthUnlock()
    {
        const double duration = 0.65;
        var samples = CreateBuffer(duration);
        ReadOnlySpan<double> harpNotes = [523.25, 587.33, 659.25, 783.99, 880.00, 1046.50, 1318.51]; // C5 D5 E5 G5 A5 C6 E6

        for (var n = 0; n < harpNotes.Length; n++)
        {
            var start = n * 0.064;
            var dur = duration - start;
            var amp = 0.22 + (0.015 * n);
            AddTone(samples, start, dur, harpNotes[n], amp, attackSec: 0.005, decayRate: 6.2, harm2: 0.30, harm3: 0.10);
        }

        ApplyEdgeFade(samples, 0.004, 0.040);
        return EncodeWav(samples, gain: 0.95);
    }

    // -------------------------------------------------------------------------
    // DSP Helpers & WAV Encoder
    // -------------------------------------------------------------------------

    private static double[] CreateBuffer(double durationSeconds) =>
        new double[(int)Math.Round(durationSeconds * SampleRate)];

    private static double AttackEnvelope(double t, double attackSec) =>
        t < attackSec ? t / attackSec : 1.0;

    private static void AddTone(
        double[] buffer,
        double startSec,
        double durationSec,
        double freqHz,
        double amplitude,
        double attackSec,
        double decayRate,
        double harm2,
        double harm3,
        bool wrapLoop = false)
    {
        var startIdx = (int)Math.Round(startSec * SampleRate);
        var count = (int)Math.Round(durationSec * SampleRate);
        var fadeOutStart = Math.Max(0.0, durationSec - 0.025);

        for (var i = 0; i < count; i++)
        {
            var idx = startIdx + i;
            if (!wrapLoop && idx >= buffer.Length)
            {
                break;
            }

            var t = (double)i / SampleRate;
            var attack = AttackEnvelope(t, attackSec);
            var release = t > fadeOutStart && durationSec > fadeOutStart
                ? Math.Clamp((durationSec - t) / (durationSec - fadeOutStart), 0.0, 1.0)
                : 1.0;

            var env = attack * release * Math.Exp(-t * decayRate);
            var h2Decay = Math.Exp(-t * decayRate * 1.45);
            var h3Decay = Math.Exp(-t * decayRate * 2.1);

            var wave = Math.Sin(TwoPi * freqHz * t)
                + (harm2 * Math.Sin(TwoPi * freqHz * 2.0 * t) * h2Decay)
                + (harm3 * Math.Sin(TwoPi * freqHz * 3.0 * t) * h3Decay);

            var targetIdx = wrapLoop ? idx % buffer.Length : idx;
            buffer[targetIdx] += wave * env * amplitude;
        }
    }

    private static void AddWarmMarimba(
        double[] buffer,
        double startSec,
        double durationSec,
        double freqHz,
        double amplitude)
    {
        var startIdx = (int)Math.Round(startSec * SampleRate);
        var count = (int)Math.Round(durationSec * SampleRate);

        for (var i = 0; i < count; i++)
        {
            var idx = startIdx + i;
            if (idx >= buffer.Length)
            {
                break;
            }

            var t = (double)i / SampleRate;
            var u = t / durationSec;
            var env = Math.Sin(Math.PI * Math.Pow(u, 0.65)) * Math.Exp(-t * 6.5);

            // Warm mellow sine + gentle soft-triangle-like 3rd harmonic (inverted phase)
            var sine = Math.Sin(TwoPi * freqHz * t);
            var warmth = 0.14 * Math.Sin(TwoPi * freqHz * 2.0 * t)
                - (0.06 * Math.Sin(TwoPi * freqHz * 3.0 * t));

            buffer[idx] += (sine + warmth) * env * amplitude;
        }
    }

    private static void AddDroplet(
        double[] buffer,
        double startSec,
        double durationSec,
        double startFreq,
        double endFreq,
        double amplitude)
    {
        var startIdx = (int)Math.Round(startSec * SampleRate);
        var count = (int)Math.Round(durationSec * SampleRate);
        var phase = 0.0;

        for (var i = 0; i < count; i++)
        {
            var idx = startIdx + i;
            if (idx >= buffer.Length)
            {
                break;
            }

            var t = (double)i / SampleRate;
            var u = t / durationSec;
            var freq = startFreq + ((endFreq - startFreq) * u * u);
            phase += TwoPi * freq / SampleRate;

            var env = AttackEnvelope(t, 0.003) * Math.Exp(-u * 3.5) * Math.Sin(Math.PI * (1.0 - (u * 0.5)));
            buffer[idx] += Math.Sin(phase) * env * amplitude;
        }
    }

    private static void ApplyEdgeFade(double[] samples, double fadeInSec, double fadeOutSec)
    {
        var fadeInSamples = Math.Min((int)Math.Round(fadeInSec * SampleRate), samples.Length / 2);
        for (var i = 0; i < fadeInSamples; i++)
        {
            var k = 0.5 * (1.0 - Math.Cos(Math.PI * i / fadeInSamples));
            samples[i] *= k;
        }

        var fadeOutSamples = Math.Min((int)Math.Round(fadeOutSec * SampleRate), samples.Length / 2);
        for (var i = 0; i < fadeOutSamples; i++)
        {
            var k = 0.5 * (1.0 - Math.Cos(Math.PI * i / fadeOutSamples));
            samples[samples.Length - 1 - i] *= k;
        }
    }

    private static byte[] EncodeWav(double[] samples, double gain = 1.0)
    {
        const int headerSize = 44;
        var dataSize = samples.Length * 2;
        var wav = new byte[headerSize + dataSize];
        var span = wav.AsSpan();

        // RIFF header
        span[0] = (byte)'R';
        span[1] = (byte)'I';
        span[2] = (byte)'F';
        span[3] = (byte)'F';
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(4, 4), 36 + dataSize);
        span[8] = (byte)'W';
        span[9] = (byte)'A';
        span[10] = (byte)'V';
        span[11] = (byte)'E';

        // fmt chunk (PCM 16-bit mono 44100 Hz)
        span[12] = (byte)'f';
        span[13] = (byte)'m';
        span[14] = (byte)'t';
        span[15] = (byte)' ';
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(16, 4), 16);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(20, 2), 1); // PCM
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(22, 2), 1); // Mono
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(24, 4), SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(28, 4), SampleRate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(32, 2), 2); // Block align
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(34, 2), 16); // Bits per sample

        // data chunk
        span[36] = (byte)'d';
        span[37] = (byte)'a';
        span[38] = (byte)'t';
        span[39] = (byte)'a';
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(40, 4), dataSize);

        // PCM samples with soft saturation to avoid harsh digital clipping
        for (var i = 0; i < samples.Length; i++)
        {
            var soft = Math.Tanh(samples[i] * gain);
            var pcm = (short)Math.Clamp(Math.Round(soft * 32767.0), short.MinValue, short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(span.Slice(headerSize + (i * 2), 2), pcm);
        }

        return wav;
    }
}
