using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Game.Core;
using AlphaKids.Infrastructure.Persistence;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Micro-Fase A.1 (runtime + persistência): garante que <see cref="GameServices.QualityManager"/>,
/// <see cref="GraphicsQualityRuntime.ActiveProfile"/> e <see cref="DevicePreferencesStore"/> sincronizam
/// os 4 perfis estritos e <see cref="ProfileSettings.VisualComfortMode"/> sem alterar a UX atual.
/// </summary>
[Collection("HeadlessInput")]
public sealed class StageA1GraphicsQualityRuntimeTests : IDisposable
{
    public void Dispose() => Input.ResetHeadlessForTest();

    [Theory]
    [InlineData(4.0, 2, "Intel(R) HD Graphics 4000", GraphicsQualityLevel.Low, 96)]
    [InlineData(8.0, 4, "Intel(R) UHD Graphics 620", GraphicsQualityLevel.Medium, 192)]
    [InlineData(8.0, 6, "NVIDIA GeForce GTX 1650", GraphicsQualityLevel.High, 384)]
    [InlineData(16.0, 8, "NVIDIA GeForce RTX 4060", GraphicsQualityLevel.VeryHigh, 768)]
    public void GameServices_WiresBootHardwareIntoQualityManagerAndRuntimeSnapshot(
        double ramGb,
        int cores,
        string renderer,
        GraphicsQualityLevel expectedLevel,
        int expectedVramMb)
    {
        var hw = new HardwareCapabilities(ramGb, cores, renderer);
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 101, hardware: hw);
        services.ApplySettings(new ProfileSettings());

        Assert.Equal(expectedLevel, services.QualityManager.BootRecommendedLevel);
        Assert.Equal(expectedLevel, services.QualityManager.ActiveProfile.Level);
        Assert.Equal(expectedVramMb, services.QualityManager.ActiveProfile.MaxVramBudgetMb);
        Assert.Equal(services.QualityManager.ActiveProfile, GraphicsQualityRuntime.ActiveProfile);
    }

    [Fact]
    public void GameServices_ManualQualityAndVisualComfortPropagateFromDeviceToProfile()
    {
        var hw = new HardwareCapabilities(8.0, 4, "Intel(R) UHD Graphics 620");
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 102, hardware: hw);

        services.DeviceSettings.GraphicsQuality = GraphicsQualityTier.High;
        services.DeviceSettings.VisualComfortMode = true;
        services.ApplySettings(services.DeviceSettings);
        services.NotifyDeviceSettingsEdited();

        Assert.Equal(GraphicsQualityLevel.High, services.QualityManager.ActiveProfile.Level);
        Assert.True(services.QualityManager.ActiveProfile.VisualComfortModeActive);
        Assert.Equal(2.0f, services.QualityManager.ActiveProfile.ToonAtlasScale, 3);
        Assert.False(services.QualityManager.ActiveProfile.ScreenShakeEnabled);

        var profile = services.App.Profiles.Create("Lia", "avatar_arara");
        services.SelectProfile(profile);

        Assert.Equal(GraphicsQualityTier.High, profile.Settings.GraphicsQuality);
        Assert.True(profile.Settings.VisualComfortMode);
        Assert.Equal(GraphicsQualityLevel.High, services.QualityManager.ActiveProfile.Level);
        Assert.True(services.QualityManager.ActiveProfile.VisualComfortModeActive);
    }

    [Fact]
    public void DevicePreferencesStore_RoundTripsVisualComfortModeAndKeepsLegacySchemaCompatibility()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"alphakids_a1_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempRoot);
            var store = new DevicePreferencesStore(tempRoot);

            // 1) Compatibilidade retroativa: JSON legado sem campo visualComfortMode carrega como false
            File.WriteAllText(store.FilePath, """{ "graphicsQuality": "High", "dynamicPerformanceProtection": true }""");
            var legacy = store.Load();
            Assert.Equal(GraphicsQualityTier.High, legacy.GraphicsQuality);
            Assert.False(legacy.VisualComfortMode);

            // 2) Novo campo persiste com fidelidade
            legacy.VisualComfortMode = true;
            legacy.GraphicsQuality = GraphicsQualityTier.Ultra;
            store.Save(legacy);

            var reloaded = store.Load();
            Assert.Equal(GraphicsQualityTier.Ultra, reloaded.GraphicsQuality);
            Assert.True(reloaded.VisualComfortMode);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }
}
