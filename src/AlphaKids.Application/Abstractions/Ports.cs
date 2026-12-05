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
    /// <summary>True when a pt-BR (or fallback) voice is available.</summary>
    bool IsAvailable { get; }

    /// <summary>True while audio is being spoken.</summary>
    bool IsSpeaking { get; }

    /// <summary>Name of the voice in use (for the settings/educator screen).</summary>
    string VoiceName { get; }

    SpeechSpeed Speed { get; set; }

    /// <summary>Volume 0..1.</summary>
    float Volume { get; set; }

    /// <summary>Speaks text asynchronously. When <paramref name="interrupt"/> is true, current speech is cancelled first;
    /// otherwise the text is queued.</summary>
    void Speak(string text, bool interrupt = true);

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
