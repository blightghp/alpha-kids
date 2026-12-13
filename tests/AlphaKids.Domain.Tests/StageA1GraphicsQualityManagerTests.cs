using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon;

namespace AlphaKids.Domain.Tests;

/// <summary>
/// Micro-Fase A.1 (T-GDD §3): matriz de detecção automática no boot nos 4 perfis estritos
/// (LOW / MÉDIO / ALTO / MUITO ALTO), tetos rígidos de RAM/VRAM/meshes/XPBD, ortogonalidade
/// do Modo Conforto, inviolabilidade da Zona A de leitura/dislexia, histerese anti-oscilação,
/// adiamento seguro durante narração/leitura ativa e 0 B de alocação no caminho quente.
/// </summary>
public sealed class StageA1GraphicsQualityManagerTests
{
    [Theory]
    // Perfil 1 — LOW (< 8 GB RAM ou vídeo integrado básico / legado / software ou <= 2 núcleos)
    [InlineData(4.0, 4, "Intel(R) HD Graphics 4000", GraphicsQualityLevel.Low)]
    [InlineData(6.0, 4, "Intel(R) UHD Graphics 620", GraphicsQualityLevel.Low)]
    [InlineData(7.1, 8, "NVIDIA GeForce GTX 1650", GraphicsQualityLevel.Low)]
    [InlineData(8.0, 2, "Intel(R) UHD Graphics 620", GraphicsQualityLevel.Low)]
    [InlineData(8.0, 4, "Microsoft Basic Render Driver", GraphicsQualityLevel.Low)]
    [InlineData(8.0, 4, "llvmpipe (LLVM 15.0)", GraphicsQualityLevel.Low)]
    [InlineData(8.0, 4, "AMD Radeon(TM) Vega 3 Graphics", GraphicsQualityLevel.Low)]
    [InlineData(8.0, 4, "Intel(R) HD Graphics 610", GraphicsQualityLevel.Low)]
    // Perfil 2 — MÉDIO (8 GB+ RAM, sem GPU dedicada / Vídeo Integrado Moderno)
    [InlineData(8.0, 4, "Intel(R) UHD Graphics 620", GraphicsQualityLevel.Medium)]
    [InlineData(8.0, 4, "Intel(R) UHD Graphics 630", GraphicsQualityLevel.Medium)]
    [InlineData(8.0, 8, "AMD Radeon(TM) Graphics", GraphicsQualityLevel.Medium)]
    [InlineData(16.0, 8, "Intel(R) Iris(R) Xe Graphics", GraphicsQualityLevel.Medium)]
    [InlineData(16.0, 8, "AMD Radeon 780M Graphics", GraphicsQualityLevel.Medium)]
    [InlineData(8.0, 4, "", GraphicsQualityLevel.Medium)]
    // Perfil 3 — ALTO (>= 8 GB RAM + GPU Dedicada)
    [InlineData(8.0, 4, "NVIDIA GeForce GTX 1650", GraphicsQualityLevel.High)]
    [InlineData(8.0, 6, "NVIDIA GeForce RTX 3050 Laptop GPU", GraphicsQualityLevel.High)]
    [InlineData(8.0, 8, "NVIDIA GeForce RTX 4060", GraphicsQualityLevel.High)]
    [InlineData(8.0, 6, "AMD Radeon RX 580", GraphicsQualityLevel.High)]
    [InlineData(16.0, 8, "NVIDIA GeForce GTX 1650", GraphicsQualityLevel.High)]
    [InlineData(16.0, 4, "NVIDIA GeForce RTX 4060", GraphicsQualityLevel.High)]
    [InlineData(16.0, 8, "Intel(R) Arc(TM) A380 Graphics", GraphicsQualityLevel.High)]
    // Perfil 4 — MUITO ALTO (>= 16 GB RAM + GPU Dedicada Performance + >= 6 núcleos)
    [InlineData(16.0, 6, "NVIDIA GeForce RTX 3060/PCIe/SSE2", GraphicsQualityLevel.VeryHigh)]
    [InlineData(16.0, 8, "NVIDIA GeForce RTX 4060", GraphicsQualityLevel.VeryHigh)]
    [InlineData(32.0, 12, "NVIDIA GeForce RTX 4070", GraphicsQualityLevel.VeryHigh)]
    [InlineData(16.0, 8, "AMD Radeon RX 6700 XT", GraphicsQualityLevel.VeryHigh)]
    [InlineData(16.0, 8, "AMD Radeon RX 7800 XT", GraphicsQualityLevel.VeryHigh)]
    [InlineData(16.0, 6, "Intel(R) Arc(TM) B580 Graphics", GraphicsQualityLevel.VeryHigh)]
    public void ResolveBootQualityProfile_ClassifiesHardwareMatrixStrictly(
        double ramGb,
        int logicalCores,
        string gpuRenderer,
        GraphicsQualityLevel expected)
    {
        var caps = new HardwareCapabilities(ramGb, logicalCores, gpuRenderer);
        Assert.Equal(expected, GraphicsQualityProfiles.ResolveBootQualityProfile(caps));
    }

    [Fact]
    public void StrictFourProfiles_MatchTgddBudgetsAndGrowMonotonically()
    {
        var all = GraphicsQualityProfiles.All;
        Assert.Equal(4, all.Count);

        var low = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Low);
        var medium = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Medium);
        var high = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var veryHigh = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.VeryHigh);

        // Metas de quadros e tetos rígidos de RAM / VRAM / Draw Calls
        Assert.All(all, p => Assert.Equal(60, p.TargetFps));
        Assert.Equal([320, 512, 850, 1536], all.Select(p => p.MaxRamBudgetMb).ToArray());
        Assert.Equal([96, 192, 384, 768], all.Select(p => p.MaxVramBudgetMb).ToArray());
        Assert.Equal([120, 250, 500, 900], all.Select(p => p.MaxDrawCallsPerFrame).ToArray());
        Assert.Equal([48, 200, 600, 1200], all.Select(p => p.MaxParticles).ToArray());

        // Escala de atlas e resolução de texturas (50% / 75% / 100% / Master 3x)
        Assert.Equal(0.50f, low.TextureResolutionRatio, 3);
        Assert.Equal(0.75f, medium.TextureResolutionRatio, 3);
        Assert.Equal(1.00f, high.TextureResolutionRatio, 3);
        Assert.Equal(1.00f, veryHigh.TextureResolutionRatio, 3);
        Assert.Equal([1.0f, 1.5f, 2.0f, 3.0f], all.Select(p => p.ToonAtlasScale).ToArray());

        // MSAA / Supersampling de mundo
        Assert.Equal(0, low.WorldMsaaSamples);
        Assert.Equal(0, medium.WorldMsaaSamples);
        Assert.Equal(4, high.WorldMsaaSamples);
        Assert.Equal(8, veryHigh.WorldMsaaSamples);
        Assert.Equal(2.0f, veryHigh.SupersamplingFactor, 3);
        Assert.Equal(2560, veryHigh.InternalWorldWidth);
        Assert.Equal(1440, veryHigh.InternalWorldHeight);

        // Densidade de meshes 2D da Lalá e física XPBD com fallback pré-assado no LOW
        Assert.False(low.DeformableMesh2DEnabled);
        Assert.Equal(0, low.LalaMeshVertexCount);
        Assert.False(low.XpbdPhysicsEnabled);
        Assert.Equal(0, low.XpbdSubSteps);
        Assert.True(low.UseBakedCrestFallback);
        Assert.Equal(LighthouseBeamMode.SimpleAdditiveSprite, low.LighthouseBeam);
        Assert.Equal(WorldMapFogMode.PrebakedCrossFade, low.WorldMapFog);
        Assert.False(low.PostProcessingEnabled);

        Assert.True(medium.DeformableMesh2DEnabled);
        Assert.Equal(40, medium.LalaMeshVertexCount);
        Assert.Equal(56, medium.LalaMeshTriangleCount);
        Assert.True(medium.XpbdPhysicsEnabled);
        Assert.Equal(4, medium.XpbdSubSteps);
        Assert.False(medium.UseBakedCrestFallback);
        Assert.Equal(ParallaxRenderMode.FourLayerLightVertexShader, medium.ParallaxMode);

        Assert.Equal(112, high.LalaMeshVertexCount);
        Assert.Equal(168, high.LalaMeshTriangleCount);
        Assert.Equal(6, high.XpbdSubSteps);
        Assert.Equal(LighthouseBeamMode.VolumetricPixelShader, high.LighthouseBeam);
        Assert.Equal(WorldMapFogMode.DynamicFbmShader, high.WorldMapFog);
        Assert.True(high.PostProcessingEnabled);

        Assert.Equal(208, veryHigh.LalaMeshVertexCount);
        Assert.Equal(320, veryHigh.LalaMeshTriangleCount);
        Assert.Equal(8, veryHigh.XpbdSubSteps);
        Assert.Equal(LighthouseBeamMode.VolumetricShaderWithBloom, veryHigh.LighthouseBeam);
        Assert.Equal(WorldMapFogMode.MultiOctaveFbmWithGoldTrail, veryHigh.WorldMapFog);
        Assert.True(veryHigh.RefinedLightBloomEnabled);
        Assert.Equal(MemoryPreloadStrategy.SmartRamPreloadRing, veryHigh.PreloadStrategy);

        // Estética de 4 camadas preservada em todos os perfis
        Assert.All(all, p => Assert.Equal(4, p.ParallaxLayerCount));
    }

    [Fact]
    public void ZoneAInvariants_AreNeverDegradedAcrossAllProfilesStepsAndComfortMode()
    {
        foreach (var level in Enum.GetValues<GraphicsQualityLevel>())
        {
            var preset = GraphicsQualityProfiles.ForLevel(level);
            GraphicsQualityProfile[] variants = [preset, GraphicsQualityProfiles.ApplyComfortMode(preset)];

            foreach (var variant in variants)
            {
                for (var step = 0; step <= GraphicsQualityProfiles.MaxDynamicDegradeStep; step++)
                {
                    var p = GraphicsQualityProfiles.ApplyDynamicDegradeStep(variant, step);
                    Assert.Equal(1.0f, p.ZoneARenderScale, 4);
                    Assert.True(p.ZoneAExcludedFromPostProcess);
                    Assert.True(p.ZoneAExcludedFromMsaaAndSsaa);
                    Assert.Equal(0xFBF5E6u, p.ZoneACreamHex);
                    Assert.Equal(0x2B2B2Bu, p.ZoneATextHex);
                    // O governador nunca altera escala de atlas nem resolução de textura no meio da sessão
                    Assert.Equal(preset.ToonAtlasScale, p.ToonAtlasScale, 4);
                    Assert.Equal(preset.TextureResolutionRatio, p.TextureResolutionRatio, 4);
                }
            }
        }
    }

    [Fact]
    public void ComfortMode_IsStrictlyOrthogonalAndPreservesTextureResolutionAndMeshDetail()
    {
        foreach (var level in Enum.GetValues<GraphicsQualityLevel>())
        {
            var normal = GraphicsQualityProfiles.ForLevel(level);
            var comfort = GraphicsQualityProfiles.ApplyComfortMode(normal);

            Assert.True(comfort.VisualComfortModeActive);
            Assert.False(comfort.ScreenShakeEnabled);
            Assert.False(comfort.InkBoilEnabled);
            Assert.False(comfort.PostProcessingEnabled);
            Assert.False(comfort.RefinedLightBloomEnabled);
            Assert.Equal(GraphicsQualityProfiles.ComfortMotionAmplitude, comfort.MotionAmplitude, 4);

            // Nitidez, atlas, MSAA e malhas 2D permanecem 100% intactos
            Assert.Equal(normal.TextureResolutionRatio, comfort.TextureResolutionRatio, 4);
            Assert.Equal(normal.ToonAtlasScale, comfort.ToonAtlasScale, 4);
            Assert.Equal(normal.InternalWorldWidth, comfort.InternalWorldWidth);
            Assert.Equal(normal.InternalWorldHeight, comfort.InternalWorldHeight);
            Assert.Equal(normal.WorldMsaaSamples, comfort.WorldMsaaSamples);
            Assert.Equal(normal.LalaMeshVertexCount, comfort.LalaMeshVertexCount);
            Assert.Equal(normal.MaxVramBudgetMb, comfort.MaxVramBudgetMb);
        }
    }

    [Fact]
    public void Manager_HysteresisDegradesAfter2sOver18msAndRecoversAfter10sUnder12_5msWithoutOscillating()
    {
        var caps = new HardwareCapabilities(16.0, 8, "NVIDIA GeForce RTX 4060");
        var manager = new GraphicsQualityManager(caps);
        Assert.Equal(GraphicsQualityLevel.VeryHigh, manager.ResolvedLevel);
        Assert.Equal(0, manager.ActiveDegradeStep);

        var notifications = 0;
        manager.OnActiveProfileChanged = _ => notifications++;

        const float dt = 1f / 60f;

        // 1) Aquece o buffer com 30 quadros saudáveis (10 ms)
        for (var i = 0; i < 30; i++)
            manager.RecordFrame(10.0f, dt);
        Assert.Equal(0, manager.ActiveDegradeStep);

        // 2) Faixa neutra (15 ms): jamais degrada mesmo após 5 segundos
        for (var i = 0; i < 300; i++)
            manager.RecordFrame(15.0f, dt);
        Assert.Equal(0, manager.ActiveDegradeStep);

        // 3) 7 quadros de 21 ms elevam o P95 (índice 113/120) acima de 18 ms; mais 110 quadros (~1,85 s < 2,0 s) ainda não degradam
        for (var i = 0; i < 7; i++)
            manager.RecordFrame(21.0f, dt);
        Assert.True(manager.CurrentP95Ms > GraphicsQualityManager.DegradeP95ThresholdMs);

        for (var i = 0; i < 110; i++)
            manager.RecordFrame(21.0f, dt);
        Assert.Equal(0, manager.ActiveDegradeStep);

        // 4) Completa >= 2,0 s sustentados acima de 18 ms: desce exatamente 1 degrau
        for (var i = 0; i < 15; i++)
            manager.RecordFrame(21.0f, dt);
        Assert.Equal(1, manager.ActiveDegradeStep);
        Assert.False(manager.ActiveProfile.RefinedLightBloomEnabled);
        Assert.Equal(1, notifications);

        // 5) Alivia para 9,5 ms: limpa o P95 (114 quadros) e segura por 9,5 s (570 quadros < 10,0 s) — ainda não sobe
        for (var i = 0; i < 114; i++)
            manager.RecordFrame(9.5f, dt);
        Assert.True(manager.CurrentP95Ms < GraphicsQualityManager.RecoverP95ThresholdMs);

        for (var i = 0; i < 570; i++)
            manager.RecordFrame(9.5f, dt);
        Assert.Equal(1, manager.ActiveDegradeStep);

        // 6) Completa >= 10,0 s sustentados abaixo de 12,5 ms: recupera de volta para o degrau 0
        for (var i = 0; i < 40; i++)
            manager.RecordFrame(9.5f, dt);
        Assert.Equal(0, manager.ActiveDegradeStep);
        Assert.True(manager.ActiveProfile.RefinedLightBloomEnabled);
        Assert.Equal(2, notifications);
    }

    [Fact]
    public void Manager_DefersVisualDegradeDuringActiveNarrationOrReadingUntilTransition()
    {
        var caps = new HardwareCapabilities(16.0, 8, "NVIDIA GeForce RTX 3060");
        var manager = new GraphicsQualityManager(caps);
        const float dt = 1f / 60f;

        for (var i = 0; i < 30; i++)
            manager.RecordFrame(10.0f, dt);

        // Inicia narração / leitura ativa: nenhum salto visual pode interromper a criança!
        manager.SetPedagogicalInteractionActive(true);
        for (var i = 0; i < 150; i++)
            manager.RecordFrame(22.5f, dt);

        Assert.Equal(0, manager.ActiveDegradeStep);
        Assert.Equal(1, manager.PendingDegradeStep);
        Assert.True(manager.HasDeferredStepChange);
        Assert.True(manager.ActiveProfile.RefinedLightBloomEnabled);

        // Encerra o item de leitura / narração: aplica imediatamente o degrau pendente
        manager.SetPedagogicalInteractionActive(false);
        Assert.Equal(1, manager.ActiveDegradeStep);
        Assert.False(manager.HasDeferredStepChange);
        Assert.False(manager.ActiveProfile.RefinedLightBloomEnabled);
    }

    [Fact]
    public void Manager_RecordFrameAndBudgetAuditAllocateZeroBytesOver12000Iterations()
    {
        var caps = new HardwareCapabilities(16.0, 8, "NVIDIA GeForce RTX 4060");
        var manager = new GraphicsQualityManager(caps);
        const float dt = 1f / 60f;

        // Warm-up JIT
        for (var i = 0; i < 60; i++)
        {
            manager.RecordFrame(12.0f, dt);
            _ = manager.EvaluateBudgetCompliance(200_000_000, 80_000_000, 100);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 12_000; i++)
        {
            var ms = (i % 400 < 200) ? 21.5f : 9.0f;
            manager.RecordFrame(ms, dt);
            var audit = manager.EvaluateBudgetCompliance(400_000_000, 200_000_000, 320);
            if (!audit.IsFullyCompliant)
                Assert.Fail("Orçamento inesperado excedido no teste zero-alloc.");
        }
        var after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void Manager_ManualOverrideComfortAndBudgetAuditDetectViolationsAccurately()
    {
        var lowHw = new HardwareCapabilities(4.0, 2, "Intel(R) HD Graphics 4000");
        var manager = new GraphicsQualityManager(lowHw);

        Assert.True(manager.IsAutoMode);
        Assert.Equal(GraphicsQualityLevel.Low, manager.ResolvedLevel);

        // No LOW: RAM <= 320 MB, VRAM <= 96 MB, DrawCalls <= 120
        var ok = manager.EvaluateBudgetCompliance(300L * 1024 * 1024, 90L * 1024 * 1024, 110);
        Assert.True(ok.IsFullyCompliant);

        var vramOver = manager.EvaluateBudgetCompliance(300L * 1024 * 1024, 110L * 1024 * 1024, 110);
        Assert.False(vramOver.IsFullyCompliant);
        Assert.True(vramOver.RamWithinBudget);
        Assert.False(vramOver.VramWithinBudget);
        Assert.True(vramOver.DrawCallsWithinBudget);

        // Escolha manual para ALTO + Modo Conforto ligado
        manager.SetManualLevel(GraphicsQualityLevel.High);
        manager.SetVisualComfortMode(true);
        Assert.False(manager.IsAutoMode);
        Assert.Equal(GraphicsQualityLevel.High, manager.ActiveProfile.Level);
        Assert.True(manager.ActiveProfile.VisualComfortModeActive);
        Assert.Equal(2.0f, manager.ActiveProfile.ToonAtlasScale, 3);
        Assert.Equal(ToonRenderTier.Rich, manager.ActiveToonProfile.Tier);
        Assert.False(manager.ActiveToonProfile.ScreenShake);

        // Volta para Auto -> retorna ao LOW recomendado pelo hardware
        manager.SetAutoMode();
        Assert.True(manager.IsAutoMode);
        Assert.Equal(GraphicsQualityLevel.Low, manager.ActiveProfile.Level);
        Assert.True(manager.ActiveProfile.VisualComfortModeActive);
    }
}
