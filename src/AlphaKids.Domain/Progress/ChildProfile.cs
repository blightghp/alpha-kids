using System.Text.Json;
using System.Text.Json.Serialization;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Worlds;

namespace AlphaKids.Domain.Progress;

/// <summary>
/// Everything persisted about one child. Mutable POCO (serialised with System.Text.Json by Infrastructure).
/// Only first name is stored — no other personal data (privacy by design).
/// </summary>
public sealed class ChildProfile
{
    public const int CurrentSchemaVersion = 6;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string AvatarKey { get; set; } = "avatar_arara";
    public AccessRole CreatedByRole { get; set; } = AccessRole.Responsavel;
    public DateOnly? BirthDate { get; set; }
    public GuardianAuthorization? Guardian { get; set; }
    public TriageProfile? Triage { get; set; }
    public List<ExerciseType> PreferredExerciseTypes { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastPlayedAt { get; set; }

    public bool PlacementCompleted { get; set; }
    public ReadingLevel Level { get; set; } = ReadingLevel.PreSilabico;
    /// <summary>Level determined by the initial placement test (kept for the educator report).</summary>
    public ReadingLevel? PlacementLevel { get; set; }

    /// <summary>Knowledge state per skill, keyed by SkillId.Value.</summary>
    public Dictionary<string, SkillState> Skills { get; set; } = [];

    /// <summary>Spaced-repetition cards keyed by item (e.g. "L:M", "S:BA", "W:BOLA").</summary>
    public Dictionary<string, ReviewCard> ReviewCards { get; set; } = [];

    /// <summary>Most recent answers (bounded, newest last) used by error-pattern analysis.</summary>
    public List<AnswerRecord> RecentAnswers { get; set; } = [];

    public List<SessionSummary> History { get; set; } = [];

    public int Stars { get; set; }
    public List<string> Stickers { get; set; } = [];
    public List<int> UnlockedWorlds { get; set; } = [1];
    public int SessionsCompleted { get; set; }

    /// <summary>Per-stage star mastery inside each island's graph map (Schema v3, ADR-0007).</summary>
    public Dictionary<string, StageProgressRecord> Stages { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Last visited stage ID per island ID so the avatar resumes right where the child left off.</summary>
    public Dictionary<int, string> LastStageByWorld { get; set; } = [];

    /// <summary>Continuous Elo/IRT child skill ability index θ ∈ [-3, +3] (Schema v5, Pelánek 2016).</summary>
    public double ChildTheta { get; set; }

    /// <summary>Latest cognitive reading state classified by <see cref="CognitiveMicroNetInt8"/> (Schema v5).</summary>
    public CognitiveState LastCognitiveState { get; set; } = CognitiveState.IdealFlow;

    public ProfileSettings Settings { get; set; } = new();

    /// <summary>
    /// Forward-compatibility extension bag preserving unknown future fields (e.g., <c>Schema v7</c>
    /// <c>campaignStoryState</c> / <c>expeditionJournalState</c> in <c>v4.0.0</c>) across <c>v3.0.0</c> load/save cycles.
    /// Bounded against CWE-400 in <c>JsonProfileRepository</c>.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? FutureSchemaExtensionData { get; set; }
}

/// <summary>Persisted progress for one station node inside an island stage-progression map (Schema v3).</summary>
public sealed class StageProgressRecord
{
    public string StageId { get; set; } = "";
    public int WorldId { get; set; }
    /// <summary>Highest star rating achieved on this stage (0..3).</summary>
    public int BestStars { get; set; }
    public int Completions { get; set; }
    public double BestAccuracy { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

/// <summary>Knowledge-tracing state of one skill.</summary>
public sealed class SkillState
{
    public string SkillId { get; set; } = "";
    /// <summary>BKT probability that the skill is known, 0..1.</summary>
    public double PKnown { get; set; }
    public int Attempts { get; set; }
    public int FirstTryCorrect { get; set; }
    /// <summary>Current difficulty 1..5 chosen by the difficulty controller.</summary>
    public int Difficulty { get; set; } = 1;
    /// <summary>Empirical Elo/IRT item difficulty parameter b ∈ [-3, +3] (Schema v5).</summary>
    public double EloDifficulty { get; set; }
    public bool Mastered { get; set; }
    public DateTimeOffset? MasteredAt { get; set; }
    /// <summary>Last answers (true = first-try correct), newest last, max 10.</summary>
    public List<bool> Recent { get; set; } = [];
}

/// <summary>Leitner spaced-repetition card.</summary>
public sealed class ReviewCard
{
    public string Item { get; set; } = "";
    public string SkillId { get; set; } = "";
    /// <summary>Leitner box 1..5.</summary>
    public int Box { get; set; } = 1;
    /// <summary>Session number at which the card is due.</summary>
    public int DueSession { get; set; }
    public int TimesSeen { get; set; }
}

/// <summary>Compact record of an answer for error analysis and the educator report.</summary>
public sealed class AnswerRecord
{
    public DateTimeOffset At { get; set; }
    public string SkillId { get; set; } = "";
    public string ExerciseType { get; set; } = "";
    public string Expected { get; set; } = "";
    public List<string> Wrong { get; set; } = [];
    public bool FirstTryCorrect { get; set; }
    public double Seconds { get; set; }
}

/// <summary>Summary of a finished session (shown on the result screen and stored in history).</summary>
public sealed class SessionSummary
{
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset EndedAt { get; set; }
    public int WorldId { get; set; }
    /// <summary>Optional stage node ID played inside the island's stage graph (null for free island session).</summary>
    public string? StageId { get; set; }
    public int Exercises { get; set; }
    public int FirstTryCorrect { get; set; }
    public int Stars { get; set; }
    public List<string> NewStickers { get; set; } = [];
    public List<string> SkillsMastered { get; set; } = [];
    public ReadingLevel LevelBefore { get; set; }
    public ReadingLevel LevelAfter { get; set; }
    public List<int> WorldsUnlocked { get; set; } = [];
    /// <summary>Stage IDs unlocked inside this island by completing this session.</summary>
    public List<string> NewlyUnlockedStageIds { get; set; } = [];

    public bool LevelUp => LevelAfter > LevelBefore;
    public double Accuracy => Exercises == 0 ? 0 : (double)FirstTryCorrect / Exercises;
}

public enum LetterCase
{
    /// <summary>Letra bastão (default in Brazilian early literacy).</summary>
    Upper,
    Lower,
}

public enum SpeechSpeed
{
    Slow,
    Normal,
    Fast,
}

/// <summary>Three distinct, natural, youthful Brazilian Portuguese voice personas.</summary>
public enum VoicePersona
{
    /// <summary>Bright, lively young female voice (Lalá).</summary>
    LalaJovem = 0,
    /// <summary>Warm, curious young male voice (Lucas).</summary>
    LucasJovem = 1,
    /// <summary>Silky, expressive storyteller female voice (Bia).</summary>
    BiaSuave = 2,
}

/// <summary>
/// Graphics leveling preset (ADR-0011, Schema v4).
/// <see cref="Medium"/> is the official baseline for 8 GB RAM + basic integrated GPUs;
/// <see cref="Low"/> targets legacy/ultra-low systems; <see cref="High"/> and <see cref="Ultra"/>
/// unlock richer visual features on modern integrated and dedicated GPUs.
/// </summary>
public enum GraphicsQualityTier
{
    Auto = 0,
    Low = 1,
    Medium = 2,
    High = 3,
    Ultra = 4,
}

/// <summary>
/// Optional per-feature graphics toggles persisted per profile (Schema v4, ADR-0011).
/// <c>null</c> means "follow active preset"; <c>true</c>/<c>false</c> overrides that individual feature.
/// </summary>
public sealed class GraphicsFeatureOverrides
{
    public bool? RadianceCascades { get; set; }
    public bool? WaterReflections { get; set; }
    public bool? CastShadows { get; set; }
    public bool? AtmosphericEffects { get; set; }
    public bool? XpbdPhysics { get; set; }
    public bool? AmbientFauna { get; set; }

    public void ResetAll()
    {
        RadianceCascades = null;
        WaterReflections = null;
        CastShadows = null;
        AtmosphericEffects = null;
        XpbdPhysics = null;
        AmbientFauna = null;
    }

    public bool HasAnyOverride =>
        RadianceCascades.HasValue
        || WaterReflections.HasValue
        || CastShadows.HasValue
        || AtmosphericEffects.HasValue
        || XpbdPhysics.HasValue
        || AmbientFauna.HasValue;
}

/// <summary>Educator-configurable settings, per child.</summary>
public sealed class ProfileSettings
{
    public LetterCase LetterCase { get; set; } = LetterCase.Upper;
    public SpeechSpeed SpeechSpeed { get; set; } = SpeechSpeed.Normal;
    /// <summary>Active voice persona among the 3 natural pt-BR voices.</summary>
    public VoicePersona VoicePersona { get; set; } = VoicePersona.LalaJovem;
    /// <summary>When false, all voice narration is silenced while SFX and music remain independent.</summary>
    public bool NarrationEnabled { get; set; } = true;
    /// <summary>When true, displays high-contrast WCAG AAA synchronized subtitles for every spoken cue (v2.1).</summary>
    public bool SubtitlesEnabled { get; set; } = true;
    /// <summary>When true, plays Brazilian atmospheric background music (persisted across restarts, v2.1).</summary>
    public bool MusicEnabled { get; set; } = true;
    /// <summary>Exercises per session (6..12).</summary>
    public int SessionLength { get; set; } = 8;
    /// <summary>Global master output gain 0..1 accessible to child and adult (Schema v6, Stage P-02).</summary>
    public float MasterVolume { get; set; } = 0.90f;
    /// <summary>Independent voice narration gain 0..1 with live preview on adjust (Schema v6, Stage P-02).</summary>
    public float NarrationVolume { get; set; } = 1.00f;
    public float MusicVolume { get; set; } = 0.35f;
    public float EffectsVolume { get; set; } = 0.8f;
    public bool AlwaysShowSyllableColors { get; set; }
    /// <summary>Graphics leveling preset (Auto / Low / Medium [8 GB iGPU baseline] / High / Ultra).</summary>
    public GraphicsQualityTier GraphicsQuality { get; set; } = GraphicsQualityTier.Auto;
    /// <summary>
    /// Performance-first runtime protection (ADR-0011): when true (default), dynamically downshifts expensive
    /// visual effects before frame time exceeds 16.67 ms — always prioritizing smooth 60 FPS over visual richness.
    /// </summary>
    public bool DynamicPerformanceProtection { get; set; } = true;
    /// <summary>Optional granular per-feature graphics toggles (null = preset default).</summary>
    public GraphicsFeatureOverrides GraphicsOverrides { get; set; } = new();
    /// <summary>
    /// Visual/vestibular comfort mode orthogonal to the 4 strict hardware quality profiles (T-GDD §3.1 / ADR-0026):
    /// disables screen shake, ink boil, and post-processing while keeping 100% texture resolution and Zone A clarity.
    /// </summary>
    public bool VisualComfortMode { get; set; }
    /// <summary>User's preferred scenic Brazilian biome (synced from triage or switched in menu/settings).</summary>
    public WorldTheme? PreferredTheme { get; set; }
    /// <summary>Enables optional local offline Google Gemma 3 270M narrative synthesis when a verified GGUF pack is installed (Schema v5, ADR-0008).</summary>
    public bool LocalGenerativeAiEnabled { get; set; } = true;
}
