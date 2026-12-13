using System.Numerics;
using AlphaKids.Domain.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Resultado puro do cálculo de desenho de um sprite — exatamente o que vai para o <c>DrawTexturePro</c>:
/// retângulo-fonte (largura/altura <b>negativas</b> espelham), retângulo de destino (posição = onde o pivô cai, tamanho =
/// tamanho lógico × |escala|), origem (o pivô dentro do destino, já espelhado) e rotação (horária, graus).
/// </summary>
/// <param name="IsVisible">Falso quando não há nada a desenhar (sprite vazio/descarregado, escala nula ou valor não finito).</param>
/// <param name="Page">Índice da página do atlas (0 para sprites de substituição).</param>
/// <param name="Source">Retângulo-fonte na página, em px reais.</param>
/// <param name="Destination">Retângulo de destino, em px da tela virtual.</param>
/// <param name="Origin">Pivô dentro do retângulo de destino.</param>
/// <param name="RotationDegrees">Rotação em graus, sentido horário.</param>
public readonly record struct ToonSpriteDraw(
    bool IsVisible,
    int Page,
    Rectangle Source,
    Rectangle Destination,
    Vector2 Origin,
    float RotationDegrees)
{
    /// <summary>Resultado "nada a desenhar".</summary>
    public static ToonSpriteDraw None => default;

    /// <summary>
    /// Cálculo único e puro (<c>destino = tamanho lógico × |escala|</c>, <c>origem = pivô × |escala|</c>, com o pivô refletido
    /// dentro do desenho quando a escala é negativa — o espelho gira o desenho em torno do pivô, que não se move).
    /// </summary>
    public static ToonSpriteDraw Compute(
        int page,
        Rectangle source,
        Vector2 logicalSize,
        Vector2 logicalPivot,
        Vector2 pivotPosition,
        Vector2 scale,
        float rotationDegrees)
    {
        if (!float.IsFinite(pivotPosition.X) || !float.IsFinite(pivotPosition.Y)
            || !float.IsFinite(scale.X) || !float.IsFinite(scale.Y)
            || scale.X == 0f || scale.Y == 0f
            || !float.IsFinite(logicalSize.X) || !float.IsFinite(logicalSize.Y) || logicalSize.X <= 0f || logicalSize.Y <= 0f)
        {
            return None;
        }

        var mirrorX = scale.X < 0f;
        var mirrorY = scale.Y < 0f;
        var ax = MathF.Abs(scale.X);
        var ay = MathF.Abs(scale.Y);
        var pivotX = mirrorX ? logicalSize.X - logicalPivot.X : logicalPivot.X;
        var pivotY = mirrorY ? logicalSize.Y - logicalPivot.Y : logicalPivot.Y;

        var destination = new Rectangle(pivotPosition.X, pivotPosition.Y, logicalSize.X * ax, logicalSize.Y * ay);
        var origin = new Vector2(pivotX * ax, pivotY * ay);
        if (!float.IsFinite(destination.Width) || !float.IsFinite(destination.Height) || !float.IsFinite(origin.X) || !float.IsFinite(origin.Y))
            return None;

        var flipped = new Rectangle(
            source.X,
            source.Y,
            mirrorX ? -source.Width : source.Width,
            mirrorY ? -source.Height : source.Height);

        return new ToonSpriteDraw(true, page, flipped, destination, origin, float.IsFinite(rotationDegrees) ? rotationDegrees : 0f);
    }
}

/// <summary>
/// Desenho de um atlas (ou arte de substituição) pronto para desenhar: <c>readonly struct</c> de uma referência + um índice.
/// Destino = tamanho lógico × escala; origem = pivô lógico × escala (<c>DrawTexturePro</c>, bilinear, <c>Clamp</c>);
/// <b>escala X negativa espelha</b> (e Y negativa vira de cabeça para baixo) em torno do pivô.
/// </summary>
/// <remarks>
/// <para>Três estados: <b>real</b> (de um <see cref="ToonAtlas"/> vivo), <b>substituição</b> (<see cref="IsPlaceholder"/>: arte ausente,
/// desenha <see cref="ToonPlaceholder"/>) e <b>vazio</b> (<c>default</c>, ou real cujo atlas foi descarregado: não desenha nada, sem
/// exceção). Sem janela/GPU o desenho é um no-op, portanto cenas dirigidas por <c>OnUpdate</c> rodam em testes.</para>
/// <para>A decisão (<see cref="ComputeDraw(Vector2, Vector2, float)"/>) é pura e testável sem GPU; o Raylib é só a última linha.</para>
/// </remarks>
public readonly struct ToonSprite
{
    private readonly ToonAtlas? _atlas;
    private readonly int _region;
    private readonly Vector2 _placeholderSize;
    private readonly string? _label;
    private readonly bool _isPlaceholder;

    internal ToonSprite(ToonAtlas atlas, int regionIndex)
    {
        _atlas = atlas;
        _region = regionIndex;
        _placeholderSize = default;
        _label = null;
        _isPlaceholder = false;
    }

    private ToonSprite(Vector2 size, string? label)
    {
        _atlas = null;
        _region = -1;
        _placeholderSize = size;
        _label = label;
        _isPlaceholder = true;
    }

    /// <summary>Sprite de substituição de <paramref name="size"/> (tamanho lógico; inválido vira <see cref="ToonPlaceholder.DefaultSize"/>), com pivô no centro.</summary>
    /// <param name="size">Tamanho lógico desejado.</param>
    /// <param name="label">Rótulo de desenvolvimento (normalmente o ID da arte); <c>null</c> em produção.</param>
    public static ToonSprite Placeholder(Vector2 size, string? label = null) => new(ToonPlaceholder.NormalizeSize(size), label);

    /// <summary>Verdadeiro para a arte de substituição de arte ausente.</summary>
    public bool IsPlaceholder => _isPlaceholder;

    /// <summary>Verdadeiro para <c>default</c> (nenhum desenho).</summary>
    public bool IsEmpty => !_isPlaceholder && _atlas is null;

    /// <summary>Verdadeiro quando o sprite desenha algo: substituição, ou real com atlas ainda carregado.</summary>
    public bool IsAlive => _isPlaceholder || (_atlas is { IsDisposed: false });

    /// <summary>Atlas de origem (nulo em sprites de substituição e vazios).</summary>
    public ToonAtlas? Atlas => _atlas;

    /// <summary>Índice da região no atlas (-1 em sprites de substituição e vazios).</summary>
    public int RegionIndex => _atlas is null ? -1 : _region;

    /// <summary>Rótulo de desenvolvimento da arte de substituição (ou <c>null</c>).</summary>
    public string? Label => _label;

    /// <summary>Tamanho lógico (1×) do desenho; zero para sprite vazio.</summary>
    public Vector2 LogicalSize => _isPlaceholder ? _placeholderSize : _atlas?.GetLogicalSize(_region) ?? Vector2.Zero;

    /// <summary>Pivô lógico a partir do canto superior esquerdo (centro, na substituição); zero para sprite vazio.</summary>
    public Vector2 Pivot => _isPlaceholder ? _placeholderSize / 2f : _atlas?.GetPivot(_region) ?? Vector2.Zero;

    /// <summary>
    /// Cálculo puro do desenho: <paramref name="pivotPosition"/> é onde o pivô cai na tela, <paramref name="scale"/> pode ser
    /// anisotrópica (achatar/esticar) e negativa (espelhar), <paramref name="rotationDegrees"/> é horária em torno do pivô.
    /// </summary>
    public ToonSpriteDraw ComputeDraw(Vector2 pivotPosition, Vector2 scale, float rotationDegrees)
    {
        if (_isPlaceholder)
        {
            return ToonSpriteDraw.Compute(0, default, _placeholderSize, _placeholderSize / 2f, pivotPosition, scale, rotationDegrees);
        }

        if (_atlas is not { IsDisposed: false } atlas || !atlas.IsValidRegion(_region))
            return ToonSpriteDraw.None;

        var r = atlas.Region(_region);
        return ToonSpriteDraw.Compute(
            r.Page,
            new Rectangle(r.SrcX, r.SrcY, r.SrcWidth, r.SrcHeight),
            new Vector2(r.LogicalWidth, r.LogicalHeight),
            new Vector2(r.PivotX, r.PivotY),
            pivotPosition,
            scale,
            rotationDegrees);
    }

    /// <summary>Como <see cref="ComputeDraw(Vector2, Vector2, float)"/> com escala uniforme.</summary>
    public ToonSpriteDraw ComputeDraw(Vector2 pivotPosition, float scale, float rotationDegrees) =>
        ComputeDraw(pivotPosition, new Vector2(scale, scale), rotationDegrees);

    /// <summary>
    /// Como <see cref="ComputeDraw(Vector2, Vector2, float)"/> com escala uniforme e squash &amp; stretch de área constante
    /// (<see cref="CartoonMotion.SquashStretch"/>): <paramref name="stretch"/> &gt; 0 estica na vertical, &lt; 0 achata.
    /// O sinal de <paramref name="scale"/> (espelho) é preservado.
    /// </summary>
    public ToonSpriteDraw ComputeDraw(Vector2 pivotPosition, float scale, float rotationDegrees, float stretch) =>
        ComputeDraw(pivotPosition, CartoonMotion.SquashStretch(stretch) * scale, rotationDegrees);

    /// <summary>Desenha o sprite. Sem janela, com atlas descarregado ou sem textura de GPU não faz nada.</summary>
    public void Draw(Vector2 pivotPosition, Vector2 scale, float rotationDegrees, Color tint) =>
        Submit(ComputeDraw(pivotPosition, scale, rotationDegrees), pivotPosition, tint);

    /// <summary>Desenha com escala uniforme (negativa espelha em X e Y; use <see cref="Draw(Vector2, Vector2, float, Color)"/> para espelhar só um eixo).</summary>
    public void Draw(Vector2 pivotPosition, float scale, float rotationDegrees, Color tint) =>
        Draw(pivotPosition, new Vector2(scale, scale), rotationDegrees, tint);

    /// <summary>Desenha com escala uniforme e squash &amp; stretch (<see cref="CartoonMotion.SquashStretch"/>).</summary>
    public void Draw(Vector2 pivotPosition, float scale, float rotationDegrees, float stretch, Color tint) =>
        Draw(pivotPosition, CartoonMotion.SquashStretch(stretch) * scale, rotationDegrees, tint);

    // Última linha: a única que toca o Raylib.
    private void Submit(in ToonSpriteDraw draw, Vector2 pivotPosition, Color tint)
    {
        if (!draw.IsVisible)
            return;

        if (_isPlaceholder)
        {
            ToonPlaceholder.Draw(pivotPosition, new Vector2(draw.Destination.Width, draw.Destination.Height), draw.Origin, draw.RotationDegrees, _label, tint);
            return;
        }

        if (_atlas is not null && _atlas.TryGetPageTexture(draw.Page, out var texture))
            Raylib.DrawTexturePro(texture, draw.Source, draw.Destination, draw.Origin, draw.RotationDegrees, tint);
    }
}
