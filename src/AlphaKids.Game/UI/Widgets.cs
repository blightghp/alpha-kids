using System.Numerics;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.UI;

/// <summary>
/// Immediate-mode, child-friendly UI widgets. Designed for dyslexia accessibility:
/// large targets, clear contrast, tactile hover/press bounce, never cluttered.
/// </summary>
public static class Widgets
{
    /// <summary>Draws a 3D tactile rounded button with physical bottom-lip press depth and returns true when clicked.</summary>
    public static bool Button(
        Rectangle rect,
        string label,
        Color color,
        Color? textColor = null,
        float fontSize = 28f,
        bool enabled = true,
        bool bold = true)
    {
        var hover = enabled && Input.IsHover(rect);
        var pressed = hover && Input.Down;
        var keyActivated = KeyboardFocusNav.RegisterRect(rect, enabled, out var keyFocused);

        // Sem janela (testes) só a lógica de toque e teclado roda
        if (Raylib.IsWindowReady())
            DrawButtonFace(rect, label, color, textColor, fontSize, enabled, bold, hover, pressed, keyFocused);

        return enabled && (keyActivated || Input.ClickedIn(rect));
    }

    private static void DrawButtonFace(
        Rectangle rect,
        string label,
        Color color,
        Color? textColor,
        float fontSize,
        bool enabled,
        bool bold,
        bool hover,
        bool pressed,
        bool keyFocused)
    {
        var visualHover = hover || keyFocused;
        var lipHeight = Math.Clamp(rect.Height * 0.11f, 4f, 8f);
        var sink = pressed ? lipHeight * 0.72f : visualHover ? -2f : 0f;

        var faceRect = new Rectangle(
            rect.X - (visualHover && !pressed ? 2f : 0f),
            rect.Y + sink,
            rect.Width + (visualHover && !pressed ? 4f : 0f),
            rect.Height);

        var fill = !enabled ? Theme.Gray : visualHover ? color.Lighten(0.08f) : color;
        var lipColor = !enabled ? Theme.Gray.Darken(0.22f) : fill.Darken(0.28f);
        var border = fill.Darken(0.18f);
        var roundness = rect.Height <= 42f ? 0.42f : 0.30f;

        var radiusPx = Math.Clamp(roundness * 0.5f * MathF.Min(faceRect.Width, faceRect.Height), 8f, 30f);
        var usedSdf = false;
        if (ShaderLibrary.Active is { IsSdfCardReady: true } shaders)
        {
            // 3D bottom lip + soft ambient shadow rendered with crisp analytical fwidth AA
            var lipRect = new Rectangle(faceRect.X, rect.Y + lipHeight, faceRect.Width, faceRect.Height);
            shaders.TryDrawSdfCard(
                lipRect,
                lipColor,
                lipColor.Darken(0.12f),
                radiusPx,
                1.5f,
                shadow: true,
                tilt: Vector2.Zero,
                foilStrength: 0f,
                foilColor: Color.White,
                paperStrength: 0.15f,
                glossStrength: 0f,
                innerAccent: 0f,
                shadowOffsetY: 4.5f,
                shadowBlur: 9f,
                shadowAlpha: 0.22f);

            var hoverTilt = hover && !pressed
                ? new Vector2(
                    Math.Clamp((Input.Mouse.X - (faceRect.X + (faceRect.Width * 0.5f))) / MathF.Max(1f, faceRect.Width * 0.5f), -1f, 1f) * 0.55f,
                    -0.25f)
                : Vector2.Zero;

            usedSdf = shaders.TryDrawSdfCard(
                faceRect,
                fill,
                border,
                radiusPx,
                2.2f,
                shadow: false,
                tilt: hoverTilt,
                foilStrength: enabled && hover ? 0.34f : 0f,
                foilColor: Color.White,
                paperStrength: 0.18f,
                glossStrength: enabled ? 1.15f : 0.2f,
                innerAccent: 0f);
        }

        if (!usedSdf)
        {
            // Soft ambient drop shadow
            Raylib.DrawRectangleRounded(
                new Rectangle(faceRect.X, rect.Y + lipHeight + 4f, faceRect.Width, faceRect.Height),
                roundness, 14, Theme.Shadow);

            // Solid 3D bottom lip (tactile physical press depth)
            Raylib.DrawRectangleRounded(
                new Rectangle(faceRect.X, rect.Y + lipHeight, faceRect.Width, faceRect.Height),
                roundness, 14, lipColor);

            // Main vibrant button face
            Raylib.DrawRectangleRounded(faceRect, roundness, 14, fill);
            Raylib.DrawRectangleRoundedLinesEx(faceRect, roundness, 14, 2.2f, border);
        }

        // Glossy top capsule highlight
        if (enabled)
        {
            Raylib.DrawRectangleRounded(
                new Rectangle(faceRect.X + 12, faceRect.Y + 4, MathF.Max(0, faceRect.Width - 24), MathF.Min(11, faceRect.Height * 0.22f)),
                0.6f, 8, Color.White.WithAlpha(0.24f));
        }

        var tc = textColor ?? (IsLight(fill) ? Theme.Text : Color.White);
        Text.DrawInRect(label, faceRect, fontSize, enabled ? tc : Theme.TextSoft, bold);
    }

    /// <summary>Draws a 3D tactile circular button (speaker, back, settings, etc.). Returns true when clicked.</summary>
    public static bool CircleButton(
        Vector2 center,
        float radius,
        Color color,
        Action<Vector2, float> drawIcon,
        bool enabled = true,
        bool pulsing = false,
        float time = 0f,
        float hitRadius = 0f)
    {
        var effectiveHit = hitRadius > 0f ? hitRadius : radius;
        var keyActivated = KeyboardFocusNav.RegisterCircle(center, radius, enabled, out var keyFocused);
        var (faceCenter, iconSize) = CircleButtonFace(center, radius, effectiveHit, color, enabled, pulsing, time, keyFocused);
        if (Raylib.IsWindowReady())
            drawIcon(faceCenter, iconSize);
        return enabled && (keyActivated || Input.ClickedInCircle(center, effectiveHit));
    }

    private static (Vector2 FaceCenter, float IconSize) CircleButtonFace(
        Vector2 center, float radius, float hitRadius, Color color, bool enabled, bool pulsing, float time, bool keyFocused)
    {
        var hover = enabled && Input.IsHoverCircle(center, hitRadius);
        var pressed = hover && Input.Down;
        var visualHover = hover || keyFocused;
        var r = radius * (visualHover && !pressed ? 1.07f : 1f);
        if (pulsing) r *= 1f + (0.05f * MathF.Sin(time * 5f));

        var lip = MathF.Max(3.5f, radius * 0.16f);
        var faceCenter = center + new Vector2(0, pressed ? lip * 0.65f : 0f);
        if (!Raylib.IsWindowReady())
            return (faceCenter, r * 1.15f);

        var fill = !enabled ? Theme.Gray : visualHover ? color.Lighten(0.10f) : color;
        var lipCol = fill.Darken(0.28f);

        Raylib.DrawCircleV(center + new Vector2(0, lip + 3f), r, Theme.Shadow);
        Raylib.DrawCircleV(center + new Vector2(0, lip), r, lipCol);
        Raylib.DrawCircleV(faceCenter, r, fill);
        Raylib.DrawCircleLinesV(faceCenter, r, fill.Darken(0.20f));

        // Subtle specular highlight arc on upper half
        if (enabled)
            Raylib.DrawEllipseV(faceCenter + new Vector2(-r * 0.18f, -r * 0.44f), r * 0.40f, r * 0.18f, Color.White.WithAlpha(0.24f));

        return (faceCenter, r * 1.15f);
    }

    /// <summary>The mandatory replay-audio button on every voiced screen (ACCESSIBILITY #1).</summary>
    public static bool SpeakerButton(
        Vector2 center,
        float radius,
        bool speaking,
        float time,
        Color? color = null,
        bool muted = false,
        float hitRadius = 0f,
        bool enabled = true)
    {
        var c = !enabled || muted ? Theme.Gray : (color ?? Theme.Primary);
        var sounding = enabled && speaking && !muted;
        var effectiveHit = hitRadius > 0f ? hitRadius : radius;
        var keyActivated = KeyboardFocusNav.RegisterCircle(center, radius, enabled, out var keyFocused);
        // O ícone depende do estado: desenhado aqui para não criar uma lambda a cada quadro
        var (faceCenter, iconSize) = CircleButtonFace(center, radius, effectiveHit, c, enabled, pulsing: sounding, time, keyFocused);
        Shapes.DrawSpeakerIcon(faceCenter, iconSize, enabled ? Color.White : Theme.TextSoft, sounding, time, muted);
        return enabled && (keyActivated || Input.ClickedInCircle(center, effectiveHit));
    }

    /// <summary>Standard top-left back button.</summary>
    public static bool BackButton(Vector2? center = null)
    {
        var pos = center ?? new Vector2(56, 54);
        return CircleButton(pos, 34, Theme.Panel, (p, sz) => Shapes.DrawBackArrow(p, sz, Theme.Text));
    }

    /// <summary>Tactile button with crisp left-aligned settings gear icon + label (adult settings entry).</summary>
    public static bool GearPillButton(Rectangle rect, string label, Color color, Color? textColor = null, float fontSize = 17f, bool enabled = true)
    {
        var clicked = Button(rect, "", color, textColor, fontSize, enabled);
        var tc = textColor ?? Color.White;
        var iconCenter = new Vector2(rect.X + 24f, rect.Y + (rect.Height * 0.5f));
        Shapes.DrawGearIcon(iconCenter, MathF.Min(24f, rect.Height * 0.52f), enabled ? tc : Theme.TextSoft);
        var textRect = new Rectangle(rect.X + 36f, rect.Y, MathF.Max(10f, rect.Width - 42f), rect.Height);
        Text.DrawInRect(label, textRect, fontSize, enabled ? tc : Theme.TextSoft, bold: true);
        return clicked;
    }

    /// <summary>Draws a friendly horizontal progress bar with optional star/fraction text.</summary>
    public static void ProgressBar(Rectangle rect, float progress, Color fill, string? label = null)
    {
        progress = Math.Clamp(progress, 0f, 1f);
        Raylib.DrawRectangleRounded(rect, 0.5f, 12, Theme.Panel);
        Raylib.DrawRectangleRoundedLinesEx(rect, 0.5f, 12, 2.5f, Theme.Gray.Darken(0.1f));

        if (progress > 0.01f)
        {
            var innerW = MathF.Max(rect.Height * 0.8f, (rect.Width - 6) * progress);
            innerW = MathF.Min(innerW, rect.Width - 6);
            var bar = new Rectangle(rect.X + 3, rect.Y + 3, innerW, rect.Height - 6);
            Raylib.DrawRectangleRounded(bar, 0.5f, 12, fill);
            Raylib.DrawRectangleRounded(
                new Rectangle(bar.X + 6, bar.Y + 3, MathF.Max(0, bar.Width - 12), bar.Height * 0.3f),
                0.5f, 8, Color.White.WithAlpha(0.25f));
        }

        if (!string.IsNullOrEmpty(label))
            Text.DrawInRect(label, rect, MathF.Min(22f, rect.Height * 0.65f), Theme.Text, bold: true);
    }

    /// <summary>Draws an on/off toggle switch with 4 visual states and returns true when toggled.</summary>
    public static bool Toggle(Rectangle rect, bool value, bool enabled = true)
    {
        var hover = enabled && Input.IsHover(rect);
        var pressed = hover && Input.Down;
        var keyActivated = KeyboardFocusNav.RegisterRect(rect, enabled, out var keyFocused);
        if (Raylib.IsWindowReady())
        {
            var baseFill = !enabled ? Theme.Gray.Lighten(0.15f) : value ? Theme.Green : Theme.Gray;
            var fill = !enabled ? baseFill : pressed ? baseFill.Darken(0.12f) : (hover || keyFocused) ? baseFill.Lighten(0.08f) : baseFill;
            Raylib.DrawRectangleRounded(rect, 0.9f, 12, fill);
            Raylib.DrawRectangleRoundedLinesEx(rect, 0.9f, 12, (hover || keyFocused) ? 2.8f : 2f, fill.Darken(0.24f));
            var r = (rect.Height * 0.5f) - 4f;
            var knobX = value ? rect.X + rect.Width - r - 5f : rect.X + r + 5f;
            Raylib.DrawCircleV(new Vector2(knobX, rect.Y + (rect.Height * 0.5f)), r, enabled ? Color.White : Theme.Panel);
        }

        return enabled && (keyActivated || Input.ClickedIn(rect));
    }

    /// <summary>Draws a horizontal slider (0..1) and returns the updated value.</summary>
    public static float Slider(Rectangle rect, float value, Color color)
    {
        value = Math.Clamp(value, 0f, 1f);
        var cy = rect.Y + (rect.Height / 2f);
        var track = new Rectangle(rect.X, cy - 6f, rect.Width, 12f);
        Raylib.DrawRectangleRounded(track, 0.5f, 8, Theme.Gray.Lighten(0.3f));
        if (value > 0.01f)
            Raylib.DrawRectangleRounded(new Rectangle(track.X, track.Y, track.Width * value, track.Height), 0.5f, 8, color);

        var knobX = rect.X + (rect.Width * value);
        var knobCenter = new Vector2(knobX, cy);
        var hit = new Rectangle(rect.X - 16, rect.Y - 8, rect.Width + 32, rect.Height + 16);
        if (Input.Down && Input.IsHover(hit))
            value = Math.Clamp((Input.Mouse.X - rect.X) / rect.Width, 0f, 1f);

        Raylib.DrawCircleV(knobCenter + new Vector2(0, 3), 16f, Theme.Shadow);
        Raylib.DrawCircleV(knobCenter, 16f, Color.White);
        Raylib.DrawCircleLinesV(knobCenter, 16f, color);
        return value;
    }

    /// <summary>
    /// Simple single-line text input (supports Portuguese characters via Raylib GetCharPressed + Backspace).
    /// Returns the updated string.
    /// </summary>
    public static string TextInput(
        Rectangle rect,
        string value,
        string placeholder,
        int maxLength = 18,
        float time = 0f,
        bool active = true,
        bool digitsOnly = false,
        bool allowHyphen = false,
        float fontSize = 32f)
    {
        // O campo também é um item de foco. No modo teclado só o campo focalizado captura: fora dele, Enter, Espaço e
        // setas ficam para o controle que está com o foco
        KeyboardFocusNav.RegisterRect(rect, enabled: true, out var focused);
        var capturing = KeyboardFocusNav.IsKeyboardMode ? focused : active;
        if (capturing && Input.InteractionEnabled)
        {
            KeyboardFocusNav.MarkTextInputActive();
            var ch = Input.CharPressed();
            while (ch > 0)
            {
                var c = (char)ch;
                var allowed = digitsOnly
                    ? char.IsDigit(c)
                    : char.IsLetter(c) || c == ' ' || (allowHyphen && (c == '-' || c == '/'));
                if (value.Length < maxLength && allowed)
                    value += c;
                ch = Input.CharPressed();
            }

            if (Input.KeyPressed(KeyboardKey.Backspace) && value.Length > 0)
                value = value[..^1];
        }

        if (Raylib.IsWindowReady())
            DrawTextInputBox(rect, value, placeholder, time, capturing, fontSize);
        return value;
    }

    private static void DrawTextInputBox(Rectangle rect, string value, string placeholder, float time, bool capturing, float fontSize)
    {
        Shapes.DrawCard(rect, Color.White, capturing ? Theme.Primary : Theme.Gray, 0.22f, capturing ? 3.5f : 2f, shadow: true);

        var display = string.IsNullOrEmpty(value) ? placeholder : value;
        var col = string.IsNullOrEmpty(value) ? Theme.TextSoft : Theme.Text;
        var textPos = new Vector2(rect.X + 18, rect.Y + ((rect.Height - fontSize) / 2f));
        Text.Draw(display, textPos, fontSize, col, bold: !string.IsNullOrEmpty(value));

        // >= 0f garante cursor estático visível quando time == 0f (Modo de Conforto Visual)
        if (capturing && MathF.Sin(time * 6f) >= 0f)
        {
            var w = string.IsNullOrEmpty(value) ? 0f : Text.Measure(value, fontSize, bold: true).X;
            var cx = textPos.X + w + 4f;
            Raylib.DrawLineEx(new Vector2(cx, rect.Y + 12), new Vector2(cx, rect.Y + rect.Height - 12), 3f, Theme.Primary);
        }
    }

    /// <summary>Draws a large accessible checkbox with label and returns true when toggled.</summary>
    public static bool Checkbox(Rectangle hitRect, bool isChecked, string label, float fontSize = 18f)
    {
        var boxSize = 32f;
        var box = new Rectangle(hitRect.X, hitRect.Y + ((hitRect.Height - boxSize) * 0.5f), boxSize, boxSize);
        var keyActivated = KeyboardFocusNav.RegisterRect(hitRect, enabled: true, out var keyFocused);
        var hover = Input.IsHover(hitRect) || keyFocused;
        if (Raylib.IsWindowReady())
        {
            var borderCol = isChecked ? Theme.GreenDark : hover ? Theme.Primary : Theme.Gray.Darken(0.15f);
            var fillCol = isChecked ? Theme.Green : Color.White;

            Raylib.DrawRectangleRounded(box, 0.28f, 8, fillCol);
            Raylib.DrawRectangleRoundedLinesEx(box, 0.28f, 8, 3f, borderCol);
            if (isChecked)
                Shapes.DrawCheck(new Vector2(box.X + (box.Width * 0.5f), box.Y + (box.Height * 0.5f)), boxSize * 0.72f, Color.White);

            var textX = box.X + boxSize + 14f;
            var textW = MathF.Max(80f, hitRect.Width - boxSize - 14f);
            Text.DrawWrapped(label, new Vector2(textX, hitRect.Y + 4f), textW, fontSize, Theme.Text, bold: isChecked, lineSpacing: 1.25f);
        }

        return keyActivated || Input.ClickedIn(hitRect);
    }

    /// <summary>Draws a soft dimmed backdrop for modals / overlays.</summary>
    public static void DimBackdrop(float alpha = 0.45f)
    {
        if (!Raylib.IsWindowReady())
            return;

        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, new Color(25, 22, 40, (int)(255 * alpha)));
    }

    private static bool IsLight(Color c) => ((0.299f * c.R) + (0.587f * c.G) + (0.114f * c.B)) > 175f;
}
