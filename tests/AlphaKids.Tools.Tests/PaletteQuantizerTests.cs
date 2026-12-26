using AlphaKids.AtlasPacker;

namespace AlphaKids.Tools.Tests;

/// <summary>Paleta de 256 cores das páginas ilustradas: exata quando cabe, fiel e determinística quando não cabe.</summary>
public sealed class PaletteQuantizerTests
{
    [Fact]
    public void Quantize_ImageWithFewColors_IsExact()
    {
        var image = PngImage.CreateTransparent(20, 12);
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
                image.SetPixel(x, y, new Rgba8((byte)(x * 12), (byte)(y * 20), 200, x < 3 ? (byte)0 : (byte)255));
        }

        var result = PaletteQuantizer.Quantize(image);

        Assert.Equal(image.Pixels, result.Image.Pixels);
        Assert.Equal(0, result.HighError);
        Assert.True(PaletteQuantizer.IsAcceptable(result));
    }

    [Fact]
    public void Quantize_GradientWithSoftEdges_StaysCloseAndKeepsTransparency()
    {
        var image = Gradient(256, 160);

        var first = PaletteQuantizer.Quantize(image);
        var second = PaletteQuantizer.Quantize(image);

        Assert.Equal(first.Indices, second.Indices);
        Assert.Equal(first.Palette, second.Palette);
        Assert.InRange(first.Palette.Length / 4, 1, PaletteQuantizer.PaletteSize);
        Assert.True(PaletteQuantizer.IsAcceptable(first), $"erro médio {first.MeanError:0.00}, p99 {first.HighError}");
        for (var i = 3; i < image.Pixels.Length; i += 4)
        {
            // Transparente continua transparente; o visível continua visível.
            Assert.Equal(image.Pixels[i] == 0, first.Image.Pixels[i] == 0);
        }
    }

    [Fact]
    public void Quantize_WithRegions_KeepsTheExtrusionRingEqualToTheEdge()
    {
        var image = Gradient(96, 64);
        var region = (X: 20, Y: 10, Width: 50, Height: 40);
        for (var y = region.Y - 1; y <= region.Y + region.Height; y++)
        {
            for (var x = region.X - 1; x <= region.X + region.Width; x++)
            {
                var sx = Math.Clamp(x, region.X, region.X + region.Width - 1);
                var sy = Math.Clamp(y, region.Y, region.Y + region.Height - 1);
                if (sx != x || sy != y)
                    Array.Copy(image.Pixels, ((sy * image.Width) + sx) * 4, image.Pixels, ((y * image.Width) + x) * 4, 4);
            }
        }

        var result = PaletteQuantizer.Quantize(image, [region]);

        for (var y = region.Y - 1; y <= region.Y + region.Height; y++)
        {
            for (var x = region.X - 1; x <= region.X + region.Width; x++)
            {
                var sx = Math.Clamp(x, region.X, region.X + region.Width - 1);
                var sy = Math.Clamp(y, region.Y, region.Y + region.Height - 1);
                Assert.Equal(result.Indices[(sy * image.Width) + sx], result.Indices[(y * image.Width) + x]);
            }
        }
    }

    [Fact]
    public void EncodeIndexed_DecodesToTheQuantizedImage()
    {
        var image = Gradient(64, 48);
        var result = PaletteQuantizer.Quantize(image);

        var png = PngEncoder.EncodeIndexed(image.Width, image.Height, result.Indices, result.Palette);
        var decoded = PngCodec.Decode(png);

        Assert.Equal(PngColorType.Indexed, PngCodec.ReadHeader(png).ColorType);
        Assert.Equal(result.Image.Pixels, decoded.Pixels);
    }

    [Fact]
    public void EncodeIndexed_RejectsIndexOutsideThePaletteAndWrongLength()
    {
        byte[] palette = [0, 0, 0, 255, 255, 255, 255, 255];

        Assert.Throws<ArgumentException>(() => PngEncoder.EncodeIndexed(2, 1, new byte[] { 0, 2 }, palette));
        Assert.Throws<ArgumentException>(() => PngEncoder.EncodeIndexed(2, 2, new byte[] { 0, 1 }, palette));
        Assert.Throws<ArgumentException>(() => PngEncoder.EncodeIndexed(1, 1, new byte[] { 0 }, palette.AsSpan(0, 3)));
    }

    // Degradê de céu com um disco de borda suave: milhares de cores e alfa parcial.
    private static PngImage Gradient(int width, int height)
    {
        var image = PngImage.CreateTransparent(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var distance = Math.Sqrt(((x - (width / 2)) * (x - (width / 2))) + ((y - (height / 2)) * (y - (height / 2))));
                var alpha = (byte)Math.Clamp((height - distance) * 16, 0, 255);
                image.SetPixel(x, y, new Rgba8(
                    (byte)(255 - (y * 80 / height)),
                    (byte)(150 + (x * 90 / width)),
                    (byte)(120 + (y * 100 / height)),
                    alpha));
            }
        }

        return image;
    }
}
