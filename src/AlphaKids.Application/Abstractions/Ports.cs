using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Application.Abstractions;

/// <summary>Persistence port for child profiles (implemented by Infrastructure).</summary>
public interface IProfileRepository
{
    IReadOnlyList<ChildProfile> LoadAll();
    ChildProfile? Load(Guid id);
    void Save(ChildProfile profile);
    void Delete(Guid id);
}

/// <summary>Persistence port for the global legal consent linked to Lexikognos Apoio A Educacao LTDA.</summary>
public interface ILegalConsentRepository
{
    LegalConsentRecord Load();
    void Save(LegalConsentRecord record);
}

/// <summary>Text-to-speech port (pt-BR). Implementations must never throw from Speak/Stop.</summary>
public interface ISpeechService : IDisposable
{
    /// <summary>True when a pt-BR (or fallback) voice backend is available.</summary>
    bool IsAvailable { get; }

    /// <summary>True while audio is being spoken.</summary>
    bool IsSpeaking { get; }

    /// <summary>When false, all voice narration is silenced (independent of SFX/music).</summary>
    bool Enabled { get; set; }

    /// <summary>Selected natural pt-BR voice persona (Lalá Jovem, Lucas Jovem, Bia Suave).</summary>
    VoicePersona Persona { get; set; }

    /// <summary>Human-readable name of the active voice/persona (for Settings and Educator UI).</summary>
    string VoiceName { get; }

    /// <summary>Name of the underlying synthesis backend (e.g. "Windows OneCore + DSP").</summary>
    string EngineName { get; }

    SpeechSpeed Speed { get; set; }

    /// <summary>Volume 0..1.</summary>
    float Volume { get; set; }

    /// <summary>Speaks text asynchronously when <see cref="Enabled"/> is true. When <paramref name="interrupt"/> is true,
    /// current speech is cancelled first; otherwise the text is queued.</summary>
    void Speak(string text, bool interrupt = true);

    /// <summary>Plays a friendly preview sample for the chosen persona (even if narration is currently muted when <paramref name="forceWhenMuted"/> is true).</summary>
    void SpeakPreview(VoicePersona persona, bool forceWhenMuted = true);

    void Stop();
}

public interface IClock
{
    DateTimeOffset Now { get; }
}

public interface IRandomSource
{
    /// <summary>Returns an int in [minInclusive, maxExclusive).</summary>
    int Next(int minInclusive, int maxExclusive);

    /// <summary>Returns a double in [0, 1).</summary>
    double NextDouble();
}

/// <summary>Writes the educator report to a file and returns its full path.</summary>
public interface IReportExporter
{
    string Export(Services.EducatorReport report);
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset Now => DateTimeOffset.Now;
}

public sealed class SystemRandomSource(int? seed = null) : IRandomSource
{
    private readonly Random _random = seed is null ? new Random() : new Random(seed.Value);

    public int Next(int minInclusive, int maxExclusive) => _random.Next(minInclusive, maxExclusive);

    public double NextDouble() => _random.NextDouble();
}
