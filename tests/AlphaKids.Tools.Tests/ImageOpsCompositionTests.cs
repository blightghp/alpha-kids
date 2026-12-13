using AlphaKids.AtlasPacker;

namespace AlphaKids.Tools.Tests;

/// <summary>Extrusão de bordas, <c>Blit</c> e recorte: exemplos exatos, recorte nos limites e uma referência pixel a pixel.</summary>
public sealed class ImageOpsCompositionTests
{
    private static readonly Rgba8 A = new(10, 0, 0, 255);
    private static readonly Rgba8 B = new(0, 20, 0, 255);
    private static readonly Rgba8 C = new(0, 0, 30, 255);
    private static readonly Rgba8 D = new(40, 40, 0, 128);

    // ───────────────────────────── ExtrudeEdges ─────────────────────────────

    [Fact]
    public void ExtrudeEdges_OnePixelRingReplicatesEdgesAndCorners()
    {
        var image = ImageTestKit.FromPixels(2, 2, A, B, C, D);

        var result = ImageOps.ExtrudeEdges(image);

        var expected = ImageTestKit.FromPixels(
            4,
            4,
            A, A, B, B,
            A, A, B, B,
            C, C, D, D,
            C, C, D, D);
        Assert.True(expected.PixelsEqual(result));
    }

    [Fact]
    public void ExtrudeEdges_TwoPixelRing_ReplicatesEachEdgeTwice()
    {
        var image = ImageTestKit.FromPixels(2, 2, A, B, C, D);

        var result = ImageOps.ExtrudeEdges(image, 2);

        var expected = ImageTestKit.FromPixels(
            6,
            6,
            A, A, A, B, B, B,
            A, A, A, B, B, B,
            A, A, A, B, B, B,
            C, C, C, D, D, D,
            C, C, C, D, D, D,
            C, C, C, D, D, D);
        Assert.True(expected.PixelsEqual(result));
    }

    [Fact]
    public void ExtrudeEdges_MatchesTheClampedCoordinateFormulaForEverySizeAndRing()
    {
        foreach (var (width, height, ring) in new[] { (1, 1, 3), (1, 5, 2), (5, 1, 2), (5, 4, 1), (5, 4, 3), (7, 3, 0), (3, 7, 5) })
        {
            var image = ImageTestKit.Noise(width, height, seed: (ulong)((width * 100) + height), transparentPercent: 30, opaquePercent: 30);

            var result = ImageOps.ExtrudeEdges(image, ring);

            Assert.Equal(width + (2 * ring), result.Width);
            Assert.Equal(height + (2 * ring), result.Height);
            for (var y = 0; y < result.Height; y++)
            {
                for (var x = 0; x < result.Width; x++)
                {
                    var expected = image.GetPixel(Math.Clamp(x - ring, 0, width - 1), Math.Clamp(y - ring, 0, height - 1));
                    Assert.Equal(expected, result.GetPixel(x, y));
                }
            }
        }
    }

    [Fact]
    public void ExtrudeEdges_ZeroIsACopyAndLimitsAreEnforced()
    {
        var image = ImageTestKit.Noise(4, 3, seed: 6);

        var copy = ImageOps.ExtrudeEdges(image, 0);

        Assert.NotSame(image, copy);
        Assert.True(image.PixelsEqual(copy));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.ExtrudeEdges(image, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.ExtrudeEdges(image, int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.ExtrudeEdges(image, PngImage.MaxDimension));
        Assert.Throws<ArgumentNullException>(() => ImageOps.ExtrudeEdges(null!));

        // 8190 + 2 × 1 = 8192 é o maior resultado permitido; 8191 + 2 já ultrapassa.
        var wide = PngImage.CreateFilled(PngImage.MaxDimension - 2, 1, A);
        Assert.Equal(PngImage.MaxDimension, ImageOps.ExtrudeEdges(wide, 1).Width);
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.ExtrudeEdges(PngImage.CreateFilled(PngImage.MaxDimension - 1, 1, A), 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.ExtrudeEdges(PngImage.CreateFilled(1, PngImage.MaxDimension - 1, A), 1));
    }

    // ───────────────────────────── Blit ─────────────────────────────

    [Fact]
    public void Blit_CopiesTheWholeSourceAtTheGivenPosition()
    {
        var destination = PngImage.CreateFilled(4, 4, new Rgba8(9, 9, 9, 9));
        var source = ImageTestKit.FromPixels(2, 2, A, B, C, D);

        ImageOps.Blit(destination, source, 1, 2);

        Assert.Equal(A, destination.GetPixel(1, 2));
        Assert.Equal(B, destination.GetPixel(2, 2));
        Assert.Equal(C, destination.GetPixel(1, 3));
        Assert.Equal(D, destination.GetPixel(2, 3));
        Assert.Equal(new Rgba8(9, 9, 9, 9), destination.GetPixel(0, 2));
        Assert.Equal(new Rgba8(9, 9, 9, 9), destination.GetPixel(3, 3));
        Assert.Equal(new Rgba8(9, 9, 9, 9), destination.GetPixel(1, 1));
    }

    [Fact]
    public void Blit_ReplacesDestinationPixelsWithoutBlendingAlpha()
    {
        var destination = PngImage.CreateFilled(2, 1, new Rgba8(200, 100, 50, 255));
        var source = ImageTestKit.FromPixels(2, 1, new Rgba8(0, 0, 0, 0), new Rgba8(7, 8, 9, 100));

        ImageOps.Blit(destination, source, 0, 0);

        Assert.Equal(new Rgba8(0, 0, 0, 0), destination.GetPixel(0, 0)); // transparente sobrescreve, não "deixa passar"
        Assert.Equal(new Rgba8(7, 8, 9, 100), destination.GetPixel(1, 0)); // semitransparente não é misturado
    }

    [Fact]
    public void Blit_ClipsAgainstEveryEdgeOfTheDestination()
    {
        var source = ImageTestKit.FromPixels(2, 2, A, B, C, D);

        // Saindo pela esquerda e por cima: só o pixel D (canto inferior direito) cai em (0, 0).
        var topLeft = PngImage.CreateTransparent(3, 3);
        ImageOps.Blit(topLeft, source, -1, -1);
        Assert.Equal(D, topLeft.GetPixel(0, 0));
        Assert.Equal(Rgba8.Transparent, topLeft.GetPixel(1, 0));
        Assert.Equal(Rgba8.Transparent, topLeft.GetPixel(0, 1));

        // Saindo pela direita e por baixo: só A cai em (2, 2).
        var bottomRight = PngImage.CreateTransparent(3, 3);
        ImageOps.Blit(bottomRight, source, 2, 2);
        Assert.Equal(A, bottomRight.GetPixel(2, 2));
        Assert.Equal(Rgba8.Transparent, bottomRight.GetPixel(1, 2));
        Assert.Equal(Rgba8.Transparent, bottomRight.GetPixel(2, 1));

        // Parcial só na horizontal: a coluna da esquerda de B/D cai fora.
        var rightOnly = PngImage.CreateTransparent(3, 3);
        ImageOps.Blit(rightOnly, source, 2, 0);
        Assert.Equal(A, rightOnly.GetPixel(2, 0));
        Assert.Equal(C, rightOnly.GetPixel(2, 1));
        Assert.Equal(Rgba8.Transparent, rightOnly.GetPixel(1, 0));
    }

    [Fact]
    public void Blit_CompletelyOutsideOrWithExtremeOffsets_ChangesNothingAndDoesNotOverflow()
    {
        var source = ImageTestKit.FromPixels(2, 2, A, B, C, D);
        var untouched = ImageTestKit.Noise(5, 5, seed: 12, transparentPercent: 20, opaquePercent: 50);

        foreach (var (x, y) in new[]
        {
            (5, 0), (0, 5), (-2, 0), (0, -2), (-2, -2), (5, 5), (100, 100), (-100, -100),
            (int.MaxValue, 0), (0, int.MaxValue), (int.MinValue, 0), (0, int.MinValue), (int.MaxValue, int.MaxValue), (int.MinValue, int.MinValue),
        })
        {
            var destination = untouched.Clone();

            ImageOps.Blit(destination, source, x, y);

            Assert.True(untouched.PixelsEqual(destination), $"deslocamento ({x}, {y}) alterou o destino");
        }
    }

    [Fact]
    public void Blit_RectangleOverload_CopiesOnlyTheRequestedSubRegion()
    {
        var source = ImageTestKit.FromPixels(
            3,
            2,
            A, B, C,
            D, A, B);
        var destination = PngImage.CreateTransparent(4, 4);

        ImageOps.Blit(destination, source, sourceX: 1, sourceY: 0, width: 2, height: 2, destinationX: 2, destinationY: 1);

        Assert.Equal(B, destination.GetPixel(2, 1));
        Assert.Equal(C, destination.GetPixel(3, 1));
        Assert.Equal(A, destination.GetPixel(2, 2));
        Assert.Equal(B, destination.GetPixel(3, 2));
        Assert.Equal(Rgba8.Transparent, destination.GetPixel(1, 1));
        Assert.Equal(Rgba8.Transparent, destination.GetPixel(2, 0));
        Assert.Equal(Rgba8.Transparent, destination.GetPixel(2, 3));
    }

    [Fact]
    public void Blit_ValidatesArguments()
    {
        var source = ImageTestKit.FromPixels(2, 2, A, B, C, D);
        var destination = PngImage.CreateTransparent(4, 4);

        Assert.Throws<ArgumentNullException>(() => ImageOps.Blit(null!, source, 0, 0));
        Assert.Throws<ArgumentNullException>(() => ImageOps.Blit(destination, null!, 0, 0));
        Assert.Throws<ArgumentException>(() => ImageOps.Blit(destination, destination, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Blit(destination, source, -1, 0, 1, 1, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Blit(destination, source, 0, -1, 1, 1, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Blit(destination, source, 0, 0, -1, 1, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Blit(destination, source, 0, 0, 1, -1, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Blit(destination, source, 1, 0, 2, 1, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Blit(destination, source, 0, 1, 1, 2, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Blit(destination, source, int.MaxValue, 0, 1, 1, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Blit(destination, source, 1, 1, int.MaxValue, 1, 0, 0));

        // Retângulo vazio é válido e não altera nada.
        ImageOps.Blit(destination, source, 0, 0, 0, 0, 1, 1);
        ImageOps.Blit(destination, source, 2, 2, 0, 0, 1, 1);
        Assert.All(destination.Pixels, b => Assert.Equal(0, b));
    }

    [Fact]
    public void Blit_MatchesAPixelByPixelReferenceForRandomRectanglesAndOffsets()
    {
        var rng = new Lcg(2025);
        var source = ImageTestKit.Noise(6, 5, seed: 31, transparentPercent: 20, opaquePercent: 40);
        var original = ImageTestKit.Noise(9, 7, seed: 32, transparentPercent: 20, opaquePercent: 40);

        for (var iteration = 0; iteration < 400; iteration++)
        {
            var sourceX = rng.Next(source.Width);
            var sourceY = rng.Next(source.Height);
            var width = rng.Next(source.Width - sourceX + 1);
            var height = rng.Next(source.Height - sourceY + 1);
            var destinationX = rng.Next(30) - 14;
            var destinationY = rng.Next(26) - 12;

            var expected = original.Clone();
            for (var j = 0; j < height; j++)
            {
                for (var i = 0; i < width; i++)
                {
                    var tx = destinationX + i;
                    var ty = destinationY + j;
                    if (tx >= 0 && ty >= 0 && tx < expected.Width && ty < expected.Height)
                        expected.SetPixel(tx, ty, source.GetPixel(sourceX + i, sourceY + j));
                }
            }

            var actual = original.Clone();
            ImageOps.Blit(actual, source, sourceX, sourceY, width, height, destinationX, destinationY);

            Assert.True(
                expected.PixelsEqual(actual),
                $"origem ({sourceX}, {sourceY}) {width}×{height} → destino ({destinationX}, {destinationY})");
        }
    }

    // ───────────────────────────── Crop ─────────────────────────────

    [Fact]
    public void Crop_CopiesTheRectangleIntoANewIndependentImage()
    {
        var image = ImageTestKit.Noise(10, 8, seed: 21, transparentPercent: 10, opaquePercent: 50);

        var crop = ImageOps.Crop(image, 2, 3, 4, 2);

        Assert.Equal(4, crop.Width);
        Assert.Equal(2, crop.Height);
        for (var y = 0; y < 2; y++)
        {
            for (var x = 0; x < 4; x++)
                Assert.Equal(image.GetPixel(2 + x, 3 + y), crop.GetPixel(x, y));
        }

        var before = image.GetPixel(2, 3);
        crop.SetPixel(0, 0, new Rgba8(1, 2, 3, 4));
        Assert.Equal(before, image.GetPixel(2, 3));

        Assert.True(ImageOps.Crop(image, 0, 0, 10, 8).PixelsEqual(image)); // a imagem inteira
        Assert.Equal(image.GetPixel(9, 7), ImageOps.Crop(image, 9, 7, 1, 1).GetPixel(0, 0)); // o último pixel
    }

    [Fact]
    public void Crop_RejectsEmptyNegativeAndOutOfBoundsRectangles()
    {
        var image = PngImage.CreateTransparent(10, 8);

        Assert.Throws<ArgumentNullException>(() => ImageOps.Crop(null!, 0, 0, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Crop(image, -1, 0, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Crop(image, 0, -1, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Crop(image, 0, 0, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Crop(image, 0, 0, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Crop(image, 5, 0, 6, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Crop(image, 0, 5, 1, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Crop(image, int.MaxValue, 0, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Crop(image, 1, 1, int.MaxValue, 1));
    }
}
