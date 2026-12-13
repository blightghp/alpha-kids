using AlphaKids.AtlasPacker;

namespace AlphaKids.Tools.Tests;

/// <summary>
/// Reamostragem em espaço pré-multiplicado: exemplos numéricos feitos à mão, uniformidade exata, comparação com uma referência
/// independente em dupla precisão, simetria e a pressão sobre o cache de linhas.
/// </summary>
public sealed class ImageOpsResizeTests
{
    // ───────────────────────────── Exemplos numéricos ─────────────────────────────

    [Fact]
    public void Resize_BoxWithAHalfTransparentEdge_DoesNotDarkenTheColor()
    {
        // Branco opaco + pixel transparente com RGB qualquer: a média pré-multiplicada é (127,5 ; 127,5) → cor 255, alfa 128.
        var image = ImageTestKit.FromPixels(2, 1, new Rgba8(255, 255, 255, 255), new Rgba8(7, 200, 33, 0));

        var result = ImageOps.Resize(image, 1, 1, ResizeFilter.Box);

        Assert.Equal(new Rgba8(255, 255, 255, 128), result.GetPixel(0, 0));

        // Com uma cor que não satura, a cor do pixel transparente (250, 10, 30) tem de ser ignorada por completo.
        var tinted = ImageTestKit.FromPixels(2, 1, new Rgba8(100, 150, 200, 255), new Rgba8(250, 10, 30, 0));

        Assert.Equal(new Rgba8(100, 150, 200, 128), ImageOps.Resize(tinted, 1, 1, ResizeFilter.Box).GetPixel(0, 0));
    }

    [Fact]
    public void Resize_BoxThreeToOneWithATransparentThird_KeepsTheOpaqueColorAndScalesTheAlpha()
    {
        var color = new Rgba8(240, 120, 60, 255);
        var image = ImageTestKit.FromPixels(3, 1, color, color, new Rgba8(3, 250, 9, 0));

        var result = ImageOps.Resize(image, 1, 1, ResizeFilter.Box);

        // Uma média ingênua (sem pré-multiplicar) daria (161, 163, 43): a cor do terço transparente contaminaria o resultado.
        Assert.Equal(new Rgba8(240, 120, 60, 170), result.GetPixel(0, 0));
    }

    [Fact]
    public void Resize_BoxThreeToTwoOverATransparentBoundary_UsesFractionalAreas()
    {
        var red = new Rgba8(255, 0, 0, 255);
        var image = ImageTestKit.FromPixels(3, 1, red, red, new Rgba8(0, 0, 0, 0));

        var result = ImageOps.Resize(image, 2, 1, ResizeFilter.Box);

        Assert.Equal(new Rgba8(255, 0, 0, 255), result.GetPixel(0, 0));
        Assert.Equal(new Rgba8(255, 0, 0, 85), result.GetPixel(1, 0)); // 1/3 de área opaca → alfa 85, cor intacta
    }

    [Fact]
    public void Resize_BoxAveragesTheColorOfSemiTransparentNeighboursWithRoundHalfUp()
    {
        var image = ImageTestKit.FromPixels(2, 1, new Rgba8(255, 0, 0, 128), new Rgba8(0, 0, 255, 128));

        var result = ImageOps.Resize(image, 1, 1, ResizeFilter.Box);

        Assert.Equal(new Rgba8(128, 0, 128, 128), result.GetPixel(0, 0)); // (127,5 ; 0 ; 127,5) arredondado para cima
    }

    [Fact]
    public void Resize_BoxOfOpaquePixels_IsTheExactAreaAverageRoundedHalfUp()
    {
        var image = PngImage.CreateTransparent(4, 4);
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 4; x++)
            {
                var v = (byte)((x * 10) + (y * 3));
                image.SetPixel(x, y, new Rgba8(v, v, v, 255));
            }
        }

        var result = ImageOps.Resize(image, 2, 2, ResizeFilter.Box);

        Assert.Equal(new Rgba8(7, 7, 7, 255), result.GetPixel(0, 0)); // (0 + 10 + 3 + 13) / 4 = 6,5
        Assert.Equal(new Rgba8(27, 27, 27, 255), result.GetPixel(1, 0)); // 26,5
        Assert.Equal(new Rgba8(13, 13, 13, 255), result.GetPixel(0, 1)); // 12,5
        Assert.Equal(new Rgba8(33, 33, 33, 255), result.GetPixel(1, 1)); // 32,5
    }

    [Fact]
    public void Resize_BoxFourToTwoRoundsTheMidpointUp()
    {
        var image = ImageTestKit.FromPixels(
            4,
            1,
            new Rgba8(0, 0, 0, 255),
            new Rgba8(100, 100, 100, 255),
            new Rgba8(200, 200, 200, 255),
            new Rgba8(255, 255, 255, 255));

        var result = ImageOps.Resize(image, 2, 1, ResizeFilter.Box);

        Assert.Equal(new Rgba8(50, 50, 50, 255), result.GetPixel(0, 0));
        Assert.Equal(new Rgba8(228, 228, 228, 255), result.GetPixel(1, 0)); // 227,5
    }

    [Theory]
    [InlineData(ResizeFilter.Box)]
    [InlineData(ResizeFilter.Lanczos3)]
    public void Resize_OpaqueEdgeNextToTransparentBlack_NeverMixesBlackIntoTheColor(ResizeFilter filter)
    {
        // 12 pixels: 6 de vermelho opaco e 6 de preto transparente → 4. Todo pixel que sobra com alfa > 0 tem de ser vermelho puro.
        var pixels = new Rgba8[12];
        for (var i = 0; i < 6; i++)
            pixels[i] = new Rgba8(255, 0, 0, 255);

        var image = ImageTestKit.FromPixels(12, 1, pixels);

        var result = ImageOps.Resize(image, 4, 1, filter);

        for (var x = 0; x < 4; x++)
        {
            var p = result.GetPixel(x, 0);
            if (p.A > 0)
                Assert.Equal((byte)255, p.R);

            Assert.Equal((byte)0, p.G);
            Assert.Equal((byte)0, p.B);
        }

        // O Lanczos tem anéis (alfa pode passar de 255 e é limitado); o lado opaco continua opaco e o transparente, vazio.
        Assert.Equal((byte)255, result.GetPixel(0, 0).A);
        Assert.Equal(Rgba8.Transparent, result.GetPixel(3, 0));
    }

    [Theory]
    [InlineData(ResizeFilter.Box)]
    [InlineData(ResizeFilter.Lanczos3)]
    public void Resize_FullyTransparentImage_StaysFullyTransparentWithZeroedColor(ResizeFilter filter)
    {
        var image = PngImage.CreateFilled(5, 5, new Rgba8(10, 20, 30, 0));

        var result = ImageOps.Resize(image, 2, 3, filter);

        Assert.All(result.Pixels, b => Assert.Equal(0, b));
    }

    // ───────────────────────────── Uniformidade e identidade ─────────────────────────────

    [Theory]
    [InlineData(ResizeFilter.Box)]
    [InlineData(ResizeFilter.Lanczos3)]
    public void Resize_UniformImages_StayExactlyUniformAtManyRatios(ResizeFilter filter)
    {
        (int SourceWidth, int SourceHeight, int Width, int Height)[] shapes =
        [
            (1, 1, 5, 3), (2, 2, 1, 1), (7, 5, 3, 2), (8, 8, 3, 3), (9, 4, 4, 9), (100, 60, 33, 20), (64, 48, 7, 5), (3, 7, 3, 2), (200, 150, 1, 1),
        ];
        Rgba8[] colors =
        [
            new(200, 100, 50, 255), new(255, 255, 255, 255), new(0, 0, 0, 255), new(17, 34, 51, 100), new(255, 0, 255, 1), new(123, 45, 67, 254),
        ];

        foreach (var color in colors)
        {
            foreach (var (sourceWidth, sourceHeight, width, height) in shapes)
            {
                var source = PngImage.CreateFilled(sourceWidth, sourceHeight, color);

                var result = ImageOps.Resize(source, width, height, filter);

                Assert.Equal(width, result.Width);
                Assert.Equal(height, result.Height);
                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                        Assert.Equal(color, result.GetPixel(x, y));
                }
            }
        }
    }

    [Theory]
    [InlineData(ResizeFilter.Box)]
    [InlineData(ResizeFilter.Lanczos3)]
    public void Resize_SameSize_ReturnsAnIndependentCopy(ResizeFilter filter)
    {
        var image = ImageTestKit.Noise(6, 4, seed: 8, transparentPercent: 30, opaquePercent: 30);

        var result = ImageOps.Resize(image, 6, 4, filter);

        Assert.NotSame(image, result);
        Assert.NotSame(image.Pixels, result.Pixels);
        Assert.True(image.PixelsEqual(result));
    }

    [Fact]
    public void Resize_RejectsNullOutOfRangeSizesAndUnknownFilters()
    {
        var image = PngImage.CreateFilled(4, 4, new Rgba8(1, 2, 3, 255));

        Assert.Throws<ArgumentNullException>(() => ImageOps.Resize(null!, 1, 1, ResizeFilter.Box));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Resize(image, 0, 1, ResizeFilter.Box));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Resize(image, 1, 0, ResizeFilter.Box));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Resize(image, -3, 2, ResizeFilter.Lanczos3));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Resize(image, PngImage.MaxDimension + 1, 1, ResizeFilter.Box));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Resize(image, 1, PngImage.MaxDimension + 1, ResizeFilter.Box));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageOps.Resize(image, 2, 2, (ResizeFilter)7));
    }

    [Theory]
    [InlineData(ResizeFilter.Box)]
    [InlineData(ResizeFilter.Lanczos3)]
    public void Resize_IsDeterministic(ResizeFilter filter)
    {
        var image = ImageTestKit.Noise(23, 17, seed: 77, transparentPercent: 25, opaquePercent: 25);

        var first = ImageOps.Resize(image, 9, 11, filter);
        var second = ImageOps.Resize(image.Clone(), 9, 11, filter);

        Assert.True(first.PixelsEqual(second));
    }

    [Theory]
    [InlineData(ResizeFilter.Box)]
    [InlineData(ResizeFilter.Lanczos3)]
    public void Resize_PreservesTheAverageBrightnessOfOpaqueNoise(ResizeFilter filter)
    {
        var image = ImageTestKit.Noise(300, 200, seed: 5);

        var result = ImageOps.Resize(image, 100, 67, filter);

        Assert.InRange(Math.Abs(MeanOfChannel(image, 0) - MeanOfChannel(result, 0)), 0.0, 2.0);
        Assert.InRange(Math.Abs(MeanOfChannel(image, 2) - MeanOfChannel(result, 2)), 0.0, 2.0);
        Assert.Equal((byte)255, result.GetPixel(10, 10).A);
    }

    // ───────────────────────────── Referência independente ─────────────────────────────

    [Theory]
    [InlineData(ResizeFilter.Box)]
    [InlineData(ResizeFilter.Lanczos3)]
    public void Resize_MatchesAnIndependentDoublePrecisionReference(ResizeFilter filter)
    {
        (int SourceWidth, int SourceHeight, int Width, int Height)[] shapes =
        [
            (9, 7, 4, 3), (8, 8, 3, 5), (5, 4, 11, 9), (13, 2, 6, 2), (1, 9, 4, 3), (10, 10, 1, 1), (7, 7, 7, 3), (3, 3, 2, 2), (31, 29, 12, 10),
        ];

        var seed = 100UL;
        foreach (var (sourceWidth, sourceHeight, width, height) in shapes)
        {
            foreach (var (transparent, opaque) in new[] { (0, 100), (35, 35), (0, 0) })
            {
                var source = ImageTestKit.Noise(sourceWidth, sourceHeight, seed++, transparent, opaque, minPartialAlpha: 128);

                var expected = ReferenceResize(source, width, height, filter);
                var actual = ImageOps.Resize(source, width, height, filter);

                ImageTestKit.AssertClose(expected, actual, tolerance: 1, $"{filter} {sourceWidth}×{sourceHeight} → {width}×{height}, semente {seed - 1}:");
            }
        }
    }

    [Theory]
    [InlineData(ResizeFilter.Box)]
    [InlineData(ResizeFilter.Lanczos3)]
    public void Resize_IsSymmetricUnderMirroring(ResizeFilter filter)
    {
        var source = ImageTestKit.Noise(11, 7, seed: 41, transparentPercent: 20, opaquePercent: 40, minPartialAlpha: 128);
        var result = ImageOps.Resize(source, 4, 3, filter);

        foreach (var (horizontal, vertical) in new[] { (true, false), (false, true), (true, true) })
        {
            var mirroredThenResized = ImageOps.Resize(ImageTestKit.Mirror(source, horizontal, vertical), 4, 3, filter);

            ImageTestKit.AssertClose(
                ImageTestKit.Mirror(result, horizontal, vertical),
                mirroredThenResized,
                tolerance: 1,
                $"{filter} espelho h={horizontal} v={vertical}:");
        }
    }

    [Theory]
    [InlineData(ResizeFilter.Box, 1100)]
    [InlineData(ResizeFilter.Lanczos3, 520)]
    public void Resize_RowCacheSmallerThanTheVerticalSupport_StillMatchesTheTransposedComputation(ResizeFilter filter, int sourceHeight)
    {
        // Destino com 8192 de largura: cada linha filtrada tem 32768 floats e o cache comporta só 512 linhas — menos que os
        // taps verticais. A mesma imagem transposta usa um cache folgado; os dois caminhos têm de coincidir.
        var source = PngImage.CreateTransparent(2, sourceHeight);
        for (var y = 0; y < sourceHeight; y++)
        {
            for (var x = 0; x < 2; x++)
                source.SetPixel(x, y, new Rgba8((byte)(y * 7), (byte)((y * 13) + (x * 50)), (byte)(y * 3), (byte)(100 + ((y * 37) % 156))));
        }

        var direct = ImageOps.Resize(source, PngImage.MaxDimension, 2, filter);
        var viaTranspose = ImageTestKit.Transpose(ImageOps.Resize(ImageTestKit.Transpose(source), 2, PngImage.MaxDimension, filter));

        ImageTestKit.AssertClose(viaTranspose, direct, tolerance: 1, $"{filter}:");
    }

    // ───────────────────────────── Auxiliares ─────────────────────────────

    private static double MeanOfChannel(PngImage image, int channel)
    {
        double sum = 0;
        for (var i = channel; i < image.Pixels.Length; i += 4)
            sum += image.Pixels[i];

        return sum / (image.Width * image.Height);
    }

    private static double Sinc(double x) => Math.Abs(x) < 1e-12 ? 1.0 : Math.Sin(Math.PI * x) / (Math.PI * x);

    private static double LanczosKernel(double x) => Math.Abs(x) >= 3.0 ? 0.0 : Sinc(x) * Sinc(x / 3.0);

    /// <summary>Pesos de um eixo calculados com contas contínuas em dupla precisão e <c>Math.Sin</c> (sem nenhum código do produto).</summary>
    private static double[] ReferenceWeights(int sourceSize, int destinationSize, int index, ResizeFilter filter)
    {
        var ratio = (double)sourceSize / destinationSize;
        var weights = new double[sourceSize];

        if (filter == ResizeFilter.Box)
        {
            var lo = index * ratio;
            var hi = (index + 1) * ratio;
            for (var j = 0; j < sourceSize; j++)
                weights[j] = Math.Max(0.0, Math.Min(j + 1.0, hi) - Math.Max((double)j, lo)) / ratio;

            return weights;
        }

        var scale = Math.Max(1.0, ratio);
        var center = (index + 0.5) * ratio;
        var sum = 0.0;
        for (var j = 0; j < sourceSize; j++)
        {
            weights[j] = LanczosKernel((j + 0.5 - center) / scale);
            sum += weights[j];
        }

        for (var j = 0; j < sourceSize; j++)
            weights[j] /= sum;

        return weights;
    }

    private static byte ReferenceByte(double value) => (byte)Math.Clamp(Math.Floor(value + 0.5), 0.0, 255.0);

    /// <summary>Reamostragem separável pré-multiplicada em dupla precisão: horizontal, depois vertical, e só no fim volta ao alfa direto.</summary>
    private static PngImage ReferenceResize(PngImage source, int width, int height, ResizeFilter filter)
    {
        var xWeights = Enumerable.Range(0, width).Select(i => ReferenceWeights(source.Width, width, i, filter)).ToArray();
        var yWeights = Enumerable.Range(0, height).Select(i => ReferenceWeights(source.Height, height, i, filter)).ToArray();

        var horizontal = new double[source.Height * width * 4];
        for (var y = 0; y < source.Height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                double r = 0, g = 0, b = 0, a = 0;
                for (var i = 0; i < source.Width; i++)
                {
                    var w = xWeights[x][i];
                    if (w == 0.0)
                        continue;

                    var p = source.GetPixel(i, y);
                    r += w * p.R * p.A / 255.0;
                    g += w * p.G * p.A / 255.0;
                    b += w * p.B * p.A / 255.0;
                    a += w * p.A;
                }

                var o = ((y * width) + x) * 4;
                horizontal[o] = r;
                horizontal[o + 1] = g;
                horizontal[o + 2] = b;
                horizontal[o + 3] = a;
            }
        }

        var result = PngImage.CreateTransparent(width, height);
        var sums = new double[4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                Array.Clear(sums);
                for (var j = 0; j < source.Height; j++)
                {
                    var w = yWeights[y][j];
                    if (w == 0.0)
                        continue;

                    var o = ((j * width) + x) * 4;
                    for (var k = 0; k < 4; k++)
                        sums[k] += w * horizontal[o + k];
                }

                var alpha = sums[3];
                if (!(alpha >= 0.5))
                    continue; // fica (0, 0, 0, 0)

                result.SetPixel(
                    x,
                    y,
                    new Rgba8(
                        ReferenceByte(sums[0] * 255.0 / alpha),
                        ReferenceByte(sums[1] * 255.0 / alpha),
                        ReferenceByte(sums[2] * 255.0 / alpha),
                        ReferenceByte(alpha)));
            }
        }

        return result;
    }
}
