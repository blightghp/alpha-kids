using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;
using static AlphaKids.Tools.Tests.PackTestKit;

namespace AlphaKids.Tools.Tests;

/// <summary>Verbo <c>validate</c>: caminho feliz e cada classe de falha (rápida e <c>--deep</c>).</summary>
public sealed class PackValidateTests
{
    private static TempWorkspace PackedWorkspace(IReadOnlyList<Spec>? specs = null, float[]? scales = null)
    {
        var ws = new TempWorkspace();
        var run = Pack(ws, specs ?? DefaultSpecs, scales ?? [1f, 2f]);
        Assert.Equal(AtlasPackerCli.ExitOk, run.ExitCode);
        return ws;
    }

    private static CliRun Validate(TempWorkspace ws, bool deep = false) =>
        deep ? Run("validate", "--atlas", AtlasPath(ws), "--deep") : Run("validate", "--atlas", AtlasPath(ws));

    private static void Tamper(TempWorkspace ws, Func<ToonAtlasDocument, ToonAtlasDocument> edit) =>
        File.WriteAllText(AtlasPath(ws), edit(ReadAtlas(ws)).ToJson());

    private static ToonAtlasRect RectOf(ToonAtlasDocument atlas, string id, float scale)
    {
        Assert.True(atlas.TryGetRect(id, scale, out var rect));
        return rect;
    }

    private static void EditPage(TempWorkspace ws, string file, Action<PngImage> edit)
    {
        var page = ReadPage(ws, file);
        edit(page);
        File.WriteAllBytes(Path.Combine(ws.Out, file), PngCodec.Encode(page));
    }

    // ───────────────────────────── Caminho feliz ─────────────────────────────

    [Fact]
    public void Validate_FreshlyPackedAtlas_PassesQuickAndDeep()
    {
        using var ws = PackedWorkspace();

        var quick = Validate(ws);
        var deep = Validate(ws, deep: true);

        Assert.Equal(AtlasPackerCli.ExitOk, quick.ExitCode);
        Assert.Contains($"Atlas '{Context}' válido", quick.Output, StringComparison.Ordinal);
        Assert.Contains("6 desenho(s)", quick.Output, StringComparison.Ordinal);
        Assert.Contains("1x (", quick.Output, StringComparison.Ordinal);
        Assert.Equal(AtlasPackerCli.ExitOk, deep.ExitCode);
        Assert.Equal(string.Empty, deep.Error);
    }

    [Fact]
    public void Validate_MultipageAtlas_PassesDeep()
    {
        var specs = Enumerable.Range(0, 12).Select(static i => new Spec($"tile_{i:00}", 22, 19 + i)).ToArray();
        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, specs, [1f, 1.5f], "--max-page", "64").ExitCode);

        Assert.True(ReadAtlas(ws).Variants.All(static v => v.Pages.Count > 1));
        Assert.Equal(AtlasPackerCli.ExitOk, Validate(ws, deep: true).ExitCode);
    }

    // ───────────────────────────── Falhas rápidas ─────────────────────────────

    [Fact]
    public void Validate_MissingAtlasFile_Fails()
    {
        using var ws = new TempWorkspace();
        var run = Run("validate", "--atlas", ws.Combine("nada.atlas.json"));

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("não encontrado", run.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{ isso não é json")]
    [InlineData("")]
    public void Validate_BrokenJson_FailsWithAMessage(string text)
    {
        using var ws = PackedWorkspace();
        File.WriteAllText(AtlasPath(ws), text);

        var run = Validate(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("é inválido", run.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_MissingPage_FailsNamingThePage()
    {
        using var ws = PackedWorkspace();
        var page = ReadAtlas(ws).Variants[1].Pages[0].File;
        File.Delete(Path.Combine(ws.Out, page));

        var run = Validate(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains(page, run.Error, StringComparison.Ordinal);
        Assert.Contains("não encontrada", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_PageWithADifferentSize_FailsWithBothSizes()
    {
        using var ws = PackedWorkspace();
        var declared = ReadAtlas(ws).Variants[0].Pages[0];
        File.WriteAllBytes(Path.Combine(ws.Out, declared.File), PngCodec.Encode(PngImage.CreateTransparent(declared.Width + 1, declared.Height)));

        var run = Validate(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains($"{declared.Width + 1}x{declared.Height}", run.Error, StringComparison.Ordinal);
        Assert.Contains($"{declared.Width}x{declared.Height}", run.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Validate_CorruptPagePng_Fails(bool deep)
    {
        using var ws = PackedWorkspace();
        var page = ReadAtlas(ws).Variants[0].Pages[0].File;
        File.WriteAllText(Path.Combine(ws.Out, page), "lixo que não é PNG");

        var run = Validate(ws, deep);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains(page, run.Error, StringComparison.Ordinal);
        Assert.Contains("corrompido", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_PngWithValidHeaderButTruncatedData_PassesQuickAndFailsDeep()
    {
        using var ws = PackedWorkspace();
        var page = ReadAtlas(ws).Variants[0].Pages[0].File;
        var path = Path.Combine(ws.Out, page);
        File.WriteAllBytes(path, File.ReadAllBytes(path).AsSpan(0, PngCodec.HeaderBytes + 10).ToArray());

        Assert.Equal(AtlasPackerCli.ExitOk, Validate(ws).ExitCode);
        var deep = Validate(ws, deep: true);
        Assert.Equal(AtlasPackerCli.ExitFailure, deep.ExitCode);
        Assert.Contains("não decodifica", deep.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_OverlappingRectsAfterTampering_Fails()
    {
        using var ws = PackedWorkspace();
        Tamper(ws, atlas =>
        {
            var a = RectOf(atlas, "coin_00", 1f);
            return atlas with
            {
                Drawings = atlas.Drawings.Select(d => d.Id != "coin_01"
                    ? d
                    : d with { Rects = d.Rects.Select(r => r.Scale == 1f ? r with { Page = a.Page, X = a.X + 3, Y = a.Y + 3 } : r).ToList() }).ToList(),
            };
        });

        var run = Validate(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("se sobrepõem", run.Error, StringComparison.Ordinal);
        Assert.Contains("coin_00", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_RectWithTheWrongScaledSize_Fails()
    {
        using var ws = PackedWorkspace();
        Tamper(ws, atlas => atlas with
        {
            Drawings = atlas.Drawings.Select(d => d.Id != "odd_63"
                ? d
                : d with { Rects = d.Rects.Select(r => r.Scale == 2f ? r with { Width = r.Width - 1 } : r).ToList() }).ToList(),
        });

        var run = Validate(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("esperado 126x126", run.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("../escape.png")]
    [InlineData("..\\escape.png")]
    [InlineData("sub/page.png")]
    [InlineData("C:\\Windows\\win.ini")]
    public void Validate_PageNameWithTraversal_IsReportedWithoutTouchingTheDisk(string file)
    {
        using var ws = PackedWorkspace();
        File.WriteAllBytes(ws.Combine("escape.png"), PngCodec.Encode(PngImage.CreateTransparent(4, 4)));
        Tamper(ws, atlas => atlas with
        {
            Variants = atlas.Variants.Select((v, i) => i == 0 ? v with { Pages = v.Pages.Select(p => p with { File = file }).ToList() } : v).ToList(),
        });

        var run = Validate(ws, deep: true);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("inválido", run.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("não encontrada", run.Error, StringComparison.Ordinal); // nem tentou procurar o arquivo
    }

    [Fact]
    public void Validate_WithoutScaleOne_Fails()
    {
        using var ws = PackedWorkspace();
        Tamper(ws, atlas => atlas with
        {
            Variants = atlas.Variants.Skip(1).ToList(),
            Drawings = atlas.Drawings.Select(d => d with { Rects = d.Rects.Where(static r => r.Scale != 1f).ToList() }).ToList(),
        });

        var run = Validate(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("1x", run.Error, StringComparison.Ordinal);
    }

    // ───────────────────────────── --deep ─────────────────────────────

    [Fact]
    public void Validate_Deep_FlagsAnExtrusionPixelThatDiffersFromTheEdge()
    {
        using var ws = PackedWorkspace();
        var atlas = ReadAtlas(ws);
        var rect = RectOf(atlas, "glint_00", 1f);
        var file = atlas.Variants[0].Pages[rect.Page].File;
        EditPage(ws, file, page => page.SetPixel(rect.X + 5, rect.Y - 1, new Rgba8(1, 2, 3, 255)));

        Assert.Equal(AtlasPackerCli.ExitOk, Validate(ws).ExitCode); // a verificação rápida não olha os pixels
        var deep = Validate(ws, deep: true);

        Assert.Equal(AtlasPackerCli.ExitFailure, deep.ExitCode);
        Assert.Contains("glint_00", deep.Error, StringComparison.Ordinal);
        Assert.Contains("extrusão", deep.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_Deep_FlagsACornerExtrusionPixel()
    {
        using var ws = PackedWorkspace();
        var atlas = ReadAtlas(ws);
        var rect = RectOf(atlas, "coin_00", 2f);
        var file = atlas.Variants[1].Pages[rect.Page].File;
        EditPage(ws, file, page => page.SetPixel(rect.X + rect.Width, rect.Y + rect.Height, new Rgba8(250, 250, 250, 250)));

        var deep = Validate(ws, deep: true);

        Assert.Equal(AtlasPackerCli.ExitFailure, deep.ExitCode);
        Assert.Contains("extrusão", deep.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_Deep_FlagsANonTransparentMarginPixel()
    {
        using var ws = PackedWorkspace();
        var atlas = ReadAtlas(ws);
        var rect = RectOf(atlas, "coin_00", 1f);
        var file = atlas.Variants[0].Pages[rect.Page].File;
        // 2 px além da região = 1 px além da extrusão = primeiro pixel da margem (margem 1x = 2 px).
        EditPage(ws, file, page => page.SetPixel(rect.X + (rect.Width / 2), rect.Y - 2, new Rgba8(0, 0, 0, 1)));

        Assert.Equal(AtlasPackerCli.ExitOk, Validate(ws).ExitCode);
        var deep = Validate(ws, deep: true);

        Assert.Equal(AtlasPackerCli.ExitFailure, deep.ExitCode);
        Assert.Contains("margem", deep.Error, StringComparison.Ordinal);
        Assert.Contains("coin_00", deep.Error, StringComparison.Ordinal);
    }

    public static TheoryData<float, string> ExtrusionSides()
    {
        var data = new TheoryData<float, string>();
        foreach (var scale in new[] { 1f, 2f, 3f })
        {
            foreach (var side in new[] { "left", "right", "top", "bottom" })
                data.Add(scale, side);
        }

        return data;
    }

    /// <summary>Um pixel do anel de extrusão no meio de cada lado (nunca um canto): cada lado precisa ser verificado.</summary>
    [Theory]
    [MemberData(nameof(ExtrusionSides))]
    public void Validate_Deep_FlagsATamperedPixelOnEachSideOfTheExtrusionRing(float scale, string side)
    {
        using var ws = PackedWorkspace(scales: [1f, 2f, 3f]);
        var atlas = ReadAtlas(ws);
        var rect = RectOf(atlas, "coin_00", scale);
        var file = atlas.Variants.First(v => v.Scale == scale).Pages[rect.Page].File;
        var (x, y) = side switch
        {
            "left" => (rect.X - 1, rect.Y + (rect.Height / 2)),
            "right" => (rect.X + rect.Width, rect.Y + (rect.Height / 2)),
            "top" => (rect.X + (rect.Width / 3), rect.Y - 1),
            _ => (rect.X + (rect.Width / 3), rect.Y + rect.Height),
        };
        EditPage(ws, file, page => page.SetPixel(x, y, new Rgba8(1, 2, 3, 77)));

        var deep = Validate(ws, deep: true);

        Assert.Equal(AtlasPackerCli.ExitFailure, deep.ExitCode);
        Assert.Contains("desenho 'coin_00': a extrusão", deep.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("margem", deep.Error, StringComparison.Ordinal);
    }

    public static TheoryData<float, string, bool> MarginPixels()
    {
        var data = new TheoryData<float, string, bool>();
        foreach (var scale in new[] { 1f, 2f, 3f })
        {
            foreach (var side in new[] { "left", "right", "top", "bottom", "corner" })
            {
                data.Add(scale, side, false); // 1 px além da extrusão
                data.Add(scale, side, true); // o último pixel da margem (a `ceil(2 × escala)` px da pegada)
            }
        }

        return data;
    }

    /// <summary>Um pixel da margem em cada lado, junto da pegada e no limite externo do anel (margem 2, 4 e 6 px).</summary>
    [Theory]
    [MemberData(nameof(MarginPixels))]
    public void Validate_Deep_FlagsATamperedPixelOnEachSideOfTheMarginRing(float scale, string side, bool outermost)
    {
        using var ws = PackedWorkspace(scales: [1f, 2f, 3f]);
        var atlas = ReadAtlas(ws);
        var rect = RectOf(atlas, "coin_00", scale);
        var file = atlas.Variants.First(v => v.Scale == scale).Pages[rect.Page].File;
        var margin = AtlasJobPacker.MarginFor(scale);
        var d = outermost ? margin : 1; // distância à pegada (região + extrusão de 1 px)
        var left = rect.X - 1 - d;
        var right = rect.X + rect.Width + d;
        var top = rect.Y - 1 - d;
        var bottom = rect.Y + rect.Height + d;
        var midX = rect.X + (rect.Width / 2);
        var midY = rect.Y + (rect.Height / 2);
        var (x, y) = side switch
        {
            "left" => (left, midY),
            "right" => (right, midY),
            "top" => (midX, top),
            "bottom" => (midX, bottom),
            _ => (right, bottom),
        };
        EditPage(ws, file, page => page.SetPixel(x, y, new Rgba8(0, 0, 0, 1)));

        Assert.Equal(AtlasPackerCli.ExitOk, Validate(ws).ExitCode);
        var deep = Validate(ws, deep: true);

        Assert.Equal(AtlasPackerCli.ExitFailure, deep.ExitCode);
        Assert.Contains($"a margem de {margin} px não é transparente em ({x}, {y})", deep.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_Deep_FlagsAnEmptyRegion()
    {
        using var ws = PackedWorkspace();
        var atlas = ReadAtlas(ws);
        var rect = RectOf(atlas, "coin_01", 1f);
        var file = atlas.Variants[0].Pages[rect.Page].File;
        EditPage(ws, file, page =>
        {
            // Zera a pegada inteira (região + extrusão): a extrusão continua coerente, mas a região fica vazia.
            for (var y = rect.Y - 1; y <= rect.Y + rect.Height; y++)
            {
                for (var x = rect.X - 1; x <= rect.X + rect.Width; x++)
                    page.SetPixel(x, y, Rgba8.Transparent);
            }
        });

        Assert.Equal(AtlasPackerCli.ExitOk, Validate(ws).ExitCode);
        var deep = Validate(ws, deep: true);

        Assert.Equal(AtlasPackerCli.ExitFailure, deep.ExitCode);
        Assert.Contains("região vazia", deep.Error, StringComparison.Ordinal);
        Assert.Contains("coin_01", deep.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_Deep_ReportsEveryProblemAcrossRects()
    {
        using var ws = PackedWorkspace();
        var atlas = ReadAtlas(ws);
        var first = RectOf(atlas, "coin_00", 1f);
        var second = RectOf(atlas, "glint_00", 1f);
        Assert.Equal(first.Page, second.Page);
        EditPage(ws, atlas.Variants[0].Pages[first.Page].File, page =>
        {
            page.SetPixel(first.X + 4, first.Y - 1, new Rgba8(1, 2, 3, 255));
            page.SetPixel(second.X + 4, second.Y + second.Height + 2, new Rgba8(0, 0, 0, 9));
        });

        var deep = Validate(ws, deep: true);

        Assert.Equal(AtlasPackerCli.ExitFailure, deep.ExitCode);
        Assert.Contains("coin_00", deep.Error, StringComparison.Ordinal);
        Assert.Contains("glint_00", deep.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("(1 problema(s))", deep.Error, StringComparison.Ordinal); // um pixel de vão pertence à margem de duas pegadas
    }

    [Fact]
    public void Validate_MissingOption_IsAUsageError()
    {
        var run = Run("validate");

        Assert.Equal(AtlasPackerCli.ExitUsage, run.ExitCode);
        Assert.Contains("--atlas", run.Error, StringComparison.Ordinal);
    }
}
