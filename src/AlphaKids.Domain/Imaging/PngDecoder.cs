using System.Buffers.Binary;
using System.IO.Compression;

namespace AlphaKids.Domain.Imaging;

/// <summary>
/// Decodificador PNG próprio (sem pacote externo — G7): todos os tipos de cor (0, 2, 3, 4, 6), profundidades 1/2/4/8/16
/// (16 → 8 com arredondamento), entrelaçamento Adam7, os cinco filtros e <c>tRNS</c>. Saída sempre RGBA8 com alfa direto.
/// Tudo é limitado (CWE-400): dimensões ≤ <see cref="PngImage.MaxDimension"/>, os dados descomprimidos precisam ter
/// <b>exatamente</b> o tamanho das linhas declaradas (nada de sobras), o fluxo zlib é lido linha a linha (a imagem
/// descomprimida nunca é materializada) e o Adler-32 é conferido aqui, porque o <c>ZLibStream</c> aceita um fluxo sem rodapé.
/// </summary>
internal static class PngDecoder
{
    private const int SignatureLength = 8;
    private const int ChunkOverhead = 12; // comprimento (4) + tipo (4) + CRC (4)
    private const int HeaderDataLength = 13;

    // Tipos de chunk como inteiros big-endian ("IHDR" = 0x49484452 ...).
    private const uint ChunkIhdr = 0x49484452;
    private const uint ChunkPlte = 0x504C5445;
    private const uint ChunkTrns = 0x74524E53;
    private const uint ChunkIdat = 0x49444154;
    private const uint ChunkIend = 0x49454E44;

    // Maior razão de compressão possível do deflate é ~1032:1; a folga evita falsos positivos.
    private const long MaxDeflateRatio = 1100;
    private const long DeflateRatioSlackBytes = 1024;

    // Passos do Adam7: início X/Y e salto X/Y.
    private static readonly int[] PassX0 = [0, 4, 0, 2, 0, 1, 0];
    private static readonly int[] PassY0 = [0, 0, 4, 0, 2, 0, 1];
    private static readonly int[] PassDx = [8, 8, 4, 4, 2, 2, 1];
    private static readonly int[] PassDy = [8, 8, 8, 4, 4, 2, 2];

    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Lê só a assinatura e o IHDR (precisa apenas dos primeiros 33 bytes).</summary>
    public static PngHeader ReadHeader(ReadOnlySpan<byte> png)
    {
        CheckSignature(png);
        var chunk = ReadChunk(png, SignatureLength);
        if (chunk.Type != ChunkIhdr)
            throw new FormatException("PNG inválido: o primeiro chunk deve ser IHDR.");

        return ParseHeader(png.Slice(chunk.DataOffset, chunk.DataLength));
    }

    public static PngImage Decode(ReadOnlySpan<byte> png)
    {
        var parsed = Parse(png);
        var header = parsed.Header;

        var expected = ExpectedInflatedBytes(header);
        if (parsed.IdatLength < 6)
            throw new FormatException("PNG inválido: o fluxo zlib do IDAT é curto demais.");

        // Barato e antes de qualquer alocação grande: um arquivo minúsculo não pode descomprimir para uma imagem enorme.
        if (expected > parsed.IdatLength * MaxDeflateRatio + DeflateRatioSlackBytes)
        {
            throw new FormatException(
                "PNG inválido: os dados comprimidos são pequenos demais para a imagem declarada (arquivo truncado ou bomba de descompressão).");
        }

        var idat = new byte[parsed.IdatLength];
        var written = 0;
        foreach (var (offset, length) in parsed.IdatSegments)
        {
            png.Slice(offset, length).CopyTo(idat.AsSpan(written));
            written += length;
        }

        CheckZlibHeader(idat[0], idat[1]);

        var storedAdler = BinaryPrimitives.ReadUInt32BigEndian(idat.AsSpan(idat.Length - 4));
        var format = new PixelFormat(parsed);
        var pixels = new byte[(long)header.Width * header.Height * PngImage.BytesPerPixel];

        try
        {
            using var input = new MemoryStream(idat, writable: false);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);

            var adler = header.Interlaced
                ? InflateInterlaced(zlib, header, format, pixels)
                : InflateSequential(zlib, header, format, pixels);

            Span<byte> probe = stackalloc byte[1];
            if (zlib.Read(probe) != 0)
            {
                throw new FormatException(
                    "PNG inválido: o fluxo zlib tem mais dados do que a imagem declarada (possível bomba de descompressão).");
            }

            if (adler != storedAdler)
            {
                throw new FormatException(
                    "PNG inválido: a soma de verificação Adler-32 do fluxo zlib não confere (fluxo truncado ou com bytes sobrando no fim do IDAT).");
            }
        }
        catch (InvalidDataException ex)
        {
            throw new FormatException($"PNG inválido: fluxo zlib corrompido ({ex.Message}).", ex);
        }
        catch (EndOfStreamException ex)
        {
            throw new FormatException("PNG truncado: o fluxo zlib terminou antes de completar a imagem.", ex);
        }
        catch (IOException ex)
        {
            // ZLibException (derivada de IOException) e demais falhas internas do inflate: nunca vazam para quem chama.
            throw new FormatException($"PNG inválido: fluxo zlib corrompido ({ex.Message}).", ex);
        }

        return new PngImage(header.Width, header.Height, pixels);
    }

    /// <summary>
    /// Confere o cabeçalho zlib de 2 bytes (RFC 1950) antes de inflar: método 8 (deflate), janela ≤ 32 KiB, FCHECK válido e
    /// sem dicionário predefinido (FDICT), que a especificação do PNG proíbe e o <c>ZLibStream</c> reporta com uma
    /// <c>ZLibException</c> em inglês.
    /// </summary>
    private static void CheckZlibHeader(byte cmf, byte flg)
    {
        if ((cmf & 0x0F) != 8)
            throw new FormatException($"PNG inválido: fluxo zlib com método de compressão {cmf & 0x0F} (esperado 8 = deflate).");

        if ((cmf >> 4) > 7)
            throw new FormatException($"PNG inválido: fluxo zlib com tamanho de janela inválido (CINFO = {cmf >> 4}).");

        if (((cmf * 256) + flg) % 31 != 0)
            throw new FormatException("PNG inválido: o cabeçalho do fluxo zlib está corrompido (FCHECK não confere).");

        if ((flg & 0x20) != 0)
            throw new FormatException("PNG inválido: o fluxo zlib exige um dicionário predefinido (FDICT), proibido pela especificação do PNG.");
    }

    // ───────────────────────────── Estrutura de chunks ─────────────────────────────

    private static ParsedPng Parse(ReadOnlySpan<byte> png)
    {
        CheckSignature(png);

        var parsed = new ParsedPng();
        var position = SignatureLength;
        var expectHeader = true;
        var seenPlte = false;
        var seenTrns = false;
        var seenIdat = false;
        var idatRunEnded = false;
        var seenIend = false;

        while (position < png.Length && !seenIend)
        {
            var chunk = ReadChunk(png, position);
            position = chunk.Next;
            var data = png.Slice(chunk.DataOffset, chunk.DataLength);

            if (expectHeader)
            {
                if (chunk.Type != ChunkIhdr)
                    throw new FormatException("PNG inválido: o primeiro chunk deve ser IHDR.");

                parsed.Header = ParseHeader(data);
                expectHeader = false;
                continue;
            }

            var header = parsed.Header;
            switch (chunk.Type)
            {
                case ChunkIhdr:
                    throw new FormatException("PNG inválido: chunk IHDR duplicado.");

                case ChunkPlte:
                    ParsePalette(parsed, data, seenPlte, seenTrns, seenIdat);
                    seenPlte = true;
                    break;

                case ChunkTrns:
                    ParseTransparency(parsed, data, seenPlte, seenTrns, seenIdat);
                    seenTrns = true;
                    break;

                case ChunkIdat:
                    if (idatRunEnded)
                        throw new FormatException("PNG inválido: os chunks IDAT precisam ser consecutivos.");

                    if (!seenIdat && header.ColorType == PngColorType.Indexed && !seenPlte)
                        throw new FormatException("PNG inválido: imagem indexada sem chunk PLTE antes do IDAT.");

                    seenIdat = true;
                    parsed.IdatSegments.Add((chunk.DataOffset, chunk.DataLength));
                    parsed.IdatLength += chunk.DataLength;
                    break;

                case ChunkIend:
                    if (chunk.DataLength != 0)
                        throw new FormatException("PNG inválido: o chunk IEND deve estar vazio.");

                    seenIend = true;
                    break;

                default:
                    if ((chunk.Type & 0x20000000u) == 0)
                        throw new FormatException($"PNG não suportado: chunk crítico desconhecido '{ChunkName(chunk.Type)}'.");

                    break; // chunk auxiliar desconhecido (tEXt, gAMA, pHYs, tIME ...): ignorado
            }

            if (seenIdat && chunk.Type != ChunkIdat)
                idatRunEnded = true;
        }

        if (expectHeader)
            throw new FormatException("PNG inválido: chunk IHDR ausente.");

        if (!seenIend)
            throw new FormatException("PNG truncado: chunk IEND ausente.");

        if (position != png.Length)
            throw new FormatException("PNG inválido: há bytes extras depois do chunk IEND.");

        if (!seenIdat)
            throw new FormatException("PNG inválido: chunk IDAT ausente.");

        return parsed;
    }

    private static void CheckSignature(ReadOnlySpan<byte> png)
    {
        if (png.Length < SignatureLength || !png[..SignatureLength].SequenceEqual(Signature))
            throw new FormatException("PNG inválido: a assinatura de 8 bytes do formato PNG não foi encontrada.");
    }

    private static ChunkInfo ReadChunk(ReadOnlySpan<byte> png, int position)
    {
        if (png.Length - position < ChunkOverhead)
            throw new FormatException("PNG truncado: o arquivo termina no meio de um chunk.");

        var length = BinaryPrimitives.ReadUInt32BigEndian(png[position..]);
        var type = BinaryPrimitives.ReadUInt32BigEndian(png[(position + 4)..]);
        if (!IsValidChunkType(type))
            throw new FormatException("PNG inválido: tipo de chunk com caracteres inválidos.");

        if (length > int.MaxValue)
            throw new FormatException($"PNG inválido: o chunk '{ChunkName(type)}' declara tamanho acima de 2 GiB.");

        var available = (long)png.Length - position - ChunkOverhead;
        if (length > available)
            throw new FormatException($"PNG truncado: o chunk '{ChunkName(type)}' declara {length} bytes, mas o arquivo termina antes.");

        var dataOffset = position + 8;
        var dataLength = (int)length;
        var storedCrc = BinaryPrimitives.ReadUInt32BigEndian(png[(dataOffset + dataLength)..]);
        var actualCrc = Crc32.Compute(png.Slice(position + 4, 4 + dataLength));
        if (storedCrc != actualCrc)
            throw new FormatException($"PNG inválido: CRC incorreto no chunk '{ChunkName(type)}' (arquivo corrompido).");

        return new ChunkInfo(type, dataOffset, dataLength, dataOffset + dataLength + 4);
    }

    private static bool IsValidChunkType(uint type)
    {
        for (var shift = 0; shift < 32; shift += 8)
        {
            var b = (type >> shift) & 0xFF;
            var isLetter = (b >= 'A' && b <= 'Z') || (b >= 'a' && b <= 'z');
            if (!isLetter)
                return false;
        }

        return true;
    }

    private static string ChunkName(uint type) =>
        $"{(char)(type >> 24)}{(char)((type >> 16) & 0xFF)}{(char)((type >> 8) & 0xFF)}{(char)(type & 0xFF)}";

    private static PngHeader ParseHeader(ReadOnlySpan<byte> data)
    {
        if (data.Length != HeaderDataLength)
            throw new FormatException("PNG inválido: o chunk IHDR deve ter 13 bytes.");

        var width = BinaryPrimitives.ReadUInt32BigEndian(data);
        var height = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
        int bitDepth = data[8];
        int colorType = data[9];
        int compression = data[10];
        int filter = data[11];
        int interlace = data[12];

        if (width == 0 || height == 0)
            throw new FormatException("PNG inválido: dimensões com largura ou altura zero.");

        if (width > PngImage.MaxDimension || height > PngImage.MaxDimension)
        {
            throw new FormatException(
                $"PNG acima do limite: {width}×{height} pixels (máximo {PngImage.MaxDimension}×{PngImage.MaxDimension}).");
        }

        var validDepth = colorType switch
        {
            0 => bitDepth is 1 or 2 or 4 or 8 or 16,
            2 or 4 or 6 => bitDepth is 8 or 16,
            3 => bitDepth is 1 or 2 or 4 or 8,
            _ => throw new FormatException($"PNG inválido: tipo de cor {colorType} inexistente (esperado 0, 2, 3, 4 ou 6)."),
        };

        if (!validDepth)
            throw new FormatException($"PNG inválido: profundidade de {bitDepth} bits não é permitida para o tipo de cor {colorType}.");

        if (compression != 0)
            throw new FormatException($"PNG não suportado: método de compressão {compression} (somente 0 = zlib/deflate).");

        if (filter != 0)
            throw new FormatException($"PNG não suportado: método de filtro {filter} (somente 0).");

        if (interlace > 1)
            throw new FormatException($"PNG inválido: método de entrelaçamento {interlace} (esperado 0 ou 1).");

        return new PngHeader((int)width, (int)height, bitDepth, (PngColorType)colorType, interlace == 1);
    }

    private static void ParsePalette(ParsedPng parsed, ReadOnlySpan<byte> data, bool seenPlte, bool seenTrns, bool seenIdat)
    {
        var header = parsed.Header;
        if (seenPlte)
            throw new FormatException("PNG inválido: chunk PLTE duplicado.");

        if (seenIdat)
            throw new FormatException("PNG inválido: o chunk PLTE deve vir antes do IDAT.");

        if (seenTrns)
            throw new FormatException("PNG inválido: o chunk PLTE deve vir antes do tRNS.");

        if (header.ColorType is PngColorType.Grayscale or PngColorType.GrayscaleAlpha)
            throw new FormatException("PNG inválido: chunk PLTE não é permitido em imagens em tons de cinza.");

        if (data.Length == 0 || data.Length % 3 != 0 || data.Length > 768)
            throw new FormatException($"PNG inválido: o chunk PLTE tem {data.Length} bytes (esperado múltiplo de 3 entre 3 e 768).");

        var count = data.Length / 3;
        if (header.ColorType == PngColorType.Indexed && count > (1 << header.BitDepth))
        {
            throw new FormatException(
                $"PNG inválido: a paleta tem {count} entradas, mais do que {1 << header.BitDepth} que a profundidade de {header.BitDepth} bits permite.");
        }

        parsed.Palette = data.ToArray();
        parsed.PaletteCount = count;
    }

    private static void ParseTransparency(ParsedPng parsed, ReadOnlySpan<byte> data, bool seenPlte, bool seenTrns, bool seenIdat)
    {
        var header = parsed.Header;
        if (seenTrns)
            throw new FormatException("PNG inválido: chunk tRNS duplicado.");

        if (seenIdat)
            throw new FormatException("PNG inválido: o chunk tRNS deve vir antes do IDAT.");

        var mask = header.BitDepth == 16 ? 0xFFFF : (1 << header.BitDepth) - 1;
        switch (header.ColorType)
        {
            case PngColorType.Grayscale:
                if (data.Length != 2)
                    throw new FormatException("PNG inválido: o chunk tRNS de tons de cinza deve ter 2 bytes.");

                parsed.HasColorKey = true;
                parsed.KeyGray = BinaryPrimitives.ReadUInt16BigEndian(data) & mask;
                break;

            case PngColorType.Truecolor:
                if (data.Length != 6)
                    throw new FormatException("PNG inválido: o chunk tRNS de cor verdadeira deve ter 6 bytes.");

                parsed.HasColorKey = true;
                parsed.KeyRed = BinaryPrimitives.ReadUInt16BigEndian(data) & mask;
                parsed.KeyGreen = BinaryPrimitives.ReadUInt16BigEndian(data[2..]) & mask;
                parsed.KeyBlue = BinaryPrimitives.ReadUInt16BigEndian(data[4..]) & mask;
                break;

            case PngColorType.Indexed:
                if (!seenPlte)
                    throw new FormatException("PNG inválido: o chunk tRNS de imagem indexada deve vir depois do PLTE.");

                if (data.Length == 0 || data.Length > parsed.PaletteCount)
                {
                    throw new FormatException(
                        $"PNG inválido: o chunk tRNS tem {data.Length} entradas para uma paleta de {parsed.PaletteCount}.");
                }

                parsed.PaletteAlpha = data.ToArray();
                break;

            default:
                throw new FormatException("PNG inválido: o chunk tRNS não é permitido em tipos de cor que já têm canal alfa.");
        }
    }

    // ───────────────────────────── Dados de imagem ─────────────────────────────

    private static int BitsPerPixel(PngHeader header)
    {
        var channels = header.ColorType switch
        {
            PngColorType.Grayscale => 1,
            PngColorType.Truecolor => 3,
            PngColorType.Indexed => 1,
            PngColorType.GrayscaleAlpha => 2,
            _ => 4,
        };
        return channels * header.BitDepth;
    }

    private static int RowBytes(int pixels, int bitsPerPixel) => (int)(((long)pixels * bitsPerPixel + 7) / 8);

    private static int PassSize(int size, int start, int step) => size <= start ? 0 : (size - start + step - 1) / step;

    private static long ExpectedInflatedBytes(PngHeader header)
    {
        var bits = BitsPerPixel(header);
        if (!header.Interlaced)
            return header.Height * (1L + RowBytes(header.Width, bits));

        long total = 0;
        for (var pass = 0; pass < PassX0.Length; pass++)
        {
            var passWidth = PassSize(header.Width, PassX0[pass], PassDx[pass]);
            var passHeight = PassSize(header.Height, PassY0[pass], PassDy[pass]);
            if (passWidth > 0 && passHeight > 0)
                total += passHeight * (1L + RowBytes(passWidth, bits));
        }

        return total;
    }

    private static uint InflateSequential(ZLibStream zlib, PngHeader header, PixelFormat format, byte[] pixels)
    {
        var bits = BitsPerPixel(header);
        var bytesPerPixel = Math.Max(1, bits / 8);
        var rowBytes = RowBytes(header.Width, bits);
        var stride = header.Width * PngImage.BytesPerPixel;
        var current = new byte[rowBytes + 1];
        var previous = new byte[rowBytes + 1];
        var adler = Adler32.Initial;

        for (var y = 0; y < header.Height; y++)
        {
            adler = ReadScanline(zlib, current, previous, rowBytes, bytesPerPixel, adler);
            format.ConvertRow(current.AsSpan(1, rowBytes), pixels.AsSpan(y * stride, stride), header.Width);
            (current, previous) = (previous, current);
        }

        return adler;
    }

    private static uint InflateInterlaced(ZLibStream zlib, PngHeader header, PixelFormat format, byte[] pixels)
    {
        var bits = BitsPerPixel(header);
        var bytesPerPixel = Math.Max(1, bits / 8);
        var maxRowBytes = RowBytes(header.Width, bits);
        var current = new byte[maxRowBytes + 1];
        var previous = new byte[maxRowBytes + 1];
        var passPixels = new byte[header.Width * PngImage.BytesPerPixel];
        var adler = Adler32.Initial;

        for (var pass = 0; pass < PassX0.Length; pass++)
        {
            var passWidth = PassSize(header.Width, PassX0[pass], PassDx[pass]);
            var passHeight = PassSize(header.Height, PassY0[pass], PassDy[pass]);
            if (passWidth == 0 || passHeight == 0)
                continue;

            var rowBytes = RowBytes(passWidth, bits);
            previous.AsSpan(0, rowBytes + 1).Clear(); // a primeira linha de cada passo não tem "linha anterior"

            for (var r = 0; r < passHeight; r++)
            {
                adler = ReadScanline(zlib, current, previous, rowBytes, bytesPerPixel, adler);
                format.ConvertRow(current.AsSpan(1, rowBytes), passPixels, passWidth);

                var y = PassY0[pass] + r * PassDy[pass];
                for (var k = 0; k < passWidth; k++)
                {
                    var x = PassX0[pass] + k * PassDx[pass];
                    passPixels.AsSpan(k * PngImage.BytesPerPixel, PngImage.BytesPerPixel)
                        .CopyTo(pixels.AsSpan((y * header.Width + x) * PngImage.BytesPerPixel, PngImage.BytesPerPixel));
                }

                (current, previous) = (previous, current);
            }
        }

        return adler;
    }

    /// <summary>Lê o byte de filtro e a linha, atualiza o Adler-32 e desfaz o filtro (a linha fica em <c>current[1..]</c>).</summary>
    private static uint ReadScanline(ZLibStream zlib, byte[] current, byte[] previous, int rowBytes, int bytesPerPixel, uint adler)
    {
        var line = current.AsSpan(0, rowBytes + 1);
        zlib.ReadExactly(line);
        adler = Adler32.Update(adler, line);
        PngFilters.Unfilter(line[0], line.Slice(1, rowBytes), previous.AsSpan(1, rowBytes), bytesPerPixel);
        return adler;
    }

    // ───────────────────────────── Tipos auxiliares ─────────────────────────────

    private readonly record struct ChunkInfo(uint Type, int DataOffset, int DataLength, int Next);

    private sealed class ParsedPng
    {
        public PngHeader Header { get; set; }

        public byte[]? Palette { get; set; }

        public int PaletteCount { get; set; }

        public byte[]? PaletteAlpha { get; set; }

        public bool HasColorKey { get; set; }

        public int KeyGray { get; set; }

        public int KeyRed { get; set; }

        public int KeyGreen { get; set; }

        public int KeyBlue { get; set; }

        public List<(int Offset, int Length)> IdatSegments { get; } = [];

        public long IdatLength { get; set; }
    }

    /// <summary>Parâmetros de conversão de uma linha desfiltrada para RGBA8.</summary>
    private sealed class PixelFormat
    {
        private readonly PngColorType _colorType;
        private readonly int _bitDepth;
        private readonly byte[] _paletteRgba = new byte[256 * 4];
        private readonly int _paletteCount;
        private readonly bool _hasColorKey;
        private readonly int _keyGray;
        private readonly int _keyRed;
        private readonly int _keyGreen;
        private readonly int _keyBlue;

        public PixelFormat(ParsedPng parsed)
        {
            _colorType = parsed.Header.ColorType;
            _bitDepth = parsed.Header.BitDepth;
            _hasColorKey = parsed.HasColorKey;
            _keyGray = parsed.KeyGray;
            _keyRed = parsed.KeyRed;
            _keyGreen = parsed.KeyGreen;
            _keyBlue = parsed.KeyBlue;

            if (_colorType == PngColorType.Indexed && parsed.Palette is { } palette)
            {
                _paletteCount = parsed.PaletteCount;
                var alpha = parsed.PaletteAlpha;
                for (var i = 0; i < _paletteCount; i++)
                {
                    _paletteRgba[4 * i] = palette[3 * i];
                    _paletteRgba[(4 * i) + 1] = palette[(3 * i) + 1];
                    _paletteRgba[(4 * i) + 2] = palette[(3 * i) + 2];
                    _paletteRgba[(4 * i) + 3] = alpha is not null && i < alpha.Length ? alpha[i] : (byte)255;
                }
            }
        }

        /// <summary>Converte <paramref name="count"/> pixels consecutivos de <paramref name="row"/> para RGBA8 em <paramref name="destination"/>.</summary>
        public void ConvertRow(ReadOnlySpan<byte> row, Span<byte> destination, int count)
        {
            switch (_colorType)
            {
                case PngColorType.Grayscale:
                    ConvertGrayscale(row, destination, count);
                    break;
                case PngColorType.Truecolor:
                    ConvertTruecolor(row, destination, count);
                    break;
                case PngColorType.Indexed:
                    ConvertIndexed(row, destination, count);
                    break;
                case PngColorType.GrayscaleAlpha:
                    ConvertGrayscaleAlpha(row, destination, count);
                    break;
                default:
                    ConvertTruecolorAlpha(row, destination, count);
                    break;
            }
        }

        /// <summary>16 → 8 bits com arredondamento: <c>round(v / 257)</c> (65535 → 255, 128 → 0, 129 → 1).</summary>
        private static byte ToByte(int sample16) => (byte)((sample16 + 128) / 257);

        private static int Sample16(ReadOnlySpan<byte> row, int byteOffset) => (row[byteOffset] << 8) | row[byteOffset + 1];

        /// <summary>Extrai a amostra de <paramref name="index"/> em linhas com 1, 2 ou 4 bits por amostra (MSB primeiro).</summary>
        private int PackedSample(ReadOnlySpan<byte> row, int index, int mask)
        {
            var bit = index * _bitDepth;
            return (row[bit >> 3] >> (8 - _bitDepth - (bit & 7))) & mask;
        }

        private void ConvertGrayscale(ReadOnlySpan<byte> row, Span<byte> destination, int count)
        {
            if (_bitDepth == 16)
            {
                for (var i = 0; i < count; i++)
                {
                    var v = Sample16(row, 2 * i);
                    var g = ToByte(v);
                    Store(destination, i, g, g, g, _hasColorKey && v == _keyGray ? (byte)0 : (byte)255);
                }
            }
            else if (_bitDepth == 8)
            {
                for (var i = 0; i < count; i++)
                {
                    var g = row[i];
                    Store(destination, i, g, g, g, _hasColorKey && g == _keyGray ? (byte)0 : (byte)255);
                }
            }
            else
            {
                var mask = (1 << _bitDepth) - 1;
                var multiplier = 255 / mask;
                for (var i = 0; i < count; i++)
                {
                    var v = PackedSample(row, i, mask);
                    var g = (byte)(v * multiplier);
                    Store(destination, i, g, g, g, _hasColorKey && v == _keyGray ? (byte)0 : (byte)255);
                }
            }
        }

        private void ConvertTruecolor(ReadOnlySpan<byte> row, Span<byte> destination, int count)
        {
            if (_bitDepth == 16)
            {
                for (var i = 0; i < count; i++)
                {
                    var r = Sample16(row, 6 * i);
                    var g = Sample16(row, (6 * i) + 2);
                    var b = Sample16(row, (6 * i) + 4);
                    var transparent = _hasColorKey && r == _keyRed && g == _keyGreen && b == _keyBlue;
                    Store(destination, i, ToByte(r), ToByte(g), ToByte(b), transparent ? (byte)0 : (byte)255);
                }
            }
            else
            {
                for (var i = 0; i < count; i++)
                {
                    var r = row[3 * i];
                    var g = row[(3 * i) + 1];
                    var b = row[(3 * i) + 2];
                    var transparent = _hasColorKey && r == _keyRed && g == _keyGreen && b == _keyBlue;
                    Store(destination, i, r, g, b, transparent ? (byte)0 : (byte)255);
                }
            }
        }

        private void ConvertIndexed(ReadOnlySpan<byte> row, Span<byte> destination, int count)
        {
            var mask = (1 << _bitDepth) - 1;
            for (var i = 0; i < count; i++)
            {
                var index = _bitDepth == 8 ? row[i] : PackedSample(row, i, mask);
                if (index >= _paletteCount)
                {
                    throw new FormatException(
                        $"PNG inválido: o pixel usa o índice de paleta {index}, mas a paleta tem apenas {_paletteCount} entradas.");
                }

                _paletteRgba.AsSpan(4 * index, 4).CopyTo(destination.Slice(4 * i, 4));
            }
        }

        private void ConvertGrayscaleAlpha(ReadOnlySpan<byte> row, Span<byte> destination, int count)
        {
            if (_bitDepth == 16)
            {
                for (var i = 0; i < count; i++)
                {
                    var g = ToByte(Sample16(row, 4 * i));
                    Store(destination, i, g, g, g, ToByte(Sample16(row, (4 * i) + 2)));
                }
            }
            else
            {
                for (var i = 0; i < count; i++)
                {
                    var g = row[2 * i];
                    Store(destination, i, g, g, g, row[(2 * i) + 1]);
                }
            }
        }

        private void ConvertTruecolorAlpha(ReadOnlySpan<byte> row, Span<byte> destination, int count)
        {
            if (_bitDepth == 16)
            {
                for (var i = 0; i < count; i++)
                {
                    var o = 8 * i;
                    Store(
                        destination,
                        i,
                        ToByte(Sample16(row, o)),
                        ToByte(Sample16(row, o + 2)),
                        ToByte(Sample16(row, o + 4)),
                        ToByte(Sample16(row, o + 6)));
                }
            }
            else
            {
                row[..(count * 4)].CopyTo(destination);
            }
        }

        private static void Store(Span<byte> destination, int pixel, byte r, byte g, byte b, byte a)
        {
            var o = 4 * pixel;
            destination[o] = r;
            destination[o + 1] = g;
            destination[o + 2] = b;
            destination[o + 3] = a;
        }
    }
}
