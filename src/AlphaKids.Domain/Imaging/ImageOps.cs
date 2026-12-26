namespace AlphaKids.Domain.Imaging;

/// <summary>
/// Operações de imagem do empacotador sobre <see cref="PngImage"/> (RGBA8, alfa direto). Todas, exceto <see cref="Blit(PngImage, PngImage, int, int)"/>,
/// devolvem uma imagem nova e nunca alteram a entrada. Tudo é determinístico (sem <c>Random</c>, sem relógio, sem cultura).
/// </summary>
public static partial class ImageOps
{
    /// <summary>Maior raio aceito por <see cref="BleedTransparent"/> (a janela de busca é <c>(2r+1)²</c>).</summary>
    public const int MaxBleedRadius = 64;

    /// <summary>
    /// Converte alfa direto em alfa <b>pré-multiplicado</b> de 8 bits: <c>c' = round(c·a / 255)</c>. O resultado é uma
    /// representação de trabalho/inspeção — não deve ser gravado como PNG. Perde precisão com alfa baixo; as reamostragens
    /// usam ponto flutuante internamente e não passam por aqui.
    /// </summary>
    public static PngImage PremultiplyAlpha(PngImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var result = image.Clone();
        var p = result.Pixels.AsSpan();
        for (var i = 0; i < p.Length; i += PngImage.BytesPerPixel)
        {
            int a = p[i + 3];
            p[i] = (byte)(((p[i] * a) + 127) / 255);
            p[i + 1] = (byte)(((p[i + 1] * a) + 127) / 255);
            p[i + 2] = (byte)(((p[i + 2] * a) + 127) / 255);
        }

        return result;
    }

    /// <summary>
    /// Inverso de <see cref="PremultiplyAlpha"/>: <c>c = min(255, round(c'·255 / a))</c>; com alfa 0 a cor vira (0, 0, 0).
    /// </summary>
    public static PngImage Unpremultiply(PngImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var result = image.Clone();
        var p = result.Pixels.AsSpan();
        for (var i = 0; i < p.Length; i += PngImage.BytesPerPixel)
        {
            int a = p[i + 3];
            if (a == 0)
            {
                p[i] = 0;
                p[i + 1] = 0;
                p[i + 2] = 0;
                continue;
            }

            p[i] = UnpremultiplyChannel(p[i], a);
            p[i + 1] = UnpremultiplyChannel(p[i + 1], a);
            p[i + 2] = UnpremultiplyChannel(p[i + 2], a);
        }

        return result;
    }

    /// <summary>
    /// <i>Alpha bleed</i>: a cor RGB de cada pixel <b>totalmente transparente</b> (alfa 0) passa a ser a do pixel mais próximo com
    /// alfa &gt; 0 dentro da janela quadrada <c>[−raio, +raio]²</c> (distância euclidiana ao quadrado; empate → o primeiro na varredura
    /// de cima para baixo e da esquerda para a direita). O canal alfa nunca muda; pixels sem vizinho na janela ficam como estão.
    /// Só os pixels originais servem de fonte (a cor não "escorre" em cascata além do raio).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="radius"/> fora de <c>[0, <see cref="MaxBleedRadius"/>]</c>.</exception>
    public static PngImage BleedTransparent(PngImage image, int radius)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (radius < 0 || radius > MaxBleedRadius)
            throw new ArgumentOutOfRangeException(nameof(radius), radius, $"O raio do bleed deve estar entre 0 e {MaxBleedRadius}.");

        var result = image.Clone();
        if (radius == 0)
            return result;

        var width = image.Width;
        var height = image.Height;
        var source = image.Pixels;
        var target = result.Pixels;

        // Só quem tem algum pixel visível na janela precisa de busca; os vizinhos são visitados do mais próximo para o mais
        // distante (empate → linha, depois coluna), então o primeiro visível é o mesmo que a varredura completa escolheria.
        var near = NearVisibleMask(source, width, height, radius);
        var offsets = NearestFirstOffsets(radius);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = (y * width) + x;
                var index = pixel * PngImage.BytesPerPixel;
                if (source[index + 3] != 0 || !near[pixel])
                    continue;

                foreach (var (dx, dy) in offsets)
                {
                    var sx = x + dx;
                    var sy = y + dy;
                    if ((uint)sx >= (uint)width || (uint)sy >= (uint)height)
                        continue;

                    var candidate = ((sy * width) + sx) * PngImage.BytesPerPixel;
                    if (source[candidate + 3] == 0)
                        continue;

                    target[index] = source[candidate];
                    target[index + 1] = source[candidate + 1];
                    target[index + 2] = source[candidate + 2];
                    break;
                }
            }
        }

        return result;
    }

    /// <summary>Marca os pixels com algum pixel visível (alfa &gt; 0) na janela <c>[−raio, +raio]²</c>, em tempo linear.</summary>
    private static bool[] NearVisibleMask(byte[] source, int width, int height, int radius)
    {
        var rows = new bool[width * height];
        for (var y = 0; y < height; y++)
        {
            var count = 0;
            for (var x = 0; x < Math.Min(radius, width); x++)
                count += source[(((y * width) + x) * PngImage.BytesPerPixel) + 3] != 0 ? 1 : 0;

            for (var x = 0; x < width; x++)
            {
                if (x + radius < width)
                    count += source[(((y * width) + x + radius) * PngImage.BytesPerPixel) + 3] != 0 ? 1 : 0;
                if (x - radius - 1 >= 0)
                    count -= source[(((y * width) + x - radius - 1) * PngImage.BytesPerPixel) + 3] != 0 ? 1 : 0;
                rows[(y * width) + x] = count > 0;
            }
        }

        var near = new bool[width * height];
        for (var x = 0; x < width; x++)
        {
            var count = 0;
            for (var y = 0; y < Math.Min(radius, height); y++)
                count += rows[(y * width) + x] ? 1 : 0;

            for (var y = 0; y < height; y++)
            {
                if (y + radius < height)
                    count += rows[((y + radius) * width) + x] ? 1 : 0;
                if (y - radius - 1 >= 0)
                    count -= rows[((y - radius - 1) * width) + x] ? 1 : 0;
                near[(y * width) + x] = count > 0;
            }
        }

        return near;
    }

    private static (int Dx, int Dy)[] NearestFirstOffsets(int radius)
    {
        var offsets = new List<(int Dx, int Dy)>(((2 * radius) + 1) * ((2 * radius) + 1));
        for (var dy = -radius; dy <= radius; dy++)
        {
            for (var dx = -radius; dx <= radius; dx++)
            {
                if (dx != 0 || dy != 0)
                    offsets.Add((dx, dy));
            }
        }

        offsets.Sort(static (a, b) =>
        {
            var c = ((a.Dx * a.Dx) + (a.Dy * a.Dy)).CompareTo((b.Dx * b.Dx) + (b.Dy * b.Dy));
            if (c != 0)
                return c;
            c = a.Dy.CompareTo(b.Dy);
            return c != 0 ? c : a.Dx.CompareTo(b.Dx);
        });
        return offsets.ToArray();
    }

    /// <summary>
    /// Extrusão de bordas: devolve uma imagem <c>(largura + 2·n) × (altura + 2·n)</c> com a original no centro e um anel de
    /// <paramref name="pixels"/> pixels que replica os pixels de borda (os cantos replicam o pixel do canto). Com filtro bilinear,
    /// isso impede que a vizinhança do atlas "vaze" para dentro da região.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Negativo ou resultado acima de <see cref="PngImage.MaxDimension"/>.</exception>
    public static PngImage ExtrudeEdges(PngImage image, int pixels = 1)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (pixels < 0)
            throw new ArgumentOutOfRangeException(nameof(pixels), pixels, "A extrusão não pode ser negativa.");

        if (pixels > PngImage.MaxDimension
            || (long)image.Width + (2L * pixels) > PngImage.MaxDimension
            || (long)image.Height + (2L * pixels) > PngImage.MaxDimension)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pixels), pixels, $"A imagem extrudada passaria de {PngImage.MaxDimension} pixels de lado.");
        }

        var width = image.Width + (2 * pixels);
        var height = image.Height + (2 * pixels);
        var result = PngImage.CreateTransparent(width, height);
        var ring = pixels * PngImage.BytesPerPixel;

        for (var y = 0; y < height; y++)
        {
            var sourceRow = image.Pixels.AsSpan(Math.Clamp(y - pixels, 0, image.Height - 1) * image.Stride, image.Stride);
            var row = result.GetRow(y);

            var left = sourceRow[..PngImage.BytesPerPixel];
            var right = sourceRow[^PngImage.BytesPerPixel..];
            for (var x = 0; x < pixels; x++)
            {
                left.CopyTo(row.Slice(x * PngImage.BytesPerPixel, PngImage.BytesPerPixel));
                right.CopyTo(row.Slice(ring + image.Stride + (x * PngImage.BytesPerPixel), PngImage.BytesPerPixel));
            }

            sourceRow.CopyTo(row[ring..]);
        }

        return result;
    }

    /// <summary>
    /// Copia (substitui, sem mistura de alfa) toda a <paramref name="source"/> sobre <paramref name="destination"/> com o canto
    /// superior esquerdo em (<paramref name="destinationX"/>, <paramref name="destinationY"/>), recortando o que sair do destino.
    /// Posições negativas ou totalmente fora são válidas (nada é copiado se não houver sobreposição).
    /// </summary>
    public static void Blit(PngImage destination, PngImage source, int destinationX, int destinationY)
    {
        ArgumentNullException.ThrowIfNull(source);
        Blit(destination, source, 0, 0, source.Width, source.Height, destinationX, destinationY);
    }

    /// <summary>Como <see cref="Blit(PngImage, PngImage, int, int)"/>, mas copiando apenas o retângulo indicado da origem.</summary>
    /// <exception cref="ArgumentException">Origem e destino são a mesma imagem.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Retângulo de origem negativo ou fora da imagem de origem.</exception>
    public static void Blit(
        PngImage destination,
        PngImage source,
        int sourceX,
        int sourceY,
        int width,
        int height,
        int destinationX,
        int destinationY)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(source);
        if (ReferenceEquals(destination, source))
            throw new ArgumentException("A origem e o destino do Blit devem ser imagens diferentes.", nameof(source));

        if (sourceX < 0 || sourceY < 0 || width < 0 || height < 0
            || (long)sourceX + width > source.Width || (long)sourceY + height > source.Height)
        {
            throw new ArgumentOutOfRangeException(
                nameof(width), $"O retângulo de origem ({sourceX}, {sourceY}, {width}×{height}) não cabe na imagem de {source.Width}×{source.Height}.");
        }

        // Interseção com o destino, em aritmética de 64 bits (posições extremas não podem estourar).
        var x0 = Math.Max(0L, destinationX);
        var y0 = Math.Max(0L, destinationY);
        var x1 = Math.Min(destination.Width, (long)destinationX + width);
        var y1 = Math.Min(destination.Height, (long)destinationY + height);
        if (x0 >= x1 || y0 >= y1)
            return;

        var copyBytes = (int)(x1 - x0) * PngImage.BytesPerPixel;
        var sourceOffsetX = sourceX + (int)(x0 - destinationX);
        var sourceOffsetY = sourceY + (int)(y0 - destinationY);

        for (var row = 0; row < (int)(y1 - y0); row++)
        {
            var sourceSpan = source.Pixels.AsSpan((((sourceOffsetY + row) * source.Width) + sourceOffsetX) * PngImage.BytesPerPixel, copyBytes);
            var targetSpan = destination.Pixels.AsSpan(((((int)y0 + row) * destination.Width) + (int)x0) * PngImage.BytesPerPixel, copyBytes);
            sourceSpan.CopyTo(targetSpan);
        }
    }

    /// <summary>Recorta o retângulo (<paramref name="x"/>, <paramref name="y"/>, <paramref name="width"/>×<paramref name="height"/>) numa imagem nova.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Retângulo vazio, negativo ou fora da imagem.</exception>
    public static PngImage Crop(PngImage image, int x, int y, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (x < 0 || y < 0 || width < 1 || height < 1
            || (long)x + width > image.Width || (long)y + height > image.Height)
        {
            throw new ArgumentOutOfRangeException(
                nameof(width), $"O recorte ({x}, {y}, {width}×{height}) não cabe na imagem de {image.Width}×{image.Height}.");
        }

        var result = PngImage.CreateTransparent(width, height);
        Blit(result, image, x, y, width, height, 0, 0);
        return result;
    }

    private static byte UnpremultiplyChannel(int premultiplied, int alpha) =>
        (byte)Math.Min(255, ((premultiplied * 255 * 2) + alpha) / (2 * alpha));
}
