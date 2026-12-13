using System.Buffers.Binary;
using System.IO.Compression;

namespace AlphaKids.AtlasPacker;

/// <summary>
/// Codificador PNG próprio: sempre RGBA de 8 bits, sem entrelaçamento, apenas os chunks IHDR, IDAT e IEND. O filtro de cada
/// linha é escolhido pela heurística da especificação (menor soma dos valores absolutos, com sinal, dos bytes filtrados;
/// empate → o menor tipo), e o fluxo vai para um <see cref="ZLibStream"/> em <see cref="CompressionLevel.Optimal"/>.
/// A saída é determinística para uma mesma versão do tempo de execução.
/// </summary>
internal static class PngEncoder
{
    private const int HeaderDataLength = 13;
    private const int ChunkOverhead = 12;

    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static byte[] Encode(PngImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        var compressed = CompressScanlines(image);

        var total = Signature.Length + (ChunkOverhead + HeaderDataLength) + (ChunkOverhead + compressed.Length) + ChunkOverhead;
        var png = new byte[total];
        var span = png.AsSpan();

        Signature.CopyTo(span);
        var position = Signature.Length;

        Span<byte> header = stackalloc byte[HeaderDataLength];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)image.Width);
        BinaryPrimitives.WriteUInt32BigEndian(header[4..], (uint)image.Height);
        header[8] = 8; // profundidade
        header[9] = (byte)PngColorType.TruecolorAlpha;
        header[10] = 0; // compressão
        header[11] = 0; // filtro
        header[12] = 0; // sem entrelaçamento

        position = WriteChunk(span, position, "IHDR"u8, header);
        position = WriteChunk(span, position, "IDAT"u8, compressed);
        position = WriteChunk(span, position, "IEND"u8, []);

        if (position != total)
            throw new InvalidOperationException("Erro interno: o tamanho do PNG gerado diverge do calculado.");

        return png;
    }

    private static byte[] CompressScanlines(PngImage image)
    {
        var rowBytes = image.Stride;
        var candidates = new byte[PngFilters.FilterCount][];
        for (var i = 0; i < candidates.Length; i++)
            candidates[i] = new byte[rowBytes];

        var line = new byte[rowBytes + 1];
        ReadOnlySpan<byte> previous = new byte[rowBytes];

        using var buffer = new MemoryStream();
        using (var zlib = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
        {
            for (var y = 0; y < image.Height; y++)
            {
                ReadOnlySpan<byte> row = image.Pixels.AsSpan(y * rowBytes, rowBytes);

                var best = PngFilters.None;
                var bestScore = long.MaxValue;
                for (var type = 0; type < PngFilters.FilterCount; type++)
                {
                    PngFilters.Filter(type, row, previous, candidates[type], PngImage.BytesPerPixel);
                    var score = Score(candidates[type]);
                    if (score < bestScore)
                    {
                        best = type;
                        bestScore = score;
                    }
                }

                line[0] = (byte)best;
                candidates[best].CopyTo(line.AsSpan(1));
                zlib.Write(line);
                previous = row;
            }
        }

        return buffer.ToArray();
    }

    /// <summary>Soma dos valores absolutos dos bytes filtrados, lidos como inteiros com sinal (heurística da especificação).</summary>
    private static long Score(ReadOnlySpan<byte> filtered)
    {
        long sum = 0;
        foreach (var b in filtered)
            sum += b < 128 ? b : 256 - b;

        return sum;
    }

    private static int WriteChunk(Span<byte> destination, int position, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        BinaryPrimitives.WriteUInt32BigEndian(destination[position..], (uint)data.Length);
        type.CopyTo(destination[(position + 4)..]);
        data.CopyTo(destination[(position + 8)..]);

        var crc = Crc32.Compute(destination.Slice(position + 4, 4 + data.Length));
        BinaryPrimitives.WriteUInt32BigEndian(destination[(position + 8 + data.Length)..], crc);
        return position + ChunkOverhead + data.Length;
    }
}
