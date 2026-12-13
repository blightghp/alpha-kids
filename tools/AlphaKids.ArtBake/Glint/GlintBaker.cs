using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake.Glint;

/// <summary>
/// Monta o asset do brilho procedural (<c>vfx_star_glint</c>): desenhos autorados a 24/s (pares = base "em dois", ímpares =
/// intercalações), uma passada, cadência de efeito, pivô no centro.
/// </summary>
internal static class GlintBaker
{
    /// <summary>Cadência autorada, em desenhos por segundo.</summary>
    public const int Fps = 24;

    /// <summary>Renderiza o brilho inteiro em memória (todas as escalas) e monta desenhos e clipe.</summary>
    /// <exception cref="ArgumentException">ID do asset inválido.</exception>
    public static BakedAsset Bake(string assetId, GlintSettings settings)
    {
        ArgumentException.ThrowIfNullOrEmpty(assetId);

        var frameIds = new string[settings.Frames];
        for (var i = 0; i < frameIds.Length; i++)
            frameIds[i] = AssetExporter.FrameId(assetId, i);

        var scales = new List<ScaleFrames>(ExportFiles.Scales.Count);
        foreach (var scale in ExportFiles.Scales)
        {
            var images = new List<PngImage>(settings.Frames);
            for (var frame = 0; frame < settings.Frames; frame++)
                images.Add(GlintRenderer.RenderFrame(settings, frame, scale));

            scales.Add(new ScaleFrames(scale, images));
        }

        var drawings = new List<ToonAtlasDrawing>(settings.Frames);
        foreach (var id in frameIds)
        {
            drawings.Add(new ToonAtlasDrawing
            {
                Id = id,
                Width = settings.Size,
                Height = settings.Size,
                PivotX = settings.Size / 2f,
                PivotY = settings.Size / 2f,
            });
        }

        var clip = new ToonAtlasClip
        {
            Id = assetId,
            Fps = Fps,
            Loop = ToonLoopMode.Once,
            Cadence = ToonClipCadence.Effect,
            Frames = frameIds,
        };

        return new BakedAsset(assetId, drawings, clip, scales);
    }
}
