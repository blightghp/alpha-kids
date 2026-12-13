using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;
using static AlphaKids.Tools.Tests.PackTestKit;

namespace AlphaKids.Tools.Tests;

/// <summary>Verbo <c>pack</c> de ponta a ponta: arte sintética → páginas e regiões, verificados pixel a pixel.</summary>
public sealed class PackEndToEndTests
{
    private static readonly float[] AllScales = [1f, 1.5f, 2f, 3f];

    [Fact]
    public void Pack_AllScales_ProducesPagesWhoseRectsMatchTheSourceArtPixelByPixel()
    {
        using var ws = new TempWorkspace();
        var run = Pack(ws, DefaultSpecs, AllScales);

        Assert.Equal(AtlasPackerCli.ExitOk, run.ExitCode);
        Assert.Equal(string.Empty, run.Error);
        var atlas = ReadAtlas(ws);
        Assert.Equal(AllScales, atlas.Variants.Select(static v => v.Scale));
        VerifyAtlasPixels(ws, DefaultSpecs, atlas);
    }

    [Fact]
    public void Pack_Document_KeepsJobOrderSocketsClipsAndAscendingRects()
    {
        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, DefaultSpecs, AllScales).ExitCode);

        var atlas = ReadAtlas(ws);
        Assert.Equal(Context, atlas.Context);
        Assert.Equal(DefaultSpecs.Select(static s => s.Id), atlas.Drawings.Select(static d => d.Id));
        foreach (var drawing in atlas.Drawings)
            Assert.Equal(AllScales, drawing.Rects.Select(static r => r.Scale));

        Assert.True(atlas.TryGetDrawing("coin_00", out var coin));
        var socket = Assert.Single(coin.Sockets);
        Assert.Equal(("glint", 20.5f, 14f, 15f), (socket.Name, socket.X, socket.Y, socket.Rotation));
        Assert.True(atlas.TryGetClip("coin_spin", out var clip));
        Assert.Equal(["coin_00", "coin_01"], clip.Frames);
        Assert.Equal((12, ToonLoopMode.Loop, ToonClipCadence.Effect), (clip.Fps, clip.Loop, clip.Cadence));
    }

    [Fact]
    public void Pack_PageNamesFollowTheNamingRuleAndAreListedPerVariant()
    {
        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, DefaultSpecs, AllScales).ExitCode);

        var atlas = ReadAtlas(ws);
        foreach (var variant in atlas.Variants)
        {
            for (var p = 0; p < variant.Pages.Count; p++)
            {
                Assert.Equal(ToonAtlasNaming.PageFileName(Context, variant.Scale, p), variant.Pages[p].File);
                Assert.True(File.Exists(Path.Combine(ws.Out, variant.Pages[p].File)));
            }
        }

        Assert.Contains($"{Context}@1.5x_0.png", atlas.Variants[1].Pages[0].File, StringComparison.Ordinal);
        var files = Directory.GetFiles(ws.Out).Select(static f => Path.GetFileName(f)).Order(StringComparer.Ordinal).ToList();
        var expected = atlas.Variants.SelectMany(static v => v.Pages.Select(static p => p.File)).Append(Context + ".atlas.json").Order(StringComparer.Ordinal).ToList();
        Assert.Equal(expected, files);
    }

    [Fact]
    public void Pack_NonIntegerScaleRounding_Uses63x63AtOnePointFiveAs95()
    {
        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, DefaultSpecs, AllScales).ExitCode);

        var atlas = ReadAtlas(ws);
        Assert.True(atlas.TryGetRect("odd_63", 1.5f, out var odd));
        Assert.Equal((95, 95), (odd.Width, odd.Height));
        Assert.True(atlas.TryGetRect("dot_1x1", 1.5f, out var dot));
        Assert.Equal((2, 2), (dot.Width, dot.Height));
        Assert.True(atlas.TryGetRect("dot_1x1", 1f, out var dot1));
        Assert.Equal((1, 1), (dot1.Width, dot1.Height));
        Assert.True(atlas.TryGetRect("strip_17x5", 1.5f, out var strip));
        Assert.Equal((26, 8), (strip.Width, strip.Height));
    }

    [Fact]
    public void Pack_PagesAreStraightAlpha_HalfTransparentPixelsKeepTheirOriginalColor()
    {
        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, DefaultSpecs, [1f]).ExitCode);

        var atlas = ReadAtlas(ws);
        Assert.True(atlas.TryGetRect("coin_00", 1f, out var rect));
        var page = ReadPage(ws, atlas.Variants[0].Pages[rect.Page].File);
        var source = CreateArt("coin_00", 64, 64);

        // Pixel de borda com alfa 128: a cor RGB não pode ter sido pré-multiplicada (nem a página gravada pré-multiplicada).
        var edge = source.GetPixel(10, 0);
        Assert.Equal((byte)128, edge.A);
        Assert.Equal(edge, page.GetPixel(rect.X + 10, rect.Y));
        Assert.True(edge.R > 64, "a cor de teste precisa ser clara o bastante para a pré-multiplicação ser detectável.");
    }

    [Fact]
    public void Pack_AlphaBleed_FullyTransparentPixelsTakeTheNearestOpaqueColorButKeepAlphaZero()
    {
        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, DefaultSpecs, [1f]).ExitCode);

        var atlas = ReadAtlas(ws);
        Assert.True(atlas.TryGetRect("coin_00", 1f, out var rect));
        var page = ReadPage(ws, atlas.Variants[0].Pages[rect.Page].File);
        var source = CreateArt("coin_00", 64, 64);

        Assert.Equal(new Rgba8(9, 99, 199, 0), source.GetPixel(32, 32)); // furo no centro: lixo de cor com alfa 0
        var hole = page.GetPixel(rect.X + 32, rect.Y + 32);
        Assert.Equal((byte)0, hole.A);
        Assert.NotEqual(new Rgba8(9, 99, 199, 0), hole);
        var neighbours = new[] { source.GetPixel(31, 32), source.GetPixel(33, 32), source.GetPixel(32, 31), source.GetPixel(32, 33) };
        Assert.Contains(neighbours, n => n.R == hole.R && n.G == hole.G && n.B == hole.B);

        var corner = page.GetPixel(rect.X, rect.Y);
        Assert.Equal((byte)0, corner.A);
        Assert.NotEqual(new Rgba8(9, 99, 199, 0), corner);
    }

    [Fact]
    public void Pack_OneByOneDrawing_IsExtrudedIntoA3x3Footprint()
    {
        using var ws = new TempWorkspace();
        var specs = new[] { new Spec("dot_1x1", 1, 1) };
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, specs, [1f]).ExitCode);

        var atlas = ReadAtlas(ws);
        Assert.True(atlas.TryGetRect("dot_1x1", 1f, out var rect));
        Assert.Equal((1, 1), (rect.Width, rect.Height));
        var page = ReadPage(ws, atlas.Variants[0].Pages[0].File);
        var pixel = CreateArt("dot_1x1", 1, 1).GetPixel(0, 0);
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
                Assert.Equal(pixel, page.GetPixel(rect.X + dx, rect.Y + dy));
        }

        VerifyAtlasPixels(ws, specs, atlas);
    }

    [Fact]
    public void Pack_IsDeterministic_TwoRunsProduceByteIdenticalOutputs()
    {
        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, DefaultSpecs, AllScales).ExitCode);
        var first = Snapshot(ws.Out);

        Directory.Delete(ws.Out, recursive: true);
        Assert.Equal(AtlasPackerCli.ExitOk, RunPack(ws).ExitCode);
        AssertSameSnapshot(first, Snapshot(ws.Out));

        // Rodar de novo sobre a saída existente (sobrescrita) também não muda nada.
        Assert.Equal(AtlasPackerCli.ExitOk, RunPack(ws).ExitCode);
        AssertSameSnapshot(first, Snapshot(ws.Out));
    }

    [Fact]
    public void Pack_JobWithBomAndComments_IsAccepted()
    {
        using var ws = new TempWorkspace();
        WriteExports(ws, DefaultSpecs, 1f);
        var json = BuildJob(DefaultSpecs).ToJson();
        File.WriteAllText(ws.JobPath, "// job de teste\n" + json, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitOk, run.ExitCode);
        VerifyAtlasPixels(ws, DefaultSpecs, ReadAtlas(ws));
    }

    [Fact]
    public void Pack_CreatesTheOutputDirectory_AndReportsSummaryInPortuguese()
    {
        using var ws = new TempWorkspace();
        var run = Pack(ws, DefaultSpecs, [1f, 2f]);

        Assert.Equal(AtlasPackerCli.ExitOk, run.ExitCode);
        Assert.True(Directory.Exists(ws.Out));
        Assert.Contains("empacotado", run.Output, StringComparison.Ordinal);
        Assert.Contains("6 desenho(s)", run.Output, StringComparison.Ordinal);
        Assert.Contains("1x:", run.Output, StringComparison.Ordinal);
        Assert.Contains("2x:", run.Output, StringComparison.Ordinal);
        Assert.Contains(Context + ".atlas.json", run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Pack_ThenValidate_PassesShallowAndDeep()
    {
        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, DefaultSpecs, AllScales).ExitCode);

        var shallow = Run("validate", "--atlas", AtlasPath(ws));
        var deep = Run("validate", "--atlas", AtlasPath(ws), "--deep");

        Assert.Equal(AtlasPackerCli.ExitOk, shallow.ExitCode);
        Assert.Contains("válido", shallow.Output, StringComparison.Ordinal);
        Assert.Equal(AtlasPackerCli.ExitOk, deep.ExitCode);
        Assert.Contains("profunda", deep.Output, StringComparison.Ordinal);
        Assert.Equal(string.Empty, deep.Error);
    }

    // ───────────────────────────── Várias páginas ─────────────────────────────

    [Fact]
    public void Pack_SmallMaxPage_SplitsIntoSeveralPagesWithinTheLimit()
    {
        using var ws = new TempWorkspace();
        var specs = Enumerable.Range(0, 14).Select(static i => new Spec($"tile_{i:00}", 20 + i, 18)).ToArray();
        var run = Pack(ws, specs, [1f], "--max-page", "64");

        Assert.Equal(AtlasPackerCli.ExitOk, run.ExitCode);
        var atlas = ReadAtlas(ws);
        var pages = atlas.Variants[0].Pages;
        Assert.True(pages.Count > 1, "com --max-page 64 era esperado mais de uma página");
        Assert.All(pages, page => Assert.True(page.Width <= 64 && page.Height <= 64));
        Assert.Equal(Enumerable.Range(0, pages.Count).Select(i => $"{Context}@1x_{i}.png"), pages.Select(static p => p.File));
        Assert.True(atlas.Drawings.Select(static d => d.Rects[0].Page).Distinct().Count() > 1);
        VerifyAtlasPixels(ws, specs, atlas);
        Assert.Equal(AtlasPackerCli.ExitOk, Run("validate", "--atlas", AtlasPath(ws), "--deep").ExitCode);
    }

    [Fact]
    public void Pack_MultipageAtSeveralScales_StaysDeterministicAndValid()
    {
        using var ws = new TempWorkspace();
        var specs = Enumerable.Range(0, 10).Select(static i => new Spec($"tile_{i:00}", 24, 20 + i)).ToArray();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, specs, [1f, 1.5f, 2f], "--max-page", "128").ExitCode);
        var first = Snapshot(ws.Out);

        var atlas = ReadAtlas(ws);
        VerifyAtlasPixels(ws, specs, atlas);
        Assert.Equal(AtlasPackerCli.ExitOk, RunPack(ws, "--max-page", "128").ExitCode);
        AssertSameSnapshot(first, Snapshot(ws.Out));
    }

    [Fact]
    public void Pack_DrawingLargerThanTheMaxPage_FailsNamingTheDrawing()
    {
        using var ws = new TempWorkspace();
        var run = Pack(ws, [new Spec("huge_art", 100, 100)], [1f], "--max-page", "64");

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("huge_art", run.Error, StringComparison.Ordinal);
        Assert.Contains("--max-page 64", run.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(ws.Out) && Directory.GetFiles(ws.Out).Length > 0);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("4097")]
    [InlineData("abc")]
    public void Pack_MaxPageOutOfRange_IsAUsageError(string value)
    {
        using var ws = new TempWorkspace();
        var run = Pack(ws, DefaultSpecs, [1f], "--max-page", value);

        Assert.Equal(AtlasPackerCli.ExitUsage, run.ExitCode);
        Assert.Contains("--max-page", run.Error, StringComparison.Ordinal);
    }
}
