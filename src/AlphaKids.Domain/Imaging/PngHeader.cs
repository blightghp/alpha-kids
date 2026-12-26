namespace AlphaKids.Domain.Imaging;

/// <summary>Tipo de cor do PNG (campo <c>color type</c> do chunk IHDR).</summary>
public enum PngColorType : byte
{
    /// <summary>Tons de cinza (profundidades 1, 2, 4, 8 e 16).</summary>
    Grayscale = 0,

    /// <summary>Cor verdadeira RGB (8 e 16).</summary>
    Truecolor = 2,

    /// <summary>Paleta indexada (1, 2, 4 e 8).</summary>
    Indexed = 3,

    /// <summary>Tons de cinza com alfa (8 e 16).</summary>
    GrayscaleAlpha = 4,

    /// <summary>RGB com alfa (8 e 16).</summary>
    TruecolorAlpha = 6,
}

/// <summary>Conteúdo do chunk IHDR de um PNG.</summary>
/// <param name="Width">Largura em pixels (1 a <see cref="PngImage.MaxDimension"/>).</param>
/// <param name="Height">Altura em pixels (1 a <see cref="PngImage.MaxDimension"/>).</param>
/// <param name="BitDepth">Bits por amostra (1, 2, 4, 8 ou 16, conforme o tipo de cor).</param>
/// <param name="ColorType">Tipo de cor.</param>
/// <param name="Interlaced">Verdadeiro para entrelaçamento Adam7.</param>
public readonly record struct PngHeader(int Width, int Height, int BitDepth, PngColorType ColorType, bool Interlaced);
