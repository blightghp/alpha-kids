using System.Text.Json;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Toon;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Lote 2 (WBS 0.5): conformidade dos arquivos versionados da Ilha 1 ilustrada e da Lalá texturizada — masters da
/// biblioteca, jobs do empacotador, proveniência, <c>lala.rig.json</c> e os atlas <c>splash_ilha1</c> / <c>lala_rig</c>.
/// Não depende de <c>art/export_*</c> nem de <c>assets/art/_inbox_raw</c>, que não são versionados.
/// </summary>
public sealed class Lote2SplashAssetComplianceTests
{
    private const long AtlasFolderCeilingBytes = 200_000_000L; // gatilho de revisão do ADR-0029 (Emenda 1)

    private static readonly float[] Scales = [0.5f, 1f, 1.5f, 2f];

    private static readonly string[] SplashDrawings =
    [
        "env_isl01_crab_idle",
        "env_isl01_l1_sky_horizon",
        "env_isl01_l2_promontory_lighthouse",
        "env_isl01_l3_pier_shore",
        "env_isl01_l4_foreground_left",
        "env_isl01_l4_foreground_right",
        "env_isl01_lighthouse_beam_cone",
        "env_isl01_sailboat_far",
        "env_isl01_sailboat_main",
        "env_isl01_sailboat_right",
        "vfx_floating_notes_beam",
    ];

    private static readonly string[] RigDrawings =
    [
        "chr_lala_beak_closed",
        "chr_lala_beak_open_max",
        "chr_lala_beak_open_mid",
        "chr_lala_beak_open_small",
        "chr_lala_beak_open_wide",
        "chr_lala_beak_round_o",
        "chr_lala_beak_soft",
        "chr_lala_eyelid_closed",
        "chr_lala_head_beakless",
        "chr_lala_head_courageous",
        "chr_lala_head_gentle_doubt",
        "chr_lala_head_incentive",
        "chr_lala_head_startled",
        "chr_lala_head_victory",
        "chr_lala_legs_anklet_compass",
        "chr_lala_prop_compass_open",
        "chr_lala_prop_perch_wood_sign",
        "chr_lala_tail_fan",
        "chr_lala_torso_belly",
        "chr_lala_wing_back_open",
        "chr_lala_wing_far_point",
        "chr_lala_wing_front_folded",
        "chr_lala_wing_front_open",
    ];

    // A pálpebra usa "__" no nome do master (variação de um mesmo desenho)
    private static readonly Dictionary<string, string> RigMasterNames = new(StringComparer.Ordinal)
    {
        ["chr_lala_eyelid_closed"] = "chr_lala_eyelid__closed",
    };

    [PrivateRepoFact("art/jobs/splash_ilha1.job.json", "art/jobs/lala_rig.job.json")]
    [Trait("Category", "IsoAssetCompliance")]
    public void MasterLibrary_MatchesBothJobsAtTwiceAndFourTimesTheLogicalSize()
    {
        var root = FindRepoRoot();
        var splash = LoadJob(root, "splash_ilha1");
        Assert.Equal(SplashDrawings, splash.Drawings.Select(d => d.Id).Order(StringComparer.Ordinal));
        foreach (var drawing in splash.Drawings)
        {
            var folder = drawing.Id.StartsWith("vfx_", StringComparison.Ordinal)
                ? Path.Combine(root, "assets", "art", "vfx")
                : Path.Combine(root, "assets", "art", "environments", "wallpapers_parallax");
            AssertPngSize(Path.Combine(folder, drawing.Id + ".png"), drawing.Width * 2, drawing.Height * 2);
        }

        var rig = LoadJob(root, "lala_rig");
        Assert.Equal(RigDrawings, rig.Drawings.Select(d => d.Id).Order(StringComparer.Ordinal));
        var rigFolder = Path.Combine(root, "assets", "art", "characters", "lala", "rig");
        foreach (var drawing in rig.Drawings)
        {
            var name = RigMasterNames.GetValueOrDefault(drawing.Id, drawing.Id);
            AssertPngSize(Path.Combine(rigFolder, name + ".png"), drawing.Width * 4, drawing.Height * 4);
        }
    }

    [PrivateRepoFact("art/manifest/lote2_provenance.json")]
    [Trait("Category", "IsoAssetCompliance")]
    public void ProvenanceManifest_CoversEveryShippedDrawingWithRelativePathsAndHashes()
    {
        var path = Path.Combine(FindRepoRoot(), "art", "manifest", "lote2_provenance.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var rootElement = doc.RootElement;
        Assert.Equal(2, rootElement.GetProperty("lote").GetInt32());

        var covered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in rootElement.GetProperty("sources").EnumerateArray())
        {
            var file = source.GetProperty("path").GetString();
            Assert.False(string.IsNullOrWhiteSpace(file));
            Assert.False(Path.IsPathRooted(file), $"caminho absoluto na proveniência: {file}");
            Assert.DoesNotContain(':', file);
            Assert.DoesNotContain("..", file, StringComparison.Ordinal);

            var hash = source.GetProperty("sha256").GetString();
            Assert.NotNull(hash);
            Assert.Equal(64, hash.Length);
            Assert.All(hash, c => Assert.True(Uri.IsHexDigit(c)));

            var c2pa = source.GetProperty("c2pa").ValueKind;
            Assert.True(c2pa is JsonValueKind.True or JsonValueKind.False);

            foreach (var id in source.GetProperty("ids").EnumerateArray())
                covered.Add(id.GetString()!);
        }

        // As peças derivadas pelo build_lala_rig.py têm o próprio manifesto, por região
        var rigPath = Path.Combine(FindRepoRoot(), "art", "manifest", "lala_rig_provenance.json");
        if (File.Exists(rigPath))
        {
            using var rigDoc = JsonDocument.Parse(File.ReadAllText(rigPath));
            foreach (var region in rigDoc.RootElement.GetProperty("regions").EnumerateArray())
                covered.Add(region.GetProperty("region").GetString()!);
        }

        foreach (var id in SplashDrawings.Concat(RigDrawings))
            Assert.Contains(id, covered);
    }

    [PrivateRepoTheory("art/jobs/splash_ilha1.job.json", "art/jobs/lala_rig.job.json",
        "src/AlphaKids.Game/Assets/Toon/atlas/splash_ilha1.atlas.json", "src/AlphaKids.Game/Assets/Toon/atlas/lala_rig.atlas.json")]
    [Trait("Category", "IsoAssetCompliance")]
    [InlineData("splash_ilha1")]
    [InlineData("lala_rig")]
    public void ShippedAtlas_MatchesItsJobInAllFourScalesWithOnePagePerVariant(string context)
    {
        var root = FindRepoRoot();
        var atlasDir = AtlasDirectory(root);
        var job = LoadJob(root, context);
        var atlas = ToonAtlasDocument.Parse(File.ReadAllText(Path.Combine(atlasDir, context + ".atlas.json")));

        Assert.Empty(ToonAtlasDocumentValidator.Validate(atlas, ToonAtlasStage.Packed));
        Assert.Equal(context, atlas.Context);
        Assert.Equal(Scales, atlas.Variants.Select(v => v.Scale).Order());

        var expected = job.Drawings.ToDictionary(d => d.Id, StringComparer.Ordinal);
        Assert.Equal(expected.Count, atlas.Drawings.Count);
        foreach (var drawing in atlas.Drawings)
        {
            var source = expected[drawing.Id];
            Assert.Equal((source.Width, source.Height), (drawing.Width, drawing.Height));
            Assert.Equal(source.PivotX, drawing.PivotX, 3);
            Assert.Equal(source.PivotY, drawing.PivotY, 3);
        }

        foreach (var variant in atlas.Variants)
        {
            var page = Assert.Single(variant.Pages);
            Assert.Equal(ToonAtlasNaming.PageFileName(context, variant.Scale, 0), page.File);

            // Só a mestra 2x vai para o instalador; as demais escalas são montadas na carga.
            Assert.Equal(variant.Scale < 2f ? 2f : null, variant.DerivedFrom);
            if (variant.IsDerived)
                Assert.False(File.Exists(Path.Combine(atlasDir, page.File)), $"página derivada em disco: {page.File}");
            else
                AssertPngSize(Path.Combine(atlasDir, page.File), page.Width, page.Height);
        }

        // Estes contextos são sempre empacotados sem BC7 (bordas pintadas e pasta abaixo do teto)
        Assert.Empty(Directory.GetFiles(atlasDir, context + "@*.dds"));
    }

    [Fact]
    [Trait("Category", "IsoAssetCompliance")]
    public void ShippedAtlasFolder_StaysBelowTheAdr0029Ceiling()
    {
        var total = new DirectoryInfo(AtlasDirectory(FindRepoRoot())).EnumerateFiles().Sum(f => f.Length);
        Assert.True(total < AtlasFolderCeilingBytes, $"pasta de atlas com {total:N0} B");
    }

    [PrivateRepoFact("assets/art/characters/lala/rig/lala.rig.json", "src/AlphaKids.Game/Assets/Toon/atlas/lala_rig.atlas.json")]
    [Trait("Category", "IsoAssetCompliance")]
    public void LalaRigFile_IsCopiedToTheOutputAndUsesExactlyTheRegionsOfTheAtlas()
    {
        var root = FindRepoRoot();
        var master = Path.Combine(root, "assets", "art", "characters", "lala", "rig", "lala.rig.json");
        Assert.Equal(File.ReadAllBytes(master), File.ReadAllBytes(LalaSplashActor.DefaultRigPath));

        var json = File.ReadAllText(master);
        var meshes = TexturedMeshRig2D.ParseJson(json);
        var rig = TexturedRigDocument.Parse(json, meshes);
        Assert.Equal("lala_rig", rig.AtlasContext);
        Assert.Equal(18, meshes.BoneCount);
        Assert.True(meshes.TotalVertices <= TexturedMeshRig2D.MaxRigVerticesIsoBudget);

        var atlas = ToonAtlasDocument.Parse(File.ReadAllText(Path.Combine(AtlasDirectory(root), "lala_rig.atlas.json")));
        var regions = rig.Slots.SelectMany(s => s.Attachments).Select(a => a.RegionId)
            .Append(rig.PerchRegionId)
            .Distinct()
            .Order(StringComparer.Ordinal);
        Assert.Equal(atlas.Drawings.Select(d => d.Id).Order(StringComparer.Ordinal), regions);
    }

    [PrivateRepoTheory("src/AlphaKids.Game/Assets/Toon/atlas/splash_ilha1.atlas.json", "src/AlphaKids.Game/Assets/Toon/atlas/lala_rig.atlas.json",
        "src/AlphaKids.Game/Assets/Toon/atlas/world_map.atlas.json")]
    [Trait("Category", "Iso25010Perf")]
    [InlineData(GraphicsQualityLevel.Low, 1.0f, 64)]
    [InlineData(GraphicsQualityLevel.Medium, 1.0f, 128)]
    [InlineData(GraphicsQualityLevel.High, 1.5f, 256)]
    [InlineData(GraphicsQualityLevel.VeryHigh, 2.0f, 512)]
    public void SplashScreenContexts_FitTogetherInTheTextureBudgetOfEveryProfile(
        GraphicsQualityLevel level,
        float expectedScale,
        int budgetMb)
    {
        var atlasDir = AtlasDirectory(FindRepoRoot());

        var profile = GraphicsQualityProfiles.ForLevel(level);
        using var coordinator = new ToonAtlasPreloadCoordinator(
            new ToonAtlasLibrary(atlasDir), ownsLibrary: true, suggestGcOnLowEvict: false);
        var library = coordinator.Library;

        // Mesma ordem do palco: a cena pelo coordenador, os companheiros direto na biblioteca
        var scene = coordinator.ActivateContext("splash_ilha1", profile, profile.WorldRenderScale);
        Assert.True(scene.IsLoaded, scene.Reason);
        Assert.Equal(expectedScale, scene.Scale);
        var toon = profile.ToToonRenderProfile();
        foreach (var context in new[] { "splash_fx", "lala_rig", "world_map" })
        {
            var result = library.Load(context, toon, profile.WorldRenderScale);
            Assert.True(result.IsLoaded, $"{context}: {result.Reason}");
        }

        Assert.Equal(4, library.LoadedContextCount);
        Assert.True(library.ResidentBytes <= budgetMb * 1024L * 1024L, $"{level}: {library.ResidentBytes:N0} B residentes");
    }

    private static string AtlasDirectory(string repoRoot) =>
        Path.Combine(repoRoot, "src", "AlphaKids.Game", "Assets", "Toon", "atlas");

    private static ToonAtlasDocument LoadJob(string repoRoot, string context)
    {
        var job = ToonAtlasDocument.Parse(File.ReadAllText(Path.Combine(repoRoot, "art", "jobs", context + ".job.json")));
        Assert.Equal(context, job.Context);
        Assert.Empty(ToonAtlasDocumentValidator.Validate(job, ToonAtlasStage.Job));
        return job;
    }

    private static void AssertPngSize(string path, int width, int height)
    {
        Assert.True(File.Exists(path), $"arquivo ausente: {Path.GetFileName(path)}");
        Assert.True(RaylibPageSource.TryReadPngSize(path, out var w, out var h), $"PNG inválido: {Path.GetFileName(path)}");
        Assert.Equal((width, height), (w, h));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AlphaKids.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("AlphaKids.sln não encontrado.");
    }
}
