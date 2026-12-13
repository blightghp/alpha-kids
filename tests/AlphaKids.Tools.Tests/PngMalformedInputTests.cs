using AlphaKids.AtlasPacker;

namespace AlphaKids.Tools.Tests;

/// <summary>
/// Entradas malformadas, adulteradas, grandes demais ou "bombas": o decodificador deve lançar <see cref="FormatException"/>
/// em pt-BR — pelo motivo certo — e nunca outro tipo de exceção nem alocar proporcionalmente a um tamanho não verificado.
/// </summary>
public sealed class PngMalformedInputTests
{
    private sealed record MalformedCase(string Name, string MessageFragment, Func<byte[]> Build);

    private static readonly MalformedCase[] Cases =
    [
        // ── assinatura, CRC, truncamento e ordem dos chunks ──
        new("empty", "assinatura", () => []),
        new("short-signature", "assinatura", () => PngTestBuilder.Signature[..5]),
        new("wrong-signature", "assinatura", () => Mutate(png => png[0] = 0x88)),
        new("signature-only", "IHDR", () => PngTestBuilder.Signature),
        new("bad-crc-ihdr", "CRC", () => Mutate(png => png[32] ^= 0x01)),
        new("bad-crc-idat-data", "CRC", () => Mutate(png => png[41] ^= 0x80)),
        new("bad-crc-iend", "CRC", () => Mutate(png => png[^1] ^= 0x01)),
        new("bad-crc-ancillary", "CRC", () => Mutate(png => png[41] ^= 0x01, c => c.Insert(1, new RawChunk("tEXt", "oi"u8.ToArray())))),
        new("truncated-in-chunk-header", "truncado", () => Valid()[..(8 + 2)]),
        new("truncated-in-idat-body", "truncado", () => Valid()[..60]),
        new("missing-iend", "IEND ausente", () => Chunks(c => c.RemoveAt(c.Count - 1))),
        new("missing-idat", "IDAT ausente", () => Chunks(c => c.RemoveAll(x => x.Type == "IDAT"))),
        new("idat-first", "IHDR", () => Chunks(c => c.Insert(0, c[^2]))),
        new("duplicate-ihdr", "IHDR duplicado", () => Chunks(c => c.Insert(1, c[0]))),
        new("non-consecutive-idat", "consecutivos", () => Chunks(c => c.Insert(2, new RawChunk("tEXt", [1])), chunkSize: 20)),
        new("bytes-after-iend", "depois do chunk IEND", () => [.. Valid(), 1, 2, 3]),
        new("chunk-after-iend", "depois do chunk IEND", () => [.. Valid(), .. PngTestBuilder.Chunk("tEXt", [1, 2])]),
        new("iend-not-empty", "IEND deve estar vazio", () => Chunks(c => c[^1] = new RawChunk("IEND", [1]))),
        new("unknown-critical-chunk", "crítico", () => Chunks(c => c.Insert(1, new RawChunk("ABCD", [1])))),
        new("invalid-chunk-type-characters", "tipo de chunk", () => Chunks(c => c.Insert(1, new RawChunk("ab1D", [1])))),

        // ── IHDR ──
        new("ihdr-wrong-length", "13 bytes", () => Chunks(c => c[0] = new RawChunk("IHDR", PngTestBuilder.Ihdr(6, 4, 8, 6)[..12]))),
        new("zero-width", "zero", () => WithHeader(PngTestBuilder.Ihdr(0, 4, 8, 6))),
        new("zero-height", "zero", () => WithHeader(PngTestBuilder.Ihdr(6, 0, 8, 6))),
        new("width-over-limit", "limite", () => WithHeader(PngTestBuilder.Ihdr(PngImage.MaxDimension + 1, 4, 8, 6))),
        new("height-over-limit", "limite", () => WithHeader(PngTestBuilder.Ihdr(4, PngImage.MaxDimension + 1, 8, 6))),
        new("width-uint-max", "limite", () => WithHeader([.. PngTestBuilder.BigEndian(0xFFFFFFFFu), .. PngTestBuilder.Ihdr(1, 4, 8, 6)[4..]])),
        new("color-type-1", "tipo de cor 1", () => WithHeader(PngTestBuilder.Ihdr(6, 4, 8, 1))),
        new("color-type-5", "tipo de cor 5", () => WithHeader(PngTestBuilder.Ihdr(6, 4, 8, 5))),
        new("gray-3-bits", "profundidade", () => WithHeader(PngTestBuilder.Ihdr(6, 4, 3, 0))),
        new("rgb-4-bits", "profundidade", () => WithHeader(PngTestBuilder.Ihdr(6, 4, 4, 2))),
        new("palette-16-bits", "profundidade", () => WithHeader(PngTestBuilder.Ihdr(6, 4, 16, 3))),
        new("gray-alpha-2-bits", "profundidade", () => WithHeader(PngTestBuilder.Ihdr(6, 4, 2, 4))),
        new("compression-method-1", "compressão", () => WithHeader(PngTestBuilder.Ihdr(6, 4, 8, 6, compression: 1))),
        new("filter-method-1", "método de filtro", () => WithHeader(PngTestBuilder.Ihdr(6, 4, 8, 6, filter: 1))),
        new("interlace-method-2", "entrelaçamento", () => WithHeader(PngTestBuilder.Ihdr(6, 4, 8, 6, interlace: 2))),

        // ── PLTE e tRNS ──
        new("indexed-without-plte", "PLTE", () => Chunks(c => c.RemoveAll(x => x.Type == "PLTE"), Indexed(2, 4, 4))),
        new("plte-after-idat", "antes do IDAT", () => Chunks(c => c.Insert(c.Count - 1, new RawChunk("PLTE", [1, 2, 3])))),
        new("duplicate-plte", "PLTE duplicado", () => Chunks(c => c.Insert(2, c[1]), Indexed(2, 4, 4))),
        new("plte-in-grayscale", "tons de cinza", () => Chunks(c => c.Insert(1, new RawChunk("PLTE", [1, 2, 3])), Gray(8))),
        new("plte-bad-length", "chunk PLTE tem", () => Chunks(c => c.Insert(1, new RawChunk("PLTE", [1, 2, 3, 4, 5, 6, 7])))),
        new("plte-empty", "chunk PLTE tem", () => Chunks(c => c.Insert(1, new RawChunk("PLTE", [])))),
        new("plte-too-many-entries", "entradas", () => Chunks(c => c[1] = new RawChunk("PLTE", new byte[15]), Indexed(2, 4, 4))),
        new("plte-after-trns", "antes do tRNS", () => Chunks(c => { c.Insert(1, new RawChunk("tRNS", new byte[6])); c.Insert(2, new RawChunk("PLTE", [1, 2, 3])); }, Rgb())),
        new("duplicate-trns", "tRNS duplicado", () => Chunks(c => { c.Insert(1, new RawChunk("tRNS", [0, 1])); c.Insert(2, new RawChunk("tRNS", [0, 1])); }, Gray(8))),
        new("trns-after-idat", "antes do IDAT", () => Chunks(c => c.Insert(c.Count - 1, new RawChunk("tRNS", [0, 1])), Gray(8))),
        new("trns-gray-wrong-length", "2 bytes", () => Chunks(c => c.Insert(1, new RawChunk("tRNS", [1])), Gray(8))),
        new("trns-rgb-wrong-length", "6 bytes", () => Chunks(c => c.Insert(1, new RawChunk("tRNS", [0, 1, 0, 2])), Rgb())),
        new("trns-indexed-before-plte", "depois do PLTE", () => Chunks(c => c.Insert(1, new RawChunk("tRNS", [0])), Indexed(2, 4, 4))),
        new("trns-indexed-too-long", "entradas para uma paleta", () => Chunks(c => c.Insert(2, new RawChunk("tRNS", new byte[5])), Indexed(2, 4, 4))),
        new("trns-with-alpha-channel", "canal alfa", () => Chunks(c => c.Insert(1, new RawChunk("tRNS", new byte[6])))),
        new("palette-index-out-of-range", "índice de paleta", () => Chunks(_ => { }, IndexedWithBadIndex())),

        // ── fluxo zlib e dados de imagem ──
        new("zlib-header-corrupt", "zlib", () => Chunks(c => ReplaceIdat(c, d => d[0] ^= 0xFF))),
        new("zlib-fdict-preset-dictionary", "FDICT", () => Chunks(c => ReplaceIdat(c, d => WithZlibHeader(d, 0x78, 0xBB)))),
        new("zlib-fdict-fcheck-repaired", "FDICT", () => Chunks(c => ReplaceIdat(c, d => WithZlibHeader(d, 0x78, FixedFlg(0x78, 0x20))))),
        new("zlib-fdict-with-dictid", "FDICT", () => Chunks(c => ReplaceIdat(c, d => [0x78, FixedFlg(0x78, 0x20), 0, 0, 0, 1, .. d[2..]]))),
        new("zlib-method-not-deflate", "método de compressão", () => Chunks(c => ReplaceIdat(c, d => WithZlibHeader(d, 0x77, FixedFlg(0x77, 0))))),
        new("zlib-window-too-large", "janela", () => Chunks(c => ReplaceIdat(c, d => WithZlibHeader(d, 0x88, FixedFlg(0x88, 0))))),
        new("zlib-fcheck-wrong", "FCHECK", () => Chunks(c => ReplaceIdat(c, d => WithZlibHeader(d, 0x78, 0x9D)))),
        new("zlib-adler-corrupt", "zlib",() => Chunks(c => ReplaceIdat(c, d => d[^1] ^= 0xFF))),
        new("zlib-trailer-missing", "Adler", () => Chunks(c => ReplaceIdat(c, d => d[..^4]))),
        new("zlib-trailing-garbage", "Adler", () => Chunks(c => ReplaceIdat(c, d => [.. d, 9, 9, 9]))),
        new("zlib-too-few-rows", "truncado", () => Chunks(c => ReplaceIdat(c, _ => PngTestBuilder.Zlib(Raw()[..^25])))),
        new("zlib-too-many-rows", "mais dados", () => Chunks(c => ReplaceIdat(c, _ => PngTestBuilder.Zlib([.. Raw(), .. new byte[25]])))),
        new("zlib-empty-idat", "curto demais", () => Chunks(c => ReplaceIdat(c, _ => []))),
        new("zlib-garbage-idat", "zlib", () => Chunks(c => ReplaceIdat(c, _ => [.. Enumerable.Range(1, 20).Select(i => (byte)(i * 37))]))),
        new("invalid-filter-type", "tipo de filtro", () => Chunks(c => ReplaceIdat(c, _ => PngTestBuilder.Zlib(WithFirstByte(Raw(), 7))))),
        new("interlaced-too-few-rows", "truncado", () => Chunks(c => ReplaceIdat(c, _ => PngTestBuilder.Zlib(InterlacedRaw()[..^3])), Interlaced())),
        new("huge-declared-image-tiny-data", "pequenos demais", () => WithHeader(PngTestBuilder.Ihdr(PngImage.MaxDimension, PngImage.MaxDimension, 8, 6), PngTestBuilder.Zlib(new byte[100]))),
    ];

    public static IEnumerable<object[]> CaseNames() => Cases.Select(c => new object[] { c.Name });

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Decode_MalformedInput_ThrowsFormatExceptionForTheRightReason(string name)
    {
        var malformed = Cases.Single(c => c.Name == name);
        var png = malformed.Build();

        var ex = Assert.Throws<FormatException>(() => PngCodec.Decode(png));

        Assert.Contains(malformed.MessageFragment, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Decode_EveryTruncatedPrefixOfAValidFile_ThrowsFormatException()
    {
        var specs = new[]
        {
            PngTestBuilder.SimpleRgba(5, 3, [1, 2, 3]),
            PngTestBuilder.RandomSpec(3, 2, 6, 5, interlaced: true, [4], seed: 8),
            PngTestBuilder.RandomSpec(0, 16, 4, 4, interlaced: false, [0, 1], seed: 9, idatChunkSize: 16),
        };

        foreach (var spec in specs)
        {
            var png = PngTestBuilder.Build(spec);
            for (var length = 0; length < png.Length; length++)
            {
                var prefix = png[..length];
                Assert.Throws<FormatException>(() => PngCodec.Decode(prefix));
            }

            // O arquivo inteiro continua válido (o laço acima não pode ter "estragado" nada).
            Assert.Equal(spec.Width * spec.Height * 4, PngCodec.Decode(png).Pixels.Length);
        }
    }

    [Fact]
    public void Decode_DeclaredHugeImageWithTinyData_IsRejectedBeforeAllocatingTheOutput()
    {
        var png = WithHeader(
            PngTestBuilder.Ihdr(PngImage.MaxDimension, PngImage.MaxDimension, 8, 6),
            PngTestBuilder.Zlib(new byte[100]));

        var before = GC.GetAllocatedBytesForCurrentThread();
        var ex = Assert.Throws<FormatException>(() => PngCodec.Decode(png));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Contains("bomba", ex.Message, StringComparison.Ordinal);
        Assert.True(allocated < 1_000_000, $"A rejeição alocou {allocated} bytes (a saída de 8192×8192 teria 268 MB).");
    }

    [Fact]
    public void Decode_StreamThatInflatesFarBeyondTheDeclaredImage_IsRejectedWithoutMaterializingIt()
    {
        // 32 MiB de zeros comprimem para ~32 KiB: uma bomba de descompressão para uma imagem 16×16 (1040 bytes de linhas).
        var png = WithHeader(PngTestBuilder.Ihdr(16, 16, 8, 6), PngTestBuilder.Zlib(new byte[32 * 1024 * 1024]));

        var before = GC.GetAllocatedBytesForCurrentThread();
        var ex = Assert.Throws<FormatException>(() => PngCodec.Decode(png));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Contains("mais dados", ex.Message, StringComparison.Ordinal);
        Assert.True(allocated < 2_000_000, $"A bomba alocou {allocated} bytes.");
    }

    [Fact]
    public void Decode_RandomlyMutatedFiles_OnlyEverThrowFormatException()
    {
        byte[][] originals =
        [
            PngTestBuilder.Build(PngTestBuilder.RandomSpec(6, 8, 9, 7, interlaced: false, [0, 1, 2, 3, 4], seed: 1)),
            PngTestBuilder.Build(PngTestBuilder.RandomSpec(3, 4, 11, 9, interlaced: true, [0, 1, 2, 3, 4], seed: 2)),
            PngTestBuilder.Build(PngTestBuilder.RandomSpec(0, 16, 5, 5, interlaced: true, [4], seed: 3)),
            PngTestBuilder.Build(PngTestBuilder.RandomSpec(4, 8, 8, 8, interlaced: false, [2], seed: 4)),
            PngTestBuilder.Build(PngTestBuilder.RandomSpec(2, 16, 7, 3, interlaced: true, [3], seed: 5, idatChunkSize: 25)),
        ];

        var rng = new Lcg(2024);
        for (var iteration = 0; iteration < 4000; iteration++)
        {
            var png = (byte[])originals[iteration % originals.Length].Clone();
            var mutations = 1 + rng.Next(3);
            for (var m = 0; m < mutations; m++)
                png[rng.Next(png.Length)] = rng.NextByte();

            // Metade das vezes o CRC é refeito, para que a adulteração atravesse a verificação de CRC e teste o resto.
            if (rng.Next(2) == 0)
                RepairCrcs(png);

            try
            {
                PngCodec.Decode(png);
            }
            catch (FormatException)
            {
                // esperado: arquivo corrompido recusado
            }
        }
    }

    [Fact]
    public void Decode_EveryPossibleZlibHeader_OnlyEverThrowsFormatException_AndNeverAcceptsAPresetDictionary()
    {
        // Fuzz exaustivo do cabeçalho zlib (65536 combinações) com todos os CRCs refeitos: antes da correção, os cabeçalhos
        // com FDICT e FCHECK válido faziam o ZLibStream lançar ZLibException (IOException) em vez de FormatException.
        var chunks = PngTestBuilder.BuildChunks(PngTestBuilder.SimpleRgba(6, 4));
        var idatIndex = chunks.FindIndex(c => c.Type == "IDAT");
        var original = chunks[idatIndex].Data;

        var accepted = 0;
        for (var header = 0; header <= 0xFFFF; header++)
        {
            var idat = (byte[])original.Clone();
            idat[0] = (byte)(header >> 8);
            idat[1] = (byte)header;
            chunks[idatIndex] = new RawChunk("IDAT", idat);
            var png = PngTestBuilder.Assemble(chunks);

            var hasPresetDictionary = (header & 0x20) != 0;
            try
            {
                PngCodec.Decode(png);
                accepted++;
                Assert.False(hasPresetDictionary, $"O cabeçalho zlib 0x{header:X4} (FDICT) foi aceito.");
            }
            catch (FormatException ex)
            {
                Assert.False(string.IsNullOrWhiteSpace(ex.Message));
            }
        }

        Assert.True(accepted > 0, "Nenhum cabeçalho zlib válido foi aceito: o teste não exercitou o caminho feliz.");
    }

    [Fact]
    public void Decode_LargestAllowedDimensions_AreAccepted()
    {
        var wide = PngImage.CreateFilled(PngImage.MaxDimension, 1, new Rgba8(1, 2, 3, 4));
        var tall = PngImage.CreateFilled(1, PngImage.MaxDimension, new Rgba8(5, 6, 7, 8));

        Assert.True(PngCodec.Decode(PngCodec.Encode(wide)).PixelsEqual(wide));
        Assert.True(PngCodec.Decode(PngCodec.Encode(tall)).PixelsEqual(tall));
    }

    // ───────────────────────────── Auxiliares ─────────────────────────────

    private static byte[] Valid() => PngTestBuilder.Build(PngTestBuilder.SimpleRgba(6, 4));

    private static byte[] Raw() => PngTestBuilder.InflatedStream(PngTestBuilder.SimpleRgba(6, 4));

    private static byte[] InterlacedRaw() => PngTestBuilder.InflatedStream(Interlaced());

    private static PngSpec Interlaced() => PngTestBuilder.RandomSpec(6, 8, 9, 9, interlaced: true, [0], seed: 6);

    private static PngSpec Gray(int bitDepth) => PngTestBuilder.RandomSpec(0, bitDepth, 6, 4, interlaced: false, [0], seed: 7);

    private static PngSpec Rgb() => PngTestBuilder.RandomSpec(2, 8, 6, 4, interlaced: false, [0], seed: 7);

    private static PngSpec Indexed(int bitDepth, int width, int height) =>
        PngTestBuilder.RandomSpec(3, bitDepth, width, height, interlaced: false, [0], seed: 7);

    /// <summary>Imagem indexada de 8 bits com paleta de 2 entradas e um pixel que usa o índice 5.</summary>
    private static PngSpec IndexedWithBadIndex() => new()
    {
        Width = 2,
        Height = 1,
        BitDepth = 8,
        ColorType = 3,
        Samples = [1, 5],
        Palette = [1, 2, 3, 4, 5, 6],
    };

    /// <summary>FLG com os bits de <paramref name="flagBits"/> (FLEVEL/FDICT) e o FCHECK que torna (CMF·256 + FLG) divisível por 31.</summary>
    private static byte FixedFlg(byte cmf, byte flagBits)
    {
        var flg = flagBits & 0xE0;
        var remainder = ((cmf * 256) + flg) % 31;
        return (byte)(remainder == 0 ? flg : flg + (31 - remainder));
    }

    private static byte[] WithZlibHeader(byte[] data, byte cmf, byte flg)
    {
        var copy = (byte[])data.Clone();
        copy[0] = cmf;
        copy[1] = flg;
        return copy;
    }

    private static byte[] WithFirstByte(byte[] data, byte value)
    {
        var copy = (byte[])data.Clone();
        copy[0] = value;
        return copy;
    }

    /// <summary>Arquivo válido (RGBA 6×4) com mutação nos bytes finais e, opcionalmente, nos chunks antes da montagem.</summary>
    private static byte[] Mutate(Action<byte[]> mutateBytes, Action<List<RawChunk>>? mutateChunks = null)
    {
        var chunks = PngTestBuilder.BuildChunks(PngTestBuilder.SimpleRgba(6, 4));
        mutateChunks?.Invoke(chunks);
        var png = PngTestBuilder.Assemble(chunks);
        mutateBytes(png);
        return png;
    }

    /// <summary>Monta a lista de chunks de <paramref name="spec"/> (padrão: RGBA 6×4), aplica a mutação e remonta com CRC corretos.</summary>
    private static byte[] Chunks(Action<List<RawChunk>> mutate, PngSpec? spec = null, int chunkSize = 0)
    {
        spec ??= PngTestBuilder.SimpleRgba(6, 4);
        if (chunkSize > 0)
        {
            spec = new PngSpec
            {
                Width = spec.Width, Height = spec.Height, BitDepth = spec.BitDepth, ColorType = spec.ColorType,
                Samples = spec.Samples, Palette = spec.Palette, Trns = spec.Trns, FilterPlan = spec.FilterPlan,
                Interlaced = spec.Interlaced, IdatChunkSize = chunkSize,
            };
        }

        var chunks = PngTestBuilder.BuildChunks(spec);
        mutate(chunks);
        return PngTestBuilder.Assemble(chunks);
    }

    private static void ReplaceIdat(List<RawChunk> chunks, Func<byte[], byte[]> transform)
    {
        var index = chunks.FindIndex(c => c.Type == "IDAT");
        chunks[index] = new RawChunk("IDAT", transform(chunks[index].Data));
    }

    private static void ReplaceIdat(List<RawChunk> chunks, Action<byte[]> mutateInPlace) =>
        ReplaceIdat(chunks, data =>
        {
            var copy = (byte[])data.Clone();
            mutateInPlace(copy);
            return copy;
        });

    /// <summary>Só IHDR (com os bytes informados), um IDAT e IEND — para testar a validação do cabeçalho isoladamente.</summary>
    private static byte[] WithHeader(byte[] ihdrData, byte[]? idatData = null) =>
        PngTestBuilder.Assemble(
        [
            new RawChunk("IHDR", ihdrData),
            new RawChunk("IDAT", idatData ?? PngTestBuilder.Zlib(new byte[200])),
            new RawChunk("IEND", []),
        ]);

    /// <summary>Recalcula o CRC de cada chunk (até onde a estrutura ainda fizer sentido).</summary>
    private static void RepairCrcs(byte[] png)
    {
        var position = 8;
        while (position + 12 <= png.Length)
        {
            var length = (uint)((png[position] << 24) | (png[position + 1] << 16) | (png[position + 2] << 8) | png[position + 3]);
            if (length > png.Length - position - 12)
                return;

            var crc = PngTestBuilder.Crc32(png.AsSpan(position + 4, 4 + (int)length).ToArray());
            var crcOffset = position + 8 + (int)length;
            png[crcOffset] = (byte)(crc >> 24);
            png[crcOffset + 1] = (byte)(crc >> 16);
            png[crcOffset + 2] = (byte)(crc >> 8);
            png[crcOffset + 3] = (byte)crc;
            position += 12 + (int)length;
        }
    }
}
