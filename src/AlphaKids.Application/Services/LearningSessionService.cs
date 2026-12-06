using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;

namespace AlphaKids.Application.Services;

/// <summary>Orchestrates adaptive learning sessions and world progression.</summary>
public sealed class LearningSessionService(
    IProfileRepository repository,
    IClock clock,
    IRandomSource random) : ILearningSessionService
{
    private readonly IProfileRepository _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly IDomainRandom _rng = new RandomAdapter(random ?? throw new ArgumentNullException(nameof(random)));

    public ILearningSession Start(ChildProfile profile, int worldId)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!WorldCatalog.All.Any(w => w.Id == worldId))
            throw new ArgumentOutOfRangeException(nameof(worldId), worldId, "Unknown world ID.");

        Curriculum.EnsureAllSkills(profile);
        return new LearningSession(profile, worldId, stageNode: null, _repository, _clock, _rng);
    }

    public ILearningSession StartStage(ChildProfile profile, int worldId, string stageId)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!WorldCatalog.All.Any(w => w.Id == worldId))
            throw new ArgumentOutOfRangeException(nameof(worldId), worldId, "Unknown world ID.");

        Curriculum.EnsureAllSkills(profile);
        var stage = IslandStageCatalog.FindStage(worldId, stageId);
        return new LearningSession(profile, worldId, stage, _repository, _clock, _rng);
    }

    public int RecommendedWorld(ChildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var unlocked = ReadingLevelEstimator.ComputeUnlockedWorlds(profile);

        // Recommend the highest unlocked island that still has room to grow; otherwise the top unlocked island.
        for (int i = unlocked.Count - 1; i >= 0; i--)
        {
            int wId = unlocked[i];
            if (ReadingLevelEstimator.WorldProgress(profile, wId) < 0.99)
                return wId;
        }

        return unlocked.Count > 0 ? unlocked[^1] : 1;
    }

    public bool IsWorldUnlocked(ChildProfile profile, int worldId)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return worldId == 1 || ReadingLevelEstimator.ComputeUnlockedWorlds(profile).Contains(worldId);
    }

    public double WorldProgress(ChildProfile profile, int worldId)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return ReadingLevelEstimator.WorldProgress(profile, worldId);
    }

    private sealed class LearningSession : ILearningSession
    {
        private const int MaxHistory = 200;

        private readonly ChildProfile _profile;
        private readonly StageNode? _stageNode;
        private readonly IProfileRepository _repository;
        private readonly IClock _clock;
        private readonly IDomainRandom _rng;
        private readonly DateTimeOffset _startedAt;
        private readonly ReadingLevel _levelBefore;
        private readonly HashSet<int> _unlockedBefore;
        private readonly HashSet<string> _unlockedStagesBefore;
        private readonly List<Exercise> _played = [];
        private readonly List<string> _skillsMastered = [];
        private readonly PedagogicalArcPlan? _htnArc;

        private int _firstTryCorrect;
        private int _errorStreak;
        private int _correctStreak;
        private int _consecutiveReveals;
        private int _impulsiveCount;
        private int _hesitationCount;
        private int _hintCount;
        private double _totalLatencySec;
        private bool _anyHintUsed;
        private SessionSummary? _completedSummary;

        public LearningSession(
            ChildProfile profile,
            int worldId,
            StageNode? stageNode,
            IProfileRepository repository,
            IClock clock,
            IDomainRandom rng)
        {
            _profile = profile;
            WorldId = worldId;
            _stageNode = stageNode;
            _repository = repository;
            _clock = clock;
            _rng = rng;
            _startedAt = clock.Now;
            _levelBefore = profile.Level;
            _unlockedBefore = new HashSet<int>(profile.UnlockedWorlds);
            _unlockedStagesBefore = IslandStageCatalog.Get(worldId).GetUnlockedStageIds(profile);

            // Bonus and Remediation bridges are crisp, joyful micro-stages (6 exercises) while regular stages use profile length
            var configured = Math.Clamp(profile.Settings.SessionLength, 6, 12);
            Total = stageNode?.Kind is StageNodeKind.Bonus or StageNodeKind.Remediation
                ? Math.Min(configured, 6)
                : configured;

            // Stage 5 Deterministic HTN Planner: build an ordered pedagogical micro-arc for free island sessions
            _htnArc = stageNode is null
                ? PedagogicalHtnPlanner.BuildArc(profile, worldId, profile.LastCognitiveState)
                : null;
        }

        public int WorldId { get; }
        public string? StageId => _stageNode?.Id;
        public int Total { get; }
        public int Answered => _played.Count;
        public bool IsComplete => _completedSummary is not null || Answered >= Total;

        public Exercise? Next()
        {
            if (IsComplete)
                return null;

            Exercise exercise;
            if (_htnArc is not null && Answered < _htnArc.Steps.Count)
            {
                var step = _htnArc.Steps[Answered];
                var skillDef = Curriculum.All.FirstOrDefault(s => s.Id == step.Skill);
                if (skillDef is not null)
                {
                    _profile.Skills.TryGetValue(step.Skill.Value, out var st);
                    var baseDiff = st?.Difficulty ?? 1;
                    var eloDiff = EloIrtCalibrator.RecommendZpdDifficulty(_profile.ChildTheta, st?.EloDifficulty ?? 0.0, baseDiff);
                    var finalDiff = Math.Clamp(eloDiff + step.DifficultyDelta, 1, 5);
                    exercise = ExerciseGenerator.Generate(step.Skill, step.ExerciseType, finalDiff, _rng);
                }
                else
                {
                    var fallbackPlan = SessionPlanner.PickNext(_profile, WorldId, _played, _rng, null, null);
                    exercise = ExerciseGenerator.Generate(fallbackPlan.Skill, fallbackPlan.PreferredType, fallbackPlan.Difficulty, _rng, fallbackPlan.FocusItem);
                }
            }
            else
            {
                var plan = SessionPlanner.PickNext(
                    _profile,
                    WorldId,
                    _played,
                    _rng,
                    _stageNode?.Skills,
                    _stageNode?.PreferredType);
                exercise = ExerciseGenerator.Generate(
                    plan.Skill,
                    plan.PreferredType,
                    plan.Difficulty,
                    _rng,
                    plan.FocusItem);
            }

            if (_profile.Settings.AlwaysShowSyllableColors && exercise.PromptSyllables.Count > 0)
                exercise = exercise with { ShowSyllableColors = true };

            return exercise;
        }

        public void Submit(ExerciseResult result)
        {
            ArgumentNullException.ThrowIfNull(result);
            if (_completedSummary is not null)
                return;

            _played.Add(result.Exercise);
            if (result.FirstTryCorrect)
            {
                _firstTryCorrect++;
                _correctStreak++;
                _errorStreak = 0;
                _consecutiveReveals = 0;
            }
            else
            {
                _errorStreak++;
                _correctStreak = 0;
                if (result.RevealedAnswer)
                    _consecutiveReveals++;
                else
                    _consecutiveReveals = 0;
            }

            if (result.HintUsed)
            {
                _anyHintUsed = true;
                _hintCount++;
            }

            var sec = Math.Clamp(result.Duration.TotalSeconds, 0.1, 60.0);
            _totalLatencySec += sec;
            if (!result.FirstTryCorrect && sec < 1.1) _impulsiveCount++;
            if (sec >= 9.0) _hesitationCount++;

            string skillKey = result.Exercise.Skill.Value;
            if (!_profile.Skills.TryGetValue(skillKey, out var state))
            {
                state = new SkillState
                {
                    SkillId = skillKey,
                    PKnown = KnowledgeTracer.InitialPKnown,
                    Difficulty = 1,
                };
                _profile.Skills[skillKey] = state;
            }

            bool newlyMastered = KnowledgeTracer.Update(
                state,
                result.FirstTryCorrect,
                result.Exercise.Options.Count,
                _clock.Now);

            // Stage 5 Hybrid Elo/IRT continuous calibration targeting ZPD P ∈ [0.72, 0.85]
            EloIrtCalibrator.Update(_profile, state, result.FirstTryCorrect, result.Exercise.Options.Count);

            if (newlyMastered && !_skillsMastered.Contains(skillKey, StringComparer.OrdinalIgnoreCase))
                _skillsMastered.Add(skillKey);

            DifficultyController.Adjust(state);
            LeitnerScheduler.Record(_profile, skillKey, result.Exercise.Focus, result.FirstTryCorrect);
            ErrorPatternAnalyzer.Record(_profile, result, _clock.Now);

            // Stage 5 Pure-Integer INT8 Cognitive Micro-Classifier (< 0.005 ms, 0 B GC)
            var patterns = ErrorPatternAnalyzer.Analyze(_profile);
            var n = Math.Max(1, _played.Count);
            var mirrorRate = patterns.FirstOrDefault(p => p.Pattern == ErrorPatternAnalyzer.PatternMirror)?.Occurrences / (float)Math.Max(4, n);
            var voicingRate = patterns.FirstOrDefault(p => p.Pattern == ErrorPatternAnalyzer.PatternVoicing)?.Occurrences / (float)Math.Max(4, n);
            var orderRate = patterns.FirstOrDefault(p => p.Pattern == ErrorPatternAnalyzer.PatternSyllableOrder)?.Occurrences / (float)Math.Max(4, n);
            var elapsedMinutes = (float)Math.Clamp((_clock.Now - _startedAt).TotalMinutes, 0.0, 20.0);
            var features = new CognitiveFeatureVector(
                RecentAccuracy: (float)_firstTryCorrect / n,
                ErrorStreakNorm: Math.Clamp(_errorStreak / 4f, 0f, 1f),
                ResponseLatencyNorm: Math.Clamp((float)(_totalLatencySec / n) / 14f, 0f, 1f),
                HesitationRate: (float)_hesitationCount / n,
                ImpulsiveTapRate: (float)_impulsiveCount / n,
                HintRate: (float)_hintCount / n,
                MirrorErrorRate: Math.Clamp(mirrorRate ?? 0f, 0f, 1f),
                VoicingErrorRate: Math.Clamp(voicingRate ?? 0f, 0f, 1f),
                SyllableOrderErrorRate: Math.Clamp(orderRate ?? 0f, 0f, 1f),
                SkillPKnown: (float)state.PKnown,
                EloAdvantageNorm: Math.Clamp((float)((_profile.ChildTheta - state.EloDifficulty + 3.0) / 6.0), 0f, 1f),
                SessionProgress: (float)n / Math.Max(1, Total),
                CorrectStreakNorm: Math.Clamp(_correctStreak / 5f, 0f, 1f),
                ConsecutiveRevealsNorm: Math.Clamp(_consecutiveReveals / 2f, 0f, 1f),
                VisualDensityLoad: Math.Clamp(result.Exercise.Options.Count / 8f, 0f, 1f),
                SessionMinutesNorm: Math.Clamp(elapsedMinutes / 12f, 0f, 1f));

            _profile.LastCognitiveState = CognitiveMicroNetInt8.Classify(in features).State;
        }

        public SessionSummary Complete()
        {
            if (_completedSummary is not null)
                return _completedSummary;

            DateTimeOffset now = _clock.Now;
            _profile.SessionsCompleted++;
            _profile.LastPlayedAt = now;

            ReadingLevel levelAfter = ReadingLevelEstimator.Estimate(_profile);
            _profile.Level = levelAfter;

            List<int> unlockedAfter = ReadingLevelEstimator.ComputeUnlockedWorlds(_profile);
            List<int> newlyUnlocked = unlockedAfter.Where(id => !_unlockedBefore.Contains(id)).ToList();
            _profile.UnlockedWorlds = unlockedAfter;

            int stars = RewardCalculator.CalculateStars(Answered, _firstTryCorrect);
            // Stage 3 specification (§4.1): 3 stars requires >= 95% accuracy without hints; finishing always awards >= 1 encouraging star
            if (_stageNode is not null && Answered > 0)
            {
                var acc = (double)_firstTryCorrect / Answered;
                stars = (acc >= 0.95 && !_anyHintUsed) ? 3 : acc >= 0.80 ? 2 : 1;
            }

            _profile.Stars += stars;

            // Persist per-stage progress and detect newly unlocked graph edges/stations (ADR-0007)
            List<string> newlyUnlockedStages = [];
            if (_stageNode is not null)
            {
                var acc = Answered > 0 ? (double)_firstTryCorrect / Answered : 0.0;
                if (!_profile.Stages.TryGetValue(_stageNode.Id, out var stageRec))
                {
                    stageRec = new StageProgressRecord
                    {
                        StageId = _stageNode.Id,
                        WorldId = WorldId,
                    };
                    _profile.Stages[_stageNode.Id] = stageRec;
                }

                stageRec.BestStars = Math.Max(stageRec.BestStars, stars);
                stageRec.Completions++;
                stageRec.BestAccuracy = Math.Max(stageRec.BestAccuracy, acc);
                stageRec.CompletedAt = now;
                _profile.LastStageByWorld[WorldId] = _stageNode.Id;

                var unlockedStagesAfter = IslandStageCatalog.Get(WorldId).GetUnlockedStageIds(_profile);
                newlyUnlockedStages = unlockedStagesAfter
                    .Where(id => !_unlockedStagesBefore.Contains(id))
                    .ToList();

                // Completing an island's BossGate naturally opens the next Brazilian island!
                if (_stageNode.Kind == StageNodeKind.BossGate && WorldId < WorldCatalog.All.Count)
                {
                    var nextWorldId = WorldId + 1;
                    if (!unlockedAfter.Contains(nextWorldId))
                    {
                        unlockedAfter.Add(nextWorldId);
                        unlockedAfter.Sort();
                        _profile.UnlockedWorlds = unlockedAfter;
                        if (!_unlockedBefore.Contains(nextWorldId) && !newlyUnlocked.Contains(nextWorldId))
                            newlyUnlocked.Add(nextWorldId);
                    }
                }
            }

            bool levelUp = levelAfter > _levelBefore;
            List<string> newStickers = RewardCalculator.AwardStickers(_profile, levelUp, _rng);

            var summary = new SessionSummary
            {
                StartedAt = _startedAt,
                EndedAt = now,
                WorldId = WorldId,
                StageId = _stageNode?.Id,
                Exercises = Answered,
                FirstTryCorrect = _firstTryCorrect,
                Stars = stars,
                NewStickers = newStickers,
                SkillsMastered = _skillsMastered.ToList(),
                LevelBefore = _levelBefore,
                LevelAfter = levelAfter,
                WorldsUnlocked = newlyUnlocked,
                NewlyUnlockedStageIds = newlyUnlockedStages,
            };

            _profile.History.Add(summary);
            while (_profile.History.Count > MaxHistory)
                _profile.History.RemoveAt(0);

            _repository.Save(_profile);
            _completedSummary = summary;
            return summary;
        }
    }
}
