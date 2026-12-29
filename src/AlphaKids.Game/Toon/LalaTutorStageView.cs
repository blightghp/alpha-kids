using System.Numerics;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>Estilo do poleiro lateral da Lalá nas telas de exercício/tutoria (<c>PR-RIG-LALA</c>, coluna 4 inferior).</summary>
public enum LalaPerchKind : byte
{
    /// <summary>Placa de madeira cravada com inscrição pedagógica curta (Praia / Arraial / Boas-Vindas).</summary>
    WoodenSign = 0,

    /// <summary>Galho tropical lateral com folhinhas cartum (Floresta / Rio / Folclore).</summary>
    TropicalBranch = 1,
}

/// <summary>
/// Componente de Tutoria da <b>Lalá Rig 2D</b> pousada em placa de madeira ou galho lateral
/// (<c>PR-RIG-LALA</c> / Micro-Fase B.3 / T-GDD §4.2 e Parte 2 B.3):
/// <list type="bullet">
///   <item>Aciona <see cref="LalaRigController"/> + <see cref="LalaRig2DRenderer"/> escalonando malha LBS
///         (<c>0 / 40 / 112 / 208</c> vértices) e topete XPBD (<c>0-baked / 4 / 6 / 8</c>) pelo perfil ativo.</item>
///   <item>Sincroniza as <b>6 expressões canônicas</b> com os 3 níveis de andaime pedagógico
///         (<c>1º erro → Dúvida Gentil</c> com bússola aberta; <c>dica / 2º–3º erro → Incentivo</c> com 2-Bone IK;
///         <c>acerto → Vitória!</c> com estrelas; <c>narração → Falando</c> com lip-sync <c>0°..22°</c>).</item>
///   <item>Aponta a asa via <b>2-Bone IK analítico</b> para vogais/sílabas ativas com <i>clamp</i> rigoroso
///         fora da Zona A (<see cref="LalaRect2D"/>), sem jamais cobrir texto de leitura.</item>
///   <item>Renderiza o balão de retorno em <see cref="ToonZoneA.SpeechBalloon"/> (<c>#FBF5E6</c> / <c>#2B2B2B</c> Lexend 1.0×).</item>
///   <item>Com a arte local presente (<see cref="UseTexturedGuides"/>), a guia da voz escolhida é desenhada pelo rig
///         texturizado (<see cref="CharacterRigActor"/>): Lalá e Lucas; sem ela, o desenho vetorial.</item>
/// </list>
/// </summary>
public sealed class LalaTutorStageView
{
    /// <summary>Área central padrão protegida da Zona A nos minijogos de leitura (Lalá nunca invade este retângulo).</summary>
    public static readonly LalaRect2D DefaultReadingZoneA = new(195f, 172f, 890f, 415f);

    // Placa pintada do poleiro (a mesma da tela inicial), medidas em px lógicos do desenho a partir do pivô
    private const float SignArtHeadroom = 237f;
    private static readonly Vector2 SignFaceOffset = new(-4f, 37f);
    private static readonly Rectangle SignBoardCrop = new(72f, 104f, 156f, 80f); // só a tábua, sem o galho

    private readonly LalaRigController _rig = new();
    private GameServices? _services;
    private CharacterRigActor? _textured;
    private string? _texturedId;
    private ToonAtlas? _signAtlas;
    private ToonSprite _sign;
    private Vector2 _guideFeet;
    private bool _calm;
    private float _guideHeight = 90f;

    public LalaRigController Rig => _rig;
    public LalaExpression ActiveExpression => _rig.VisualState.Expression;
    public LalaPerchKind ActivePerch { get; private set; } = LalaPerchKind.WoodenSign;
    public string ActivePlaqueText { get; private set; } = "sílabas";
    public Vector2 PerchRootPosition { get; private set; } = new(90f, 654f);
    public Vector2? ActivePointTarget { get; private set; }

    /// <summary>
    /// Chão do cartão em telas em que o guia fica no meio (colocação, desafio): a placa ganha um mourão até ele, e os
    /// guias humanos ficam de pé ali. <c>null</c>: guia no canto inferior, placa presa ao tronco da borda.
    /// </summary>
    public float? PerchGroundY { get; set; }

    /// <summary>Guia texturizada pronta para desenhar; <c>null</c> quando vale o desenho vetorial.</summary>
    public CharacterRigActor? TexturedGuide => _textured is { IsDrawable: true } ? _textured : null;

    /// <summary>Altura em px da guia texturizada para a escala do poleiro.</summary>
    public static float GuideHeight(VoicePersona persona, float scale) =>
        (persona == VoicePersona.LalaJovem ? 66f : 90f) * scale;

    /// <summary>Liga os guias texturizados locais; sem isso (ou sem a arte) o desenho é sempre vetorial.</summary>
    public void UseTexturedGuides(GameServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
    }

    /// <summary>Seleciona placa de madeira ou galho tropical coerente com o bioma da ilha.</summary>
    public static LalaPerchKind ResolvePerchForTheme(WorldTheme theme) => theme switch
    {
        WorldTheme.Floresta or WorldTheme.Rio or WorldTheme.Folclore => LalaPerchKind.TropicalBranch,
        _ => LalaPerchKind.WoodenSign,
    };

    /// <summary>Rótulo curto gravado na placa de madeira conforme o tipo de exercício (PR-RIG-LALA).</summary>
    public static string ResolvePlaqueLabel(ExerciseType type) => type switch
    {
        ExerciseType.LetterSound or ExerciseType.LetterTrace or ExerciseType.MirrorLetters => "letras",
        ExerciseType.SyllableHunt or ExerciseType.SyllableCount or ExerciseType.SyllableCloze => "sílabas",
        ExerciseType.Rhyme => "rimas",
        ExerciseType.PhonemeBlend => "sons",
        ExerciseType.SentenceRead or ExerciseType.SentenceBuild or ExerciseType.RiddleRead => "frases",
        _ => "palavras",
    };

    /// <summary>
    /// Mapeia o estado pedagógico da lição (3 níveis de dica + narração + acerto) para as 6 expressões canônicas da Lalá
    /// sem qualquer punição no erro (T-GDD §4.4).
    /// </summary>
    public static LalaExpression MapPedagogicalExpression(
        MascotMood mood,
        int errorCount,
        bool hintActive,
        bool isCompleting,
        bool revealedAnswer,
        bool isSpeaking,
        float speechAmplitude)
    {
        if (isCompleting && !revealedAnswer)
            return LalaExpression.Victory;

        if (mood is MascotMood.Celebrating or MascotMood.Happy)
            return LalaExpression.Victory;

        if (hintActive || errorCount >= 2 || revealedAnswer || mood == MascotMood.Encouraging)
            return LalaExpression.Encouraging;

        if (errorCount == 1 || mood == MascotMood.Thinking)
            return LalaExpression.GentleDoubt;

        if (isSpeaking || speechAmplitude > 0.06f || mood == MascotMood.Talking)
            return LalaExpression.Speaking;

        return LalaExpression.Neutral;
    }

    /// <summary>Avança o rig 2D da Lalá na tutoria (0 B alocados por quadro).</summary>
    public void Update(
        float dt,
        Vector2 perchAnchor,
        float scale,
        WorldTheme theme,
        LalaExpression expression,
        float speechAmplitude,
        GraphicsQualityProfile profile,
        Vector2? pointTargetWorld = null,
        LalaRect2D? protectedZoneA = null,
        string? plaqueLabel = null,
        int facingDir = 1,
        VoicePersona persona = VoicePersona.LalaJovem)
    {
        ArgumentNullException.ThrowIfNull(profile);

        _calm = profile.VisualComfortModeActive;
        PerchRootPosition = perchAnchor;
        ActivePerch = ResolvePerchForTheme(theme);
        if (!string.IsNullOrEmpty(plaqueLabel))
            ActivePlaqueText = plaqueLabel;

        // Só estende o braço via 2-Bone IK quando há alvo ativo de dica/apontamento e não está celebrando/em dúvida
        var effectiveTarget = expression is LalaExpression.Encouraging or LalaExpression.Speaking or LalaExpression.Neutral
            ? pointTargetWorld
            : null;
        ActivePointTarget = effectiveTarget;

        var input = new LalaRigStepInput(
            RootPosition: perchAnchor,
            Velocity: Vector2.Zero,
            Scale: scale,
            FacingDir: facingDir,
            Expression: expression,
            PoseMode: LalaPoseMode.TutorPerched,
            SpeechAmplitude: speechAmplitude,
            WingPointTargetWorld: effectiveTarget,
            ProtectedZoneA: protectedZoneA,
            UseLeftWingForPointing: facingDir < 0);

        _rig.Step(dt, in input, profile);
        UpdateTexturedGuide(dt, persona, perchAnchor, scale, facingDir, expression, speechAmplitude, protectedZoneA, profile);
    }

    private void UpdateTexturedGuide(
        float dt,
        VoicePersona persona,
        Vector2 feet,
        float scale,
        int facingDir,
        LalaExpression expression,
        float speechAmplitude,
        LalaRect2D? protectedZoneA,
        GraphicsQualityProfile profile)
    {
        if (_services is null)
            return;

        var id = CharacterRigCatalog.CharacterIdFor(persona);
        if (!string.Equals(id, _texturedId, StringComparison.Ordinal))
        {
            _texturedId = id;
            _textured = CharacterRigActor.TryCreate(_services, id);
        }

        _guideHeight = GuideHeight(persona, scale);
        _guideFeet = persona != VoicePersona.LalaJovem && PerchGroundY is { } ground ? new Vector2(feet.X, ground) : feet;
        _textured?.Update(
            dt, _guideFeet, _guideHeight, facingDir, expression, ActivePointTarget, speechAmplitude, protectedZoneA, profile);
    }

    /// <summary>
    /// Desenha o poleiro lateral (placa de madeira ou galho), o guia ativo (Lalá Rig 2D por padrão, ou Lucas/Bia
    /// quando selecionados na voz) e o balão de fala em <see cref="ToonZoneA"/> (<c>#FBF5E6</c> / <c>#2B2B2B</c>).
    /// </summary>
    public void Draw(
        VoicePersona persona,
        MascotMood legacyMood,
        float time,
        float speechAmplitude,
        string? feedbackBanner,
        bool highlightBanner = false,
        Rectangle? customBalloonRect = null)
    {
        if (!Raylib.IsWindowReady())
            return;

        var textured = TexturedGuide is { } ready
            && string.Equals(ready.CharacterId, CharacterRigCatalog.CharacterIdFor(persona), StringComparison.Ordinal)
                ? ready
                : null;

        // 1) Apoio do guia: a ave pousa na placa (ou galho); Lucas e Bia ficam de pé no chão, com sombra
        var standing = textured is not null && persona != VoicePersona.LalaJovem;
        if (standing)
        {
            var rig = textured!.Rig;
            GroundShadow.Draw(_guideFeet, _guideHeight * (rig.RestMax.X - rig.RestMin.X) / rig.RestHeight, rig.CartoonLift);
        }
        else if (textured is null || !TryDrawPaintedSign(textured, PerchRootPosition, _guideHeight, ActivePlaqueText))
        {
            DrawPerchSupport(PerchRootPosition, _rig.Skeleton.Scale, ActivePerch, ActivePlaqueText);
        }

        // 2) Guia animado: a arte texturizada quando pronta, senão o desenho vetorial
        if (textured is not null)
        {
            textured.Draw();
            if (standing && PerchGroundY is null)
                DrawNameTag(_guideFeet, ActivePlaqueText);
        }
        else if (persona == VoicePersona.LalaJovem)
        {
            LalaRig2DRenderer.Draw(_rig, drawGroundShadow: false, calm: _calm);
        }
        else
        {
            // Mantém compatibilidade integral com personas de voz Lucas e Bia pousados sobre a mesma placa
            var companionCenter = PerchRootPosition + new Vector2(0f, -34f * (_rig.Skeleton.Scale * 0.65f));
            CompanionRenderer.DrawActiveGuide(
                persona,
                companionCenter,
                0.76f,
                legacyMood,
                _calm ? 0f : time, // desenho vetorial de Lucas e Bia parado no Conforto
                flipX: _rig.Skeleton.FacingDir < 0,
                pointTarget: ActivePointTarget,
                speechAmplitude: speechAmplitude);
        }

        // 3) Balão de retorno em Zona A (creme #FBF5E6, tinta #2B2B2B, Lexend 1.0×, zero tremor!)
        if (!string.IsNullOrWhiteSpace(feedbackBanner))
        {
            var fontSize = feedbackBanner.Length > 58 ? 18.5f : 22f;
            var balloon = customBalloonRect ?? ToonZoneA.FitBalloon(new Rectangle(178f, 622f, 624f, 68f), feedbackBanner, fontSize);
            var tailTip = new Vector2(PerchRootPosition.X + 42f, PerchRootPosition.Y - 38f);

            if (highlightBanner)
            {
                var halo = new Rectangle(balloon.X - 4f, balloon.Y - 4f, balloon.Width + 8f, balloon.Height + 8f);
                Raylib.DrawRectangleRoundedLinesEx(halo, 0.52f, 16, 3.5f, ToonPalette.Gold);
            }

            ToonZoneA.SpeechBalloon(balloon, tailTip, feedbackBanner, fontSize: fontSize);
        }
    }

    // Placa pintada sob a ave: com o tronco quando o poleiro fica na borda; no meio da tela, tábua sobre um mourão
    private bool TryDrawPaintedSign(CharacterRigActor guide, Vector2 root, float guideHeight, string text)
    {
        if (_services is null || !_services.ToonAtlases.TryGetAtlas(guide.Rig.Document.AtlasContext, out var atlas))
            return false;

        if (!ReferenceEquals(atlas, _signAtlas))
        {
            _signAtlas = atlas;
            _sign = atlas.TryGetRegion(guide.Rig.Document.PerchRegionId, out var region) ? atlas.Sprite(region) : default;
        }

        if (_sign.IsEmpty)
            return false;

        var s = Math.Clamp(guideHeight / SignArtHeadroom * 1.35f, 0.45f, 1f);
        if (PerchGroundY is not { } ground && root.X - (_sign.Pivot.X * s) <= 12f)
        {
            _sign.Draw(root, s, 0f, Color.White);
        }
        else
        {
            var bottom = PerchGroundY ?? root.Y + (110f * s);
            DrawBoardOnPost(atlas, root, s, bottom);
        }

        // A palavra cabe na face da tábua, mesmo as longas ("boas-vindas")
        var size = MathF.Max(13f, 30f * s);
        var width = Text.Measure(text, size, bold: true).X;
        var room = 122f * s;
        if (width > room)
            size = MathF.Max(11f, size * room / width);

        Text.DrawCarved(text, root + (SignFaceOffset * s), size);
        return true;
    }

    private void DrawBoardOnPost(ToonAtlas atlas, Vector2 root, float s, float ground)
    {
        var top = root.Y + (74f * s);
        if (ground > top)
        {
            GroundShadow.Draw(new Vector2(root.X - (7f * s), ground), 110f * s);
            var post = new Rectangle(root.X - (16f * s), top, 18f * s, ground - top);
            ToonShapes.InkRoundedRect(post, 0.2f, Theme.Hex(0x9A6331), 2.2f);
            Raylib.DrawRectangleRec(new Rectangle(post.X + (4f * s), post.Y, 4f * s, post.Height - 3f), Theme.Hex(0xB98046));
        }

        var draw = _sign.ComputeDraw(root, s, 0f);
        if (!draw.IsVisible || !atlas.TryGetPageTexture(draw.Page, out var texture))
            return;

        var logical = _sign.LogicalSize;
        var ratio = new Vector2(draw.Source.Width / logical.X, draw.Source.Height / logical.Y);
        var source = new Rectangle(
            draw.Source.X + (SignBoardCrop.X * ratio.X), draw.Source.Y + (SignBoardCrop.Y * ratio.Y),
            SignBoardCrop.Width * ratio.X, SignBoardCrop.Height * ratio.Y);
        var topLeft = root - (_sign.Pivot * s) + (new Vector2(SignBoardCrop.X, SignBoardCrop.Y) * s);
        var destination = new Rectangle(topLeft.X, topLeft.Y, SignBoardCrop.Width * s, SignBoardCrop.Height * s);
        Raylib.DrawTexturePro(texture, source, destination, Vector2.Zero, 0f, Color.White);
    }

    // Plaquinha com a palavra-guia aos pés de Lucas e Bia
    private static void DrawNameTag(Vector2 feet, string text)
    {
        var tag = new Rectangle(feet.X - 48f, feet.Y + 12f, 96f, 30f);
        if (tag.Y + tag.Height > VirtualScreen.Height - 2f)
            return;

        ToonShapes.InkRoundedRect(tag, 0.3f, ToonPalette.WoodFrame, 2.2f);
        Text.DrawCentered(text, new Vector2(feet.X, tag.Y + (tag.Height * 0.5f)), 15f, ToonPalette.ReadBackground, bold: true);
    }

    private static void DrawPerchSupport(Vector2 root, float rigScale, LalaPerchKind kind, string plaqueText)
    {
        var ink = ToonPalette.Ink;
        var s = Math.Clamp(rigScale * 0.56f, 0.65f, 1.35f);

        if (kind == LalaPerchKind.TropicalBranch)
        {
            // Galho tropical com 3 folhinhas: o topo passa sob os pés e só alcança a borda quando o poleiro está perto dela
            var leftX = root.X - (150f * s) <= 0f ? -6f : root.X - (98f * s);
            var leftEdge = new Vector2(leftX, root.Y + (30f * s));
            var rightTip = new Vector2(root.X + (56f * s), root.Y + (5f * s));
            var mid = new Vector2(root.X - (10f * s), root.Y + (10f * s));

            VectorArt.BezierCurve(leftEdge, mid, rightTip, 20f * s, ink, 10);
            VectorArt.BezierCurve(leftEdge, mid, rightTip, 14f * s, Theme.Hex(0x8C5932), 10);
            VectorArt.BezierCurve(leftEdge + new Vector2(0f, -3f * s), mid + new Vector2(0f, -3f * s), rightTip + new Vector2(0f, -2f * s), 5f * s, Theme.Hex(0xB67D46), 8);

            // Folhinhas tropicais saindo da ponta do galho
            VectorArt.Petal(rightTip + new Vector2(-4f * s, 2f * s), 26f * s, 9f * s, -22f, ink, 5);
            VectorArt.Petal(rightTip + new Vector2(-4f * s, 2f * s), 22f * s, 6.8f * s, -22f, Theme.Hex(0x529940), 5);
            VectorArt.Petal(rightTip + new Vector2(-10f * s, 6f * s), 22f * s, 8f * s, 26f, ink, 5);
            VectorArt.Petal(rightTip + new Vector2(-10f * s, 6f * s), 18f * s, 6f * s, 26f, Theme.Hex(0x6FB84E), 5);

            // Plaqueta discreta pendurada sob o galho
            var tag = new Rectangle(root.X - (46f * s), root.Y + (14f * s), 92f * s, 30f * s);
            ToonShapes.InkRoundedRect(tag, 0.25f, ToonPalette.WoodFrame, 2.2f);
            Text.DrawCentered(plaqueText, new Vector2(tag.X + (tag.Width * 0.5f), tag.Y + (tag.Height * 0.5f)), 14.5f * s, ToonPalette.ReadBackground, bold: true);
            return;
        }

        // Placa de madeira clássica (PR-RIG-LALA coluna 4 inferior: "sílabas")
        var post = new Rectangle(root.X - (10f * s), root.Y + (34f * s), 20f * s, 44f * s);
        ToonShapes.InkRoundedRect(post, 0.2f, Theme.Hex(0x7D4F2B), 2.2f);

        var board = new Rectangle(root.X - (64f * s), root.Y - (1f * s), 128f * s, 46f * s);
        ToonShapes.DropShadow(new Vector2(root.X, board.Y + board.Height + (3f * s)), 54f * s, 6f * s, 0.25f);
        ToonShapes.InkRoundedRect(board, 0.16f, ToonPalette.WoodFrame, 2.6f);

        var inner = new Rectangle(board.X + (6f * s), board.Y + (6f * s), board.Width - (12f * s), board.Height - (12f * s));
        ToonShapes.InkRoundedRect(inner, 0.12f, ToonPalette.WoodLight, 1.5f);

        // Preguinhos nos cantos + palavra-guia em tinta quente legível
        Raylib.DrawCircleV(new Vector2(board.X + (11f * s), board.Y + (11f * s)), 2.2f * s, ink);
        Raylib.DrawCircleV(new Vector2(board.X + board.Width - (11f * s), board.Y + (11f * s)), 2.2f * s, ink);
        Text.DrawCentered(plaqueText, new Vector2(board.X + (board.Width * 0.5f), board.Y + (board.Height * 0.5f)), 18f * s, ToonPalette.ReadText, bold: true);
    }
}
