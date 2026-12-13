using System.IO.Compression;
using System.Text;

namespace AlphaKids.Tools.Tests;

/// <summary>Chunk PNG bruto (tipo de 4 letras + dados) usado para montar e adulterar arquivos nos testes.</summary>
internal sealed record RawChunk(string Type, byte[] Data);

/// <summary>Gerador LCG determinístico (Knuth MMIX) — os testes não usam <c>System.Random</c>.</summary>
internal sealed class Lcg
{
    private ulong _state;

    public Lcg(ulong seed)
    {
        _state = seed;
    }

    public uint NextUInt32()
    {
        _state = unchecked((_state * 6364136223846793005UL) + 1442695040888963407UL);
        return (uint)(_state >> 33);
    }

    public int Next(int maxExclusive) => (int)(NextUInt32() % (uint)maxExclusive);

    public byte NextByte() => (byte)(NextUInt32() >> 7);
}

/// <summary>Descrição lógica de um PNG a montar: amostras por canal, paleta, tRNS, plano de filtros e entrelaçamento.</summary>
internal sealed class PngSpec
{
    public required int Width { get; init; }

    public required int Height { get; init; }

    public required int BitDepth { get; init; }

    public required int ColorType { get; init; }

    public bool Interlaced { get; init; }

    /// <summary>Amostras linha a linha: <c>((y·largura + x)·canais + canal)</c>; cada uma em <c>[0, 2^profundidade)</c>.</summary>
    public required int[] Samples { get; init; }

    /// <summary>Tripla RGB por entrada (tipo de cor 3, ou paleta sugerida nos tipos 2 e 6).</summary>
    public byte[]? Palette { get; init; }

    /// <summary>Conteúdo bruto do chunk tRNS, se houver.</summary>
    public byte[]? Trns { get; init; }

    /// <summary>Tipo de filtro de cada linha (repetido ciclicamente ao longo de todas as linhas, passo a passo).</summary>
    public int[] FilterPlan { get; init; } = [0];

    /// <summary>0 = um único IDAT; N &gt; 0 = o fluxo zlib é cortado em chunks IDAT de N bytes.</summary>
    public int IdatChunkSize { get; init; }

    public CompressionLevel Compression { get; init; } = CompressionLevel.Optimal;

    public int Channels => ColorType switch
    {
        0 => 1,
        2 => 3,
        3 => 1,
        4 => 2,
        6 => 4,
        _ => throw new InvalidOperationException($"Tipo de cor de teste inválido: {ColorType}."),
    };

    public int BitsPerPixel => Channels * BitDepth;
}

/// <summary>
/// Montador de PNG <b>independente</b> do código sob teste: CRC-32 bit a bit, filtros diretos, Adam7 por laços simples e
/// empacotamento de amostras bit a bit. Os testes comparam a decodificação com o que este montador descreve.
/// </summary>
internal static class PngTestBuilder
{
    public static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly (int X0, int Y0, int Dx, int Dy)[] Adam7 =
    [
        (0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2),
    ];

    // ───────────────────────────── Primitivas ─────────────────────────────

    /// <summary>CRC-32 bit a bit (lento de propósito: independente da implementação por tabela do produto).</summary>
    public static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }

        return ~crc;
    }

    public static byte[] BigEndian(uint value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    public static byte[] Chunk(string type, byte[] data)
    {
        var typeBytes = Encoding.ASCII.GetBytes(type);
        var crcInput = typeBytes.Concat(data).ToArray();
        return BigEndian((uint)data.Length).Concat(crcInput).Concat(BigEndian(Crc32(crcInput))).ToArray();
    }

    public static byte[] Zlib(byte[] raw, CompressionLevel level = CompressionLevel.Optimal)
    {
        using var buffer = new MemoryStream();
        using (var zlib = new ZLibStream(buffer, level, leaveOpen: true))
            zlib.Write(raw, 0, raw.Length);

        return buffer.ToArray();
    }

    /// <summary>Monta o arquivo (assinatura + chunks) recalculando o CRC de cada chunk.</summary>
    public static byte[] Assemble(IEnumerable<RawChunk> chunks)
    {
        var bytes = new List<byte>(Signature);
        foreach (var chunk in chunks)
            bytes.AddRange(Chunk(chunk.Type, chunk.Data));

        return bytes.ToArray();
    }

    public static byte[] Ihdr(int width, int height, int bitDepth, int colorType, int compression = 0, int filter = 0, int interlace = 0) =>
        BigEndian((uint)width)
            .Concat(BigEndian((uint)height))
            .Concat(new[] { (byte)bitDepth, (byte)colorType, (byte)compression, (byte)filter, (byte)interlace })
            .ToArray();

    // ───────────────────────────── Montagem a partir de PngSpec ─────────────────────────────

    public static byte[] Build(PngSpec spec) => Assemble(BuildChunks(spec));

    public static List<RawChunk> BuildChunks(PngSpec spec)
    {
        var chunks = new List<RawChunk>
        {
            new("IHDR", Ihdr(spec.Width, spec.Height, spec.BitDepth, spec.ColorType, interlace: spec.Interlaced ? 1 : 0)),
        };

        if (spec.Palette is not null)
            chunks.Add(new RawChunk("PLTE", spec.Palette));

        if (spec.Trns is not null)
            chunks.Add(new RawChunk("tRNS", spec.Trns));

        var compressed = Zlib(InflatedStream(spec), spec.Compression);
        if (spec.IdatChunkSize <= 0)
        {
            chunks.Add(new RawChunk("IDAT", compressed));
        }
        else
        {
            for (var offset = 0; offset < compressed.Length; offset += spec.IdatChunkSize)
            {
                var length = Math.Min(spec.IdatChunkSize, compressed.Length - offset);
                chunks.Add(new RawChunk("IDAT", compressed.AsSpan(offset, length).ToArray()));
            }
        }

        chunks.Add(new RawChunk("IEND", []));
        return chunks;
    }

    /// <summary>Os bytes que o fluxo zlib deve conter: para cada linha, o byte de filtro seguido da linha filtrada.</summary>
    public static byte[] InflatedStream(PngSpec spec)
    {
        var output = new List<byte>();
        var rowCounter = 0;
        var bpp = Math.Max(1, spec.BitsPerPixel / 8);

        void EmitPass(List<int> xs, List<int> ys)
        {
            byte[]? previous = null;
            foreach (var y in ys)
            {
                var raw = PackRow(spec, y, xs);
                previous ??= new byte[raw.Length];
                var filterType = spec.FilterPlan[rowCounter % spec.FilterPlan.Length];
                rowCounter++;
                output.Add((byte)filterType);
                output.AddRange(ApplyFilter(filterType, raw, previous, bpp));
                previous = raw;
            }
        }

        if (!spec.Interlaced)
        {
            EmitPass(Enumerable.Range(0, spec.Width).ToList(), Enumerable.Range(0, spec.Height).ToList());
        }
        else
        {
            foreach (var (x0, y0, dx, dy) in Adam7)
            {
                var xs = new List<int>();
                for (var x = x0; x < spec.Width; x += dx)
                    xs.Add(x);

                var ys = new List<int>();
                for (var y = y0; y < spec.Height; y += dy)
                    ys.Add(y);

                if (xs.Count > 0 && ys.Count > 0)
                    EmitPass(xs, ys);
            }
        }

        return output.ToArray();
    }

    /// <summary>Empacota as amostras dos pixels <paramref name="xs"/> da linha <paramref name="y"/> (MSB primeiro, preenchendo o último byte com zeros).</summary>
    private static byte[] PackRow(PngSpec spec, int y, List<int> xs)
    {
        var bytes = new List<byte>();
        var current = 0;
        var filled = 0;
        foreach (var x in xs)
        {
            for (var c = 0; c < spec.Channels; c++)
            {
                var sample = spec.Samples[((((y * spec.Width) + x) * spec.Channels) + c)];
                Assert.InRange(sample, 0, (1 << spec.BitDepth) - 1);
                for (var bit = spec.BitDepth - 1; bit >= 0; bit--)
                {
                    current = (current << 1) | ((sample >> bit) & 1);
                    filled++;
                    if (filled == 8)
                    {
                        bytes.Add((byte)current);
                        current = 0;
                        filled = 0;
                    }
                }
            }
        }

        if (filled > 0)
            bytes.Add((byte)(current << (8 - filled)));

        return bytes.ToArray();
    }

    /// <summary>Filtro direto de uma linha bruta (independente do <c>PngFilters</c> do produto).</summary>
    public static byte[] ApplyFilter(int type, byte[] row, byte[] previous, int bpp)
    {
        var result = new byte[row.Length];
        for (var i = 0; i < row.Length; i++)
        {
            var a = i >= bpp ? row[i - bpp] : 0;
            var b = previous[i];
            var c = i >= bpp ? previous[i - bpp] : 0;
            var predictor = type switch
            {
                0 => 0,
                1 => a,
                2 => b,
                3 => (a + b) / 2,
                4 => Paeth(a, b, c),
                _ => throw new InvalidOperationException($"Filtro de teste inválido: {type}."),
            };
            result[i] = unchecked((byte)(row[i] - predictor));
        }

        return result;
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc)
            return a;

        return pb <= pc ? b : c;
    }

    // ───────────────────────────── Resultado esperado ─────────────────────────────

    /// <summary>RGBA8 que um decodificador correto deve produzir (conversão feita em ponto flutuante, independente do produto).</summary>
    public static byte[] ExpectedRgba(PngSpec spec)
    {
        var expected = new byte[spec.Width * spec.Height * 4];
        var maxSample = (1 << spec.BitDepth) - 1;

        int To8(int sample) => spec.BitDepth == 16
            ? (int)Math.Round(sample / 257.0, MidpointRounding.AwayFromZero)
            : (int)Math.Round(sample * 255.0 / maxSample, MidpointRounding.AwayFromZero);

        var keyMask = spec.BitDepth == 16 ? 0xFFFF : maxSample;
        for (var y = 0; y < spec.Height; y++)
        {
            for (var x = 0; x < spec.Width; x++)
            {
                int Sample(int channel) => spec.Samples[((((y * spec.Width) + x) * spec.Channels) + channel)];

                int r, g, b, a = 255;
                switch (spec.ColorType)
                {
                    case 0:
                        r = g = b = To8(Sample(0));
                        if (spec.Trns is { } grayKey && Sample(0) == (((grayKey[0] << 8) | grayKey[1]) & keyMask))
                            a = 0;
                        break;
                    case 2:
                        r = To8(Sample(0));
                        g = To8(Sample(1));
                        b = To8(Sample(2));
                        if (spec.Trns is { } rgbKey
                            && Sample(0) == (((rgbKey[0] << 8) | rgbKey[1]) & keyMask)
                            && Sample(1) == (((rgbKey[2] << 8) | rgbKey[3]) & keyMask)
                            && Sample(2) == (((rgbKey[4] << 8) | rgbKey[5]) & keyMask))
                        {
                            a = 0;
                        }

                        break;
                    case 3:
                        var index = Sample(0);
                        r = spec.Palette![3 * index];
                        g = spec.Palette[(3 * index) + 1];
                        b = spec.Palette[(3 * index) + 2];
                        if (spec.Trns is { } alphas && index < alphas.Length)
                            a = alphas[index];
                        break;
                    case 4:
                        r = g = b = To8(Sample(0));
                        a = To8(Sample(1));
                        break;
                    default:
                        r = To8(Sample(0));
                        g = To8(Sample(1));
                        b = To8(Sample(2));
                        a = To8(Sample(3));
                        break;
                }

                var o = ((y * spec.Width) + x) * 4;
                expected[o] = (byte)r;
                expected[o + 1] = (byte)g;
                expected[o + 2] = (byte)b;
                expected[o + 3] = (byte)a;
            }
        }

        return expected;
    }

    // ───────────────────────────── Geração de casos ─────────────────────────────

    /// <summary>Combinações (tipo de cor, profundidade) válidas pela especificação: 15 no total.</summary>
    public static IReadOnlyList<(int ColorType, int BitDepth)> AllFormats { get; } =
    [
        (0, 1), (0, 2), (0, 4), (0, 8), (0, 16),
        (2, 8), (2, 16),
        (3, 1), (3, 2), (3, 4), (3, 8),
        (4, 8), (4, 16),
        (6, 8), (6, 16),
    ];

    /// <summary>Cria uma especificação com amostras pseudoaleatórias determinísticas (valores sempre dentro da profundidade).</summary>
    public static PngSpec RandomSpec(
        int colorType,
        int bitDepth,
        int width,
        int height,
        bool interlaced,
        int[] filterPlan,
        ulong seed,
        int idatChunkSize = 0)
    {
        var rng = new Lcg(seed);
        var channels = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, _ => 4 };
        var samples = new int[width * height * channels];

        byte[]? palette = null;
        if (colorType == 3)
        {
            var entries = Math.Min(1 << bitDepth, 11);
            palette = new byte[entries * 3];
            for (var i = 0; i < palette.Length; i++)
                palette[i] = rng.NextByte();

            for (var i = 0; i < samples.Length; i++)
                samples[i] = rng.Next(entries);
        }
        else
        {
            var range = 1 << bitDepth;
            for (var i = 0; i < samples.Length; i++)
                samples[i] = rng.Next(range);
        }

        return new PngSpec
        {
            Width = width,
            Height = height,
            BitDepth = bitDepth,
            ColorType = colorType,
            Interlaced = interlaced,
            Samples = samples,
            Palette = palette,
            FilterPlan = filterPlan,
            IdatChunkSize = idatChunkSize,
        };
    }

    /// <summary>Planos de filtro: 0–4 = o mesmo filtro em todas as linhas; 5 = ciclo 0,1,2,3,4 misturado.</summary>
    public static int[] FilterPlanFor(int kind) => kind is >= 0 and <= 4 ? [kind] : [0, 1, 2, 3, 4];

    // ───────────────────────────── Utilitários de adulteração ─────────────────────────────

    /// <summary>Quebra um arquivo PNG em chunks (sem validar CRC), para os testes de adulteração reconstruírem com CRC correto.</summary>
    public static List<RawChunk> Split(byte[] png)
    {
        var chunks = new List<RawChunk>();
        var position = Signature.Length;
        while (position + 12 <= png.Length)
        {
            var length = (int)((uint)(png[position] << 24 | png[position + 1] << 16 | png[position + 2] << 8 | png[position + 3]));
            var type = Encoding.ASCII.GetString(png, position + 4, 4);
            chunks.Add(new RawChunk(type, png.AsSpan(position + 8, length).ToArray()));
            position += 12 + length;
        }

        return chunks;
    }

    /// <summary>PNG RGBA8 simples e válido (padrão de teste) com a cor de cada pixel derivada da posição.</summary>
    public static PngSpec SimpleRgba(int width, int height, int[]? filterPlan = null) =>
        RandomSpec(6, 8, width, height, interlaced: false, filterPlan ?? [0], seed: 12345);
}
