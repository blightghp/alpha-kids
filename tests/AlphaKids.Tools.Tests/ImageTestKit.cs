using AlphaKids.AtlasPacker;

namespace AlphaKids.Tools.Tests;

/// <summary>Construtores e comparadores de <see cref="PngImage"/> compartilhados pelos testes das operações de imagem.</summary>
internal static class ImageTestKit
{
    /// <summary>Imagem com os pixels informados, linha a linha.</summary>
    public static PngImage FromPixels(int width, int height, params Rgba8[] pixels)
    {
        Assert.Equal(width * height, pixels.Length);
        var image = PngImage.CreateTransparent(width, height);
        for (var i = 0; i < pixels.Length; i++)
            image.SetPixel(i % width, i / width, pixels[i]);

        return image;
    }

    /// <summary>
    /// Ruído determinístico: cada canal aleatório; o alfa é 0 em <paramref name="transparentPercent"/>% dos pixels, 255 em outros
    /// <paramref name="opaquePercent"/>% e o restante fica em [<paramref name="minPartialAlpha"/>, 254].
    /// </summary>
    public static PngImage Noise(int width, int height, ulong seed, int transparentPercent = 0, int opaquePercent = 100, int minPartialAlpha = 1)
    {
        var rng = new Lcg(seed);
        var image = PngImage.CreateTransparent(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var roll = rng.Next(100);
                byte alpha;
                if (roll < transparentPercent)
                    alpha = 0;
                else if (roll < transparentPercent + opaquePercent)
                    alpha = 255;
                else
                    alpha = (byte)(minPartialAlpha + rng.Next(255 - minPartialAlpha));

                image.SetPixel(x, y, new Rgba8(rng.NextByte(), rng.NextByte(), rng.NextByte(), alpha));
            }
        }

        return image;
    }

    /// <summary>Troca linhas por colunas.</summary>
    public static PngImage Transpose(PngImage image)
    {
        var result = PngImage.CreateTransparent(image.Height, image.Width);
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
                result.SetPixel(y, x, image.GetPixel(x, y));
        }

        return result;
    }

    /// <summary>Espelha horizontalmente e/ou verticalmente.</summary>
    public static PngImage Mirror(PngImage image, bool horizontal, bool vertical)
    {
        var result = PngImage.CreateTransparent(image.Width, image.Height);
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var sx = horizontal ? image.Width - 1 - x : x;
                var sy = vertical ? image.Height - 1 - y : y;
                result.SetPixel(x, y, image.GetPixel(sx, sy));
            }
        }

        return result;
    }

    /// <summary>Falha com a posição e os dois pixels quando algum canal difere em mais de <paramref name="tolerance"/>.</summary>
    public static void AssertClose(PngImage expected, PngImage actual, int tolerance, string context = "")
    {
        Assert.Equal(expected.Width, actual.Width);
        Assert.Equal(expected.Height, actual.Height);
        for (var y = 0; y < expected.Height; y++)
        {
            for (var x = 0; x < expected.Width; x++)
            {
                var e = expected.GetPixel(x, y);
                var a = actual.GetPixel(x, y);
                var worst = Math.Max(
                    Math.Max(Math.Abs(e.R - a.R), Math.Abs(e.G - a.G)),
                    Math.Max(Math.Abs(e.B - a.B), Math.Abs(e.A - a.A)));
                Assert.True(worst <= tolerance, $"{context} pixel ({x}, {y}): esperado {e}, obtido {a}.");
            }
        }
    }
}
