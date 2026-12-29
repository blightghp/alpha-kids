using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Parte <b>ilustrada</b> da Tela Inicial (Ilha 1): a anfitriã Lalá no poleiro e os controles em 9-slice do atlas
/// <c>world_map</c>. Retângulos de clique, portão parental, modal Sobre e teclado são os mesmos do caminho procedural.
/// Continuam com o desenho de sempre o logo, o modal Sobre, o portão parental e o rodapé. Sem a arte, nada muda.
/// </summary>
public sealed partial class SplashScene
{
    private const float SpeakerHitRadius = 32f;
    private const float SpeakerArtScale = 0.74f; // arte de 68 px desenhada com 50 px, sem cobrir os controles vizinhos

    private static readonly Vector2 SpeakerCenter = new(1100f, 41f);
    private static readonly Rectangle AdultSettingsRect = new(1134f, 18f, 126f, 46f);

    // Cores dos rótulos e estados, as mesmas do mapa-múndi ilustrado
    private static readonly Color UiInkDarkBrown = new(56, 34, 20, 255);
    private static readonly Color UiOutlineBlue = new(24, 68, 112, 255);
    private static readonly Color UiOutlineGreen = new(30, 82, 28, 255);
    private static readonly Color UiOutlinePurple = new(66, 28, 102, 255);
    private static readonly Color UiHoverTint = new(255, 252, 240, 255);
    private static readonly Color UiPressedTint = new(226, 218, 204, 255);
    private static readonly Color UiOffTint = new(175, 185, 196, 245);
    private static readonly Color UiMutedTint = new(185, 178, 170, 230);
    private static readonly Color UiDisabledTint = new(190, 190, 190, 255);

    private LalaSplashActor? _lala;

    /// <summary>Anfitriã texturizada, ou nula sem o rig (exposta para testes e auditoria).</summary>
    public LalaSplashActor? Lala => _lala;

    // 9-slices resolvidos uma única vez por instância do atlas world_map
    private ToonAtlas? _uiAtlas;
    private bool _uiAtlasComplete;
    private bool _useIllustratedChrome;
    private NineSliceSprite _uiRibbon;
    private NineSliceSprite _uiCtaGreen;
    private NineSliceSprite _uiButtonBlue;
    private NineSliceSprite _uiButtonCream;
    private NineSliceSprite _uiButtonPurple;
    private NineSliceSprite _uiPillVoice;
    private NineSliceSprite _uiPillCream;
    private ToonSprite _uiSpeaker;

    // ───────────────────────────── Anfitriã Lalá ─────────────────────────────

    // Em captura de tela o ponteiro fica no centro: parallax e olhar da Lalá determinísticos
    private Vector2 AnimationPointer() =>
        Services.Options.IsScreenshotMode
            ? new Vector2(VirtualScreen.Width * 0.5f, VirtualScreen.Height * 0.5f)
            : Input.Mouse;

    private void LoadLala(GraphicsQualityProfile profile)
    {
        _lala = LalaSplashActor.TryLoad(Services, profile);
        _lala?.Trigger("greet");
    }

    private void UpdateLala(float dt, Vector2 pointer, GraphicsQualityProfile profile)
    {
        if (_lala is null || !_parallaxStage.IsIllustratedActive)
            return;

        var speaking = Services.Speech.IsSpeaking;
        var amplitude = speaking ? Services.Speech.CurrentSpeechAmplitude : 0f;

        // A Lalá está no plano do primeiro plano parado: sem deslocamento de parallax
        _lala.Update(dt, Vector2.Zero, amplitude, speaking, pointer, _showAboutModal, profile);
    }

    // Chamado pelo palco no fim da faixa Z 640, só no caminho ilustrado
    private void DrawLalaOverlay()
    {
        _lala?.DrawPerch();
        _lala?.Draw();
    }

    // Toque na Lalá: um sustinho brincalhão (só com ela em cena)
    internal void HandleLalaTap()
    {
        if (_lala is null || !_parallaxStage.IsIllustratedActive || !Input.Pressed
            || !_lala.HitTest(Input.Mouse) || !Input.ConsumeClick())
        {
            return;
        }

        _lala.Trigger("startle");
        Services.Sfx.Play(SfxId.Pop);
    }

    // ───────────────────────────── Logo pintado ─────────────────────────────

    // Cresce a partir do centro na entrada e balança de leve (parado no Modo Conforto)
    private bool DrawPaintedLogo(float motionAmp)
    {
        if (!_parallaxStage.TryGetHeroLogo(out var logo, out var place))
            return false;

        var size = logo.LogicalSize;
        var center = place.Position + (((size * 0.5f) - logo.Pivot) * place.Scale);
        var scale = place.Scale * _logoAppear;
        var bob = _frameProfile.VisualComfortModeActive ? 0f : MathF.Sin(Time * 1.6f) * 3f * motionAmp;
        var position = center + ((logo.Pivot - (size * 0.5f)) * scale) + new Vector2(0f, bob);
        logo.Draw(position, scale, 0f, Color.White.WithAlpha(Math.Clamp(_logoAppear, 0f, 1f)));
        return true;
    }

    // ───────────────────────────── Controles em 9-slice ─────────────────────────────

    // Sem o conjunto completo de peças, todos os controles seguem no desenho procedural
    private void RefreshIllustratedChrome()
    {
        _useIllustratedChrome = false;
        if (!_parallaxStage.IsIllustratedActive
            || !Services.ToonAtlases.TryGetAtlas(ToonAtlasPreloadCoordinator.WorldMapContext, out var atlas))
        {
            return;
        }

        if (!ReferenceEquals(atlas, _uiAtlas))
        {
            _uiAtlas = atlas;
            _uiRibbon = ResolveNineSlice(atlas, "ui_frame_parchment_rope", new NineSliceMargins(56, 21, 56, 21));
            _uiCtaGreen = ResolveNineSlice(atlas, "ui_btn_green_cta_idle", new NineSliceMargins(22, 17, 22, 18));
            _uiButtonBlue = ResolveNineSlice(atlas, "ui_btn_blue_idle", new NineSliceMargins(18, 14, 18, 16));
            _uiButtonCream = ResolveNineSlice(atlas, "ui_btn_cream_idle", new NineSliceMargins(18, 14, 18, 16));
            _uiButtonPurple = ResolveNineSlice(atlas, "ui_btn_purple_idle", new NineSliceMargins(18, 14, 18, 16));
            _uiPillVoice = ResolveNineSlice(atlas, "ui_pill_voice_blue_idle", new NineSliceMargins(12, 7, 12, 8));
            _uiPillCream = ResolveNineSlice(atlas, "ui_pill_mastery_cream_idle", new NineSliceMargins(11, 6, 11, 6));
            _uiSpeaker = atlas.TryGetRegion("ui_btn_round_speaker_orange_idle", out var speaker) ? atlas.Sprite(speaker) : default;
            _uiAtlasComplete = _uiRibbon.IsValid && _uiCtaGreen.IsValid && _uiButtonBlue.IsValid && _uiButtonCream.IsValid
                && _uiButtonPurple.IsValid && _uiPillVoice.IsValid && _uiPillCream.IsValid && !_uiSpeaker.IsEmpty;
        }

        _useIllustratedChrome = _uiAtlasComplete;
    }

    private static NineSliceSprite ResolveNineSlice(ToonAtlas atlas, string id, NineSliceMargins margins) =>
        atlas.TryGetRegion(id, out var region) ? new NineSliceSprite(atlas, region, margins) : default;

    // Botão de menu: verde (JOGAR!), azul ou creme conforme o estilo procedural equivalente
    private bool SplashButton(Rectangle rect, string label, ToonButtonStyle style, float fontSize, float motionAmp, bool enabled = true)
    {
        if (!_useIllustratedChrome)
            return ToonUiKit.LabelButton(rect, label, style, Time, enabled: enabled, fontSize: fontSize, motionAmplitude: motionAmp);

        (NineSliceSprite Art, Color Text, Color? Outline) look = style switch
        {
            ToonButtonStyle.ActionGreen => (_uiCtaGreen, Color.White, UiOutlineGreen),
            ToonButtonStyle.ActionTeal => (_uiButtonBlue, Color.White, UiOutlineBlue),
            _ => (_uiButtonCream, UiInkDarkBrown, null),
        };

        return DrawUiButton(rect, look.Art, label, fontSize, look.Text, look.Outline, enabled);
    }

    // Controles pequenos do topo (som, música, baixar): pílula azul; desligado fica acinzentado
    private bool SplashPill(Rectangle rect, string label, ToonButtonStyle style, float fontSize, float motionAmp, bool off = false)
    {
        if (!_useIllustratedChrome)
            return ToonUiKit.LabelButton(rect, label, style, Time, fontSize: fontSize, motionAmplitude: motionAmp);

        var hovered = Input.IsHover(rect);
        var pressed = hovered && Input.Down;
        var keyActivated = KeyboardFocusNav.RegisterRect(rect, enabled: true, out var keyFocused);
        var visualHover = hovered || keyFocused;
        var draw = pressed
            ? new Rectangle(rect.X, rect.Y + 1f, rect.Width, rect.Height)
            : visualHover
                ? new Rectangle(rect.X - 1f, rect.Y - 1f, rect.Width + 2f, rect.Height + 2f)
                : rect;
        _uiPillVoice.Draw(draw, pressed ? UiPressedTint : off ? UiOffTint : visualHover ? UiHoverTint : Color.White);
        DrawUiLabel(label, new Vector2(draw.X + (draw.Width * 0.5f), draw.Y + (draw.Height * 0.49f)), fontSize, Color.White, UiOutlineBlue);
        return keyActivated || Input.ClickedIn(rect);
    }

    private bool SplashSpeaker(float motionAmp)
    {
        var speaking = Services.Speech.IsSpeaking;
        var muted = !Services.Speech.Enabled;
        if (!_useIllustratedChrome)
            return Widgets.SpeakerButton(SpeakerCenter, 22f, speaking, _frameProfile.VisualComfortModeActive ? 0f : Time, muted: muted, hitRadius: SpeakerHitRadius);

        var hovered = Input.IsHoverCircle(SpeakerCenter, SpeakerHitRadius);
        var pressed = hovered && Input.Down;
        var keyActivated = KeyboardFocusNav.RegisterCircle(SpeakerCenter, 24f, enabled: true, out var keyFocused);
        var visualHover = hovered || keyFocused;
        var pulse = speaking ? 1f + (0.05f * motionAmp * MathF.Sin(Time * 5f)) : 1f;
        var scale = SpeakerArtScale * (pressed ? 0.94f : visualHover ? 1.06f : pulse);
        var tint = muted ? UiMutedTint : pressed ? UiPressedTint : visualHover ? UiHoverTint : Color.White;
        _uiSpeaker.Draw(SpeakerCenter, scale, 0f, tint);
        if (muted)
        {
            // Não há arte de alto-falante mudo no atlas: o risco mantém o estado legível sem depender só da cor
            var reach = new Vector2(13f, 13f);
            Raylib.DrawLineEx(SpeakerCenter - reach, SpeakerCenter + reach, 7f, ToonPalette.ReadBackground);
            Raylib.DrawLineEx(SpeakerCenter - reach, SpeakerCenter + reach, 4f, ToonPalette.Ink);
        }

        return keyActivated || Input.ClickedInCircle(SpeakerCenter, SpeakerHitRadius);
    }

    private bool SplashAdultSettingsButton() =>
        _useIllustratedChrome
            ? DrawUiButton(AdultSettingsRect, _uiButtonPurple, "Ajustes", 15.5f, Color.White, UiOutlinePurple, enabled: true, gear: true)
            : Widgets.GearPillButton(AdultSettingsRect, "Ajustes", Theme.Purple, Color.White, fontSize: 15.5f, enabled: true);

    // Fundo dos informativos (selo de perfil, aviso e faixa de versão); falso = o chamador desenha o cartão de sempre.
    // O aro colorido mantém o destaque do aviso e da versão nova sobre a pílula creme.
    private bool TryDrawIllustratedPanel(Rectangle rect, Color? rim = null)
    {
        if (!_useIllustratedChrome)
            return false;

        _uiPillCream.Draw(rect, Color.White);
        if (rim is { } color)
        {
            // O raylib traça para fora do retângulo: recuado, o aro fica sobre a borda da arte
            const float thickness = 2.5f;
            var inner = new Rectangle(rect.X + thickness, rect.Y + thickness, rect.Width - (thickness * 2f), rect.Height - (thickness * 2f));
            Raylib.DrawRectangleRoundedLinesEx(inner, 0.45f, 8, thickness, color);
        }

        return true;
    }

    // Clique no retângulo original; o desenho infla 2 px sob o ponteiro e afunda 2 px no toque
    private static bool DrawUiButton(
        Rectangle rect,
        NineSliceSprite art,
        string label,
        float fontSize,
        Color textColor,
        Color? outline,
        bool enabled,
        bool gear = false)
    {
        var hovered = enabled && Input.IsHover(rect);
        var pressed = hovered && Input.Down;
        var keyActivated = KeyboardFocusNav.RegisterRect(rect, enabled, out var keyFocused);
        var visualHover = hovered || keyFocused;
        var draw = pressed
            ? new Rectangle(rect.X, rect.Y + 2f, rect.Width, rect.Height)
            : visualHover
                ? new Rectangle(rect.X - 2f, rect.Y - 2f, rect.Width + 4f, rect.Height + 4f)
                : rect;
        var tint = !enabled ? UiDisabledTint : pressed ? UiPressedTint : visualHover ? UiHoverTint : Color.White;

        art.Draw(draw, tint);
        var center = new Vector2(draw.X + (draw.Width * 0.5f), draw.Y + (draw.Height * 0.49f));
        if (gear)
        {
            // Engrenagem à esquerda, como no botão de ajustes de sempre; o rótulo se centra no espaço que sobra
            var icon = new Vector2(draw.X + 23f, center.Y);
            var size = MathF.Min(24f, draw.Height * 0.52f);
            if (outline is { } ink)
                Shapes.DrawGearIcon(icon + new Vector2(0f, 1.5f), size + 1f, ink);
            Shapes.DrawGearIcon(icon, size, textColor);
            center.X = draw.X + 34f + ((draw.Width - 40f) * 0.5f);
        }

        DrawUiLabel(label, center, fontSize, textColor, outline);
        return enabled && (keyActivated || Input.ClickedIn(rect));
    }

    // Rótulo Fredoka com contorno, como nos botões do mapa-múndi; contorno nulo = só o preenchimento
    private static void DrawUiLabel(string text, Vector2 center, float size, Color fill, Color? outline)
    {
        var font = Fonts.Display;
        var spacing = size * 0.035f;
        var measure = Raylib.MeasureTextEx(font, text, size, spacing);
        var origin = new Vector2(center.X - (measure.X * 0.5f), center.Y - (measure.Y * 0.5f));

        if (outline is { } ink)
        {
            var d = MathF.Max(1.2f, size * 0.06f);
            Raylib.DrawTextEx(font, text, origin + new Vector2(-d, 0f), size, spacing, ink);
            Raylib.DrawTextEx(font, text, origin + new Vector2(d, 0f), size, spacing, ink);
            Raylib.DrawTextEx(font, text, origin + new Vector2(0f, -d), size, spacing, ink);
            Raylib.DrawTextEx(font, text, origin + new Vector2(0f, d), size, spacing, ink);
            Raylib.DrawTextEx(font, text, origin + new Vector2(0f, d * 1.4f), size, spacing, ink);
        }

        Raylib.DrawTextEx(font, text, origin, size, spacing, fill);
    }
}
