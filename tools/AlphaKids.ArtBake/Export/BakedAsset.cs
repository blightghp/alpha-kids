using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake;

/// <summary>Todos os quadros de um asset numa escala (px reais, alfa direto).</summary>
internal sealed record ScaleFrames(float Scale, IReadOnlyList<PngImage> Frames);

/// <summary>
/// Resultado em memória de um bake: os desenhos e o clipe que entram no <i>job</i> e os quadros renderizados de cada escala.
/// Nada aqui toca o disco — <see cref="AssetExporter"/> grava.
/// </summary>
/// <param name="AssetId">ID do asset (= ID do clipe).</param>
/// <param name="Drawings">Um desenho por quadro, em ordem (<c>&lt;asset&gt;_00</c>…).</param>
/// <param name="Clip">Clipe de flipbook do asset.</param>
/// <param name="Scales">Quadros por escala, em ordem crescente de escala.</param>
internal sealed record BakedAsset(
    string AssetId,
    IReadOnlyList<ToonAtlasDrawing> Drawings,
    ToonAtlasClip Clip,
    IReadOnlyList<ScaleFrames> Scales);

/// <summary>Grava um <see cref="BakedAsset"/>: PNGs por escala, folhas de contato de revisão e a mescla no <i>job</i> versionado.</summary>
internal static class AssetExporter
{
    /// <summary>Ampliação (vizinho mais próximo) da folha de contato da escala 1× — para conferir pixel a pixel.</summary>
    public const int OneXMagnification = 4;

    /// <summary>ID do desenho de um quadro: <c>&lt;asset&gt;_NN</c> (dois dígitos, no mínimo).</summary>
    /// <exception cref="ArgumentException">O ID resultante não é snake_case ASCII válido.</exception>
    public static string FrameId(string assetId, int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        var id = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{assetId}_{frame:D2}");
        if (!ToonAtlasNaming.IsValidId(assetId) || !ToonAtlasNaming.IsValidId(id))
            throw new ArgumentException($"O ID do asset '{assetId}' é inválido: use snake_case ASCII (a-z, 0-9 e '_', até {ToonAtlasLimits.MaxIdLength} caracteres contando o sufixo _NN).", nameof(assetId));

        return id;
    }

    /// <summary>
    /// Grava os PNGs (<c>&lt;exports&gt;/&lt;escala&gt;x/&lt;id&gt;@&lt;escala&gt;x.png</c>) e, se pedido, as folhas de contato em
    /// <c>&lt;exports&gt;/_review/</c>. Devolve os caminhos completos gravados, em ordem estável.
    /// </summary>
    public static IReadOnlyList<string> WriteFiles(BakedAsset asset, string exportsDirectory, bool writeReview)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentException.ThrowIfNullOrEmpty(exportsDirectory);

        var written = new List<string>();
        foreach (var scale in asset.Scales)
        {
            if (scale.Frames.Count != asset.Drawings.Count)
                throw new InvalidOperationException("A quantidade de quadros renderizados não confere com a de desenhos.");

            for (var i = 0; i < scale.Frames.Count; i++)
                written.Add(ExportFiles.WriteDrawing(exportsDirectory, asset.Drawings[i].Id, scale.Scale, scale.Frames[i]));
        }

        if (!writeReview)
            return written;

        var reviewDirectory = ExportFiles.ReviewDirectory(exportsDirectory);
        var evenRow = asset.Clip.Fps == 24;
        foreach (var scale in asset.Scales)
        {
            var name = $"{asset.AssetId}_sheet@{ToonAtlasNaming.ScaleText(scale.Scale)}x";
            var sheet = ContactSheet.Compose(scale.Frames, evenRow);
            var path = Path.GetFullPath(Path.Combine(reviewDirectory, name + ToonAtlasNaming.PageExtension));
            ExportFiles.WriteAtomic(path, PngCodec.Encode(sheet));
            written.Add(path);

            if (scale.Scale == 1f)
            {
                var zoomed = ContactSheet.Compose(scale.Frames, evenRow, OneXMagnification);
                var zoomPath = Path.GetFullPath(Path.Combine(reviewDirectory, name + "_zoom" + OneXMagnification.ToString(System.Globalization.CultureInfo.InvariantCulture) + ToonAtlasNaming.PageExtension));
                ExportFiles.WriteAtomic(zoomPath, PngCodec.Encode(zoomed));
                written.Add(zoomPath);
            }
        }

        return written;
    }
}
