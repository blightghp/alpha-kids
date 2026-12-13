using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Laboratório de Estilo Toon 2D — pacote TA-01 do Programa de Repaginação (docs/toon2d/07_ROADMAP_E_PACOTES_DE_TRABALHO.md).
/// Vitrine viva e auditável da fundação: kit de UI fiel à prancha PR-G3, princípios de animação cartum
/// (<see cref="CartoonMotion"/>), transição de íris, paleta medida nas pranchas e matriz de tiers resolvida para o hardware atual.
/// Abrir com <c>--scene toon_lab</c> (ou <c>toon_lab_motion</c> / <c>toon_lab_palette</c> / <c>toon_lab_atlas</c>).
/// A aba 4 (TA-02) exibe o atlas de exemplo pelo runtime real (ver <c>ToonStyleLabScene.Atlas.cs</c>).
/// Atalhos: 1–4 trocam a aba, C alterna o modo conforto, I testa a íris, Esc volta.
/// </summary>
public sealed partial class ToonStyleLabScene : Scene
{
    internal const int TabCount = 5;
    internal const float IrisDemoDuration = 1.4f;
    private const int ControlCount = 6;

    private static readonly string[] TabLabels = ["1. Kit de UI", "2. Movimento", "3. Paleta", "4. Atlas", "5. Rig Lalá"];

    private static readonly (ToonButtonStyle Style, ToonIcon Icon)[] Controls =
    [
        (ToonButtonStyle.Wood, ToonIcon.ArrowLeft),
        (ToonButtonStyle.Wood, ToonIcon.ArrowRight),
        (ToonButtonStyle.ActionGreen, ToonIcon.ArrowUp),
        (ToonButtonStyle.ActionTeal, ToonIcon.Music),
        (ToonButtonStyle.Wood, ToonIcon.Pause),
        (ToonButtonStyle.Wood, ToonIcon.Speaker),
    ];

    private readonly int _initialTab;
    private readonly float[] _pressAge = new float[ControlCount];

    public ToonStyleLabScene(GameServices services, int initialTab = 0) : base(services)
    {
        _initialTab = Math.Clamp(initialTab, 0, TabCount - 1);
        ActiveTab = _initialTab;
        Array.Fill(_pressAge, -1f);
    }

    internal int ActiveTab { get; private set; }

    internal bool ComfortMode { get; private set; }

    /// <summary>Relógio da demonstração de íris (&lt; 0 = inativa).</summary>
    internal float IrisClock { get; private set; } = -1f;

    internal int ControlClicks { get; private set; }

    /// <summary>Perfil Toon efetivo: hardware detectado + governador dinâmico + modo conforto.</summary>
    internal ToonRenderProfile ActiveProfile => ToonRenderProfiles.FromFeatures(Services.EffectiveFeatures, ComfortMode);

    /// <summary>Fechamento atual da íris de demonstração (sobe até 1 na metade e reabre).</summary>
    internal float IrisClosedness
    {
        get
        {
            if (IrisClock < 0f)
                return 0f;
            var t = Math.Clamp(IrisClock / IrisDemoDuration, 0f, 1f);
            return t < 0.5f ? t * 2f : (1f - t) * 2f;
        }
    }

    public override void Enter()
    {
        ActiveTab = _initialTab;
        IrisClock = -1f;
        Array.Fill(_pressAge, -1f);
        ResetAtlasState();
        ResetLalaRigTabState();
    }

    public override void Exit()
    {
        ReleaseAtlas();
        base.Exit();
    }

    internal void SelectTab(int tab) => ActiveTab = Math.Clamp(tab, 0, TabCount - 1);

    internal void ToggleComfort() => ComfortMode = !ComfortMode;

    internal void StartIrisDemo()
    {
        if (IrisClock < 0f)
            IrisClock = 0f;
    }

    protected override void OnUpdate(float dt)
    {
        for (var i = 0; i < _pressAge.Length; i++)
        {
            if (_pressAge[i] >= 0f)
                _pressAge[i] = _pressAge[i] > 3f ? -1f : _pressAge[i] + dt;
        }

        if (IrisClock >= 0f)
        {
            IrisClock += dt;
            if (IrisClock >= IrisDemoDuration)
                IrisClock = -1f;
        }

        if (Input.KeyPressed(KeyboardKey.One))
            SelectTab(0);
        else if (Input.KeyPressed(KeyboardKey.Two))
            SelectTab(1);
        else if (Input.KeyPressed(KeyboardKey.Three))
            SelectTab(2);
        else if (Input.KeyPressed(KeyboardKey.Four))
            SelectTab(AtlasTabIndex);
        else if (Input.KeyPressed(KeyboardKey.Five))
            SelectTab(LalaRigTabIndex);

        if (Input.KeyPressed(KeyboardKey.C))
            ToggleComfort();
        if (Input.KeyPressed(KeyboardKey.I))
            StartIrisDemo();

        if (ActiveTab == AtlasTabIndex)
            UpdateAtlasTab(dt);
        else if (ActiveTab == LalaRigTabIndex)
            UpdateLalaRigTab(dt);

        if (Input.KeyPressed(KeyboardKey.Escape))
            GoBack();
    }

    protected override void OnDraw()
    {
        if (!Raylib.IsWindowReady())
            return;

        var profile = ActiveProfile;
        DrawPaperBackdrop(profile);

        switch (ActiveTab)
        {
            case 0:
                DrawUiKitTab(profile);
                break;
            case 1:
                DrawMotionTab(profile);
                break;
            case AtlasTabIndex:
                DrawAtlasTab(profile);
                break;
            case LalaRigTabIndex:
                DrawLalaRigTab(profile);
                break;
            default:
                DrawPaletteAndTiersTab(profile);
                break;
        }

        DrawTopBar(profile);
        DrawStatusLine(profile);
        BrandFooter.Draw(lightText: false, rightAligned: true, y: 704f);

        if (IrisClock >= 0f)
            IrisTransition.Draw(IrisClosedness, IrisTransition.DefaultCenter);
    }

    private void GoBack()
    {
        Services.Sfx.Play(SfxId.Click);
        Services.Scenes.Go(new SplashScene(Services));
    }

    // ───────────────────────────── Moldura comum ─────────────────────────────

    private void DrawPaperBackdrop(ToonRenderProfile profile)
    {
        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, ToonPalette.ReadBackground);
        if (!profile.PaperGrain)
            return;

        // Grão de papel determinístico (fora da Zona A: só sobre o fundo, nunca sobre texto de leitura)
        var step = CartoonMotion.DrawingStep(Time, CartoonMotion.OnTwos) / 6;
        for (var i = 0; i < 140; i++)
        {
            var p = CartoonMotion.BoilOffset(1307, step, i, 1f);
            var pos = new Vector2((p.X + 1f) * 0.5f * VirtualScreen.Width, (p.Y + 1f) * 0.5f * VirtualScreen.Height);
            Raylib.DrawCircleV(pos, 1.6f, ToonPalette.WoodRim.WithAlpha(0.10f));
        }
    }

    private void DrawTopBar(ToonRenderProfile profile)
    {
        var bar = new Rectangle(16f, 10f, VirtualScreen.Width - 32f, 70f);
        ToonShapes.InkRoundedRect(bar, 0.55f, ToonPalette.WoodRim);
        ToonShapes.InkRoundedRect(new Rectangle(bar.X + 8f, bar.Y + 8f, bar.Width - 16f, bar.Height - 16f), 0.6f, ToonPalette.CreamPanel, 2.5f);

        if (ToonUiKit.RoundButton(new Vector2(58f, 45f), 27f, ToonButtonStyle.Wood, ToonIcon.ArrowLeft, Time, motionAmplitude: profile.MotionAmplitude))
        {
            GoBack();
            return;
        }

        Text.Draw("Laboratório Toon 2D", 104f, 29f, 24f, Theme.Text, bold: true);

        for (var i = 0; i < TabLabels.Length; i++)
        {
            var rect = new Rectangle(372f + (i * 176f), 20f, 168f, 50f);
            var style = i == ActiveTab ? ToonButtonStyle.ActionGreen : ToonButtonStyle.Wood;
            if (ToonUiKit.LabelButton(rect, TabLabels[i], style, Time, fontSize: 17f, motionAmplitude: profile.MotionAmplitude) && i != ActiveTab)
            {
                Services.Sfx.Play(SfxId.Click);
                SelectTab(i);
            }
        }
    }

    private void DrawStatusLine(ToonRenderProfile profile)
    {
        var tier = (int)profile.Tier;
        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"Perfil Toon: T{tier} {profile.DisplayName} • conforto {(ComfortMode ? "LIGADO" : "desligado")} • 1-5 abas • C conforto • I íris • Esc voltar");
        Text.Draw(line, 24f, 688f, 15f, Theme.TextSoft);
    }

    private static void SectionTitle(string title, float x, float y) =>
        Text.Draw(title, x, y, 20f, Theme.Text, bold: true);

    // ───────────────────────────── Aba 1: Kit de UI (PR-G3) ─────────────────────────────

    private void DrawUiKitTab(ToonRenderProfile profile)
    {
        SectionTitle("Retratos circulares dos protagonistas", 40f, 96f);
        string[] keys = ["lala", "lucas", "bia", "tico"];
        for (var i = 0; i < keys.Length; i++)
        {
            var key = keys[i];
            var center = new Vector2(150f + (i * 200f), 196f);
            ToonUiKit.Portrait(center, 66f, key, locked: false, (c, r) => DrawCastBust(key, c, r));
        }

        ToonUiKit.Portrait(new Vector2(950f, 196f), 66f, "bloqueado", locked: true);
        ToonUiKit.WoodPanel(new Rectangle(1050f, 140f, 200f, 112f));
        Text.DrawCentered("Fonte: PR-G3", new Vector2(1150f, 196f), 18f, Theme.Text, bold: true);

        SectionTitle("Barras de HUD, contadores e balão de fala", 40f, 286f);
        ToonUiKit.HudTray(new Rectangle(40f, 322f, 300f, 92f));
        ToonShapes.InkStar(new Vector2(110f, 368f), 26f, ToonPalette.Star, -8f);
        ToonShapes.InkCircle(new Vector2(190f, 368f), 24f, ToonPalette.GoldLight);
        ToonUiKit.DrawIcon(ToonIcon.Music, new Vector2(190f, 368f), 30f, ToonPalette.IconBrown);
        ToonShapes.InkCircle(new Vector2(270f, 368f), 24f, ToonPalette.ActionGreen);
        ToonUiKit.DrawIcon(ToonIcon.Check, new Vector2(270f, 368f), 30f, ToonPalette.CreamFace);

        ToonUiKit.PillCounter(new Vector2(400f, 368f), 70f, 170f, ToonIcon.Star, "12");
        ToonUiKit.PillCounter(new Vector2(630f, 368f), 70f, 170f, ToonIcon.Music, "3/5");
        ToonUiKit.SpeechBalloon(new Rectangle(850f, 306f, 400f, 96f), new Vector2(900f, 438f), "Olá! Vamos ler juntos?", 24f);

        SectionTitle("Controles touch e botões de ação", 40f, 452f);
        for (var i = 0; i < Controls.Length; i++)
        {
            var center = new Vector2(130f + (i * 204f), 570f);
            var boing = _pressAge[i] >= 0f ? CartoonMotion.ElasticSettle(_pressAge[i]) : 0f;
            if (ToonUiKit.RoundButton(center, 64f, Controls[i].Style, Controls[i].Icon, Time + (i * 0.37f), boing: boing, motionAmplitude: profile.MotionAmplitude))
            {
                _pressAge[i] = 0f;
                ControlClicks++;
                Services.Sfx.Play(SfxId.Pop);
            }
        }
    }

    private void DrawCastBust(string key, Vector2 c, float r)
    {
        var t = Time;
        switch (key)
        {
            case "lala":
                MascotRenderer.Draw(c + new Vector2(0f, r * 0.55f), r / 80f, MascotMood.Happy, t);
                break;
            case "lucas":
                CastRenderer.DrawLucasExplorador(c + new Vector2(0f, r * 0.55f), r / 45f, t, expression: 1);
                break;
            case "bia":
                CastRenderer.DrawBiaContadora(c + new Vector2(0f, r * 0.55f), r / 45f, t, expression: 1);
                break;
            default:
                CastRenderer.DrawTicoTucano(c + new Vector2(-r * 0.15f, r * 0.5f), r / 45f, t);
                break;
        }
    }

    // ───────────────────────────── Aba 2: Movimento cartum ─────────────────────────────

    private void DrawMotionTab(ToonRenderProfile profile)
    {
        var amp = profile.MotionAmplitude;

        // (a) Squash & stretch: "em dois" (12/s) × contínuo (60 qps)
        var a = new Rectangle(32f, 96f, 596f, 280f);
        ToonUiKit.WoodPanel(a);
        SectionTitle("Squash & stretch: em dois × contínuo", a.X + 28f, a.Y + 26f);
        var ground = a.Y + a.Height - 62f;
        Raylib.DrawLineEx(new Vector2(a.X + 40f, ground), new Vector2(a.X + a.Width - 40f, ground), 4f, ToonPalette.Ink);
        DrawBouncingBall(new Vector2(a.X + 170f, ground), CartoonMotion.QuantizeTime(Time, CartoonMotion.OnTwos), amp, ToonPalette.ActionTeal);
        DrawBouncingBall(new Vector2(a.X + 420f, ground), Time, amp, ToonPalette.ActionGreen);
        Text.DrawCentered("12 desenhos/s", new Vector2(a.X + 170f, ground + 24f), 16f, Theme.Text, bold: true);
        Text.DrawCentered("60 qps", new Vector2(a.X + 420f, ground + 24f), 16f, Theme.Text, bold: true);

        // (b) Antecipação → ação → exagero → acomodação
        var b = new Rectangle(652f, 96f, 596f, 280f);
        ToonUiKit.WoodPanel(b);
        SectionTitle("Antecipação, ação e exagero", b.X + 28f, b.Y + 26f);
        var plot = new Rectangle(b.X + 40f, b.Y + 74f, 300f, 160f);
        Raylib.DrawRectangleLinesEx(plot, 2f, ToonPalette.WoodRim);
        var prev = Vector2.Zero;
        for (var i = 0; i <= 64; i++)
        {
            var t = i / 64f;
            var y = CartoonMotion.AnticipateOvershoot(t);
            var p = new Vector2(plot.X + (t * plot.Width), plot.Y + plot.Height - 24f - (y * (plot.Height - 48f)));
            if (i > 0)
                Raylib.DrawLineEx(prev, p, 3f, ToonPalette.Ink);
            prev = p;
        }

        var cycle = (Time % 1.8f) / 1.8f;
        var hop = CartoonMotion.AnticipateOvershoot(Math.Clamp(cycle * 1.25f, 0f, 1f)) * amp;
        var marker = new Vector2(plot.X + (Math.Clamp(cycle * 1.25f, 0f, 1f) * plot.Width), plot.Y + plot.Height - 24f - (hop * (plot.Height - 48f)));
        Raylib.DrawCircleV(marker, 7f, ToonPalette.ActionTeal);
        var starBase = new Vector2(b.X + 460f, b.Y + 230f);
        ToonShapes.DropShadow(starBase + new Vector2(0f, 12f), 34f, 8f);
        ToonShapes.InkStar(starBase - new Vector2(0f, hop * 120f), 34f, ToonPalette.Star, hop * 14f);

        // (c) Linha fervendo (boil) a 12 passos/s
        var c = new Rectangle(32f, 396f, 596f, 282f);
        ToonUiKit.WoodPanel(c);
        SectionTitle("Linha fervendo (boil)", c.X + 28f, c.Y + 26f);
        var step = CartoonMotion.DrawingStep(Time, CartoonMotion.OnTwos);
        float[] amplitudes = [0f, 1.2f, 2.6f];
        string[] labels = ["estável", "sutil", "forte"];
        for (var i = 0; i < amplitudes.Length; i++)
        {
            var center = new Vector2(c.X + 120f + (i * 180f), c.Y + 150f);
            Raylib.DrawCircleV(center, 52f, ToonPalette.CreamFace);
            var boil = profile.InkBoil ? amplitudes[i] : 0f;
            ToonShapes.BoilCircleOutline(center, 52f, 5f, ToonPalette.Ink, 40 + i, step, boil);
            Text.DrawCentered(labels[i], new Vector2(center.X, center.Y + 84f), 17f, Theme.Text, bold: true);
        }

        if (!profile.InkBoil)
            Text.DrawCentered("desligada neste tier ou no modo conforto", new Vector2(c.X + (c.Width / 2f), c.Y + 62f), 15f, Theme.TextSoft);

        // (d) Íris + modo conforto
        var d = new Rectangle(652f, 396f, 596f, 282f);
        ToonUiKit.WoodPanel(d);
        SectionTitle("Transição de íris e modo conforto", d.X + 28f, d.Y + 26f);
        if (ToonUiKit.LabelButton(new Rectangle(d.X + 40f, d.Y + 78f, 250f, 96f), "Testar íris", ToonButtonStyle.ActionTeal, Time, motionAmplitude: amp))
        {
            Services.Sfx.Play(SfxId.Whoosh);
            StartIrisDemo();
        }

        if (ToonUiKit.LabelButton(new Rectangle(d.X + 306f, d.Y + 78f, 262f, 96f), ComfortMode ? "Conforto ligado" : "Conforto desligado", ComfortMode ? ToonButtonStyle.ActionGreen : ToonButtonStyle.Wood, Time, fontSize: 19f, motionAmplitude: amp))
        {
            Services.Sfx.Play(SfxId.Click);
            ToggleComfort();
        }

        Text.Draw("Conforto: sem tremor, sem linha fervendo,", d.X + 40f, d.Y + 196f, 16f, Theme.Text);
        Text.Draw("movimento reduzido. Leitura nunca muda.", d.X + 40f, d.Y + 220f, 16f, Theme.Text);
    }

    private static void DrawBouncingBall(Vector2 groundPoint, float time, float amplitude, Color fill)
    {
        const float period = 1.1f;
        const float radius = 30f;
        var t = (time % period) / period;
        var height = CartoonMotion.HopArc(t) * 92f * amplitude;
        const float contact = 0.08f;
        float stretch;
        if (t < contact || t > 1f - contact)
        {
            var edge = MathF.Min(t, 1f - t) / contact;
            stretch = -0.38f * (1f - edge);
        }
        else
        {
            stretch = 0.28f * MathF.Abs(1f - (2f * t));
        }

        var scale = CartoonMotion.SquashStretch(stretch * amplitude);
        var rx = radius * scale.X;
        var ry = radius * scale.Y;
        var center = groundPoint - new Vector2(0f, height + ry);
        ToonShapes.DropShadow(groundPoint + new Vector2(0f, 2f), radius * (1.1f - (height / 200f)), 6f);
        Raylib.DrawEllipseV(center, rx, ry, ToonPalette.Ink);
        Raylib.DrawEllipseV(center, rx - 3.5f, ry - 3.5f, fill);
        ToonShapes.Highlight(center + new Vector2(-rx * 0.3f, -ry * 0.35f), rx * 0.3f, ry * 0.16f);
    }

    // ───────────────────────────── Aba 3: Paleta medida e matriz de tiers ─────────────────────────────

    private static void DrawPaletteAndTiersTab(ToonRenderProfile active)
    {
        var left = new Rectangle(32f, 96f, 640f, 582f);
        ToonUiKit.WoodPanel(left);
        SectionTitle("Paleta canônica (amostrada das pranchas)", left.X + 28f, left.Y + 26f);

        var tokens = ToonPaletteTokens.All;
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            var col = i % 2;
            var row = i / 2;
            var x = left.X + 34f + (col * 296f);
            var y = left.Y + 66f + (row * 40.5f);
            ToonShapes.InkRoundedRect(new Rectangle(x, y, 44f, 32f), 0.3f, Theme.Hex(token.Rgb), 2.5f);
            var label = string.Create(CultureInfo.InvariantCulture, $"{token.Key}  #{token.Rgb:X6}");
            Text.Draw(label, x + 54f, y + 7f, 15f, Theme.Text);
        }

        var right = new Rectangle(696f, 96f, 552f, 360f);
        ToonUiKit.WoodPanel(right);
        SectionTitle("Matriz de tiers Toon 2D", right.X + 28f, right.Y + 26f);
        string[] header = ["Tier", "Atlas", "Pers.", "Plx", "Part.", "Extras"];
        float[] colX = [0f, 150f, 222f, 290f, 344f, 418f];
        for (var h = 0; h < header.Length; h++)
            Text.Draw(header[h], right.X + 30f + colX[h], right.Y + 66f, 15f, Theme.TextSoft, bold: true);

        var profiles = ToonRenderProfiles.All;
        for (var i = 0; i < profiles.Count; i++)
        {
            var p = profiles[i];
            var y = right.Y + 96f + (i * 58f);
            if (p.Tier == active.Tier)
                ToonShapes.InkRoundedRect(new Rectangle(right.X + 18f, y - 10f, right.Width - 36f, 50f), 0.4f, ToonPalette.ActionGreen.Lighten(0.45f), 2.5f);

            var extras = (p.InkBoil ? "B " : string.Empty) + (p.PaperGrain ? "P " : string.Empty) + (p.FilmGrainAndVignette ? "G " : string.Empty) + (p.Lighting2D ? "L" : string.Empty);
            string[] cells =
            [
                string.Create(CultureInfo.InvariantCulture, $"T{(int)p.Tier} {p.DisplayName}"),
                string.Create(CultureInfo.InvariantCulture, $"{p.AtlasScale:0.#}x"),
                string.Create(CultureInfo.InvariantCulture, $"{p.CharacterFps}/s"),
                p.ParallaxLayers.ToString(CultureInfo.InvariantCulture),
                p.MaxParticles.ToString(CultureInfo.InvariantCulture),
                extras.Length == 0 ? "—" : extras.Trim(),
            ];
            for (var cIdx = 0; cIdx < cells.Length; cIdx++)
                Text.Draw(cells[cIdx], right.X + 30f + colX[cIdx], y, 15f, Theme.Text, bold: cIdx == 0);
        }

        Text.Draw("B linha fervendo • P papel • G grão e vinheta • L luz 2D", right.X + 30f, right.Y + right.Height - 46f, 13f, Theme.TextSoft);

        var bottom = new Rectangle(696f, 470f, 552f, 208f);
        ToonUiKit.WoodPanel(bottom);
        SectionTitle("Contraste (WCAG 2.1)", bottom.X + 28f, bottom.Y + 26f);
        DrawContrastRow(bottom, 0, "Tinta × creme de leitura", ToonPaletteTokens.Ink.Rgb, ToonPaletteTokens.ReadBackground.Rgb, AccessibilityContrastAudit.WcagAaaNormalTextMin);
        DrawContrastRow(bottom, 1, "Texto × verde de ação", ToonPaletteTokens.ReadText.Rgb, ToonPaletteTokens.ActionGreen.Rgb, AccessibilityContrastAudit.WcagAaNormalTextMin);
        DrawContrastRow(bottom, 2, "Texto grande × azul de ação", ToonPaletteTokens.ReadText.Rgb, ToonPaletteTokens.ActionTeal.Rgb, AccessibilityContrastAudit.WcagAaNormalTextMin);
        DrawContrastRow(bottom, 3, "Ícone × face creme", ToonPaletteTokens.IconBrown.Rgb, ToonPaletteTokens.CreamFace.Rgb, 3.0);
    }

    private static void DrawContrastRow(Rectangle panel, int row, string label, uint fg, uint bg, double minimum)
    {
        var ratio = AccessibilityContrastAudit.ContrastRatio(fg, bg);
        var y = panel.Y + 64f + (row * 30f);
        Raylib.DrawRectangleRounded(new Rectangle(panel.X + 30f, y - 2f, 38f, 24f), 0.3f, 8, Theme.Hex(bg));
        Text.Draw("Aa", panel.X + 36f, y + 1f, 15f, Theme.Hex(fg), bold: true);
        var verdict = ratio >= minimum ? "ok" : "FALHA";
        var text = string.Create(CultureInfo.InvariantCulture, $"{label}: {ratio:0.0}:1 (mín. {minimum:0.0}) {verdict}");
        Text.Draw(text, panel.X + 80f, y + 1f, 15f, ratio >= minimum ? Theme.Text : Theme.Red);
    }
}
