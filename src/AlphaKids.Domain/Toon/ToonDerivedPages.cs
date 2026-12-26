using System.Diagnostics.CodeAnalysis;
using AlphaKids.Domain.Imaging;

namespace AlphaKids.Domain.Toon;

/// <summary>Um desenho a remontar: onde está na página mestra e onde vai na página derivada (retângulos internos, sem extrusão).</summary>
/// <param name="MasterPage">Índice da página da variante mestra que contém o desenho.</param>
/// <param name="Source">Retângulo do desenho na página mestra.</param>
/// <param name="Target">Retângulo declarado do desenho na página derivada.</param>
public readonly record struct ToonDerivedRegion(int MasterPage, ToonAtlasRect Source, ToonAtlasRect Target);

/// <summary>Plano de montagem de uma página derivada.</summary>
/// <param name="Width">Largura declarada da página derivada, em px.</param>
/// <param name="Height">Altura declarada da página derivada, em px.</param>
/// <param name="Regions">Desenhos que moram nesta página, na ordem do atlas.</param>
public sealed record ToonDerivedPagePlan(int Width, int Height, IReadOnlyList<ToonDerivedRegion> Regions);

/// <summary>
/// Montagem na CPU das páginas de uma variante <b>derivada</b> (<see cref="ToonAtlasVariant.DerivedFrom"/>): cada desenho é recortado
/// da página mestra, reduzido com Lanczos-3 em alfa pré-multiplicado e recebe o mesmo <i>alpha bleed</i> e a mesma extrusão de 1 px
/// que o empacotador aplica às páginas gravadas, no retângulo declarado no atlas. A textura resultante tem exatamente o tamanho
/// (e a memória de GPU) da variante gravada que ela substitui. Função pura e determinística: a usam o jogo (na carga) e o
/// empacotador (<c>validate --deep</c>).
/// </summary>
public static class ToonDerivedPages
{
    /// <summary>Raio do <i>alpha bleed</i> Voronoi aplicado a cada desenho antes da extrusão.</summary>
    public const int BleedRadius = 4;

    /// <summary>Largura, em px, da extrusão de bordas de cada desenho.</summary>
    public const int ExtrusionPixels = 1;

    /// <summary>
    /// Monta o plano de cada página de <paramref name="derived"/>. Reverifica a variante mestra, as páginas e os retângulos (o
    /// carregador nunca confia no JSON); <c>false</c> com a razão (pt-BR) se algo não fecha.
    /// </summary>
    public static bool TryPlan(
        ToonAtlasDocument doc,
        ToonAtlasVariant derived,
        [NotNullWhen(true)] out ToonDerivedPagePlan[]? plans,
        [NotNullWhen(true)] out ToonAtlasVariant? master,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(derived);
        plans = null;
        master = null;
        error = string.Empty;

        if (derived.DerivedFrom is not { } masterScale
            || !doc.TryGetVariant(masterScale, out var found)
            || found.IsDerived
            || !(masterScale > derived.Scale))
        {
            error = $"o atlas '{doc.Context}' declara uma variante derivada sem mestra válida.";
            return false;
        }

        var pages = derived.Pages ?? [];
        var masterPages = found.Pages ?? [];
        var regions = new List<ToonDerivedRegion>[pages.Count];
        for (var p = 0; p < regions.Length; p++)
        {
            if (pages[p] is null)
            {
                error = $"o atlas '{doc.Context}' tem uma página derivada nula.";
                return false;
            }

            regions[p] = [];
        }

        foreach (var drawing in doc.Drawings ?? [])
        {
            if (drawing is null || !drawing.TryGetRect(derived.Scale, out var target) || !drawing.TryGetRect(masterScale, out var source))
            {
                error = $"o atlas '{doc.Context}' tem um desenho sem retângulo na variante derivada ou na mestra.";
                return false;
            }

            if (target.Page < 0 || target.Page >= pages.Count || !Fits(target, pages[target.Page].Width, pages[target.Page].Height, ExtrusionPixels)
                || source.Page < 0 || source.Page >= masterPages.Count || masterPages[source.Page] is not { } masterPage
                || !Fits(source, masterPage.Width, masterPage.Height, 0))
            {
                error = $"desenho '{drawing.Id}' com retângulo fora das páginas na variante derivada ou na mestra.";
                return false;
            }

            regions[target.Page].Add(new ToonDerivedRegion(source.Page, source, target));
        }

        var result = new ToonDerivedPagePlan[pages.Count];
        for (var p = 0; p < result.Length; p++)
            result[p] = new ToonDerivedPagePlan(pages[p].Width, pages[p].Height, regions[p]);

        plans = result;
        master = found;
        return true;
    }

    /// <summary>
    /// Monta a página do plano. <paramref name="masterPage"/> devolve a página mestra decodificada de um índice (chamada uma vez
    /// por página usada). Os desenhos são processados em paralelo e compostos em sequência: o resultado não depende da ordem.
    /// </summary>
    /// <exception cref="InvalidDataException">A página mestra devolvida é menor que o retângulo de origem.</exception>
    public static PngImage Compose(ToonDerivedPagePlan plan, Func<int, PngImage> masterPage)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(masterPage);

        var masters = new Dictionary<int, PngImage>();
        foreach (var region in plan.Regions)
        {
            if (!masters.TryGetValue(region.MasterPage, out var image))
                masters.Add(region.MasterPage, image = masterPage(region.MasterPage));

            if (!Fits(region.Source, image.Width, image.Height, 0))
                throw new InvalidDataException("A página mestra é menor que o retângulo de origem declarado no atlas.");
        }

        var pieces = new PngImage[plan.Regions.Count];
        Parallel.For(0, pieces.Length, i =>
        {
            var region = plan.Regions[i];
            var source = region.Source;
            var crop = ImageOps.Crop(masters[region.MasterPage], source.X, source.Y, source.Width, source.Height);
            var reduced = ImageOps.Resize(crop, region.Target.Width, region.Target.Height, ResizeFilter.Lanczos3);
            pieces[i] = ImageOps.ExtrudeEdges(ImageOps.BleedTransparent(reduced, BleedRadius), ExtrusionPixels);
        });

        var page = PngImage.CreateTransparent(plan.Width, plan.Height);
        for (var i = 0; i < pieces.Length; i++)
        {
            var target = plan.Regions[i].Target;
            ImageOps.Blit(page, pieces[i], target.X - ExtrusionPixels, target.Y - ExtrusionPixels);
        }

        return page;
    }

    private static bool Fits(ToonAtlasRect rect, int width, int height, int margin) =>
        rect.Width >= 1 && rect.Height >= 1
        && rect.X >= margin && rect.Y >= margin
        && (long)rect.X + rect.Width + margin <= width
        && (long)rect.Y + rect.Height + margin <= height;
}
