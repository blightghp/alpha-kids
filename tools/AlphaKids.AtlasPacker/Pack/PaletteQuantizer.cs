using AlphaKids.Domain.Imaging;

namespace AlphaKids.AtlasPacker;

/// <summary>Resultado da redução de uma página a uma paleta de até 256 cores.</summary>
/// <param name="Palette">Entradas RGBA com alfa direto (4 bytes por entrada).</param>
/// <param name="Indices">Um índice por pixel, linha a linha.</param>
/// <param name="Image">A página reconstruída a partir da paleta (o que o jogo vai ver).</param>
/// <param name="MeanError">Erro médio (maior diferença entre canais, pré-multiplicada) sobre os pixels visíveis.</param>
/// <param name="HighError">Percentil 99 do mesmo erro.</param>
internal sealed record PaletteResult(byte[] Palette, byte[] Indices, PngImage Image, double MeanError, int HighError);

/// <summary>
/// Reduz uma página RGBA a no máximo 256 cores, de forma determinística. Os pixels visíveis são agrupados em espaço
/// pré-multiplicado (corte mediano seguido de k-médias); os transparentes ganham entradas próprias, todas com alfa 0, para
/// preservar a cor do sangramento usada pela filtragem bilinear. Cores iguais sempre viram a mesma entrada, então a
/// extrusão de 1 px continua idêntica ao pixel de borda.
/// </summary>
internal static class PaletteQuantizer
{
    public const int PaletteSize = 256;
    private const int TransparentEntries = 32;
    private const int Iterations = 10;

    /// <summary>Fração do erro de cor espalhada aos vizinhos (Floyd–Steinberg em zigue-zague); evita faixas em degradês.</summary>
    private const double DitherStrength = 0.8;

    /// <summary>Limites de qualidade: acima deles a página continua em cor verdadeira.</summary>
    public const double MaxMeanError = 6.0;

    public const int MaxHighError = 40;

    // Pesos da distância (vermelho, verde, azul, alfa): o olho distingue melhor o verde, e o alfa define o contorno.
    private const int Wr = 2;
    private const int Wg = 4;
    private const int Wb = 3;
    private const int Wa = 4;

    public static bool IsAcceptable(PaletteResult result) =>
        result.MeanError <= MaxMeanError && result.HighError <= MaxHighError;

    /// <param name="regions">Regiões dos desenhos: a extrusão de 1 px é refeita depois do dithering.</param>
    public static PaletteResult Quantize(PngImage image, IReadOnlyList<(int X, int Y, int Width, int Height)>? regions = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        var pixels = image.Pixels;
        var count = image.Width * image.Height;

        var visible = new Dictionary<uint, long>();
        var hidden = new Dictionary<uint, long>();
        for (var i = 0; i < count; i++)
        {
            var o = i * PngImage.BytesPerPixel;
            var key = Key(pixels[o], pixels[o + 1], pixels[o + 2], pixels[o + 3]);
            var target = pixels[o + 3] == 0 ? hidden : visible;
            target[key] = target.GetValueOrDefault(key) + 1;
        }

        // Se todas as cores cabem, a página sai sem perda; senão as transparentes ficam com uma fatia fixa da paleta.
        var hiddenSlots = visible.Count + hidden.Count <= PaletteSize ? hidden.Count : Math.Min(TransparentEntries, hidden.Count);
        var visibleSlots = PaletteSize - hiddenSlots;

        var palette = new List<uint>(PaletteSize);
        palette.AddRange(Cluster(visible, visibleSlots, premultiplied: true));
        var firstHidden = palette.Count;
        palette.AddRange(Cluster(hidden, hiddenSlots, premultiplied: false));

        // Cores parecidas em índices vizinhos ajudam a compressão; transparentes primeiro, depois por alfa e luminância.
        palette.Sort(static (a, b) => SortKey(a).CompareTo(SortKey(b)));
        firstHidden = 0;
        while (firstHidden < palette.Count && (palette[firstHidden] >> 24) == 0)
            firstHidden++;

        var table = new byte[palette.Count * 4];
        for (var i = 0; i < palette.Count; i++)
        {
            table[(i * 4) + 0] = (byte)palette[i];
            table[(i * 4) + 1] = (byte)(palette[i] >> 8);
            table[(i * 4) + 2] = (byte)(palette[i] >> 16);
            table[(i * 4) + 3] = (byte)(palette[i] >> 24);
        }

        var indices = new byte[count];
        Dither(image, table, firstHidden, palette.Count, indices);
        foreach (var region in regions ?? [])
            Extrude(indices, image.Width, image.Height, region);

        var rebuilt = PngImage.CreateTransparent(image.Width, image.Height);
        var histogram = new long[256];
        long visiblePixels = 0;
        long errorSum = 0;
        for (var i = 0; i < count; i++)
        {
            var o = i * PngImage.BytesPerPixel;
            var p = indices[i] * 4;
            rebuilt.Pixels[o] = table[p];
            rebuilt.Pixels[o + 1] = table[p + 1];
            rebuilt.Pixels[o + 2] = table[p + 2];
            rebuilt.Pixels[o + 3] = table[p + 3];
        }

        // O erro é medido em blocos 2x2 (o que o olho e a filtragem veem), não pixel a pixel.
        var delta = new int[4];
        for (var y = 0; y < image.Height; y += 2)
        {
            for (var x = 0; x < image.Width; x += 2)
            {
                Array.Clear(delta);
                var samples = 0;
                for (var dy = 0; dy < 2 && y + dy < image.Height; dy++)
                {
                    for (var dx = 0; dx < 2 && x + dx < image.Width; dx++)
                    {
                        var o = (((y + dy) * image.Width) + x + dx) * PngImage.BytesPerPixel;
                        var alpha = pixels[o + 3];
                        if (alpha == 0)
                            continue;

                        samples++;
                        delta[3] += alpha - rebuilt.Pixels[o + 3];
                        for (var c = 0; c < 3; c++)
                            delta[c] += (pixels[o + c] * alpha / 255) - (rebuilt.Pixels[o + c] * rebuilt.Pixels[o + 3] / 255);
                    }
                }

                if (samples == 0)
                    continue;

                var error = 0;
                for (var c = 0; c < 4; c++)
                    error = Math.Max(error, Math.Abs(delta[c]) / samples);

                histogram[Math.Min(error, 255)]++;
                errorSum += Math.Min(error, 255);
                visiblePixels++;
            }
        }

        var high = 0;
        if (visiblePixels > 0)
        {
            var limit = (long)Math.Ceiling(visiblePixels * 0.99);
            long seen = 0;
            while (high < 255 && (seen += histogram[high]) < limit)
                high++;
        }

        return new PaletteResult(table, indices, rebuilt, visiblePixels == 0 ? 0 : (double)errorSum / visiblePixels, high);
    }

    /// <summary>
    /// Escolhe o índice de cada pixel. Só os pixels visíveis difundem erro, e só de cor: o alfa fica exato para o contorno
    /// não pontilhar, e os transparentes usam a entrada transparente mais próxima.
    /// </summary>
    private static void Dither(PngImage image, byte[] table, int firstVisible, int end, byte[] indices)
    {
        var width = image.Width;
        var height = image.Height;
        var pixels = image.Pixels;
        var current = new double[(width + 2) * 3];
        var next = new double[(width + 2) * 3];
        var visibleCache = new Dictionary<uint, byte>();
        var hiddenCache = new Dictionary<uint, byte>();
        for (var y = 0; y < height; y++)
        {
            var forward = (y & 1) == 0;
            for (var step = 0; step < width; step++)
            {
                var x = forward ? step : width - 1 - step;
                var i = (y * width) + x;
                var o = i * PngImage.BytesPerPixel;
                var alpha = pixels[o + 3];
                if (alpha == 0)
                {
                    var hiddenKey = Key(pixels[o], pixels[o + 1], pixels[o + 2], 0);
                    if (!hiddenCache.TryGetValue(hiddenKey, out var h))
                        hiddenCache[hiddenKey] = h = Nearest(table, 0, firstVisible, hiddenKey, premultiplied: false);
                    indices[i] = h;
                    continue;
                }

                var e = (x + 1) * 3;
                var r = (byte)Math.Clamp(Math.Round(pixels[o] + current[e]), 0, 255);
                var g = (byte)Math.Clamp(Math.Round(pixels[o + 1] + current[e + 1]), 0, 255);
                var b = (byte)Math.Clamp(Math.Round(pixels[o + 2] + current[e + 2]), 0, 255);
                var key = Key(r, g, b, alpha);
                if (!visibleCache.TryGetValue(key, out var index))
                    visibleCache[key] = index = Nearest(table, firstVisible, end, key, premultiplied: true);
                indices[i] = index;

                var p = index * 4;
                var direction = forward ? 1 : -1;
                for (var c = 0; c < 3; c++)
                {
                    var target = c == 0 ? r : c == 1 ? g : b;
                    var error = (target - table[p + c]) * DitherStrength * (alpha / 255.0);
                    current[e + (direction * 3) + c] += error * 7 / 16;
                    next[e - (direction * 3) + c] += error * 3 / 16;
                    next[e + c] += error * 5 / 16;
                    next[e + (direction * 3) + c] += error * 1 / 16;
                }
            }

            (current, next) = (next, current);
            Array.Clear(next);
        }
    }

    /// <summary>Repete o índice de borda no anel de 1 px ao redor da região (os cantos, o do canto).</summary>
    private static void Extrude(byte[] indices, int width, int height, (int X, int Y, int Width, int Height) region)
    {
        var right = region.X + region.Width;
        var bottom = region.Y + region.Height;
        if (region.X < 1 || region.Y < 1 || right >= width || bottom >= height)
            return;

        for (var y = region.Y - 1; y <= bottom; y++)
        {
            var sy = Math.Clamp(y, region.Y, bottom - 1);
            for (var x = region.X - 1; x <= right; x++)
            {
                var sx = Math.Clamp(x, region.X, right - 1);
                if (sx != x || sy != y)
                    indices[(y * width) + x] = indices[(sy * width) + sx];
            }
        }
    }

    private static uint Key(byte r, byte g, byte b, byte a) => (uint)(r | (g << 8) | (b << 16) | (a << 24));

    private static ulong SortKey(uint color)
    {
        var r = color & 0xFF;
        var g = (color >> 8) & 0xFF;
        var b = (color >> 16) & 0xFF;
        var a = color >> 24;
        var group = a == 0 ? 0u : a == 255 ? 2u : 1u;
        var luminance = (r * 54) + (g * 183) + (b * 19);
        return ((ulong)group << 56) | ((ulong)luminance << 32) | color;
    }

    /// <summary>Ponto no espaço de agrupamento: pré-multiplicado para pixels visíveis, RGB puro para transparentes.</summary>
    private struct Point
    {
        public double R;
        public double G;
        public double B;
        public double A;
        public double Weight;
    }

    private static List<uint> Cluster(Dictionary<uint, long> colors, int slots, bool premultiplied)
    {
        var result = new List<uint>(slots);
        if (slots <= 0 || colors.Count == 0)
            return result;

        var keys = colors.Keys.ToArray();
        Array.Sort(keys);

        if (keys.Length <= slots)
        {
            result.AddRange(keys);
            return result;
        }

        // Histograma grosso (6 bits por canal): o agrupamento trabalha sobre ele, com as médias exatas de cada célula.
        var cells = new SortedDictionary<uint, Point>();
        foreach (var key in keys)
        {
            var weight = (double)colors[key];
            var cell = (key >> 2) & 0x3F3F3F3Fu;
            var point = ToPoint(key, premultiplied);
            cells.TryGetValue(cell, out var sum);
            sum.R += point.R * weight;
            sum.G += point.G * weight;
            sum.B += point.B * weight;
            sum.A += point.A * weight;
            sum.Weight += weight;
            cells[cell] = sum;
        }

        var points = new Point[cells.Count];
        var n = 0;
        foreach (var sum in cells.Values)
        {
            points[n++] = new Point
            {
                R = sum.R / sum.Weight,
                G = sum.G / sum.Weight,
                B = sum.B / sum.Weight,
                A = sum.A / sum.Weight,
                Weight = sum.Weight,
            };
        }

        var centers = MedianCut(points, slots);
        Refine(points, centers);

        foreach (var center in centers)
            result.Add(ToColor(center, premultiplied));

        return result.Distinct().ToList();
    }

    private static Point ToPoint(uint key, bool premultiplied)
    {
        var a = key >> 24;
        var factor = premultiplied ? a / 255.0 : 1.0;
        return new Point
        {
            R = (key & 0xFF) * factor,
            G = ((key >> 8) & 0xFF) * factor,
            B = ((key >> 16) & 0xFF) * factor,
            A = premultiplied ? a : 0,
            Weight = 1,
        };
    }

    private static uint ToColor(Point center, bool premultiplied)
    {
        var a = premultiplied ? (byte)Math.Clamp(Math.Round(center.A), 1, 255) : (byte)0;
        var factor = premultiplied ? 255.0 / a : 1.0;
        return Key(
            (byte)Math.Clamp(Math.Round(center.R * factor), 0, 255),
            (byte)Math.Clamp(Math.Round(center.G * factor), 0, 255),
            (byte)Math.Clamp(Math.Round(center.B * factor), 0, 255),
            a);
    }

    private static Point[] MedianCut(Point[] points, int slots)
    {
        var items = (Point[])points.Clone();
        var boxes = new List<(int Start, int Length, double Score, int Axis)> { Measure(items, 0, items.Length) };
        while (boxes.Count < slots)
        {
            var best = -1;
            for (var i = 0; i < boxes.Count; i++)
            {
                if (boxes[i].Length > 1 && boxes[i].Score > 0 && (best < 0 || boxes[i].Score > boxes[best].Score))
                    best = i;
            }

            if (best < 0)
                break;

            var box = boxes[best];
            var axis = box.Axis;
            var segment = items.AsSpan(box.Start, box.Length);
            segment.Sort((x, y) =>
            {
                var order = Component(x, axis).CompareTo(Component(y, axis));
                return order != 0 ? order : (x.R + (x.G * 256) + (x.B * 65536) + x.A).CompareTo(y.R + (y.G * 256) + (y.B * 65536) + y.A);
            });

            double total = 0;
            foreach (var p in segment)
                total += p.Weight;

            double running = 0;
            var cut = 1;
            for (var i = 0; i < segment.Length - 1; i++)
            {
                running += segment[i].Weight;
                cut = i + 1;
                if (running >= total / 2)
                    break;
            }

            boxes[best] = Measure(items, box.Start, cut);
            boxes.Add(Measure(items, box.Start + cut, box.Length - cut));
        }

        var centers = new Point[boxes.Count];
        for (var i = 0; i < boxes.Count; i++)
        {
            var sum = default(Point);
            foreach (var p in items.AsSpan(boxes[i].Start, boxes[i].Length))
            {
                sum.R += p.R * p.Weight;
                sum.G += p.G * p.Weight;
                sum.B += p.B * p.Weight;
                sum.A += p.A * p.Weight;
                sum.Weight += p.Weight;
            }

            centers[i] = new Point { R = sum.R / sum.Weight, G = sum.G / sum.Weight, B = sum.B / sum.Weight, A = sum.A / sum.Weight };
        }

        return centers;
    }

    private static double Component(in Point p, int axis) => axis switch
    {
        0 => p.R,
        1 => p.G,
        2 => p.B,
        _ => p.A,
    };

    private static (int Start, int Length, double Score, int Axis) Measure(Point[] items, int start, int length)
    {
        Span<double> mean = stackalloc double[4];
        double weight = 0;
        for (var i = start; i < start + length; i++)
        {
            var p = items[i];
            mean[0] += p.R * p.Weight;
            mean[1] += p.G * p.Weight;
            mean[2] += p.B * p.Weight;
            mean[3] += p.A * p.Weight;
            weight += p.Weight;
        }

        for (var c = 0; c < 4; c++)
            mean[c] /= weight;

        Span<double> variance = stackalloc double[4];
        for (var i = start; i < start + length; i++)
        {
            var p = items[i];
            variance[0] += p.Weight * (p.R - mean[0]) * (p.R - mean[0]);
            variance[1] += p.Weight * (p.G - mean[1]) * (p.G - mean[1]);
            variance[2] += p.Weight * (p.B - mean[2]) * (p.B - mean[2]);
            variance[3] += p.Weight * (p.A - mean[3]) * (p.A - mean[3]);
        }

        variance[0] *= Wr;
        variance[1] *= Wg;
        variance[2] *= Wb;
        variance[3] *= Wa;

        var axis = 0;
        for (var c = 1; c < 4; c++)
        {
            if (variance[c] > variance[axis])
                axis = c;
        }

        return (start, length, variance[0] + variance[1] + variance[2] + variance[3], axis);
    }

    private static void Refine(Point[] points, Point[] centers)
    {
        var sums = new Point[centers.Length];
        for (var iteration = 0; iteration < Iterations; iteration++)
        {
            Array.Clear(sums);
            var moved = false;
            var worst = 0;
            var worstError = -1.0;
            for (var i = 0; i < points.Length; i++)
            {
                var p = points[i];
                var best = 0;
                var bestDistance = double.MaxValue;
                for (var c = 0; c < centers.Length; c++)
                {
                    var distance = Distance(p, centers[c]);
                    if (distance < bestDistance)
                    {
                        best = c;
                        bestDistance = distance;
                    }
                }

                ref var sum = ref sums[best];
                sum.R += p.R * p.Weight;
                sum.G += p.G * p.Weight;
                sum.B += p.B * p.Weight;
                sum.A += p.A * p.Weight;
                sum.Weight += p.Weight;

                if (bestDistance * p.Weight > worstError)
                {
                    worstError = bestDistance * p.Weight;
                    worst = i;
                }
            }

            for (var c = 0; c < centers.Length; c++)
            {
                var sum = sums[c];
                var next = sum.Weight > 0
                    ? new Point { R = sum.R / sum.Weight, G = sum.G / sum.Weight, B = sum.B / sum.Weight, A = sum.A / sum.Weight }
                    : points[worst];
                if (Distance(next, centers[c]) > 0.25)
                    moved = true;
                centers[c] = next;
            }

            if (!moved)
                break;
        }
    }

    private static double Distance(in Point a, in Point b) =>
        (Wr * (a.R - b.R) * (a.R - b.R)) + (Wg * (a.G - b.G) * (a.G - b.G)) +
        (Wb * (a.B - b.B) * (a.B - b.B)) + (Wa * (a.A - b.A) * (a.A - b.A));

    private static byte Nearest(byte[] table, int from, int to, uint key, bool premultiplied)
    {
        var target = ToPoint(key, premultiplied);
        var best = from;
        var bestDistance = double.MaxValue;
        for (var i = from; i < to; i++)
        {
            var p = i * 4;
            var candidate = ToPoint(Key(table[p], table[p + 1], table[p + 2], table[p + 3]), premultiplied);
            var distance = Distance(target, candidate);
            if (distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
            }
        }

        return (byte)best;
    }
}
