using System.Buffers.Binary;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Core;
using AlphaKids.Game.Debug;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Micro-Fase A.3 (T-GDD §3.2): valida o <see cref="ToonAtlasPreloadCoordinator"/> nos 4 perfis
/// (20 trocas consecutivas com 0 B de vazamento de textura, troca &lt; 1 quadro com 0 leitura de disco no
/// MUITO ALTO via RAM staging, residência ≤ 96 MB no LOW) e a telemetria auditável no
/// <see cref="PerfOverlayRenderer"/> e <c>--bench-json</c>.
/// </summary>
[Collection("HeadlessInput")]
public sealed class StageA3PreloadRingAndTelemetryTests : IDisposable
{
    public void Dispose() => Input.ResetHeadlessForTest();

    [Fact]
    public async Task PreloadCoordinator_20RapidContextSwaps_ZeroTextureLeakAndTierResidencyAcrossAll4Profiles()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"alphakids_a3_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempDir);
            string[] coreNames = [ToonAtlasPreloadCoordinator.GlobalUiContext, ToonAtlasPreloadCoordinator.CastContext, ToonAtlasPreloadCoordinator.WorldMapContext];
            string[] islandNames = ["ilha1", "ilha2", "ilha3", "ilha4", "ilha5", "ilha6"];

            // Gera 9 contextos sintéticos válidos (páginas 256×256 em 1×/1.5×/2×/3× = 256 KB cada em 1× até 2,25 MB em 3×).
            foreach (var ctx in coreNames.Concat(islandNames))
                WriteSyntheticAtlas(tempDir, ctx, width: 256, height: 256);

            // 1) Perfil LOW: residência única estrita (≤ 1 contexto, ≤ 96 MB VRAM, 0 B staging, 0 vazamento após 20 trocas)
            {
                var source = new TrackingMemoryPageSource();
                using var lib = new ToonAtlasLibrary(tempDir, source);
                using var coord = new ToonAtlasPreloadCoordinator(lib, ownsLibrary: false, suggestGcOnLowEvict: false);
                var low = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Low);

                // Preload em LOW deve ser no-op seguro (0 B de RAM staging).
                Assert.False(await coord.PreloadAdjacentAsync("ilha2", low));
                Assert.Equal(0L, coord.StagingRamBytes);

                for (var swap = 0; swap < 20; swap++)
                {
                    var ctx = islandNames[swap % islandNames.Length];
                    var res = coord.ActivateContext(ctx, low);
                    Assert.True(res.IsLoaded, res.Reason);
                    Assert.Equal(1, lib.LoadedContextCount);
                    Assert.True(lib.ResidentBytes <= low.MaxVramBudgetBytes);
                    Assert.Equal(0L, coord.StagingRamBytes);
                }

                lib.UnloadAll();
                Assert.Equal(0, source.LiveHandles);
                Assert.Equal(source.TotalLoads, source.TotalUnloads);
                Assert.Equal(0L, lib.ResidentBytes);
            }

            // 2) Perfil MÉDIO: fixa global_ui + cast + 1 ilha ativa por vez
            {
                var source = new TrackingMemoryPageSource();
                using var lib = new ToonAtlasLibrary(tempDir, source);
                using var coord = new ToonAtlasPreloadCoordinator(lib, ownsLibrary: false, suggestGcOnLowEvict: false);
                var medium = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Medium);

                Assert.True(coord.ActivateContext(ToonAtlasPreloadCoordinator.GlobalUiContext, medium).IsLoaded);
                Assert.True(coord.ActivateContext(ToonAtlasPreloadCoordinator.CastContext, medium).IsLoaded);

                for (var swap = 0; swap < 20; swap++)
                {
                    var ctx = islandNames[swap % islandNames.Length];
                    Assert.True(coord.ActivateContext(ctx, medium).IsLoaded);
                    Assert.Equal(3, lib.LoadedContextCount); // global_ui + cast + ilha ativa
                    Assert.True(lib.TryGetAtlas(ToonAtlasPreloadCoordinator.GlobalUiContext, out _));
                    Assert.True(lib.TryGetAtlas(ToonAtlasPreloadCoordinator.CastContext, out _));
                    Assert.True(lib.ResidentBytes <= medium.MaxVramBudgetBytes);
                }

                lib.UnloadAll();
                Assert.Equal(0, source.LiveHandles);
                Assert.Equal(source.TotalLoads, source.TotalUnloads);
            }

            // 3) Perfil ALTO: fixa global_ui + cast + world_map + 1 ilha ativa
            {
                var source = new TrackingMemoryPageSource();
                using var lib = new ToonAtlasLibrary(tempDir, source);
                using var coord = new ToonAtlasPreloadCoordinator(lib, ownsLibrary: false, suggestGcOnLowEvict: false);
                var high = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);

                foreach (var c in coreNames)
                    Assert.True(coord.ActivateContext(c, high).IsLoaded);

                for (var swap = 0; swap < 20; swap++)
                {
                    var ctx = islandNames[swap % islandNames.Length];
                    Assert.True(coord.ActivateContext(ctx, high).IsLoaded);
                    Assert.Equal(4, lib.LoadedContextCount); // global_ui + cast + world_map + ilha ativa
                    Assert.True(lib.ResidentBytes <= high.MaxVramBudgetBytes);
                }

                lib.UnloadAll();
                Assert.Equal(0, source.LiveHandles);
                Assert.Equal(source.TotalLoads, source.TotalUnloads);
            }

            // 4) Perfil MUITO ALTO: Zero-Loading Preload Ring em RAM (0 leitura de disco na troca, < 1 quadro = 16,67 ms, 0 vazamento)
            {
                var source = new TrackingMemoryPageSource();
                using var lib = new ToonAtlasLibrary(tempDir, source);
                using var coord = new ToonAtlasPreloadCoordinator(lib, ownsLibrary: false, suggestGcOnLowEvict: false);
                var veryHigh = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.VeryHigh);

                foreach (var c in coreNames)
                    Assert.True(coord.ActivateContext(c, veryHigh).IsLoaded);

                // Pré-carrega todas as 6 ilhas em RAM assincronamente (fora da thread principal).
                foreach (var island in islandNames)
                    Assert.True(await coord.PreloadAdjacentAsync(island, veryHigh));

                Assert.Equal(6, coord.StagedContextCount);
                Assert.InRange(coord.StagingRamBytes, 1L, ToonAtlasPreloadCoordinator.MaxStagingRamBytes);

                var diskLoadsBeforeSwaps = source.DiskLoads;

                // Executa 20 trocas rápidas consecutivas: ZERO leitura de disco, tempo < 1 quadro (16,67 ms) e VRAM dentro do anel!
                for (var swap = 0; swap < 20; swap++)
                {
                    var ctx = islandNames[swap % islandNames.Length];
                    var res = coord.ActivateContext(ctx, veryHigh);
                    Assert.True(res.IsLoaded, res.Reason);
                    Assert.True(coord.LastContextSwapMs < 16.67, $"Troca {swap} excedeu 1 quadro: {coord.LastContextSwapMs:F2} ms");
                    Assert.True(lib.LoadedContextCount <= 3 + ToonAtlasPreloadCoordinator.VeryHighSceneRingCapacity);
                    Assert.True(lib.ResidentBytes <= veryHigh.MaxVramBudgetBytes);
                }

                Assert.Equal(diskLoadsBeforeSwaps, source.DiskLoads); // ZERO leitura de disco durante as 20 trocas!
                Assert.True(source.MemoryLoads >= 18);
                Assert.Equal(20, coord.PreloadHits);

                // Rebaixar para LOW limpa imediatamente o staging em RAM (0 B) e volta a residência única estrita.
                var low = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Low);
                Assert.True(coord.ActivateContext("ilha1", low).IsLoaded);
                Assert.Equal(0, coord.StagedContextCount);
                Assert.Equal(0L, coord.StagingRamBytes);
                Assert.Equal(1, lib.LoadedContextCount);

                lib.UnloadAll();
                Assert.Equal(0, source.LiveHandles);
                Assert.Equal(source.TotalLoads, source.TotalUnloads);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task PreloadCoordinator_RealShippedToonLabAtlas_ActivatesUnderOneFrameFromRamStaging()
    {
        var atlasDir = ToonAtlasLibrary.DefaultDirectory;
        Assert.True(File.Exists(Path.Combine(atlasDir, "toon_lab.atlas.json")));

        using var lib = new ToonAtlasLibrary(atlasDir);
        using var coord = new ToonAtlasPreloadCoordinator(lib, ownsLibrary: false, suggestGcOnLowEvict: false);
        var veryHigh = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.VeryHigh);

        Assert.True(await coord.PreloadAdjacentAsync("toon_lab", veryHigh));
        Assert.True(coord.IsStagedInRam("toon_lab"));

        var res = coord.ActivateContext("toon_lab", veryHigh);
        Assert.True(res.IsLoaded, res.Reason);
        Assert.Equal(1, coord.PreloadHits);
        Assert.True(coord.LastContextSwapMs < 16.67, $"Ativação em RAM levou {coord.LastContextSwapMs:F2} ms.");
        Assert.Equal("ilha2", ToonAtlasPreloadCoordinator.RecommendAdjacentIslandContext(1, [1, 2]));
        Assert.Equal("ilha5", ToonAtlasPreloadCoordinator.RecommendAdjacentIslandContext(6, [1, 2, 3, 4, 5, 6]));
    }

    [Fact]
    public void PerfOverlayAndBenchmarkAuditRunner_ExposeAllFourProfilesTelemetryAndValidJsonReport()
    {
        // 1) Snapshot do PerfOverlayRenderer integrado ao GameServices
        var hw = new HardwareCapabilities(16.0, 8, "NVIDIA GeForce RTX 4060");
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 303, hardware: hw);
        services.ApplySettings(new ProfileSettings { VisualComfortMode = true });
        services.QualityManager.RecordFrame(10.5f, 1f / 60f);

        var snap = PerfOverlayRenderer.CaptureSnapshot(services);
        Assert.Equal(GraphicsQualityLevel.VeryHigh, snap.ProfileLevel);
        Assert.Equal("Muito Alto", snap.ProfileNamePtBr);
        Assert.True(snap.VisualComfortMode);
        Assert.Equal(1536, snap.MaxRamBudgetMb);
        Assert.Equal(768, snap.MaxVramBudgetMb);
        Assert.Equal(208, snap.LalaMeshVertices);
        Assert.Equal(8, snap.XpbdSubSteps);
        Assert.True(snap.ZoneAIsolated);
        Assert.True(snap.P99Ms >= snap.P95Ms);

        var auditLine = PerfOverlayRenderer.FormatProfileAuditLine(snap);
        Assert.Contains("Muito Alto+CONF", auditLine, StringComparison.Ordinal);
        Assert.Contains("Mesh 208v", auditLine, StringComparison.Ordinal);
        Assert.Contains("XPBD:8s", auditLine, StringComparison.Ordinal);

        // 2) Relatório JSON completo --bench-json cobrindo os 4 perfis estritos
        var report = BenchmarkAuditRunner.RunBudgetAudit(hw);
        var json = report.ToJson();
        var roundTrip = BenchmarkAuditReport.Parse(json);

        Assert.Equal(BenchmarkAuditReport.CurrentSchemaVersion, roundTrip.SchemaVersion);
        Assert.Equal(4, roundTrip.Profiles.Count);
        Assert.True(roundTrip.AllProfilesCompliant);
        Assert.Equal([0, 40, 112, 208], roundTrip.Profiles.Select(p => p.LalaMeshVertices).ToArray());
        Assert.Equal([0, 4, 6, 8], roundTrip.Profiles.Select(p => p.XpbdSubSteps).ToArray());
        Assert.Equal(0.0, roundTrip.Profiles[0].PlannedWorldFboVramMb);
        Assert.True(roundTrip.Profiles[0].UseBakedCrestFallback);
        Assert.All(roundTrip.Profiles, p =>
        {
            Assert.True(p.ZoneAIsolated);
            Assert.True(p.IsFullyBudgetCompliant);
            Assert.True(p.TotalVramMb <= p.MaxVramBudgetMb);
        });

        // 3) Validação de segurança CLI para --bench-json e alias --quality veryhigh
        var optsOk = LaunchOptions.Parse(["--bench-json", "bench_out.json", "--quality", "veryhigh"]);
        Assert.True(optsOk.BenchJson);
        Assert.NotNull(optsOk.BenchJsonOutputPath);
        Assert.Equal(GraphicsQualityTier.Ultra, optsOk.QualityOverride);

        var optsUnc = LaunchOptions.Parse(["--bench-json", @"\\attacker\share\leak.json"]);
        Assert.True(optsUnc.BenchJson);
        Assert.Null(optsUnc.BenchJsonOutputPath);
    }

    // ───────────────────────────── Auxiliares de teste ─────────────────────────────

    internal static void WriteSyntheticAtlas(string directory, string context, int width, int height)
    {
        float[] scales = [1f, 1.5f, 2f, 3f];
        var variants = new List<ToonAtlasVariant>(scales.Length);
        var rects = new List<ToonAtlasRect>(scales.Length);

        foreach (var scale in scales)
        {
            var pw = ToonAtlasScalePolicy.ScaledSize(width, scale);
            var ph = ToonAtlasScalePolicy.ScaledSize(height, scale);
            var fileName = ToonAtlasNaming.PageFileName(context, scale, 0);
            File.WriteAllBytes(Path.Combine(directory, fileName), BuildMinimalPngHeader(pw, ph));

            variants.Add(new ToonAtlasVariant
            {
                Scale = scale,
                Pages = [new ToonAtlasPage { File = fileName, Width = pw, Height = ph }],
            });

            var dw = ToonAtlasScalePolicy.ScaledSize(32, scale);
            var dh = ToonAtlasScalePolicy.ScaledSize(32, scale);
            rects.Add(new ToonAtlasRect { Scale = scale, Page = 0, X = 4, Y = 4, Width = dw, Height = dh });
        }

        var doc = new ToonAtlasDocument
        {
            Context = context,
            Variants = variants,
            Drawings =
            [
                new ToonAtlasDrawing
                {
                    Id = "sample_00",
                    Width = 32,
                    Height = 32,
                    PivotX = 16,
                    PivotY = 16,
                    Rects = rects,
                },
            ],
            Clips = [],
        };

        File.WriteAllText(Path.Combine(directory, ToonAtlasNaming.AtlasFileName(context)), doc.ToJson());
    }

    private static byte[] BuildMinimalPngHeader(int width, int height)
    {
        var bytes = new byte[24];
        byte[] sig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        sig.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8, 4), 13);
        bytes[12] = (byte)'I';
        bytes[13] = (byte)'H';
        bytes[14] = (byte)'D';
        bytes[15] = (byte)'R';
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20, 4), height);
        return bytes;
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
