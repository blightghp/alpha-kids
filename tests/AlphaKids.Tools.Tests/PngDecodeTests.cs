using AlphaKids.AtlasPacker;

namespace AlphaKids.Tools.Tests;

/// <summary>
/// Decodificador PNG próprio: todos os tipos de cor, profundidades, filtros e entrelaçamento, comparados com um modelo
/// independente (<see cref="PngTestBuilder"/>), além de vetores montados byte a byte à mão.
/// </summary>
public sealed class PngDecodeTests
{
    public static IEnumerable<object[]> FormatMatrix()
    {
        foreach (var (colorType, bitDepth) in PngTestBuilder.AllFormats)
        {
            foreach (var interlaced in new[] { false, true })
            {
                for (var filterKind = 0; filterKind <= 5; filterKind++)
                    yield return [colorType, bitDepth, interlaced, filterKind];
            }
        }
    }

    [Theory]
    [MemberData(nameof(FormatMatrix))]
    public void Decode_EveryColorTypeBitDepthFilterAndInterlace_MatchesTheIndependentModel(
        int colorType,
        int bitDepth,
        bool interlaced,
        int filterKind)
    {
        var seed = (ulong)((colorType * 100_000) + (bitDepth * 1000) + (filterKind * 10) + (interlaced ? 1 : 0));
        var spec = PngTestBuilder.RandomSpec(colorType, bitDepth, 13, 11, interlaced, PngTestBuilder.FilterPlanFor(filterKind), seed);

        var image = PngCodec.Decode(PngTestBuilder.Build(spec));

        Assert.Equal(13, image.Width);
        Assert.Equal(11, image.Height);
        Assert.Equal(PngTestBuilder.ExpectedRgba(spec), image.Pixels);
    }

    [Fact]
    public void Decode_AdamSevenGeometry_HandlesEveryEdgeSizeIncludingEmptyPasses()
    {
        (int ColorType, int BitDepth)[] formats = [(6, 8), (0, 1), (3, 2), (2, 16), (0, 4), (4, 8), (3, 8)];
        int[] widths = [1, 2, 3, 4, 5, 6, 7, 8, 9, 15, 16, 17];
        int[] heights = [1, 2, 3, 4, 5, 8, 9, 17];

        var seed = 1UL;
        foreach (var (colorType, bitDepth) in formats)
        {
            foreach (var width in widths)
            {
                foreach (var height in heights)
                {
                    foreach (var interlaced in new[] { false, true })
                    {
                        var spec = PngTestBuilder.RandomSpec(colorType, bitDepth, width, height, interlaced, [0, 1, 2, 3, 4], seed++);
                        var image = PngCodec.Decode(PngTestBuilder.Build(spec));

                        Assert.True(
                            PngTestBuilder.ExpectedRgba(spec).AsSpan().SequenceEqual(image.Pixels),
                            $"tipo {colorType}/{bitDepth} bits, {width}×{height}, entrelaçado={interlaced}");
                    }
                }
            }
        }
    }

    [Fact]
    public void Decode_SubByteGrayscale_ScalesToTheFullRangeExactly()
    {
        // 1 bit, 8 pixels: 1 0 1 1 0 0 1 0 → 0b10110010
        AssertPixels(Handmade(8, 1, 1, 0, [0x00, 0xB2]), Gray(255, 0, 255, 255, 0, 0, 255, 0));

        // 2 bits, 5 pixels: 0 1 2 3 2 → 00 01 10 11 | 10 + preenchimento
        AssertPixels(Handmade(5, 1, 2, 0, [0x00, 0x1B, 0x80]), Gray(0, 85, 170, 255, 170));

        // 4 bits, 3 pixels: 0 8 15 → 0x08 0xF0
        AssertPixels(Handmade(3, 1, 4, 0, [0x00, 0x08, 0xF0]), Gray(0, 136, 255));
    }

    [Fact]
    public void Decode_SixteenBitSamples_RoundToTheNearestByteInsteadOfTruncating()
    {
        ushort[] samples = [0x0000, 0x0080, 0x0081, 0x00FF, 0x0100, 0x7F7F, 0x8000, 0xFF00, 0xFFFF];
        var raw = new List<byte> { 0 };
        foreach (var s in samples)
        {
            raw.Add((byte)(s >> 8));
            raw.Add((byte)s);
        }

        // 128/257 = 0,498 → 0; 129/257 = 0,502 → 1; 255/257 → 1 (truncar daria 0); 32768/257 = 127,5 → 128.
        AssertPixels(Handmade(9, 1, 16, 0, raw.ToArray()), Gray(0, 0, 1, 1, 1, 127, 128, 254, 255));

        // RGBA de 16 bits: (0xFFFF, 0x8000, 0x0100, 0x00FF) → (255, 128, 1, 1)
        byte[] rgba16 = [0x00, 0xFF, 0xFF, 0x80, 0x00, 0x01, 0x00, 0x00, 0xFF];
        AssertPixels(Handmade(1, 1, 16, 6, rgba16), [255, 128, 1, 1]);
    }

    [Fact]
    public void Decode_IndexedPalette_AppliesPerEntryAlphaAndAcceptsFewerEntriesThanTheDepthAllows()
    {
        byte[] palette = [255, 0, 0, 0, 255, 0, 0, 0, 255, 10, 20, 30];

        // tRNS só tem 2 entradas: as demais ficam opacas.
        var withAlpha = Handmade(4, 1, 2, 3, [0x00, 0x1B], palette, trns: [0, 128]);
        AssertPixels(withAlpha, [255, 0, 0, 0, 0, 255, 0, 128, 0, 0, 255, 255, 10, 20, 30, 255]);

        // 2 bits permitem 4 entradas; uma paleta de 3 é válida enquanto os índices ficarem de 0 a 2.
        var shortPalette = Handmade(3, 1, 2, 3, [0x00, 0x18], palette[..9]);
        AssertPixels(shortPalette, [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255]);
    }

    [Fact]
    public void Decode_GrayscaleColorKey_MakesOnlyMatchingSamplesTransparent()
    {
        // 4 bits, chave 7: o valor de 2 bytes do tRNS só usa os 4 bits baixos.
        var spec4 = new PngSpec
        {
            Width = 4, Height = 1, BitDepth = 4, ColorType = 0, Samples = [7, 8, 7, 0], Trns = [0x00, 0x07],
        };
        AssertPixels(PngTestBuilder.Build(spec4), [119, 119, 119, 0, 136, 136, 136, 255, 119, 119, 119, 0, 0, 0, 0, 255]);

        // 16 bits: a chave é comparada com a amostra completa; 0x1234 e 0x1235 viram o mesmo tom de 8 bits, mas só a primeira é transparente.
        var spec16 = new PngSpec
        {
            Width = 2, Height = 1, BitDepth = 16, ColorType = 0, Samples = [0x1234, 0x1235], Trns = [0x12, 0x34],
        };
        AssertPixels(PngTestBuilder.Build(spec16), [18, 18, 18, 0, 18, 18, 18, 255]);
    }

    [Fact]
    public void Decode_TruecolorColorKey_RequiresAllThreeChannelsToMatch()
    {
        var spec8 = new PngSpec
        {
            Width = 4,
            Height = 1,
            BitDepth = 8,
            ColorType = 2,
            Samples = [10, 20, 30, 1, 2, 3, 10, 20, 30, 10, 20, 31],
            Trns = [0, 10, 0, 20, 0, 30],
        };
        AssertPixels(PngTestBuilder.Build(spec8), [10, 20, 30, 0, 1, 2, 3, 255, 10, 20, 30, 0, 10, 20, 31, 255]);

        var spec16 = new PngSpec
        {
            Width = 2,
            Height = 1,
            BitDepth = 16,
            ColorType = 2,
            Samples = [0x1234, 0x5678, 0x9ABC, 0x1234, 0x5678, 0x9ABD],
            Trns = [0x12, 0x34, 0x56, 0x78, 0x9A, 0xBC],
        };
        // 0x1234 → 18, 0x5678 → 86, 0x9ABC (39612) / 257 = 154,13 → 154; 0x9ABD também → 154, mas a 16 bits já difere da chave.
        AssertPixels(PngTestBuilder.Build(spec16), [18, 86, 154, 0, 18, 86, 154, 255]);
    }

    [Fact]
    public void Decode_SplitIdatChunks_ConcatenatesTheZlibStream()
    {
        foreach (var interlaced in new[] { false, true })
        {
            foreach (var chunkSize in new[] { 1, 3, 17, 1000 })
            {
                var spec = PngTestBuilder.RandomSpec(6, 8, 21, 9, interlaced, [0, 1, 2, 3, 4], seed: 77, idatChunkSize: chunkSize);
                var chunks = PngTestBuilder.BuildChunks(spec);
                Assert.Contains(chunks, c => c.Type == "IDAT");

                var image = PngCodec.Decode(PngTestBuilder.Assemble(chunks));
                Assert.Equal(PngTestBuilder.ExpectedRgba(spec), image.Pixels);
            }
        }
    }

    [Fact]
    public void Decode_ZeroLengthIdatChunksBetweenDataChunks_AreAccepted()
    {
        var spec = PngTestBuilder.RandomSpec(6, 8, 16, 16, interlaced: false, [0, 1, 2, 3, 4], seed: 5, idatChunkSize: 40);
        var chunks = PngTestBuilder.BuildChunks(spec);
        var firstIdat = chunks.FindIndex(c => c.Type == "IDAT");
        chunks.Insert(firstIdat + 1, new RawChunk("IDAT", []));
        chunks.Insert(firstIdat + 3, new RawChunk("IDAT", []));

        var image = PngCodec.Decode(PngTestBuilder.Assemble(chunks));

        Assert.Equal(PngTestBuilder.ExpectedRgba(spec), image.Pixels);
    }

    [Fact]
    public void Decode_AncillaryChunksBeforeAndAfterIdat_AreSkipped()
    {
        var spec = PngTestBuilder.RandomSpec(2, 8, 7, 5, interlaced: false, [4], seed: 9);
        var chunks = PngTestBuilder.BuildChunks(spec);

        chunks.Insert(1, new RawChunk("gAMA", [0x00, 0x01, 0x86, 0xA0]));
        chunks.Insert(2, new RawChunk("sRGB", [0]));
        chunks.Insert(3, new RawChunk("pHYs", [0, 0, 0x0B, 0x13, 0, 0, 0x0B, 0x13, 1]));
        chunks.Insert(4, new RawChunk("tEXt", "Comment\0comentário"u8.ToArray()));
        chunks.Insert(5, new RawChunk("abCD", [1, 2, 3])); // auxiliar desconhecido (1ª letra minúscula)
        chunks.Insert(chunks.Count - 1, new RawChunk("tIME", [0x07, 0xEA, 12, 9, 10, 20, 30]));
        chunks.Insert(chunks.Count - 1, new RawChunk("zzZZ", []));

        var image = PngCodec.Decode(PngTestBuilder.Assemble(chunks));

        Assert.Equal(PngTestBuilder.ExpectedRgba(spec), image.Pixels);
    }

    [Fact]
    public void Decode_SuggestedPaletteInTruecolorImages_IsAcceptedAndIgnored()
    {
        foreach (var (colorType, bitDepth) in new[] { (2, 8), (6, 8), (2, 16), (6, 16) })
        {
            var spec = PngTestBuilder.RandomSpec(colorType, bitDepth, 5, 4, interlaced: false, [0], seed: 21);
            var chunks = PngTestBuilder.BuildChunks(spec);
            chunks.Insert(1, new RawChunk("PLTE", [1, 2, 3, 4, 5, 6, 7, 8, 9]));

            var image = PngCodec.Decode(PngTestBuilder.Assemble(chunks));

            Assert.Equal(PngTestBuilder.ExpectedRgba(spec), image.Pixels);
        }
    }

    [Fact]
    public void Decode_CompressionLevelsAndStoredBlocks_AllDecodeIdentically()
    {
        var baseSpec = PngTestBuilder.RandomSpec(6, 8, 30, 20, interlaced: false, [0, 1, 2, 3, 4], seed: 31);
        var expected = PngTestBuilder.ExpectedRgba(baseSpec);

        foreach (var level in new[] { System.IO.Compression.CompressionLevel.NoCompression, System.IO.Compression.CompressionLevel.Fastest, System.IO.Compression.CompressionLevel.SmallestSize })
        {
            var spec = PngTestBuilder.RandomSpec(6, 8, 30, 20, interlaced: false, [0, 1, 2, 3, 4], seed: 31);
            var withLevel = new PngSpec
            {
                Width = spec.Width, Height = spec.Height, BitDepth = spec.BitDepth, ColorType = spec.ColorType,
                Samples = spec.Samples, FilterPlan = spec.FilterPlan, Compression = level,
            };

            Assert.Equal(expected, PngCodec.Decode(PngTestBuilder.Build(withLevel)).Pixels);
        }
    }

    [Fact]
    public void Decode_ByteArrayAndSliceOfLargerBuffer_Work()
    {
        var spec = PngTestBuilder.RandomSpec(6, 8, 4, 4, interlaced: false, [0], seed: 3);
        var png = PngTestBuilder.Build(spec);

        // O decodificador recebe um ReadOnlySpan: uma fatia de um buffer maior (sem cópia) é suficiente.
        var padded = new byte[png.Length + 100];
        png.CopyTo(padded, 50);
        var image = PngCodec.Decode(padded.AsSpan(50, png.Length));

        Assert.Equal(PngTestBuilder.ExpectedRgba(spec), image.Pixels);
    }

    [Fact]
    public void Decode_LargeHighlyCompressibleImage_IsNotMistakenForABomb()
    {
        // Imagem lisa (zeros) de 3072×2048: razão de compressão perto do teto do deflate (~1000:1) — legítima.
        var image = PngImage.CreateTransparent(3072, 2048);
        var png = PngCodec.Encode(image);

        var decoded = PngCodec.Decode(png);

        Assert.Equal(3072, decoded.Width);
        Assert.Equal(2048, decoded.Height);
        Assert.True(decoded.PixelsEqual(image));
    }

    // ───────────────────────────── ReadHeader ─────────────────────────────

    [Fact]
    public void ReadHeader_ReportsEveryFieldAndOnlyNeedsTheFirst33Bytes()
    {
        foreach (var (colorType, bitDepth) in PngTestBuilder.AllFormats)
        {
            foreach (var interlaced in new[] { false, true })
            {
                var spec = PngTestBuilder.RandomSpec(colorType, bitDepth, 9, 7, interlaced, [0], seed: 4);
                var png = PngTestBuilder.Build(spec);

                var header = PngCodec.ReadHeader(png.AsSpan(0, PngCodec.HeaderBytes));

                Assert.Equal(new PngHeader(9, 7, bitDepth, (PngColorType)colorType, interlaced), header);
            }
        }

        Assert.Equal(33, PngCodec.HeaderBytes);
    }

    [Fact]
    public void ReadHeader_RejectsShortCorruptedAndOversizedHeaders()
    {
        var png = PngTestBuilder.Build(PngTestBuilder.SimpleRgba(4, 4));

        Assert.Throws<FormatException>(() => PngCodec.ReadHeader(png.AsSpan(0, 32)));
        Assert.Throws<FormatException>(() => PngCodec.ReadHeader([]));

        var corrupted = (byte[])png.Clone();
        corrupted[16] ^= 0x01; // largura: o CRC do IHDR deixa de bater
        var ex = Assert.Throws<FormatException>(() => PngCodec.ReadHeader(corrupted));
        Assert.Contains("CRC", ex.Message, StringComparison.Ordinal);

        var oversized = PngTestBuilder.Assemble([new RawChunk("IHDR", PngTestBuilder.Ihdr(PngImage.MaxDimension + 1, 4, 8, 6))]);
        var big = Assert.Throws<FormatException>(() => PngCodec.ReadHeader(oversized));
        Assert.Contains("limite", big.Message, StringComparison.Ordinal);
    }

    // ───────────────────────────── Auxiliares ─────────────────────────────

    /// <summary>PNG montado byte a byte à mão: IHDR + (PLTE) + (tRNS) + IDAT com as linhas informadas (já com o byte de filtro) + IEND.</summary>
    private static byte[] Handmade(int width, int height, int bitDepth, int colorType, byte[] filteredRows, byte[]? palette = null, byte[]? trns = null)
    {
        var chunks = new List<RawChunk> { new("IHDR", PngTestBuilder.Ihdr(width, height, bitDepth, colorType)) };
        if (palette is not null)
            chunks.Add(new RawChunk("PLTE", palette));

        if (trns is not null)
            chunks.Add(new RawChunk("tRNS", trns));

        chunks.Add(new RawChunk("IDAT", PngTestBuilder.Zlib(filteredRows)));
        chunks.Add(new RawChunk("IEND", []));
        return PngTestBuilder.Assemble(chunks);
    }

    private static byte[] Gray(params byte[] values)
    {
        var rgba = new byte[values.Length * 4];
        for (var i = 0; i < values.Length; i++)
        {
            rgba[4 * i] = values[i];
            rgba[(4 * i) + 1] = values[i];
            rgba[(4 * i) + 2] = values[i];
            rgba[(4 * i) + 3] = 255;
        }

        return rgba;
    }

    private static void AssertPixels(byte[] png, byte[] expectedRgba)
    {
        var image = PngCodec.Decode(png);
        Assert.Equal(expectedRgba.Length, image.Pixels.Length);
        Assert.Equal(expectedRgba, image.Pixels);
    }
}
