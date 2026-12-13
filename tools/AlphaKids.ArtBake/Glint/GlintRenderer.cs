using AlphaKids.ArtBake.Raster;
using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake.Glint;

/// <summary>
/// Estrela de quatro pontas com lados côncavos, em forma fechada: o quadrado <c>[-R, R]²</c> menos quatro círculos centrados
/// nos cantos <c>(±C, ±C)</c> que passam pelas pontas <c>(±R, 0)</c> e <c>(0, ±R)</c>, com <c>C = concavidade · R</c>
/// (1,0 = pontas em cúspide; quanto maior, mais gordas as pontas). Só multiplicações e somas: determinística.
/// </summary>
internal static class FourPointStar
{
    /// <summary>Concavidade do brilho principal: pontas finas e afiadas, como as da prancha PR-G2.</summary>
    public const float DefaultConcavity = 1.1f;

    /// <summary>Verdadeiro se o ponto (<paramref name="x"/>, <paramref name="y"/>), relativo ao centro da estrela sem rotação, está dentro dela.</summary>
    public static bool Contains(float x, float y, float radius, float concavity)
    {
        var ax = MathF.Abs(x);
        var ay = MathF.Abs(y);
        if (ax > radius || ay > radius)
            return false;

        var c = concavity * radius;
        var rho2 = ((radius - c) * (radius - c)) + (c * c);
        var dx = ax - c;
        var dy = ay - c;
        return ((dx * dx) + (dy * dy)) >= rho2;
    }
}

/// <summary>Parâmetros do brilho procedural.</summary>
/// <param name="Size">Lado do desenho em px lógicos.</param>
/// <param name="Frames">Quantidade de desenhos (múltiplo de 4: o pico cai num quadro par).</param>
/// <param name="Supersample">Superamostragem linear.</param>
internal readonly record struct GlintSettings(int Size, int Frames, int Supersample = 4);

/// <summary>
/// Brilho (<c>vfx_star_glint</c>): estrela de 4 pontas de lados côncavos que cresce e some, com miolo creme, borda dourada, contorno
/// fino de tinta quando legível e duas cruzinhas que piscam. Desenhado em 24/s: os quadros <b>pares</b> são a base "em dois" (lidos
/// sozinhos a 12/s: nascer, crescer, pico, apagar) e os <b>ímpares</b> são intercalações. Formas analíticas, antisserrilhadas por
/// superamostragem e reduzidas em espaço pré-multiplicado.
/// </summary>
internal static class GlintRenderer
{
    /// <summary>Raio da estrela principal no pico, como fração do lado do desenho.</summary>
    public const float PeakRadiusFraction = 0.40f;

    /// <summary>Menor raio (px lógicos) de uma cruzinha que recebe tinta fina.</summary>
    public const float TwinkleInkMinRadius = 3f;

    /// <summary>Espessura (px lógicos) da tinta das cruzinhas.</summary>
    public const float TwinkleInk = 0.9f;

    /// <summary>Fração do raio ocupada pelo miolo creme.</summary>
    public const float CoreFraction = 0.52f;

    /// <summary>
    /// Tamanho relativo do último desenho: uma fagulha minúscula, nunca vazio — o empacotador recusa PNGs totalmente transparentes
    /// e o clipe "uma vez" segura o último desenho por um passo antes de terminar (aí o efeito deixa de ser desenhado).
    /// </summary>
    public const float EndSize = 0.14f;

    /// <summary>Tamanho relativo (0–1) da estrela principal no quadro <paramref name="frame"/> de <paramref name="frames"/>.</summary>
    public static float SizeAt(int frame, int frames)
    {
        var half = frames / 2;
        if (frame <= half)
        {
            var p = (float)frame / half;
            var ease = 1f - ((1f - p) * (1f - p)); // ease-out: nasce rápido e assenta no pico
            return 0.30f + (0.70f * ease);
        }

        // Do pico até o último desenho: encolhe em linha reta até a fagulha final (EndSize), que ainda tem pixels visíveis.
        var q = (float)(frame - half) / (frames - 1 - half);
        return 1f - (q * (1f - EndSize));
    }

    /// <summary>Rotação (graus) da estrela principal no quadro: um leve giro durante a vida.</summary>
    public static float RotationAt(int frame, int frames) => -8f + (22f * frame / frames);

    /// <summary>Tamanho relativo de uma cruzinha: pulso triangular centrado em <paramref name="center"/> (fração da vida).</summary>
    public static float TwinkleAt(int frame, int frames, float center, float halfWidth)
    {
        var p = (float)frame / (frames - 1);
        return MathF.Max(0f, 1f - (MathF.Abs(p - center) / halfWidth));
    }

    /// <summary>Espessura (px lógicos) da tinta fina da estrela principal: some quando a estrela fica pequena demais para ler.</summary>
    public static float InkAt(float radiusLogical) =>
        radiusLogical < 5f ? 0f : Math.Clamp(radiusLogical * 0.08f, 1f, 1.7f);

    /// <summary>Lado do desenho em pixels reais de uma escala.</summary>
    public static int PixelSize(GlintSettings settings, float scale) => ToonAtlasScalePolicy.ScaledSize(settings.Size, scale);

    /// <summary>Renderiza o quadro <paramref name="frame"/> na escala <paramref name="scale"/> (RGBA8, alfa direto).</summary>
    public static PngImage RenderFrame(GlintSettings settings, int frame, float scale)
    {
        if (settings.Size < 16)
            throw new ArgumentOutOfRangeException(nameof(settings), "O tamanho lógico deve ser de pelo menos 16 px.");
        if (settings.Frames < 4 || settings.Frames % 4 != 0)
            throw new ArgumentOutOfRangeException(nameof(settings), "A quantidade de quadros deve ser múltiplo de 4.");
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, settings.Frames);
        if (!float.IsFinite(scale) || scale <= 0f)
            throw new ArgumentOutOfRangeException(nameof(scale), "A escala deve ser um número finito maior que zero.");

        var pixels = PixelSize(settings, scale);
        var ss = settings.Supersample;
        var width = pixels * ss;
        var unit = ((float)pixels / settings.Size) * ss; // px de superamostragem por px lógico
        var image = PngImage.CreateTransparent(width, width);

        var center = settings.Size * 0.5f;
        var peak = settings.Size * PeakRadiusFraction;
        var radius = peak * SizeAt(frame, settings.Frames);
        var rotation = RotationAt(frame, settings.Frames);

        // Estrela principal: tinta fina (anel de distância exata), ouro, miolo creme.
        if (radius > 0.25f)
        {
            var outer = StarMask(width, unit, center, center, radius, FourPointStar.DefaultConcavity, rotation);
            var ink = InkAt(radius);
            if (ink > 0f)
                PaintInkRing(image, outer, width, ink * unit);

            Paint(image, outer, ToonLook.GoldBase);
            var core = StarMask(width, unit, center, center, radius * CoreFraction, FourPointStar.DefaultConcavity, rotation);
            Paint(image, core, ToonLook.Cream);
        }

        // Cruzinhas: duas estrelinhas que piscam, uma em cada diagonal, com tinta finíssima quando têm tamanho para isso.
        PaintTwinkle(image, settings, frame, unit, new TwinkleSpec(0.30f, -0.27f, 6.4f, 0.58f, 0.30f, 20f));
        PaintTwinkle(image, settings, frame, unit, new TwinkleSpec(-0.31f, 0.24f, 5.4f, 0.80f, 0.20f, -14f));

        return ImageOps.Resize(image, pixels, pixels, ResizeFilter.Box);
    }

    private readonly record struct TwinkleSpec(float OffsetX, float OffsetY, float Radius, float Center, float HalfWidth, float Rotation);

    private static void PaintTwinkle(PngImage image, GlintSettings settings, int frame, float unit, TwinkleSpec spec)
    {
        var size = TwinkleAt(frame, settings.Frames, spec.Center, spec.HalfWidth);
        var radius = spec.Radius * (settings.Size / 48f) * size;
        if (radius < 0.9f)
            return;

        var cx = settings.Size * (0.5f + spec.OffsetX);
        var cy = settings.Size * (0.5f + spec.OffsetY);
        var outer = StarMask(image.Width, unit, cx, cy, radius, 1.15f, spec.Rotation);
        if (radius >= TwinkleInkMinRadius)
            PaintInkRing(image, outer, image.Width, TwinkleInk * unit);

        Paint(image, outer, ToonLook.GoldBase);
        var core = StarMask(image.Width, unit, cx, cy, radius * 0.5f, 1.15f, spec.Rotation);
        Paint(image, core, ToonLook.Cream);
    }

    /// <summary>Máscara (por amostra) de uma estrela centrada em (<paramref name="cx"/>, <paramref name="cy"/>) px lógicos.</summary>
    private static bool[] StarMask(int width, float unit, float cx, float cy, float radius, float concavity, float rotationDegrees)
    {
        var mask = new bool[width * width];
        var phi = rotationDegrees * (MathF.PI / 180f);
        var cos = MathF.Cos(phi);
        var sin = MathF.Sin(phi);
        var reach = radius * 1.5f; // meia-diagonal do quadrado envolvente
        var minX = Math.Max(0, (int)MathF.Floor((cx - reach) * unit));
        var maxX = Math.Min(width - 1, (int)MathF.Ceiling((cx + reach) * unit));
        var minY = Math.Max(0, (int)MathF.Floor((cy - reach) * unit));
        var maxY = Math.Min(width - 1, (int)MathF.Ceiling((cy + reach) * unit));
        for (var y = minY; y <= maxY; y++)
        {
            var ly = ((y + 0.5f) / unit) - cy;
            for (var x = minX; x <= maxX; x++)
            {
                var lx = ((x + 0.5f) / unit) - cx;
                var rx = (lx * cos) + (ly * sin);
                var ry = (-lx * sin) + (ly * cos);
                if (FourPointStar.Contains(rx, ry, radius, concavity))
                    mask[(y * width) + x] = true;
            }
        }

        return mask;
    }

    private static void Paint(PngImage image, bool[] mask, Rgba8 color)
    {
        var pixels = image.Pixels;
        for (var i = 0; i < mask.Length; i++)
        {
            if (!mask[i])
                continue;

            var o = i * PngImage.BytesPerPixel;
            pixels[o] = color.R;
            pixels[o + 1] = color.G;
            pixels[o + 2] = color.B;
            pixels[o + 3] = 255;
        }
    }

    private static void PaintInkRing(PngImage image, bool[] outer, int width, float radiusSamples)
    {
        var distance = DistanceField.SquaredDistanceToSet(outer, width, width);
        var limit = radiusSamples * radiusSamples;
        var ink = ToonLook.Ink;
        var pixels = image.Pixels;
        for (var i = 0; i < outer.Length; i++)
        {
            if (outer[i] || distance[i] > limit)
                continue;

            var o = i * PngImage.BytesPerPixel;
            pixels[o] = ink.R;
            pixels[o + 1] = ink.G;
            pixels[o + 2] = ink.B;
            pixels[o + 3] = 255;
        }
    }
}
