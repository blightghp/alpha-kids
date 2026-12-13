using System.Numerics;
using AlphaKids.ArtBake.Mesh;

namespace AlphaKids.ArtBake.Raster;

/// <summary>
/// Rotação de vista do turntable: giro em torno do eixo vertical da moeda (<c>yaw</c>) seguido de uma leve inclinação da câmera
/// (<c>pitch</c>, a câmera olha um pouco de cima). Eixos de vista: X direita, Y cima, Z para o observador.
/// </summary>
internal readonly struct ViewRotation
{
    private readonly float _cosYaw;
    private readonly float _sinYaw;
    private readonly float _cosPitch;
    private readonly float _sinPitch;

    /// <summary>Cria a rotação a partir de ângulos em graus.</summary>
    public ViewRotation(float yawDegrees, float pitchDegrees)
    {
        var yaw = yawDegrees * (MathF.PI / 180f);
        var pitch = pitchDegrees * (MathF.PI / 180f);
        _cosYaw = Clean(MathF.Cos(yaw));
        _sinYaw = Clean(MathF.Sin(yaw));
        _cosPitch = Clean(MathF.Cos(pitch));
        _sinPitch = Clean(MathF.Sin(pitch));
    }

    /// <summary>Aplica a rotação a um ponto/vetor do modelo.</summary>
    public Vector3 Apply(Vector3 p)
    {
        var x1 = (p.X * _cosYaw) + (p.Z * _sinYaw);
        var z1 = (-p.X * _sinYaw) + (p.Z * _cosYaw);
        var y2 = (p.Y * _cosPitch) - (z1 * _sinPitch);
        var z2 = (p.Y * _sinPitch) + (z1 * _cosPitch);
        return new Vector3(x1, y2, z2);
    }

    /// <summary>Rotação inversa (vista → modelo).</summary>
    public Vector3 ApplyInverse(Vector3 v)
    {
        var y1 = (v.Y * _cosPitch) + (v.Z * _sinPitch);
        var z1 = (-v.Y * _sinPitch) + (v.Z * _cosPitch);
        var x2 = (v.X * _cosYaw) - (z1 * _sinYaw);
        var z2 = (v.X * _sinYaw) + (z1 * _cosYaw);
        return new Vector3(x2, y1, z2);
    }

    private static float Clean(float value) => MathF.Abs(value) < 1e-6f ? 0f : value;
}

/// <summary>Parâmetros do turntable da moeda.</summary>
/// <param name="Size">Lado do desenho em px lógicos (1×).</param>
/// <param name="Frames">Quantidade de quadros da volta completa (360°).</param>
/// <param name="PitchDegrees">Inclinação da câmera (graus).</param>
/// <param name="Supersample">Superamostragem linear (4 = 4×4 amostras por pixel).</param>
internal readonly record struct SpinSettings(int Size, int Frames, float PitchDegrees = 12f, int Supersample = 4);

/// <summary>
/// Enquadramento <b>comum a todas as escalas</b> do turntable, calculado uma única vez em px lógicos (1×): a escala de ajuste
/// (px por unidade do mundo), o centro da caixa envolvente da união de todos os quadros e a espessura da tinta. Cada escala
/// só multiplica estes números pelo seu fator real (<c>ScaledSize / Size</c>) — a pose, o centro e o tamanho são idênticos.
/// </summary>
internal sealed class SpinLayout
{
    /// <summary>Margem livre (px lógicos) entre a tinta e a borda do desenho.</summary>
    public const float EdgeMargin = 1f;

    /// <summary>Ângulo (graus, anti-horário a partir de +X, Y para cima) do brilho sobre a borda: canto superior esquerdo.</summary>
    public const float HighlightAngleDegrees = 130f;

    /// <summary>Alcance da estrela do emblema como fração do raio do vão da moeda.</summary>
    public const float EmblemReachFraction = 0.84f;

    /// <summary>Razão vale/ponta da estrela do emblema (0,5 = bem gorducha).</summary>
    public const float EmblemInnerRatio = 0.46f;

    /// <summary>Arredondamento da estrela do emblema como fração do raio do vão.</summary>
    public const float EmblemRoundnessFraction = 0.10f;

    /// <summary>Lado do desenho em px lógicos.</summary>
    public int Size { get; }

    /// <summary>Quantidade de quadros.</summary>
    public int Frames { get; }

    /// <summary>Inclinação da câmera em graus.</summary>
    public float PitchDegrees { get; }

    /// <summary>Superamostragem linear.</summary>
    public int Supersample { get; }

    /// <summary>Px lógicos por unidade do mundo.</summary>
    public float PixelsPerUnit { get; }

    /// <summary>Espessura do contorno externo em px lógicos (regra <see cref="ToonLook.InkWidth"/>).</summary>
    public float OuterInk { get; }

    /// <summary>Espessura das linhas internas em px lógicos (60% do externo).</summary>
    public float InnerInk => OuterInk * ToonLook.InnerInkRatio;

    /// <summary>Centro da malha subtraído antes de girar (o eixo do turntable passa por ele).</summary>
    public Vector3 MeshCenter { get; }

    /// <summary>Centro (em unidades de vista) da caixa envolvente da união dos quadros.</summary>
    public Vector2 ViewCenter { get; }

    /// <summary>Âncora do brilho na face da frente, relativa ao centro da malha.</summary>
    public Vector3 HighlightAnchor { get; }

    /// <summary>Semieixos (unidades do mundo) do brilho elíptico sobre a face.</summary>
    public Vector2 HighlightRadii { get; }

    /// <summary>Inclinação (graus, no plano da face da frente) do eixo maior do brilho — acompanha a tangente da borda.</summary>
    public float HighlightTiltDegrees { get; }

    /// <summary>Verdadeiro se a malha tem o perfil de moeda (borda alta, piso rebaixado): só então há emblema.</summary>
    public bool HasFace { get; }

    /// <summary>Perfil da moeda (válido se <see cref="HasFace"/>).</summary>
    public CoinFace Face { get; }

    /// <summary>Estrela do emblema, no plano da face (válida se <see cref="HasFace"/>).</summary>
    public StarShape? Emblem { get; }

    /// <summary>Calcula o enquadramento de <paramref name="mesh"/> para as <paramref name="settings"/>.</summary>
    public SpinLayout(ToonMeshData mesh, SpinSettings settings)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (settings.Size < 8)
            throw new ArgumentOutOfRangeException(nameof(settings), "O tamanho lógico deve ser de pelo menos 8 px.");
        if (settings.Frames < 1)
            throw new ArgumentOutOfRangeException(nameof(settings), "É preciso ao menos 1 quadro.");
        if (settings.Supersample < 1 || settings.Supersample > 8)
            throw new ArgumentOutOfRangeException(nameof(settings), "A superamostragem deve estar entre 1 e 8.");

        Size = settings.Size;
        Frames = settings.Frames;
        PitchDegrees = settings.PitchDegrees;
        Supersample = settings.Supersample;

        var min = mesh.BoundsMin;
        var max = mesh.BoundsMax;
        MeshCenter = (min + max) * 0.5f;

        // Caixa envolvente da união dos quadros (em unidades de vista, centrada na malha).
        var minX = float.PositiveInfinity;
        var maxX = float.NegativeInfinity;
        var minY = float.PositiveInfinity;
        var maxY = float.NegativeInfinity;
        for (var frame = 0; frame < Frames; frame++)
        {
            var rotation = RotationOf(frame);
            foreach (var position in mesh.Positions)
            {
                var v = rotation.Apply(position - MeshCenter);
                minX = MathF.Min(minX, v.X);
                maxX = MathF.Max(maxX, v.X);
                minY = MathF.Min(minY, v.Y);
                maxY = MathF.Max(maxY, v.Y);
            }
        }

        ViewCenter = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
        var halfWidth = MathF.Max((maxX - minX) * 0.5f, 1e-4f);
        var halfHeight = MathF.Max((maxY - minY) * 0.5f, 1e-4f);

        // A tinta é proporcional ao tamanho do elemento desenhado (ToonShapes.InkWidth) e fica FORA da silhueta; a malha
        // recebe o que sobra: Size - 2·margem - 2·tinta.
        var drawn = Size - (2f * EdgeMargin);
        OuterInk = ToonLook.InkWidth(drawn);
        var room = MathF.Max(1f, drawn - (2f * OuterInk));
        PixelsPerUnit = MathF.Min(room / (2f * halfWidth), room / (2f * halfHeight));

        var size = max - min;
        if (mesh.TryMeasureFace(out var face))
        {
            // Brilho sobre a borda alta, no canto superior esquerdo, acompanhando a curva; emblema de estrela no piso.
            HasFace = true;
            Face = face;
            var halfWidth2 = size.X * 0.5f;
            var rim = 0.5f * (face.RecessRadius + halfWidth2);
            var angle = HighlightAngleDegrees * (MathF.PI / 180f);
            HighlightAnchor = new Vector3(rim * MathF.Cos(angle), rim * MathF.Sin(angle), face.HalfDepth);
            HighlightRadii = new Vector2(halfWidth2 * 0.21f, halfWidth2 * 0.07f);
            HighlightTiltDegrees = HighlightAngleDegrees - 90f;
            Emblem = new StarShape(face.RecessRadius * EmblemReachFraction, EmblemInnerRatio, face.RecessRadius * EmblemRoundnessFraction);
        }
        else
        {
            HighlightAnchor = new Vector3(-0.30f * (size.X * 0.5f), 0.42f * (size.Y * 0.5f), max.Z - MeshCenter.Z);
            HighlightRadii = new Vector2(size.X * 0.105f, size.X * 0.055f);
            HighlightTiltDegrees = 32f;
        }
    }

    /// <summary>Ângulo (graus) do quadro <paramref name="frame"/>: 360° · quadro / quantidade.</summary>
    public float AngleOf(int frame) => 360f * frame / Frames;

    /// <summary>Normaliza um ângulo para <c>[0, 360)</c> (360° vira exatamente 0° — o laço é perfeito).</summary>
    public static float NormalizeAngle(float degrees)
    {
        var a = degrees % 360f;
        if (a < 0f)
            a += 360f;
        return a >= 360f ? 0f : a;
    }

    /// <summary>Rotação de vista do quadro.</summary>
    public ViewRotation RotationOf(int frame) => RotationAt(AngleOf(frame));

    /// <summary>Rotação de vista para um ângulo qualquer de giro.</summary>
    public ViewRotation RotationAt(float yawDegrees) => new(NormalizeAngle(yawDegrees), PitchDegrees);

    /// <summary>Projeta um ponto de vista (já rotacionado) para px lógicos a partir do canto superior esquerdo do desenho.</summary>
    public Vector2 ToLogical(Vector3 viewPosition) => new(
        (Size * 0.5f) + (PixelsPerUnit * (viewPosition.X - ViewCenter.X)),
        (Size * 0.5f) - (PixelsPerUnit * (viewPosition.Y - ViewCenter.Y)));
}
