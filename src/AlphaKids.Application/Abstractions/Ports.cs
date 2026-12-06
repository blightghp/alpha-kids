using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Literacy;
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

/// <summary>Read-only runtime status snapshot of the 3-tier offline pt-BR voice architecture (Stage P-02).</summary>
public sealed record SpeechDiagnosticsSnapshot(
    string PrimaryEngine,
    int DistinctVoiceCount,
    int ClosedBankClipCount,
    bool NeuralOnnxReady,
    string NeuralOnnxModelLabel,
    int FallbackCount);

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

    /// <summary>Only personas backed by a genuinely distinct underlying voice on this system (no pitch-shifted clones).</summary>
    IReadOnlyList<VoicePersona> AvailableDistinctPersonas { get; }

    /// <summary>Human-readable name of the active voice/persona (for Settings and Educator UI).</summary>
    string VoiceName { get; }

    /// <summary>Name of the underlying synthesis backend (e.g. "Banco .akvox + Windows OneCore").</summary>
    string EngineName { get; }

    SpeechSpeed Speed { get; set; }

    /// <summary>Effective narration gain 0..1 (NarrationVolume * MasterVolume).</summary>
    float Volume { get; set; }

    /// <summary>Real-time normalized voice envelope amplitude [0..1] for character beak/lip-sync (0 B/frame GC).</summary>
    float CurrentSpeechAmplitude { get; }

    /// <summary>Clean pt-BR subtitle text for the most recent spoken utterance (updated even when muted so closed captions always work).</summary>
    string? CurrentSubtitle { get; }

    /// <summary>Monotonically increasing counter incremented on each new spoken utterance (for subtitle animation &amp; decay).</summary>
    long SubtitleSequence { get; }

    /// <summary>Returns non-PII diagnostic metrics for Settings and Educator System &amp; AI tab.</summary>
    SpeechDiagnosticsSnapshot GetDiagnostics();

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

/// <summary>Provenance of a generated pedagogical text snippet.</summary>
public enum GenerativeTextSource
{
    /// <summary>Instant zero-RAM Layer 1 deterministic pt-BR pedagogy engine.</summary>
    DeterministicLayer1 = 0,

    /// <summary>Optional local open-weights Google Gemma 3 GGUF runtime (100% offline).</summary>
    LocalGemma3 = 1,
}

/// <summary>Structured request for Lalá's empathetic micro-feedback (strictly data, never system prompt).</summary>
public sealed record TutorFeedbackRequest(
    string ChildName,
    string TargetWord,
    string? ChosenWrongText,
    string? ErrorPattern,
    CognitiveState CognitiveState,
    TutorAction Action,
    int Difficulty);

/// <summary>Structured request for a warm phonological hint on a Brazilian rhyming riddle.</summary>
public sealed record RiddleHintRequest(
    string ChildName,
    string TargetWord,
    string RiddleText,
    int Difficulty);

/// <summary>Structured request for an educator pedagogical summary paragraph (Painel do Educador &amp; HTML export).</summary>
public sealed record EducatorNarrativeRequest(
    string ChildName,
    ReadingLevel Level,
    double ChildTheta,
    double RecentAccuracy,
    CognitiveState CognitiveState,
    string? DominantErrorPattern,
    string? ActiveArcSummary,
    int SessionsCompleted);

/// <summary>Validated output produced by <see cref="IGenerativePedagogyService"/>.</summary>
public sealed record GeneratedPedagogyText(
    string Text,
    GenerativeTextSource Source,
    bool PassedSafetyGate,
    double LatencyMs);

/// <summary>Read-only runtime status snapshot for Educator Panel, Settings, and --perf HUD.</summary>
public sealed record GenerativeStatusSnapshot(
    bool LocalModelEnabled,
    bool LocalModelAvailable,
    bool LocalModelLoaded,
    string ActiveModelLabel,
    string EngineSummary,
    int RecommendedThreads,
    bool Allow270M,
    bool Allow1B);

/// <summary>
/// Port for surgical, offline-only pedagogical text synthesis (ADR-0008).
/// Combines instant deterministic pt-BR generation (Layer 1) with optional verified local Google Gemma 3 270M/1B GGUF
/// execution guarded by OWASP LLM01 prompt-injection &amp; LLM05 child-safety validators.
/// </summary>
public interface IGenerativePedagogyService : IDisposable
{
    GenerativeStatusSnapshot GetStatus();

    void Configure(ResolvedHardwareProfile hardwareProfile, bool localAiEnabled);

    /// <summary>Instant non-blocking Layer 1 / cached micro-feedback suitable for real-time 60 FPS gameplay.</summary>
    GeneratedPedagogyText BuildTutorMicroFeedback(TutorFeedbackRequest request);

    /// <summary>Asynchronous synthesis attempting optional local Gemma 3 (with 2.5 s timeout &amp; safety gate) and falling back cleanly to Layer 1.</summary>
    Task<GeneratedPedagogyText> GenerateTutorMicroFeedbackAsync(TutorFeedbackRequest request, CancellationToken ct = default);

    /// <summary>Instant non-blocking phonological riddle hint.</summary>
    GeneratedPedagogyText BuildRiddleHint(RiddleHintRequest request);

    /// <summary>Instant non-blocking Educator narrative paragraph.</summary>
    GeneratedPedagogyText BuildEducatorNarrative(EducatorNarrativeRequest request);

    /// <summary>Asynchronous Educator narrative synthesis using optional local Gemma 3 with deterministic fallback.</summary>
    Task<GeneratedPedagogyText> GenerateEducatorNarrativeAsync(EducatorNarrativeRequest request, CancellationToken ct = default);

    /// <summary>Unloads any active local LLM runtime when idle for >= 90 seconds to return RAM below 162 MB.</summary>
    void UnloadIfIdle(DateTimeOffset now);

    /// <summary>Immediately unloads any active local LLM runtime.</summary>
    void UnloadNow();
}

/// <summary>Snapshot of non-PII user settings &amp; paths mirrored to the Windows Registry (HKCU\Software\Lexikognos\AlphaKids).</summary>
public sealed record UserRegistrySnapshot(
    string DataDirectory,
    string TempDirectory,
    string? InstalledDirectory,
    string? InstalledVersion,
    Guid? LastProfileId,
    DateTimeOffset? LastUpdateCheckUtc,
    string? LastSeenRemoteVersion);

/// <summary>Persists non-PII application settings, paths, and update metadata in the OS Registry (HKCU).</summary>
public interface IUserRegistryStore
{
    void SyncPreferences(Guid? lastProfileId, ProfileSettings settings, string appVersion, string dataRoot);
    void RecordUpdateCheck(DateTimeOffset checkedAtUtc, string? latestVersion);
    UserRegistrySnapshot ReadSnapshot();
}

/// <summary>Outcome of a privacy-preserving, read-only online release version check.</summary>
public enum UpdateCheckStatus
{
    NotChecked = 0,
    UpToDate = 1,
    UpdateAvailable = 2,
    OfflineOrUnavailable = 3,
}

/// <summary>Validated metadata returned by <see cref="IUpdateCheckService"/> (zero PII sent, HTTPS pinned to GitHub Releases).</summary>
public sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    string CurrentVersion,
    string? LatestVersion = null,
    string? DownloadPageUrl = null,
    string? ReleaseNotesSummary = null,
    DateTimeOffset? CheckedAtUtc = null);

/// <summary>Optional non-blocking online update checker alerting the user when a newer installer is published.</summary>
public interface IUpdateCheckService : IDisposable
{
    UpdateCheckResult LatestResult { get; }
    Task<UpdateCheckResult> CheckForUpdatesAsync(string currentVersion, CancellationToken ct = default);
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
