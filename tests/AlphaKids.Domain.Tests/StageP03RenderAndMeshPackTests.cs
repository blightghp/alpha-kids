using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using Xunit;

namespace AlphaKids.Domain.Tests;

public sealed class StageP03RenderAndMeshPackTests
{
    [Theory]
    [InlineData(ColorVisionMode.Normal)]
    [InlineData(ColorVisionMode.Protanopia)]
    [InlineData(ColorVisionMode.Deuteranopia)]
    [InlineData(ColorVisionMode.Tritanopia)]
    public void PindoramaPalette_ZoneA_MeetsStrictWcagAaaAcrossAllColorVisionModes(ColorVisionMode mode)
    {
        var bg = ColorAccessibilityAudit.Simulate(PindoramaPalette.ZoneACream, mode);
        var fg = ColorAccessibilityAudit.Simulate(PindoramaPalette.ZoneAInkPrimary, mode);
        var ratio = ColorAccessibilityAudit.ContrastRatio(bg, fg);

        Assert.True(ratio >= ColorAccessibilityAudit.WcagAaaNormalText,
            $"Zone A contrast under {mode} was {ratio:0.00}:1, below WCAG AAA 7.0:1");
    }

    [Fact]
    public void PindoramaPalette_WalkableGroundAndHazardsRemainDistinctAcrossColorVisionModes()
    {
        var walkableVsParallax = ColorAccessibilityAudit.MinimumSeparationAcrossVisionModes(
            PindoramaPalette.PraiaSand,
            PindoramaPalette.ParallaxDistantHill);
        var hazardVsGround = ColorAccessibilityAudit.MinimumSeparationAcrossVisionModes(
            PindoramaPalette.HazardSpikyViolet,
            PindoramaPalette.PraiaSand);

        Assert.True(walkableVsParallax >= 80.0, $"Walkable vs parallax separation too low: {walkableVsParallax:0.0}");
        Assert.True(hazardVsGround >= 220.0, $"Hazard vs sand separation too low: {hazardVsGround:0.0}");

        // Gouache cartoon ink must never be harsh pure #000000
        Assert.NotEqual(new SrgbColor(0, 0, 0), PindoramaPalette.InkCoastalIndigo);
        Assert.NotEqual(new SrgbColor(0, 0, 0), PindoramaPalette.InkWarmSepia);
    }

    [Fact]
    public void MeshPackFormat_RoundTripsCompressedArchiveWithSha256Integrity()
    {
        var verts = new[]
        {
            new CompactVertex16(new Vector3(0f, 0f, 0f), Vector3.UnitY, new Vector2(0f, 0f), 245, 217, 155, 255),
            new CompactVertex16(new Vector3(1f, 0f, 0f), Vector3.UnitY, new Vector2(0.5f, 0.25f), 217, 67, 54, 255),
            new CompactVertex16(new Vector3(0f, 1f, 0f), Vector3.UnitZ, new Vector2(1f, 0.75f), 43, 196, 196, 255),
        };
        var lod = new MeshLodData
        {
            LodIndex = 0,
            Vertices = verts,
            Indices = [0, 1, 2],
            Meshlets = [new MeshletDescriptor(0, 1, new Vector3(0.33f, 0.33f, 0f), 0.75f)],
            BoundsMin = Vector3.Zero,
            BoundsMax = new Vector3(1f, 1f, 0f),
        };
        var asset = new MeshPackAsset
        {
            Id = "test_farol",
            Category = "ilha1_marco",
            SourceLicense = "CC0-1.0",
            TileScaleUnits = 3.2f,
            Lods = [lod],
        };

        var bytes = MeshPackFormat.WriteToBytes([asset], compress: true);
        Assert.True(MeshPackFormat.TryReadFromBytes(bytes, out var archive, out var err), err);
        Assert.NotNull(archive);
        Assert.Equal(MeshPackFormat.CurrentVersion, archive!.FormatVersion);
        Assert.True(archive.Assets.TryGetValue("test_farol", out var readAsset));
        Assert.Equal("CC0-1.0", readAsset!.SourceLicense);
        Assert.Equal(3, readAsset.Lods[0].VertexCount);
        Assert.Equal(1, readAsset.Lods[0].TriangleCount);
        Assert.Single(readAsset.Lods[0].Meshlets);

        // Tampering any payload byte must fail SHA-256 verification cleanly (CWE-345)
        var tampered = (byte[])bytes.Clone();
        tampered[^1] ^= 0x5A;
        Assert.False(MeshPackFormat.TryReadFromBytes(tampered, out _, out var tamperErr));
        Assert.False(string.IsNullOrWhiteSpace(tamperErr));
    }

    [Fact]
    public void MeshPackFormat_RejectsMalformedHeadersAndInvalidMagicSafely()
    {
        Assert.False(MeshPackFormat.TryReadFromBytes(Array.Empty<byte>(), out _, out _));
        Assert.False(MeshPackFormat.TryReadFromBytes(new byte[64], out _, out var badMagic));
        Assert.Contains("AKPK", badMagic, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RealPindoramaMeshPack_PassesIntegrityAndMonotonicQemLodBudgets()
    {
        var packPath = FindRepoRelativeFile("src", "AlphaKids.Game", "Assets", "Packs", "pindorama_meshes.akpak");
        Assert.True(File.Exists(packPath), $"Expected conditioned mesh pack at {packPath}");

        Assert.True(MeshPackFormat.TryReadFromFile(packPath, out var archive, out var err), err);
        Assert.NotNull(archive);
        Assert.True(archive!.Assets.Count >= 16, $"Expected >= 16 CC0/MIT assets, found {archive.Assets.Count}");

        string[] requiredAssets =
        [
            "praia_farol_torre",
            "praia_barraquinha",
            "praia_ponte",
            "tropical_arvore",
            "floresta_vitoria_regia",
            "arraial_casinha",
            "folclore_moinho",
            "plat_bloco_base",
            "plat_bloco_largo",
            "plat_bandeira",
        ];

        foreach (var id in requiredAssets)
            Assert.True(archive.Assets.ContainsKey(id), $"Missing required conditioned asset '{id}'");

        foreach (var asset in archive.Assets.Values)
        {
            Assert.Equal(4, asset.Lods.Length);
            Assert.True(asset.SourceLicense is "CC0-1.0" or "MIT", $"Unexpected license '{asset.SourceLicense}' on '{asset.Id}'");

            for (var i = 0; i < asset.Lods.Length; i++)
            {
                var lod = asset.Lods[i];
                Assert.True(lod.VertexCount is > 0 and <= MeshPackFormat.MaxVerticesPerLod);
                Assert.True(lod.TriangleCount is > 0 and <= MeshPackFormat.MaxTrianglesPerLod);
                Assert.NotEmpty(lod.Meshlets);
                foreach (var m in lod.Meshlets)
                {
                    Assert.True(float.IsFinite(m.Radius) && m.Radius >= 0f);
                    Assert.True(m.TriangleCount is > 0 and <= 96);
                }

                if (i > 0)
                {
                    Assert.True(
                        lod.TriangleCount <= asset.Lods[i - 1].TriangleCount,
                        $"Non-monotonic QEM LOD on '{asset.Id}': LOD{i} ({lod.TriangleCount}t) > LOD{i - 1} ({asset.Lods[i - 1].TriangleCount}t)");
                }
            }

            // Tier mapping sanity check
            Assert.Equal(3, asset.GetLodForTier(GraphicsQualityTier.Low).LodIndex);
            Assert.Equal(2, asset.GetLodForTier(GraphicsQualityTier.Medium).LodIndex);
            Assert.Equal(1, asset.GetLodForTier(GraphicsQualityTier.High).LodIndex);
            Assert.Equal(0, asset.GetLodForTier(GraphicsQualityTier.Ultra).LodIndex);
        }
    }

    private static string FindRepoRelativeFile(params string[] segments)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AlphaKids.sln")))
                return Path.Combine([dir.FullName, .. segments]);
            dir = dir.Parent;
        }

        return Path.Combine([Environment.CurrentDirectory, .. segments]);
    }
}
