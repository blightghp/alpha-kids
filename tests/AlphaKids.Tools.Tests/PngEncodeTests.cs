using System.IO.Compression;
using AlphaKids.AtlasPacker;

namespace AlphaKids.Tools.Tests;

/// <summary>Codificador PNG próprio: ida e volta exata, arquivo bem formado (conferido por um CRC independente) e filtros adaptativos.</summary>
public sealed class PngEncodeTests
{
    public static IEnumerable<object[]> ImageSizes()
    {
        (int Width, int Height)[] sizes = [(1, 1), (1, 7), (7, 1), (2, 2), (16, 16), (33, 17), (255, 3), (64, 64), (100, 1)];
        foreach (var (width, height) in sizes)
            yield return [width, height];
    }

    [Theory]
    [MemberData(nameof(ImageSizes))]
    public void EncodeThenDecode_RoundTripsEveryByteOfNoiseAndStructuredImages(int width, int height)
    {
        var rng = new Lcg((ulong)((width * 1000) + height));

        // Ruído total (todos os canais, inclusive alfa 0 com RGB arbitrário: o PNG guarda alfa direto, sem normalizar).
        var noise = PngImage.CreateTransparent(width, height);
        for (var i = 0; i < noise.Pixels.Length; i++)
            noise.Pixels[i] = rng.NextByte();

        // Gradientes suaves em ambos os eixos (exercitam Sub, Up, Average e Paeth).
        var smooth = PngImage.CreateTransparent(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
                smooth.SetPixel(x, y, new Rgba8((byte)(x * 3), (byte)(y * 5), (byte)((x + y) * 2), (byte)(255 - x)));
        }

        foreach (var image in new[] { noise, smooth })
        {
            var decoded = PngCodec.Decode(PngCodec.Encode(image));

            Assert.Equal(width, decoded.Width);
            Assert.Equal(height, decoded.Height);
            Assert.Equal(image.Pixels, decoded.Pixels);
        }
    }

    [Fact]
    public void Encode_WritesAWellFormedRgba8FileWithOnlyCriticalChunks()
    {
        var image = PngImage.CreateFilled(5, 4, new Rgba8(10, 20, 30, 40));
        var png = PngCodec.Encode(image);

        Assert.Equal(PngTestBuilder.Signature, png[..8]);
        var header = PngCodec.ReadHeader(png);
        Assert.Equal(new PngHeader(5, 4, 8, PngColorType.TruecolorAlpha, Interlaced: false), header);

        var chunks = PngTestBuilder.Split(png);
        Assert.Equal("IHDR", chunks[0].Type);
        Assert.Equal("IEND", chunks[^1].Type);
        Assert.Empty(chunks[^1].Data);
        Assert.All(chunks.Skip(1).SkipLast(1), c => Assert.Equal("IDAT", c.Type));
        Assert.Contains(chunks, c => c.Type == "IDAT");

        // O CRC embutido em cada chunk bate com o CRC bit a bit independente (e a soma dos tamanhos fecha o arquivo).
        var position = 8;
        foreach (var chunk in chunks)
        {
            var crcInput = System.Text.Encoding.ASCII.GetBytes(chunk.Type).Concat(chunk.Data).ToArray();
            var stored = (uint)((png[position + 8 + chunk.Data.Length] << 24)
                | (png[position + 9 + chunk.Data.Length] << 16)
                | (png[position + 10 + chunk.Data.Length] << 8)
                | png[position + 11 + chunk.Data.Length]);
            Assert.Equal(PngTestBuilder.Crc32(crcInput), stored);
            position += 12 + chunk.Data.Length;
        }

        Assert.Equal(png.Length, position);
    }

    [Fact]
    public void Encode_IsDeterministic()
    {
        var rng = new Lcg(5);
        var image = PngImage.CreateTransparent(40, 30);
        for (var i = 0; i < image.Pixels.Length; i++)
            image.Pixels[i] = (byte)(rng.NextByte() & 0xC0);

        Assert.Equal(PngCodec.Encode(image), PngCodec.Encode(image));
        Assert.Equal(PngCodec.Encode(image), PngCodec.Encode(image.Clone()));
    }

    [Fact]
    public void Encode_UsesSubForTheFirstRowAndUpForRepeatedRows()
    {
        // Linhas idênticas e lisas: a 1ª usa Sub (só o 1º pixel sobra; o empate com Paeth fica com o menor tipo);
        // nas demais, Up e Paeth zeram a linha e o empate também fica com o menor tipo (Up).
        var repeated = PngImage.CreateFilled(8, 6, new Rgba8(200, 100, 50, 255));

        Assert.Equal([1, 2, 2, 2, 2, 2], FilterTypesOf(repeated));
    }

    [Fact]
    public void Encode_ChoosesTheFilterWithTheSmallestSumOfSignedAbsoluteValuesForEveryRow()
    {
        var rng = new Lcg(11);
        var noise = PngImage.CreateTransparent(23, 12);
        for (var i = 0; i < noise.Pixels.Length; i++)
            noise.Pixels[i] = rng.NextByte();

        var ramp = PngImage.CreateTransparent(32, 16);
        var mixed = PngImage.CreateTransparent(32, 16);
        for (var y = 0; y < 16; y++)
        {
            for (var x = 0; x < 32; x++)
            {
                ramp.SetPixel(x, y, new Rgba8((byte)(x * 2), (byte)(y * 4), (byte)(x + y), 255));
                mixed.SetPixel(x, y, (y % 4) switch
                {
                    0 => new Rgba8(7, 7, 7, 255),
                    1 => new Rgba8((byte)(x * 5), (byte)(x * 5), (byte)(x * 5), 255),
                    2 => new Rgba8(rng.NextByte(), rng.NextByte(), rng.NextByte(), 255),
                    _ => new Rgba8((byte)(y * 9), (byte)(255 - (x * 3)), (byte)x, 255),
                });
            }
        }

        foreach (var image in new[] { noise, ramp, mixed })
            Assert.Equal(ExpectedFilterTypes(image), FilterTypesOf(image));
    }

    [Fact]
    public void Encode_CompressesSmoothImagesFarBelowTheRawSize()
    {
        var image = PngImage.CreateTransparent(256, 256);
        for (var y = 0; y < 256; y++)
        {
            for (var x = 0; x < 256; x++)
                image.SetPixel(x, y, new Rgba8((byte)x, (byte)y, (byte)(x ^ y), 255));
        }

        var png = PngCodec.Encode(image);

        Assert.True(png.Length < image.Pixels.Length / 4, $"{png.Length} bytes para {image.Pixels.Length} brutos");
    }

    [Fact]
    public void Encode_RejectsNull() => Assert.Throws<ArgumentNullException>(() => PngCodec.Encode(null!));

    /// <summary>Heurística da especificação reimplementada com os filtros do montador independente: menor soma dos |valores com sinal|, empate → menor tipo.</summary>
    private static int[] ExpectedFilterTypes(PngImage image)
    {
        var stride = image.Stride;
        var previous = new byte[stride];
        var filters = new int[image.Height];
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.Pixels.AsSpan(y * stride, stride).ToArray();
            var best = 0;
            var bestScore = long.MaxValue;
            for (var type = 0; type < 5; type++)
            {
                var score = PngTestBuilder.ApplyFilter(type, row, previous, 4).Sum(b => (long)Math.Abs((int)(sbyte)b));
                if (score < bestScore)
                {
                    best = type;
                    bestScore = score;
                }
            }

            filters[y] = best;
            previous = row;
        }

        return filters;
    }

    /// <summary>Lê, no fluxo zlib de um PNG gerado, o byte de filtro de cada linha.</summary>
    private static int[] FilterTypesOf(PngImage image)
    {
        var png = PngCodec.Encode(image);
        var idat = PngTestBuilder.Split(png).Where(c => c.Type == "IDAT").SelectMany(c => c.Data).ToArray();

        using var input = new MemoryStream(idat);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        var line = new byte[(image.Width * 4) + 1];
        var filters = new int[image.Height];
        for (var y = 0; y < image.Height; y++)
        {
            zlib.ReadExactly(line);
            filters[y] = line[0];
        }

        return filters;
    }
}
