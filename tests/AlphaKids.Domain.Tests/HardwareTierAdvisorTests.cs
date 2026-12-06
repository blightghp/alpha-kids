using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;

namespace AlphaKids.Domain.Tests;

public sealed class HardwareTierAdvisorTests
{
    [Theory]
    [InlineData("Microsoft Basic Render Driver", GpuClass.LegacyOrSoftware)]
    [InlineData("llvmpipe (LLVM 15.0)", GpuClass.LegacyOrSoftware)]
    [InlineData("Intel(R) HD Graphics 4000", GpuClass.LegacyOrSoftware)]
    [InlineData("AMD Radeon(TM) Vega 3 Graphics", GpuClass.LegacyOrSoftware)]
    [InlineData("Intel(R) UHD Graphics 600", GpuClass.BaselineIntegrated)]
    [InlineData("Intel(R) UHD Graphics 620", GpuClass.BaselineIntegrated)]
    [InlineData("Intel(R) UHD Graphics", GpuClass.BaselineIntegrated)]
    [InlineData("AMD Radeon(TM) Graphics", GpuClass.BaselineIntegrated)]
    [InlineData("", GpuClass.BaselineIntegrated)]
    [InlineData("Intel(R) Iris(R) Xe Graphics", GpuClass.ModernIntegratedOrEntryDiscrete)]
    [InlineData("AMD Radeon 780M Graphics", GpuClass.ModernIntegratedOrEntryDiscrete)]
    [InlineData("NVIDIA GeForce GTX 1650", GpuClass.ModernIntegratedOrEntryDiscrete)]
    [InlineData("NVIDIA GeForce RTX 3050 Laptop GPU", GpuClass.ModernIntegratedOrEntryDiscrete)]
    [InlineData("NVIDIA GeForce RTX 3060/PCIe/SSE2", GpuClass.PerformanceDiscrete)]
    [InlineData("NVIDIA GeForce RTX 4070", GpuClass.PerformanceDiscrete)]
    [InlineData("AMD Radeon RX 7800 XT", GpuClass.PerformanceDiscrete)]
    [InlineData("Intel(R) Arc(TM) B580 Graphics", GpuClass.PerformanceDiscrete)]
    public void ClassifyGpu_MapsRealWorldRenderersToExpectedPerformanceTier(string renderer, GpuClass expected)
    {
        Assert.Equal(expected, HardwareTierAdvisor.ClassifyGpu(renderer));
    }

    [Fact]
    public void Resolve_BenchmarkA_8GbQuadCoreIntelUhd_SelectsMediumOfficialBaseline()
    {
        var caps = new HardwareCapabilities(TotalRamGb: 8.0, LogicalCpuCores: 4, GpuRenderer: "Intel(R) UHD Graphics 620");
        var resolved = HardwareTierAdvisor.Resolve(caps, GraphicsQualityTier.Auto);

        Assert.Equal(GraphicsQualityTier.Medium, resolved.EffectiveTier);
        Assert.Equal(1.0f, resolved.RenderScale, 3);
        Assert.False(resolved.UseMsaa4x);
        Assert.False(resolved.UseRealTimeNeuralShader);
        Assert.Equal(512, resolved.MaterialAtlasSize);
        Assert.Equal(5, resolved.BaseFeatures.BackdropLayers);
        Assert.True(resolved.BaseFeatures.CastShadows);
        Assert.True(resolved.BaseFeatures.RadianceCascadesEnabled);
        Assert.Equal(320, resolved.BaseFeatures.RadianceWidth);
        Assert.Equal(10_000, resolved.BaseFeatures.Max3DIslandTriangles);
        Assert.Equal(2, resolved.BaseFeatures.MaxOceanOctaves);
        Assert.True(resolved.AllowLocalLlm270M);
        Assert.False(resolved.AllowLocalLlm1B);
        Assert.Equal(2, resolved.RecommendedLlmThreads);
        Assert.True(resolved.IsIntegratedOrSoftwareGpu);
        Assert.False(HardwareTierAdvisor.ShouldEnableMsaaAtStartup(8.0, 4));
    }

    [Theory]
    [InlineData(4.0, 2, "Intel(R) UHD Graphics 600")]
    [InlineData(8.0, 2, "Intel(R) UHD Graphics 600")]
    [InlineData(8.0, 4, "Microsoft Basic Render Driver")]
    [InlineData(8.0, 4, "Intel(R) HD Graphics 4000")]
    public void Resolve_LegacyOrDualCoreOrLowRam_SelectsLowUltraLightTier(double ramGb, int cores, string renderer)
    {
        var caps = new HardwareCapabilities(TotalRamGb: ramGb, LogicalCpuCores: cores, GpuRenderer: renderer);
        var resolved = HardwareTierAdvisor.Resolve(caps, GraphicsQualityTier.Auto);

        Assert.Equal(GraphicsQualityTier.Low, resolved.EffectiveTier);
        Assert.Equal(1.0f, resolved.RenderScale, 3);
        Assert.False(resolved.UseMsaa4x);
        Assert.False(resolved.BaseFeatures.RadianceCascadesEnabled);
        Assert.False(resolved.BaseFeatures.CastShadows);
        Assert.Equal(3, resolved.BaseFeatures.BackdropLayers);
        Assert.Equal(256, resolved.MaterialAtlasSize);
    }

    [Fact]
    public void Resolve_16GbModernIrisXe_SelectsHigh900pDiorama6LayerMode()
    {
        var caps = new HardwareCapabilities(TotalRamGb: 16.0, LogicalCpuCores: 8, GpuRenderer: "Intel(R) Iris(R) Xe Graphics");
        var resolved = HardwareTierAdvisor.Resolve(caps, GraphicsQualityTier.Auto);

        Assert.Equal(GraphicsQualityTier.High, resolved.EffectiveTier);
        Assert.Equal(1.25f, resolved.RenderScale, 3);
        Assert.False(resolved.UseMsaa4x);
        Assert.False(resolved.UseRealTimeNeuralShader);
        Assert.Equal(1024, resolved.MaterialAtlasSize);
        Assert.Equal(6, resolved.BaseFeatures.BackdropLayers);
        Assert.True(resolved.BaseFeatures.WaterReflections);
        Assert.True(resolved.BaseFeatures.AtmosphericEffects);
        Assert.Equal(480, resolved.BaseFeatures.RadianceWidth);
        Assert.True(resolved.AllowLocalLlm270M);
        Assert.True(resolved.AllowLocalLlm1B);
    }

    [Fact]
    public void Resolve_16GbDiscreteRtx_SelectsUltra1080pMaxVisualMode()
    {
        var caps = new HardwareCapabilities(TotalRamGb: 16.0, LogicalCpuCores: 8, GpuRenderer: "NVIDIA GeForce RTX 3060/PCIe/SSE2");
        var resolved = HardwareTierAdvisor.Resolve(caps, GraphicsQualityTier.Auto);

        Assert.Equal(GraphicsQualityTier.Ultra, resolved.EffectiveTier);
        Assert.Equal(1.5f, resolved.RenderScale, 3);
        Assert.True(resolved.UseMsaa4x);
        Assert.True(resolved.UseRealTimeNeuralShader);
        Assert.True(resolved.BaseFeatures.MicroAtmosphere);
        Assert.Equal(640, resolved.BaseFeatures.RadianceWidth);
        Assert.Equal(4, resolved.BaseFeatures.RadianceCascadeCount);
        Assert.Equal(24_000, resolved.BaseFeatures.Max3DIslandTriangles);
        Assert.Equal(4, resolved.BaseFeatures.MaxOceanOctaves);
        Assert.True(resolved.AllowLocalLlm1B);
        Assert.False(resolved.IsIntegratedOrSoftwareGpu);
    }

    [Fact]
    public void Resolve_8GbRamWithDiscreteGpu_CapsAutoAtMediumToPreventWindowsPaging()
    {
        var caps = new HardwareCapabilities(TotalRamGb: 8.0, LogicalCpuCores: 8, GpuRenderer: "NVIDIA GeForce RTX 4060");
        var resolved = HardwareTierAdvisor.Resolve(caps, GraphicsQualityTier.Auto);

        Assert.Equal(GraphicsQualityTier.Medium, resolved.EffectiveTier);
    }

    [Fact]
    public void Resolve_UserExplicitPresetAndFeatureOverrides_AreHonoredAndDownshiftedPerformanceFirst()
    {
        var caps = new HardwareCapabilities(TotalRamGb: 8.0, LogicalCpuCores: 4, GpuRenderer: "Intel(R) UHD Graphics 620");
        var ultraManual = HardwareTierAdvisor.Resolve(caps, GraphicsQualityTier.Ultra);
        Assert.Equal(GraphicsQualityTier.Ultra, ultraManual.EffectiveTier);
        Assert.Equal(1.5f, ultraManual.RenderScale, 3);

        // User toggles WaterReflections off explicitly on Ultra
        var overrides = new GraphicsFeatureOverrides { WaterReflections = false };
        var lvl0 = HardwareTierAdvisor.ApplyOverridesAndDynamicDownshift(ultraManual.BaseFeatures, overrides, downshiftLevel: 0, performanceProtectionEnabled: true);
        Assert.False(lvl0.WaterReflections);
        Assert.True(lvl0.MicroAtmosphere);
        Assert.Equal(640, lvl0.RadianceWidth);

        // Dynamic Performance-First downshift trims features gracefully step-by-step
        var lvl1 = HardwareTierAdvisor.ApplyOverridesAndDynamicDownshift(ultraManual.BaseFeatures, overrides, downshiftLevel: 1, performanceProtectionEnabled: true);
        Assert.False(lvl1.MicroAtmosphere);
        Assert.False(lvl1.AtmosphericEffects);
        Assert.True(lvl1.FaunaDensityMultiplier < lvl0.FaunaDensityMultiplier);

        var lvl2 = HardwareTierAdvisor.ApplyOverridesAndDynamicDownshift(ultraManual.BaseFeatures, overrides, downshiftLevel: 2, performanceProtectionEnabled: true);
        Assert.Equal(320, lvl2.RadianceWidth); // Steps down 640 -> 320 before turning off!
        Assert.Equal(2, lvl2.MaxOceanOctaves);

        var lvl3 = HardwareTierAdvisor.ApplyOverridesAndDynamicDownshift(ultraManual.BaseFeatures, overrides, downshiftLevel: 3, performanceProtectionEnabled: true);
        Assert.False(lvl3.CastShadows);
        Assert.False(lvl3.RadianceCascadesEnabled);
        Assert.False(lvl3.Enable3DTaa);

        var lvl4 = HardwareTierAdvisor.ApplyOverridesAndDynamicDownshift(ultraManual.BaseFeatures, overrides, downshiftLevel: 4, performanceProtectionEnabled: true);
        Assert.Equal(2, lvl4.XpbdSubSteps);
        Assert.Equal(3, lvl4.BackdropLayers);

        // Disabling DynamicPerformanceProtection preserves manual settings even at downshift level 4
        var unprotected = HardwareTierAdvisor.ApplyOverridesAndDynamicDownshift(ultraManual.BaseFeatures, overrides, downshiftLevel: 4, performanceProtectionEnabled: false);
        Assert.True(unprotected.MicroAtmosphere);
        Assert.Equal(640, unprotected.RadianceWidth);
        Assert.Equal(0, unprotected.DynamicDownshiftLevel);
    }

    [Fact]
    public void AdaptiveFramePacer_P95SpikeTriggersPerformanceFirstDownshiftWithZeroAllocations()
    {
        var pacer = new AdaptiveFramePacer();
        for (var i = 0; i < 16; i++)
            pacer.RecordFrame(10.0f, 1.5f);

        // Simulate intermittent heavy frame spikes pushing P95 > 16.2 ms even while EWMA hovers near 13 ms
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 36; i++)
            pacer.RecordFrame(i % 2 == 0 ? 17.5f : 11.5f, 2.5f);
        var after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
        Assert.True(pacer.P95Ms > AdaptiveFramePacer.P95DegradeThresholdMs);
        Assert.True(pacer.QualityLevel >= 1);
    }

    [Fact]
    public void HardwareTierAdvisor_SanitizesControlCharsAndUndefinedTierEnums()
    {
        var label = HardwareTierAdvisor.FormatGpuLabel("Intel(R)\r\n\tUHD\0Graphics 630/PCIe/SSE2");
        Assert.DoesNotContain("\r", label, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", label, StringComparison.Ordinal);
        Assert.DoesNotContain("\0", label, StringComparison.Ordinal);
        Assert.Equal("IntelUHDGraphics 630", label);

        var caps = new HardwareCapabilities(TotalRamGb: double.NaN, LogicalCpuCores: -3, GpuRenderer: "Intel(R) UHD Graphics 620");
        var resolved = HardwareTierAdvisor.Resolve(caps, (GraphicsQualityTier)999);
        Assert.Equal(GraphicsQualityTier.Low, resolved.EffectiveTier); // cores clamped to 1 -> safe Low tier
    }
}
