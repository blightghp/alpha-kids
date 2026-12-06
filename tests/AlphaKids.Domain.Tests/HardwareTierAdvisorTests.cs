using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Tests;

public sealed class HardwareTierAdvisorTests
{
    [Fact]
    public void Resolve_BenchmarkA_8GbCeleronIntelUhd600_SelectsStrictEcoProfile()
    {
        var caps = new HardwareCapabilities(TotalRamGb: 8.0, LogicalCpuCores: 2, GpuRenderer: "Intel(R) UHD Graphics 600");
        var resolved = HardwareTierAdvisor.Resolve(caps, GraphicsQualityTier.Auto);

        Assert.Equal(GraphicsQualityTier.Eco, resolved.EffectiveTier);
        Assert.Equal(1.0f, resolved.RenderScale, 3);
        Assert.False(resolved.UseMsaa4x);
        Assert.False(resolved.UseRealTimeNeuralShader);
        Assert.Equal(512, resolved.MaterialAtlasSize);
        Assert.True(resolved.AllowLocalLlm270M);
        Assert.False(resolved.AllowLocalLlm1B);
        Assert.Equal(1, resolved.RecommendedLlmThreads);
        Assert.True(resolved.IsIntegratedOrSoftwareGpu);
        Assert.False(HardwareTierAdvisor.ShouldEnableMsaaAtStartup(8.0, 2));
    }

    [Theory]
    [InlineData("Intel(R) UHD Graphics 620")]
    [InlineData("AMD Radeon(TM) Vega 3 Graphics")]
    [InlineData("Microsoft Basic Render Driver")]
    [InlineData("")]
    public void Resolve_BenchmarkB_8GbQuadCoreIntegratedGpu_SelectsEco720pWithoutMsaa(string renderer)
    {
        var caps = new HardwareCapabilities(TotalRamGb: 8.0, LogicalCpuCores: 4, GpuRenderer: renderer);
        var resolved = HardwareTierAdvisor.Resolve(caps, GraphicsQualityTier.Auto);

        Assert.Equal(GraphicsQualityTier.Eco, resolved.EffectiveTier);
        Assert.Equal(1.0f, resolved.RenderScale, 3);
        Assert.False(resolved.UseMsaa4x);
        Assert.False(resolved.UseRealTimeNeuralShader);
        Assert.False(resolved.AllowLocalLlm1B);
        Assert.Equal(2, resolved.RecommendedLlmThreads);
    }

    [Fact]
    public void Resolve_BenchmarkC_16GbModernIrisXe_SelectsBalanced900pAtlasMode()
    {
        var caps = new HardwareCapabilities(TotalRamGb: 16.0, LogicalCpuCores: 8, GpuRenderer: "Intel(R) Iris(R) Xe Graphics");
        var resolved = HardwareTierAdvisor.Resolve(caps, GraphicsQualityTier.Auto);

        Assert.Equal(1.25f, resolved.RenderScale, 3);
        Assert.False(resolved.UseMsaa4x);
        Assert.False(resolved.UseRealTimeNeuralShader);
        Assert.Equal(1024, resolved.MaterialAtlasSize);
        Assert.True(resolved.AllowLocalLlm270M);
        Assert.True(resolved.AllowLocalLlm1B);
    }

    [Fact]
    public void Resolve_BenchmarkD_16GbDiscreteRtx_SelectsHigh1080pFullMode()
    {
        var caps = new HardwareCapabilities(TotalRamGb: 16.0, LogicalCpuCores: 8, GpuRenderer: "NVIDIA GeForce RTX 3060/PCIe/SSE2");
        var resolved = HardwareTierAdvisor.Resolve(caps, GraphicsQualityTier.Auto);

        Assert.Equal(GraphicsQualityTier.High, resolved.EffectiveTier);
        Assert.Equal(1.5f, resolved.RenderScale, 3);
        Assert.True(resolved.UseMsaa4x);
        Assert.True(resolved.UseRealTimeNeuralShader);
        Assert.True(resolved.AllowLocalLlm1B);
        Assert.False(resolved.IsIntegratedOrSoftwareGpu);
    }

    [Fact]
    public void Resolve_UserForcesEcoOnDiscreteGpu_HonorsEcoBudgetStrictly()
    {
        var caps = new HardwareCapabilities(TotalRamGb: 32.0, LogicalCpuCores: 16, GpuRenderer: "NVIDIA GeForce RTX 4080");
        var resolved = HardwareTierAdvisor.Resolve(caps, GraphicsQualityTier.Eco);

        Assert.Equal(GraphicsQualityTier.Eco, resolved.EffectiveTier);
        Assert.Equal(1.0f, resolved.RenderScale, 3);
        Assert.False(resolved.UseMsaa4x);
        Assert.False(resolved.UseRealTimeNeuralShader);
        Assert.Equal(512, resolved.MaterialAtlasSize);
    }
}
