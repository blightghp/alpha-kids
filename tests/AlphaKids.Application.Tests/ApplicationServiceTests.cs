using AlphaKids.Application;
using AlphaKids.Application.Abstractions;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Art;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;

namespace AlphaKids.Application.Tests;

public sealed class ApplicationServiceTests
{
    [Fact]
    public void Factory_Create_WiresAllServicesAndValidatesArguments()
    {
        var repo = new FakeProfileRepository();
        var exporter = new FakeReportExporter();
        var clock = new FakeClock();
        var rng = new FakeRandomSource(42);

        var services = ApplicationFactory.Create(repo, exporter, clock, rng);

        Assert.NotNull(services.Profiles);
        Assert.NotNull(services.Placement);
        Assert.NotNull(services.Learning);
        Assert.NotNull(services.Reports);

        Assert.Throws<ArgumentNullException>(() => ApplicationFactory.Create(null!, exporter, clock, rng));
        Assert.Throws<ArgumentNullException>(() => ApplicationFactory.Create(repo, null!, clock, rng));
        Assert.Throws<ArgumentNullException>(() => ApplicationFactory.Create(repo, exporter, null!, rng));
        Assert.Throws<ArgumentNullException>(() => ApplicationFactory.Create(repo, exporter, clock, null!));
    }

    [Fact]
    public void ProfileService_CreateListSaveDelete_LifecycleWorks()
    {
        var repo = new FakeProfileRepository();
        var services = CreateServices(repo);

        var created = services.Profiles.Create("  Marina  ", "avatar_tucano");

        Assert.Equal("Marina", created.Name);
        Assert.Equal("avatar_tucano", created.AvatarKey);
        Assert.Equal(1, repo.SaveCount);
        Assert.Single(services.Profiles.ListProfiles());

        created.Stars = 10;
        services.Profiles.Save(created);
        Assert.Equal(2, repo.SaveCount);
        Assert.Equal(10, repo.Load(created.Id)!.Stars);

        services.Profiles.Delete(created.Id);
        Assert.Empty(services.Profiles.ListProfiles());
    }

    [Fact]
    public void ProfileService_Create_InitializesAllCurriculumSkillsAndDefaultsInvalidAvatar()
    {
        var repo = new FakeProfileRepository();
        var services = CreateServices(repo);

        var profile = services.Profiles.Create("João", "invalid_avatar");

        Assert.Equal(ArtKeys.Avatars[0], profile.AvatarKey);
        Assert.Equal(Curriculum.All.Count, profile.Skills.Count);
        Assert.Equal([1], profile.UnlockedWorlds);
        Assert.Throws<ArgumentException>(() => services.Profiles.Create("   ", "avatar_arara"));
    }

    [Fact]
    public void PlacementService_FullFlow_PlacesChildSeedsSkillsAndSavesProfile()
    {
        var repo = new FakeProfileRepository();
        var clock = new FakeClock();
        var services = CreateServices(repo, clock: clock);
        var profile = services.Profiles.Create("Lia", "avatar_arara");
        int savesBefore = repo.SaveCount;

        var session = services.Placement.Start(profile);
        Assert.Equal(PlacementEngine.MaxItems, session.MaxItems);
        Assert.False(session.IsComplete);

        while (!session.IsComplete)
        {
            var ex = session.Current!;
            clock.Advance(TimeSpan.FromSeconds(15));
            session.Submit(new ExerciseResult(ex, 0, false, false, [], TimeSpan.FromSeconds(3)));
        }

        var placed = session.Complete();

        Assert.Equal(ReadingLevel.Fluente, placed);
        Assert.True(profile.PlacementCompleted);
        Assert.Equal(ReadingLevel.Fluente, profile.PlacementLevel);
        Assert.Equal(ReadingLevel.Fluente, profile.Level);
        Assert.Equal([1, 2, 3, 4, 5], profile.UnlockedWorlds);
        Assert.Equal(savesBefore + 1, repo.SaveCount);
        Assert.NotNull(profile.LastPlayedAt);
    }

    [Fact]
    public void PlacementService_EarlyExit_PersistsProfileAndIsIdempotent()
    {
        var repo = new FakeProfileRepository();
        var services = CreateServices(repo);
        var profile = services.Profiles.Create("Pedro", "avatar_boto");
        int savesBefore = repo.SaveCount;

        var session = services.Placement.Start(profile);
        session.Submit(new ExerciseResult(session.Current!, 2, true, true, ["X"], TimeSpan.FromSeconds(5)));

        var first = session.Complete();
        var second = session.Complete();

        Assert.Equal(ReadingLevel.PreSilabico, first);
        Assert.Equal(first, second);
        Assert.True(session.IsComplete);
        Assert.Null(session.Current);
        Assert.Equal(savesBefore + 1, repo.SaveCount);
    }

    [Fact]
    public void LearningSessionService_FullSessionLoop_UpdatesBktDifficultyLeitnerRewardsAndSaves()
    {
        var repo = new FakeProfileRepository();
        var clock = new FakeClock();
        var services = CreateServices(repo, clock: clock);
        var profile = services.Profiles.Create("Sofia", "avatar_mico");
        profile.Settings.SessionLength = 8;
        int savesBefore = repo.SaveCount;

        var session = services.Learning.Start(profile, worldId: 1);
        Assert.Equal(1, session.WorldId);
        Assert.Equal(8, session.Total);

        while (!session.IsComplete)
        {
            var ex = session.Next();
            Assert.NotNull(ex);
            clock.Advance(TimeSpan.FromSeconds(20));
            session.Submit(new ExerciseResult(ex, 0, false, false, [], TimeSpan.FromSeconds(4)));
        }

        Assert.Null(session.Next());
        var summary = session.Complete();
        var idempotent = session.Complete();

        Assert.Same(summary, idempotent);
        Assert.Equal(8, summary.Exercises);
        Assert.Equal(8, summary.FirstTryCorrect);
        Assert.Equal(3, summary.Stars);
        Assert.NotEmpty(summary.NewStickers);
        Assert.Equal(1, profile.SessionsCompleted);
        Assert.Equal(3, profile.Stars);
        Assert.Single(profile.History);
        Assert.Equal(8, profile.RecentAnswers.Count);
        Assert.NotEmpty(profile.ReviewCards);
        Assert.Equal(savesBefore + 1, repo.SaveCount);
    }

    [Fact]
    public void LearningSessionService_AlwaysShowSyllableColors_OverridesExerciseFlag()
    {
        var repo = new FakeProfileRepository();
        var services = CreateServices(repo);
        var profile = services.Profiles.Create("Caio", "avatar_tatu");
        profile.Settings.AlwaysShowSyllableColors = true;
        profile.Level = ReadingLevel.Alfabetico;
        profile.UnlockedWorlds = [1, 2, 3];
        profile.Skills["D.ESPELHADAS"].Mastered = true;
        profile.Skills["W.CVCV"].Difficulty = 5;

        var session = services.Learning.Start(profile, worldId: 3);
        bool sawSyllableWord = false;

        for (int i = 0; i < session.Total; i++)
        {
            var ex = session.Next()!;
            if (ex.PromptSyllables.Count > 0)
            {
                sawSyllableWord = true;
                Assert.True(ex.ShowSyllableColors);
            }

            session.Submit(new ExerciseResult(ex, 0, false, false, [], TimeSpan.FromSeconds(3)));
        }

        Assert.True(sawSyllableWord);
    }

    [Fact]
    public void LearningSessionService_SessionCompletion_UnlocksWorldAndRecordsHistory()
    {
        var repo = new FakeProfileRepository();
        var services = CreateServices(repo);
        var profile = services.Profiles.Create("Helena", "avatar_capivara");

        // Master 7 of 8 skills in World 1 before starting -> 87.5% >= 80% unlocks World 2 upon completion
        foreach (var skill in WorldCatalog.Get(1).Skills.Take(7))
        {
            profile.Skills[skill.Value].PKnown = 0.98;
            profile.Skills[skill.Value].Attempts = 4;
            profile.Skills[skill.Value].Mastered = true;
        }

        var session = services.Learning.Start(profile, worldId: 1);
        var ex = session.Next()!;
        session.Submit(new ExerciseResult(ex, 0, false, false, [], TimeSpan.FromSeconds(3)));
        var summary = session.Complete();

        Assert.True(summary.LevelUp);
        Assert.Equal(ReadingLevel.Silabico, summary.LevelAfter);
        Assert.Contains(2, profile.UnlockedWorlds);
        Assert.Contains(2, summary.WorldsUnlocked);
        Assert.Equal(2, summary.NewStickers.Count); // 1 normal + 1 level-up bonus
    }

    [Fact]
    public void LearningSessionService_RecommendedWorld_FollowsLearningFrontier()
    {
        var repo = new FakeProfileRepository();
        var services = CreateServices(repo);
        var profile = services.Profiles.Create("Bento", "avatar_jabuti");

        Assert.Equal(1, services.Learning.RecommendedWorld(profile));
        Assert.True(services.Learning.IsWorldUnlocked(profile, 1));
        Assert.False(services.Learning.IsWorldUnlocked(profile, 2));
        Assert.Equal(0.0, services.Learning.WorldProgress(profile, 1));

        // Master World 1 -> World 2 unlocks and becomes recommended
        foreach (var s in WorldCatalog.Get(1).Skills)
        {
            profile.Skills[s.Value].Mastered = true;
            profile.Skills[s.Value].PKnown = 0.98;
        }

        Assert.True(services.Learning.IsWorldUnlocked(profile, 2));
        Assert.Equal(1.0, services.Learning.WorldProgress(profile, 1));
        Assert.Equal(2, services.Learning.RecommendedWorld(profile));
    }

    [Fact]
    public void LearningSessionService_InvalidWorldId_ThrowsArgumentOutOfRange()
    {
        var repo = new FakeProfileRepository();
        var services = CreateServices(repo);
        var profile = services.Profiles.Create("Davi", "avatar_onca");

        Assert.Throws<ArgumentOutOfRangeException>(() => services.Learning.Start(profile, worldId: 99));
    }

    [Fact]
    public void EducatorReportService_Build_IncludesAllSkillsAccuracyPatternsAndRecommendations()
    {
        var repo = new FakeProfileRepository();
        var clock = new FakeClock();
        var services = CreateServices(repo, clock: clock);
        var profile = services.Profiles.Create("Alice", "avatar_arara");
        profile.SessionsCompleted = 3;
        profile.History.Add(new SessionSummary
        {
            StartedAt = clock.Now.AddMinutes(-10),
            EndedAt = clock.Now,
            WorldId = 1,
            Exercises = 8,
            FirstTryCorrect = 5,
            Stars = 2,
        });

        profile.Skills["L.B"].Attempts = 4;
        profile.Skills["L.B"].FirstTryCorrect = 1;
        profile.Skills["L.B"].PKnown = 0.25;

        for (int i = 0; i < 3; i++)
        {
            profile.RecentAnswers.Add(new AnswerRecord
            {
                At = clock.Now.AddMinutes(-i),
                SkillId = "D.ESPELHADAS",
                ExerciseType = nameof(ExerciseType.MirrorLetters),
                Expected = "B",
                Wrong = ["D"],
                FirstTryCorrect = false,
                Seconds = 5,
            });
        }

        profile.RecentAnswers.Add(new AnswerRecord
        {
            At = clock.Now,
            SkillId = "L.A",
            ExerciseType = nameof(ExerciseType.LetterSound),
            Expected = "A",
            Wrong = [],
            FirstTryCorrect = true,
            Seconds = 2,
        });

        var report = services.Reports.Build(profile);

        Assert.Equal("Alice", report.ChildName);
        Assert.Equal(Curriculum.All.Count, report.Skills.Count);
        Assert.Equal(0.25, report.RecentAccuracy, precision: 3);
        Assert.Equal(TimeSpan.FromMinutes(10), report.TotalPlayTime);
        Assert.Single(report.ErrorPatterns);
        Assert.Equal(ErrorPatternAnalyzer.PatternMirror, report.ErrorPatterns[0].Pattern);
        Assert.NotEmpty(report.Recommendations);
        Assert.Single(report.RecentSessions);
    }

    [Fact]
    public void EducatorReportService_Build_CelebratesProgressSincePlacement()
    {
        var repo = new FakeProfileRepository();
        var services = CreateServices(repo);
        var profile = services.Profiles.Create("Lucas", "avatar_tucano");
        profile.PlacementLevel = ReadingLevel.Silabico;
        profile.Level = ReadingLevel.Alfabetico;

        var report = services.Reports.Build(profile);

        Assert.Contains(report.Recommendations, r => r.Contains("avançou", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void EducatorReportService_Export_DelegatesToReportExporter()
    {
        var repo = new FakeProfileRepository();
        var exporter = new FakeReportExporter();
        var services = CreateServices(repo, exporter: exporter);
        var profile = services.Profiles.Create("Clara", "avatar_arara");

        string path = services.Reports.Export(profile);

        Assert.Equal("C:\\reports\\Clara.html", path);
        Assert.NotNull(exporter.LastExported);
        Assert.Equal("Clara", exporter.LastExported.ChildName);
    }

    [Fact]
    public void LearningSessionService_StartStage_TracksStageStarsUnlocksNextStageAndBossGateOpensNextWorld()
    {
        var repo = new FakeProfileRepository();
        var clock = new FakeClock();
        var services = CreateServices(repo, clock: clock, seed: 77);
        var profile = services.Profiles.Create("Marina", "avatar_arara");

        // 1. Start the entry stage of Ilha 1 (p1_rimas) and ace without hints -> 3 stars + unlocks p2_silabas
        var stage1 = services.Learning.StartStage(profile, worldId: 1, stageId: "p1_rimas");
        Assert.Equal("p1_rimas", stage1.StageId);
        Assert.Equal(1, stage1.WorldId);

        while (stage1.Next() is { } ex)
        {
            stage1.Submit(new ExerciseResult(ex, 0, false, false, [], TimeSpan.FromSeconds(2)));
            clock.Advance(TimeSpan.FromSeconds(2));
        }

        var summary1 = stage1.Complete();
        Assert.Equal("p1_rimas", summary1.StageId);
        Assert.Equal(3, summary1.Stars);
        Assert.Contains("p2_silabas", summary1.NewlyUnlockedStageIds);
        Assert.True(profile.Stages.TryGetValue("p1_rimas", out var rec1));
        Assert.Equal(3, rec1!.BestStars);
        Assert.Equal(1, rec1.Completions);
        Assert.Equal("p1_rimas", profile.LastStageByWorld[1]);

        // 2. Completing a Bonus stage uses concise 6-exercise length and awards 2 stars when a hint is used
        profile.Settings.SessionLength = 10;
        var bonus = services.Learning.StartStage(profile, worldId: 1, stageId: "p_bonus_estrelas");
        Assert.Equal(6, bonus.Total);
        bool first = true;
        while (bonus.Next() is { } ex)
        {
            bonus.Submit(new ExerciseResult(ex, 0, first, false, [], TimeSpan.FromSeconds(2)));
            first = false;
        }

        var bonusSummary = bonus.Complete();
        Assert.Equal(2, bonusSummary.Stars); // 100% accuracy but hint used -> capped at 2 stars per §4.1

        // 3. Completing Island 1 BossGate (p_boss_farol) unlocks Island 2 automatically
        var boss = services.Learning.StartStage(profile, worldId: 1, stageId: "p_boss_farol");
        while (boss.Next() is { } ex)
        {
            boss.Submit(new ExerciseResult(ex, 0, false, false, [], TimeSpan.FromSeconds(2)));
        }

        var bossSummary = boss.Complete();
        Assert.Contains(2, profile.UnlockedWorlds);
        Assert.Contains(2, bossSummary.WorldsUnlocked);
        Assert.True(services.Learning.IsWorldUnlocked(profile, 2));
    }

    private static AppServices CreateServices(
        FakeProfileRepository repo,
        FakeReportExporter? exporter = null,
        FakeClock? clock = null,
        int seed = 123) =>
        ApplicationFactory.Create(
            repo,
            exporter ?? new FakeReportExporter(),
            clock ?? new FakeClock(),
            new FakeRandomSource(seed));

    private sealed class FakeProfileRepository : IProfileRepository
    {
        private readonly Dictionary<Guid, ChildProfile> _store = [];

        public int SaveCount { get; private set; }

        public IReadOnlyList<ChildProfile> LoadAll() => _store.Values.ToList();

        public ChildProfile? Load(Guid id) => _store.TryGetValue(id, out var p) ? p : null;

        public void Save(ChildProfile profile)
        {
            SaveCount++;
            _store[profile.Id] = profile;
        }

        public void Delete(Guid id) => _store.Remove(id);
    }

    private sealed class FakeReportExporter : IReportExporter
    {
        public EducatorReport? LastExported { get; private set; }

        public string Export(EducatorReport report)
        {
            LastExported = report;
            return $"C:\\reports\\{report.ChildName}.html";
        }
    }

    private sealed class FakeClock : IClock
    {
        public DateTimeOffset Now { get; private set; } = new(2026, 6, 15, 14, 0, 0, TimeSpan.FromHours(-3));

        public void Advance(TimeSpan delta) => Now = Now.Add(delta);
    }

    private sealed class FakeRandomSource(int seed) : IRandomSource
    {
        private readonly Random _random = new(seed);

        public int Next(int minInclusive, int maxExclusive) => _random.Next(minInclusive, maxExclusive);

        public double NextDouble() => _random.NextDouble();
    }
}
