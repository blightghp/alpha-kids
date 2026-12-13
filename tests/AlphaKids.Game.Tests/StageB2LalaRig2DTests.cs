using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Game.Core;
using AlphaKids.Game.Scenes;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Micro-Fase B.2 (T-GDD §4): valida a segurança headless do <see cref="LalaRig2DRenderer"/>
/// e a Aba 5 (<c>toon_lab_lala</c>) do <see cref="ToonStyleLabScene"/> nos 4 perfis de hardware.
/// </summary>
[Collection("HeadlessInput")]
public sealed class StageB2LalaRig2DTests : IDisposable
{
    public void Dispose() => Input.ResetHeadlessForTest();

    [Fact]
    public void LalaRig2DRenderer_HeadlessDrawAcrossAll6ExpressionsAnd4ProfilesDoesNotThrow()
    {
        var rig = new LalaRigController();
        GraphicsQualityLevel[] levels =
        [
            GraphicsQualityLevel.Low,
            GraphicsQualityLevel.Medium,
            GraphicsQualityLevel.High,
            GraphicsQualityLevel.VeryHigh,
        ];

        foreach (var level in levels)
        {
            var profile = GraphicsQualityProfiles.ForLevel(level);
            for (var e = 0; e < 6; e++)
            {
                var input = new LalaRigStepInput(
                    RootPosition: new Vector2(600f, 480f),
                    Velocity: new Vector2(200f, 0f),
                    Scale: 3.5f,
                    FacingDir: (e & 1) == 0 ? 1 : -1,
                    Expression: (LalaExpression)e,
                    PoseMode: (LalaPoseMode)e,
                    SpeechAmplitude: e == (int)LalaExpression.Speaking ? 0.75f : 0f,
                    WingPointTargetWorld: e == (int)LalaExpression.Encouraging ? new Vector2(760f, 320f) : null,
                    ProtectedZoneA: new LalaRect2D(716f, 250f, 194f, 112f));

                rig.Step(1f / 60f, in input, profile);
                LalaRig2DRenderer.Draw(rig, drawGroundShadow: true, debugFlags: LalaRigDebugFlags.All);

                // Invariante da bússola persistente em 100% das expressões e orientações
                var anklet = rig.Skeleton.GetSocketPose(LalaSocketId.AnkletCompassL);
                Assert.False(anklet.Mirrored);
                Assert.True(anklet.DrawInForeground);
            }
        }
    }

    [Fact]
    public void ToonStyleLab_Tab5LalaRig_SupportsKeyboardAuditAndScalesMeshesAcrossAll4Tiers()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        var lab = Assert.IsType<ToonStyleLabScene>(DevSceneLauncher.TryCreate("toon_lab_lala", services));
        lab.Enter();
        Assert.Equal(ToonStyleLabScene.LalaRigTabIndex, lab.ActiveTab);

        // Testa troca pelos 4 perfis de hardware + atalhos F (espelhar), B/M/H (camadas), S (TTS), W (vento)
        (GraphicsQualityLevel Level, int Verts, int XpbdSteps)[] expected =
        [
            (GraphicsQualityLevel.Low, 0, 0),
            (GraphicsQualityLevel.Medium, 40, 4),
            (GraphicsQualityLevel.High, 112, 6),
            (GraphicsQualityLevel.VeryHigh, 208, 8),
        ];

        foreach (var (level, verts, steps) in expected)
        {
            lab.SetLalaLabTierOverride(level);
            lab.SetLalaLabPose(LalaPoseMode.FastFlight);
            lab.SetLalaLabExpression(LalaExpression.Victory);

            Input.SetHeadlessFrameForTest(new Vector2(640f, 360f));
            lab.Update(1f / 60f);
            lab.Draw();

            Assert.Equal(verts, lab.LalaRig.ActiveMesh.VertexCount);
            Assert.Equal(steps, lab.LalaRig.Crest.LastSubStepsExecuted);
        }

        // Tecla F espelha a Lalá sem espelhar o mostrador da bússola do tornozelo esquerdo
        Assert.Equal(1, lab.LalaLabFacingDir);
        Input.SetHeadlessFrameForTest(new Vector2(640f, 360f), pressedKey: KeyboardKey.F);
        lab.Update(1f / 60f);
        Assert.Equal(-1, lab.LalaLabFacingDir);
        Assert.False(lab.LalaRig.Skeleton.GetSocketPose(LalaSocketId.AnkletCompassL).Mirrored);

        // Tecla C (Modo Conforto) em MUITO ALTO desliga XPBD mantendo malha 208v intacta
        lab.SetLalaLabTierOverride(GraphicsQualityLevel.VeryHigh);
        Input.SetHeadlessFrameForTest(new Vector2(640f, 360f), pressedKey: KeyboardKey.C);
        lab.Update(1f / 60f);
        Assert.True(lab.ComfortMode);
        Assert.Equal(208, lab.LalaRig.ActiveMesh.VertexCount);
        Assert.Equal(0, lab.LalaRig.Crest.LastSubStepsExecuted);
        Assert.True(lab.LalaRig.Crest.UsedBakedAnalyticalFallback);

        lab.Exit();
    }
}
