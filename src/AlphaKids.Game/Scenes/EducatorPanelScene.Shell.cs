using System.Numerics;
using AlphaKids.Game.Art;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Primitivas das duas cascas do Painel do Educador: a arte do atlas local <c>ui_universal</c> ou o desenho vetorial
/// de sempre. Sem janela o desenho é pulado e o toque continua valendo, o que permite testar a tela.
/// </summary>
public sealed partial class EducatorPanelScene
{
    private static readonly Color HeadingNavy = new(33, 56, 82, 255);
    private static readonly Color HeadingTeal = new(31, 88, 102, 255);
    private static readonly Color HeadingRust = new(160, 66, 40, 255);
    private static readonly Color InkBlue = new(30, 78, 128, 255);
    private static readonly Color InkPurple = new(98, 58, 132, 255);
    private static readonly Color InkTeal = new(28, 94, 96, 255);
    private static readonly Color InkGreen = new(42, 102, 46, 255);
    private static readonly Color LabelShadow = new(30, 22, 12, 170);
    private static readonly Color ArtPressed = new(222, 214, 204, 255);
    private static readonly Color ArtDisabled = new(168, 162, 156, 255);
    private static readonly Color MutedSpeaker = new(150, 146, 142, 255);

    private const string ParchmentButton = "ui_btn_parchment_wood_idle";

    // Sem uma destas regiões a tela inteira volta ao desenho vetorial
    private static readonly string[] RequiredArt =
    [
        "ui_frame_topbar_parchment", "ui_btn_round_rope_back_idle", "ui_frame_tabbar_wood", "ui_tab_blue_leaves_active",
        "ui_tab_cream_idle", "ui_btn_rope_green_idle", "ui_btn_rope_orange_idle", ParchmentButton, "ui_icon_download",
        "ui_frame_panel_parchment_rope", "ui_frame_stat_card_blue", "ui_frame_stat_card_purple",
        "ui_frame_stat_card_teal", "ui_frame_stat_card_green", "ui_icon_blocks_stack", "ui_icon_scroll_quill",
        "ui_icon_clock_hourglass", "ui_icon_target_star", "ui_frame_card_success_leaves", "ui_icon_check_badge_green",
        "ui_frame_card_inset_blue", "ui_frame_card_inset_cream", "ui_frame_card_inset_green",
        "ui_frame_card_inset_purple", "ui_btn_round_speaker_blue_idle", "ui_pill_reward_orange",
        "ui_frame_card_rope_blue", "ui_frame_card_rope_orange", "ui_frame_card_rope_green", "ui_icon_chip_blue",
        "ui_icon_warning", "ui_icon_speaker_green", "ui_icon_check_light", "ui_btn_framed_blue_idle",
        "ui_btn_framed_orange_idle", "ui_icon_refresh", "ui_icon_folder", "ui_btn_flat_blue_idle",
        "ui_btn_flat_purple_idle", "ui_btn_wood_blue_idle", "ui_btn_wood_green_idle", "ui_btn_option_teal_active",
        "ui_btn_chip_teal_active", "ui_btn_chip_wood_idle", "ui_btn_round_rope_idle", "ui_icon_arrow_up",
    ];

    private void PrepareArt()
    {
        if (_illustratedArt)
            _kit.Prepare(Services.QualityManager.ActiveProfile);
    }

    // -------------------------------------------------------------------------
    // Desenho protegido (pulado sem janela)
    // -------------------------------------------------------------------------
    private static void Card(Rectangle rect, Color fill, Color border, float roundness, float thickness, bool shadow = false)
    {
        if (Raylib.IsWindowReady())
            Shapes.DrawCard(rect, fill, border, roundness, thickness, shadow);
    }

    private static void Rounded(Rectangle rect, float roundness, int segments, Color color)
    {
        if (Raylib.IsWindowReady())
            Raylib.DrawRectangleRounded(rect, roundness, segments, color);
    }

    private static void Disc(Vector2 center, float radius, Color color)
    {
        if (Raylib.IsWindowReady())
            Raylib.DrawCircleV(center, radius, color);
    }

    private static void Line(Vector2 from, Vector2 to, float thickness, Color color)
    {
        if (Raylib.IsWindowReady())
            Raylib.DrawLineEx(from, to, thickness, color);
    }

    private static void Say(string text, float x, float y, float size, Color color, bool bold = false) =>
        IllustratedUiKit.Label(text, x, y, size, color, bold);

    /// <summary>Texto alinhado à esquerda; a fonte só diminui quando a linha não cabe em <paramref name="room"/>.</summary>
    private static void SayFit(string text, float x, float y, float room, float size, Color color, bool bold = false)
    {
        if (!Raylib.IsWindowReady())
            return;

        var width = Text.Measure(text, size, bold).X;
        if (width > room)
            size *= room / width;
        Text.Draw(text, x, y, size, color, bold);
    }

    private static void SayIn(string text, Rectangle rect, float size, Color color, bool bold = false)
    {
        if (Raylib.IsWindowReady())
            Text.DrawInRect(text, rect, size, color, bold);
    }

    private static void Paragraph(
        string text, float x, float y, float width, float size, Color color, float lineSpacing, bool centerLines = false)
    {
        if (Raylib.IsWindowReady())
            Text.DrawWrapped(text, new Vector2(x, y), width, size, color, lineSpacing: lineSpacing, centerLines: centerLines);
    }

    private static void BeginClip(Rectangle rect)
    {
        if (Raylib.IsWindowReady())
            VirtualScreen.BeginClip(rect);
    }

    private static void EndClip()
    {
        if (Raylib.IsWindowReady())
            VirtualScreen.EndClip();
    }

    // -------------------------------------------------------------------------
    // Peças das duas cascas
    // -------------------------------------------------------------------------
    private void DrawBackdrop()
    {
        if (!Raylib.IsWindowReady())
            return;

        // Cenário favorito parado (sem movimento atrás das áreas de leitura)
        if (IsIllustrated)
            Services.Backdrop.Draw(Services.ActivePreferredTheme, Services.QualityManager.ActiveProfile, 0f);
        else
            Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, Theme.Background);
    }

    // Caixa interna: moldura do atlas (só quando ilustrada) ou o cartão vetorial de sempre
    private void Box(Rectangle rect, string artId, Color fill, Color border, float roundness, float thickness, bool shadow = false)
    {
        if (IsIllustrated)
            _kit.Panel(artId, rect, Color.White);
        else
            Card(rect, fill, border, roundness, thickness, shadow);
    }

    // Painel grande: pergaminho com cordas e miolo de leitura em creme liso (Zona A)
    private void MainPanel(Rectangle box, Color vectorBorder, float vectorRoundness, float vectorThickness)
    {
        if (!IsIllustrated)
        {
            Card(box, Theme.Panel, vectorBorder, vectorRoundness, vectorThickness, shadow: true);
            return;
        }

        var art = new Rectangle(box.X - 9f, box.Y - 5f, box.Width + 18f, box.Height + 10f);
        _kit.Panel("ui_frame_panel_parchment_rope", art, Color.White);
        IllustratedUiKit.ReadingSurface(art, 21f, 19f, 30f);
    }

    // Ícone do atlas no tamanho lógico, limitado a uma altura
    private void Icon(string id, float centerX, float centerY, float maxHeight)
    {
        var size = _kit.Size(id);
        if (size.Y <= 0f)
            return;

        var scale = MathF.Min(1f, maxHeight / size.Y);
        _kit.Image(id, new Rectangle(centerX - (size.X * scale / 2f), centerY - (size.Y * scale / 2f), size.X * scale, size.Y * scale), Color.White);
    }

    /// <summary>
    /// Botão das duas cascas. A área de toque ilustrada (<paramref name="artRect"/>) contém sempre a vetorial
    /// (<paramref name="rect"/>); sobre o pergaminho o rótulo é escuro, sobre a madeira pintada é claro com sombra.
    /// </summary>
    private bool Command(
        string label,
        Rectangle rect,
        Color fill,
        Color textColor,
        float fontSize,
        Rectangle artRect,
        string artId,
        string? iconId = null,
        bool enabled = true)
    {
        if (IsIllustrated)
            return ArtButton(artRect, artId, label, fontSize, iconId, enabled);

        return Raylib.IsWindowReady()
            ? Widgets.Button(rect, label, fill, textColor, fontSize: fontSize, enabled: enabled)
            : enabled && Input.ClickedIn(rect);
    }

    private bool ArtButton(Rectangle target, string artId, string label, float fontSize, string? iconId, bool enabled)
    {
        var hover = enabled && Input.IsHover(target);
        var pressed = hover && Input.Down;
        var keyActivated = KeyboardFocusNav.RegisterRect(target, enabled, out var keyFocused);
        var visualHover = hover || keyFocused;
        if (Raylib.IsWindowReady())
        {
            var face = new Rectangle(target.X, target.Y + (pressed ? 2f : visualHover ? -1.5f : 0f), target.Width, target.Height);
            var artHeight = _kit.Size(artId).Y;
            var tint = !enabled ? ArtDisabled : pressed ? ArtPressed : visualHover ? new Color(255, 250, 234, 255) : Color.White;
            _kit.Panel(artId, face, tint, artHeight > 0f ? face.Height / artHeight : 1f);
            if (enabled && visualHover && !pressed)
                Raylib.DrawRectangleRoundedLinesEx(face, 0.24f, 8, 2f, ToonPalette.GoldLight.WithAlpha(0.75f));

            var onParchment = string.Equals(artId, ParchmentButton, StringComparison.Ordinal);
            ArtLabel(face, label, fontSize, onParchment ? ToonPalette.ReadText : Color.White, iconId, shadow: !onParchment);
        }

        return enabled && (keyActivated || Input.ClickedIn(target));
    }

    // Rótulo centrado, com o ícone à esquerda quando houver; só chamado com janela
    private void ArtLabel(Rectangle face, string label, float fontSize, Color color, string? iconId, bool shadow)
    {
        var textRect = face;
        if (iconId is not null)
        {
            const float iconHeight = 20f;
            const float gap = 7f;
            var size = _kit.Size(iconId);
            var iconWidth = size.Y > 0f ? size.X * MathF.Min(1f, iconHeight / size.Y) : 0f;
            var room = face.Width - iconWidth - gap - 24f;
            var textWidth = Text.Measure(label, fontSize, bold: true).X;
            if (textWidth > room)
            {
                fontSize *= room / textWidth;
                textWidth = room;
            }

            var x = face.X + ((face.Width - iconWidth - gap - textWidth) / 2f);
            Icon(iconId, x + (iconWidth / 2f), face.Y + (face.Height / 2f), iconHeight);
            textRect = new Rectangle(x + iconWidth + gap - 6f, face.Y, textWidth + 12f, face.Height);
        }

        if (shadow)
            IllustratedUiKit.Centered(label, new Rectangle(textRect.X, textRect.Y + 1.8f, textRect.Width, textRect.Height), fontSize, LabelShadow, bold: true);
        IllustratedUiKit.Centered(label, textRect, fontSize, color, bold: true);
    }

    // Aba do topo; ilustrada, a escolhida ganha a arte com folhas e todas respondem numa área maior que a vetorial
    private bool TabButton(Rectangle rect, string label, Tab tab)
    {
        var enabled = !_confirmRetakePlacement;
        var selected = _activeTab == tab;
        if (!IsIllustrated)
        {
            var fill = selected ? Theme.Primary : Theme.Background;
            var textColor = selected ? Color.White : Theme.Text;
            return Raylib.IsWindowReady()
                ? Widgets.Button(rect, label, fill, textColor, fontSize: 17.5f, enabled: enabled)
                : enabled && Input.ClickedIn(rect);
        }

        var target = new Rectangle(rect.X - 3f, 12f, rect.Width + 6f, 59f);
        var keyActivated = KeyboardFocusNav.RegisterRect(target, enabled, out var keyFocused);
        if (selected)
        {
            _kit.Panel("ui_tab_blue_leaves_active", target, Color.White);
            IllustratedUiKit.Centered(label, new Rectangle(rect.X, rect.Y + 2f, rect.Width, rect.Height), 17f, LabelShadow, bold: true);
        }
        else
        {
            var lift = enabled && (Input.IsHover(target) || keyFocused) ? -1.5f : 0f;
            _kit.Panel("ui_tab_cream_idle", new Rectangle(rect.X, 20f + lift, rect.Width, 44f), Color.White);
        }

        IllustratedUiKit.Centered(label, rect, 17f, selected ? Color.White : ToonPalette.ReadText, bold: true);
        return enabled && (keyActivated || Input.ClickedIn(target));
    }

    // Setas de rolagem da lista de habilidades (alvos grandes para toque)
    private bool ScrollButton(Rectangle rect, bool up, bool enabled)
    {
        if (!IsIllustrated)
        {
            return Raylib.IsWindowReady()
                ? Widgets.Button(rect, up ? "^" : "v", Theme.Background, Theme.Text, fontSize: 18f, enabled: enabled)
                : enabled && Input.ClickedIn(rect);
        }

        // A lista ilustrada termina 26 px acima da vetorial: o alvo de descer estica até o botão "Termos Legais"
        // para continuar cobrindo o ponto onde o botão vetorial ficava
        var target = new Rectangle(rect.X - 4f, rect.Y, rect.Width + 8f, rect.Height + (up ? 0f : 19f));
        var center = new Vector2(rect.X + (rect.Width / 2f), rect.Y + (rect.Height / 2f));
        var keyActivated = KeyboardFocusNav.RegisterCircle(center, 22f, enabled, out _);
        var tint = enabled ? Color.White : ArtDisabled;
        _kit.Image("ui_btn_round_rope_idle", new Rectangle(center.X - 22f, center.Y - 22f, 44f, 44f), tint);
        var size = _kit.Size("ui_icon_arrow_up");
        if (size.Y > 0f)
            _kit.Sprite("ui_icon_arrow_up", center, new Vector2(24f / size.Y), up ? 0f : 180f, tint);
        return enabled && (keyActivated || Input.ClickedIn(target));
    }

    // Botão de ouvir a síntese: sem narração fica cinza e riscado; falando, pulsa
    private bool Speaker(Vector2 center, bool muted)
    {
        if (!IsIllustrated)
        {
            return Raylib.IsWindowReady()
                ? Widgets.SpeakerButton(center, 20f, Services.Speech.IsSpeaking, Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time, Theme.Primary, muted: muted)
                : Input.ClickedInCircle(center, 20f);
        }

        const float radius = 23f;
        if (Raylib.IsWindowReady())
        {
            var talking = !muted && Services.Speech.IsSpeaking && !Services.QualityManager.ActiveProfile.VisualComfortModeActive;
            var pulse = talking ? 1f + (0.06f * MathF.Sin(Time * 5f)) : 1f;
            var hover = Input.IsHoverCircle(center, radius) ? 1.06f : 1f;
            var side = 2f * radius * pulse * hover;
            _kit.Image(
                "ui_btn_round_speaker_blue_idle",
                new Rectangle(center.X - (side / 2f), center.Y - (side / 2f), side, side),
                muted ? MutedSpeaker : Color.White);
            if (muted)
                Raylib.DrawLineEx(center + new Vector2(-12f, -12f), center + new Vector2(12f, 12f), 4f, HeadingRust);
        }

        return Input.ClickedInCircle(center, radius);
    }

    // Assinatura no rodapé; sobre o cenário ganha uma plaqueta clara para continuar legível
    private void DrawFooter()
    {
        if (!Raylib.IsWindowReady())
            return;

        if (IsIllustrated)
        {
            Raylib.DrawRectangleRounded(new Rectangle(498f, 693f, 284f, 23f), 0.9f, 8, ToonPalette.ReadBackground.WithAlpha(0.9f));
            BrandFooter.Draw(lightText: false, rightAligned: false, y: 704f);
            return;
        }

        BrandFooter.Draw(lightText: false, rightAligned: false, y: 702f);
    }
}
