using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Margens lógicas (em pixels virtuais @1×) para renderização escalável em <b>9-Slice (<c>NPatch</c>)</b>
/// preservando 100% da proporção 1:1 dos cantos ilustrados de madeira, corda e pergaminho (ISO Fase 0 / REQ-VIS-002).
/// </summary>
public readonly record struct NineSliceMargins(int Left, int Top, int Right, int Bottom)
{
    public bool IsValidFor(Vector2 logicalSize) =>
        Left >= 0 && Top >= 0 && Right >= 0 && Bottom >= 0
        && (Left + Right) < logicalSize.X
        && (Top + Bottom) < logicalSize.Y;

    public static NineSliceMargins ParseSidecarJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var dto = JsonSerializer.Deserialize<SidecarDto>(json, JsonOpts)
                  ?? throw new InvalidDataException("Metadado 9-slice JSON inválido.");
        if (dto.Left < 0 || dto.Top < 0 || dto.Right < 0 || dto.Bottom < 0)
            throw new InvalidDataException("Margens 9-slice não podem ser negativas.");
        return new NineSliceMargins(dto.Left, dto.Top, dto.Right, dto.Bottom);
    }

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private sealed class SidecarDto
    {
        [JsonPropertyName("left")] public int Left { get; set; }
        [JsonPropertyName("top")] public int Top { get; set; }
        [JsonPropertyName("right")] public int Right { get; set; }
        [JsonPropertyName("bottom")] public int Bottom { get; set; }
    }
}

/// <summary>
/// Resultado puro e testável sem GPU do cálculo de <see cref="NineSliceSprite"/>:
/// escala automaticamente as bordas <see cref="NPatchInfo"/> pela variante do atlas (<c>0.5× / 1.0× / 2.0×</c>)
/// e garante que o retângulo de destino nunca comprima os 4 cantos abaixo da sua medida mínima 1:1.
/// </summary>
public readonly record struct NineSliceDrawPlan(
    bool IsVisible,
    int Page,
    NPatchInfo Patch,
    Rectangle ClampedDestination);

/// <summary>
/// Componente de UI Ilustrada em <b>9-Slice (<c>DrawTextureNPatch</c>)</b> sobre <see cref="ToonAtlas"/>
/// com suporte a <i>Premultiplied Alpha</i> (ISO Fase 0 / WBS 0.3 — REQ-ARC-001, REQ-VIS-002, REQ-VIS-004).
/// </summary>
public readonly struct NineSliceSprite
{
    private readonly ToonAtlas? _atlas;
    private readonly int _regionIndex;
    private readonly NineSliceMargins _margins;

    public NineSliceSprite(ToonAtlas atlas, int regionIndex, NineSliceMargins margins)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        _atlas = atlas;
        _regionIndex = regionIndex;
        _margins = margins;
    }

    public bool IsValid =>
        _atlas is { IsDisposed: false }
        && _regionIndex >= 0
        && _regionIndex < _atlas.RegionCount
        && _margins.IsValidFor(_atlas.GetLogicalSize(_regionIndex));

    public NineSliceMargins Margins => _margins;

    /// <summary>Calcula o <see cref="NPatchInfo"/> escalado para os texels reais da página do atlas (0 B alocados).</summary>
    public NineSliceDrawPlan ComputePlan(Rectangle destination)
    {
        if (!IsValid || _atlas is null
            || !float.IsFinite(destination.X) || !float.IsFinite(destination.Y)
            || !float.IsFinite(destination.Width) || !float.IsFinite(destination.Height)
            || destination.Width <= 0f || destination.Height <= 0f)
        {
            return default;
        }

        var src = _atlas.GetSourceRect(_regionIndex);
        var scale = MathF.Max(0.25f, _atlas.Scale);
        var pxLeft = Math.Max(0, (int)MathF.Round(_margins.Left * scale));
        var pxTop = Math.Max(0, (int)MathF.Round(_margins.Top * scale));
        var pxRight = Math.Max(0, (int)MathF.Round(_margins.Right * scale));
        var pxBottom = Math.Max(0, (int)MathF.Round(_margins.Bottom * scale));

        // Protege o centro contra inversão caso a variante 0.5x arredonde para cima
        if (pxLeft + pxRight >= (int)src.Width)
            pxRight = Math.Max(0, (int)src.Width - pxLeft - 1);
        if (pxTop + pxBottom >= (int)src.Height)
            pxBottom = Math.Max(0, (int)src.Height - pxTop - 1);

        var patch = new NPatchInfo
        {
            Source = src,
            Left = pxLeft,
            Top = pxTop,
            Right = pxRight,
            Bottom = pxBottom,
            Layout = NPatchLayout.NinePatch,
        };

        // Preserva razão de aspecto 1:1 dos 4 cantos mesmo em painéis estreitos (REQ-VIS-002)
        var minW = _margins.Left + _margins.Right + 2f;
        var minH = _margins.Top + _margins.Bottom + 2f;
        var clampedDest = new Rectangle(
            destination.X,
            destination.Y,
            MathF.Max(destination.Width, minW),
            MathF.Max(destination.Height, minH));

        return new NineSliceDrawPlan(true, _atlas.GetPage(_regionIndex), patch, clampedDest);
    }

    /// <summary>
    /// Renderiza o painel/botão ilustrado em 9-slice via GPU preservando EXATAMENTE as dimensões lógicas 1:1 dos 4 cantos
    /// em todas as variantes de atlas (<c>0.5× / 1.0× / 1.5× / 2.0× / 3.0×</c>), sem engordar bordas em perfis High/Ultra
    /// (ao contrário de <c>Raylib.DrawTextureNPatch</c>, que acopla espessura de destino aos texels da fonte).
    /// Zero alocações na heap; no-op seguro em modo headless.
    /// </summary>
    public void Draw(Rectangle destination, Color tint, bool premultipliedAlpha = false)
    {
        if (!Raylib.IsWindowReady() || _atlas is null)
            return;

        var plan = ComputePlan(destination);
        if (!plan.IsVisible || !_atlas.TryGetPageTexture(plan.Page, out var texture))
            return;

        var src = plan.Patch.Source;
        var dst = plan.ClampedDestination;

        // Cortes em texels reais na fonte (escalados pela variante do atlas)
        float sL = plan.Patch.Left;
        float sR = plan.Patch.Right;
        float sT = plan.Patch.Top;
        float sB = plan.Patch.Bottom;
        var sMidW = MathF.Max(0f, src.Width - sL - sR);
        var sMidH = MathF.Max(0f, src.Height - sT - sB);

        // Cortes em pixels virtuais lógicos no destino (sempre 1:1 independente de 0.5x/1x/1.5x/2x!)
        float dL = _margins.Left;
        float dR = _margins.Right;
        float dT = _margins.Top;
        float dB = _margins.Bottom;
        var dMidW = MathF.Max(0f, dst.Width - dL - dR);
        var dMidH = MathF.Max(0f, dst.Height - dT - dB);

        if (premultipliedAlpha)
            Raylib.BeginBlendMode(BlendMode.AlphaPremultiply);

        var sx0 = src.X;
        var sx1 = sx0 + sL;
        var sx2 = sx1 + sMidW;
        var sy0 = src.Y;
        var sy1 = sy0 + sT;
        var sy2 = sy1 + sMidH;

        var dx0 = dst.X;
        var dx1 = dx0 + dL;
        var dx2 = dx1 + dMidW;
        var dy0 = dst.Y;
        var dy1 = dy0 + dT;
        var dy2 = dy1 + dMidH;

        // Linha superior (TL, Top, TR)
        DrawSubPatch(texture, sx0, sy0, sL, sT, dx0, dy0, dL, dT, tint);
        DrawSubPatch(texture, sx1, sy0, sMidW, sT, dx1, dy0, dMidW, dT, tint);
        DrawSubPatch(texture, sx2, sy0, sR, sT, dx2, dy0, dR, dT, tint);

        // Linha central (Left, Center, Right)
        DrawSubPatch(texture, sx0, sy1, sL, sMidH, dx0, dy1, dL, dMidH, tint);
        DrawSubPatch(texture, sx1, sy1, sMidW, sMidH, dx1, dy1, dMidW, dMidH, tint);
        DrawSubPatch(texture, sx2, sy1, sR, sMidH, dx2, dy1, dR, dMidH, tint);

        // Linha inferior (BL, Bottom, BR)
        DrawSubPatch(texture, sx0, sy2, sL, sB, dx0, dy2, dL, dB, tint);
        DrawSubPatch(texture, sx1, sy2, sMidW, sB, dx1, dy2, dMidW, dB, tint);
        DrawSubPatch(texture, sx2, sy2, sR, sB, dx2, dy2, dR, dB, tint);

        if (premultipliedAlpha)
            Raylib.EndBlendMode();
    }

    private static void DrawSubPatch(
        Texture2D texture,
        float sx,
        float sy,
        float sw,
        float sh,
        float dx,
        float dy,
        float dw,
        float dh,
        Color tint)
    {
        if (sw <= 0.01f || sh <= 0.01f || dw <= 0.01f || dh <= 0.01f)
            return;

        Raylib.DrawTexturePro(
            texture,
            new Rectangle(sx, sy, sw, sh),
            new Rectangle(dx, dy, dw, dh),
            Vector2.Zero,
            0f,
            tint);
    }
}
