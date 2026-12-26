using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.Intrinsics;

namespace AlphaKids.Domain.Imaging;

/// <summary>Os cinco filtros de linha do PNG (método de filtro 0): direto e inverso.</summary>
internal static class PngFilters
{
    public const int None = 0;
    public const int Sub = 1;
    public const int Up = 2;
    public const int Average = 3;
    public const int Paeth = 4;

    /// <summary>Quantidade de tipos de filtro definidos pela especificação.</summary>
    public const int FilterCount = 5;

    /// <summary>
    /// Desfaz o filtro de uma linha, no lugar. <paramref name="previous"/> é a linha anterior <b>já desfiltrada</b> (zeros na
    /// primeira linha de cada passo) e <paramref name="bytesPerPixel"/> é a distância ao byte do "pixel à esquerda"
    /// (1 para profundidades menores que 8 bits).
    /// </summary>
    /// <exception cref="FormatException">Tipo de filtro desconhecido.</exception>
    public static void Unfilter(int filterType, Span<byte> row, ReadOnlySpan<byte> previous, int bytesPerPixel)
    {
        var n = row.Length;
        if (filterType == Up)
        {
            UnfilterUp(row, previous[..n]);
            return;
        }

        // RGBA8 (o formato das páginas de atlas): um pixel inteiro por passo, sem testes byte a byte.
        if (bytesPerPixel == PngImage.BytesPerPixel && n % PngImage.BytesPerPixel == 0 && filterType is Sub or Average or Paeth)
        {
            UnfilterRgba(filterType, row, previous[..n]);
            return;
        }

        switch (filterType)
        {
            case None:
                break;

            case Sub:
                for (var i = bytesPerPixel; i < n; i++)
                    row[i] = (byte)(row[i] + row[i - bytesPerPixel]);
                break;

            case Average:
                for (var i = 0; i < n && i < bytesPerPixel; i++)
                    row[i] = (byte)(row[i] + (previous[i] >> 1));
                for (var i = bytesPerPixel; i < n; i++)
                    row[i] = (byte)(row[i] + ((row[i - bytesPerPixel] + previous[i]) >> 1));
                break;

            case Paeth:
                // Sem pixel à esquerda (a = c = 0) o preditor Paeth vale exatamente o byte de cima.
                for (var i = 0; i < n && i < bytesPerPixel; i++)
                    row[i] = (byte)(row[i] + previous[i]);
                for (var i = bytesPerPixel; i < n; i++)
                    row[i] = (byte)(row[i] + PaethPredictor(row[i - bytesPerPixel], previous[i], previous[i - bytesPerPixel]));
                break;

            default:
                throw new FormatException($"PNG inválido: tipo de filtro de linha {filterType} desconhecido (esperado 0 a 4).");
        }
    }

    private static void UnfilterUp(Span<byte> row, ReadOnlySpan<byte> previous)
    {
        var i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            for (; i <= row.Length - Vector<byte>.Count; i += Vector<byte>.Count)
                (new Vector<byte>(row[i..]) + new Vector<byte>(previous[i..])).CopyTo(row[i..]);
        }

        for (; i < row.Length; i++)
            row[i] = (byte)(row[i] + previous[i]);
    }

    /// <summary>Sub, Average e Paeth para 4 bytes por pixel: o "pixel à esquerda" começa em zero, como manda a especificação.</summary>
    private static void UnfilterRgba(int filterType, Span<byte> row, ReadOnlySpan<byte> previous)
    {
        uint left = 0;
        if (filterType == Sub)
        {
            for (var i = 0; i < row.Length; i += 4)
            {
                left = AddBytes(BinaryPrimitives.ReadUInt32LittleEndian(row[i..]), left);
                BinaryPrimitives.WriteUInt32LittleEndian(row[i..], left);
            }

            return;
        }

        if (filterType == Average)
        {
            for (var i = 0; i < row.Length; i += 4)
            {
                var up = BinaryPrimitives.ReadUInt32LittleEndian(previous[i..]);
                var average = (left & up) + (((left ^ up) & 0xFEFEFEFEu) >> 1); // média por byte, arredondada para baixo
                left = AddBytes(BinaryPrimitives.ReadUInt32LittleEndian(row[i..]), average);
                BinaryPrimitives.WriteUInt32LittleEndian(row[i..], left);
            }

            return;
        }

        var a = Vector128<short>.Zero;
        var c = Vector128<short>.Zero;
        for (var i = 0; i < row.Length; i += 4)
        {
            var b = Widen(BinaryPrimitives.ReadUInt32LittleEndian(previous[i..]));
            var pa = Vector128.Abs(b - c);
            var pb = Vector128.Abs(a - c);
            var pc = Vector128.Abs(a + b - c - c);
            var useA = Vector128.LessThanOrEqual(pa, pb) & Vector128.LessThanOrEqual(pa, pc);
            var predictor = Vector128.ConditionalSelect(useA, a, Vector128.ConditionalSelect(Vector128.LessThanOrEqual(pb, pc), b, c));
            var packed = Vector128.Narrow(predictor.AsUInt16(), predictor.AsUInt16()).AsUInt32().GetElement(0);
            var value = AddBytes(BinaryPrimitives.ReadUInt32LittleEndian(row[i..]), packed);
            BinaryPrimitives.WriteUInt32LittleEndian(row[i..], value);
            a = Widen(value);
            c = b;
        }
    }

    /// <summary>Soma byte a byte (módulo 256) de dois pixels empacotados, sem vazar o vai-um entre canais.</summary>
    private static uint AddBytes(uint x, uint y) => ((x & 0x7F7F7F7Fu) + (y & 0x7F7F7F7Fu)) ^ ((x ^ y) & 0x80808080u);

    private static Vector128<short> Widen(uint pixel) => Vector128.WidenLower(Vector128.CreateScalar(pixel).AsByte()).AsInt16();

    /// <summary>
    /// Aplica o filtro a uma linha <b>bruta</b> (sem filtro), gravando o resultado em <paramref name="destination"/>
    /// (mesmo comprimento que <paramref name="row"/>). Inverso exato de <see cref="Unfilter"/>.
    /// </summary>
    public static void Filter(int filterType, ReadOnlySpan<byte> row, ReadOnlySpan<byte> previous, Span<byte> destination, int bytesPerPixel)
    {
        var n = row.Length;
        switch (filterType)
        {
            case None:
                row.CopyTo(destination);
                break;

            case Sub:
                for (var i = 0; i < n; i++)
                    destination[i] = (byte)(row[i] - (i >= bytesPerPixel ? row[i - bytesPerPixel] : 0));
                break;

            case Up:
                for (var i = 0; i < n; i++)
                    destination[i] = (byte)(row[i] - previous[i]);
                break;

            case Average:
                for (var i = 0; i < n; i++)
                {
                    var left = i >= bytesPerPixel ? row[i - bytesPerPixel] : 0;
                    destination[i] = (byte)(row[i] - ((left + previous[i]) >> 1));
                }

                break;

            case Paeth:
                for (var i = 0; i < n; i++)
                {
                    var left = i >= bytesPerPixel ? row[i - bytesPerPixel] : 0;
                    var upLeft = i >= bytesPerPixel ? previous[i - bytesPerPixel] : 0;
                    destination[i] = (byte)(row[i] - PaethPredictor(left, previous[i], upLeft));
                }

                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(filterType), filterType, "Tipo de filtro de linha desconhecido (esperado 0 a 4).");
        }
    }

    /// <summary>Preditor Paeth da especificação PNG (a = esquerda, b = acima, c = acima à esquerda).</summary>
    public static int PaethPredictor(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc)
            return a;

        return pb <= pc ? b : c;
    }
}
