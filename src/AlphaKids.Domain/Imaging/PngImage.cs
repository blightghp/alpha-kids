namespace AlphaKids.Domain.Imaging;

/// <summary>Pixel RGBA de 8 bits por canal com alfa direto (não pré-multiplicado).</summary>
public readonly record struct Rgba8(byte R, byte G, byte B, byte A)
{
    /// <summary>Pixel totalmente transparente (todos os canais em zero).</summary>
    public static Rgba8 Transparent => default;
}

/// <summary>
/// Imagem RGBA de 8 bits por canal, <b>alfa direto</b> (não pré-multiplicado), linhas de cima para baixo e pixels
/// <c>R, G, B, A</c> consecutivos — o formato de troca de todo o empacotador (ADR-0028). A pré-multiplicação só existe
/// dentro das operações de reamostragem (<see cref="ImageOps.Resize"/>).
/// </summary>
public sealed class PngImage
{
    /// <summary>Maior largura/altura aceita (a mesma do decodificador PNG; CWE-400).</summary>
    public const int MaxDimension = 8192;

    /// <summary>Bytes por pixel (RGBA8).</summary>
    public const int BytesPerPixel = 4;

    /// <summary>Cria uma imagem sobre o vetor de pixels informado (sem cópia — o vetor passa a pertencer à imagem).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Largura ou altura fora de <c>[1, <see cref="MaxDimension"/>]</c>.</exception>
    /// <exception cref="ArgumentException">O vetor não tem exatamente <c>largura × altura × 4</c> bytes.</exception>
    public PngImage(int width, int height, byte[] pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        ValidateDimensions(width, height);

        var expected = (long)width * height * BytesPerPixel;
        if (pixels.LongLength != expected)
        {
            throw new ArgumentException(
                $"O vetor de pixels deve ter {expected} bytes ({width}×{height}×{BytesPerPixel}), mas tem {pixels.LongLength}.",
                nameof(pixels));
        }

        Width = width;
        Height = height;
        Pixels = pixels;
    }

    /// <summary>Largura em pixels.</summary>
    public int Width { get; }

    /// <summary>Altura em pixels.</summary>
    public int Height { get; }

    /// <summary>Pixels RGBA8, linha a linha (tamanho <c>Width × Height × 4</c>).</summary>
    public byte[] Pixels { get; }

    /// <summary>Bytes por linha (<c>Width × 4</c>).</summary>
    public int Stride => Width * BytesPerPixel;

    /// <summary>Cria uma imagem totalmente transparente (todos os bytes em zero).</summary>
    public static PngImage CreateTransparent(int width, int height)
    {
        ValidateDimensions(width, height);
        return new PngImage(width, height, new byte[(long)width * height * BytesPerPixel]);
    }

    /// <summary>Cria uma imagem preenchida com uma única cor.</summary>
    public static PngImage CreateFilled(int width, int height, Rgba8 color)
    {
        var image = CreateTransparent(width, height);
        var span = image.Pixels.AsSpan();
        for (var i = 0; i < span.Length; i += BytesPerPixel)
        {
            span[i] = color.R;
            span[i + 1] = color.G;
            span[i + 2] = color.B;
            span[i + 3] = color.A;
        }

        return image;
    }

    /// <summary>Linha <paramref name="y"/> como janela mutável sobre <see cref="Pixels"/>.</summary>
    public Span<byte> GetRow(int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return Pixels.AsSpan(y * Stride, Stride);
    }

    /// <summary>Lê o pixel em (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public Rgba8 GetPixel(int x, int y)
    {
        var o = OffsetOf(x, y);
        return new Rgba8(Pixels[o], Pixels[o + 1], Pixels[o + 2], Pixels[o + 3]);
    }

    /// <summary>Grava o pixel em (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public void SetPixel(int x, int y, Rgba8 color)
    {
        var o = OffsetOf(x, y);
        Pixels[o] = color.R;
        Pixels[o + 1] = color.G;
        Pixels[o + 2] = color.B;
        Pixels[o + 3] = color.A;
    }

    /// <summary>Cópia independente da imagem.</summary>
    public PngImage Clone() => new(Width, Height, (byte[])Pixels.Clone());

    /// <summary>Verdadeiro se as dimensões e todos os bytes forem idênticos.</summary>
    public bool PixelsEqual(PngImage other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Width == other.Width && Height == other.Height && Pixels.AsSpan().SequenceEqual(other.Pixels);
    }

    internal static void ValidateDimensions(int width, int height)
    {
        if (width < 1 || width > MaxDimension)
        {
            throw new ArgumentOutOfRangeException(
                nameof(width), width, $"A largura deve estar entre 1 e {MaxDimension} pixels.");
        }

        if (height < 1 || height > MaxDimension)
        {
            throw new ArgumentOutOfRangeException(
                nameof(height), height, $"A altura deve estar entre 1 e {MaxDimension} pixels.");
        }
    }

    private int OffsetOf(int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, Width);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return (y * Width + x) * BytesPerPixel;
    }
}
