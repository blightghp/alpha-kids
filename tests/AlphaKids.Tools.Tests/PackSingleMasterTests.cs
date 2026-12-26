using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;
using static AlphaKids.Tools.Tests.PackTestKit;

namespace AlphaKids.Tools.Tests;

/// <summary>
/// <c>pack --single-master-scale 2x</c>: só a mestra vai para o disco; as menores viram variantes derivadas com os mesmos
/// retângulos e tamanhos de página (mesma memória de textura) de um empacotamento completo, montadas a partir da mestra.
/// </summary>
public sealed class PackSingleMasterTests
{
    private static readonly float[] FullScales = [0.5f, 1f, 1.5f, 2f];

    [Fact]
    public void SingleMaster_WritesOnlyTheMasterAndDeclaresTheSameLayoutAsAFullPack()
    {
        using var full = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(full, DefaultSpecs, FullScales, "--scales", "0.5,1,1.5,2").ExitCode);
        var expected = ReadAtlas(full);

        using var ws = new TempWorkspace();
        var run = Pack(ws, DefaultSpecs, [2f], "--single-master-scale", "2x");

        Assert.True(run.ExitCode == AtlasPackerCli.ExitOk, run.Error);
        var atlas = ReadAtlas(ws);
        Assert.Equal(FullScales, atlas.Variants.Select(static v => v.Scale));
        Assert.Equal(new float?[] { 2f, 2f, 2f, null }, atlas.Variants.Select(static v => v.DerivedFrom));
        Assert.Equal(
            expected.Variants.SelectMany(static v => v.Pages.Select(p => (v.Scale, p.File, p.Width, p.Height))),
            atlas.Variants.SelectMany(static v => v.Pages.Select(p => (v.Scale, p.File, p.Width, p.Height))));
        Assert.Equal(
            expected.Drawings.SelectMany(static d => d.Rects.Select(r => (d.Id, r.Scale, r.Page, r.X, r.Y, r.Width, r.Height))),
            atlas.Drawings.SelectMany(static d => d.Rects.Select(r => (d.Id, r.Scale, r.Page, r.X, r.Y, r.Width, r.Height))));

        var written = Directory.GetFiles(ws.Out).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
        Assert.Equal([$"{Context}.atlas.json", $"{Context}@2x_0.png"], written.Order(StringComparer.Ordinal));
        Assert.True(File.ReadAllBytes(Path.Combine(ws.Out, $"{Context}@2x_0.png"))
            .AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(full.Out, $"{Context}@2x_0.png"))));
    }

    [Fact]
    public void SingleMaster_DerivedPagesEqualTheReducedMaster_AndPassTheDeepChecks()
    {
        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, DefaultSpecs, [2f], "--single-master-scale", "2x").ExitCode);
        var atlas = ReadAtlas(ws);
        var master = atlas.Variants[^1];

        foreach (var variant in atlas.Variants.Where(static v => v.IsDerived))
        {
            Assert.True(ToonDerivedPages.TryPlan(atlas, variant, out var plans, out _, out var error), error);
            for (var p = 0; p < plans.Length; p++)
            {
                var page = ToonDerivedPages.Compose(plans[p], index => ReadPage(ws, master.Pages[index].File));
                Assert.Equal((variant.Pages[p].Width, variant.Pages[p].Height), (page.Width, page.Height));
                foreach (var region in plans[p].Regions)
                {
                    // Recorte da mestra reduzido com o mesmo filtro do empacotador, com bleed: exatamente o miolo montado.
                    var source = region.Source;
                    var expected = ImageOps.BleedTransparent(
                        ImageOps.Resize(
                            ImageOps.Crop(ReadPage(ws, master.Pages[region.MasterPage].File), source.X, source.Y, source.Width, source.Height),
                            region.Target.Width,
                            region.Target.Height,
                            ResizeFilter.Lanczos3),
                        ToonDerivedPages.BleedRadius);
                    Assert.True(expected.PixelsEqual(ImageOps.Crop(page, region.Target.X, region.Target.Y, region.Target.Width, region.Target.Height)));
                }
            }
        }

        var validate = Run("validate", "--atlas", AtlasPath(ws), "--deep");
        Assert.True(validate.ExitCode == AtlasPackerCli.ExitOk, validate.Output + validate.Error);
    }

    [Fact]
    public void SingleMaster_RemovesStalePagesOfTheSameContextAndNothingElse()
    {
        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, DefaultSpecs, FullScales, "--scales", "0.5,1,1.5,2").ExitCode);
        var unrelated = Path.Combine(ws.Out, "outro@1x_0.png");
        File.WriteAllBytes(unrelated, [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(ws.Out, $"{Context}@2x_1.png"), [1, 2, 3]);

        var run = RunPack(ws, "--single-master-scale", "2x");

        Assert.True(run.ExitCode == AtlasPackerCli.ExitOk, run.Error);
        Assert.True(File.Exists(unrelated));
        var written = Directory.GetFiles(ws.Out).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(new[] { "outro@1x_0.png", $"{Context}.atlas.json", $"{Context}@2x_0.png" }.Order(StringComparer.Ordinal), written);
        Assert.Contains("removidas", run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_ReportsAStaleFileForADerivedVariant()
    {
        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, DefaultSpecs, [2f], "--single-master-scale", "2x").ExitCode);
        File.WriteAllBytes(Path.Combine(ws.Out, $"{Context}@1x_0.png"), File.ReadAllBytes(Path.Combine(ws.Out, $"{Context}@2x_0.png")));

        var validate = Run("validate", "--atlas", AtlasPath(ws));

        Assert.Equal(AtlasPackerCli.ExitFailure, validate.ExitCode);
        Assert.Contains("derivada", validate.Output + validate.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("4x")]
    [InlineData("dois")]
    public void SingleMaster_UnknownScale_IsAUsageError(string value)
    {
        using var ws = new TempWorkspace();
        var run = Pack(ws, DefaultSpecs, [2f], "--single-master-scale", value);
        Assert.Equal(AtlasPackerCli.ExitUsage, run.ExitCode);
    }

    [Fact]
    public void SingleMaster_MissingMasterExport_Fails()
    {
        using var ws = new TempWorkspace();
        var run = Pack(ws, DefaultSpecs, [1f], "--single-master-scale", "2x");
        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.False(File.Exists(AtlasPath(ws)));
    }
}
