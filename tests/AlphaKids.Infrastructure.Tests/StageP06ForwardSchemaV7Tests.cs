using System.Text.Json;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Infrastructure.Persistence;

namespace AlphaKids.Infrastructure.Tests;

/// <summary>
/// Stage P-06 (v3.0.0): Verifies forward-compatible JSON serialization of <see cref="ChildProfile"/>
/// for the upcoming <c>Schema v6 → v7</c> transition in <c>v4.0.0</c> (Doc 06 §3, Doc 08 §7.1).
/// </summary>
public sealed class StageP06ForwardSchemaV7Tests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"alphakids_p06_schema_{Guid.NewGuid():N}");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch
        {
            // Best-effort temp cleanup
        }
    }

    [Fact]
    public void JsonProfileRepository_LoadsAndPreservesFutureSchemaV7FieldsWithoutCrashOrDowngrade()
    {
        var profilesDir = Path.Combine(_tempRoot, "profiles");
        Directory.CreateDirectory(profilesDir);

        var id = Guid.NewGuid();
        var futureV7Json = $$"""
        {
          "schemaVersion": 7,
          "id": "{{id}}",
          "name": "Bia",
          "avatarKey": "avatar_arara",
          "placementCompleted": true,
          "level": "SilabicoAlfabetico",
          "stars": 21,
          "unlockedWorlds": [1, 2, 3],
          "settings": {
            "voicePersona": "BiaSuave",
            "masterVolume": 0.85,
            "narrationVolume": 1.0,
            "classicFilmShaderEnabled": false,
            "futureExperimentalToggle": "ignored_cleanly"
          },
          "campaignStoryState": {
            "preferredHeroId": "tico",
            "island6Revealed": false,
            "extraStages": {
              "1-A": { "unlocked": true, "completed": true, "secretRouteFound": true }
            }
          },
          "expeditionJournalState": {
            "unlockedCards": ["card_1a_tico", "card_1a_secret"]
          }
        }
        """;

        var path = Path.Combine(profilesDir, $"{id:N}.json");
        File.WriteAllText(path, futureV7Json);

        var repo = new JsonProfileRepository(_tempRoot);
        var loaded = repo.Load(id);

        Assert.NotNull(loaded);
        Assert.Equal(7, loaded.SchemaVersion); // Must NOT downgrade Schema v7 back to v6!
        Assert.Equal("Bia", loaded.Name);
        Assert.Equal(ReadingLevel.SilabicoAlfabetico, loaded.Level);
        Assert.Equal(21, loaded.Stars);
        Assert.Equal(VoicePersona.BiaSuave, loaded.Settings.VoicePersona);
        Assert.NotNull(loaded.FutureSchemaExtensionData);
        Assert.True(loaded.FutureSchemaExtensionData.ContainsKey("campaignStoryState"));
        Assert.True(loaded.FutureSchemaExtensionData.ContainsKey("expeditionJournalState"));

        // Saving in v3.0.0 must preserve future v4.0 extension blocks and schema version cleanly!
        loaded.Stars = 24;
        repo.Save(loaded);

        var reloaded = repo.Load(id);
        Assert.NotNull(reloaded);
        Assert.Equal(7, reloaded.SchemaVersion);
        Assert.Equal(24, reloaded.Stars);
        Assert.NotNull(reloaded.FutureSchemaExtensionData);
        Assert.True(reloaded.FutureSchemaExtensionData.TryGetValue("campaignStoryState", out var storyJson));
        Assert.Equal("tico", storyJson.GetProperty("preferredHeroId").GetString());
        Assert.True(reloaded.FutureSchemaExtensionData.ContainsKey("expeditionJournalState"));

        // Must NOT have quarantined the valid forward-schema profile
        Assert.Empty(Directory.GetFiles(profilesDir, "*.corrupt.*"));
    }

    [Fact]
    public void JsonProfileRepository_CapsExcessiveUnknownFutureKeysAgainstCwe400()
    {
        var profilesDir = Path.Combine(_tempRoot, "profiles");
        Directory.CreateDirectory(profilesDir);

        var id = Guid.NewGuid();
        var dict = new Dictionary<string, object>
        {
            ["schemaVersion"] = 7,
            ["id"] = id,
            ["name"] = "Lucas",
        };
        for (var i = 0; i < 60; i++)
            dict[$"futureKey_{i:D2}"] = i;

        var path = Path.Combine(profilesDir, $"{id:N}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(dict));

        var repo = new JsonProfileRepository(_tempRoot);
        var loaded = repo.Load(id);

        Assert.NotNull(loaded);
        Assert.NotNull(loaded.FutureSchemaExtensionData);
        Assert.InRange(loaded.FutureSchemaExtensionData.Count, 1, 32);
    }
}
