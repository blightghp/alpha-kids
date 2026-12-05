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
        return new LearningSession(profile, worldId, _repository, _clock, _rng);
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
        private readonly IProfileRepository _repository;
        private readonly IClock _clock;
        private readonly IDomainRandom _rng;
        private readonly DateTimeOffset _startedAt;
        private readonly ReadingLevel _levelBefore;
        private readonly HashSet<int> _unlockedBefore;
        private readonly List<Exercise> _played = [];
        private readonly List<string> _skillsMastered = [];

        private int _firstTryCorrect;
        private SessionSummary? _completedSummary;

        public LearningSession(
            ChildProfile profile,
            int worldId,
            IProfileRepository repository,
            IClock clock,
            IDomainRandom rng)
        {
            _profile = profile;
            WorldId = worldId;
            _repository = repository;
            _clock = clock;
            _rng = rng;
            _startedAt = clock.Now;
            _levelBefore = profile.Level;
            _unlockedBefore = new HashSet<int>(profile.UnlockedWorlds);
            Total = Math.Clamp(profile.Settings.SessionLength, 6, 12);
        }

        public int WorldId { get; }
        public int Total { get; }
        public int Answered => _played.Count;
        public bool IsComplete => _completedSummary is not null || Answered >= Total;

        public Exercise? Next()
        {
            if (IsComplete)
                return null;

            var plan = SessionPlanner.PickNext(_profile, WorldId, _played, _rng);
            var exercise = ExerciseGenerator.Generate(
                plan.Skill,
                plan.PreferredType,
                plan.Difficulty,
                _rng,
                plan.FocusItem);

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
                _firstTryCorrect++;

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

            if (newlyMastered && !_skillsMastered.Contains(skillKey, StringComparer.OrdinalIgnoreCase))
                _skillsMastered.Add(skillKey);

            DifficultyController.Adjust(state);
            LeitnerScheduler.Record(_profile, skillKey, result.Exercise.Focus, result.FirstTryCorrect);
            ErrorPatternAnalyzer.Record(_profile, result, _clock.Now);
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
            _profile.Stars += stars;

            bool levelUp = levelAfter > _levelBefore;
            List<string> newStickers = RewardCalculator.AwardStickers(_profile, levelUp, _rng);

            var summary = new SessionSummary
            {
                StartedAt = _startedAt,
                EndedAt = now,
                WorldId = WorldId,
                Exercises = Answered,
                FirstTryCorrect = _firstTryCorrect,
                Stars = stars,
                NewStickers = newStickers,
                SkillsMastered = _skillsMastered.ToList(),
                LevelBefore = _levelBefore,
                LevelAfter = levelAfter,
                WorldsUnlocked = newlyUnlocked,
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
