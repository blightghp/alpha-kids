using System.Numerics;
using AlphaKids.ArtBake.Mesh;
using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake.Raster;

/// <summary>
/// Monta o asset do turntable da moeda (<c>prop_star_coin</c>): renderiza cada quadro em todas as escalas e descreve os desenhos
/// (tamanho lógico, pivô no centro e o socket <c>glint</c> projetado) e o clipe (12/s, em laço, cadência de efeito).
/// </summary>
internal static class SpinBaker
{
    /// <summary>Cadência do turntable em desenhos por segundo.</summary>
    public const int Fps = 12;

    /// <summary>Nome do socket que marca o brilho projetado na face da moeda.</summary>
    public const string GlintSocketName = "glint";

    /// <summary>Raio do relevo central a achatar, como fração da meia-largura da moeda (a barrinha do miolo some sob o emblema).</summary>
    public const float CenterReliefFraction = 0.34f;

    /// <summary>
    /// Prepara a malha para o baker: achata o relevo do miolo para o emblema de estrela ficar liso (ver
    /// <see cref="ToonMeshData.FlattenCenterRelief"/>).
    /// </summary>
    public static ToonMeshData Prepare(ToonMeshData mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        return mesh.FlattenCenterRelief(CenterReliefFraction * ((mesh.BoundsMax.X - mesh.BoundsMin.X) * 0.5f));
    }

    /// <summary>Renderiza o turntable inteiro em memória (todas as escalas) e monta desenhos e clipe.</summary>
    /// <exception cref="ArgumentException">ID do asset inválido.</exception>
    public static BakedAsset Bake(ToonMeshData mesh, string assetId, SpinSettings settings)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentException.ThrowIfNullOrEmpty(assetId);

        var frameIds = new string[settings.Frames];
        for (var i = 0; i < frameIds.Length; i++)
            frameIds[i] = AssetExporter.FrameId(assetId, i);

        mesh = Prepare(mesh);
        var layout = new SpinLayout(mesh, settings);
        var scales = new List<ScaleFrames>(ExportFiles.Scales.Count);
        var glints = new Vector2[settings.Frames];
        foreach (var scale in ExportFiles.Scales)
        {
            var images = new List<PngImage>(settings.Frames);
            for (var frame = 0; frame < settings.Frames; frame++)
            {
                var rendered = SpinRenderer.RenderFrame(mesh, layout, frame, scale);
                images.Add(rendered.Image);
                if (scale == 1f)
                    glints[frame] = rendered.GlintLogical;
            }

            scales.Add(new ScaleFrames(scale, images));
        }

        var drawings = new List<ToonAtlasDrawing>(settings.Frames);
        for (var frame = 0; frame < settings.Frames; frame++)
        {
            var glint = glints[frame];
            drawings.Add(new ToonAtlasDrawing
            {
                Id = frameIds[frame],
                Width = settings.Size,
                Height = settings.Size,
                PivotX = settings.Size / 2f,
                PivotY = settings.Size / 2f,
                Sockets = [new ToonAtlasSocket { Name = GlintSocketName, X = glint.X, Y = glint.Y, Rotation = 0f }],
            });
        }

        var clip = new ToonAtlasClip
        {
            Id = assetId,
            Fps = Fps,
            Loop = ToonLoopMode.Loop,
            Cadence = ToonClipCadence.Effect,
            Frames = frameIds,
        };

        return new BakedAsset(assetId, drawings, clip, scales);
    }
}
