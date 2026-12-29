using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>Ações retornadas pela barra superior de lição em madeira (<see cref="LessonHudKit.DrawSessionTopBar"/>).</summary>
public readonly record struct LessonTopBarActions(bool BackClicked, bool VoiceToggled, bool MusicToggled);

/// <summary>Ações retornadas pela barra de instrução em Zona A (<see cref="LessonHudKit.DrawInstructionBar"/>).</summary>
public readonly record struct LessonInstructionActions(bool SpeakerClicked, bool HintClicked);

/// <summary>
/// Moldura comum das lições e minijogos no padrão <b>Toon 2D (<c>PR-G1…G3</c> + <see cref="ToonZoneA"/>)</b>
/// (Micro-Fase B.3 / T-GDD Parte 2 B.3):
/// <list type="bullet">
///   <item>Barra superior em madeira quente (<c>y: 0..74</c>), sem cronômetro, com <see cref="ToonUiKit.PillCounter"/> de estrelas.</item>
///   <item>Barra de instrução em <b>Zona A</b> (<c>#FBF5E6</c> / <c>#2B2B2B</c> Lexend 1.0×), botão de áudio infantil e botão <c>"Dica"</c>.</item>
///   <item>Moldura cênica de palco e painéis de leitura com contorno sépia <see cref="ToonPalette.Ink"/>.</item>
/// </list>
/// </summary>
public static class LessonHudKit
{
    private static readonly string[] StarLabels = ["0/3", "1/3", "2/3", "3/3"];

    private static readonly CachedText<(int Current, int Total)> ChallengeLabel = new(static k =>
        string.Create(CultureInfo.InvariantCulture, $"Desafio {k.Current} de {k.Total}"));

    /// <summary>Altura máxima fixa da barra superior para nunca sobrepor a barra de instrução (<c>y: 84+</c>).</summary>
    public const int TopBarHeightPx = 74;

    /// <summary>
    /// Desenha a barra superior de sessão em madeira (<c>PR-G3</c>, <c>y: 0..74</c>): botão voltar, placa da fase,
    /// barra de progresso sem relógio (<c>Desafio X de Y</c>), contador <c>PillCounter</c> de estrelas e controles de voz/música.
    /// </summary>
    public static LessonTopBarActions DrawSessionTopBar(
        string stageTitle,
        int currentChallenge,
        int totalChallenges,
        int earnedStars,
        bool speechEnabled,
        bool musicEnabled,
        bool interactive,
        float time,
        float motionAmplitude)
    {
        if (!Raylib.IsWindowReady())
            return default;

        DrawWoodenTopBarBacking();

        // Botão circular Voltar em madeira (PR-G3) — área sensível contida dentro da barra (x: 4..76, sem invadir stagePill em x=84)
        var backClicked = ToonUiKit.RoundButton(
            new Vector2(40f, 37f),
            24f,
            ToonButtonStyle.Wood,
            ToonIcon.ArrowLeft,
            time,
            enabled: interactive,
            motionAmplitude: motionAmplitude,
            maxHitRadius: 36f);

        // Placa da ilha / fase em creme quente
        var stagePill = new Rectangle(84f, 15f, 272f, 44f);
        ToonShapes.InkRoundedRect(stagePill, 0.48f, ToonPalette.ReadBackground, 2.2f);
        Text.DrawInRect(stageTitle, stagePill, 17f, ToonPalette.ReadText, bold: true);

        // Barra de progresso amigável (ZERO cronômetro — invariante de dislexia!)
        var total = Math.Max(1, totalChallenges);
        var current = Math.Clamp(currentChallenge, 1, total);
        var progress = Math.Clamp((current - 1) / (float)total, 0f, 1f);
        DrawDyslexiaSafeProgressBar(
            new Rectangle(370f, 16f, 408f, 42f),
            progress,
            ChallengeLabel.For((current, total)));

        // Contador em pílula de estrelas (PR-G3: PillCounter!)
        ToonUiKit.PillCounter(
            new Vector2(812f, 37f),
            height: 46f,
            width: 118f,
            ToonIcon.Star,
            StarLabels[Math.Clamp(earnedStars, 0, 3)]);

        // Botões rápidos de Voz e Música em pílulas cartum PR-G3 (área de toque ergonômica infantil)
        var vozLabel = speechEnabled ? "Voz: ON" : "Voz: OFF";
        var vozStyle = speechEnabled ? ToonButtonStyle.ActionTeal : ToonButtonStyle.Wood;
        var voiceClicked = ToonUiKit.LabelButton(
            new Rectangle(952f, 15f, 140f, 44f),
            vozLabel,
            vozStyle,
            time,
            enabled: interactive,
            fontSize: 15f,
            motionAmplitude: motionAmplitude,
            ergonomicChildHit: true);

        var musicLabel = musicEnabled ? "Música: ON" : "Música: OFF";
        var musicStyle = musicEnabled ? ToonButtonStyle.ActionTeal : ToonButtonStyle.Wood;
        var musicClicked = ToonUiKit.LabelButton(
            new Rectangle(1102f, 15f, 156f, 44f),
            musicLabel,
            musicStyle,
            time,
            enabled: interactive,
            fontSize: 15f,
            motionAmplitude: motionAmplitude,
            ergonomicChildHit: true);

        return new LessonTopBarActions(backClicked, voiceClicked, musicClicked);
    }

    /// <summary>Desenha a barra superior do diagnóstico inicial (<c>PlacementScene</c>, <c>y: 0..74</c>) sem cronômetro.</summary>
    public static bool DrawPlacementTopBar(
        int currentChallenge,
        int maxChallenges,
        float time,
        float motionAmplitude)
    {
        if (!Raylib.IsWindowReady())
            return false;

        DrawWoodenTopBarBacking();

        var leftBadge = new Rectangle(24f, 15f, 304f, 44f);
        ToonShapes.InkRoundedRect(leftBadge, 0.48f, ToonPalette.ReadBackground, 2.2f);
        Text.DrawInRect("Aventura de Boas-Vindas", leftBadge, 18.5f, ToonPalette.ReadText, bold: true);

        var total = Math.Max(1, maxChallenges);
        var current = Math.Clamp(currentChallenge, 1, total);
        var progress = Math.Clamp((current - 1) / (float)total, 0f, 1f);
        DrawDyslexiaSafeProgressBar(
            new Rectangle(356f, 16f, 548f, 42f),
            progress,
            ChallengeLabel.For((current, total)));

        return ToonUiKit.LabelButton(
            new Rectangle(1022f, 15f, 234f, 44f),
            "Encerrar agora",
            ToonButtonStyle.Wood,
            time,
            fontSize: 16.5f,
            motionAmplitude: motionAmplitude);
    }

    /// <summary>Centro do botão de áudio da barra de instrução.</summary>
    internal static readonly Vector2 InstructionSpeakerCenter = new(154f, 121f);

    /// <summary>Raio ergonômico do botão de áudio na barra de instrução (diâmetro 80 px, sem invadir texto).</summary>
    internal const float InstructionSpeakerHitRadius = 40f;

    /// <summary>Retângulo visual do botão "Dica" na barra de instrução.</summary>
    internal static readonly Rectangle InstructionHintVisualRect = new(1048f, 97f, 108f, 48f);

    /// <summary>Área sensível ergonômica de toque infantil do botão "Dica" (108×64 px, TA-24).</summary>
    internal static Rectangle InstructionHintHitRect => ToonUiKit.HitRect(InstructionHintVisualRect);

    /// <summary>
    /// Barra de instrução comum dos 15 minijogos em <b>Zona A</b> (<c>#FBF5E6</c> / <c>#2B2B2B</c> Lexend 1.0×),
    /// emoldurada em madeira <c>PR-G3</c>, com botão de áudio ergonômico e botão <c>"Dica"</c> (&ge; 96×64 px).
    /// </summary>
    public static LessonInstructionActions DrawInstructionBar(
        string instructionText,
        bool isSpeaking,
        bool speechMuted,
        bool showHintButton,
        bool hintActive,
        bool interactive,
        float time,
        float motionAmplitude)
    {
        if (!Raylib.IsWindowReady())
        {
            var spkKey = UI.KeyboardFocusNav.RegisterCircle(InstructionSpeakerCenter, 28f, enabled: interactive, out _);
            var spkClick = interactive && (spkKey || Input.ClickedInCircle(InstructionSpeakerCenter, InstructionSpeakerHitRadius));
            var hntClick = false;
            if (showHintButton && interactive)
            {
                var hntKey = UI.KeyboardFocusNav.RegisterRect(InstructionHintVisualRect, enabled: true, out _);
                hntClick = hntKey || Input.ClickedIn(InstructionHintHitRect);
            }

            return new LessonInstructionActions(spkClick, hntClick);
        }

        var bar = new Rectangle(110f, 84f, 1060f, 74f);
        var ink = ToonShapes.InkWidth(bar.Height);
        ToonShapes.DropShadow(new Vector2(640f, bar.Y + bar.Height + 3f), bar.Width * 0.46f, 6f, 0.25f);
        if (ReadingCardSkin is { IsValid: true } skin)
        {
            skin.Draw(bar, Color.White);
        }
        else
        {
            ToonShapes.InkRoundedRect(bar, 0.36f, ToonPalette.WoodRim, ink);

            // Superfície interna estritamente Zona A (#FBF5E6) — zero tremor, zero pós-processo!
            var inner = new Rectangle(bar.X + 6f, bar.Y + 6f, bar.Width - 12f, bar.Height - 12f);
            ToonShapes.InkRoundedRect(inner, 0.30f, ToonPalette.ReadBackground, ink * 0.55f);
        }

        // Botão de áudio infantil à esquerda com área ergonômica de toque (diâmetro 80 px, x=114..194, sem invadir textRect)
        var speakerClicked = Widgets.SpeakerButton(
            InstructionSpeakerCenter,
            28f,
            isSpeaking,
            time * motionAmplitude,
            muted: speechMuted,
            hitRadius: InstructionSpeakerHitRadius,
            enabled: interactive);

        var textRect = new Rectangle(196f, 88f, showHintButton ? 842f : 956f, 66f);
        Text.DrawInRect(instructionText, textRect, 23.5f, ToonPalette.ReadText, bold: true);

        var hintClicked = false;
        if (showHintButton && interactive)
        {
            // Alvo visual 108x48 com hit-padding ergonômico 108x64 (y=89..153), sem encolher a Zona A
            var hintStyle = hintActive ? ToonButtonStyle.ActionGreen : ToonButtonStyle.ActionTeal;
            hintClicked = ToonUiKit.LabelButton(
                InstructionHintVisualRect,
                "Dica",
                hintStyle,
                time,
                enabled: interactive,
                fontSize: 19f,
                motionAmplitude: motionAmplitude,
                ergonomicChildHit: true);
        }

        return new LessonInstructionActions(speakerClicked, hintClicked);
    }

    /// <summary>
    /// Desenha uma placa/moldura de leitura em <b>Zona A</b> para prompts dos 15 minijogos (madeira por fora, creme #FBF5E6 por dentro),
    /// com destaque opcional externo em dourado quando a dica está ativa (nunca altera o interior de leitura!).
    /// </summary>
    public static void DrawToonReadingCard(Rectangle rect, bool highlighted = false)
    {
        if (!Raylib.IsWindowReady())
            return;

        if (highlighted)
        {
            var halo = new Rectangle(rect.X - 5f, rect.Y - 5f, rect.Width + 10f, rect.Height + 10f);
            Raylib.DrawRectangleRoundedLinesEx(halo, 0.16f, 16, 4.5f, ToonPalette.Gold);
        }

        if (ReadingCardSkin is { IsValid: true } skin)
            skin.Draw(rect, Color.White);
        else
            ToonUiKit.WoodPanel(rect, readingSurface: true);
    }

    /// <summary>Bloco creme ilustrado da Zona A enquanto há uma lição aberta; nulo usa a placa vetorial.</summary>
    public static NineSliceSprite? ReadingCardSkin { get; set; }

    /// <summary>
    /// Moldura cênica sutil do palco dos 15 minijogos coerente com a ilha (<c>PR-G1 / PR-B1..B5</c>):
    /// cantos botânicos/madeira discretos nos extremos inferiores, mantendo 100% do centro aberto e calmo para leitura.
    /// </summary>
    public static void DrawMinigameStageProps(WorldTheme theme)
    {
        if (!Raylib.IsWindowReady())
            return;

        var ink = ToonPalette.Ink;
        var leafCol = theme switch
        {
            WorldTheme.Arraial => Theme.Hex(0xE89B42),
            WorldTheme.Folclore => Theme.Hex(0x7FA84B),
            WorldTheme.Rio => Theme.Hex(0x4FA38B),
            WorldTheme.Floresta => Theme.Hex(0x4C943E),
            _ => Theme.Hex(0x63A84B),
        };

        // Folhagem/enquadramento suave apenas no canto inferior direito (canto esquerdo pertence à Lalá na placa!)
        var origin = new Vector2(1248f, 708f);
        for (var i = 0; i < 4; i++)
        {
            var deg = -112f - (i * 16f);
            VectorArt.Petal(origin + new Vector2(-i * 14f, 0f), 46f, 13f, deg, ink, 5);
            VectorArt.Petal(origin + new Vector2(-i * 14f, 0f), 41f, 10f, deg, i % 2 == 0 ? leafCol : leafCol.Lighten(0.14f), 5);
        }
    }

    private static void DrawWoodenTopBarBacking()
    {
        // Barra superior em madeira quente com filete dourado e contorno sépia (y: 0..74)
        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, TopBarHeightPx - 3, ToonPalette.WoodFrame);
        Raylib.DrawRectangle(0, 4, VirtualScreen.Width, TopBarHeightPx - 12, ToonPalette.WoodRim);
        Raylib.DrawRectangle(0, TopBarHeightPx - 6, VirtualScreen.Width, 3, ToonPalette.WoodLight);
        Raylib.DrawLineEx(new Vector2(0f, TopBarHeightPx - 1.5f), new Vector2(VirtualScreen.Width, TopBarHeightPx - 1.5f), 3f, ToonPalette.Ink);
    }

    private static void DrawDyslexiaSafeProgressBar(Rectangle rect, float progress01, string label)
    {
        var p = Math.Clamp(progress01, 0f, 1f);
        ToonShapes.InkRoundedRect(rect, 0.55f, ToonPalette.ReadBackground, 2.4f);

        var fillW = MathF.Max(0f, (rect.Width - 10f) * p);
        if (fillW > 8f)
        {
            var fillRect = new Rectangle(rect.X + 5f, rect.Y + 5f, fillW, rect.Height - 10f);
            Raylib.DrawRectangleRounded(fillRect, 0.55f, 10, ToonPalette.ActionGreen);
            Raylib.DrawRectangleRounded(
                new Rectangle(fillRect.X + 6f, fillRect.Y + 3f, MathF.Max(0f, fillRect.Width - 12f), 7f),
                0.5f,
                6,
                Color.White.WithAlpha(0.28f));
        }

        // Texto sempre em tinta escura #2B2B2B sobre fundo creme/verde-claro (nunca branco sobre verde!)
        Text.DrawInRect(label, rect, 17.5f, ToonPalette.ReadText, bold: true);
    }
}
