using System.Buffers.Binary;

namespace AlphaKids.AtlasPacker;

/// <summary>Cabeçalho decodificado de uma página BC7 empacotada em contêiner DDS DX10.</summary>
/// <param name="Width">Largura da página em px.</param>
/// <param name="Height">Altura da página em px.</param>
/// <param name="DxgiFormat">Formato DXGI (<c>98</c> = <c>BC7_UNORM</c> ou <c>99</c> = <c>BC7_UNORM_SRGB</c>).</param>
/// <param name="PayloadBytes">Tamanho esperado em bytes dos blocos BC7 após o cabeçalho de 148 bytes.</param>
public readonly record struct Bc7DdsHeader(int Width, int Height, uint DxgiFormat, int PayloadBytes);

/// <summary>
/// Codificador e decodificador determinístico em C# puro (zero <c>unsafe</c>, zero dependências externas) para
/// páginas comprimidas em <b>BC7 Modo 6</b> (1 subconjunto RGBA 7.7.7.7 + p-bits únicos + índices de 4 bits,
/// 16 bytes por bloco 4×4 = compressão exata 4:1 sobre RGBA8) em contêiner padrão <b>DDS DX10</b>
/// (<c>DXGI_FORMAT_BC7_UNORM_SRGB = 99</c> / <c>DXGI_FORMAT_BC7_UNORM = 98</c>) — Micro-Fase A.2 / T-GDD §2.2.
/// </summary>
public static class Bc7Codec
{
    /// <summary>Tamanho fixo do cabeçalho DDS + extensão DX10 em bytes (4 magic + 124 DDS_HEADER + 20 DX10).</summary>
    public const int DdsHeaderBytes = 148;

    /// <summary>Tamanho em bytes de um bloco BC7 4×4 (128 bits = 8 bpp = 4:1 sobre RGBA8).</summary>
    public const int BytesPerBlock = 16;

    /// <summary>DXGI_FORMAT_BC7_UNORM (linear).</summary>
    public const uint DxgiFormatBc7Unorm = 98u;

    /// <summary>DXGI_FORMAT_BC7_UNORM_SRGB (sRGB com alfa linear — padrão das páginas Toon 2D).</summary>
    public const uint DxgiFormatBc7UnormSrgb = 99u;

    private const uint DdsMagic = 0x20534444u;        // "DDS "
    private const uint FourCcDx10 = 0x30315844u;      // "DX10"
    private const uint DdsdRequiredFlags = 0x1u | 0x2u | 0x4u | 0x1000u | 0x80000u; // CAPS | HEIGHT | WIDTH | PIXELFORMAT | LINEARSIZE
    private const uint DdpfFourCc = 0x4u;
    private const uint DdscapsTexture = 0x1000u;
    private const uint D3d10DimensionTexture2D = 3u;
    private const uint DdsAlphaModeStraight = 1u;

    // Tabela oficial Khronos / Direct3D de pesos de interpolação de 4 bits para BC7 (16 degraus, soma 64).
    private static readonly int[] Weights4 = [0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64];

    /// <summary>Calcula o tamanho total em bytes de um arquivo DDS DX10 BC7 para as dimensões dadas.</summary>
    public static int ExpectedDdsByteLength(int width, int height)
    {
        PngImage.ValidateDimensions(width, height);
        var blocksX = (width + 3) / 4;
        var blocksY = (height + 3) / 4;
        return checked(DdsHeaderBytes + (blocksX * blocksY * BytesPerBlock));
    }

    /// <summary>Codifica uma <see cref="PngImage"/> RGBA8 para um arquivo completo DDS DX10 BC7 (Modo 6).</summary>
    public static byte[] EncodeDds(PngImage image, bool srgb = true)
    {
        ArgumentNullException.ThrowIfNull(image);

        var width = image.Width;
        var height = image.Height;
        var blocksX = (width + 3) / 4;
        var blocksY = (height + 3) / 4;
        var payloadBytes = checked(blocksX * blocksY * BytesPerBlock);
        var output = new byte[checked(DdsHeaderBytes + payloadBytes)];

        WriteDdsHeader(output.AsSpan(0, DdsHeaderBytes), width, height, payloadBytes, srgb ? DxgiFormatBc7UnormSrgb : DxgiFormatBc7Unorm);

        Span<byte> blockPixels = stackalloc byte[16 * 4];
        var dstOffset = DdsHeaderBytes;

        for (var by = 0; by < blocksY; by++)
        {
            for (var bx = 0; bx < blocksX; bx++)
            {
                ExtractBlockEdgeClamped(image, bx * 4, by * 4, blockPixels);
                EncodeMode6Block(blockPixels, output.AsSpan(dstOffset, BytesPerBlock));
                dstOffset += BytesPerBlock;
            }
        }

        return output;
    }

    /// <summary>Lê e valida apenas o cabeçalho DDS DX10 BC7 (148 bytes) sem decodificar os blocos.</summary>
    public static Bc7DdsHeader ReadDdsHeader(ReadOnlySpan<byte> data)
    {
        if (data.Length < DdsHeaderBytes)
            throw new FormatException($"Arquivo DDS curto demais ({data.Length} bytes; mínimo {DdsHeaderBytes}).");

        if (BinaryPrimitives.ReadUInt32LittleEndian(data[0..4]) != DdsMagic)
            throw new FormatException("Assinatura DDS inválida (esperado 'DDS ').");

        var headerSize = BinaryPrimitives.ReadUInt32LittleEndian(data[4..8]);
        if (headerSize != 124u)
            throw new FormatException($"Tamanho de DDS_HEADER inválido: {headerSize} (esperado 124).");

        var height = BinaryPrimitives.ReadUInt32LittleEndian(data[12..16]);
        var width = BinaryPrimitives.ReadUInt32LittleEndian(data[16..20]);
        if (width is < 1 or > PngImage.MaxDimension || height is < 1 or > PngImage.MaxDimension)
            throw new FormatException($"Dimensões DDS fora do intervalo permitido: {width}x{height}.");

        var pfSize = BinaryPrimitives.ReadUInt32LittleEndian(data[76..80]);
        var fourCc = BinaryPrimitives.ReadUInt32LittleEndian(data[84..88]);
        if (pfSize != 32u || fourCc != FourCcDx10)
            throw new FormatException("O arquivo DDS não usa extensão DX10 para BC7.");

        var dxgiFormat = BinaryPrimitives.ReadUInt32LittleEndian(data[128..132]);
        if (dxgiFormat is not (DxgiFormatBc7Unorm or DxgiFormatBc7UnormSrgb))
            throw new FormatException($"Formato DXGI não suportado ({dxgiFormat}; esperado BC7 98 ou 99).");

        var dimension = BinaryPrimitives.ReadUInt32LittleEndian(data[132..136]);
        var arraySize = BinaryPrimitives.ReadUInt32LittleEndian(data[140..144]);
        if (dimension != D3d10DimensionTexture2D || arraySize != 1u)
            throw new FormatException($"Textura DDS incompatível (dimensão={dimension}, arraySize={arraySize}).");

        var payloadBytes = checked(((int)width + 3) / 4 * (((int)height + 3) / 4) * BytesPerBlock);
        return new Bc7DdsHeader((int)width, (int)height, dxgiFormat, payloadBytes);
    }

    /// <summary>Decodifica um arquivo DDS DX10 BC7 (Modo 6) de volta para <see cref="PngImage"/> RGBA8.</summary>
    public static PngImage DecodeDds(ReadOnlySpan<byte> data)
    {
        var header = ReadDdsHeader(data);
        var expectedTotal = DdsHeaderBytes + header.PayloadBytes;
        if (data.Length != expectedTotal)
            throw new FormatException($"Tamanho do DDS ({data.Length} bytes) difere do esperado ({expectedTotal} bytes).");

        var image = PngImage.CreateTransparent(header.Width, header.Height);
        var blocksX = (header.Width + 3) / 4;
        var blocksY = (header.Height + 3) / 4;
        Span<byte> blockPixels = stackalloc byte[16 * 4];
        var srcOffset = DdsHeaderBytes;

        for (var by = 0; by < blocksY; by++)
        {
            for (var bx = 0; bx < blocksX; bx++)
            {
                DecodeMode6Block(data.Slice(srcOffset, BytesPerBlock), blockPixels);
                WriteBlockClipped(image, bx * 4, by * 4, blockPixels);
                srcOffset += BytesPerBlock;
            }
        }

        return image;
    }

    /// <summary>
    /// Codifica um único bloco 4×4 (64 bytes RGBA8 em ordem linha-a-linha) em 16 bytes BC7 Modo 6.
    /// Seleciona os melhores endpoints 7-bit + p-bits (p0, p1) com refinamento por mínimos quadrados.
    /// </summary>
    public static void EncodeMode6Block(ReadOnlySpan<byte> rgba16, Span<byte> destination16)
    {
        if (rgba16.Length < 64)
            throw new ArgumentException("O bloco de origem precisa de 64 bytes (16 pixels RGBA8).", nameof(rgba16));
        if (destination16.Length < BytesPerBlock)
            throw new ArgumentException("O buffer de destino precisa de 16 bytes.", nameof(destination16));

        // 1) Estima direção principal do bloco 4×4 (extremos ao longo da diagonal da caixa delimitadora RGBA).
        FindInitialEndpoints(rgba16, out var ep0R, out var ep0G, out var ep0B, out var ep0A,
            out var ep1R, out var ep1G, out var ep1B, out var ep1A);

        // 2) Avalia todas as 4 combinações de p-bit (p0, p1) e refina por mínimos quadrados para minimizar erro RGBA².
        var bestError = long.MaxValue;
        int bestR0 = 0, bestG0 = 0, bestB0 = 0, bestA0 = 0, bestP0 = 0;
        int bestR1 = 0, bestG1 = 0, bestB1 = 0, bestA1 = 0, bestP1 = 0;
        Span<int> bestIndices = stackalloc int[16];
        Span<int> candIndices = stackalloc int[16];
        Span<int> refIndices = stackalloc int[16];

        for (var p0 = 0; p0 <= 1; p0++)
        {
            for (var p1 = 0; p1 <= 1; p1++)
            {
                var r0 = Quantize7WithPBit(ep0R, p0);
                var g0 = Quantize7WithPBit(ep0G, p0);
                var b0 = Quantize7WithPBit(ep0B, p0);
                var a0 = Quantize7WithPBit(ep0A, p0);

                var r1 = Quantize7WithPBit(ep1R, p1);
                var g1 = Quantize7WithPBit(ep1G, p1);
                var b1 = Quantize7WithPBit(ep1B, p1);
                var a1 = Quantize7WithPBit(ep1A, p1);

                var err = EvaluateAndIndex(rgba16,
                    (r0 << 1) | p0, (g0 << 1) | p0, (b0 << 1) | p0, (a0 << 1) | p0,
                    (r1 << 1) | p1, (g1 << 1) | p1, (b1 << 1) | p1, (a1 << 1) | p1,
                    candIndices);

                // 1 passo de refinamento por mínimos quadrados usando os pesos selecionados.
                if (err > 0 && TryRefineLeastSquares(rgba16, candIndices,
                        out var refR0, out var refG0, out var refB0, out var refA0,
                        out var refR1, out var refG1, out var refB1, out var refA1))
                {
                    var rr0 = Quantize7WithPBit(refR0, p0);
                    var rg0 = Quantize7WithPBit(refG0, p0);
                    var rb0 = Quantize7WithPBit(refB0, p0);
                    var ra0 = Quantize7WithPBit(refA0, p0);

                    var rr1 = Quantize7WithPBit(refR1, p1);
                    var rg1 = Quantize7WithPBit(refG1, p1);
                    var rb1 = Quantize7WithPBit(refB1, p1);
                    var ra1 = Quantize7WithPBit(refA1, p1);

                    var refErr = EvaluateAndIndex(rgba16,
                        (rr0 << 1) | p0, (rg0 << 1) | p0, (rb0 << 1) | p0, (ra0 << 1) | p0,
                        (rr1 << 1) | p1, (rg1 << 1) | p1, (rb1 << 1) | p1, (ra1 << 1) | p1,
                        refIndices);

                    if (refErr < err)
                    {
                        err = refErr;
                        r0 = rr0; g0 = rg0; b0 = rb0; a0 = ra0;
                        r1 = rr1; g1 = rg1; b1 = rb1; a1 = ra1;
                        refIndices.CopyTo(candIndices);
                    }
                }

                if (err < bestError)
                {
                    bestError = err;
                    bestR0 = r0; bestG0 = g0; bestB0 = b0; bestA0 = a0; bestP0 = p0;
                    bestR1 = r1; bestG1 = g1; bestB1 = b1; bestA1 = a1; bestP1 = p1;
                    candIndices.CopyTo(bestIndices);
                }
            }
        }

        // 3) Âncora no pixel 0 precisa ter MSB = 0 (índice 0..7): se >= 8, inverte endpoints e índices.
        if (bestIndices[0] >= 8)
        {
            (bestR0, bestR1) = (bestR1, bestR0);
            (bestG0, bestG1) = (bestG1, bestG0);
            (bestB0, bestB1) = (bestB1, bestB0);
            (bestA0, bestA1) = (bestA1, bestA0);
            (bestP0, bestP1) = (bestP1, bestP0);
            for (var i = 0; i < 16; i++)
                bestIndices[i] = 15 - bestIndices[i];
        }

        // 4) Empacota os 128 bits canônicos do Modo 6 (LSB-first).
        var writer = new BitWriter128();
        writer.Write(64u, 7);          // modo 6: 0000001 em LSB-first -> bit 6 = 1
        writer.Write((uint)bestR0, 7);
        writer.Write((uint)bestR1, 7);
        writer.Write((uint)bestG0, 7);
        writer.Write((uint)bestG1, 7);
        writer.Write((uint)bestB0, 7);
        writer.Write((uint)bestB1, 7);
        writer.Write((uint)bestA0, 7);
        writer.Write((uint)bestA1, 7);
        writer.Write((uint)bestP0, 1);
        writer.Write((uint)bestP1, 1);
        writer.Write((uint)bestIndices[0], 3);
        for (var i = 1; i < 16; i++)
            writer.Write((uint)bestIndices[i], 4);

        writer.CopyTo(destination16);
    }

    /// <summary>Decodifica um bloco BC7 Modo 6 (16 bytes) em 64 bytes RGBA8 (16 pixels 4×4).</summary>
    public static void DecodeMode6Block(ReadOnlySpan<byte> block16, Span<byte> rgba16)
    {
        if (block16.Length < BytesPerBlock)
            throw new ArgumentException("O bloco BC7 precisa de 16 bytes.", nameof(block16));
        if (rgba16.Length < 64)
            throw new ArgumentException("O destino RGBA8 precisa de 64 bytes.", nameof(rgba16));

        var reader = new BitReader128(block16);
        var modeBits = reader.Read(7);
        if (modeBits != 64u)
            throw new FormatException($"Modo BC7 inesperado ({modeBits:B7}; este decodificador suporta Modo 6).");

        var r0 = (int)reader.Read(7);
        var r1 = (int)reader.Read(7);
        var g0 = (int)reader.Read(7);
        var g1 = (int)reader.Read(7);
        var b0 = (int)reader.Read(7);
        var b1 = (int)reader.Read(7);
        var a0 = (int)reader.Read(7);
        var a1 = (int)reader.Read(7);
        var p0 = (int)reader.Read(1);
        var p1 = (int)reader.Read(1);

        var er0 = (r0 << 1) | p0;
        var eg0 = (g0 << 1) | p0;
        var eb0 = (b0 << 1) | p0;
        var ea0 = (a0 << 1) | p0;

        var er1 = (r1 << 1) | p1;
        var eg1 = (g1 << 1) | p1;
        var eb1 = (b1 << 1) | p1;
        var ea1 = (a1 << 1) | p1;

        for (var i = 0; i < 16; i++)
        {
            var idx = (int)reader.Read(i == 0 ? 3 : 4);
            var w = Weights4[idx];
            var o = i * 4;
            rgba16[o] = (byte)Interpolate(er0, er1, w);
            rgba16[o + 1] = (byte)Interpolate(eg0, eg1, w);
            rgba16[o + 2] = (byte)Interpolate(eb0, eb1, w);
            rgba16[o + 3] = (byte)Interpolate(ea0, ea1, w);
        }
    }

    // ───────────────────────────── Auxiliares internos ─────────────────────────────

    private static void WriteDdsHeader(Span<byte> header, int width, int height, int payloadBytes, uint dxgiFormat)
    {
        header.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(header[0..4], DdsMagic);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..8], 124u);              // dwSize
        BinaryPrimitives.WriteUInt32LittleEndian(header[8..12], DdsdRequiredFlags);
        BinaryPrimitives.WriteUInt32LittleEndian(header[12..16], (uint)height);
        BinaryPrimitives.WriteUInt32LittleEndian(header[16..20], (uint)width);
        BinaryPrimitives.WriteUInt32LittleEndian(header[20..24], (uint)payloadBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(header[24..28], 1u);               // dwDepth
        BinaryPrimitives.WriteUInt32LittleEndian(header[28..32], 1u);               // dwMipMapCount

        // DDS_PIXELFORMAT (offset 76, 32 bytes)
        BinaryPrimitives.WriteUInt32LittleEndian(header[76..80], 32u);              // ddspf.dwSize
        BinaryPrimitives.WriteUInt32LittleEndian(header[80..84], DdpfFourCc);       // ddspf.dwFlags
        BinaryPrimitives.WriteUInt32LittleEndian(header[84..88], FourCcDx10);       // ddspf.dwFourCC

        BinaryPrimitives.WriteUInt32LittleEndian(header[108..112], DdscapsTexture); // dwCaps

        // DDS_HEADER_DXT10 (offset 128, 20 bytes)
        BinaryPrimitives.WriteUInt32LittleEndian(header[128..132], dxgiFormat);
        BinaryPrimitives.WriteUInt32LittleEndian(header[132..136], D3d10DimensionTexture2D);
        BinaryPrimitives.WriteUInt32LittleEndian(header[136..140], 0u);             // miscFlag
        BinaryPrimitives.WriteUInt32LittleEndian(header[140..144], 1u);             // arraySize
        BinaryPrimitives.WriteUInt32LittleEndian(header[144..148], DdsAlphaModeStraight);
    }

    private static void ExtractBlockEdgeClamped(PngImage image, int startX, int startY, Span<byte> block64)
    {
        var pixels = image.Pixels;
        var w = image.Width;
        var h = image.Height;
        var dst = 0;

        for (var dy = 0; dy < 4; dy++)
        {
            var sy = Math.Min(startY + dy, h - 1);
            for (var dx = 0; dx < 4; dx++)
            {
                var sx = Math.Min(startX + dx, w - 1);
                var src = ((sy * w) + sx) * 4;
                block64[dst++] = pixels[src];
                block64[dst++] = pixels[src + 1];
                block64[dst++] = pixels[src + 2];
                block64[dst++] = pixels[src + 3];
            }
        }
    }

    private static void WriteBlockClipped(PngImage image, int startX, int startY, ReadOnlySpan<byte> block64)
    {
        var pixels = image.Pixels;
        var w = image.Width;
        var h = image.Height;

        for (var dy = 0; dy < 4; dy++)
        {
            var py = startY + dy;
            if (py >= h)
                break;

            for (var dx = 0; dx < 4; dx++)
            {
                var px = startX + dx;
                if (px >= w)
                    break;

                var src = ((dy * 4) + dx) * 4;
                var dst = ((py * w) + px) * 4;
                pixels[dst] = block64[src];
                pixels[dst + 1] = block64[src + 1];
                pixels[dst + 2] = block64[src + 2];
                pixels[dst + 3] = block64[src + 3];
            }
        }
    }

    private static void FindInitialEndpoints(
        ReadOnlySpan<byte> rgba16,
        out double ep0R, out double ep0G, out double ep0B, out double ep0A,
        out double ep1R, out double ep1G, out double ep1B, out double ep1A)
    {
        int minR = 255, minG = 255, minB = 255, minA = 255;
        int maxR = 0, maxG = 0, maxB = 0, maxA = 0;

        for (var i = 0; i < 64; i += 4)
        {
            var r = rgba16[i];
            var g = rgba16[i + 1];
            var b = rgba16[i + 2];
            var a = rgba16[i + 3];
            if (r < minR) minR = r;
            if (r > maxR) maxR = r;
            if (g < minG) minG = g;
            if (g > maxG) maxG = g;
            if (b < minB) minB = b;
            if (b > maxB) maxB = b;
            if (a < minA) minA = a;
            if (a > maxA) maxA = a;
        }

        var dR = maxR - minR;
        var dG = maxG - minG;
        var dB = maxB - minB;
        var dA = maxA - minA;

        if (dR == 0 && dG == 0 && dB == 0 && dA == 0)
        {
            ep0R = ep1R = minR;
            ep0G = ep1G = minG;
            ep0B = ep1B = minB;
            ep0A = ep1A = minA;
            return;
        }

        // Projeta pixels na diagonal da caixa delimitadora para escolher os 2 extremos reais do bloco.
        var minProj = double.MaxValue;
        var maxProj = double.MinValue;
        var minIdx = 0;
        var maxIdx = 0;

        for (var i = 0; i < 16; i++)
        {
            var o = i * 4;
            var proj = (rgba16[o] * dR) + (rgba16[o + 1] * dG) + (rgba16[o + 2] * dB) + (rgba16[o + 3] * dA);
            if (proj < minProj) { minProj = proj; minIdx = o; }
            if (proj > maxProj) { maxProj = proj; maxIdx = o; }
        }

        ep0R = rgba16[minIdx];
        ep0G = rgba16[minIdx + 1];
        ep0B = rgba16[minIdx + 2];
        ep0A = rgba16[minIdx + 3];

        ep1R = rgba16[maxIdx];
        ep1G = rgba16[maxIdx + 1];
        ep1B = rgba16[maxIdx + 2];
        ep1A = rgba16[maxIdx + 3];
    }

    private static long EvaluateAndIndex(
        ReadOnlySpan<byte> rgba16,
        int er0, int eg0, int eb0, int ea0,
        int er1, int eg1, int eb1, int ea1,
        Span<int> indices16)
    {
        Span<int> palR = stackalloc int[16];
        Span<int> palG = stackalloc int[16];
        Span<int> palB = stackalloc int[16];
        Span<int> palA = stackalloc int[16];

        for (var k = 0; k < 16; k++)
        {
            var w = Weights4[k];
            palR[k] = Interpolate(er0, er1, w);
            palG[k] = Interpolate(eg0, eg1, w);
            palB[k] = Interpolate(eb0, eb1, w);
            palA[k] = Interpolate(ea0, ea1, w);
        }

        long totalError = 0;
        for (var i = 0; i < 16; i++)
        {
            var o = i * 4;
            int pr = rgba16[o], pg = rgba16[o + 1], pb = rgba16[o + 2], pa = rgba16[o + 3];
            var bestK = 0;
            var bestErr = int.MaxValue;

            for (var k = 0; k < 16; k++)
            {
                var dr = pr - palR[k];
                var dg = pg - palG[k];
                var db = pb - palB[k];
                var da = pa - palA[k];
                var err = (dr * dr) + (dg * dg) + (db * db) + (da * da);
                if (err < bestErr)
                {
                    bestErr = err;
                    bestK = k;
                    if (err == 0)
                        break;
                }
            }

            indices16[i] = bestK;
            totalError += bestErr;
        }

        return totalError;
    }

    private static bool TryRefineLeastSquares(
        ReadOnlySpan<byte> rgba16,
        ReadOnlySpan<int> indices16,
        out double r0, out double g0, out double b0, out double a0,
        out double r1, out double g1, out double b1, out double a1)
    {
        double a00 = 0, a01 = 0, a11 = 0;
        double b0R = 0, b0G = 0, b0B = 0, b0A = 0;
        double b1R = 0, b1G = 0, b1B = 0, b1A = 0;

        for (var i = 0; i < 16; i++)
        {
            var w1 = Weights4[indices16[i]] / 64.0;
            var w0 = 1.0 - w1;
            a00 += w0 * w0;
            a01 += w0 * w1;
            a11 += w1 * w1;

            var o = i * 4;
            b0R += w0 * rgba16[o];     b1R += w1 * rgba16[o];
            b0G += w0 * rgba16[o + 1]; b1G += w1 * rgba16[o + 1];
            b0B += w0 * rgba16[o + 2]; b1B += w1 * rgba16[o + 2];
            b0A += w0 * rgba16[o + 3]; b1A += w1 * rgba16[o + 3];
        }

        var det = (a00 * a11) - (a01 * a01);
        if (Math.Abs(det) < 1e-6)
        {
            r0 = g0 = b0 = a0 = r1 = g1 = b1 = a1 = 0;
            return false;
        }

        var invDet = 1.0 / det;
        r0 = Math.Clamp(((a11 * b0R) - (a01 * b1R)) * invDet, 0.0, 255.0);
        g0 = Math.Clamp(((a11 * b0G) - (a01 * b1G)) * invDet, 0.0, 255.0);
        b0 = Math.Clamp(((a11 * b0B) - (a01 * b1B)) * invDet, 0.0, 255.0);
        a0 = Math.Clamp(((a11 * b0A) - (a01 * b1A)) * invDet, 0.0, 255.0);

        r1 = Math.Clamp(((a00 * b1R) - (a01 * b0R)) * invDet, 0.0, 255.0);
        g1 = Math.Clamp(((a00 * b1G) - (a01 * b0G)) * invDet, 0.0, 255.0);
        b1 = Math.Clamp(((a00 * b1B) - (a01 * b0B)) * invDet, 0.0, 255.0);
        a1 = Math.Clamp(((a00 * b1A) - (a01 * b0A)) * invDet, 0.0, 255.0);
        return true;
    }

    private static int Quantize7WithPBit(double value, int pBit)
    {
        var q = (int)Math.Round((value - pBit) * 0.5, MidpointRounding.AwayFromZero);
        return Math.Clamp(q, 0, 127);
    }

    private static int Interpolate(int ep0, int ep1, int weight) =>
        (((64 - weight) * ep0) + (weight * ep1) + 32) >> 6;

    private struct BitWriter128
    {
        private ulong _lo;
        private ulong _hi;
        private int _pos;

        public void Write(uint value, int bits)
        {
            var mask = bits == 32 ? uint.MaxValue : ((1u << bits) - 1u);
            var v = (ulong)(value & mask);
            if (_pos < 64)
            {
                _lo |= v << _pos;
                if (_pos + bits > 64)
                    _hi |= v >> (64 - _pos);
            }
            else
            {
                _hi |= v << (_pos - 64);
            }

            _pos += bits;
        }

        public readonly void CopyTo(Span<byte> destination16)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(destination16[0..8], _lo);
            BinaryPrimitives.WriteUInt64LittleEndian(destination16[8..16], _hi);
        }
    }

    private struct BitReader128
    {
        private readonly ulong _lo;
        private readonly ulong _hi;
        private int _pos;

        public BitReader128(ReadOnlySpan<byte> source16)
        {
            _lo = BinaryPrimitives.ReadUInt64LittleEndian(source16[0..8]);
            _hi = BinaryPrimitives.ReadUInt64LittleEndian(source16[8..16]);
            _pos = 0;
        }

        public uint Read(int bits)
        {
            ulong raw;
            if (_pos < 64)
            {
                raw = _lo >> _pos;
                if (_pos + bits > 64)
                    raw |= _hi << (64 - _pos);
            }
            else
            {
                raw = _hi >> (_pos - 64);
            }

            _pos += bits;
            var mask = bits == 32 ? ulong.MaxValue : ((1UL << bits) - 1UL);
            return (uint)(raw & mask);
        }
    }
}
