using System.Text;
using AlphaKids.AtlasPacker;

namespace AlphaKids.Tools.Tests;

/// <summary>CRC-32 dos chunks PNG e Adler-32 do fluxo zlib: vetores conhecidos e conferência contra implementações ingênuas.</summary>
public sealed class ChecksumTests
{
    [Fact]
    public void Crc32_KnownVectors()
    {
        Assert.Equal(0xCBF43926u, Crc32.Compute("123456789"u8));
        Assert.Equal(0u, Crc32.Compute([]));
        Assert.Equal(0xAE426082u, Crc32.Compute("IEND"u8)); // o CRC que fecha todo arquivo PNG
        Assert.Equal(0x414FA339u, Crc32.Compute("The quick brown fox jumps over the lazy dog"u8));
    }

    [Fact]
    public void Crc32_IncrementalUpdateEqualsOneShot()
    {
        var data = Encoding.ASCII.GetBytes("IDAT-dados-de-teste-0123456789");
        var state = Crc32.Initial;
        state = Crc32.Update(state, data.AsSpan(0, 4));
        state = Crc32.Update(state, data.AsSpan(4, 11));
        state = Crc32.Update(state, data.AsSpan(15));

        Assert.Equal(Crc32.Compute(data), Crc32.Finish(state));
    }

    [Fact]
    public void Crc32_TableImplementationMatchesIndependentBitwiseImplementation()
    {
        var rng = new Lcg(99);
        for (var length = 0; length < 300; length += 7)
        {
            var data = new byte[length];
            for (var i = 0; i < data.Length; i++)
                data[i] = rng.NextByte();

            Assert.Equal(PngTestBuilder.Crc32(data), Crc32.Compute(data));
        }
    }

    [Fact]
    public void Adler32_KnownVectors()
    {
        Assert.Equal(1u, Adler32.Update(Adler32.Initial, []));
        Assert.Equal(0x11E60398u, Adler32.Update(Adler32.Initial, "Wikipedia"u8));
        Assert.Equal(0x024D0127u, Adler32.Update(Adler32.Initial, "abc"u8)); // a = 295, b = 98 + 196 + 295 = 589
    }

    [Fact]
    public void Adler32_LongInputsMatchNaiveImplementationAndIncrementalUpdates()
    {
        // 200 000 bytes 0xFF obrigam vários blocos (5552) e testam o limite de estouro dos acumuladores de 32 bits.
        var data = new byte[200_000];
        Array.Fill(data, (byte)0xFF);
        for (var i = 0; i < data.Length; i += 13)
            data[i] = (byte)(i * 31);

        uint a = 1, b = 0;
        foreach (var value in data)
        {
            a = (a + value) % 65521;
            b = (b + a) % 65521;
        }

        var expected = (b << 16) | a;
        Assert.Equal(expected, Adler32.Update(Adler32.Initial, data));

        var incremental = Adler32.Update(Adler32.Initial, data.AsSpan(0, 77_777));
        incremental = Adler32.Update(incremental, data.AsSpan(77_777));
        Assert.Equal(expected, incremental);
    }
}

/// <summary>Contêiner de pixels <see cref="PngImage"/>: validações e acessores.</summary>
public sealed class PngImageTests
{
    [Fact]
    public void Constructor_RejectsWrongBufferLengthAndOutOfRangeSizes()
    {
        Assert.Throws<ArgumentNullException>(() => new PngImage(1, 1, null!));
        Assert.Throws<ArgumentException>(() => new PngImage(2, 2, new byte[15]));
        Assert.Throws<ArgumentException>(() => new PngImage(2, 2, new byte[17]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PngImage(0, 2, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PngImage(2, -1, new byte[8]));
        Assert.Throws<ArgumentOutOfRangeException>(() => PngImage.CreateTransparent(PngImage.MaxDimension + 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => PngImage.CreateTransparent(1, PngImage.MaxDimension + 1));
    }

    [Fact]
    public void CreateTransparent_IsAllZeroAndFilledUsesTheColor()
    {
        var transparent = PngImage.CreateTransparent(3, 2);
        Assert.Equal(3 * 2 * 4, transparent.Pixels.Length);
        Assert.All(transparent.Pixels, b => Assert.Equal(0, b));
        Assert.Equal(12, transparent.Stride);

        var filled = PngImage.CreateFilled(2, 2, new Rgba8(1, 2, 3, 4));
        for (var y = 0; y < 2; y++)
        {
            for (var x = 0; x < 2; x++)
                Assert.Equal(new Rgba8(1, 2, 3, 4), filled.GetPixel(x, y));
        }
    }

    [Fact]
    public void GetPixelSetPixelAndRows_AddressTheRightBytes()
    {
        var image = PngImage.CreateTransparent(3, 2);
        image.SetPixel(2, 1, new Rgba8(10, 20, 30, 40));

        Assert.Equal(new Rgba8(10, 20, 30, 40), image.GetPixel(2, 1));
        Assert.Equal(new byte[] { 10, 20, 30, 40 }, image.Pixels.AsSpan(((1 * 3) + 2) * 4, 4).ToArray());
        Assert.Equal(12, image.GetRow(1).Length);
        Assert.Equal(40, image.GetRow(1)[11]);

        Assert.Throws<ArgumentOutOfRangeException>(() => image.GetPixel(3, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.GetPixel(0, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.GetPixel(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.SetPixel(0, -1, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.GetRow(2));
    }

    [Fact]
    public void CloneAndPixelsEqual_AreIndependentAndContentBased()
    {
        var image = PngImage.CreateFilled(2, 2, new Rgba8(9, 8, 7, 6));
        var clone = image.Clone();

        Assert.NotSame(image.Pixels, clone.Pixels);
        Assert.True(image.PixelsEqual(clone));

        clone.SetPixel(1, 1, new Rgba8(0, 0, 0, 0));
        Assert.False(image.PixelsEqual(clone));
        Assert.Equal(new Rgba8(9, 8, 7, 6), image.GetPixel(1, 1));

        Assert.False(image.PixelsEqual(PngImage.CreateFilled(2, 1, new Rgba8(9, 8, 7, 6))));
    }
}
