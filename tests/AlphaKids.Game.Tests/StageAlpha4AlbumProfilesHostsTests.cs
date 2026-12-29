using System.Numerics;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Toon;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Game.MiniGames;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Scenes;
using AlphaKids.Game.Toon;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Bateria de validação da etapa <c>v0.4.0-alpha.4</c>:
/// <list type="bullet">
///   <item>Álbum de 48 figurinhas com retrocompatibilidade de perfis legados (01–24), residência paginada de VRAM e pausa no Modo de Conforto;</item>
///   <item>8 avatares infantis (<c>avatars_ui</c>) e casca ilustrada <c>ui_universal</c> nas 7 telas restantes + fallback vetorial + 0 B/quadro GC;</item>
///   <item>Botão de Modo de Conforto Visual em <c>SettingsScene</c> persistido sem PII;</item>
///   <item>5 anfitriões animados das Ilhas 2–5 (<c>IslandHostActor</c>) com residência estrita por ilha;</item>
///   <item>Unificação da anfitriã nos minijogos (Decisão 7) e contraste WCAG AA (>= 4,50:1) de <c>SyllableA</c> na Zona A;</item>
///   <item>Auditoria de orçamento de VRAM nos 4 perfis gráficos (Baixo, Médio, Alto, Muito Alto).</item>
/// </list>
/// </summary>
[Collection("HeadlessInput")]
public sealed class StageAlpha4AlbumProfilesHostsTests : IDisposable
{
    private const string UiAtlas = "Toon/atlas/ui_universal.atlas.json";
    private const string UiSlices = "Toon/atlas/ui_universal.9slice.json";
    private const string AlbumUiAtlas = "Toon/atlas/album_ui.atlas.json";
    private const string AlbumUiSlices = "Toon/atlas/album_ui.9slice.json";
    private const string AlbumVfxAtlas = "Toon/atlas/album_vfx.atlas.json";
    private const string AlbumP1Atlas = "Toon/atlas/album_stickers_p1.atlas.json";
    private const string AlbumP2Atlas = "Toon/atlas/album_stickers_p2.atlas.json";
    private const string AlbumP3Atlas = "Toon/atlas/album_stickers_p3.atlas.json";
    private const string AvatarsAtlas = "Toon/atlas/avatars_ui.atlas.json";
    private const string ZonaAAtlas = "Toon/atlas/typo_zona_a.atlas.json";
    private const string LalaRigFile = "Toon/rig/lala.rig.json";
    private const string LalaRigAtlas = "Toon/atlas/lala_rig.atlas.json";

    public void Dispose() => Input.ResetHeadlessForTest();

    // ──────────────────────── 1. Catálogo de 48 Figurinhas & Retrocompatibilidade ────────────────────────

    [Fact]
    public void StickerCatalog_Has48UniqueStickers_PreservesAll24LegacyKeys_AndMapsFourSpreads()
    {
        Assert.Equal(48, StickerCatalog.All.Count);
        Assert.Equal(4, StickerCatalog.SpreadCount);
        Assert.Equal(12, StickerCatalog.StickersPerSpread);

        var keys = StickerCatalog.All.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(48, keys.Count);

        // Todas as 24 chaves legadas (perfis já salvos em %USERPROFILE%\.alphakids) permanecem idênticas
        string[] legacyKeys =
        [
            "fig_arara_azul", "fig_tucano", "fig_onca_pintada", "fig_mico_leao", "fig_boto", "fig_tatu_bola",
            "fig_capivara", "fig_lobo_guara", "fig_peixe_boi", "fig_tamandua", "fig_preguica", "fig_jabuti",
            "fig_saci", "fig_curupira", "fig_iara", "fig_boitata", "fig_boi_bumba", "fig_sanfona",
            "fig_pipa", "fig_peteca", "fig_fogueira", "fig_caju", "fig_acai", "fig_pao_de_queijo",
        ];
        foreach (var legacy in legacyKeys)
        {
            Assert.NotNull(StickerCatalog.Find(legacy));
            var idx = StickerCatalog.All.ToList().FindIndex(s => s.Key == legacy);
            Assert.InRange(StickerCatalog.SpreadIndexForSticker(idx), 0, 1);
        }

        // Figurinhas 25–48 cobrem as Ilhas 1 a 6 em spreads 2 e 3
        for (var i = 24; i < 48; i++)
        {
            Assert.InRange(StickerCatalog.All[i].IslandNumber, 1, 6);
            Assert.InRange(StickerCatalog.SpreadIndexForSticker(i), 2, 3);
        }

        Assert.Equal("album_stickers_p1", StickerCatalog.AtlasContextForSpread(0));
        Assert.Equal("album_stickers_p2", StickerCatalog.AtlasContextForSpread(1));
        Assert.Equal("album_stickers_p3", StickerCatalog.AtlasContextForSpread(2));
        Assert.Equal("album_stickers_p4", StickerCatalog.AtlasContextForSpread(3));
    }

    // ──────────────────────── 2. 8 Avatares Infantis & Retrocompatibilidade ────────────────────────

    [Fact]
    public void AvatarAtlasKit_MapsAll8LegacyAndDirectAvatarKeysWithoutCollision()
    {
        string[] legacyAvatarKeys =
        [
            "avatar_arara", "avatar_tucano", "avatar_onca", "avatar_boto",
            "avatar_mico", "avatar_tatu", "avatar_capivara", "avatar_jabuti",
        ];
        string[] expectedRegionIds =
        [
            "avatar_01_caio", "avatar_02_bia", "avatar_03_lucas", "avatar_04_taina",
            "avatar_05_pedro", "avatar_06_mariana", "avatar_07_yumi", "avatar_08_leo",
        ];

        var mapped = legacyAvatarKeys.Select(AvatarAtlasKit.RegionIdFor).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(8, mapped.Count);
        foreach (var id in expectedRegionIds)
        {
            Assert.Contains(id, mapped);
            Assert.Equal(id, AvatarAtlasKit.RegionIdFor(id));
        }

        // Fallback seguro para chave desconhecida
        Assert.Equal("avatar_01_caio", AvatarAtlasKit.RegionIdFor("avatar_inexistente"));
    }

    // ──────────────────────── 3. Contraste WCAG AA na Zona A ────────────────────────

    [Fact]
    public void ZonaA_SyllableA_MeetsWcagAaNormalTextContrastAndColorblindSeparation()
    {
        var bg = ToonPaletteTokens.ReadBackground.Rgb;
        var sylA = ToonPaletteTokens.ReadSyllableA.Rgb;
        var sylB = ToonPaletteTokens.ReadSyllableB.Rgb;

        Assert.Equal(0x1A66CCu, sylA);
        Assert.Equal(Theme.Hex(sylA), Theme.SyllableA);

        var ratio = AccessibilityContrastAudit.ContrastRatio(sylA, bg);
        Assert.True(ratio >= AccessibilityContrastAudit.WcagAaNormalTextMin,
            $"SyllableA (#1A66CC) sobre #FBF5E6 deve atingir >= 4,50:1 (obtido {ratio:0.00}:1).");
        Assert.True(ToonZoneA.VerifyColorInvariants());

        var delta = ColorAccessibilityAudit.MinimumSeparationAcrossVisionModes(
            new SrgbColor(Theme.SyllableA.R, Theme.SyllableA.G, Theme.SyllableA.B),
            new SrgbColor(Theme.SyllableB.R, Theme.SyllableB.G, Theme.SyllableB.B));
        Assert.True(delta >= 60.0, $"Separação daltônica SyllableA/B insuficiente: {delta:F1}.");
    }

    // ──────────────────────── 4. Álbum Ilustrado: Paginação VRAM, Conforto e 0 B/quadro ────────────────────────

    [PrivateArtFact(AlbumUiAtlas, AlbumUiSlices, AlbumVfxAtlas, AlbumP1Atlas, AlbumP2Atlas, AlbumP3Atlas, AvatarsAtlas)]
    public void StickerAlbumScene_LoadsOnlyVisibleSpread_ReleasesAllOnExit_AndRespectsComfortMode()
    {
        var services = CreateServicesWithDemoProfile(seed: 410);
        var scene = new StickerAlbumScene(services, illustratedArt: true, startWithCover: false, initialSpread: 0);
        scene.Enter();
        scene.Update(1f / 60f);

        Assert.True(scene.IsIllustrated);
        Assert.Equal(0, scene.SpreadIndex);
        Assert.Equal(0, scene.ResidentStickerSpread);
        Assert.True(services.ToonAtlases.TryGetAtlas("album_ui", out _));
        Assert.True(services.ToonAtlases.TryGetAtlas("album_vfx", out _));
        Assert.True(services.ToonAtlases.TryGetAtlas("album_stickers_p1", out _));
        Assert.False(services.ToonAtlases.TryGetAtlas("album_stickers_p2", out _));
        Assert.False(services.ToonAtlases.TryGetAtlas("album_stickers_p3", out _));
        Assert.False(services.ToonAtlases.TryGetAtlas("album_stickers_p4", out _));

        // Ao virar para o spread 2, p1 fica só até a folha pousar (ela ainda mostra as figurinhas antigas)
        scene.TurnToSpread(2);
        scene.Update(1f / 60f);
        Assert.Equal(2, scene.SpreadIndex);
        Assert.Equal(2, scene.ResidentStickerSpread);
        Assert.True(scene.IsPageFlipPlaying);
        Assert.True(services.ToonAtlases.TryGetAtlas("album_stickers_p1", out _));
        Assert.True(services.ToonAtlases.TryGetAtlas("album_stickers_p3", out _));

        for (var frame = 0; frame < 60; frame++)
            scene.Update(1f / 60f);

        // Depois da virada, somente p3 continua residente
        Assert.False(scene.IsPageFlipPlaying);
        Assert.False(services.ToonAtlases.TryGetAtlas("album_stickers_p1", out _));
        Assert.True(services.ToonAtlases.TryGetAtlas("album_stickers_p3", out _));

        // Modo de Conforto Visual pausa 100% dos flipbooks e animações decorativas do álbum
        services.QualityManager.SetVisualComfortMode(true);
        scene.TurnToSpread(1);
        scene.Update(1f / 60f);
        Assert.True(services.QualityManager.ActiveProfile.VisualComfortModeActive);
        Assert.True(services.QualityManager.ActiveProfile.MotionAmplitude < 0.5f);
        Assert.False(scene.IsPageFlipPlaying);
        Assert.False(scene.IsConfettiPlaying);
        Assert.False(scene.IsGoldDustPlaying);

        // Regime estável: 0 B alocados no GC por quadro
        AssertZeroAllocSteadyState(scene);

        // Ao sair, todos os contextos do álbum são liberados da VRAM
        scene.Exit();
        Assert.False(services.ToonAtlases.TryGetAtlas("album_ui", out _));
        Assert.False(services.ToonAtlases.TryGetAtlas("album_vfx", out _));
        Assert.False(services.ToonAtlases.TryGetAtlas("album_stickers_p1", out _));
        Assert.False(services.ToonAtlases.TryGetAtlas("album_stickers_p2", out _));
        Assert.False(services.ToonAtlases.TryGetAtlas("album_stickers_p3", out _));
        Assert.False(services.ToonAtlases.TryGetAtlas("album_stickers_p4", out _));
        Assert.False(services.ToonAtlases.TryGetAtlas("avatars_ui", out _));
    }

    [Fact]
    public void StickerAlbumScene_VectorFallback_WorksCleanlyWithoutPrivateArt_AndAllocatesZeroBytes()
    {
        var services = CreateServicesWithDemoProfile(seed: 411);
        var scene = new StickerAlbumScene(services, illustratedArt: false);
        scene.Enter();
        scene.Update(1f / 60f);

        Assert.False(scene.IsIllustrated);
        AssertZeroAllocSteadyState(scene);

        scene.TurnToSpread(3);
        scene.Update(1f / 60f);
        Assert.Equal(3, scene.SpreadIndex);
        scene.Exit();
    }

    // ──────────────────────── 5. Telas de Casca (Ilustrado + Fallback + 0 B/quadro) ────────────────────────

    [Fact]
    public void ShellScenes_VectorFallback_RunCleanlyAndAllocateZeroBytesInSteadyState()
    {
        var services = CreateServicesWithDemoProfile(seed: 412);
        var profile = services.CurrentProfile!;
        var sampleEval = BuildSampleEvaluation(services);

        Scene[] scenes =
        [
            new ProfileSelectScene(services, illustratedArt: false),
            new CreateProfileScene(services, illustratedArt: false),
            new WelcomeOnboardingScene(services, illustratedArt: false),
            new LegalTermsScene(services, illustratedArt: false),
            new IntakeTriageScene(services, profile, illustratedArt: false),
            new IntakeTriageScene(services, profile, AccessRole.Responsavel, sampleEval, illustratedArt: false),
            new LoadingTransitionScene(services, () => new WorldMapScene(services), WorldTheme.Praia, "Carregando...", "mirror", allowAutoAdvance: false, illustratedArt: false),
            new PlacementScene(services, illustratedArt: false),
        ];

        foreach (var scene in scenes)
        {
            scene.Enter();
            scene.Update(1f / 60f);
            AssertZeroAllocSteadyState(scene);
            scene.Exit();
        }
    }

    [PrivateArtFact(UiAtlas, UiSlices, AvatarsAtlas, ZonaAAtlas)]
    public void ShellScenes_IllustratedMode_ActivatesUiUniversalAndAvatars_AndAllocatesZeroBytes()
    {
        var services = CreateServicesWithDemoProfile(seed: 413);
        var profile = services.CurrentProfile!;
        var sampleEval = BuildSampleEvaluation(services);

        var profiles = new ProfileSelectScene(services, illustratedArt: true);
        profiles.Enter();
        profiles.Update(1f / 60f);
        Assert.True(profiles.IsIllustrated);
        Assert.True(profiles.HasIllustratedAvatars);
        AssertZeroAllocSteadyState(profiles);
        profiles.Exit();
        Assert.False(services.ToonAtlases.TryGetAtlas("avatars_ui", out _));

        var create = new CreateProfileScene(services, illustratedArt: true);
        create.Enter();
        create.Update(1f / 60f);
        Assert.True(create.IsIllustrated);
        Assert.True(create.HasIllustratedAvatars);
        AssertZeroAllocSteadyState(create);
        create.Exit();

        var welcome = new WelcomeOnboardingScene(services, illustratedArt: true);
        welcome.Enter();
        welcome.Update(1f / 60f);
        Assert.True(welcome.IsIllustrated);
        AssertZeroAllocSteadyState(welcome);
        welcome.Exit();

        var legal = new LegalTermsScene(services, illustratedArt: true);
        legal.Enter();
        legal.Update(1f / 60f);
        Assert.True(legal.IsIllustrated);
        AssertZeroAllocSteadyState(legal);
        legal.Exit();

        var triageQ = new IntakeTriageScene(services, profile, illustratedArt: true);
        triageQ.Enter();
        triageQ.Update(1f / 60f);
        Assert.True(triageQ.IsIllustrated);
        AssertZeroAllocSteadyState(triageQ);
        triageQ.Exit();

        var triageP = new IntakeTriageScene(services, profile, AccessRole.Responsavel, sampleEval, illustratedArt: true);
        triageP.Enter();
        triageP.Update(1f / 60f);
        Assert.True(triageP.IsIllustrated);
        AssertZeroAllocSteadyState(triageP);
        triageP.Exit();

        var loading = new LoadingTransitionScene(services, () => new WorldMapScene(services), WorldTheme.Floresta, "Indo à Floresta...", "mirror", allowAutoAdvance: false, illustratedArt: true);
        loading.Enter();
        loading.Update(1f / 60f);
        Assert.True(loading.IsIllustrated);
        AssertZeroAllocSteadyState(loading);
        loading.Exit();

        var placement = new PlacementScene(services, illustratedArt: true);
        placement.Enter();
        placement.Update(1f / 60f);
        Assert.True(placement.IsIllustrated);
        Assert.True(placement.HasZonaABlock);
        AssertZeroAllocSteadyState(placement);
        placement.Exit();
    }

    // ──────────────────────── 6. Modo de Conforto Visual em SettingsScene ────────────────────────

    [Fact]
    public void SettingsScene_ExposesVisualComfortToggle_AndPersistsPreference()
    {
        var services = CreateServicesWithDemoProfile(seed: 414);
        Assert.False(services.QualityManager.ActiveProfile.VisualComfortModeActive);

        var settings = new SettingsScene(services, initialTab: 0, illustratedArt: false);
        settings.Enter();
        Assert.True(settings.VisualComfortToggleRect.Width >= 70f);
        Assert.True(settings.VisualComfortToggleRect.Height >= 34f);

        services.CurrentProfile!.Settings.VisualComfortMode = true;
        services.ApplySettings(services.CurrentProfile.Settings);
        Assert.True(services.QualityManager.ActiveProfile.VisualComfortModeActive);
        Assert.True(services.QualityManager.ActiveProfile.MotionAmplitude < 0.5f);

        services.CurrentProfile.Settings.VisualComfortMode = false;
        services.ApplySettings(services.CurrentProfile.Settings);
        Assert.False(services.QualityManager.ActiveProfile.VisualComfortModeActive);
        settings.Exit();
    }

    // ──────────────────────── 7. Anfitriões Animados das Ilhas 2–5 (Residência Estrita & 0 B/quadro) ────────────────────────

    [PrivateArtTheory(
        "Toon/rig/host_caju.rig.json", "Toon/atlas/host_caju_rig.atlas.json",
        "Toon/rig/host_capivara.rig.json", "Toon/atlas/host_capivara_rig.atlas.json",
        "Toon/rig/host_pipoca.rig.json", "Toon/atlas/host_pipoca_rig.atlas.json",
        "Toon/rig/host_saci.rig.json", "Toon/atlas/host_saci_rig.atlas.json",
        "Toon/rig/host_boibumba.rig.json", "Toon/atlas/host_boibumba_rig.atlas.json")]
    [InlineData(2, "host_caju", null)]
    [InlineData(3, "host_capivara", null)]
    [InlineData(4, "host_pipoca", null)]
    [InlineData(5, "host_saci", "host_boibumba")]
    public void IslandMapScene_LoadsOnlyActiveIslandHostRigs_ReactsAndReleasesOnExit(
        int worldId, string expectedPrimary, string? expectedSecondary)
    {
        var services = CreateServicesWithDemoProfile(seed: 420 + worldId);
        using var map = new IslandMapScene(services, worldId);
        map.Enter();
        map.Update(1f / 60f);

        Assert.NotNull(map.IslandHost);
        Assert.Equal(expectedPrimary, map.IslandHost!.CharacterId);
        Assert.True(map.IslandHost.IsDrawable);
        Assert.InRange(map.IslandHost.Rig.Meshes.TotalVertices, 12, TexturedMeshRig2D.MaxRigVerticesIsoBudget);

        if (expectedSecondary is not null)
        {
            Assert.NotNull(map.IslandCoHost);
            Assert.Equal(expectedSecondary, map.IslandCoHost!.CharacterId);
            Assert.True(map.IslandCoHost.IsDrawable);
        }
        else
        {
            Assert.Null(map.IslandCoHost);
        }

        // Apenas o(s) anfitrião(ões) desta ilha ficam residentes na biblioteca de atlas
        var expectedSet = new HashSet<string>(StringComparer.Ordinal) { expectedPrimary + "_rig" };
        if (expectedSecondary is not null)
            expectedSet.Add(expectedSecondary + "_rig");

        foreach (var ctx in IslandHostActor.AllHostAtlasContexts)
            Assert.Equal(expectedSet.Contains(ctx), services.ToonAtlases.TryGetAtlas(ctx, out _));

        // Reação ao toque + 0 B/quadro no regime estável
        map.IslandHost.React();
        map.Update(1f / 60f);
        Assert.Equal("react", map.IslandHost.CurrentClipId);

        var profile = services.QualityManager.ActiveProfile;
        map.IslandHost.Update(1f / 60f, new Vector2(140f, 440f), 122f, profile);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 60; i++)
            map.IslandHost.Update(1f / 60f, new Vector2(140f, 440f), 122f, profile);
        var after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);

        // Ao sair da ilha, TODOS os atlas de anfitriões são liberados
        map.Exit();
        foreach (var ctx in IslandHostActor.AllHostAtlasContexts)
            Assert.False(services.ToonAtlases.TryGetAtlas(ctx, out _));
    }

    // ──────────────────────── 8. Unificação da Anfitriã nos Minijogos (Decisão 7) ────────────────────────

    [PrivateArtFact(LalaRigFile, LalaRigAtlas)]
    public void Minigames_SuppressStaticPurpleBirdHost_WhenTexturedGuideIsActive()
    {
        var services = CreateServicesWithDemoProfile(seed: 430);
        var game = MiniGameRegistry.Create(ExerciseType.LetterSound);
        var exercise = new Exercise
        {
            Type = ExerciseType.LetterSound,
            Skill = new Domain.Common.SkillId("L.A"),
            Instruction = "Toque na letra A!",
            Focus = "A",
            PromptText = "A",
            PromptSyllables = ["A"],
            PromptSpeech = "a de abacaxi",
            Options =
            [
                new ExerciseOption("a", "A", true, "a"),
                new ExerciseOption("e", "E", false, "e"),
            ],
            ShowSyllableColors = false,
            Difficulty = 1,
        };

        game.Start(exercise, new MiniGameContext(services, WorldTheme.Praia));
        var mgBase = Assert.IsAssignableFrom<MiniGameBase>(game);
        // Quadro 0 (antes do primeiro Update): evita flash de 1 quadro do recorte estático de Lalá
        Assert.NotNull(mgBase.TutorView.TexturedGuide);
        Assert.True(mgBase.SuppressStaticLalaHost);

        game.Update(1f / 60f);
        Assert.NotNull(mgBase.TutorView.TexturedGuide);
        Assert.True(mgBase.SuppressStaticLalaHost);
        MiniGameStageArt.Release(services.ToonAtlases);
    }

    // ──────────────────────── 9. Auditoria de Orçamento de VRAM nos 4 Perfis ────────────────────────

    [PrivateArtTheory(
        AlbumUiAtlas, AlbumUiSlices, AlbumVfxAtlas, AlbumP1Atlas, AvatarsAtlas,
        UiAtlas, UiSlices,
        "Toon/rig/host_caju.rig.json", "Toon/atlas/host_caju_rig.atlas.json")]
    [InlineData(GraphicsQualityLevel.Low)]
    [InlineData(GraphicsQualityLevel.Medium)]
    [InlineData(GraphicsQualityLevel.High)]
    [InlineData(GraphicsQualityLevel.VeryHigh)]
    public void VramBudget_AlbumAndIslandHost_FitStrictProfileCapsAcrossAllFourProfiles(GraphicsQualityLevel level)
    {
        var services = CreateServicesWithDemoProfile(seed: 440 + (int)level);
        var tier = level switch
        {
            GraphicsQualityLevel.Low => GraphicsQualityTier.Low,
            GraphicsQualityLevel.Medium => GraphicsQualityTier.Medium,
            GraphicsQualityLevel.High => GraphicsQualityTier.High,
            _ => GraphicsQualityTier.Ultra,
        };
        services.CurrentProfile!.Settings.GraphicsQuality = tier;
        services.ApplySettings(services.CurrentProfile.Settings);

        var library = services.ToonAtlases;

        // 1. Álbum paginado (1 página dupla por vez)
        var album = new StickerAlbumScene(services, illustratedArt: true);
        album.Enter();
        album.Update(1f / 60f);
        Assert.True(library.ResidentBytes > 0);
        Assert.True(library.ResidentBytes <= library.BudgetBytes,
            $"Álbum no perfil {level} excedeu teto de VRAM: {library.ResidentBytes / (1024.0 * 1024.0):F2} MB > {library.BudgetBytes / (1024.0 * 1024.0):F2} MB");
        album.Exit();

        // 2. Mapa interno da Ilha 2 + Caju Sapo animado
        using var island = new IslandMapScene(services, 2);
        island.Enter();
        island.Update(1f / 60f);
        Assert.True(library.ResidentBytes > 0);
        Assert.True(library.ResidentBytes <= library.BudgetBytes,
            $"Ilha 2 + Caju no perfil {level} excedeu teto de VRAM: {library.ResidentBytes / (1024.0 * 1024.0):F2} MB > {library.BudgetBytes / (1024.0 * 1024.0):F2} MB");
        island.Exit();
    }

    // ──────────────────────── Helpers ────────────────────────

    private static GameServices CreateServicesWithDemoProfile(int seed)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: seed);
        StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(services);
        services.CurrentProfile!.Stickers = ["fig_arara_azul", "fig_tucano", "fig_saci", "fig_caju", "fig_aratu_das_raizes"];
        return services;
    }

    private static TriageEvaluation BuildSampleEvaluation(GameServices services) =>
        services.App.Onboarding.EvaluateTriage(
            new Dictionary<string, string>
            {
                ["q_stage"] = "stage_1",
                ["q_mirror"] = "mirror_high",
                ["q_phonology"] = "phono_mid_risk",
                ["q_visual"] = "vis_bastao_cor",
                ["q_attention"] = "att_short",
                ["q_theme"] = "theme_floresta",
                ["q_goal"] = "goal_dyslexia",
            },
            childAgeYears: 7);

    private static void AssertZeroAllocSteadyState(Scene scene)
    {
        // Aquece 3 quadros
        for (var i = 0; i < 3; i++)
        {
            scene.Update(1f / 60f);
            scene.Draw();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 30; i++)
        {
            scene.Update(1f / 60f);
            scene.Draw();
        }

        var delta = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, delta);
    }
}
