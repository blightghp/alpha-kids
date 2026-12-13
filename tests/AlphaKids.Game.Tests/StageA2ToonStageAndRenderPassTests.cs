using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Micro-Fase A.2 (T-GDD §2.3 e §3.3): valida as 12 faixas canônicas de Z-Index (0..1100),
/// o isolamento pixel-exato da Zona A contra MSAA/SSAA e Pass 3.5 nos 4 perfis + Modo Conforto,
/// os tetos de FBO extra (0 B no LOW; ≤ 18 MB no MÉDIO), 0 B de GC por quadro no <see cref="ToonStage"/>
/// e o fallback transparente de BC7 para PNG RGBA8.
/// </summary>
public sealed class StageA2ToonStageAndRenderPassTests
{
    [Fact]
    public void TwelveCanonicalZBands_AreContiguousAndStrictlySeparateWorldFromZoneA()
    {
        var bands = ToonZIndex.AllBands;
        Assert.Equal(12, bands.Count);
        Assert.Equal(0, bands[0].MinZ);
        Assert.Equal(1100, bands[^1].MaxZ);

        for (var i = 1; i < bands.Count; i++)
            Assert.Equal(bands[i - 1].MaxZ + 1, bands[i].MinZ);

        for (var z = ToonZIndex.MinAllowed; z <= ToonZIndex.MaxAllowed; z++)
        {
            var band = ToonZIndex.Classify(z);
            var spec = ToonZIndex.ForBand(band);
            Assert.InRange(z, spec.MinZ, spec.MaxZ);

            if (z <= ToonZIndex.WorldMaxZ)
            {
                Assert.True(spec.IsWorldPass);
                Assert.False(spec.IsZoneANativeProtected);
                Assert.True(ToonZIndex.IsWorld(z));
                Assert.False(ToonZIndex.IsZoneANativeProtected(z));
            }
            else
            {
                Assert.False(spec.IsWorldPass);
                Assert.False(spec.AffectedByWorldPostProcess);
                Assert.True(spec.IsZoneANativeProtected);
                Assert.True(ToonZIndex.IsZoneANativeProtected(z));
            }
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => ToonZIndex.Classify(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ToonZIndex.Classify(1101));
    }

    [Fact]
    public void RenderPassGraph_IsolatesZoneAFromWorldFboMsaaSsaaAndPass35AcrossAllFourProfiles()
    {
        var graph = new RenderPassGraph();

        foreach (var level in Enum.GetValues<GraphicsQualityLevel>())
        {
            var normal = GraphicsQualityProfiles.ForLevel(level);
            var comfort = GraphicsQualityProfiles.ApplyComfortMode(normal);

            foreach (var profile in new[] { normal, comfort })
            {
                graph.ConfigureForQualityProfile(profile, bptcSupported: true);
                var plan = graph.ActiveWorldFboPlan;

                // Invariantes invioláveis da Zona A em TODOS os perfis e no Modo Conforto
                Assert.True(graph.ZoneAIsolatedFromWorldMsaaAndSsaa);
                Assert.True(plan.ZoneAIsolatedFromWorldFbo);
                Assert.Equal(1.0f, plan.ZoneAScale, 4);
                Assert.Equal(0, plan.ZoneAMsaaSamples);
                Assert.False(plan.PostProcessAppliedToZoneA);
                Assert.True(plan.EstimatedExtraFboVramBytes <= profile.MaxVramBudgetBytes);

                if (level == GraphicsQualityLevel.Low)
                {
                    Assert.False(plan.UsesOffscreenWorldFbo);
                    Assert.Equal(0L, plan.EstimatedExtraFboVramBytes);
                    Assert.Equal(0, plan.WorldMsaaSamples);
                    Assert.False(plan.PostProcessEnabledOnWorld);
                }
                else if (level == GraphicsQualityLevel.Medium)
                {
                    Assert.True(plan.UsesOffscreenWorldFbo);
                    Assert.InRange(plan.EstimatedExtraFboVramBytes, 1L, WorldFboAllocationPlan.MediumExtraFboBudgetBytes);
                    Assert.Equal(0, plan.WorldMsaaSamples);
                    Assert.False(plan.PostProcessEnabledOnWorld);
                }
                else if (level == GraphicsQualityLevel.High)
                {
                    Assert.True(plan.UsesOffscreenWorldFbo);
                    Assert.Equal(4, plan.WorldMsaaSamples);
                    Assert.Equal(1920, plan.WorldWidth);
                    Assert.Equal(1080, plan.WorldHeight);
                    Assert.Equal(!profile.VisualComfortModeActive, plan.PostProcessEnabledOnWorld);
                }
                else
                {
                    Assert.True(plan.UsesOffscreenWorldFbo);
                    Assert.Equal(8, plan.WorldMsaaSamples);
                    Assert.Equal(2.0f, plan.WorldSupersamplingFactor, 3);
                    Assert.Equal(2560, plan.WorldWidth);
                    Assert.Equal(1440, plan.WorldHeight);
                    Assert.Equal(!profile.VisualComfortModeActive, plan.PostProcessEnabledOnWorld);
                }
            }
        }
    }

    [Fact]
    public void ExecuteToonStagePass_EnforcesStrictWorldFboBarrierBeforeZoneAAndSkipsPostFxOnLowMediumAndComfort()
    {
        var graph = new RenderPassGraph();
        var stage = new ToonStage();
        var events = new List<string>();

        void PopulateStage()
        {
            stage.Clear();
            // Enfileira fora de ordem de propósito para provar ordenação estável por Z-Index
            stage.Enqueue(ToonZIndex.SubtitlesCaptionLayer, () => events.Add("Z1020:Subtitles"));
            stage.Enqueue(ToonZIndex.ZoneACardSurface, () => events.Add("Z820:ZoneA"));
            stage.Enqueue(ToonZIndex.WorldPostFxSlot, () => events.Add("Z760:PostFx"));
            stage.Enqueue(ToonZIndex.LalaRigBody, () => events.Add("Z540:LalaB"));
            stage.Enqueue(ToonZIndex.SkyBackdrop, () => events.Add("Z10:Sky"));
            stage.Enqueue(ToonZIndex.LalaRigBody, () => events.Add("Z540:LalaA_SecondSameZ"));
            stage.Enqueue(ToonZIndex.LighthouseBeamAndFog, () => events.Add("Z710:LighthouseBeam"));
        }

        // 1) Perfil ALTO: FBO de mundo abre, roda mundo + Pass 3.5, FECHA FBO antes de Zona A (Z 820) e Legendas (Z 1020)
        events.Clear();
        PopulateStage();
        var high = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        graph.ExecuteToonStagePass(
            stage,
            high,
            beginWorldFbo: _ => events.Add("BEGIN_WORLD_FBO"),
            endWorldFboAndComposite: _ => events.Add("END_WORLD_FBO"));

        Assert.Equal(
        [
            "BEGIN_WORLD_FBO",
            "Z10:Sky",
            "Z540:LalaB",
            "Z540:LalaA_SecondSameZ",
            "Z710:LighthouseBeam",
            "Z760:PostFx",
            "END_WORLD_FBO",
            "Z820:ZoneA",
            "Z1020:Subtitles",
        ], events);
        Assert.True(graph.LastToonStageUsedWorldFbo);
        Assert.True(graph.LastToonStageExecutedPostProcess);

        // 2) Perfil ALTO + Modo Conforto: Pass 3.5 é suprimido, Zona A segue isolada após END_WORLD_FBO
        events.Clear();
        PopulateStage();
        graph.ExecuteToonStagePass(
            stage,
            GraphicsQualityProfiles.ApplyComfortMode(high),
            beginWorldFbo: _ => events.Add("BEGIN_WORLD_FBO"),
            endWorldFboAndComposite: _ => events.Add("END_WORLD_FBO"));

        Assert.DoesNotContain("Z760:PostFx", events);
        Assert.False(graph.LastToonStageExecutedPostProcess);
        Assert.True(events.IndexOf("END_WORLD_FBO") < events.IndexOf("Z820:ZoneA"));

        // 3) Perfil LOW: ZERO FBO extra de mundo e ZERO Pass 3.5
        events.Clear();
        PopulateStage();
        graph.ExecuteToonStagePass(
            stage,
            GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Low),
            beginWorldFbo: _ => events.Add("BEGIN_WORLD_FBO"),
            endWorldFboAndComposite: _ => events.Add("END_WORLD_FBO"));

        Assert.DoesNotContain("BEGIN_WORLD_FBO", events);
        Assert.DoesNotContain("END_WORLD_FBO", events);
        Assert.DoesNotContain("Z760:PostFx", events);
        Assert.False(graph.LastToonStageUsedWorldFbo);
        Assert.False(graph.LastToonStageExecutedPostProcess);
        Assert.Equal(["Z10:Sky", "Z540:LalaB", "Z540:LalaA_SecondSameZ", "Z710:LighthouseBeam", "Z820:ZoneA", "Z1020:Subtitles"], events);
    }

    [Fact]
    public void ToonStageAndRenderPassGraph_Execute5000FramesWithZeroManagedAllocations()
    {
        var graph = new RenderPassGraph();
        var stage = new ToonStage();
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        graph.ConfigureForQualityProfile(profile, bptcSupported: true);

        var counter = 0;
        Action drawWorld = () => counter++;
        Action drawZoneA = () => counter += 2;

        // Warm-up JIT
        for (var i = 0; i < 16; i++)
        {
            stage.Clear();
            stage.Enqueue(ToonZIndex.ZoneACardSurface, drawZoneA);
            stage.Enqueue(ToonZIndex.SkyBackdrop, drawWorld);
            stage.Enqueue(ToonZIndex.LalaRigBody, drawWorld);
            graph.ExecuteToonStagePass(stage);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 5_000; i++)
        {
            stage.Clear();
            stage.Enqueue(ToonZIndex.SubtitlesCaptionLayer, drawZoneA);
            stage.Enqueue(ToonZIndex.ZoneACardSurface, drawZoneA);
            stage.Enqueue(ToonZIndex.LighthouseBeamAndFog, drawWorld);
            stage.Enqueue(ToonZIndex.LalaRigBody, drawWorld);
            stage.Enqueue(ToonZIndex.SkyBackdrop, drawWorld);
            graph.ExecuteToonStagePass(stage);
        }
        var after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
        Assert.True(counter > 0);
    }

    [Fact]
    public void GpuCompressionSupport_DetectsBptcAndFallsBackTransparentlyToLosslessPng()
    {
        Assert.True(GpuCompressionSupport.SupportsBptc("4.6.0 NVIDIA 560.94", null));
        Assert.True(GpuCompressionSupport.SupportsBptc("4.2.0 Core Profile", null));
        Assert.True(GpuCompressionSupport.SupportsBptc("3.3.0 Mesa", "GL_ARB_framebuffer_object GL_ARB_texture_compression_bptc"));
        Assert.False(GpuCompressionSupport.SupportsBptc("3.3.0 Legacy", "GL_ARB_framebuffer_object"));
        Assert.False(GpuCompressionSupport.SupportsBptc("", ""));

        var low = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Low);
        var medium = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Medium);
        var high = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);

        Assert.False(GpuCompressionSupport.ShouldPreferBc7ForProfile(low, bptcSupported: true));
        Assert.True(GpuCompressionSupport.ShouldPreferBc7ForProfile(medium, bptcSupported: true));
        Assert.False(GpuCompressionSupport.ShouldPreferBc7ForProfile(high, bptcSupported: false));

        // Verifica resolução de arquivo sidecar vs fallback PNG no disco
        var tempDir = Path.Combine(Path.GetTempPath(), $"alphakids_bc7_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempDir);
            var png = Path.Combine(tempDir, "ctx@2x_0.png");
            var bc7 = Path.Combine(tempDir, "ctx@2x_0.bc7.dds");
            File.WriteAllBytes(png, [1]);
            File.WriteAllBytes(bc7, [2]);

            var page = new ToonAtlasPage { File = "ctx@2x_0.png", Width = 64, Height = 64, Bc7File = "ctx@2x_0.bc7.dds" };

            var withBc7 = RaylibPageSource.ResolvePreferredPageFile(page, tempDir, preferBc7: true, bptcSupported: true);
            Assert.True(withBc7.IsBc7);
            Assert.Equal(bc7, withBc7.Path);

            var noBptc = RaylibPageSource.ResolvePreferredPageFile(page, tempDir, preferBc7: true, bptcSupported: false);
            Assert.False(noBptc.IsBc7);
            Assert.Equal(png, noBptc.Path);

            var lowFallback = RaylibPageSource.ResolvePreferredPageFile(page, tempDir, preferBc7: false, bptcSupported: true);
            Assert.False(lowFallback.IsBc7);
            Assert.Equal(png, lowFallback.Path);

            File.Delete(bc7);
            var missingSidecar = RaylibPageSource.ResolvePreferredPageFile(page, tempDir, preferBc7: true, bptcSupported: true);
            Assert.False(missingSidecar.IsBc7);
            Assert.Equal(png, missingSidecar.Path);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }
}
