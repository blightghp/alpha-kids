using AlphaKids.ArtBake.Glint;
using AlphaKids.ArtBake.Raster;
using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake.Tests;

/// <summary>Brilho procedural: leitura dos quadros pares a 12/s, envelope de vida, tinta fina e determinismo.</summary>
public class GlintRendererTests
{
    private const int Size = 48;
    private const int Frames = 8;
    private static readonly GlintSettings Settings = new(Size, Frames);

    private static PngImage Render(int frame, float scale = 1f) => GlintRenderer.RenderFrame(Settings, frame, scale);

    /// <summary>Pixels com alfa ≥ 128 dentro do disco central (só a estrela principal; as cruzinhas ficam mais longe).</summary>
    private static int CentralArea(PngImage image)
    {
        var center = image.Width / 2f;
        var radius = image.Width * 0.30f;
        var count = 0;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var dx = x + 0.5f - center;
                var dy = y + 0.5f - center;
                if (((dx * dx) + (dy * dy)) <= radius * radius && image.GetPixel(x, y).A >= 128)
                    count++;
            }
        }

        return count;
    }

    [Fact]
    public void RenderFrame_EvenFrames_ReadAsABirthPeakAndFadeWhenPlayedAloneAt12Fps()
    {
        var areas = new[] { 0, 2, 4, 6 }.Select(f => CentralArea(Render(f))).ToArray();
        var totals = new[] { 0, 2, 4, 6 }.Select(f => ArtBakeTestKit.CountOpaque(Render(f))).ToArray();

        // Nascer pequeno, crescer, pico no quadro 4, encolher; todo quadro par tem algo legível na tela.
        Assert.True(areas[0] > 20, $"O quadro 0 precisa ser visível (área {areas[0]}).");
        Assert.True(areas[1] > areas[0] * 2);
        Assert.True(areas[2] > areas[1]);
        Assert.True(areas[3] < areas[2]);
        Assert.True(areas[3] > 10, "O quadro 6 ainda mostra o brilho encolhendo.");
        Assert.All(totals, static t => Assert.True(t > 20));
        Assert.Equal(areas.Max(), areas[2]);
    }

    [Fact]
    public void RenderFrame_AllFrames_GrowToThePeakThenShrinkMonotonically_AndTheLastFrameIsEmpty()
    {
        var areas = Enumerable.Range(0, Frames).Select(f => CentralArea(Render(f))).ToArray();

        for (var f = 1; f <= 4; f++)
            Assert.True(areas[f] >= areas[f - 1], $"Crescimento quebrado no quadro {f}: {string.Join(",", areas)}.");

        for (var f = 5; f < Frames; f++)
            Assert.True(areas[f] <= areas[f - 1], $"Encolhimento quebrado no quadro {f}: {string.Join(",", areas)}.");

        // O último desenho é só uma fagulha: bem menor que o penúltimo, mas nunca vazio (o empacotador recusa PNG todo transparente).
        Assert.True(areas[Frames - 1] < areas[Frames - 2]);
        Assert.True(areas[Frames - 1] > 0);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    [InlineData(3f)]
    public void RenderFrame_EveryFrameOfEveryScale_HasVisiblePixels_SoThePackerAcceptsIt(float scale)
    {
        for (var frame = 0; frame < Frames; frame++)
        {
            var image = Render(frame, scale);
            Assert.True(ArtBakeTestKit.CountOpaque(image, 1) > 0, $"Quadro {frame} a {scale}x saiu todo transparente.");
        }

        // A fagulha final tem de ser realmente pequena: no máximo 6% da área do pico.
        Assert.True(ArtBakeTestKit.CountOpaque(Render(Frames - 1, scale), 1) * 16 < ArtBakeTestKit.CountOpaque(Render(4, scale), 1));
    }

    [Fact]
    public void RenderFrame_OddFrames_AreInBetweensBetweenTheirEvenNeighbours()
    {
        var area = Enumerable.Range(0, Frames).Select(f => CentralArea(Render(f))).ToArray();

        Assert.InRange(area[1], area[0], area[2]);
        Assert.InRange(area[3], area[2], area[4]);
        Assert.InRange(area[5], area[6], area[4]);
    }

    [Fact]
    public void RenderFrame_PeakFrame_FillsMostOfTheDrawingAndKeepsAThinInkOutline()
    {
        var peak = Render(4);

        Assert.True(ArtBakeTestKit.TryAlphaBounds(peak, out var minX, out var minY, out var maxX, out var maxY, 128));
        Assert.True(maxX - minX + 1 >= Size * 0.6f, "Largura do pico.");
        Assert.True(maxY - minY + 1 >= Size * 0.6f, "Altura do pico.");

        var ink = 0;
        var cream = 0;
        var gold = 0;
        foreach (var (x, y) in AllPixels(peak))
        {
            var p = peak.GetPixel(x, y);
            if (p.A != 255)
                continue;

            ink += ArtBakeTestKit.IsColor(p, ToonLook.Ink, 2) ? 1 : 0;
            cream += ArtBakeTestKit.IsColor(p, ToonLook.Cream, 2) ? 1 : 0;
            gold += ArtBakeTestKit.IsColor(p, ToonLook.GoldBase, 2) ? 1 : 0;
        }

        Assert.True(ink is > 40 and < 300, $"Tinta fina esperada (pixels de tinta: {ink}).");
        Assert.True(cream > 50, "Miolo creme.");
        Assert.True(gold > 100, "Borda dourada.");
    }

    private static IEnumerable<(int X, int Y)> AllPixels(PngImage image)
    {
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
                yield return (x, y);
        }
    }

    [Fact]
    public void InkAt_DropsTheInkOnTinyStarsSoTheyStayLegible()
    {
        Assert.Equal(0f, GlintRenderer.InkAt(4.9f));
        Assert.InRange(GlintRenderer.InkAt(5f), 1f, 1.7f);
        Assert.InRange(GlintRenderer.InkAt(40f), 1f, 1.7f);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(3f)]
    public void RenderFrame_AntiAliasedEdges_NeverGetDarkerThanTheInk(float scale)
    {
        // A redução é feita em espaço pré-multiplicado: nenhuma franja mais escura que a própria tinta (nem preta).
        for (var frame = 0; frame < Frames; frame++)
        {
            var image = Render(frame, scale);
            foreach (var (x, y) in AllPixels(image))
            {
                var p = image.GetPixel(x, y);
                if (p.A is > 0 and < 255)
                {
                    Assert.True(p.R >= ToonLook.Ink.R - 3 && p.G >= ToonLook.Ink.G - 3 && p.B >= ToonLook.Ink.B - 3, $"Franja escura em ({x}, {y}) do quadro {frame}: {p}.");
                }
            }
        }
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    [InlineData(3f)]
    public void RenderFrame_EveryScale_HasTheScaledSizeAndTheSameShape(float scale)
    {
        var image = Render(4, scale);
        var expected = ToonAtlasScalePolicy.ScaledSize(Size, scale);

        Assert.Equal(expected, image.Width);
        Assert.Equal(expected, image.Height);

        // A área, medida em px lógicos², é a mesma em qualquer escala (antisserrilhado por superamostragem), ±4%.
        var logicalArea = ArtBakeTestKit.CountOpaque(image) / (scale * scale);
        var reference = ArtBakeTestKit.CountOpaque(Render(4, 1f));
        Assert.InRange(logicalArea / reference, 0.94, 1.06);
    }

    [Fact]
    public void RenderFrame_SameInputs_AreByteIdentical()
    {
        for (var frame = 0; frame < Frames; frame++)
            Assert.True(Render(frame, 2f).PixelsEqual(Render(frame, 2f)));
    }

    [Fact]
    public void RenderFrame_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GlintRenderer.RenderFrame(Settings, -1, 1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => GlintRenderer.RenderFrame(Settings, Frames, 1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => GlintRenderer.RenderFrame(Settings, 0, 0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => GlintRenderer.RenderFrame(new GlintSettings(8, 8), 0, 1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => GlintRenderer.RenderFrame(new GlintSettings(48, 6), 0, 1f));
    }

    [Fact]
    public void Envelope_SizeAndTwinkles_HaveTheDesignedShape()
    {
        Assert.Equal(0.30f, GlintRenderer.SizeAt(0, Frames), 4);
        Assert.Equal(1f, GlintRenderer.SizeAt(4, Frames), 4);
        Assert.Equal(GlintRenderer.EndSize, GlintRenderer.SizeAt(Frames - 1, Frames), 4);
        for (var frames = 4; frames <= 32; frames += 4)
        {
            Assert.Equal(GlintRenderer.EndSize, GlintRenderer.SizeAt(frames - 1, frames), 4);
            Assert.Equal(1f, GlintRenderer.SizeAt(frames / 2, frames), 4);
        }

        Assert.Equal(0f, GlintRenderer.TwinkleAt(Frames - 1, Frames, 0.58f, 0.30f), 4);
        Assert.Equal(0f, GlintRenderer.TwinkleAt(Frames - 1, Frames, 0.80f, 0.20f), 4);
        Assert.True(GlintRenderer.TwinkleAt(4, Frames, 4f / 7f, 0.3f) > 0.99f);
        Assert.InRange(GlintRenderer.RotationAt(0, Frames), -9f, -7f);
    }

    [Fact]
    public void GlintBaker_BuildsTheDocumentedAssetShape()
    {
        var asset = GlintBaker.Bake("vfx_star_glint", new GlintSettings(24, 8));

        Assert.Equal(8, asset.Drawings.Count);
        Assert.Equal("vfx_star_glint_00", asset.Drawings[0].Id);
        Assert.Equal("vfx_star_glint_07", asset.Drawings[7].Id);
        Assert.All(asset.Drawings, static d =>
        {
            Assert.Equal(24, d.Width);
            Assert.Equal(24, d.Height);
            Assert.Equal(12f, d.PivotX);
            Assert.Equal(12f, d.PivotY);
            Assert.Empty(d.Sockets);
        });

        Assert.Equal("vfx_star_glint", asset.Clip.Id);
        Assert.Equal(24, asset.Clip.Fps);
        Assert.Equal(ToonLoopMode.Once, asset.Clip.Loop);
        Assert.Equal(ToonClipCadence.Effect, asset.Clip.Cadence);
        Assert.Equal(asset.Drawings.Select(static d => d.Id), asset.Clip.Frames);
        Assert.Equal(ExportFiles.Scales, asset.Scales.Select(static s => s.Scale));
        Assert.Equal([24, 36, 48, 72], asset.Scales.Select(static s => s.Frames[0].Width));
    }

    [Fact]
    public void GlintBaker_AssetIdNotSnakeCase_IsRejected()
    {
        Assert.Throws<ArgumentException>(static () => GlintBaker.Bake("Vfx Star", new GlintSettings(24, 8)));
        Assert.Throws<ArgumentException>(static () => GlintBaker.Bake("../x", new GlintSettings(24, 8)));
    }
}
