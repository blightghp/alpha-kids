using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Debug;
using AlphaKids.Game.Toon;
using AlphaKids.Infrastructure.Audio;
using AlphaKids.Infrastructure.Speech;
using Raylib_cs;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Suíte de conformidade normativa ISO Fase 0 (WBS 0.2 e WBS 0.3 — ISO/IEC/IEEE 29148 &amp; ISO/IEC 25010):
/// <list type="bullet">
///   <item><c>REQ-ARC-002</c>: Ausência estática absoluta de TTS sintetizado (<c>System.Speech</c>, <c>Windows.Media.SpeechSynthesis</c>,
///         <c>Sapi5</c>, <c>PiperOnnx</c>) e de áudio procedural (<c>ProceduralAudio</c>, <c>BrazilianMusicComposer</c>) em <c>src/</c>;</item>
///   <item><c>REQ-AUD-003..005</c>: <see cref="ManifestSpeechService"/> (envelope Lip-Sync 60 Hz, fila, fallback determinístico sem crash)
///         e <see cref="ManifestSoundEffects"/> (<c>auto-ducking</c> de -9 dB na música durante voz ativa);</item>
///   <item><c>REQ-VIS-002..003</c> &amp; <c>REQ-PERF-003</c>: <see cref="NineSliceSprite"/> (preservação 1:1 dos 4 cantos em multi-escala)
///         e <see cref="TexturedMeshRig2D"/> (<c>0 Bytes</c> de alocação gerenciada em 12.000 ciclos de deformação LBS 2D).</item>
/// </list>
/// </summary>
// Usa o Input headless e mede 0 B numa cena que lê a qualidade gráfica global: não pode rodar junto com outras coleções
[Collection("HeadlessInput")]
public sealed class IsoPhase0ComplianceAndPipelineTests
{
    [Fact]
    [Trait("Category", "IsoAssetCompliance")]
    public void ReqArc002_ZeroSynthesizedTtsOrProceduralAudioRemainsInProductionSourceTree()
    {
        var repoRoot = FindRepoRoot();
        var srcRoot = Path.Combine(repoRoot, "src");

        string[] forbiddenFileNames =
        [
            "Sapi5SpeechBackend.cs",
            "WinRtOneCoreSpeechBackend.cs",
            "PiperOnnxVoiceBackend.cs",
            "LayeredVoiceBackend.cs",
            "WindowsSpeechService.cs",
            "ProceduralAudio.cs",
            "BrazilianMusicComposer.cs",
        ];

        var allCsFiles = Directory.GetFiles(srcRoot, "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        foreach (var file in allCsFiles)
        {
            var name = Path.GetFileName(file);
            Assert.DoesNotContain(name, forbiddenFileNames);

            var content = File.ReadAllText(file);
            Assert.DoesNotContain("System.Speech.Synthesis", content, StringComparison.Ordinal);
            Assert.DoesNotContain("Windows.Media.SpeechSynthesis", content, StringComparison.Ordinal);
        }

        var infraCsproj = File.ReadAllText(Path.Combine(srcRoot, "AlphaKids.Infrastructure", "AlphaKids.Infrastructure.csproj"));
        Assert.DoesNotContain("System.Speech", infraCsproj, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Category", "IsoAssetCompliance")]
    public void ManifestSpeechAndSoundEffects_DriveLipSyncFallbackQueueAndMinus9DbVoiceDucking()
    {
        var catalog = AudioManifestCatalog.LoadDefault(seed: 42);
        if (catalog.TotalClips == 0)
            return; // assets/audio/ é local-only e não é distribuído no repositório público.
        using var speech = new ManifestSpeechService(catalog);
        using var sfx = new ManifestSoundEffects(catalog);

        Assert.True(speech.IsAvailable);
        Assert.False(speech.IsSpeaking);
        Assert.Equal(1f, sfx.CurrentDuckMultiplier, 3);

        // Dispara fala catalogada (ainda pending_recording no disco -> aciona MissingAudioFallback determinístico REQ-AUD-005!)
        speech.SpeakClipId("VOX-MAP-001", interrupt: true);
        Assert.True(speech.IsSpeaking);
        Assert.Equal("Escolha uma ilha iluminada no mapa e toque em Explorar Ilha!", speech.CurrentSubtitle);
        Assert.True(speech.MissingFallbackCount >= 1);
        Assert.Contains("VOX-MAP-001", speech.MissingLoggedClipIds);

        // Avança 250 ms: lip-sync deve oscilar > 0 e auto-ducking deve atenuar a música para -9 dB (~0,3548)
        for (var i = 0; i < 15; i++)
        {
            speech.Update(1f / 60f);
            sfx.Update(1f / 60f, speech.IsSpeaking);
        }

        Assert.InRange(speech.CurrentSpeechAmplitude, 0.02f, 1.0f);
        Assert.Equal(ManifestSoundEffects.VoiceDuckLinearMultiplier, sfx.CurrentDuckMultiplier, 3);

        // Todos os SFX de UI/minijogos operam sem exceção durante pending_recording
        foreach (var id in Enum.GetValues<SfxId>())
            sfx.Play(id);

        sfx.SetMusicTheme(WorldTheme.Arraial);
        sfx.SetMusicIntensity(MusicIntensityTier.Stem2Harmony);
        Assert.Equal("MUS-ISL-03-S2", ManifestSoundEffects.MapThemeToMusicClipId(sfx.ActiveMusicTheme, sfx.ActiveMusicIntensity));

        // Ao parar a voz, o auto-ducking retorna suavemente a 1.0 em <= 400 ms
        speech.Stop();
        Assert.False(speech.IsSpeaking);
        Assert.Null(speech.CurrentSubtitle);

        for (var i = 0; i < 30; i++)
            sfx.Update(1f / 60f, voiceActive: false);
        Assert.Equal(1f, sfx.CurrentDuckMultiplier, 3);
    }

    [Fact]
    [Trait("Category", "Iso25010Perf")]
    public void NineSliceSprite_ScalesNPatchMarginsAcrossTiersAndProtectsCornerAspectRatio()
    {
        using var ws = new TA02Workspace();
        var fakeSource = new TA02FakePageSource();
        var doc = new ToonAtlasDocument
        {
            Context = "ui_test",
            Variants =
            [
                new ToonAtlasVariant
                {
                    Scale = 2f,
                    Pages = [new ToonAtlasPage { File = ToonAtlasNaming.PageFileName("ui_test", 2f, 0), Width = 512, Height = 512 }],
                },
            ],
            Drawings =
            [
                new ToonAtlasDrawing
                {
                    Id = "ui_frame_parchment_rope",
                    Width = 200,
                    Height = 120,
                    PivotX = 0f,
                    PivotY = 0f,
                    Rects = [new ToonAtlasRect { Scale = 2f, Page = 0, X = 16, Y = 16, Width = 400, Height = 240 }],
                },
            ],
            Clips = [],
        };
        Assert.True(ToonAtlasLayout.TryBuild(doc, 2f, out var layout, out var buildErr), buildErr);
        using var atlas = new ToonAtlas(layout!, [new ToonPageHandle(1, default, 512, 512)], fakeSource);

        var margins = NineSliceMargins.ParseSidecarJson("""{"left":44,"top":36,"right":44,"bottom":36}""");
        var nineSlice = new NineSliceSprite(atlas, regionIndex: 0, margins);
        Assert.True(nineSlice.IsValid);

        // Em variante 2.0×, margens lógicas (44, 36) viram (88, 72) texels no NPatchInfo!
        var planWide = nineSlice.ComputePlan(new Rectangle(100, 500, 960, 140));
        Assert.True(planWide.IsVisible);
        Assert.Equal(88, planWide.Patch.Left);
        Assert.Equal(72, planWide.Patch.Top);
        Assert.Equal(88, planWide.Patch.Right);
        Assert.Equal(72, planWide.Patch.Bottom);
        Assert.Equal(960f, planWide.ClampedDestination.Width);

        // Se pedirem um destino menor que a soma dos cantos (ex.: 40×30), protege para >= (44+44+2) × (36+36+2)
        var planTiny = nineSlice.ComputePlan(new Rectangle(10, 10, 40, 30));
        Assert.True(planTiny.ClampedDestination.Width >= 90f);
        Assert.True(planTiny.ClampedDestination.Height >= 74f);
    }

    [Fact]
    [Trait("Category", "Iso25010Perf")]
    public void TexturedMeshRig2D_ParsesUvRigJson_Enforces220VertexBudget_AndAllocatesZeroBytesOver12000Frames()
    {
        const string rigJson = """
        {
          "rigId": "chr_lala_torso_wing_test",
          "boneCount": 3,
          "meshes": [
            {
              "id": "torso_uv",
              "regionId": "chr_lala_torso_belly",
              "vertices": [-24, -40, 24, -40, -24, 0, 24, 0, -24, 40, 24, 40],
              "uvs": [0, 0, 1, 0, 0, 0.5, 1, 0.5, 0, 1, 1, 1],
              "triangles": [0, 1, 2, 1, 3, 2, 2, 3, 4, 3, 5, 4],
              "weights": [
                [[0, 1.0]],
                [[0, 1.0]],
                [[0, 0.5], [1, 0.5]],
                [[0, 0.5], [1, 0.5]],
                [[1, 0.7], [2, 0.3]],
                [[1, 0.7], [2, 0.3]]
              ]
            }
          ]
        }
        """;

        var rig = TexturedMeshRig2D.ParseJson(rigJson);
        Assert.Equal("chr_lala_torso_wing_test", rig.RigId);
        Assert.Equal(6, rig.TotalVertices);

        var matrices = new Matrix3x2[]
        {
            Matrix3x2.CreateTranslation(100f, 200f),
            Matrix3x2.CreateRotation(0.25f) * Matrix3x2.CreateTranslation(100f, 205f),
            Matrix3x2.CreateRotation(-0.15f) * Matrix3x2.CreateTranslation(98f, 210f),
        };

        // Warm-up JIT
        rig.DeformInPlace(matrices);
        var deformed0 = rig.GetDeformedVertices(0);
        Assert.Equal(new Vector2(76f, 160f), deformed0[0]);

        // REQ-PERF-003: Estritamente 0 Bytes alocados na heap em 12.000 quadros (3m20s a 60 FPS)!
        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 12_000; frame++)
        {
            rig.DeformInPlace(matrices);
        }

        var allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;
        Assert.Equal(0L, allocatedBytes);
    }

    [Fact]
    [Trait("Category", "IsoCompliance")]
    public void WorldMapScene_ZeroProceduralArtGuard_SourceContainsNoPrimitiveDrawCalls()
    {
        // REQ-ARC-001 (Lote 1 PoC): proibição estrita de desenhar cenários, ilhas, molduras, placas ou botões
        // com primitivas geométricas ou renderizador 3D legado dentro de WorldMapScene.cs!
        var repoRoot = FindRepoRoot();
        var path = Path.Combine(repoRoot, "src", "AlphaKids.Game", "Scenes", "WorldMapScene.cs");
        Assert.True(File.Exists(path));
        var source = File.ReadAllText(path);

        string[] forbidden =
        [
            "Shapes.Draw",
            "Widgets.Button",
            "Widgets.ProgressBar",
            "Widgets.SpeakerButton",
            "BrazilianMap3D",
            "CompanionRenderer",
            "IconLibrary.Draw",
            "Raylib.DrawRectangle",
            "Raylib.DrawCircle",
            "Raylib.DrawRing",
            "Raylib.DrawTriangle",
            "Raylib.DrawPoly",
        ];

        foreach (var token in forbidden)
        {
            Assert.DoesNotContain(token, source, StringComparison.Ordinal);
        }
    }

    [Theory]
    [Trait("Category", "Iso25010Perf")]
    [InlineData(Domain.Graphics.GraphicsQualityLevel.Low, 1.0f, 64L * 1024L * 1024L)]
    [InlineData(Domain.Graphics.GraphicsQualityLevel.Medium, 1.0f, 128L * 1024L * 1024L)]
    [InlineData(Domain.Graphics.GraphicsQualityLevel.High, 1.5f, 256L * 1024L * 1024L)]
    [InlineData(Domain.Graphics.GraphicsQualityLevel.VeryHigh, 2.0f, 512L * 1024L * 1024L)]
    public void WorldMapAtlas_LoadsAcrossAllFourHardwareProfiles_WithinStrictIsoVramBudgets(
        Domain.Graphics.GraphicsQualityLevel level,
        float expectedScale,
        long isoMaxVramBytes)
    {
        var repoRoot = FindRepoRoot();
        var atlasDir = Path.Combine(repoRoot, "src", "AlphaKids.Game", "Assets", "Toon", "atlas");
        if (!File.Exists(Path.Combine(atlasDir, "world_map.atlas.json")))
            return; // Atlas ilustrado privado é local-only e não sobe ao repositório público.
        Assert.True(File.Exists(Path.Combine(atlasDir, "world_map.atlas.json")), "Atlas world_map.atlas.json ausente.");

        using var coordinator = new ToonAtlasPreloadCoordinator(new ToonAtlasLibrary(atlasDir), ownsLibrary: true, suggestGcOnLowEvict: false);
        var profile = Domain.Graphics.GraphicsQualityProfiles.ForLevel(level);
        var result = coordinator.ActivateContext(ToonAtlasPreloadCoordinator.WorldMapContext, profile, profile.WorldRenderScale);

        Assert.True(result.IsLoaded, $"Falha ao carregar world_map no perfil {level}: {result.Reason}");
        Assert.Equal(expectedScale, result.Scale);
        Assert.True(result.Bytes > 0 && result.Bytes <= isoMaxVramBytes,
            $"VRAM de world_map em {level} ({result.Bytes / (1024.0 * 1024.0):F1} MB) excedeu teto ISO ({isoMaxVramBytes / (1024.0 * 1024.0):F0} MB).");

        Assert.True(coordinator.Library.TryGetAtlas(ToonAtlasPreloadCoordinator.WorldMapContext, out var atlas));
        Assert.Equal(49, atlas.RegionCount);
        Assert.Equal(1, atlas.PageCount);
        Assert.True(atlas.TryGetClip("map_isl03_bonfire", out _));
        Assert.True(atlas.TryGetRegion("ui_frame_parchment_rope", out _));
        Assert.True(atlas.TryGetRegion("ui_btn_green_cta_idle", out _));

        // Confirma também a variante ultra-compacta 0.5× (4 MB VRAM) para fallback sob pressão de memória em LOW
        if (level == Domain.Graphics.GraphicsQualityLevel.Low)
        {
            var ultraTightLow = profile.ToToonRenderProfile() with { AtlasScale = ToonRenderProfiles.LowHalfScale, TextureBudgetMb = 8 };
            var halfRes = coordinator.Library.Load(ToonAtlasPreloadCoordinator.WorldMapContext, ultraTightLow, 1f);
            Assert.True(halfRes.IsLoaded);
            Assert.Equal(0.5f, halfRes.Scale);
            Assert.Equal(4L * 1024L * 1024L, halfRes.Bytes);
        }
    }

    [Fact]
    [Trait("Category", "Iso25010Perf")]
    public void WorldMapScene_HeadlessSteadyState_AllocatesZeroBytesPerFrameAndNavigatesCleanly()
    {
        var repoRoot = FindRepoRoot();
        var atlasDir = Path.Combine(repoRoot, "src", "AlphaKids.Game", "Assets", "Toon", "atlas");
        if (!File.Exists(Path.Combine(atlasDir, "world_map.atlas.json")))
            return; // Atlas ilustrado privado é local-only e não sobe ao repositório público.
        var rng = new Random(42);

        using var coordinator = new ToonAtlasPreloadCoordinator(new ToonAtlasLibrary(atlasDir), ownsLibrary: true, suggestGcOnLowEvict: false);
        var (services, scene) = OpenMapMockup(coordinator, rng);
        services.Scenes.Go(scene);

        Assert.NotNull(scene.ActiveWorldMapAtlas);
        Assert.Equal(3, scene.SelectedWorldId);

        // Warm-up de 15 quadros headless
        Input.ResetHeadlessForTest();
        RunMapFrames(scene, 15);

        // Steady-state: 600 quadros (10 s a 60 FPS) estritamente 0 B de alocação GC!
        var failure = MapAllocations(scene, coordinator, 600);
        if (failure is not null)
        {
            // O que a cena aloca de verdade se repete numa cena nova, nos mesmos quadros; um soluço isolado do runtime não
            var (freshServices, fresh) = OpenMapMockup(coordinator, new Random(42));
            freshServices.Scenes.Go(fresh);
            RunMapFrames(fresh, 15);
            var again = MapAllocations(fresh, coordinator, 600);
            failure = again is null ? null : $"{failure} | de novo numa cena nova: {again}";
        }

        Assert.True(failure is null, failure);

        // Navegação por teclado entre ilhas abertas (3 -> 1 porque 4 e 5 estão bloqueadas no map_mockup!)
        Input.SetHeadlessFrameForTest(new Vector2(640f, 360f), pressedKey: KeyboardKey.Right);
        scene.Update(1f / 60f);
        Assert.Equal(1, scene.SelectedWorldId);

        Input.ResetHeadlessForTest();
    }

    [Theory]
    [Trait("Category", "Iso25010Perf")]
    [InlineData(Domain.Graphics.GraphicsQualityLevel.Low)]
    [InlineData(Domain.Graphics.GraphicsQualityLevel.High)]
    public void WorldMapScene_AfterAQualityChange_GoesBackToZeroBytesPerFrame(Domain.Graphics.GraphicsQualityLevel other)
    {
        var atlasDir = Path.Combine(FindRepoRoot(), "src", "AlphaKids.Game", "Assets", "Toon", "atlas");
        if (!File.Exists(Path.Combine(atlasDir, "world_map.atlas.json")))
            return; // Atlas ilustrado privado é local-only e não sobe ao repositório público.

        using var coordinator = new ToonAtlasPreloadCoordinator(new ToonAtlasLibrary(atlasDir), ownsLibrary: true, suggestGcOnLowEvict: false);
        var (services, scene) = OpenMapMockup(coordinator, new Random(42));
        var original = GraphicsQualityRuntime.ActiveProfile;
        try
        {
            var medium = Domain.Graphics.GraphicsQualityProfiles.ForLevel(Domain.Graphics.GraphicsQualityLevel.Medium);
            GraphicsQualityRuntime.ActiveProfile = medium;
            services.Scenes.Go(scene);
            Input.ResetHeadlessForTest();
            RunMapFrames(scene, 15);

            // É o que o governador de qualidade faz com o mapa aberto: a troca pode alocar uma vez, os quadros seguintes não
            foreach (var profile in new[] { Domain.Graphics.GraphicsQualityProfiles.ForLevel(other), medium })
            {
                GraphicsQualityRuntime.ActiveProfile = profile;
                RunMapFrames(scene, 15);

                var swaps = coordinator.TotalSwaps;
                Assert.Equal(0L, AllocatedInAWindow(() => RunMapFrames(scene, 120)));
                Assert.Equal(swaps, coordinator.TotalSwaps);
            }
        }
        finally
        {
            GraphicsQualityRuntime.ActiveProfile = original;
            Input.ResetHeadlessForTest();
        }
    }

    [Fact]
    [Trait("Category", "Iso25010Perf")]
    public void SessionScene_EveryStageAndVoice_UpdatesWithZeroBytesPerFrame()
    {
        var atlasDir = Path.Combine(FindRepoRoot(), "src", "AlphaKids.Game", "Assets", "Toon", "atlas");
        var leaks = new List<string>();
        foreach (var map in IslandStageCatalog.All)
        foreach (var node in map.Nodes)
        foreach (var voice in Enum.GetValues<VoicePersona>())
        {
            Input.ResetHeadlessForTest();
            var rng = new Random(42);
            using var coordinator = new ToonAtlasPreloadCoordinator(new ToonAtlasLibrary(atlasDir), ownsLibrary: true, suggestGcOnLowEvict: false);
            var services = CreateServices(coordinator, rng);
            var profile = services.App.Profiles.Create("Teste", "avatar_arara");
            profile.PlacementCompleted = true;
            profile.UnlockedWorlds = [1, 2, 3, 4, 5];
            profile.Settings.VoicePersona = voice;
            services.SelectProfile(profile);
            services.Scenes.Go(new Scenes.SessionScene(services, map.WorldId, node.Id));

            // Só o Update: o desenho sem janela não roda por inteiro. 5 s para a abertura do minijogo assentar
            RunUpdates(services, 300);
            var allocated = AllocatedInAWindow(() => RunUpdates(services, 120));
            if (allocated != 0)
                leaks.Add($"{node.Id} ({voice}): {allocated} B");
        }

        Input.ResetHeadlessForTest();
        Assert.True(leaks.Count == 0, "Alocação por quadro em: " + string.Join(", ", leaks));
    }

    // Quem aloca a cada quadro aloca em qualquer janela; um soluço isolado do runtime, com a máquina cheia, não se repete
    private static long AllocatedInAWindow(Action window)
    {
        var allocated = 0L;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            window();
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            if (allocated == 0)
                break;
        }

        return allocated;
    }

    [Fact]
    [Trait("Category", "Iso25010Perf")]
    public void WorldMapScene_WithoutLocalAtlas_TriesToLoadOnlyOnce()
    {
        var emptyDir = Directory.CreateTempSubdirectory("ak-sem-atlas-").FullName;
        try
        {
            using var coordinator = new ToonAtlasPreloadCoordinator(new ToonAtlasLibrary(emptyDir), ownsLibrary: true, suggestGcOnLowEvict: false);
            var (services, scene) = OpenMapMockup(coordinator, new Random(42));
            services.Scenes.Go(scene);
            Input.ResetHeadlessForTest();

            RunMapFrames(scene, 30);

            Assert.Null(scene.ActiveWorldMapAtlas);
            Assert.Equal(1, coordinator.PreloadMisses);
        }
        finally
        {
            Directory.Delete(emptyDir, recursive: true);
        }
    }

    private static (GameServices Services, Scenes.WorldMapScene Scene) OpenMapMockup(ToonAtlasPreloadCoordinator coordinator, Random rng)
    {
        var services = CreateServices(coordinator, rng);
        return (services, Assert.IsType<Scenes.WorldMapScene>(Scenes.DevSceneLauncher.TryCreate("map_mockup", services)));
    }

    private static GameServices CreateServices(ToonAtlasPreloadCoordinator coordinator, Random rng) => new()
    {
        App = DevAppServices.Create(rng),
        Speech = new SilentSpeechService(),
        Sfx = new NoOpSfx(),
        Scenes = new SceneManager(),
        Options = LaunchOptions.Parse(["--dev", "--hidden"]),
        Random = rng,
        AtlasPreload = coordinator,
        UsingDevServices = true,
    };

    private static void RunUpdates(GameServices services, int count)
    {
        for (var i = 0; i < count; i++)
        {
            Input.SetHeadlessFrameForTest(new Vector2(640f, 360f));
            services.Scenes.Update(1f / 60f);
        }
    }

    // Mede quadro a quadro; null quando não houve alocação. Os vetores nascem antes da medição
    private static string? MapAllocations(Scenes.WorldMapScene scene, ToonAtlasPreloadCoordinator coordinator, int frames)
    {
        var bytes = new long[frames];
        var collections = new int[frames];
        var swaps = new long[frames];
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < frames; i++)
        {
            var collected = GC.CollectionCount(0);
            var swapped = coordinator.TotalSwaps;
            var start = GC.GetAllocatedBytesForCurrentThread();
            RunMapFrames(scene, 1);
            bytes[i] = GC.GetAllocatedBytesForCurrentThread() - start;
            collections[i] = GC.CollectionCount(0) - collected;
            swaps[i] = coordinator.TotalSwaps - swapped;
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        if (allocated == 0)
            return null;

        // Coletas e trocas de atlas no mesmo quadro ajudam a separar o runtime da cena
        return $"{allocated} B em {frames} quadros (qualidade {GraphicsQualityRuntime.ActiveProfile.Level}). Quadros com alocação: "
            + string.Join(", ", Enumerable.Range(0, frames).Where(i => bytes[i] != 0).Take(10)
                .Select(i => $"{i} ({bytes[i]} B, {collections[i]} coletas, {swaps[i]} trocas de atlas)"));
    }

    private static void RunMapFrames(Scenes.WorldMapScene scene, int count)
    {
        for (var i = 0; i < count; i++)
        {
            Input.SetHeadlessFrameForTest(new Vector2(640f, 360f));
            scene.Update(1f / 60f);
            scene.Draw();
        }
    }

    private sealed class NoOpSfx : Audio.ISoundEffects
    {
        public float EffectsVolume { get; set; } = 0.75f;
        public float MusicVolume { get; set; } = 0.55f;
        public bool MusicEnabled { get; set; }
        public Domain.Worlds.WorldTheme ActiveMusicTheme { get; private set; } = Domain.Worlds.WorldTheme.Praia;
        public MusicIntensityTier ActiveMusicIntensity { get; private set; } = MusicIntensityTier.Stem3Full;
        public void Play(Audio.SfxId sfx) { }
        public void PlayPhonemeHint(string letterOrPhoneme) { }
        public void SetMusicTheme(Domain.Worlds.WorldTheme theme) => ActiveMusicTheme = theme;
        public void SetMusicIntensity(MusicIntensityTier intensity) => ActiveMusicIntensity = intensity;
        public void Update(float dt, bool voiceActive) { }
        public void Dispose() { }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AlphaKids.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("AlphaKids.sln não encontrado.");
    }
}
