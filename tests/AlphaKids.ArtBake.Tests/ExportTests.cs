using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake.Tests;

/// <summary>Opções de linha de comando, caminhos de exportação, folhas de contato e nomes de quadros.</summary>
public class ExportTests
{
    private static readonly BakeOption[] Specs =
    [
        new("id", "ID.", "id", Required: true),
        new("frames", "Quadros.", "n"),
        new("no-review", "Sem folhas."),
    ];

    // ───────────────────────────── BakeOptions ─────────────────────────────

    [Fact]
    public void BakeOptions_Parse_AcceptsSpaceAndEqualsForms_AndFlags()
    {
        var options = BakeOptions.Parse(["--id", "x", "--frames=12", "--no-review"], Specs);

        Assert.Equal("x", options.GetRequiredValue("id"));
        Assert.Equal(12, options.GetInt32("frames", 8, 2, 64));
        Assert.True(options.Has("no-review"));
        Assert.Null(options.GetValue("no-review"));
        Assert.False(options.Has("zzz"));
    }

    [Fact]
    public void BakeOptions_GetInt32_UsesTheDefaultAndRejectsBadNumbers()
    {
        var absent = BakeOptions.Parse(["--id", "x"], Specs);
        Assert.Equal(8, absent.GetInt32("frames", 8, 2, 64));

        foreach (var bad in new[] { "abc", "1", "65", "8.5", "٣" })
        {
            var options = BakeOptions.Parse(["--id", "x", "--frames", bad], Specs);
            Assert.Throws<BakeUsageException>(() => options.GetInt32("frames", 8, 2, 64));
        }
    }

    [Theory]
    [InlineData("--frames", "8")] // falta --id
    [InlineData("--id")] // sem valor
    [InlineData("--id", "--frames", "8")] // valor é outra opção
    [InlineData("--id", "x", "--id", "y")] // repetida
    [InlineData("--id", "x", "--desconhecida", "1")]
    [InlineData("--id", "x", "solto")]
    [InlineData("--id", "x", "--no-review=1")]
    [InlineData("--id=")]
    [InlineData("--id", "x", "--")]
    public void BakeOptions_Parse_RejectsMalformedCommandLines(params string[] args)
    {
        Assert.Throws<BakeUsageException>(() => BakeOptions.Parse(args, Specs));
    }

    [Fact]
    public void BakeOptions_FormatUsage_ListsSyntaxAndEveryOption()
    {
        var usage = BakeOptions.FormatUsage("glint", "Resumo.", Specs);

        Assert.StartsWith("Uso: AlphaKids.ArtBake glint --id <id> [--frames <n>] [--no-review]", usage, StringComparison.Ordinal);
        Assert.Contains("Opções:", usage, StringComparison.Ordinal);
        Assert.Contains("Resumo.", usage, StringComparison.Ordinal);
    }

    // ───────────────────────────── ExportFiles ─────────────────────────────

    [Theory]
    [InlineData(1f, "1x", "prop_x_00@1x.png")]
    [InlineData(1.5f, "1.5x", "prop_x_00@1.5x.png")]
    [InlineData(2f, "2x", "prop_x_00@2x.png")]
    [InlineData(3f, "3x", "prop_x_00@3x.png")]
    public void ExportFiles_DrawingPath_FollowsThePackerLayout(float scale, string folder, string file)
    {
        var path = ExportFiles.DrawingPath("exp", "prop_x_00", scale);

        Assert.Equal(Path.Combine("exp", folder, file), path);
        Assert.Equal(file, ToonAtlasNaming.ExportFileName("prop_x_00", scale));
    }

    [Fact]
    public void ExportFiles_Scales_AreTheFourPipelineVariants()
    {
        Assert.Equal([1f, 1.5f, 2f, 3f], ExportFiles.Scales);
    }

    [Fact]
    public void ExportFiles_DrawingPath_RejectsIdsThatCouldEscapeTheFolder()
    {
        Assert.Throws<ArgumentException>(static () => ExportFiles.DrawingPath("exp", "../fora", 1f));
        Assert.Throws<ArgumentException>(static () => ExportFiles.DrawingPath("exp", "a/b", 1f));
        Assert.Throws<ArgumentException>(static () => ExportFiles.DrawingPath("exp", "A", 1f));
        Assert.Throws<ArgumentOutOfRangeException>(static () => ExportFiles.DrawingPath("exp", "ok", 0f));
    }

    [Fact]
    public void ExportFiles_WriteDrawing_RoundTripsThroughThePngCodec_AndLeavesNoTempFile()
    {
        using var temp = new TempDir();
        var image = PngImage.CreateFilled(5, 3, new Rgba8(10, 20, 30, 200));

        var path = ExportFiles.WriteDrawing(temp.Path, "prop_x_00", 1.5f, image);
        var again = ExportFiles.WriteDrawing(temp.Path, "prop_x_00", 1.5f, image); // sobrescreve

        Assert.Equal(path, again);
        Assert.True(File.Exists(path));
        Assert.True(PngCodec.Decode(File.ReadAllBytes(path)).PixelsEqual(image));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp"));
    }

    [Fact]
    public void ExportFiles_ReviewFolder_IsNotAScaleFolderSoThePackerIgnoresIt()
    {
        Assert.Equal(Path.Combine("exp", "_review"), ExportFiles.ReviewDirectory("exp"));
        Assert.False(ToonAtlasNaming.TryParseScale(ExportFiles.ReviewFolderName, out _));
        Assert.DoesNotContain(ExportFiles.Scales, scale => ExportFiles.ReviewFolderName == ToonAtlasNaming.ScaleText(scale) + "x");
    }

    // ───────────────────────────── FrameId ─────────────────────────────

    [Fact]
    public void FrameId_UsesTwoDigitsAndRejectsInvalidAssetIds()
    {
        Assert.Equal("prop_star_coin_00", AssetExporter.FrameId("prop_star_coin", 0));
        Assert.Equal("prop_star_coin_07", AssetExporter.FrameId("prop_star_coin", 7));
        Assert.Equal("a_63", AssetExporter.FrameId("a", 63));
        Assert.Equal("a_100", AssetExporter.FrameId("a", 100));
        Assert.Throws<ArgumentException>(static () => AssetExporter.FrameId("Prop", 0));
        Assert.Throws<ArgumentException>(static () => AssetExporter.FrameId("a__b", 0));
        Assert.Throws<ArgumentException>(static () => AssetExporter.FrameId(new string('a', 95), 0)); // _00 estoura os 96 caracteres
        Assert.Throws<ArgumentOutOfRangeException>(static () => AssetExporter.FrameId("a", -1));
    }

    // ───────────────────────────── ContactSheet ─────────────────────────────

    private static PngImage Square(int size, Rgba8 color) => PngImage.CreateFilled(size, size, color);

    [Fact]
    public void ContactSheet_PlacesEveryFrameOnPaperAndOnDark_WithoutDarkFringes()
    {
        var red = new Rgba8(200, 30, 30, 255);
        var half = new Rgba8(200, 30, 30, 128);
        var frames = new[] { Square(4, red), Square(4, half), PngImage.CreateTransparent(4, 4) };

        var sheet = ContactSheet.Compose(frames, includeEvenRow: false);

        var cell = 4 + (2 * ContactSheet.Padding);
        Assert.Equal(cell * 3, sheet.Width);
        Assert.Equal(cell * 2, sheet.Height);
        Assert.Equal(ContactSheet.Paper, sheet.GetPixel(0, 0));
        Assert.Equal(ContactSheet.Dark, sheet.GetPixel(0, cell));
        Assert.Equal(red, sheet.GetPixel(ContactSheet.Padding, ContactSheet.Padding));
        Assert.Equal(red, sheet.GetPixel(ContactSheet.Padding, cell + ContactSheet.Padding));
        Assert.Equal(ContactSheet.Paper, sheet.GetPixel((cell * 2) + ContactSheet.Padding, ContactSheet.Padding)); // quadro vazio

        // Metade do vermelho sobre o papel: mistura linear, jamais mais escura que os dois extremos.
        var blended = sheet.GetPixel(cell + ContactSheet.Padding, ContactSheet.Padding);
        Assert.InRange(blended.R, 200, ContactSheet.Paper.R);
        Assert.InRange(blended.G, 30, ContactSheet.Paper.G);
        Assert.Equal(255, blended.A);
    }

    [Fact]
    public void ContactSheet_EvenRow_ShowsOnlyTheEvenFramesPackedLeft()
    {
        var colors = new[] { new Rgba8(255, 0, 0, 255), new Rgba8(0, 255, 0, 255), new Rgba8(0, 0, 255, 255), new Rgba8(255, 255, 0, 255) };
        var frames = colors.Select(static c => Square(2, c)).ToArray();

        var sheet = ContactSheet.Compose(frames, includeEvenRow: true);

        var cell = 2 + (2 * ContactSheet.Padding);
        Assert.Equal(cell * 3, sheet.Height);
        Assert.Equal(colors[0], sheet.GetPixel(ContactSheet.Padding, (cell * 2) + ContactSheet.Padding));
        Assert.Equal(colors[2], sheet.GetPixel(cell + ContactSheet.Padding, (cell * 2) + ContactSheet.Padding));
        Assert.Equal(ContactSheet.Paper, sheet.GetPixel((cell * 2) + ContactSheet.Padding, (cell * 2) + ContactSheet.Padding));
    }

    [Fact]
    public void ContactSheet_Magnify_EnlargesByNearestNeighbour()
    {
        var frame = PngImage.CreateTransparent(2, 2);
        frame.SetPixel(0, 0, new Rgba8(255, 0, 0, 255));
        frame.SetPixel(1, 1, new Rgba8(0, 0, 255, 255));

        var sheet = ContactSheet.Compose([frame], includeEvenRow: false, magnify: 3);

        var pad = ContactSheet.Padding;
        Assert.Equal((6 + (2 * pad)), sheet.Width);
        Assert.Equal(new Rgba8(255, 0, 0, 255), sheet.GetPixel(pad + 2, pad + 2));
        Assert.Equal(new Rgba8(0, 0, 255, 255), sheet.GetPixel(pad + 3, pad + 3));
        Assert.Equal(ContactSheet.Paper, sheet.GetPixel(pad + 3, pad));
    }

    [Fact]
    public void ContactSheet_RejectsEmptyOrMismatchedFrames()
    {
        Assert.Throws<ArgumentException>(static () => ContactSheet.Compose([], false));
        Assert.Throws<ArgumentException>(static () => ContactSheet.Compose([Square(2, default), Square(3, default)], false));
        Assert.Throws<ArgumentOutOfRangeException>(static () => ContactSheet.Compose([Square(2, default)], false, 0));
    }

    // ───────────────────────────── AssetExporter ─────────────────────────────

    [Fact]
    public void AssetExporter_WriteFiles_WritesEveryScaleFrameAndTheReviewSheets()
    {
        using var temp = new TempDir();
        var asset = Glint.GlintBaker.Bake("vfx_star_glint", new Glint.GlintSettings(16, 4));

        var files = AssetExporter.WriteFiles(asset, temp.Path, writeReview: true);

        Assert.Equal(16 + 4 + 1, files.Count); // 4 escalas × 4 quadros + 4 folhas + 1 ampliada do 1×
        foreach (var scale in ExportFiles.Scales)
        {
            foreach (var drawing in asset.Drawings)
                Assert.True(File.Exists(ExportFiles.DrawingPath(temp.Path, drawing.Id, scale)));

            Assert.True(File.Exists(Path.Combine(ExportFiles.ReviewDirectory(temp.Path), $"vfx_star_glint_sheet@{ToonAtlasNaming.ScaleText(scale)}x.png")));
        }

        Assert.True(File.Exists(Path.Combine(ExportFiles.ReviewDirectory(temp.Path), "vfx_star_glint_sheet@1x_zoom4.png")));
    }

    [Fact]
    public void AssetExporter_WriteFiles_WithoutReview_SkipsTheReviewFolder()
    {
        using var temp = new TempDir();
        var asset = Glint.GlintBaker.Bake("vfx_star_glint", new Glint.GlintSettings(16, 4));

        var files = AssetExporter.WriteFiles(asset, temp.Path, writeReview: false);

        Assert.Equal(16, files.Count);
        Assert.False(Directory.Exists(ExportFiles.ReviewDirectory(temp.Path)));
    }
}
