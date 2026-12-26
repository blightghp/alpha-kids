using System.Numerics;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Game.Debug;
using AlphaKids.Game.MiniGames;
using AlphaKids.Game.Toon;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Lote 6: cada minijogo deixa a própria arte pintada residente, não aloca com a tela parada e solta os atlas ao sair.
/// O desenho precisa de janela; o 0 B dele foi conferido no jogo.
/// </summary>
[Collection("HeadlessInput")]
public sealed class Lote6MiniGameStageTests : IDisposable
{
    private const float Step = 1f / 60f;
    private const string Atlas = "Toon/atlas/";

    public void Dispose() => Input.ResetHeadlessForTest();

    [PrivateArtTheory(Atlas + "vfx_universal.atlas.json", Atlas + "typo_zona_a.atlas.json",
        Atlas + "mg_01.atlas.json", Atlas + "mg_02.atlas.json", Atlas + "mg_03.atlas.json", Atlas + "mg_04.atlas.json",
        Atlas + "mg_05.atlas.json", Atlas + "mg_06.atlas.json", Atlas + "mg_07.atlas.json", Atlas + "mg_08.atlas.json",
        Atlas + "mg_09.atlas.json", Atlas + "mg_10.atlas.json", Atlas + "mg_11.atlas.json", Atlas + "mg_12.atlas.json",
        Atlas + "mg_13.atlas.json", Atlas + "mg_14.atlas.json", Atlas + "mg_15.atlas.json")]
    [InlineData(ExerciseType.LetterSound, 1)]
    [InlineData(ExerciseType.SyllableHunt, 2)]
    [InlineData(ExerciseType.WordBuild, 3)]
    [InlineData(ExerciseType.Rhyme, 4)]
    [InlineData(ExerciseType.SyllableCount, 5)]
    [InlineData(ExerciseType.MirrorLetters, 6)]
    [InlineData(ExerciseType.WordListen, 7)]
    [InlineData(ExerciseType.WordRead, 8)]
    [InlineData(ExerciseType.SentenceRead, 8)]
    [InlineData(ExerciseType.LetterTrace, 9)]
    [InlineData(ExerciseType.PhonemeBlend, 10)]
    [InlineData(ExerciseType.SyllableCloze, 11)]
    [InlineData(ExerciseType.MemoryMatch, 12)]
    [InlineData(ExerciseType.RiddleRead, 13)]
    [InlineData(ExerciseType.SentenceBuild, 14)]
    [InlineData(ExerciseType.WordLadder, 15)]
    public void MiniGame_KeepsItsPaintedStageResident_WithoutAllocating_AndReleasesIt(ExerciseType type, int stage)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 80 + stage);
        var library = services.ToonAtlases;
        var context = MiniGameStageArt.ContextFor(stage);
        Input.SetHeadlessFrameForTest(new Vector2(-200f, -200f));

        var game = MiniGameRegistry.Create(type);
        game.Start(DevAppServices.SampleExercise(type, 3), new MiniGameContext(services, WorldTheme.Floresta));
        for (var frame = 0; frame < 240; frame++)
            game.Update(Step);

        Assert.True(library.TryGetAtlas(context, out _));
        Assert.True(library.ResidentBytes <= library.BudgetBytes);

        // O tutor avalia a criança parada a cada 6,5 s (um evento, não o laço de quadros): no máximo dois quadros
        // com alocação em 10 s
        var allocatingFrames = 0;
        for (var frame = 240; frame < 840; frame++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            game.Update(Step);
            if (GC.GetAllocatedBytesForCurrentThread() != before)
                allocatingFrames++;
        }

        Assert.InRange(allocatingFrames, 0, 2);

        MiniGameStageArt.Release(library);
        Assert.False(library.TryGetAtlas(context, out _));
    }

    [PrivateArtFact(Atlas + "vfx_universal.atlas.json", Atlas + "typo_zona_a.atlas.json",
        Atlas + "mg_01.atlas.json", Atlas + "splash_ilha2.atlas.json")]
    public void MiniGameStageArt_ReloadsAtlasVariant_WhenQualityProfileChanges()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 123);
        var high = AlphaKids.Domain.Graphics.GraphicsQualityProfiles.ForLevel(AlphaKids.Domain.Graphics.GraphicsQualityLevel.High);
        var low = AlphaKids.Domain.Graphics.GraphicsQualityProfiles.ForLevel(AlphaKids.Domain.Graphics.GraphicsQualityLevel.Low);

        var stage = MiniGameStageArt.TryLoad(services, MiniGameStageArt.ContextFor(1), MiniGameStageArt.BackdropFor(WorldTheme.Floresta), high);
        Assert.NotNull(stage);
        Assert.True(services.ToonAtlases.TryGetAtlas("mg_01", out var highAtlas));
        Assert.Equal(1.5f, highAtlas.Scale);

        stage.EnsureResident(services, low);
        Assert.True(services.ToonAtlases.TryGetAtlas("mg_01", out var lowAtlas));
        Assert.True(lowAtlas.Scale < highAtlas.Scale, $"esperado reduzir escala em Low (High={highAtlas.Scale}, Low={lowAtlas.Scale})");
        Assert.True(services.ToonAtlases.ResidentBytes <= services.ToonAtlases.BudgetBytes);

        stage.EnsureResident(services, high);
        Assert.True(services.ToonAtlases.TryGetAtlas("mg_01", out var reloadedHigh));
        Assert.Equal(highAtlas.Scale, reloadedHigh.Scale);

        MiniGameStageArt.Release(services.ToonAtlases);
    }
}
