using System.Numerics;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Core;
using AlphaKids.Game.MiniGames;
using AlphaKids.Game.Scenes;
using AlphaKids.Game.Toon;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Micro-Fase B.3 (T-GDD Parte 2 B.3): valida o <see cref="LalaTutorStageView"/> (Lalá pousada na placa/galho
/// apontando em 2-Bone IK sem invadir a Zona A e sincronizada com os 3 níveis de dica pedagógica),
/// a migração Toon 2D de <see cref="SessionScene"/> e <see cref="PlacementScene"/>, e a integridade
/// de todos os 16 <see cref="ExerciseType"/> (15 minijogos) nos 4 perfis sem alterar BKT/ZPD/Leitner.
/// </summary>
[Collection("HeadlessInput")]
public sealed class StageB3TutorAndMinigamesTests : IDisposable
{
    public void Dispose() => Input.ResetHeadlessForTest();

    [Fact]
    public void LalaTutorStageView_Maps3ScaffoldingLevelsProtectsZoneAAndKeepsAnkletCompassUnmirrored()
    {
        // 1) Mapeamento canônico dos 3 níveis de dica pedagógica -> 6 expressões
        Assert.Equal(LalaExpression.Neutral, LalaTutorStageView.MapPedagogicalExpression(MascotMood.Idle, 0, false, false, false, false, 0f));
        Assert.Equal(LalaExpression.Speaking, LalaTutorStageView.MapPedagogicalExpression(MascotMood.Talking, 0, false, false, false, true, 0.5f));
        Assert.Equal(LalaExpression.GentleDoubt, LalaTutorStageView.MapPedagogicalExpression(MascotMood.Thinking, 1, false, false, false, false, 0f));
        Assert.Equal(LalaExpression.Encouraging, LalaTutorStageView.MapPedagogicalExpression(MascotMood.Encouraging, 2, true, false, false, false, 0f));
        Assert.Equal(LalaExpression.Victory, LalaTutorStageView.MapPedagogicalExpression(MascotMood.Celebrating, 0, false, true, false, false, 0f));

        // 2) Poleiro coerente por bioma (placa de madeira vs galho tropical)
        Assert.Equal(LalaPerchKind.WoodenSign, LalaTutorStageView.ResolvePerchForTheme(WorldTheme.Praia));
        Assert.Equal(LalaPerchKind.WoodenSign, LalaTutorStageView.ResolvePerchForTheme(WorldTheme.Arraial));
        Assert.Equal(LalaPerchKind.TropicalBranch, LalaTutorStageView.ResolvePerchForTheme(WorldTheme.Floresta));
        Assert.Equal(LalaPerchKind.TropicalBranch, LalaTutorStageView.ResolvePerchForTheme(WorldTheme.Rio));
        Assert.Equal(LalaPerchKind.TropicalBranch, LalaTutorStageView.ResolvePerchForTheme(WorldTheme.Folclore));

        // 3) 2-Bone IK aponta para alvo interno à Zona A SEM jamais atravessar para dentro da Zona A!
        var tutor = new LalaTutorStageView();
        var high = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var zoneA = LalaTutorStageView.DefaultReadingZoneA;
        var targetInsideZoneA = new Vector2(460f, 360f);
        Assert.True(zoneA.Contains(targetInsideZoneA));

        for (var i = 0; i < 45; i++)
        {
            tutor.Update(
                dt: 1f / 60f,
                perchAnchor: new Vector2(92f, 656f),
                scale: 1.62f,
                theme: WorldTheme.Praia,
                expression: LalaExpression.Encouraging,
                speechAmplitude: 0.2f,
                profile: high,
                pointTargetWorld: targetInsideZoneA,
                protectedZoneA: zoneA,
                plaqueLabel: "sílabas");
        }

        var tipPos = tutor.Rig.Skeleton.GetBoneWorldPosition(LalaBoneId.WingRTip);
        Assert.False(zoneA.Contains(tipPos), $"Ponta da asa IK invadiu a Zona A em {tipPos}!");
        Assert.Equal(112, tutor.Rig.ActiveMesh.VertexCount);
        Assert.False(tutor.Rig.Skeleton.GetSocketPose(LalaSocketId.AnkletCompassL).Mirrored);
        Assert.True(ToonZoneA.VerifyColorInvariants());
    }

    [Fact]
    public void All16ExerciseTypes_MountLalaTutorViewAndScaleAcrossAll4ProfilesWithoutBreakingContracts()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(services);

        var levels = new[]
        {
            (GraphicsQualityLevel.Low, 0),
            (GraphicsQualityLevel.Medium, 40),
            (GraphicsQualityLevel.High, 112),
            (GraphicsQualityLevel.VeryHigh, 208),
        };

        var allTypes = Enum.GetValues<ExerciseType>();
        Assert.Equal(16, allTypes.Length);

        var domainRng = new SeededDomainRandom(42);
        for (var idx = 0; idx < allTypes.Length; idx++)
        {
            var type = allTypes[idx];
            Assert.True(MiniGameRegistry.HasRealImplementation(type), $"Minijogo real ausente para {type}");

            var (level, expectedVerts) = levels[idx % levels.Length];
            services.QualityManager.SetManualLevel(level);

            var skill = PickSkill(type);
            var difficulty = (idx % 3) switch { 0 => 1, 1 => 3, _ => 5 };
            var exercise = ExerciseGenerator.Generate(skill, type, difficulty, domainRng);
            var game = MiniGameRegistry.Create(type);
            var mgBase = Assert.IsAssignableFrom<MiniGameBase>(game);

            game.Start(exercise, new MiniGameContext(services, (WorldTheme)(idx % 5), IsPlacement: false));
            for (var tick = 0; tick < 12; tick++)
            {
                Input.SetHeadlessFrameForTest(new Vector2(640f, 360f));
                game.Update(1f / 60f);
                game.Draw();
            }

            Assert.Equal(expectedVerts, mgBase.TutorView.Rig.ActiveMesh.VertexCount);
            Assert.False(mgBase.TutorView.Rig.Skeleton.GetSocketPose(LalaSocketId.AnkletCompassL).Mirrored);
            Assert.False(LalaTutorStageView.DefaultReadingZoneA.Contains(mgBase.TutorView.Rig.Skeleton.GetBoneWorldPosition(LalaBoneId.WingRTip)));
        }
    }

    [Fact]
    public void SessionSceneAndPlacementScene_RenderToon2DAndLalaTutorCleanlyHeadless()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(services);
        services.QualityManager.SetManualLevel(GraphicsQualityLevel.High);

        // 1) PlacementScene (Intro -> Playing -> Draw)
        var placement = new PlacementScene(services);
        placement.Enter();
        for (var i = 0; i < 10; i++)
        {
            Input.SetHeadlessFrameForTest(new Vector2(640f, 360f));
            placement.Update(1f / 60f);
            placement.Draw();
        }
        placement.Exit();

        // 2) SessionScene normal + Portão Mestre BossGate (p_boss_farol)
        foreach (var stageId in new[] { "p1_rimas", "p_boss_farol" })
        {
            var session = new SessionScene(services, worldId: 1, stageId: stageId);
            session.Enter();
            for (var i = 0; i < 10; i++)
            {
                Input.SetHeadlessFrameForTest(new Vector2(640f, 360f));
                session.Update(1f / 60f);
                session.Draw();
            }
            session.Exit();
        }

        Assert.True(ToonZoneA.VerifyColorInvariants());
    }

    private static SkillId PickSkill(ExerciseType type) => type switch
    {
        ExerciseType.LetterSound or ExerciseType.LetterTrace => new SkillId("L.A"),
        ExerciseType.SyllableHunt => new SkillId("S.BA"),
        ExerciseType.WordBuild or ExerciseType.SyllableCloze => new SkillId("W.CVCV"),
        ExerciseType.Rhyme => new SkillId("PA.RIMA"),
        ExerciseType.SyllableCount => new SkillId("PA.SILABAS"),
        ExerciseType.MirrorLetters => new SkillId("D.ESPELHADAS"),
        ExerciseType.WordListen => new SkillId("D.SURDAS_SONORAS"),
        ExerciseType.WordRead or ExerciseType.MemoryMatch => new SkillId("W.CVCV"),
        ExerciseType.PhonemeBlend => new SkillId("W.CVCVCV"),
        ExerciseType.SentenceRead or ExerciseType.SentenceBuild => new SkillId("F.FRASE_SIMPLES"),
        ExerciseType.RiddleRead => new SkillId("F.COMPREENSAO"),
        ExerciseType.WordLadder => new SkillId("D.ESPELHADAS"),
        _ => new SkillId("L.A"),
    };
}
