using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Scenes;
using AlphaKids.Game.Toon;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Micro-Fase B.1 (T-GDD §2.1): valida o catálogo dos 6 wallpapers (<c>PR-PAISAGEM-1…6</c>),
/// o atlas empacotado <c>splash_fx</c> (incluindo 0.5× LOW, BC7 e RAM staging MUITO ALTO),
/// os shaders escaláveis (farol + ondas + coqueiros), o desvio de notas/brisa via <c>FlowField2D</c>
/// com 0 B/quadro alocados e o isolamento da Zona A em <see cref="SplashScene"/>.
/// </summary>
[Collection("HeadlessInput")]
public sealed class StageB1SplashWallpaperTests : IDisposable
{
    public void Dispose() => Input.ResetHeadlessForTest();

    [Fact]
    public void SplashWallpaperCatalog_All6BoardsExistInRegistryWithCanonical4LayerFactorsAndWarmInk()
    {
        Assert.Equal(6, SplashWallpaperCatalog.All.Count);
        Assert.Equal([0.08f, 0.25f, 0.55f, 1.00f], SplashWallpaperCatalog.CanonicalLayerFactors);

        var registryById = ToonBoardRegistry.All.ToDictionary(b => b.Id, StringComparer.Ordinal);
        for (var i = 0; i < 6; i++)
        {
            var spec = SplashWallpaperCatalog.All[i];
            Assert.Equal(i + 1, spec.IslandNumber);
            Assert.True(registryById.ContainsKey(spec.BoardId), $"Prancha ausente no ToonBoardRegistry: {spec.BoardId}");
            Assert.Equal(ToonPaletteTokens.Ink.Rgb, spec.Palette.InkOutline);
            Assert.NotEqual(0x000000u, spec.Palette.InkOutline);
            Assert.NotEmpty(spec.FloatingGlyphs);
            Assert.False(string.IsNullOrWhiteSpace(spec.HostDisplayName));
            Assert.False(string.IsNullOrWhiteSpace(spec.HostGreetingPtBr));
        }

        // Ilha 1 (Praia das Vogais): vogais canônicas A E I O U e feixe do Farol
        var ilha1 = SplashWallpaperCatalog.ForId(SplashWallpaperId.Ilha1Praia);
        Assert.Equal(["A", "E", "I", "O", "U"], ilha1.FloatingGlyphs);
        Assert.Equal(SplashFocalLightKind.LighthouseBeam, ilha1.FocalLight);
        Assert.Equal("Tico Tucano", ilha1.HostDisplayName);

        // Ilha 6 (Torre Cifra-Cinza): desbloqueio pós-campanha
        var ilha6 = SplashWallpaperCatalog.ForId(SplashWallpaperId.Ilha6Torre);
        Assert.True(ilha6.IsPostCampaignUnlock);
        Assert.Equal(SplashFocalLightKind.TowerSoundRings, ilha6.FocalLight);

        // Alternância cíclica com e sem Ilha 6
        Assert.Equal(SplashWallpaperId.Ilha1Praia, SplashWallpaperCatalog.Next(SplashWallpaperId.Ilha5Folclore, includeIsland6: false));
        Assert.Equal(SplashWallpaperId.Ilha6Torre, SplashWallpaperCatalog.Next(SplashWallpaperId.Ilha5Folclore, includeIsland6: true));
        Assert.Equal(SplashWallpaperId.Ilha1Praia, SplashWallpaperCatalog.Next(SplashWallpaperId.Ilha6Torre, includeIsland6: true));
    }

    [Fact]
    public async Task ShippedSplashFxAtlas_LoadsAcrossAll4ProfilesWithHalfScaleLowBc7SidecarsAndZeroDiskUltraSwap()
    {
        var atlasDir = ResolveShippedAtlasDirectory();
        var manifestPath = Path.Combine(atlasDir, "splash_fx.atlas.json");
        Assert.True(File.Exists(manifestPath), $"Manifesto splash_fx não encontrado em {manifestPath}");

        // Confirma presença de todas as 5 escalas PNG + 5 sidecars BC7 DDS (.5x, 1x, 1.5x, 2x, 3x)
        string[] expectedScales = ["0.5x", "1x", "1.5x", "2x", "3x"];
        foreach (var scale in expectedScales)
        {
            Assert.True(File.Exists(Path.Combine(atlasDir, $"splash_fx@{scale}_0.png")), $"PNG ausente: {scale}");
            Assert.True(File.Exists(Path.Combine(atlasDir, $"splash_fx@{scale}_0.bc7.dds")), $"BC7 DDS ausente: {scale}");
        }

        var source = new TrackingMemoryPageSource();
        using var lib = new ToonAtlasLibrary(atlasDir, source);
        using var coord = new ToonAtlasPreloadCoordinator(lib, ownsLibrary: false, suggestGcOnLowEvict: false);

        // 1) LOW -> carrega 1.0× (50% da resolução FullHD 2×) dentro do orçamento 96 MB + confirma suporte nativo à variante 0.5× sob pressão extrema
        var low = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Low);
        var lowRes = coord.ActivateContext(SplashWallpaperCatalog.SplashFxAtlasContext, low, low.WorldRenderScale);
        Assert.True(lowRes.IsLoaded, lowRes.Reason);
        Assert.True(lib.TryGetAtlas(SplashWallpaperCatalog.SplashFxAtlasContext, out var lowAtlas));
        Assert.Equal(1.0f, lowAtlas.Scale);
        Assert.True(lowAtlas.TryGetClip("vfx_breeze_sparkle", out var sparkleClip));
        Assert.Equal(4, sparkleClip.FrameCount);

        // Confirma também que a variante derivada 0.5× (Micro-Fase A.2 --derive-half) carrega intacta quando o cap pede 0.5×
        var halfProfile = low.ToToonRenderProfile() with { AtlasScale = 0.5f };
        var halfRes = lib.Load(SplashWallpaperCatalog.SplashFxAtlasContext, halfProfile, renderScale: 0.5f);
        Assert.True(halfRes.IsLoaded, halfRes.Reason);
        Assert.Equal(0.5f, halfRes.Scale);
        Assert.True(lib.TryGetAtlas(SplashWallpaperCatalog.SplashFxAtlasContext, out var halfAtlas));
        Assert.Equal(0.5f, halfAtlas.Scale);

        string[] requiredDrawings =
        [
            "vfx_note_eighth_00",
            "vfx_note_beamed_00",
            "vfx_breeze_sparkle_00",
            "vfx_breeze_sparkle_01",
            "vfx_breeze_sparkle_02",
            "vfx_breeze_sparkle_03",
            "prop_seashell_00",
            "prop_lantern_glow_00",
        ];
        foreach (var id in requiredDrawings)
            Assert.True(lowAtlas.TryGetRegion(id, out _), $"Região ausente no atlas splash_fx: {id}");

        // 2) Sob display HiDPI (renderScale = 3.0×), cada perfil impõe exatamente seu teto de atlas (MÉDIO = 1.5×, ALTO = 2.0×)
        var med = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Medium);
        Assert.True(coord.ActivateContext(SplashWallpaperCatalog.SplashFxAtlasContext, med, renderScale: 3.0f).IsLoaded);
        Assert.True(lib.TryGetAtlas(SplashWallpaperCatalog.SplashFxAtlasContext, out var medAtlas));
        Assert.Equal(1.5f, medAtlas.Scale);

        var high = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        Assert.True(coord.ActivateContext(SplashWallpaperCatalog.SplashFxAtlasContext, high, renderScale: 3.0f).IsLoaded);
        Assert.True(lib.TryGetAtlas(SplashWallpaperCatalog.SplashFxAtlasContext, out var highAtlas));
        Assert.Equal(2.0f, highAtlas.Scale);

        // 3) MUITO ALTO -> Preload em RAM staging + troca em < 1 quadro com 0 leitura de disco (escala 3.0× liberada!)
        lib.UnloadAll();
        var ultra = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.VeryHigh);
        Assert.True(await coord.PreloadAdjacentAsync(SplashWallpaperCatalog.SplashFxAtlasContext, ultra));
        Assert.True(coord.StagingRamBytes > 0);

        var diskReadsBefore = source.DiskLoads;
        var memLoadsBefore = source.MemoryLoads;
        var swap = coord.ActivateContext(SplashWallpaperCatalog.SplashFxAtlasContext, ultra, renderScale: 3.0f);
        Assert.True(swap.IsLoaded, swap.Reason);
        Assert.True(coord.PreloadHits >= 1);
        Assert.True(source.MemoryLoads > memLoadsBefore);
        Assert.Equal(diskReadsBefore, source.DiskLoads);
        Assert.True(coord.LastContextSwapMs < 16.67);
        Assert.True(lib.TryGetAtlas(SplashWallpaperCatalog.SplashFxAtlasContext, out var ultraAtlas));
        Assert.Equal(3.0f, ultraAtlas.Scale);

        lib.UnloadAll();
        Assert.Equal(0, source.LiveHandles);
        Assert.Equal(source.TotalLoads, source.TotalUnloads);
    }

    [Fact]
    public void SplashParallaxStage_FlowFieldSteersNotesOutsideUiHonors4ProfilesAndAllocatesZeroBytesPerFrame()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        using var stage = new SplashParallaxStage();
        var renderStage = new ToonStage();
        var exclusions = SplashParallaxStage.DefaultSplashExclusions();
        stage.Configure(SplashWallpaperId.Ilha1Praia, exclusions, seed: 42);

        int[] countsByLevel = new int[4];
        GraphicsQualityLevel[] levels =
        [
            GraphicsQualityLevel.Low,
            GraphicsQualityLevel.Medium,
            GraphicsQualityLevel.High,
            GraphicsQualityLevel.VeryHigh,
        ];

        for (var li = 0; li < levels.Length; li++)
        {
            var profile = GraphicsQualityProfiles.ForLevel(levels[li]);
            for (var tick = 0; tick < 180; tick++)
                stage.Update(1f / 60f, tick / 60f, new Vector2(640f, 360f), profile);

            countsByLevel[li] = stage.ActiveBreezeParticleCount;
            Assert.True(stage.ActiveBreezeParticleCount > 0);
            Assert.True(stage.ActiveBreezeParticleCount <= profile.MaxParticles);
        }

        // Crescimento estritamente monotônico de partículas entre LOW -> MUITO ALTO
        Assert.True(countsByLevel[0] < countsByLevel[1]);
        Assert.True(countsByLevel[1] < countsByLevel[2]);
        Assert.True(countsByLevel[2] < countsByLevel[3]);

        // Verifica que notas flutuantes se mantêm desviadas das zonas de exclusão da UI
        var insideCount = 0;
        for (var i = 0; i < SplashParallaxStage.MaxFloatingNotes; i++)
        {
            var pos = stage.GetFloatingNotePosition(i);
            if (stage.FlowField.IsInsideExclusionZone(pos.X, pos.Y))
                insideCount++;
        }

        Assert.True(insideCount <= 1, $"FlowField2D deveria manter notas fora da UI central, mas {insideCount} ficaram dentro.");

        // Aquecimento único (garante atlas carregado / estado estabilizado antes da medição GC)
        var highProfile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        stage.Update(1f / 60f, 1.0f, new Vector2(520f, 320f), highProfile);
        renderStage.Clear();
        stage.EnqueueWorldLayers(renderStage, services, highProfile, 1.0f);

        // Medição estrita: 1 000 quadros consecutivos com 0 B alocados no heap!
        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 1_000; frame++)
        {
            var t = 1.0f + (frame * (1f / 60f));
            stage.Update(1f / 60f, t, new Vector2(640f, 360f), highProfile);
            renderStage.Clear();
            stage.EnqueueWorldLayers(renderStage, services, highProfile, t);
        }

        var deltaBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;
        Assert.Equal(0L, deltaBytes);
    }

    [Fact]
    public void SplashAtmosphereShaders_ScalesLighthouseBeamAndDampsPalmSwayUnderComfortMode()
    {
        using var shaders = new SplashAtmosphereShaders();
        var origin = new Vector2(318f, 162f);

        var low = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Low);
        shaders.DrawLighthouseBeam(origin, 540f, 96f, 0f, Theme.Yellow, 1.0f, low);
        Assert.Equal(LighthouseBeamMode.SimpleAdditiveSprite, shaders.LastBeamModeRendered);

        var med = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Medium);
        shaders.DrawLighthouseBeam(origin, 540f, 96f, 0f, Theme.Yellow, 1.0f, med);
        Assert.Equal(LighthouseBeamMode.DualAdditiveGradient, shaders.LastBeamModeRendered);

        var high = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        shaders.DrawLighthouseBeam(origin, 540f, 96f, 0f, Theme.Yellow, 1.0f, high);
        Assert.Equal(LighthouseBeamMode.VolumetricPixelShader, shaders.LastBeamModeRendered);

        var ultra = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.VeryHigh);
        shaders.DrawLighthouseBeam(origin, 540f, 96f, 0f, Theme.Yellow, 1.0f, ultra);
        Assert.Equal(LighthouseBeamMode.VolumetricShaderWithBloom, shaders.LastBeamModeRendered);

        // Modo Conforto Visual reduz o balanço dos coqueiros (35%) e remove o bloom do farol
        var normalSway = MathF.Abs(SplashAtmosphereShaders.ComputePalmSwayRad(1.1f, 0.2f, ultra.MotionAmplitude));
        var comfortUltra = GraphicsQualityProfiles.ApplyComfortMode(ultra);
        var comfortSway = MathF.Abs(SplashAtmosphereShaders.ComputePalmSwayRad(1.1f, 0.2f, comfortUltra.MotionAmplitude));
        Assert.True(normalSway > 0.01f);
        Assert.True(comfortSway <= normalSway * 0.40f);
        shaders.DrawLighthouseBeam(origin, 540f, 96f, 0f, Theme.Yellow, 1.0f, comfortUltra);
        Assert.Equal(LighthouseBeamMode.VolumetricPixelShader, shaders.LastBeamModeRendered);
    }

    [Fact]
    public void SplashScene_SeparatesWorldFromZoneAEnforcesPass35AndCyclesAll6WallpapersCleanly()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42, toonPreview: true);
        using var scene = new SplashScene(services);
        scene.Enter();

        // 1) Perfil LOW: 0 FBO de mundo, 5 comandos de mundo (Pass 3.5 bloqueado), 2 comandos de Zona A / HUD
        services.QualityManager.SetManualLevel(GraphicsQualityLevel.Low);
        scene.Update(1f / 60f);
        scene.Draw();
        Assert.True(services.PassGraph.ZoneAIsolatedFromWorldMsaaAndSsaa);
        Assert.False(services.PassGraph.LastToonStageUsedWorldFbo);
        Assert.False(services.PassGraph.LastToonStageExecutedPostProcess);
        Assert.Equal(5, services.PassGraph.LastToonStageWorldCommands);
        Assert.Equal(2, services.PassGraph.LastToonStageZoneACommands);

        // 2) Perfil MÉDIO: FBO de mundo ativo (<= 18 MB), Pass 3.5 ainda bloqueado
        services.QualityManager.SetManualLevel(GraphicsQualityLevel.Medium);
        scene.Update(1f / 60f);
        scene.Draw();
        Assert.True(services.PassGraph.LastToonStageUsedWorldFbo);
        Assert.False(services.PassGraph.LastToonStageExecutedPostProcess);
        Assert.Equal(5, services.PassGraph.LastToonStageWorldCommands);
        Assert.Equal(2, services.PassGraph.LastToonStageZoneACommands);

        // 3) Perfil ALTO e MUITO ALTO: Pass 3.5 habilitado exclusivamente no mundo (6 comandos mundo, 2 Zona A)
        services.QualityManager.SetManualLevel(GraphicsQualityLevel.High);
        scene.Update(1f / 60f);
        scene.Draw();
        Assert.True(services.PassGraph.LastToonStageUsedWorldFbo);
        Assert.True(services.PassGraph.LastToonStageExecutedPostProcess);
        Assert.Equal(6, services.PassGraph.LastToonStageWorldCommands);
        Assert.Equal(2, services.PassGraph.LastToonStageZoneACommands);

        services.QualityManager.SetManualLevel(GraphicsQualityLevel.VeryHigh);
        scene.Update(1f / 60f);
        scene.Draw();
        Assert.True(services.PassGraph.LastToonStageExecutedPostProcess);
        Assert.Equal(6, services.PassGraph.LastToonStageWorldCommands);

        // 4) Modo Conforto Visual em MUITO ALTO bloqueia Pass 3.5 mantendo a Zona A intocada
        services.QualityManager.SetVisualComfortMode(true);
        scene.Update(1f / 60f);
        scene.Draw();
        Assert.False(services.PassGraph.LastToonStageExecutedPostProcess);
        Assert.Equal(5, services.PassGraph.LastToonStageWorldCommands);
        Assert.True(services.PassGraph.ZoneAIsolatedFromWorldMsaaAndSsaa);

        // 5) Percorre todos os 6 wallpapers (Ilha 1..6) sem exceções
        foreach (var spec in SplashWallpaperCatalog.All)
        {
            scene.SelectWallpaper(spec.Id, persistTheme: false);
            Assert.Equal(spec.Id, scene.ActiveWallpaperId);
            scene.Update(1f / 60f);
            scene.Draw();
        }

        scene.Exit();
    }

    private static string ResolveShippedAtlasDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "AlphaKids.Game", "Assets", "Toon", "atlas");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Diretório src/AlphaKids.Game/Assets/Toon/atlas não localizado.");
    }

    private sealed class TrackingMemoryPageSource : IMemoryToonPageSource
    {
        private readonly HashSet<int> _live = [];
        private int _nextToken = 1;

        public int DiskLoads { get; private set; }
        public int MemoryLoads { get; private set; }
        public int TotalLoads => DiskLoads + MemoryLoads;
        public int TotalUnloads { get; private set; }
        public int LiveHandles => _live.Count;

        public bool TryLoad(string path, int width, int height, out ToonPageHandle page, out string error)
        {
            error = string.Empty;
            if (!RaylibPageSource.TryReadPngSize(path, out var w, out var h) || w != width || h != height)
            {
                page = default;
                error = "header inválido em disco";
                return false;
            }

            DiskLoads++;
            var token = _nextToken++;
            _live.Add(token);
            page = new ToonPageHandle(token, default, width, height);
            return true;
        }

        public bool TryLoadFromMemory(string fileName, ReadOnlySpan<byte> bytes, int width, int height, out ToonPageHandle page, out string error)
        {
            error = string.Empty;
            if (!RaylibPageSource.TryParsePngHeader(bytes, out var w, out var h) || w != width || h != height)
            {
                page = default;
                error = "header inválido em RAM";
                return false;
            }

            MemoryLoads++;
            var token = _nextToken++;
            _live.Add(token);
            page = new ToonPageHandle(token, default, width, height);
            return true;
        }

        public void Unload(ToonPageHandle page)
        {
            if (page.Token != 0 && _live.Remove(page.Token))
                TotalUnloads++;
        }
    }
}
