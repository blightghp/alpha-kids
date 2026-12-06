using AlphaKids.Application.Expansion;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Application.Services;

/// <summary>Create / list / save child profiles.</summary>
public interface IProfileService
{
    IReadOnlyList<ChildProfile> ListProfiles();

    /// <summary>Creates and persists a new profile with all curriculum skills initialised.</summary>
    ChildProfile Create(string name, string avatarKey);

    void Save(ChildProfile profile);

    void Delete(Guid id);
}

/// <summary>Initial adaptive placement test ("Aventura de boas-vindas").</summary>
public interface IPlacementService
{
    IPlacementSession Start(ChildProfile profile);
}

public interface IPlacementSession
{
    /// <summary>The exercise to play now; null when <see cref="IsComplete"/>.</summary>
    Exercise? Current { get; }

    bool IsComplete { get; }

    /// <summary>Answered so far.</summary>
    int Answered { get; }

    /// <summary>Upper bound of items (for a progress bar).</summary>
    int MaxItems { get; }

    /// <summary>Records the result of <see cref="Current"/> and advances.</summary>
    void Submit(ExerciseResult result);

    /// <summary>Finalises: sets level, seeds skill priors, unlocks worlds and saves the profile.
    /// Can be called early (child got tired) — uses the evidence gathered so far.</summary>
    ReadingLevel Complete();
}

/// <summary>Adaptive learning sessions.</summary>
public interface ILearningSessionService
{
    /// <summary>Starts a session in the given world (1..5). The planner picks skills adaptively.</summary>
    ILearningSession Start(ChildProfile profile, int worldId);

    /// <summary>Starts a stage-focused adaptive session for a specific station node inside an island graph (ADR-0007).</summary>
    ILearningSession StartStage(ChildProfile profile, int worldId, string stageId);

    /// <summary>The world the child should play next (frontier of learning).</summary>
    int RecommendedWorld(ChildProfile profile);

    bool IsWorldUnlocked(ChildProfile profile, int worldId);

    /// <summary>Mastery 0..1 of a world (share of mastered skills, weighted by PKnown).</summary>
    double WorldProgress(ChildProfile profile, int worldId);
}

public interface ILearningSession
{
    int WorldId { get; }

    /// <summary>Optional island stage station ID being played (null for general island sessions).</summary>
    string? StageId { get; }

    /// <summary>Total exercises planned for this session.</summary>
    int Total { get; }

    /// <summary>Exercises already answered.</summary>
    int Answered { get; }

    bool IsComplete { get; }

    /// <summary>Returns the next exercise (generated adaptively from the latest evidence), or null when complete.</summary>
    Exercise? Next();

    /// <summary>Records a result: updates knowledge tracing, difficulty, spaced repetition and error analysis.</summary>
    void Submit(ExerciseResult result);

    /// <summary>Ends the session: computes rewards (stars, sticker), level changes, unlocks; saves the profile.</summary>
    SessionSummary Complete();
}

/// <summary>Builds and exports the Painel do Educador report.</summary>
public interface IEducatorReportService
{
    EducatorReport Build(ChildProfile profile);

    /// <summary>Exports an HTML report and returns the file path.</summary>
    string Export(ChildProfile profile);
}

public sealed record SkillReport(
    string SkillId,
    string Name,
    int WorldId,
    double PKnown,
    bool Mastered,
    int Attempts,
    double Accuracy);

public sealed record ErrorPatternReport(
    string Pattern,
    string Description,
    int Occurrences,
    IReadOnlyList<string> Examples,
    string Recommendation);

public sealed record EducatorReport(
    string ChildName,
    DateTimeOffset GeneratedAt,
    ReadingLevel Level,
    ReadingLevel? PlacementLevel,
    int SessionsCompleted,
    double RecentAccuracy,
    TimeSpan TotalPlayTime,
    IReadOnlyList<SkillReport> Skills,
    IReadOnlyList<ErrorPatternReport> ErrorPatterns,
    IReadOnlyList<string> Recommendations,
    IReadOnlyList<SessionSummary> RecentSessions,
    double ChildTheta = 0.0,
    string ThetaBandLabel = "",
    CognitiveState CognitiveState = CognitiveState.IdealFlow,
    string CognitiveStateLabel = "",
    string ActiveHtnArcSummary = "",
    string GenerativeNarrative = "",
    string AiEngineSummary = "");

/// <summary>Manages first-access legal consent, age/guardian authorization, and intelligent intake triage.</summary>
public interface IOnboardingService
{
    LegalConsentRecord GetLegalConsent();

    bool HasAcceptedCurrentTerms();

    LegalConsentRecord AcceptLegalTerms(AccessRole? initialRole = null);

    GuardianValidationResult ValidateGuardianAuthorization(
        string? childBirthRaw,
        string? guardianBirthRaw,
        string? relationship,
        bool consentConfirmed);

    TriageEvaluation EvaluateTriage(
        IReadOnlyDictionary<string, string> answers,
        int? childAgeYears);

    void ApplyTriage(ChildProfile profile, TriageEvaluation evaluation, bool markPlacementDone = false);
}

/// <summary>Bundle of application services consumed by the game (with v4.0.0 expansion hooks wired safely to no-op defaults in v3.0.0).</summary>
public sealed record AppServices(
    IProfileService Profiles,
    IPlacementService Placement,
    ILearningSessionService Learning,
    IEducatorReportService Reports,
    IOnboardingService Onboarding)
{
    public IStoryUnlockPolicy StoryUnlocks { get; init; } = NoOpStoryUnlockPolicy.Instance;
    public IPlatformerStageCatalog PlatformerCatalog { get; init; } = EmptyPlatformerStageCatalog.Instance;
    public IPlatformerLauncher PlatformerLauncher { get; init; } = NoOpPlatformerLauncher.Instance;
}
