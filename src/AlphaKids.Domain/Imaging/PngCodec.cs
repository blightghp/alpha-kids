namespace AlphaKids.Domain.Imaging;

/// <summary>
/// Codec PNG próprio do empacotador (sem pacote externo): <see cref="Decode"/> lê qualquer PNG válido para RGBA8 com alfa
/// direto e <see cref="Encode"/> grava RGBA8. Entradas malformadas, grandes demais ou "bombas" lançam
/// <see cref="FormatException"/> com mensagem em pt-BR — nunca outro tipo de exceção, nunca alocação proporcional a um
/// tamanho declarado e não verificado (CWE-400). Ignora gAMA/sRGB/iCCP: as amostras são tratadas como estão.
/// </summary>
public static class PngCodec
{
    /// <summary>Menor quantidade de bytes que <see cref="ReadHeader"/> precisa (assinatura + chunk IHDR).</summary>
    public const int HeaderBytes = 8 + 12 + 13;

    /// <summary>Lê só a assinatura e o IHDR (bastam os primeiros <see cref="HeaderBytes"/> bytes do arquivo) e confere o CRC.</summary>
    /// <exception cref="FormatException">Assinatura ou IHDR inválidos, truncados, corrompidos ou acima do limite.</exception>
    public static PngHeader ReadHeader(ReadOnlySpan<byte> png) => PngDecoder.ReadHeader(png);

    /// <summary>Decodifica um PNG completo para RGBA8 com alfa direto.</summary>
    /// <exception cref="FormatException">PNG malformado, truncado, corrompido, com sobras, acima de 8192×8192 ou "bomba".</exception>
    public static PngImage Decode(ReadOnlySpan<byte> png) => PngDecoder.Decode(png);

    /// <summary>Codifica a imagem como PNG RGBA8 (filtro adaptativo, <c>ZLibStream</c> em nível <c>SmallestSize</c>).</summary>
    public static byte[] Encode(PngImage image) => PngEncoder.Encode(image);
}
