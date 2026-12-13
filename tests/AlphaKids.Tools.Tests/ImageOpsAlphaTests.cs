using AlphaKids.AtlasPacker;

namespace AlphaKids.Tools.Tests;

/// <summary>Pré-multiplicação de alfa e <i>alpha bleed</i>: valores conhecidos, varredura exaustiva e comparação com uma referência lenta.</summary>
public sealed class ImageOpsAlphaTests
{
    // ───────────────────────────── PremultiplyAlpha / Unpremultiply ─────────────────────────────

    [Fact]
    public void PremultiplyAlpha_KnownValues()
    {
        var image = ImageTestKit.FromPixels(
            5,
            1,
            new Rgba8(255, 128, 0, 128),
            new Rgba8(10, 20, 30, 0),
            new Rgba8(255, 128, 0, 1),
            new Rgba8(77, 88, 99, 255),
            new Rgba8(200, 100, 50, 51));

        var premultiplied = ImageOps.PremultiplyAlpha(image);

        Assert.Equal(new Rgba8(128, 64, 0, 128), premultiplied.GetPixel(0, 0));
        Assert.Equal(new Rgba8(0, 0, 0, 0), premultiplied.GetPixel(1, 0));
        Assert.Equal(new Rgba8(1, 1, 0, 1), premultiplied.GetPixel(2, 0));
        Assert.Equal(new Rgba8(77, 88, 99, 255), premultiplied.GetPixel(3, 0));
        Assert.Equal(new Rgba8(40, 20, 10, 51), premultiplied.GetPixel(4, 0));

        // A entrada não é alterada e o resultado é uma imagem nova.
        Assert.NotSame(image, premultiplied);
        Assert.Equal(new Rgba8(255, 128, 0, 128), image.GetPixel(0, 0));
    }

    [Fact]
    public void Unpremultiply_KnownValues()
    {
        var image = ImageTestKit.FromPixels(
            4,
            1,
            new Rgba8(128, 64, 0, 128),
            new Rgba8(9, 9, 9, 0),
            new Rgba8(1, 1, 0, 1),
            new Rgba8(200, 0, 0, 100));

        var straight = ImageOps.Unpremultiply(image);

        Assert.Equal(new Rgba8(255, 128, 0, 128), straight.GetPixel(0, 0));
        Assert.Equal(new Rgba8(0, 0, 0, 0), straight.GetPixel(1, 0)); // alfa 0: a cor não existe mais
        Assert.Equal(new Rgba8(255, 255, 0, 1), straight.GetPixel(2, 0));
        Assert.Equal(new Rgba8(255, 0, 0, 100), straight.GetPixel(3, 0)); // cor maior que o alfa (entrada inválida): satura em 255
        Assert.Equal(new Rgba8(128, 64, 0, 128), image.GetPixel(0, 0));
    }

    [Fact]
    public void PremultiplyAlpha_EqualsTheRoundedProductForEveryColorAndAlpha()
    {
        var image = AllColorAlphaCombinations();
        var expected = image.Clone();
        for (var i = 0; i < expected.Pixels.Length; i += 4)
        {
            var alpha = expected.Pixels[i + 3];
            for (var c = 0; c < 3; c++)
                expected.Pixels[i + c] = (byte)Math.Round(expected.Pixels[i + c] * alpha / 255.0, MidpointRounding.AwayFromZero);
        }

        Assert.Equal(expected.Pixels, ImageOps.PremultiplyAlpha(image).Pixels);
    }

    [Fact]
    public void Unpremultiply_EqualsTheRoundedQuotientForEveryColorAndAlpha()
    {
        var image = AllColorAlphaCombinations();
        var expected = image.Clone();
        for (var i = 0; i < expected.Pixels.Length; i += 4)
        {
            var alpha = expected.Pixels[i + 3];
            for (var c = 0; c < 3; c++)
            {
                expected.Pixels[i + c] = alpha == 0
                    ? (byte)0
                    : (byte)Math.Min(255.0, Math.Floor((expected.Pixels[i + c] * 255.0 / alpha) + 0.5));
            }
        }

        Assert.Equal(expected.Pixels, ImageOps.Unpremultiply(image).Pixels);
    }

    [Fact]
    public void PremultiplyThenUnpremultiply_IsExactWhenOpaqueAndBoundedByTheQuantizationOtherwise()
    {
        var image = AllColorAlphaCombinations();
        var roundTrip = ImageOps.Unpremultiply(ImageOps.PremultiplyAlpha(image));

        for (var i = 0; i < image.Pixels.Length; i += 4)
        {
            int alpha = image.Pixels[i + 3];
            Assert.Equal(alpha, roundTrip.Pixels[i + 3]);
            if (alpha == 0)
                continue;

            // c' = c·a/255 ± 0,5 e c'' = c'·255/a ± 0,5  →  |c'' − c| ≤ 255/(2a) + 0,5.
            var bound = (255.0 / (2.0 * alpha)) + 0.5;
            for (var c = 0; c < 3; c++)
            {
                var error = Math.Abs(roundTrip.Pixels[i + c] - image.Pixels[i + c]);
                Assert.True(error <= bound, $"cor {image.Pixels[i + c]} alfa {alpha}: erro {error} > {bound}");
                if (alpha == 255)
                    Assert.Equal(image.Pixels[i + c], roundTrip.Pixels[i + c]);
            }
        }
    }

    [Fact]
    public void PremultiplyAndUnpremultiply_RejectNull()
    {
        Assert.Throws<ArgumentNullException>(() => ImageOps.PremultiplyAlpha(null!));
        Assert.Throws<ArgumentNullException>(() => ImageOps.Unpremultiply(null!));
    }

    // ───────────────────────────── BleedTransparent ─────────────────────────────

    [Fact]
    public void BleedTransparent_SingleOpaquePixel_FillsExactlyTheSquareWindowOfTheRadius()
    {
        var image = PngImage.CreateTransparent(7, 7);
        image.SetPixel(3, 3, new Rgba8(10, 20, 30, 255));

        var mismatches = new List<string>();
        foreach (var radius in new[] { 1, 2, 3 })
        {
            var result = ImageOps.BleedTransparent(image, radius);

            for (var y = 0; y < 7; y++)
            {
                for (var x = 0; x < 7; x++)
                {
                    var inside = Math.Abs(x - 3) <= radius && Math.Abs(y - 3) <= radius;
                    var expected = (x, y) == (3, 3)
                        ? new Rgba8(10, 20, 30, 255)
                        : inside ? new Rgba8(10, 20, 30, 0) : Rgba8.Transparent;
                    if (expected != result.GetPixel(x, y))
                        mismatches.Add($"raio {radius}, pixel ({x}, {y}): esperado {expected}, obtido {result.GetPixel(x, y)}");
                }
            }
        }

        Assert.Empty(mismatches);
    }

    [Fact]
    public void BleedTransparent_WindowIsASquareNotACircle()
    {
        var image = PngImage.CreateTransparent(5, 5);
        image.SetPixel(4, 4, new Rgba8(1, 2, 3, 255));

        var result = ImageOps.BleedTransparent(image, 2);

        Assert.Equal(new Rgba8(1, 2, 3, 0), result.GetPixel(2, 2)); // deslocamento (2, 2): distância² = 8, mas dentro do quadrado
        Assert.Equal(Rgba8.Transparent, result.GetPixel(1, 4)); // deslocamento (3, 0): fora da janela
        Assert.Equal(Rgba8.Transparent, result.GetPixel(0, 0));
    }

    [Fact]
    public void BleedTransparent_ChoosesTheNearestSourceAndBreaksTiesByScanOrder()
    {
        var left = new Rgba8(1, 0, 0, 255);
        var right = new Rgba8(0, 0, 2, 255);
        var row = ImageTestKit.FromPixels(5, 1, left, default, default, default, right);

        var bled = ImageOps.BleedTransparent(row, 2);

        Assert.Equal(new Rgba8(1, 0, 0, 0), bled.GetPixel(1, 0)); // distância 1 até a esquerda
        Assert.Equal(new Rgba8(1, 0, 0, 0), bled.GetPixel(2, 0)); // empate (2 e 2): vence o primeiro da varredura
        Assert.Equal(new Rgba8(0, 0, 2, 0), bled.GetPixel(3, 0)); // distância 1 até a direita

        // Empate em 2D: vence o primeiro pixel na ordem linha a linha, de cima para baixo.
        var red = new Rgba8(255, 0, 0, 255);
        var green = new Rgba8(0, 255, 0, 255);
        var blue = new Rgba8(0, 0, 255, 255);
        var white = new Rgba8(255, 255, 255, 255);
        var cross = ImageTestKit.FromPixels(
            3,
            3,
            default, red, default,
            green, default, blue,
            default, white, default);

        var result = ImageOps.BleedTransparent(cross, 1);

        Assert.Equal(new Rgba8(255, 0, 0, 0), result.GetPixel(0, 0));
        Assert.Equal(new Rgba8(255, 0, 0, 0), result.GetPixel(2, 0));
        Assert.Equal(new Rgba8(255, 0, 0, 0), result.GetPixel(1, 1)); // quatro vizinhos a distância 1: o de cima vem primeiro
        Assert.Equal(new Rgba8(0, 255, 0, 0), result.GetPixel(0, 2));
        Assert.Equal(new Rgba8(0, 0, 255, 0), result.GetPixel(2, 2));
        Assert.Equal(red, result.GetPixel(1, 0)); // os opacos não mudam
        Assert.Equal(white, result.GetPixel(1, 2));
    }

    [Fact]
    public void BleedTransparent_DoesNotCascadeAndKeepsColorOfPixelsWithoutNeighbours()
    {
        var image = ImageTestKit.FromPixels(
            6,
            1,
            new Rgba8(9, 9, 9, 255),
            new Rgba8(1, 1, 1, 0),
            new Rgba8(2, 2, 2, 0),
            new Rgba8(3, 3, 3, 0),
            new Rgba8(4, 4, 4, 0),
            new Rgba8(5, 5, 5, 0));

        var result = ImageOps.BleedTransparent(image, 2);

        Assert.Equal(new Rgba8(9, 9, 9, 0), result.GetPixel(1, 0));
        Assert.Equal(new Rgba8(9, 9, 9, 0), result.GetPixel(2, 0));

        // Fora do raio, o RGB original (mesmo sendo de um pixel transparente) é preservado — a cor não escorre em cascata.
        Assert.Equal(new Rgba8(3, 3, 3, 0), result.GetPixel(3, 0));
        Assert.Equal(new Rgba8(4, 4, 4, 0), result.GetPixel(4, 0));
        Assert.Equal(new Rgba8(5, 5, 5, 0), result.GetPixel(5, 0));
    }

    [Fact]
    public void BleedTransparent_OnlyTouchesFullyTransparentPixelsAndAlphaOneCountsAsSource()
    {
        var image = ImageTestKit.FromPixels(3, 1, new Rgba8(50, 60, 70, 1), default, new Rgba8(200, 201, 202, 128));

        var result = ImageOps.BleedTransparent(image, 1);

        Assert.Equal(new Rgba8(50, 60, 70, 1), result.GetPixel(0, 0)); // alfa 1: mantém a cor
        Assert.Equal(new Rgba8(200, 201, 202, 128), result.GetPixel(2, 0)); // semitransparente: intacto
        Assert.Equal(new Rgba8(50, 60, 70, 0), result.GetPixel(1, 0)); // empate (1 e 1): o primeiro da varredura; alfa continua 0
    }

    [Fact]
    public void BleedTransparent_RadiusZeroIsACopyAndOutOfRangeRadiiAreRejected()
    {
        var image = ImageTestKit.Noise(6, 5, seed: 3, transparentPercent: 50, opaquePercent: 50);
        var before = image.Clone();

        var copy = ImageOps.BleedTransparent(image, 0);

        Assert.NotSame(image, copy);
        Assert.True(copy.PixelsEqual(image));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.BleedTransparent(image, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.BleedTransparent(image, ImageOps.MaxBleedRadius + 1));
        Assert.Throws<ArgumentNullException>(() => ImageOps.BleedTransparent(null!, 1));

        Assert.Equal(64, ImageOps.MaxBleedRadius);
        Assert.Equal(image.Pixels.Length, ImageOps.BleedTransparent(image, ImageOps.MaxBleedRadius).Pixels.Length);
        Assert.True(before.PixelsEqual(image)); // a entrada nunca é alterada
    }

    [Fact]
    public void BleedTransparent_MatchesABruteForceReferenceOnRandomImages()
    {
        foreach (var (seed, width, height, radius) in new[] { (1UL, 17, 13, 3), (2UL, 17, 13, 1), (3UL, 9, 20, 5), (4UL, 1, 12, 2), (5UL, 12, 1, 4) })
        {
            var image = ImageTestKit.Noise(width, height, seed, transparentPercent: 60, opaquePercent: 25, minPartialAlpha: 1);

            var expected = BleedReference(image, radius);
            var actual = ImageOps.BleedTransparent(image, radius);

            Assert.True(expected.PixelsEqual(actual), $"semente {seed}, {width}×{height}, raio {radius}");
        }
    }

    // ───────────────────────────── Auxiliares ─────────────────────────────

    /// <summary>Imagem 256×256: coluna = cor (R = x, G = 255 − x, B = x ^ y), linha = alfa.</summary>
    private static PngImage AllColorAlphaCombinations()
    {
        var image = PngImage.CreateTransparent(256, 256);
        for (var y = 0; y < 256; y++)
        {
            for (var x = 0; x < 256; x++)
                image.SetPixel(x, y, new Rgba8((byte)x, (byte)(255 - x), (byte)(x ^ y), (byte)y));
        }

        return image;
    }

    /// <summary>Referência lenta: varre a imagem inteira (não só a janela) e escolhe a menor distância, primeiro da varredura nos empates.</summary>
    private static PngImage BleedReference(PngImage image, int radius)
    {
        var result = image.Clone();
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                if (image.GetPixel(x, y).A != 0)
                    continue;

                var bestDistance = int.MaxValue;
                Rgba8? best = null;
                for (var sy = 0; sy < image.Height; sy++)
                {
                    for (var sx = 0; sx < image.Width; sx++)
                    {
                        var candidate = image.GetPixel(sx, sy);
                        if (candidate.A == 0 || Math.Abs(sx - x) > radius || Math.Abs(sy - y) > radius)
                            continue;

                        var distance = ((sx - x) * (sx - x)) + ((sy - y) * (sy - y));
                        if (distance < bestDistance)
                        {
                            bestDistance = distance;
                            best = candidate;
                        }
                    }
                }

                if (best is { } source)
                    result.SetPixel(x, y, new Rgba8(source.R, source.G, source.B, 0));
            }
        }

        return result;
    }
}
