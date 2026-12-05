using AlphaKids.Domain.Common;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Adaptive;

/// <summary>
/// Adaptive staircase placement test ("Aventura de boas-vindas") across 6 diagnostic tiers (0..5).
/// Starts at Tier 1 (vowels), steps up on 2 consecutive first-try corrects, steps down on 2 errors,
/// and converges cleanly in 8–14 exercises. Also supports graceful early completion.
/// </summary>
public sealed class PlacementEngine
{
    public const int MinItems = 8;
    public const int MaxItems = 14;
    public const int MaxTier = 5;

    private static readonly (SkillId Skill, ExerciseType Type, int Difficulty)[][] TierItems =
    [
        // Tier 0: Consciência fonológica (Pré-silábico)
        [
            (new("PA.RIMA"), ExerciseType.Rhyme, 1),
            (new("PA.SILABAS"), ExerciseType.SyllableCount, 1),
            (new("PA.SOM_INICIAL"), ExerciseType.Rhyme, 1),
            (new("PA.RIMA"), ExerciseType.Rhyme, 2),
        ],
        // Tier 1: Vogais (Silábico)
        [
            (new("L.A"), ExerciseType.LetterSound, 1),
            (new("L.E"), ExerciseType.LetterSound, 1),
            (new("L.I"), ExerciseType.LetterSound, 2),
            (new("L.O"), ExerciseType.LetterSound, 2),
            (new("L.U"), ExerciseType.LetterSound, 2),
        ],
        // Tier 2: Consoantes e sílabas (Silábico-alfabético)
        [
            (new("L.M"), ExerciseType.LetterSound, 2),
            (new("S.B"), ExerciseType.SyllableHunt, 2),
            (new("L.S"), ExerciseType.LetterSound, 2),
            (new("S.P"), ExerciseType.SyllableHunt, 2),
            (new("L.F"), ExerciseType.LetterSound, 2),
            (new("S.M"), ExerciseType.SyllableHunt, 2),
        ],
        // Tier 3: Palavras simples (Alfabético)
        [
            (new("W.CVCV"), ExerciseType.WordRead, 2),
            (new("W.CVCV"), ExerciseType.WordBuild, 2),
            (new("W.CVCVCV"), ExerciseType.WordRead, 2),
            (new("W.CVCV"), ExerciseType.WordListen, 2),
        ],
        // Tier 4: Dígrafos e sílabas complexas (Alfabético-ortográfico)
        [
            (new("G.CH"), ExerciseType.WordRead, 2),
            (new("G.LH"), ExerciseType.WordRead, 2),
            (new("C.NASAL"), ExerciseType.WordListen, 3),
            (new("C.CCV"), ExerciseType.WordRead, 3),
            (new("G.NH"), ExerciseType.WordBuild, 3),
        ],
        // Tier 5: Frases e compreensão (Leitor fluente)
        [
            (new("F.FRASE_SIMPLES"), ExerciseType.SentenceRead, 2),
            (new("F.COMPREENSAO"), ExerciseType.SentenceRead, 2),
            (new("F.FRASE_SIMPLES"), ExerciseType.SentenceRead, 3),
            (new("F.COMPREENSAO"), ExerciseType.SentenceRead, 3),
        ],
    ];

    private readonly IDomainRandom _rng;
    private readonly int[] _tierAttempts = new int[MaxTier + 1];
    private readonly int[] _tierCorrect = new int[MaxTier + 1];
    private readonly int[] _tierCursor = new int[MaxTier + 1];

    private int _consecutiveCorrect;
    private int _consecutiveWrong;
    private int _lastDirection; // +1 up, -1 down, 0 none
    private int _reversals;

    public PlacementEngine(IDomainRandom rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        _rng = rng;
        CurrentTier = 1; // Always start at Tier 1 (vowels)
        Current = GenerateForTier(CurrentTier);
    }

    public int CurrentTier { get; private set; }
    public int Answered { get; private set; }
    public bool IsComplete { get; private set; }
    public Exercise? Current { get; private set; }

    public void Submit(ExerciseResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (IsComplete)
            return;

        Answered++;
        _tierAttempts[CurrentTier]++;

        if (result.FirstTryCorrect)
        {
            _tierCorrect[CurrentTier]++;
            _consecutiveCorrect++;
            _consecutiveWrong = 0;

            if (_consecutiveCorrect >= 2 && CurrentTier < MaxTier)
            {
                if (_lastDirection == -1)
                    _reversals++;
                _lastDirection = 1;
                CurrentTier++;
                _consecutiveCorrect = 0;
            }
        }
        else
        {
            _consecutiveWrong++;
            _consecutiveCorrect = 0;

            if (_consecutiveWrong >= 2 && CurrentTier > 0)
            {
                if (_lastDirection == 1)
                    _reversals++;
                _lastDirection = -1;
                CurrentTier--;
                _consecutiveWrong = 0;
            }
        }

        if (ShouldStop())
        {
            IsComplete = true;
            Current = null;
        }
        else
        {
            Current = GenerateForTier(CurrentTier);
        }
    }

    /// <summary>Estimates the reading level from all diagnostic evidence gathered so far.</summary>
    public ReadingLevel EstimateLevel()
    {
        int highestPassed = 0;

        for (int tier = 1; tier <= MaxTier; tier++)
        {
            int attempts = _tierAttempts[tier];
            int correct = _tierCorrect[tier];
            if (attempts == 0)
                continue;

            double accuracy = (double)correct / attempts;
            bool passed = (attempts >= 2 && correct >= 2 && accuracy >= 0.65)
                || (attempts == 1 && correct == 1);

            if (passed)
                highestPassed = tier;
        }

        return ReadingLevelExtensions.Clamp(highestPassed);
    }

    /// <summary>
    /// Finalizes placement on <paramref name="profile"/>: records placed level, seeds BKT skill priors,
    /// and unlocks all worlds up to the placed level.
    /// </summary>
    public ReadingLevel Finalize(ChildProfile profile, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(profile);

        Curriculum.Curriculum.EnsureAllSkills(profile);

        ReadingLevel placed = EstimateLevel();
        profile.PlacementCompleted = true;
        profile.PlacementLevel = placed;
        profile.Level = ReadingLevelExtensions.Clamp(Math.Max((int)profile.Level, (int)placed));

        foreach (var def in Curriculum.Curriculum.All)
        {
            var state = profile.Skills[def.Id.Value];
            if (def.MinLevel < placed)
            {
                state.PKnown = Math.Max(state.PKnown, KnowledgeTracer.MasteryThreshold);
                state.Mastered = true;
                state.MasteredAt ??= now;
            }
            else if (def.MinLevel == placed && placed > ReadingLevel.PreSilabico)
            {
                state.PKnown = Math.Max(state.PKnown, 0.55);
            }
            else
            {
                state.PKnown = Math.Max(state.PKnown, KnowledgeTracer.InitialPKnown);
            }
        }

        profile.UnlockedWorlds = ReadingLevelEstimator.ComputeUnlockedWorlds(profile);
        IsComplete = true;
        Current = null;
        return placed;
    }

    private bool ShouldStop()
    {
        if (Answered >= MaxItems)
            return true;

        if (Answered < MinItems)
            return false;

        // Ceiling confirmed at Tier 5
        if (CurrentTier == MaxTier && _consecutiveCorrect >= 2)
            return true;

        // Floor confirmed at Tier 0
        if (CurrentTier == 0 && (_consecutiveWrong >= 2 || (_tierAttempts[0] >= 2 && _tierCorrect[0] == 0)))
            return true;

        // Staircase stabilized around the child's ceiling
        if (_reversals >= 2)
            return true;

        return false;
    }

    private Exercise GenerateForTier(int tier)
    {
        var specs = TierItems[Math.Clamp(tier, 0, MaxTier)];
        int index = _tierCursor[tier] % specs.Length;
        _tierCursor[tier]++;

        var (skill, type, difficulty) = specs[index];
        return ExerciseGenerator.Generate(skill, type, difficulty, _rng);
    }
}
