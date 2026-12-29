using System.Numerics;
using System.Text.Json;
using AlphaKids.Domain.Graphics;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Casca ilustrada das telas sobre o atlas local <c>ui_universal</c> e as margens de
/// <c>ui_universal.9slice.json</c>. Uso: criar um por cena com as regiões obrigatórias, chamar
/// <see cref="Prepare"/> em <c>Enter</c> e em <c>OnUpdate</c>, e desenhar a arte só com
/// <see cref="IsAvailable"/>; senão a cena mantém o desenho vetorial.
/// </summary>
/// <remarks>
/// Todo desenho é um no-op sem janela (a lógica de toque continua valendo, o que permite testar as telas) e não
/// aloca no regime estável. Os <c>Button</c>/<c>Toggle</c> seguem o padrão IMGUI de <see cref="UI.Widgets"/>: a área
/// de toque é o retângulo pedido e o clique volta no mesmo quadro.
/// </remarks>
public sealed class IllustratedUiKit
{
    public const string AtlasContext = "ui_universal";
    public const string SlicesFileName = "ui_universal.9slice.json";

    internal const int MaxSlicesBytes = 64 * 1024;
    private const int MaxSlices = 512;
    private const int MaxMargin = 4096;

    private static readonly Color HoverTint = new(255, 250, 234, 255);
    private static readonly Color PressedTint = new(218, 208, 196, 255);
    private static readonly Color DisabledTint = new(182, 178, 172, 195);
    private static readonly Color DisabledText = new(102, 96, 88, 220);

    private readonly ToonAtlasLibrary _atlases;
    private readonly string[] _required;
    private Dictionary<string, NineSliceMargins>? _slices;
    private ToonAtlas? _atlas;
    private bool _slicesRead;
    private bool _complete;
    private bool _loadTried;
    private bool _resident;
    private GraphicsQualityLevel _loadLevel;

    /// <param name="atlases">Biblioteca de atlas do jogo (<c>services.ToonAtlases</c>).</param>
    /// <param name="required">Regiões sem as quais a tela volta inteira ao desenho vetorial.</param>
    public IllustratedUiKit(ToonAtlasLibrary atlases, params string[] required)
    {
        ArgumentNullException.ThrowIfNull(atlases);
        ArgumentNullException.ThrowIfNull(required);
        _atlases = atlases;
        _required = required;
    }

    /// <summary>Atlas residente, margens lidas e todas as regiões obrigatórias presentes.</summary>
    public bool IsAvailable => _complete && _atlas is { IsDisposed: false };

    /// <summary>Carrega o atlas quando preciso (primeira vez, despejo ou troca de perfil) e devolve <see cref="IsAvailable"/>.</summary>
    public bool Prepare(GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!_slicesRead)
        {
            _slicesRead = true;
            _slices = TryReadSlices(_atlases.AtlasDirectory);
        }

        if (_slices is null)
            return false;

        var resident = _atlases.TryGetAtlas(AtlasContext, out var atlas);
        var evicted = _resident && !resident;
        // Uma tentativa de carga por despejo ou troca de perfil: uma falha não vira E/S a cada quadro
        if (!_loadTried || evicted || profile.Level != _loadLevel)
        {
            _loadTried = true;
            _loadLevel = profile.Level;
            resident = _atlases.Load(AtlasContext, profile.ToToonRenderProfile(), profile.WorldRenderScale).IsLoaded
                && _atlases.TryGetAtlas(AtlasContext, out atlas);
        }

        _resident = resident;
        if (!resident)
        {
            _atlas = null;
            _complete = false;
        }
        else if (!ReferenceEquals(atlas, _atlas))
        {
            _atlas = atlas;
            _complete = HasAll(atlas, _required);
        }

        return IsAvailable;
    }

    /// <summary>Tamanho lógico (1×) da região; zero quando ela não existe.</summary>
    public Vector2 Size(string id) =>
        _atlas is { IsDisposed: false } atlas && atlas.TryGetRegion(id, out var region)
            ? atlas.GetLogicalSize(region)
            : Vector2.Zero;

    /// <summary>Pivô lógico (1×) da região; zero quando ela não existe.</summary>
    public Vector2 Pivot(string id) =>
        _atlas is { IsDisposed: false } atlas && atlas.TryGetRegion(id, out var region)
            ? atlas.GetPivot(region)
            : Vector2.Zero;

    /// <summary>Margens 9-slice declaradas para a região.</summary>
    public bool TryGetMargins(string id, out NineSliceMargins margins)
    {
        margins = default;
        return _slices is not null && _slices.TryGetValue(id, out margins);
    }

    /// <summary>Região inteira esticada no retângulo (arte fixa: ícones, chaves liga/desliga, enfeites).</summary>
    public void Image(string id, Rectangle destination, Color tint)
    {
        if (!Raylib.IsWindowReady() || _atlas is not { IsDisposed: false } atlas
            || !atlas.TryGetRegion(id, out var region)
            || !atlas.TryGetPageTexture(atlas.GetPage(region), out var texture))
        {
            return;
        }

        Raylib.DrawTexturePro(texture, atlas.GetSourceRect(region), destination, Vector2.Zero, 0f, tint);
    }

    /// <summary>Região com o pivô do atlas em <paramref name="pivot"/>, com escala e rotação.</summary>
    public void Sprite(string id, Vector2 pivot, Vector2 scale, float rotationDegrees, Color tint)
    {
        if (!Raylib.IsWindowReady() || _atlas is not { IsDisposed: false } atlas || !atlas.TryGetRegion(id, out var region))
            return;

        atlas.Sprite(region).Draw(pivot, scale, rotationDegrees, tint);
    }

    /// <summary>
    /// Moldura 9-slice no retângulo. <paramref name="scale"/> aumenta os cantos por igual (botões e pílulas mais
    /// altos que a arte esticam só na largura). Sem margens declaradas, desenha a região inteira.
    /// </summary>
    public void Panel(string id, Rectangle destination, Color tint, float scale = 1f)
    {
        if (!Raylib.IsWindowReady() || _atlas is not { IsDisposed: false } atlas || !atlas.TryGetRegion(id, out var region))
            return;

        if (!TryGetMargins(id, out var margins))
        {
            Image(id, destination, tint);
            return;
        }

        var sprite = new NineSliceSprite(atlas, region, margins);
        if (scale <= 0f || MathF.Abs(scale - 1f) < 0.01f)
        {
            sprite.Draw(destination, tint);
            return;
        }

        Rlgl.PushMatrix();
        Rlgl.Translatef(destination.X, destination.Y, 0f);
        Rlgl.Scalef(scale, scale, 1f);
        sprite.Draw(new Rectangle(0f, 0f, destination.Width / scale, destination.Height / scale), tint);
        Rlgl.PopMatrix();
    }

    /// <summary>
    /// Botão ilustrado com feedback claro de 4 estados (<c>Idle / Hover / Pressed / Disabled</c>),
    /// suporte opcional a <c>hit-padding</c> ergonômico infantil e navegação por teclado (<c>Tab/Enter/Espaço</c>).
    /// </summary>
    public bool Button(
        Rectangle target,
        string artId,
        string label,
        float fontSize,
        Color textColor,
        bool shadow = false,
        bool enabled = true,
        float hitPadX = 0f,
        float hitPadY = 0f)
    {
        var padX = MathF.Max(0f, hitPadX);
        var padY = MathF.Max(0f, hitPadY);
        var hit = (padX > 0f || padY > 0f)
            ? new Rectangle(target.X - padX, target.Y - padY, target.Width + (padX * 2f), target.Height + (padY * 2f))
            : target;
        var hover = enabled && Input.IsHover(hit);
        var pressed = hover && Input.Down;
        var keyActivated = UI.KeyboardFocusNav.RegisterRect(target, enabled, out var keyFocused);
        var visualHover = hover || keyFocused;
        var face = new Rectangle(target.X, target.Y + (pressed ? 2f : visualHover ? -1.5f : 0f), target.Width, target.Height);
        var height = Size(artId).Y;
        var tint = !enabled
            ? DisabledTint
            : pressed
                ? PressedTint
                : visualHover
                    ? HoverTint
                    : Color.White;
        Panel(artId, face, tint, height > 0f ? face.Height / height : 1f);
        if (enabled && visualHover && !pressed && Raylib.IsWindowReady())
            Raylib.DrawRectangleRoundedLinesEx(face, 0.24f, 8, 2.2f, ToonPalette.GoldLight.WithAlpha(0.75f));

        var resolvedText = enabled ? textColor : DisabledText;
        if (shadow && enabled)
            Centered(label, new Rectangle(face.X, face.Y + 1.8f, face.Width, face.Height), fontSize, new Color(30, 22, 12, 170), bold: true);
        Centered(label, face, fontSize, resolvedText, bold: true);
        return enabled && (keyActivated || Input.ClickedIn(hit));
    }

    /// <summary>
    /// Botão redondo ilustrado (voltar) com os 4 estados e navegação por teclado. A área de toque tem no mínimo
    /// 32 px de raio; sem arte ou sem janela o desenho é no-op e a lógica de toque e teclado continua.
    /// </summary>
    public bool RoundButton(Vector2 center, float radius, string artId, bool enabled = true, float hitRadius = 0f)
    {
        var effectiveHit = hitRadius > 0f ? hitRadius : MathF.Max(radius, 32f);
        var hover = enabled && Input.IsHoverCircle(center, effectiveHit);
        var pressed = hover && Input.Down;
        var keyActivated = UI.KeyboardFocusNav.RegisterCircle(center, radius, enabled, out var keyFocused);
        var visualHover = hover || keyFocused;
        var tint = !enabled ? DisabledTint : pressed ? PressedTint : visualHover ? HoverTint : Color.White;
        var face = new Rectangle(center.X - radius, center.Y - radius + (pressed ? 1.5f : 0f), radius * 2f, radius * 2f);
        Image(artId, face, tint);
        if (enabled && visualHover && !pressed && Raylib.IsWindowReady())
            Raylib.DrawRing(center, radius - 1.2f, radius + 1.2f, 0f, 360f, 40, ToonPalette.GoldLight.WithAlpha(0.75f));
        return enabled && (keyActivated || Input.ClickedInCircle(center, effectiveHit));
    }

    /// <summary>Chave liga/desliga ilustrada com 4 estados e navegação por teclado.</summary>
    public bool Toggle(Rectangle target, bool value, bool enabled = true)
    {
        var hover = enabled && Input.IsHover(target);
        var pressed = hover && Input.Down;
        var keyActivated = UI.KeyboardFocusNav.RegisterRect(target, enabled, out var keyFocused);
        var visualHover = hover || keyFocused;
        var tint = !enabled ? DisabledTint : pressed ? PressedTint : visualHover ? HoverTint : Color.White;
        Image(value ? "ui_toggle_switch_active" : "ui_toggle_switch_idle", target, tint);
        if (enabled && visualHover && !pressed && Raylib.IsWindowReady())
            Raylib.DrawRectangleRoundedLinesEx(target, 0.85f, 8, 2.2f, ToonPalette.GoldLight.WithAlpha(0.85f));
        return enabled && (keyActivated || Input.ClickedIn(target));
    }

    /// <summary>
    /// Fundo de leitura (Zona A, <c>#FBF5E6</c>) por dentro de uma moldura: cantos arredondados para as cordas e
    /// cantoneiras da arte continuarem visíveis.
    /// </summary>
    public static void ReadingSurface(Rectangle frame, float insetX, float insetY, float cornerRadius)
    {
        if (!Raylib.IsWindowReady())
            return;

        var rect = new Rectangle(frame.X + insetX, frame.Y + insetY, frame.Width - (2f * insetX), frame.Height - (2f * insetY));
        var shortest = MathF.Min(rect.Width, rect.Height);
        if (shortest > 0f)
            Raylib.DrawRectangleRounded(rect, Math.Clamp(2f * cornerRadius / shortest, 0f, 1f), 8, ToonPalette.ReadBackground);
    }

    /// <summary>Texto Lexend em 1,0× na posição (canto superior esquerdo).</summary>
    public static void Label(string text, float x, float y, float size, Color color, bool bold = false)
    {
        if (Raylib.IsWindowReady())
            Text.Draw(text, x, y, size, color, bold);
    }

    /// <summary>Texto centrado no retângulo; a fonte só diminui quando a linha não cabe na largura.</summary>
    public static void Centered(string text, Rectangle rect, float size, Color color, bool bold = false)
    {
        if (!Raylib.IsWindowReady() || text.Length == 0)
            return;

        var width = Text.Measure(text, size, bold).X;
        var room = rect.Width - 12f;
        if (width > room && room > 0f)
            size *= room / width;
        Text.DrawInRect(text, rect, size, color, bold);
    }

    private static bool HasAll(ToonAtlas atlas, string[] required)
    {
        foreach (var id in required)
        {
            if (!atlas.TryGetRegion(id, out _))
                return false;
        }

        return true;
    }

    // Arquivo local e opcional: nome fixo sob a pasta do atlas, tamanho conferido antes de ler e qualquer desvio
    // do formato devolve nulo (a tela usa o desenho vetorial).
    internal static Dictionary<string, NineSliceMargins>? TryReadSlices(string directory) =>
        TryReadSlices(directory, AtlasContext);

    /// <summary>Margens de <c>&lt;context&gt;.9slice.json</c> (o contexto precisa ser um id de atlas válido).</summary>
    internal static Dictionary<string, NineSliceMargins>? TryReadSlices(string directory, string context)
    {
        if (!Domain.Toon.ToonAtlasNaming.IsValidId(context))
            return null;

        try
        {
            var path = Path.Combine(Path.GetFullPath(directory), context + ".9slice.json");
            var info = new FileInfo(path);
            if (!info.Exists || info.Length <= 0 || info.Length > MaxSlicesBytes
                || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return null;
            }

            var buffer = new byte[MaxSlicesBytes + 1];
            int total;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                total = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);

            if (total > MaxSlicesBytes)
                return null;

            var bytes = buffer.AsMemory(0, total);
            if (bytes.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
                bytes = bytes[3..];

            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("context", out var declared) || !declared.ValueEquals(context)
                || !root.TryGetProperty("slices", out var slices) || slices.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var result = new Dictionary<string, NineSliceMargins>(StringComparer.Ordinal);
            foreach (var slice in slices.EnumerateObject())
            {
                if (result.Count >= MaxSlices
                    || !TryMargin(slice.Value, "left", out var left) || !TryMargin(slice.Value, "top", out var top)
                    || !TryMargin(slice.Value, "right", out var right) || !TryMargin(slice.Value, "bottom", out var bottom))
                {
                    return null;
                }

                result[slice.Name] = new NineSliceMargins(left, top, right, bottom);
            }

            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
            or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    private static bool TryMargin(JsonElement slice, string name, out int value)
    {
        value = 0;
        return slice.ValueKind == JsonValueKind.Object
            && slice.TryGetProperty(name, out var property)
            && property.ValueKind == JsonValueKind.Number
            && property.TryGetInt32(out value)
            && value is >= 0 and <= MaxMargin;
    }
}
