using AlphaKids.AtlasPacker;

namespace AlphaKids.ArtBake;

/// <summary>
/// Folha de contato para revisão humana: todos os quadros lado a lado sobre o creme do papel e, numa segunda faixa, sobre um fundo
/// escuro (um brilho creme some no papel; a tinta some no escuro — as duas faixas mostram o que a outra esconde). Quando o clipe é
/// autorado a 24/s, uma terceira faixa mostra só os quadros pares (a leitura a 12/s). A composição é "por cima" com alfa direto,
/// sem franjas.
/// </summary>
internal static class ContactSheet
{
    /// <summary>Creme do papel (igual ao fundo da Bíblia de Arte, <c>#F4EBD0</c>).</summary>
    public static readonly Rgba8 Paper = new(0xF4, 0xEB, 0xD0, 255);

    /// <summary>Fundo escuro de revisão (marrom-noite).</summary>
    public static readonly Rgba8 Dark = new(0x26, 0x2B, 0x3A, 255);

    /// <summary>Folga, em px da própria folha, ao redor de cada quadro.</summary>
    public const int Padding = 6;

    /// <summary>Monta a folha. <paramref name="magnify"/> amplia por vizinho mais próximo (sem suavizar) para revisar escalas pequenas.</summary>
    /// <exception cref="ArgumentException">Lista vazia ou quadros de tamanhos diferentes.</exception>
    public static PngImage Compose(IReadOnlyList<PngImage> frames, bool includeEvenRow, int magnify = 1)
    {
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentOutOfRangeException.ThrowIfLessThan(magnify, 1);
        if (frames.Count == 0)
            throw new ArgumentException("A folha de contato precisa de ao menos um quadro.", nameof(frames));

        var frameWidth = frames[0].Width;
        var frameHeight = frames[0].Height;
        foreach (var frame in frames)
        {
            if (frame.Width != frameWidth || frame.Height != frameHeight)
                throw new ArgumentException("Todos os quadros da folha de contato devem ter o mesmo tamanho.", nameof(frames));
        }

        var cellWidth = (frameWidth * magnify) + (2 * Padding);
        var cellHeight = (frameHeight * magnify) + (2 * Padding);
        var rows = includeEvenRow ? 3 : 2;
        var sheet = PngImage.CreateTransparent(cellWidth * frames.Count, cellHeight * rows);

        FillRect(sheet, 0, 0, sheet.Width, cellHeight, Paper);
        FillRect(sheet, 0, cellHeight, sheet.Width, cellHeight, Dark);
        if (includeEvenRow)
            FillRect(sheet, 0, cellHeight * 2, sheet.Width, cellHeight, Paper);

        for (var i = 0; i < frames.Count; i++)
        {
            var x = (i * cellWidth) + Padding;
            Over(sheet, frames[i], x, Padding, magnify);
            Over(sheet, frames[i], x, cellHeight + Padding, magnify);
            if (includeEvenRow && i % 2 == 0)
                Over(sheet, frames[i], ((i / 2) * cellWidth) + Padding, (cellHeight * 2) + Padding, magnify);
        }

        return sheet;
    }

    private static void FillRect(PngImage image, int x, int y, int width, int height, Rgba8 color)
    {
        for (var yy = y; yy < y + height; yy++)
        {
            for (var xx = x; xx < x + width; xx++)
                image.SetPixel(xx, yy, color);
        }
    }

    /// <summary>Compõe <paramref name="source"/> (alfa direto) por cima do fundo opaco já presente, ampliando por vizinho mais próximo.</summary>
    private static void Over(PngImage destination, PngImage source, int destinationX, int destinationY, int magnify)
    {
        for (var sy = 0; sy < source.Height; sy++)
        {
            for (var sx = 0; sx < source.Width; sx++)
            {
                var s = source.GetPixel(sx, sy);
                if (s.A == 0)
                    continue;

                for (var my = 0; my < magnify; my++)
                {
                    for (var mx = 0; mx < magnify; mx++)
                    {
                        var dx = destinationX + (sx * magnify) + mx;
                        var dy = destinationY + (sy * magnify) + my;
                        var d = destination.GetPixel(dx, dy);
                        destination.SetPixel(dx, dy, Blend(s, d));
                    }
                }
            }
        }
    }

    private static Rgba8 Blend(Rgba8 top, Rgba8 below)
    {
        var a = top.A;
        var inverse = 255 - a;
        return new Rgba8(
            (byte)(((top.R * a) + (below.R * inverse) + 127) / 255),
            (byte)(((top.G * a) + (below.G * inverse) + 127) / 255),
            (byte)(((top.B * a) + (below.B * inverse) + 127) / 255),
            255);
    }
}
