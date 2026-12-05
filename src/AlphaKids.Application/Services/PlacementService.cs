using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Application.Services;

/// <summary>Runs the adaptive initial placement test ("Aventura de boas-vindas").</summary>
public sealed class PlacementService(
    IProfileRepository repository,
    IClock clock,
    IRandomSource random) : IPlacementService
{
    private readonly IProfileRepository _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly IDomainRandom _rng = new RandomAdapter(random ?? throw new ArgumentNullException(nameof(random)));

    public IPlacementSession Start(ChildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Curriculum.EnsureAllSkills(profile);
        return new PlacementSession(profile, _repository, _clock, _rng);
    }

    private sealed class PlacementSession : IPlacementSession
    {
        private readonly ChildProfile _profile;
        private readonly IProfileRepository _repository;
        private readonly IClock _clock;
        private readonly PlacementEngine _engine;
        private bool _completed;
        private ReadingLevel _placedLevel;

        public PlacementSession(
            ChildProfile profile,
            IProfileRepository repository,
            IClock clock,
            IDomainRandom rng)
        {
            _profile = profile;
            _repository = repository;
            _clock = clock;
            _engine = new PlacementEngine(rng);
        }

        public Exercise? Current => _completed ? null : _engine.Current;
        public bool IsComplete => _completed || _engine.IsComplete;
        public int Answered => _engine.Answered;
        public int MaxItems => PlacementEngine.MaxItems;

        public void Submit(ExerciseResult result)
        {
            ArgumentNullException.ThrowIfNull(result);
            if (_completed)
                return;

            ErrorPatternAnalyzer.Record(_profile, result, _clock.Now);
            _engine.Submit(result);
        }

        public ReadingLevel Complete()
        {
            if (_completed)
                return _placedLevel;

            _placedLevel = _engine.Finalize(_profile, _clock.Now);
            _profile.LastPlayedAt = _clock.Now;
            _repository.Save(_profile);
            _completed = true;
            return _placedLevel;
        }
    }
}
