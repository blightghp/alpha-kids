using System.Globalization;
using System.Runtime.Versioning;
using System.Speech.Synthesis;
using System.Text;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>
/// pt-BR text-to-speech using System.Speech (SAPI, e.g. "Microsoft Maria Desktop").
/// Thread-safe, asynchronous, gracefully degrades when audio/SAPI is unavailable,
/// and never throws from <see cref="Speak"/> or <see cref="Stop"/>.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsSpeechService : ISpeechService
{
    private static readonly CultureInfo PtBrCulture = CultureInfo.GetCultureInfo("pt-BR");

    private readonly object _sync = new();
    private SpeechSynthesizer? _synth;
    private SpeechSpeed _speed = SpeechSpeed.Normal;
    private float _volume = 1f;
    private volatile bool _isSpeaking;
    private bool _disposed;

    public WindowsSpeechService()
    {
        SpeechSynthesizer? synth = null;
        try
        {
            synth = new SpeechSynthesizer();
            synth.SetOutputToDefaultAudioDevice();

            var selected = SelectBestVoice(synth);
            if (selected is null)
            {
                synth.Dispose();
                IsAvailable = false;
                VoiceName = "(sem voz instalada)";
                return;
            }

            synth.SelectVoice(selected.Name);
            synth.Rate = MapRate(_speed);
            synth.Volume = MapVolume(_volume);
            synth.SpeakStarted += OnSpeakStarted;
            synth.SpeakCompleted += OnSpeakCompleted;

            _synth = synth;
            IsAvailable = true;
            VoiceName = selected.Name;
        }
        catch
        {
            try
            {
                synth?.Dispose();
            }
            catch
            {
                // Ignore cleanup failure during graceful fallback.
            }

            _synth = null;
            IsAvailable = false;
            VoiceName = "(indisponível)";
        }
    }

    public bool IsAvailable { get; }

    public bool IsSpeaking
    {
        get
        {
            lock (_sync)
            {
                if (_synth is null || _disposed)
                {
                    return false;
                }

                try
                {
                    return _isSpeaking || _synth.State == SynthesizerState.Speaking;
                }
                catch
                {
                    return false;
                }
            }
        }
    }

    public string VoiceName { get; }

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
                if (_synth is null || _disposed)
                {
                    return;
                }

                try
                {
                    _synth.Rate = MapRate(value);
                }
                catch
                {
                    // Never throw from speech configuration.
                }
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
                if (_synth is null || _disposed)
                {
                    return;
                }

                try
                {
                    _synth.Volume = MapVolume(clamped);
                }
                catch
                {
                    // Never throw from speech configuration.
                }
            }
        }
    }

    public void Speak(string text, bool interrupt = true)
    {
        if (!IsAvailable || string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var processed = PreprocessForSpeech(text);
        if (processed.Length == 0)
        {
            return;
        }

        lock (_sync)
        {
            if (_synth is null || _disposed)
            {
                return;
            }

            try
            {
                if (interrupt)
                {
                    _synth.SpeakAsyncCancelAll();
                }

                _synth.SpeakAsync(processed);
            }
            catch
            {
                // Contract: Speak must never throw.
            }
        }
    }

    public void Stop()
    {
        lock (_sync)
        {
            if (_synth is null || _disposed)
            {
                return;
            }

            try
            {
                _synth.SpeakAsyncCancelAll();
                _isSpeaking = false;
            }
            catch
            {
                // Contract: Stop must never throw.
            }
        }
    }

    public void Dispose()
    {
        SpeechSynthesizer? synth;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _isSpeaking = false;
            synth = _synth;
            _synth = null;
        }

        if (synth is null)
        {
            return;
        }

        try
        {
            synth.SpeakStarted -= OnSpeakStarted;
            synth.SpeakCompleted -= OnSpeakCompleted;
            synth.SpeakAsyncCancelAll();
            synth.Dispose();
        }
        catch
        {
            // Never throw during disposal.
        }
    }

    private void OnSpeakStarted(object? sender, SpeakStartedEventArgs e)
    {
        _isSpeaking = true;
    }

    private void OnSpeakCompleted(object? sender, SpeakCompletedEventArgs e)
    {
        _isSpeaking = false;
    }

    private static VoiceInfo? SelectBestVoice(SpeechSynthesizer synth)
    {
        var enabledVoices = synth.GetInstalledVoices()
            .Where(v => v.Enabled && v.VoiceInfo is not null)
            .Select(v => v.VoiceInfo)
            .ToList();

        if (enabledVoices.Count == 0)
        {
            return null;
        }

        var ptBr = enabledVoices.FirstOrDefault(v =>
            v.Culture is not null &&
            v.Culture.Name.Equals("pt-BR", StringComparison.OrdinalIgnoreCase));
        if (ptBr is not null)
        {
            return ptBr;
        }

        var ptAny = enabledVoices.FirstOrDefault(v =>
            v.Culture is not null &&
            v.Culture.TwoLetterISOLanguageName.Equals("pt", StringComparison.OrdinalIgnoreCase));
        if (ptAny is not null)
        {
            return ptAny;
        }

        return synth.Voice is { } defaultVoice && enabledVoices.Any(v => v.Name == defaultVoice.Name)
            ? defaultVoice
            : enabledVoices[0];
    }

    private static int MapRate(SpeechSpeed speed) => speed switch
    {
        SpeechSpeed.Slow => -3,
        SpeechSpeed.Normal => -1,
        SpeechSpeed.Fast => 1,
        _ => -1,
    };

    private static int MapVolume(float volume) => (int)MathF.Round(Math.Clamp(volume, 0f, 1f) * 100f);

    private static string PreprocessForSpeech(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        var normalized = new StringBuilder(trimmed.Length);
        var prevSpace = false;
        foreach (var ch in trimmed)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!prevSpace)
                {
                    normalized.Append(' ');
                    prevSpace = true;
                }
            }
            else
            {
                normalized.Append(ch);
                prevSpace = false;
            }
        }

        var clean = normalized.ToString();

        var hasLetter = false;
        var hasLower = false;
        foreach (var ch in clean)
        {
            if (char.IsLetter(ch))
            {
                hasLetter = true;
                if (char.IsLower(ch))
                {
                    hasLower = true;
                    break;
                }
            }
        }

        if (hasLetter && !hasLower)
        {
            return clean.ToLower(PtBrCulture);
        }

        var result = new StringBuilder(clean.Length);
        var i = 0;
        while (i < clean.Length)
        {
            if (!char.IsLetter(clean[i]))
            {
                result.Append(clean[i]);
                i++;
                continue;
            }

            var start = i;
            var allUpper = true;
            while (i < clean.Length && char.IsLetter(clean[i]))
            {
                if (!char.IsUpper(clean[i]))
                {
                    allUpper = false;
                }

                i++;
            }

            var length = i - start;
            var word = clean.AsSpan(start, length);
            if (allUpper && length >= 2)
            {
                result.Append(word.ToString().ToLower(PtBrCulture));
            }
            else
            {
                result.Append(word);
            }
        }

        return result.ToString();
    }
}
