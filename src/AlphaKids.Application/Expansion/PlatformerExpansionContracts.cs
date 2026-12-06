using AlphaKids.Domain.Progress;

namespace AlphaKids.Application.Expansion;

/// <summary>
/// Read-only evaluation returned by <see cref="IStoryUnlockPolicy"/> indicating whether an episodic
/// extra platformer chapter (<c>1-A..6-C</c>) is unlocked under the inclusive dual-track rule (Doc 07 §1.1).
/// </summary>
public sealed record StoryUnlockEvaluation(
    string ExtraStageId,
    bool IsMainStoryUnlocked,
    bool IsSecretRouteUnlocked,
    bool RequiresDailyExerciseForReplay,
    string ReasonCode);

/// <summary>
/// Plug-and-play expansion contract prepared in Stage P-06 (<c>v3.0.0</c>) for the <c>v4.0.0</c>
/// <i>As Ilhas de Pindorama Sonora</i> episodic campaign (Doc 06 §3).
/// In <c>v3.0.0</c>, wired to <see cref="NoOpStoryUnlockPolicy"/> with zero side effects.
/// </summary>
public interface IStoryUnlockPolicy
{
    bool IsExpansionActive { get; }

    StoryUnlockEvaluation Evaluate(ChildProfile profile, string extraStageId);

    IReadOnlyList<string> GetUnlockedExtraStageIds(ChildProfile profile);
}

/// <summary>Declarative metadata descriptor for a future 2D platformer extra stage (<c>v4.0.0</c>).</summary>
public sealed record PlatformerStageDescriptor(
    string StageId,
    int WorldId,
    string Title,
    string BiomeKey,
    string? VillainKey,
    bool IsBossStage);

/// <summary>
/// Plug-and-play catalog contract prepared in Stage P-06 (<c>v3.0.0</c>) for <c>v4.0.0</c> extra stages.
/// In <c>v3.0.0</c>, wired to <see cref="EmptyPlatformerStageCatalog"/>.
/// </summary>
public interface IPlatformerStageCatalog
{
    bool HasStages { get; }

    IReadOnlyList<PlatformerStageDescriptor> GetAll();

    IReadOnlyList<PlatformerStageDescriptor> GetForWorld(int worldId);

    PlatformerStageDescriptor? TryGet(string stageId);
}

/// <summary>Parameters passed when launching a 2D platformer extra stage in <c>v4.0.0</c>.</summary>
public sealed record PlatformerLaunchRequest(
    ChildProfile Profile,
    string ExtraStageId,
    string HeroId = "lala",
    bool AssistedMode = false);

/// <summary>Status returned by <see cref="IPlatformerLauncher.TryLaunch"/>.</summary>
public enum PlatformerLaunchStatus
{
    NotAvailableInCurrentVersion = 0,
    LockedByProgression = 1,
    LockedByDailyExercisePolicy = 2,
    Launched = 3,
}

/// <summary>Result of attempting to launch a 2D platformer extra stage.</summary>
public sealed record PlatformerLaunchResult(
    PlatformerLaunchStatus Status,
    string? Message = null);

/// <summary>
/// Plug-and-play launcher contract prepared in Stage P-06 (<c>v3.0.0</c>) so <c>v4.0.0</c> can mount
/// <c>PlatformerStageScene</c> without refactoring existing <c>v3.0.0</c> scenes.
/// </summary>
public interface IPlatformerLauncher
{
    bool IsAvailable { get; }

    PlatformerLaunchResult TryLaunch(PlatformerLaunchRequest request);
}

/// <summary>Safe <c>v3.0.0</c> no-op implementation of <see cref="IStoryUnlockPolicy"/>.</summary>
public sealed class NoOpStoryUnlockPolicy : IStoryUnlockPolicy
{
    public static NoOpStoryUnlockPolicy Instance { get; } = new();

    public bool IsExpansionActive => false;

    public StoryUnlockEvaluation Evaluate(ChildProfile profile, string extraStageId)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return new StoryUnlockEvaluation(
            ExtraStageId: extraStageId ?? string.Empty,
            IsMainStoryUnlocked: false,
            IsSecretRouteUnlocked: false,
            RequiresDailyExerciseForReplay: false,
            ReasonCode: "EXPANSION_V4_NOT_INSTALLED");
    }

    public IReadOnlyList<string> GetUnlockedExtraStageIds(ChildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return [];
    }
}

/// <summary>Safe <c>v3.0.0</c> empty implementation of <see cref="IPlatformerStageCatalog"/>.</summary>
public sealed class EmptyPlatformerStageCatalog : IPlatformerStageCatalog
{
    public static EmptyPlatformerStageCatalog Instance { get; } = new();

    public bool HasStages => false;

    public IReadOnlyList<PlatformerStageDescriptor> GetAll() => [];

    public IReadOnlyList<PlatformerStageDescriptor> GetForWorld(int worldId) => [];

    public PlatformerStageDescriptor? TryGet(string stageId) => null;
}

/// <summary>Safe <c>v3.0.0</c> no-op implementation of <see cref="IPlatformerLauncher"/>.</summary>
public sealed class NoOpPlatformerLauncher : IPlatformerLauncher
{
    public static NoOpPlatformerLauncher Instance { get; } = new();

    public bool IsAvailable => false;

    public PlatformerLaunchResult TryLaunch(PlatformerLaunchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new PlatformerLaunchResult(
            PlatformerLaunchStatus.NotAvailableInCurrentVersion,
            "As Fases Extras de Pindorama Sonora estarão disponíveis na expansão v4.0.0.");
    }
}
