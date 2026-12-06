using System.Text.Json;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Infrastructure.Persistence;

namespace AlphaKids.Infrastructure.Tests;

public sealed class JsonProfileRepositoryTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"AlphaKids_RepoTests_{Guid.NewGuid():N}");
    private readonly JsonProfileRepository _repo;

    public JsonProfileRepositoryTests()
    {
        _repo = new JsonProfileRepository(_tempRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup of temp test directory.
        }
    }

    [Fact]
    public void SaveAndLoad_RoundTripsAllNestedProfileData()
    {
        var createdAt = new DateTimeOffset(2026, 3, 10, 9, 30, 0, TimeSpan.FromHours(-3));
        var lastPlayedAt = new DateTimeOffset(2026, 3, 12, 15, 45, 0, TimeSpan.FromHours(-3));
        var masteredAt = new DateTimeOffset(2026, 3, 11, 14, 0, 0, TimeSpan.FromHours(-3));

        var original = new ChildProfile
        {
            Id = Guid.NewGuid(),
            Name = "Sofia",
            AvatarKey = "avatar_tucano",
            CreatedAt = createdAt,
            LastPlayedAt = lastPlayedAt,
            PlacementCompleted = true,
            Level = ReadingLevel.Alfabetico,
            PlacementLevel = ReadingLevel.Silabico,
            Stars = 42,
            SessionsCompleted = 5,
            Stickers = ["arara_azul", "boto_cor_de_rosa"],
            UnlockedWorlds = [1, 2, 3],
            Skills =
            {
                ["L.A"] = new SkillState
                {
                    SkillId = "L.A",
                    PKnown = 0.97,
                    Attempts = 6,
                    FirstTryCorrect = 6,
                    Difficulty = 3,
                    Mastered = true,
                    MasteredAt = masteredAt,
                    Recent = [true, true, true, true, true, true],
                },
                ["W.CVCV"] = new SkillState
                {
                    SkillId = "W.CVCV",
                    PKnown = 0.64,
                    Attempts = 4,
                    FirstTryCorrect = 3,
                    Difficulty = 2,
                    Mastered = false,
                    Recent = [true, false, true, true],
                },
            },
            ReviewCards =
            {
                ["W:BOLA"] = new ReviewCard
                {
                    Item = "W:BOLA",
                    SkillId = "W.CVCV",
                    Box = 3,
                    DueSession = 9,
                    TimesSeen = 4,
                },
            },
            RecentAnswers =
            [
                new AnswerRecord
                {
                    At = lastPlayedAt,
                    SkillId = "D.ESPELHADAS",
                    ExerciseType = "Espelho",
                    Expected = "B",
                    Wrong = ["D"],
                    FirstTryCorrect = false,
                    Seconds = 4.25,
                },
            ],
            History =
            [
                new SessionSummary
                {
                    StartedAt = lastPlayedAt.AddMinutes(-9),
                    EndedAt = lastPlayedAt,
                    WorldId = 3,
                    Exercises = 8,
                    FirstTryCorrect = 7,
                    Stars = 9,
                    NewStickers = ["boto_cor_de_rosa"],
                    SkillsMastered = ["L.A"],
                    LevelBefore = ReadingLevel.SilabicoAlfabetico,
                    LevelAfter = ReadingLevel.Alfabetico,
                    WorldsUnlocked = [3],
                },
            ],
            Settings = new ProfileSettings
            {
                LetterCase = LetterCase.Lower,
                SpeechSpeed = SpeechSpeed.Slow,
                SessionLength = 10,
                MusicVolume = 0.25f,
                EffectsVolume = 0.75f,
                AlwaysShowSyllableColors = true,
            },
        };

        _repo.Save(original);
        var loaded = _repo.Load(original.Id);

        Assert.NotNull(loaded);
        Assert.Equal(ChildProfile.CurrentSchemaVersion, loaded.SchemaVersion);
        Assert.Equal(original.Id, loaded.Id);
        Assert.Equal("Sofia", loaded.Name);
        Assert.Equal("avatar_tucano", loaded.AvatarKey);
        Assert.Equal(createdAt, loaded.CreatedAt);
        Assert.Equal(lastPlayedAt, loaded.LastPlayedAt);
        Assert.True(loaded.PlacementCompleted);
        Assert.Equal(ReadingLevel.Alfabetico, loaded.Level);
        Assert.Equal(ReadingLevel.Silabico, loaded.PlacementLevel);
        Assert.Equal(42, loaded.Stars);
        Assert.Equal(5, loaded.SessionsCompleted);
        Assert.Equal(new[] { "arara_azul", "boto_cor_de_rosa" }, loaded.Stickers);
        Assert.Equal(new[] { 1, 2, 3 }, loaded.UnlockedWorlds);

        Assert.Equal(2, loaded.Skills.Count);
        Assert.True(loaded.Skills["L.A"].Mastered);
        Assert.Equal(masteredAt, loaded.Skills["L.A"].MasteredAt);
        Assert.Equal(0.97, loaded.Skills["L.A"].PKnown, 6);
        Assert.Equal(new[] { true, false, true, true }, loaded.Skills["W.CVCV"].Recent);

        Assert.Single(loaded.ReviewCards);
        Assert.Equal(3, loaded.ReviewCards["W:BOLA"].Box);
        Assert.Equal(9, loaded.ReviewCards["W:BOLA"].DueSession);

        Assert.Single(loaded.RecentAnswers);
        Assert.Equal("B", loaded.RecentAnswers[0].Expected);
        Assert.Equal(new[] { "D" }, loaded.RecentAnswers[0].Wrong);

        Assert.Single(loaded.History);
        Assert.True(loaded.History[0].LevelUp);
        Assert.Equal(7d / 8d, loaded.History[0].Accuracy, 6);

        Assert.Equal(LetterCase.Lower, loaded.Settings.LetterCase);
        Assert.Equal(SpeechSpeed.Slow, loaded.Settings.SpeechSpeed);
        Assert.Equal(10, loaded.Settings.SessionLength);
        Assert.Equal(0.25f, loaded.Settings.MusicVolume, 4);
        Assert.Equal(0.75f, loaded.Settings.EffectsVolume, 4);
        Assert.True(loaded.Settings.AlwaysShowSyllableColors);
    }

    [Fact]
    public void Save_WritesCamelCaseJsonWithStringEnumsSchemaVersionAndNoTempFiles()
    {
        var profile = new ChildProfile
        {
            Id = Guid.NewGuid(),
            SchemaVersion = 0,
            Name = "Lucas",
            CreatedAt = DateTimeOffset.UtcNow,
            Level = ReadingLevel.SilabicoAlfabetico,
            Settings = new ProfileSettings
            {
                LetterCase = LetterCase.Upper,
                SpeechSpeed = SpeechSpeed.Fast,
            },
        };

        _repo.Save(profile);

        var profilesDir = Path.Combine(_tempRoot, "profiles");
        var expectedPath = Path.Combine(profilesDir, $"{profile.Id:N}.json");
        Assert.True(File.Exists(expectedPath));
        Assert.Empty(Directory.GetFiles(profilesDir, "*.tmp"));

        var json = File.ReadAllText(expectedPath);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal(ChildProfile.CurrentSchemaVersion, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("Lucas", root.GetProperty("name").GetString());
        Assert.Equal("SilabicoAlfabetico", root.GetProperty("level").GetString());
        Assert.Equal("Upper", root.GetProperty("settings").GetProperty("letterCase").GetString());
        Assert.Equal("Fast", root.GetProperty("settings").GetProperty("speechSpeed").GetString());
    }

    [Fact]
    public void Save_UpdatesExistingProfileAtomically()
    {
        var profile = new ChildProfile
        {
            Id = Guid.NewGuid(),
            Name = "Bia",
            CreatedAt = DateTimeOffset.UtcNow,
            Stars = 5,
            Level = ReadingLevel.PreSilabico,
        };

        _repo.Save(profile);

        profile.Name = "Beatriz";
        profile.Stars = 28;
        profile.Level = ReadingLevel.Silabico;
        _repo.Save(profile);

        var loaded = _repo.Load(profile.Id);
        Assert.NotNull(loaded);
        Assert.Equal("Beatriz", loaded.Name);
        Assert.Equal(28, loaded.Stars);
        Assert.Equal(ReadingLevel.Silabico, loaded.Level);

        var profilesDir = Path.Combine(_tempRoot, "profiles");
        Assert.Single(Directory.GetFiles(profilesDir, "*.json"));
        Assert.Empty(Directory.GetFiles(profilesDir, "*.tmp"));
    }

    [Fact]
    public void Load_ReturnsNullWhenProfileDoesNotExist()
    {
        var result = _repo.Load(Guid.NewGuid());
        Assert.Null(result);
    }

    [Fact]
    public void LoadAll_ReturnsEmptyWhenDirectoryDoesNotExist()
    {
        var all = _repo.LoadAll();
        Assert.Empty(all);
    }

    [Fact]
    public void LoadAll_OrdersProfilesByMostRecentlyPlayedDescending()
    {
        var t0 = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

        var oldest = new ChildProfile
        {
            Id = Guid.NewGuid(),
            Name = "Antigo",
            CreatedAt = t0,
            LastPlayedAt = t0.AddDays(1),
        };
        var createdOnlyMiddle = new ChildProfile
        {
            Id = Guid.NewGuid(),
            Name = "RecenteCriado",
            CreatedAt = t0.AddDays(3),
            LastPlayedAt = null,
        };
        var newest = new ChildProfile
        {
            Id = Guid.NewGuid(),
            Name = "MaisRecente",
            CreatedAt = t0.AddDays(1),
            LastPlayedAt = t0.AddDays(5),
        };

        _repo.Save(oldest);
        _repo.Save(createdOnlyMiddle);
        _repo.Save(newest);

        var ordered = _repo.LoadAll();
        Assert.Equal(3, ordered.Count);
        Assert.Equal("MaisRecente", ordered[0].Name);
        Assert.Equal("RecenteCriado", ordered[1].Name);
        Assert.Equal("Antigo", ordered[2].Name);
    }

    [Fact]
    public void LoadAll_QuarantinesCorruptedJsonFilesAndSkipsWithoutCrashing()
    {
        var valid = new ChildProfile
        {
            Id = Guid.NewGuid(),
            Name = "Helena",
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _repo.Save(valid);

        var profilesDir = Path.Combine(_tempRoot, "profiles");
        var truncatedPath = Path.Combine(profilesDir, $"{Guid.NewGuid():N}.json");
        var nullLiteralPath = Path.Combine(profilesDir, $"{Guid.NewGuid():N}.json");
        File.WriteAllText(truncatedPath, "{ \"name\": \"Quebrado\", ");
        File.WriteAllText(nullLiteralPath, "null");

        var loaded = _repo.LoadAll();

        Assert.Single(loaded);
        Assert.Equal("Helena", loaded[0].Name);
        Assert.False(File.Exists(truncatedPath));
        Assert.False(File.Exists(nullLiteralPath));

        var corruptBackups = Directory.GetFiles(profilesDir, "*.corrupt.*");
        Assert.Equal(2, corruptBackups.Length);
    }

    [Fact]
    public void Load_QuarantinesCorruptedFileAndReturnsNull()
    {
        var id = Guid.NewGuid();
        var profilesDir = Path.Combine(_tempRoot, "profiles");
        Directory.CreateDirectory(profilesDir);
        var path = Path.Combine(profilesDir, $"{id:N}.json");
        File.WriteAllText(path, "NOT VALID JSON {{{");

        var loaded = _repo.Load(id);

        Assert.Null(loaded);
        Assert.False(File.Exists(path));
        Assert.Single(Directory.GetFiles(profilesDir, $"{id:N}.json.corrupt.*"));
    }

    [Fact]
    public void Delete_RemovesExistingProfileAndIsIdempotent()
    {
        var profile = new ChildProfile
        {
            Id = Guid.NewGuid(),
            Name = "Davi",
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _repo.Save(profile);
        Assert.NotNull(_repo.Load(profile.Id));

        _repo.Delete(profile.Id);
        Assert.Null(_repo.Load(profile.Id));

        // Second delete and deleting a nonexistent ID must not throw.
        _repo.Delete(profile.Id);
        _repo.Delete(Guid.NewGuid());
    }

    [Fact]
    public void Save_PreservesPortugueseAccentsAndSpecialDictionaryKeys()
    {
        var profile = new ChildProfile
        {
            Id = Guid.NewGuid(),
            Name = "João Conceição",
            CreatedAt = DateTimeOffset.UtcNow,
            Skills =
            {
                ["PA.SOM_INICIAL"] = new SkillState { SkillId = "PA.SOM_INICIAL", PKnown = 0.88, Attempts = 5 },
            },
            ReviewCards =
            {
                ["W:PÁSSARO"] = new ReviewCard { Item = "W:PÁSSARO", SkillId = "G.SS", Box = 2 },
            },
        };

        _repo.Save(profile);
        var loaded = _repo.Load(profile.Id);

        Assert.NotNull(loaded);
        Assert.Equal("João Conceição", loaded.Name);
        Assert.True(loaded.Skills.TryGetValue("PA.SOM_INICIAL", out var skill));
        Assert.NotNull(skill);
        Assert.Equal(0.88, skill.PKnown, 4);
        Assert.True(loaded.ReviewCards.TryGetValue("W:PÁSSARO", out var card));
        Assert.NotNull(card);
        Assert.Equal(2, card.Box);
    }

    [Fact]
    public void Load_MigratesV1ProfileTransparentlyWithDefaultNaturalVoiceAndNarrationOn()
    {
        var id = Guid.NewGuid();
        var profilesDir = Path.Combine(_tempRoot, "profiles");
        Directory.CreateDirectory(profilesDir);

        // Legacy v1 JSON without voicePersona, narrationEnabled, or graphicsQuality
        var legacyJson = $$"""
            {
              "schemaVersion": 1,
              "id": "{{id}}",
              "name": "Sofia",
              "level": "Silabico",
              "settings": {
                "letterCase": "Upper",
                "speechSpeed": "Normal",
                "sessionLength": 8,
                "musicVolume": 0.35,
                "effectsVolume": 0.8,
                "alwaysShowSyllableColors": true
              }
            }
            """;
        File.WriteAllText(Path.Combine(profilesDir, $"{id:N}.json"), legacyJson);

        var loaded = _repo.Load(id);
        Assert.NotNull(loaded);
        Assert.Equal(ChildProfile.CurrentSchemaVersion, loaded.SchemaVersion);
        Assert.Equal("Sofia", loaded.Name);
        Assert.True(loaded.Settings.NarrationEnabled);
        Assert.Equal(VoicePersona.LalaJovem, loaded.Settings.VoicePersona);
        Assert.Equal(GraphicsQualityTier.Auto, loaded.Settings.GraphicsQuality);
        Assert.True(loaded.Settings.AlwaysShowSyllableColors);

        // Round-trip saving custom voice, narration & 5-tier graphics settings
        loaded.Settings.VoicePersona = VoicePersona.LucasJovem;
        loaded.Settings.NarrationEnabled = false;
        loaded.Settings.GraphicsQuality = GraphicsQualityTier.Medium;
        _repo.Save(loaded);

        var reloaded = _repo.Load(id);
        Assert.NotNull(reloaded);
        Assert.Equal(VoicePersona.LucasJovem, reloaded.Settings.VoicePersona);
        Assert.False(reloaded.Settings.NarrationEnabled);
        Assert.Equal(GraphicsQualityTier.Medium, reloaded.Settings.GraphicsQuality);
    }

    [Fact]
    public void Load_MigratesV2EcoProfileToV4MediumAndRoundTripsStageProgressAndGraphicsOverrides()
    {
        var id = Guid.NewGuid();
        var profilesDir = Path.Combine(_tempRoot, "profiles");
        Directory.CreateDirectory(profilesDir);

        // Legacy v2 JSON with "Eco" graphicsQuality and without stages, overrides, or preferredTheme
        var v2Json = $$"""
            {
              "schemaVersion": 2,
              "id": "{{id}}",
              "name": "Caio",
              "level": "Alfabetico",
              "settings": {
                "letterCase": "Upper",
                "speechSpeed": "Normal",
                "voicePersona": "LalaJovem",
                "narrationEnabled": true,
                "graphicsQuality": "Eco"
              }
            }
            """;
        File.WriteAllText(Path.Combine(profilesDir, $"{id:N}.json"), v2Json);

        var loaded = _repo.Load(id);
        Assert.NotNull(loaded);
        Assert.Equal(6, ChildProfile.CurrentSchemaVersion);
        Assert.Equal(ChildProfile.CurrentSchemaVersion, loaded.SchemaVersion);
        Assert.Equal(GraphicsQualityTier.Medium, loaded.Settings.GraphicsQuality); // Legacy "Eco" -> official 8 GB iGPU Medium baseline!
        Assert.True(loaded.Settings.DynamicPerformanceProtection);
        Assert.NotNull(loaded.Settings.GraphicsOverrides);
        Assert.NotNull(loaded.Stages);
        Assert.Empty(loaded.Stages);
        Assert.NotNull(loaded.LastStageByWorld);
        Assert.Empty(loaded.LastStageByWorld);

        var completedAt = new DateTimeOffset(2026, 12, 5, 19, 30, 0, TimeSpan.FromHours(-3));
        loaded.Stages["p1_rimas"] = new StageProgressRecord
        {
            StageId = "p1_rimas",
            WorldId = 1,
            BestStars = 3,
            Completions = 2,
            BestAccuracy = 1.0,
            CompletedAt = completedAt,
        };
        loaded.LastStageByWorld[1] = "p1_rimas";
        loaded.Settings.GraphicsQuality = GraphicsQualityTier.Ultra;
        loaded.Settings.DynamicPerformanceProtection = false;
        loaded.Settings.GraphicsOverrides.WaterReflections = false;
        loaded.Settings.GraphicsOverrides.RadianceCascades = true;
        loaded.Settings.PreferredTheme = Domain.Worlds.WorldTheme.Arraial;
        _repo.Save(loaded);

        var reloaded = _repo.Load(id);
        Assert.NotNull(reloaded);
        Assert.Equal(ChildProfile.CurrentSchemaVersion, reloaded.SchemaVersion);
        Assert.True(reloaded.Stages.TryGetValue("p1_rimas", out var rec));
        Assert.NotNull(rec);
        Assert.Equal(3, rec!.BestStars);
        Assert.Equal(2, rec.Completions);
        Assert.Equal(1.0, rec.BestAccuracy, 4);
        Assert.Equal(completedAt, rec.CompletedAt);
        Assert.Equal("p1_rimas", reloaded.LastStageByWorld[1]);
        Assert.Equal(GraphicsQualityTier.Ultra, reloaded.Settings.GraphicsQuality);
        Assert.False(reloaded.Settings.DynamicPerformanceProtection);
        Assert.Equal(false, reloaded.Settings.GraphicsOverrides.WaterReflections);
        Assert.Equal(true, reloaded.Settings.GraphicsOverrides.RadianceCascades);
        Assert.Equal(Domain.Worlds.WorldTheme.Arraial, reloaded.Settings.PreferredTheme);
    }

    [Fact]
    public void Load_SanitizesCaseInsensitiveDuplicateStagesAndOutOfRangeValues()
    {
        var id = Guid.NewGuid();
        var profilesDir = Path.Combine(_tempRoot, "profiles");
        Directory.CreateDirectory(profilesDir);

        var tamperedJson = $$"""
            {
              "schemaVersion": 3,
              "id": "{{id}}",
              "name": "Nina",
              "stages": {
                "p1_rimas": { "stageId": "p1_rimas", "worldId": 99, "bestStars": 12, "completions": -5, "bestAccuracy": 2.5 },
                "P1_RIMAS": { "stageId": "P1_RIMAS", "worldId": 1, "bestStars": 2, "completions": 4, "bestAccuracy": 0.9 },
                "   ": { "stageId": "", "worldId": 1, "bestStars": 3, "completions": 1, "bestAccuracy": 1.0 }
              },
              "lastStageByWorld": {
                "1": "p1_rimas",
                "99": "evil_world"
              }
            }
            """;
        File.WriteAllText(Path.Combine(profilesDir, $"{id:N}.json"), tamperedJson);

        var loaded = _repo.Load(id);
        Assert.NotNull(loaded);
        Assert.Single(loaded.Stages);
        Assert.True(loaded.Stages.TryGetValue("p1_rimas", out var rec));
        Assert.NotNull(rec);
        Assert.Equal(3, rec!.BestStars);
        Assert.Equal(4, rec.Completions);
        Assert.Equal(1.0, rec.BestAccuracy, 4);
        Assert.Single(loaded.LastStageByWorld);
        Assert.Equal("p1_rimas", loaded.LastStageByWorld[1]);
    }
}
