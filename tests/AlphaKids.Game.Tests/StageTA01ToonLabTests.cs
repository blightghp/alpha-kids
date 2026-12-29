using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Scenes;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Pacote TA-01 (Programa de Repaginação Toon 2D): laboratório <c>toon_lab</c> navegável sem janela OpenGL,
/// flag estranguladora <c>--toon</c> e coerência entre as cores Raylib e os tokens canônicos do domínio.
/// </summary>
[Collection("HeadlessInput")]
public sealed class StageTA01ToonLabTests : IDisposable
{
    public void Dispose() => Input.ResetHeadlessForTest();

    [Theory]
    [InlineData("toon_lab", 0)]
    [InlineData("toon_lab_motion", 1)]
    [InlineData("toon_lab_palette", 2)]
    [InlineData("toon_lab_atlas", 3)]
    [InlineData("toon_lab_lala", 4)]
    public void DevSceneLauncher_ResolvesToonLabWithInitialTab(string sceneName, int expectedTab)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 11);
        var scene = Assert.IsType<ToonStyleLabScene>(DevSceneLauncher.TryCreate(sceneName, services));
        scene.Enter();
        Assert.Equal(expectedTab, scene.ActiveTab);
        scene.Exit();
    }

    [Fact]
    public void ToonLab_HeadlessKeyboardFlow_TabsComfortIrisAndBack()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 12);
        StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(services);
        var lab = new ToonStyleLabScene(services);
        services.Scenes.Go(lab);
        for (var i = 0; i < 60; i++)
            Step(services); // conclui a transição de entrada antes de enviar teclas
        Assert.Same(lab, services.Scenes.Current);
        Assert.False(services.Scenes.IsTransitioning);

        Step(services, KeyboardKey.Two);
        Assert.Equal(1, lab.ActiveTab);
        Step(services, KeyboardKey.Three);
        Assert.Equal(2, lab.ActiveTab);
        Step(services, KeyboardKey.One);
        Assert.Equal(0, lab.ActiveTab);

        // Modo conforto: perfil efetivo perde tremor e linha fervendo, com movimento reduzido.
        Assert.False(lab.ComfortMode);
        Step(services, KeyboardKey.C);
        Assert.True(lab.ComfortMode);
        Assert.False(lab.ActiveProfile.ScreenShake);
        Assert.False(lab.ActiveProfile.InkBoil);
        Assert.Equal(ToonRenderProfiles.ComfortMotionAmplitude, lab.ActiveProfile.MotionAmplitude);
        Step(services, KeyboardKey.C);
        Assert.False(lab.ComfortMode);

        // Íris de demonstração: fecha até 1 na metade e reabre, depois desliga sozinha.
        Step(services, KeyboardKey.I);
        Assert.True(lab.IrisClock >= 0f);
        var maxClosed = 0f;
        for (var i = 0; i < (int)(ToonStyleLabScene.IrisDemoDuration * 60f) + 10; i++)
        {
            Step(services);
            maxClosed = MathF.Max(maxClosed, lab.IrisClosedness);
        }

        Assert.True(maxClosed > 0.95f, $"íris deveria fechar por completo (máx. {maxClosed})");
        Assert.True(lab.IrisClock < 0f);
        Assert.Equal(0f, lab.IrisClosedness);

        // Esc volta para a Splash pela fila adiada do SceneManager.
        Step(services, KeyboardKey.Escape);
        for (var i = 0; i < 90; i++)
            Step(services);
        Assert.IsType<SplashScene>(services.Scenes.Current);
    }

    [Fact]
    public void ToonLab_ProfileFollowsHardwareTierFromServices()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 13);
        var lab = new ToonStyleLabScene(services);
        var expected = ToonRenderProfiles.FromFeatures(services.EffectiveFeatures);
        Assert.Equal(expected, lab.ActiveProfile);
        Assert.Equal(ToonRenderProfiles.TierFor(services.EffectiveFeatures.EffectiveTier), lab.ActiveProfile.Tier);
    }

    [Fact]
    public void LaunchOptions_ToonIsPermanentDefaultAndRetiredClassicFlagIsSafelyIgnored()
    {
        // TA-23 → TA-24 (v0.4.0-alpha.6): --classic aposentada; Toon 2D é o caminho único padrão (fallback vetorial automático sem arte privada)
        Assert.True(LaunchOptions.Parse([]).ToonPreview);
        Assert.True(LaunchOptions.Parse(["--dev", "--hidden"]).ToonPreview);
        Assert.True(LaunchOptions.Parse(["--toon"]).ToonPreview);
        Assert.True(LaunchOptions.Parse(["--scene", "toon_lab", "--toon", "--quality", "high"]).ToonPreview);
        Assert.True(LaunchOptions.Parse(["--classic"]).ToonPreview);
        Assert.True(LaunchOptions.Parse(["--dev", "--hidden", "--classic"]).ToonPreview);
    }

    [Fact]
    public void ToonPalette_RaylibColorsMirrorDomainTokensAndReadingInvariants()
    {
        Assert.Equal(Theme.Hex(ToonPaletteTokens.Ink.Rgb), ToonPalette.Ink);
        Assert.Equal(Theme.Hex(ToonPaletteTokens.WoodRim.Rgb), ToonPalette.WoodRim);
        Assert.Equal(Theme.Hex(ToonPaletteTokens.ActionGreen.Rgb), ToonPalette.ActionGreen);
        Assert.Equal(Theme.Hex(ToonPaletteTokens.ActionTeal.Rgb), ToonPalette.ActionTeal);

        // A repaginação não pode divergir das cores de leitura do jogo (Zona A).
        Assert.Equal(Theme.Background, ToonPalette.ReadBackground);
        Assert.Equal(Theme.Text, ToonPalette.ReadText);
        Assert.Equal(Theme.SyllableA, Theme.Hex(ToonPaletteTokens.ReadSyllableA.Rgb));
        Assert.Equal(Theme.SyllableB, Theme.Hex(ToonPaletteTokens.ReadSyllableB.Rgb));
        Assert.Equal(ToonPalette.From(ToonPaletteTokens.PortraitBia), ToonPalette.PortraitBackground("bia"));
    }

    [Theory]
    [InlineData(20f, 48f)]
    [InlineData(48f, 48f)]
    [InlineData(64f, 64f)]
    public void ToonUiKit_TouchTargetNeverBelow96Px(float visualRadius, float expectedHitRadius)
    {
        Assert.Equal(expectedHitRadius, ToonUiKit.HitRadius(visualRadius));
        Assert.True(ToonUiKit.HitRadius(visualRadius) * 2f >= ToonUiKit.MinChildTargetPx);
    }

    [Theory]
    [InlineData(10f, ToonShapes.MinInk)]
    [InlineData(80f, 4.8f)]
    [InlineData(600f, ToonShapes.MaxInk)]
    public void ToonShapes_InkWidthIsProportionalButClamped(float size, float expected)
    {
        Assert.Equal(expected, ToonShapes.InkWidth(size), 4);
    }

    [Fact]
    public void ToonShapes_TriangleInsetIsAnExactParallelOffset()
    {
        // Triângulo retângulo 3-4-5 (×20): inraio = (a + b − c) / 2 = 20 px; offset de 5 px ⇒ inraio 15 px.
        var a = new Vector2(0f, 0f);
        var b = new Vector2(80f, 0f);
        var c = new Vector2(0f, 60f);
        var a2 = ToonShapes.ShrinkTowardIncenter(a, a, b, c, 5f);
        var b2 = ToonShapes.ShrinkTowardIncenter(b, a, b, c, 5f);
        var c2 = ToonShapes.ShrinkTowardIncenter(c, a, b, c, 5f);

        // As arestas encolhidas ficam exatamente 5 px para dentro das originais (eixos x = 0 e y = 0).
        Assert.Equal(5f, a2.X, 3);
        Assert.Equal(5f, a2.Y, 3);
        Assert.Equal(5f, b2.Y, 3);
        Assert.Equal(5f, c2.X, 3);

        // Inset maior que o inraio colapsa no incentro em vez de inverter o triângulo.
        var collapsed = ToonShapes.ShrinkTowardIncenter(a, a, b, c, 50f);
        Assert.Equal(20f, collapsed.X, 3);
        Assert.Equal(20f, collapsed.Y, 3);
    }

    [Fact]
    public void ToonProfile_ScreenshotQualityOverrideResolvesToShowcase()
    {
        var ultra = HardwareTierAdvisor.BuildPresetFeatures(GraphicsQualityTier.Ultra, isIntegratedOrSoftwareGpu: false);
        Assert.Equal(ToonRenderTier.Showcase, ToonRenderProfiles.FromFeatures(ultra).Tier);
    }

    private static void Step(GameServices services, KeyboardKey key = KeyboardKey.Null)
    {
        Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f), pressedKey: key);
        services.Scenes.Update(1f / 60f);
    }
}
