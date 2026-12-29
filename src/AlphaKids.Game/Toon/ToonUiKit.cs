using System.Numerics;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>Variante visual dos botões circulares da prancha PR-G3 (linha "Controles touch &amp; botões de ação").</summary>
public enum ToonButtonStyle
{
    /// <summary>Aro de madeira + face creme + ícone marrom (navegação, pausa, som).</summary>
    Wood = 0,

    /// <summary>Aro dourado + face verde + ícone dourado (ação primária: confirmar, pular).</summary>
    ActionGreen = 1,

    /// <summary>Aro dourado + face azul-petróleo + ícone amarelo (ação secundária: ouvir de novo, música).</summary>
    ActionTeal = 2,
}

/// <summary>Ícones do kit (desenho procedural provisório até a chegada do atlas <c>ui_icons</c>).</summary>
public enum ToonIcon
{
    None = 0,
    ArrowLeft = 1,
    ArrowRight = 2,
    ArrowUp = 3,
    Pause = 4,
    Speaker = 5,
    Music = 6,
    Check = 7,
    Star = 8,
    Lock = 9,
    Home = 10,
    Gear = 11,
    Replay = 12,
}

/// <summary>
/// Kit de UI Toon 2D v0 — componentes fiéis à prancha PR-G3 (retratos circulares, barras de HUD, contadores, balão de fala,
/// moldura de madeira e botões touch). Mesmo padrão IMGUI de <see cref="UI.Widgets"/>: desenha e retorna o clique no mesmo quadro.
/// Invariantes: área de toque infantil ≥ 96 px, texto sempre em <see cref="Theme.Text"/> e superfícies com texto de leitura
/// sempre no creme de leitura (Zona A).
/// </summary>
public static class ToonUiKit
{
    /// <summary>Alvo mínimo de toque para ações da criança (largura / diâmetro em px virtuais).</summary>
    public const float MinChildTargetPx = 96f;

    /// <summary>Altura mínima ergonômica de toque infantil em pílulas/botões retangulares (px virtuais, TA-24).</summary>
    public const float MinChildTargetHeightPx = 64f;

    /// <summary>Raio da área de toque: o visual pode ser menor, a área nunca (hit slop).</summary>
    public static float HitRadius(float visualRadius) => MathF.Max(visualRadius, MinChildTargetPx / 2f);

    /// <summary>
    /// Expande simetricamente o retângulo sensível ao toque infantil até pelo menos <paramref name="minWidth"/>×<paramref name="minHeight"/>
    /// sem alterar o tamanho visual nem comprimir a Zona A (TA-24).
    /// </summary>
    public static Rectangle HitRect(Rectangle visual, float minWidth = MinChildTargetPx, float minHeight = MinChildTargetHeightPx)
    {
        var w = MathF.Max(visual.Width, minWidth);
        var h = MathF.Max(visual.Height, minHeight);
        return new Rectangle(
            visual.X - ((w - visual.Width) * 0.5f),
            visual.Y - ((h - visual.Height) * 0.5f),
            w,
            h);
    }

    /// <summary>
    /// Botão circular da prancha PR-G3. <paramref name="boing"/> é a mola de soltura (use <see cref="CartoonMotion.ElasticSettle"/>);
    /// <paramref name="motionAmplitude"/> vem do perfil Toon ativo (modo conforto reduz o movimento).
    /// </summary>
    public static bool RoundButton(
        Vector2 center,
        float radius,
        ToonButtonStyle style,
        ToonIcon icon,
        float time,
        bool enabled = true,
        float boing = 0f,
        float motionAmplitude = 1f,
        float maxHitRadius = 0f)
    {
        var hitRadius = HitRadius(radius);
        if (maxHitRadius > 0f)
            hitRadius = MathF.Min(hitRadius, maxHitRadius);
        var hover = enabled && Input.IsHoverCircle(center, hitRadius);
        var pressed = hover && Input.Down;
        var keyActivated = UI.KeyboardFocusNav.RegisterCircle(center, radius, enabled, out var keyFocused);
        var visualHover = hover || keyFocused;
        var amp = Math.Clamp(motionAmplitude, 0f, 1f);

        var stretch = pressed ? -0.08f : visualHover ? 0.03f * MathF.Sin(time * 6f) : 0f;
        stretch += 0.12f * boing;
        var scale = CartoonMotion.SquashStretch(stretch * amp) * (visualHover && !pressed ? 1.04f : 1f);
        var rx = radius * scale.X;
        var ry = radius * scale.Y;
        var c = center + new Vector2(0f, pressed ? radius * 0.06f : 0f);
        var ink = ToonShapes.InkWidth(radius * 2f);

        var (rim, face, iconColor, outlinedIcon) = ButtonColors(style, enabled);
        if (enabled && pressed)
            face = face.Darken(0.10f);
        else if (enabled && visualHover)
            face = face.Lighten(0.08f);

        ToonShapes.DropShadow(center + new Vector2(0f, radius * 0.95f), radius * 0.82f, radius * 0.20f);
        Raylib.DrawEllipseV(c, rx, ry, ToonPalette.Ink);
        Raylib.DrawEllipseV(c, rx - ink, ry - ink, rim.Darken(0.14f));
        Raylib.DrawEllipseV(c + new Vector2(0f, -ink * 0.6f), rx - (ink * 1.6f), ry - (ink * 1.6f), rim);
        Raylib.DrawEllipseV(c, rx * 0.78f, ry * 0.78f, ToonPalette.Ink);
        Raylib.DrawEllipseV(c, (rx * 0.78f) - (ink * 0.75f), (ry * 0.78f) - (ink * 0.75f), face);
        ToonShapes.Highlight(c + new Vector2(-rx * 0.22f, -ry * 0.36f), rx * 0.28f, ry * 0.13f, enabled ? 0.42f : 0.2f);

        DrawIcon(icon, c, radius * 0.92f, iconColor, outlinedIcon);
        return enabled && (keyActivated || Input.ClickedInCircle(center, hitRadius));
    }

    /// <summary>Botão em pílula com rótulo (4 estados + foco por teclado + hit-padding ergonômico opcional).</summary>
    public static bool LabelButton(
        Rectangle rect,
        string label,
        ToonButtonStyle style,
        float time,
        bool enabled = true,
        float fontSize = 24f,
        float motionAmplitude = 1f,
        bool ergonomicChildHit = false)
    {
        ArgumentNullException.ThrowIfNull(label);
        var hit = ergonomicChildHit ? HitRect(rect) : rect;
        var hover = enabled && Input.IsHover(hit);
        var pressed = hover && Input.Down;
        var keyActivated = UI.KeyboardFocusNav.RegisterRect(rect, enabled, out var keyFocused);
        var visualHover = hover || keyFocused;
        var amp = Math.Clamp(motionAmplitude, 0f, 1f);
        var stretch = (pressed ? -0.06f : visualHover ? 0.02f * MathF.Sin(time * 6f) : 0f) * amp;
        var scale = CartoonMotion.SquashStretch(stretch);

        var cx = rect.X + (rect.Width / 2f);
        var cy = rect.Y + (rect.Height / 2f) + (pressed ? 3f : 0f);
        var w = rect.Width * scale.X * (visualHover && !pressed ? 1.02f : 1f);
        var h = rect.Height * scale.Y;
        var face = new Rectangle(cx - (w / 2f), cy - (h / 2f), w, h);
        var ink = ToonShapes.InkWidth(h);
        var (rim, fill, _, _) = ButtonColors(style, enabled);
        if (enabled && pressed)
            fill = fill.Darken(0.10f);
        else if (enabled && visualHover)
            fill = fill.Lighten(0.08f);

        ToonShapes.DropShadow(new Vector2(cx, rect.Y + rect.Height + 2f), w * 0.46f, h * 0.16f);
        ToonShapes.InkRoundedRect(face, 1f, rim, ink);
        var inner = new Rectangle(face.X + (ink * 1.8f), face.Y + (ink * 1.6f), face.Width - (ink * 3.6f), face.Height - (ink * 3.2f));
        ToonShapes.InkRoundedRect(inner, 1f, fill, ink * 0.6f);
        ToonShapes.Highlight(new Vector2(inner.X + (inner.Width * 0.3f), inner.Y + (inner.Height * 0.28f)), inner.Width * 0.22f, inner.Height * 0.14f, enabled ? 0.3f : 0.12f);

        Text.DrawCentered(label, new Vector2(cx, cy), fontSize, enabled ? Theme.Text : Theme.TextSoft, bold: true);
        return enabled && (keyActivated || Input.ClickedIn(hit));
    }

    /// <summary>Retrato circular com aro dourado (PR-G3). <paramref name="drawCharacter"/> recebe o centro e o raio útil.</summary>
    public static void Portrait(Vector2 center, float radius, string characterKey, bool locked, Action<Vector2, float>? drawCharacter = null)
    {
        var ink = ToonShapes.InkWidth(radius * 2f);
        var inner = radius * 0.80f;

        ToonShapes.DropShadow(center + new Vector2(0f, radius * 0.97f), radius * 0.78f, radius * 0.16f);
        Raylib.DrawCircleV(center, inner, locked ? ToonPalette.LockFace : ToonPalette.PortraitBackground(characterKey));

        if (locked)
        {
            DrawIcon(ToonIcon.Lock, center, inner * 1.1f, ToonPalette.LockBody, outlined: false);
        }
        else if (drawCharacter is not null)
        {
            // Recorte retangular inscrito no aro externo (cantos a exatamente 1 raio do centro); o aro desenhado
            // depois cobre o que vazar entre o fundo e a moldura. Retratos finais virão do atlas já recortados (TA-12).
            VirtualScreen.BeginClip(new Rectangle(center.X - (radius * 0.6f), center.Y - (radius * 0.8f), radius * 1.2f, radius * 1.6f));
            drawCharacter(center, inner - ink);
            VirtualScreen.EndClip();
        }

        var rimFill = locked ? ToonPalette.LockFace.Darken(0.08f) : ToonPalette.Gold;
        Raylib.DrawRing(center, radius - ink, radius, 0f, 360f, 72, ToonPalette.Ink);
        Raylib.DrawRing(center, inner, radius - ink, 0f, 360f, 72, rimFill);
        Raylib.DrawRing(center, inner + (ink * 0.5f), radius - (ink * 1.4f), 200f, 320f, 24, locked ? ToonPalette.LockFace : ToonPalette.GoldLight);
        Raylib.DrawRing(center, inner - (ink * 0.7f), inner, 0f, 360f, 72, ToonPalette.Ink);
    }

    /// <summary>Contador em pílula com ícone sobreposto à esquerda (PR-G3: estrela / nota musical).</summary>
    public static void PillCounter(Vector2 iconCenter, float height, float width, ToonIcon icon, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var pillH = height * 0.74f;
        var pill = new Rectangle(iconCenter.X, iconCenter.Y - (pillH / 2f), width, pillH);
        ToonShapes.InkRoundedRect(pill, 1f, ToonPalette.CreamPanel);

        if (icon == ToonIcon.Star)
        {
            ToonShapes.InkStar(iconCenter, height * 0.50f, ToonPalette.Star, -8f);
        }
        else
        {
            ToonShapes.InkCircle(iconCenter, height * 0.48f, ToonPalette.GoldLight);
            Raylib.DrawCircleV(iconCenter, height * 0.32f, ToonPalette.ActionTeal);
            DrawIcon(icon, iconCenter, height * 0.5f, ToonPalette.Star, outlined: true);
        }

        var textCenter = new Vector2(pill.X + (height * 0.55f) + ((width - (height * 0.55f)) / 2f), iconCenter.Y);
        Text.DrawCentered(value, textCenter, pillH * 0.56f, Theme.Text, bold: true);
    }

    /// <summary>Bandeja de coletáveis em madeira (PR-G3, barra de HUD superior esquerda).</summary>
    public static void HudTray(Rectangle rect)
    {
        var ink = ToonShapes.InkWidth(rect.Height);
        ToonShapes.DropShadow(new Vector2(rect.X + (rect.Width / 2f), rect.Y + rect.Height + 3f), rect.Width * 0.45f, rect.Height * 0.12f);
        ToonShapes.InkRoundedRect(rect, 1f, ToonPalette.WoodRim, ink);
        var inner = new Rectangle(rect.X + (ink * 2.6f), rect.Y + (ink * 2.6f), rect.Width - (ink * 5.2f), rect.Height - (ink * 5.2f));
        ToonShapes.InkRoundedRect(inner, 1f, ToonPalette.CreamPanel, ink * 0.6f);
    }

    /// <summary>
    /// Balão de fala (PR-G3). Com texto, o interior é superfície de leitura (Zona A): creme invariante, sem pós-efeitos,
    /// com quebra à esquerda em múltiplas linhas quando o texto não couber em uma linha.
    /// </summary>
    public static void SpeechBalloon(Rectangle rect, Vector2 tailTip, string? text = null, float fontSize = 26f)
    {
        var hasText = !string.IsNullOrWhiteSpace(text);
        DrawSpeechBalloonShape(rect, tailTip, hasText ? ToonPalette.ReadBackground : ToonPalette.CreamPanel);
        if (hasText)
            ToonZoneA.DrawBalloonText(rect, text!, fontSize);
    }

    /// <summary>Geometria pura do balão de fala (PR-G3), compartilhada entre <see cref="ToonUiKit"/> e <see cref="ToonZoneA"/>.</summary>
    internal static void DrawSpeechBalloonShape(Rectangle rect, Vector2 tailTip, Color fill)
    {
        var ink = ToonShapes.InkWidth(MathF.Min(rect.Width, rect.Height) * 0.7f);

        // A base da cauda nasce dentro do corpo; o preenchimento é redesenhado por cima para apagar a junção.
        var (baseL, baseR) = BalloonTailBase(rect, tailTip, ink * 4f);
        var shrunkL = ToonShapes.ShrinkTowardIncenter(baseL, baseL, baseR, tailTip, ink);
        var shrunkR = ToonShapes.ShrinkTowardIncenter(baseR, baseL, baseR, tailTip, ink);
        var shrunkTip = ToonShapes.ShrinkTowardIncenter(tailTip, baseL, baseR, tailTip, ink);

        ToonShapes.InkTriangle(baseL, baseR, tailTip, fill, ink);
        ToonShapes.InkRoundedRect(rect, 0.55f, fill, ink);
        ToonShapes.FillTriangle(shrunkL, shrunkR, shrunkTip, fill);
    }

    // A base fica na borda voltada para a ponta: cauda para o lado nascendo embaixo virava um risco fino
    internal static (Vector2 Left, Vector2 Right) BalloonTailBase(Rectangle rect, Vector2 tip, float inset)
    {
        var bottom = rect.Y + rect.Height;
        var right = rect.X + rect.Width;
        var corner = 0.55f * MathF.Min(rect.Width, rect.Height) * 0.5f;

        if (tip.Y < bottom && (tip.X < rect.X || tip.X > right))
        {
            var half = MathF.Min(16f, rect.Height * 0.2f);
            var y = Within(tip.Y, rect.Y + corner + half, bottom - corner - half);
            var x = tip.X < rect.X ? rect.X + inset : right - inset;
            return (new Vector2(x, y - half), new Vector2(x, y + half));
        }

        if (tip.Y < rect.Y)
        {
            var half = MathF.Min(26f, rect.Width * 0.07f);
            var x = Within(tip.X, rect.X + corner + half, right - corner - half);
            return (new Vector2(x - half, rect.Y + inset), new Vector2(x + half, rect.Y + inset));
        }

        return (
            new Vector2(rect.X + (rect.Width * 0.16f), bottom - inset),
            new Vector2(rect.X + (rect.Width * 0.30f), bottom - inset));

        static float Within(float value, float min, float max) => min <= max ? Math.Clamp(value, min, max) : (min + max) * 0.5f;
    }

    /// <summary>Espessura da moldura de madeira de <see cref="WoodPanel"/>, reutilizada por <see cref="ToonZoneA"/>.</summary>
    internal static float WoodFrameWidth(Rectangle rect) =>
        Math.Clamp(MathF.Min(rect.Width, rect.Height) * 0.12f, 8f, 18f);

    /// <summary>Placa/moldura de madeira (PR-G3). <paramref name="readingSurface"/> = interior em creme de leitura (Zona A).</summary>
    public static void WoodPanel(Rectangle rect, bool readingSurface = true)
    {
        var ink = ToonShapes.InkWidth(MathF.Min(rect.Width, rect.Height) * 0.5f);
        var frame = WoodFrameWidth(rect);

        ToonShapes.DropShadow(new Vector2(rect.X + (rect.Width / 2f), rect.Y + rect.Height + 4f), rect.Width * 0.46f, MathF.Max(6f, rect.Height * 0.06f));
        ToonShapes.InkRoundedRect(rect, 0.12f, ToonPalette.WoodFrame, ink);

        // Veios da madeira no topo e na base da moldura
        var grain = ToonPalette.WoodRim.Darken(0.22f).WithAlpha(0.55f);
        Raylib.DrawLineEx(new Vector2(rect.X + (frame * 1.2f), rect.Y + (frame * 0.55f)), new Vector2(rect.X + (rect.Width * 0.45f), rect.Y + (frame * 0.5f)), 2f, grain);
        Raylib.DrawLineEx(new Vector2(rect.X + (rect.Width * 0.55f), rect.Y + rect.Height - (frame * 0.5f)), new Vector2(rect.X + rect.Width - (frame * 1.2f), rect.Y + rect.Height - (frame * 0.55f)), 2f, grain);

        var inner = new Rectangle(rect.X + frame, rect.Y + frame, rect.Width - (2f * frame), rect.Height - (2f * frame));
        ToonShapes.InkRoundedRect(inner, 0.08f, readingSurface ? ToonPalette.ReadBackground : ToonPalette.CreamPanel, ink * 0.7f);

        // Pregos nos cantos
        var nail = frame * 0.22f;
        Raylib.DrawCircleV(new Vector2(rect.X + (frame * 0.5f), rect.Y + (frame * 0.5f)), nail, ToonPalette.Ink);
        Raylib.DrawCircleV(new Vector2(rect.X + rect.Width - (frame * 0.5f), rect.Y + (frame * 0.5f)), nail, ToonPalette.Ink);
        Raylib.DrawCircleV(new Vector2(rect.X + (frame * 0.5f), rect.Y + rect.Height - (frame * 0.5f)), nail, ToonPalette.Ink);
        Raylib.DrawCircleV(new Vector2(rect.X + rect.Width - (frame * 0.5f), rect.Y + rect.Height - (frame * 0.5f)), nail, ToonPalette.Ink);
    }

    /// <summary>Desenha um ícone do kit; com <paramref name="outlined"/>, recebe contorno de tinta (ícones sobre faces coloridas).</summary>
    public static void DrawIcon(ToonIcon icon, Vector2 center, float size, Color color, bool outlined = false)
    {
        if (icon == ToonIcon.None)
            return;
        if (outlined)
            DrawIconShape(icon, center, size * 1.16f, ToonPalette.Ink);
        DrawIconShape(icon, center, size, color);
    }

    private static (Color Rim, Color Face, Color Icon, bool OutlinedIcon) ButtonColors(ToonButtonStyle style, bool enabled)
    {
        if (!enabled)
            return (ToonPalette.LockFace, ToonPalette.LockFace.Lighten(0.25f), ToonPalette.LockBody.WithAlpha(0.7f), false);

        return style switch
        {
            ToonButtonStyle.ActionGreen => (ToonPalette.ActionGoldRim, ToonPalette.ActionGreen, ToonPalette.ActionGoldArrow, true),
            ToonButtonStyle.ActionTeal => (ToonPalette.ActionGoldRim, ToonPalette.ActionTeal, ToonPalette.Star, true),
            _ => (ToonPalette.WoodRim, ToonPalette.CreamFace, ToonPalette.IconBrown, false),
        };
    }

    private static void DrawIconShape(ToonIcon icon, Vector2 c, float s, Color color)
    {
        switch (icon)
        {
            case ToonIcon.ArrowLeft:
                DrawArrow(c, new Vector2(-1f, 0f), s, color);
                break;
            case ToonIcon.ArrowRight:
                DrawArrow(c, new Vector2(1f, 0f), s, color);
                break;
            case ToonIcon.ArrowUp:
                DrawArrow(c, new Vector2(0f, -1f), s, color);
                break;
            case ToonIcon.Pause:
                Raylib.DrawRectangleRounded(new Rectangle(c.X - (s * 0.30f), c.Y - (s * 0.36f), s * 0.22f, s * 0.72f), 0.5f, 8, color);
                Raylib.DrawRectangleRounded(new Rectangle(c.X + (s * 0.08f), c.Y - (s * 0.36f), s * 0.22f, s * 0.72f), 0.5f, 8, color);
                break;
            case ToonIcon.Speaker:
                Shapes.DrawSpeakerIcon(c, s * 0.8f, color);
                break;
            case ToonIcon.Music:
                DrawMusicNote(c, s, color);
                break;
            case ToonIcon.Check:
                Shapes.DrawCheck(c, s * 0.8f, color);
                break;
            case ToonIcon.Star:
                Shapes.DrawStar(c, s * 0.46f, color);
                break;
            case ToonIcon.Lock:
                Raylib.DrawRing(c + new Vector2(0f, -s * 0.10f), s * 0.15f, s * 0.25f, 180f, 360f, 18, color);
                Raylib.DrawRectangleRounded(new Rectangle(c.X - (s * 0.30f), c.Y - (s * 0.12f), s * 0.60f, s * 0.46f), 0.25f, 8, color);
                break;
            case ToonIcon.Home:
                ToonShapes.FillTriangle(c + new Vector2(0f, -s * 0.44f), c + new Vector2(-s * 0.44f, -s * 0.02f), c + new Vector2(s * 0.44f, -s * 0.02f), color);
                Raylib.DrawRectangleRec(new Rectangle(c.X - (s * 0.30f), c.Y - (s * 0.06f), s * 0.60f, s * 0.44f), color);
                break;
            case ToonIcon.Gear:
                Shapes.DrawGearIcon(c, s * 0.8f, color);
                break;
            case ToonIcon.Replay:
                Raylib.DrawRing(c, s * 0.20f, s * 0.33f, 40f, 320f, 24, color);
                var tip = c + new Vector2(MathF.Cos(40f * MathF.PI / 180f), MathF.Sin(40f * MathF.PI / 180f)) * (s * 0.265f);
                ToonShapes.FillTriangle(tip + new Vector2(-s * 0.20f, 0f), tip + new Vector2(s * 0.14f, -s * 0.02f), tip + new Vector2(-s * 0.02f, s * 0.20f), color);
                break;
        }
    }

    private static void DrawArrow(Vector2 c, Vector2 dir, float s, Color color)
    {
        var perp = new Vector2(-dir.Y, dir.X);
        var tip = c + (dir * (s * 0.46f));
        var headBase = c + (dir * (s * 0.02f));
        var tail = c - (dir * (s * 0.40f));
        var shaftHalf = s * 0.16f;

        Raylib.DrawLineEx(tail, headBase, shaftHalf * 2f, color);
        Raylib.DrawCircleV(tail, shaftHalf, color);
        ToonShapes.FillTriangle(tip, headBase + (perp * (s * 0.40f)), headBase - (perp * (s * 0.40f)), color);
    }

    private static void DrawMusicNote(Vector2 c, float s, Color color)
    {
        var headL = c + new Vector2(-s * 0.20f, s * 0.26f);
        var headR = c + new Vector2(s * 0.24f, s * 0.16f);
        Raylib.DrawEllipseV(headL, s * 0.16f, s * 0.12f, color);
        Raylib.DrawEllipseV(headR, s * 0.16f, s * 0.12f, color);
        var topL = headL + new Vector2(s * 0.13f, -s * 0.56f);
        var topR = headR + new Vector2(s * 0.13f, -s * 0.56f);
        Raylib.DrawLineEx(headL + new Vector2(s * 0.13f, 0f), topL, s * 0.07f, color);
        Raylib.DrawLineEx(headR + new Vector2(s * 0.13f, 0f), topR, s * 0.07f, color);
        Raylib.DrawLineEx(topL, topR, s * 0.13f, color);
    }
}
