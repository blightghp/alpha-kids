using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Literacy;

namespace AlphaKids.Domain.Progress;

/// <summary>
/// Everything persisted about one child. Mutable POCO (serialised with System.Text.Json by Infrastructure).
/// Only first name is stored — no other personal data (privacy by design).
/// </summary>
public sealed class ChildProfile
{
    public const int CurrentSchemaVersion = 3;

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

    public ProfileSettings Settings { get; set; } = new();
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

/// <summary>Graphics LOD tier (consumed by the v2.0 Shared-Decoder &amp; Shader pipeline).</summary>
public enum GraphicsQualityTier
{
    Auto = 0,
    Eco = 1,
    High = 2,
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
    /// <summary>Exercises per session (6..12).</summary>
    public int SessionLength { get; set; } = 8;
    public float MusicVolume { get; set; } = 0.35f;
    public float EffectsVolume { get; set; } = 0.8f;
    public bool AlwaysShowSyllableColors { get; set; }
    /// <summary>Graphics quality LOD tier (Eco = D=16 / iGPU, High = D=32).</summary>
    public GraphicsQualityTier GraphicsQuality { get; set; } = GraphicsQualityTier.Auto;
}
