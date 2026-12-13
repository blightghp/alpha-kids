using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Toon;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Aba 5 do Laboratório Toon 2D (Micro-Fase B.2 — <c>PR-RIG-LALA</c>):
/// inspetor vivo do <see cref="LalaRigController"/> e <see cref="LalaRig2DRenderer"/> com troca interativa
/// das 6 expressões canônicas, 6 ciclos de movimento, 4 perfis de hardware (<c>0 / 40 / 112 / 208</c> vértices e
/// <c>0-baked / 4 / 6 / 8</c> sub-passos XPBD), espelhamento com bússola persistente no tornozelo esquerdo,
/// simulação de lip-sync TTS, rajada de vento no topete e sobreposição de ossos/malha/colisões.
/// Abrir com <c>--scene toon_lab_lala</c>.
/// </summary>
public sealed partial class ToonStyleLabScene
{
    internal const int LalaRigTabIndex = 4;

    private static readonly (LalaExpression Expr, string Label)[] LalaExpressionButtons =
    [
        (LalaExpression.Neutral, "Neutra"),
        (LalaExpression.Victory, "Vitória!"),
        (LalaExpression.GentleDoubt, "Dúvida Gentil"),
        (LalaExpression.Encouraging, "Incentivo"),
        (LalaExpression.Speaking, "Falando"),
        (LalaExpression.ComicStartle, "Susto / Ufa!"),
    ];

    private static readonly (LalaPoseMode Pose, string Label)[] LalaPoseButtons =
    [
        (LalaPoseMode.IdlePerched, "Idle 3/4"),
        (LalaPoseMode.HoverAir, "Idle no Ar"),
        (LalaPoseMode.FastFlight, "Voo 6f"),
        (LalaPoseMode.GlideDive, "Planar"),
        (LalaPoseMode.WorldMapCarry, "Mapa-Múndi"),
        (LalaPoseMode.TutorPerched, "Tutoria"),
    ];

    private static readonly (GraphicsQualityLevel Level, string Label)[] LalaTierButtons =
    [
        (GraphicsQualityLevel.Low, "LOW"),
        (GraphicsQualityLevel.Medium, "MÉDIO"),
        (GraphicsQualityLevel.High, "ALTO"),
        (GraphicsQualityLevel.VeryHigh, "MUITO ALTO"),
    ];

    private readonly LalaRigController _lalaRig = new();
    private LalaExpression _lalaExpression = LalaExpression.Neutral;
    private LalaPoseMode _lalaPose = LalaPoseMode.IdlePerched;
    private GraphicsQualityLevel? _lalaTierOverride;
    private LalaRigDebugFlags _lalaDebugFlags = LalaRigDebugFlags.BonesAndSockets | LalaRigDebugFlags.XpbdCrest;
    private int _lalaFacingDir = 1;
    private bool _lalaSimulatedSpeech;
    private float _lalaWindGustTimer;

    internal LalaRigController LalaRig => _lalaRig;
    internal LalaExpression LalaLabExpression => _lalaExpression;
    internal LalaPoseMode LalaLabPose => _lalaPose;
    internal int LalaLabFacingDir => _lalaFacingDir;
    internal LalaRigDebugFlags LalaLabDebugFlags => _lalaDebugFlags;

    internal void SetLalaLabExpression(LalaExpression expression) => _lalaExpression = expression;
    internal void SetLalaLabPose(LalaPoseMode pose) => _lalaPose = pose;
    internal void FlipLalaLabFacing() => _lalaFacingDir = -_lalaFacingDir;
    internal void SetLalaLabTierOverride(GraphicsQualityLevel? level) => _lalaTierOverride = level;

    private void ResetLalaRigTabState()
    {
        _lalaExpression = LalaExpression.Neutral;
        _lalaPose = LalaPoseMode.IdlePerched;
        _lalaTierOverride = null;
        _lalaDebugFlags = LalaRigDebugFlags.BonesAndSockets | LalaRigDebugFlags.XpbdCrest;
        _lalaFacingDir = 1;
        _lalaSimulatedSpeech = false;
        _lalaWindGustTimer = 0f;
    }

    private GraphicsQualityProfile ResolveLalaLabProfile()
    {
        var baseProfile = _lalaTierOverride is { } forced
            ? GraphicsQualityProfiles.ForLevel(forced)
            : Services.QualityManager.ActiveProfile;
        return ComfortMode ? GraphicsQualityProfiles.ApplyComfortMode(baseProfile) : baseProfile;
    }

    private void UpdateLalaRigTab(float dt)
    {
        if (Input.KeyPressed(KeyboardKey.F))
            FlipLalaLabFacing();
        if (Input.KeyPressed(KeyboardKey.B))
            _lalaDebugFlags ^= LalaRigDebugFlags.BonesAndSockets;
        if (Input.KeyPressed(KeyboardKey.M))
            _lalaDebugFlags ^= LalaRigDebugFlags.MeshWireframe;
        if (Input.KeyPressed(KeyboardKey.H))
            _lalaDebugFlags ^= LalaRigDebugFlags.CollisionVolumes;
        if (Input.KeyPressed(KeyboardKey.S))
            _lalaSimulatedSpeech = !_lalaSimulatedSpeech;
        if (Input.KeyPressed(KeyboardKey.W))
            _lalaWindGustTimer = 1.6f;

        if (_lalaWindGustTimer > 0f)
            _lalaWindGustTimer = MathF.Max(0f, _lalaWindGustTimer - dt);

        var profile = ResolveLalaLabProfile();
        var root = _lalaPose == LalaPoseMode.TutorPerched
            ? new Vector2(560f, 444f)
            : new Vector2(575f, 498f);

        // Velocidade simulada para auditar arrasto do topete XPBD / fallback LOW
        var velocity = Vector2.Zero;
        if (_lalaPose == LalaPoseMode.FastFlight)
            velocity = new Vector2(280f * _lalaFacingDir, MathF.Sin(Time * 4f) * 35f);
        else if (_lalaPose == LalaPoseMode.GlideDive)
            velocity = new Vector2(180f * _lalaFacingDir, 150f);
        else if (_lalaPose == LalaPoseMode.WorldMapCarry)
            velocity = new Vector2(120f * _lalaFacingDir, MathF.Sin(Time * 2.5f) * 20f);
        else if (_lalaWindGustTimer > 0f)
            velocity = new Vector2(260f * _lalaFacingDir, -70f);

        // Amplitude de fala real do serviço TTS OU onda sintética de teste
        var speechAmp = Services.Speech.CurrentSpeechAmplitude;
        if (_lalaSimulatedSpeech || _lalaExpression == LalaExpression.Speaking)
            speechAmp = MathF.Max(speechAmp, 0.25f + (0.65f * MathF.Abs(MathF.Sin(Time * 9.5f))));

        // Em Incentivo ou Tutoria, aponta suavemente para o cartão de sílabas Zona A sem jamais invadi-lo!
        var zoneACard = new LalaRect2D(716f, 250f, 194f, 112f);
        Vector2? pointTarget = null;
        if (_lalaExpression == LalaExpression.Encouraging || _lalaPose == LalaPoseMode.TutorPerched)
            pointTarget = new Vector2(745f, 306f);

        var input = new LalaRigStepInput(
            RootPosition: root,
            Velocity: velocity,
            Scale: 3.85f,
            FacingDir: _lalaFacingDir,
            Expression: _lalaExpression,
            PoseMode: _lalaPose,
            SpeechAmplitude: speechAmp,
            WingPointTargetWorld: pointTarget,
            ProtectedZoneA: zoneACard,
            UseLeftWingForPointing: _lalaFacingDir < 0);

        _lalaRig.Step(dt, in input, profile);
    }

    private void DrawLalaRigTab(ToonRenderProfile toonProfile)
    {
        if (!Raylib.IsWindowReady())
            return;

        var profile = ResolveLalaLabProfile();
        var motionAmp = Math.Clamp(toonProfile.MotionAmplitude, 0f, 1f);

        SectionTitle("Inspeção Rig 2D da Lalá (PR-RIG-LALA • 15 Ossos • LBS • XPBD • 6 Expressões)", 36f, 94f);

        // ── Painel Esquerdo: 6 Expressões + 6 Ciclos de Movimento ──
        var leftPanel = new Rectangle(28f, 126f, 246f, 540f);
        ToonUiKit.WoodPanel(leftPanel, readingSurface: false);
        Text.Draw("6 Expressões Canônicas", leftPanel.X + 26f, leftPanel.Y + 24f, 15.5f, Theme.Text, bold: true);

        for (var i = 0; i < LalaExpressionButtons.Length; i++)
        {
            var (expr, label) = LalaExpressionButtons[i];
            var r = new Rectangle(leftPanel.X + 22f, leftPanel.Y + 48f + (i * 38f), leftPanel.Width - 44f, 33f);
            var style = expr == _lalaExpression ? ToonButtonStyle.ActionGreen : ToonButtonStyle.Wood;
            if (ToonUiKit.LabelButton(r, label, style, Time, fontSize: 15f, motionAmplitude: motionAmp))
            {
                Services.Sfx.Play(SfxId.Click);
                _lalaExpression = expr;
            }
        }

        Text.Draw("Ciclos / Cenários", leftPanel.X + 26f, leftPanel.Y + 286f, 15.5f, Theme.Text, bold: true);
        for (var i = 0; i < LalaPoseButtons.Length; i++)
        {
            var (pose, label) = LalaPoseButtons[i];
            var col = i % 2;
            var row = i / 2;
            var r = new Rectangle(leftPanel.X + 22f + (col * 103f), leftPanel.Y + 312f + (row * 40f), 99f, 34f);
            var style = pose == _lalaPose ? ToonButtonStyle.ActionTeal : ToonButtonStyle.Wood;
            if (ToonUiKit.LabelButton(r, label, style, Time, fontSize: 13f, motionAmplitude: motionAmp))
            {
                Services.Sfx.Play(SfxId.Click);
                _lalaPose = pose;
            }
        }

        // Botões rápidos de espelhamento, fala e vento
        var flipBtn = new Rectangle(leftPanel.X + 22f, leftPanel.Y + 440f, 99f, 34f);
        if (ToonUiKit.LabelButton(flipBtn, _lalaFacingDir > 0 ? "Olhar: Dir" : "Olhar: Esq", ToonButtonStyle.Wood, Time, fontSize: 13f, motionAmplitude: motionAmp))
        {
            Services.Sfx.Play(SfxId.Click);
            FlipLalaLabFacing();
        }

        var windBtn = new Rectangle(leftPanel.X + 125f, leftPanel.Y + 440f, 99f, 34f);
        if (ToonUiKit.LabelButton(windBtn, "Vento [W]", _lalaWindGustTimer > 0f ? ToonButtonStyle.ActionGreen : ToonButtonStyle.Wood, Time, fontSize: 13f, motionAmplitude: motionAmp))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            _lalaWindGustTimer = 1.6f;
        }

        var speechBtn = new Rectangle(leftPanel.X + 22f, leftPanel.Y + 480f, leftPanel.Width - 44f, 34f);
        if (ToonUiKit.LabelButton(speechBtn, _lalaSimulatedSpeech ? "Lip-Sync TTS: ON [S]" : "Lip-Sync TTS: OFF [S]", _lalaSimulatedSpeech ? ToonButtonStyle.ActionTeal : ToonButtonStyle.Wood, Time, fontSize: 14f, motionAmplitude: motionAmp))
        {
            Services.Sfx.Play(SfxId.Click);
            _lalaSimulatedSpeech = !_lalaSimulatedSpeech;
        }

        // ── Palco Central (Grade 1,5 blocos + Placa de Tutoria + Cartão Zona A + Lalá Viva) ──
        var stageRect = new Rectangle(288f, 126f, 646f, 540f);
        ToonShapes.InkRoundedRect(stageRect, 0.06f, Theme.Hex(0xDCEEF6), 3.2f);

        // Grade milimetrada sutil de Model Sheet (1 bloco = 32 px * 3,85x)
        var pivot = _lalaRig.Skeleton.GetBoneWorldPosition(LalaBoneId.RootGroundPivot);
        var blockPx = LalaSkeleton2D.BlockSizePx * _lalaRig.Skeleton.Scale;
        var gridCol = ToonPalette.Ink.WithAlpha(0.11f);
        for (var b = 0; b <= 3; b++)
        {
            var gy = pivot.Y - (b * blockPx * 0.5f);
            if (gy > stageRect.Y + 18f && gy < stageRect.Y + stageRect.Height - 16f)
            {
                Raylib.DrawLineEx(new Vector2(stageRect.X + 24f, gy), new Vector2(stageRect.X + stageRect.Width - 24f, gy), 1.2f, gridCol);
                var label = (b * 0.5f).ToString("0.0", CultureInfo.InvariantCulture);
                Text.Draw(label, stageRect.X + 32f, gy - 16f, 13f, Theme.TextSoft, bold: true);
            }
        }

        // Em modo Tutoria, desenha a placa de madeira sob as garras da Lalá (PR-RIG-LALA coluna 4!)
        if (_lalaPose == LalaPoseMode.TutorPerched)
        {
            var sign = new Rectangle(pivot.X - 78f, pivot.Y - 2f, 156f, 76f);
            ToonUiKit.WoodPanel(sign, readingSurface: true);
            Text.DrawCentered("sílabas", new Vector2(sign.X + (sign.Width * 0.5f), sign.Y + (sign.Height * 0.5f)), 24f, ToonPalette.ReadText, bold: true);
        }

        // Cartão de leitura Zona A de demonstração (prova visual: asa IK aponta SEM invadir a Zona A!)
        var zoneARect = new Rectangle(716f, 250f, 194f, 112f);
        ToonZoneA.WordCard(zoneARect, ["BA", "LA"], fontSize: 48f, colorSyllables: true, highlighted: _lalaExpression == LalaExpression.Encouraging);
        Text.Draw("Zona A protegida", zoneARect.X + 26f, zoneARect.Y + zoneARect.Height + 8f, 13.5f, Theme.TextSoft, bold: true);

        // Desenha a Lalá 2D viva com todas as camadas + sobreposição de depuração!
        LalaRig2DRenderer.Draw(_lalaRig, drawGroundShadow: _lalaPose != LalaPoseMode.TutorPerched, debugFlags: _lalaDebugFlags);

        // ── Painel Direito: 4 Perfis de Hardware + Telemetria do Rig + Toggles de Auditoria ──
        var rightPanel = new Rectangle(948f, 126f, 304f, 540f);
        ToonUiKit.WoodPanel(rightPanel, readingSurface: true);

        Text.Draw("Perfil de Hardware (4 Tiers)", rightPanel.X + 26f, rightPanel.Y + 24f, 15.5f, ToonPalette.ReadText, bold: true);
        for (var i = 0; i < LalaTierButtons.Length; i++)
        {
            var (lvl, label) = LalaTierButtons[i];
            var col = i % 2;
            var row = i / 2;
            var r = new Rectangle(rightPanel.X + 24f + (col * 130f), rightPanel.Y + 50f + (row * 39f), 124f, 33f);
            var active = profile.Level == lvl;
            if (ToonUiKit.LabelButton(r, label, active ? ToonButtonStyle.ActionGreen : ToonButtonStyle.Wood, Time, fontSize: 13.5f, motionAmplitude: motionAmp))
            {
                Services.Sfx.Play(SfxId.Click);
                _lalaTierOverride = lvl;
            }
        }

        // Telemetria técnica em tempo real (Zona A de leitura nítida)
        var vis = _lalaRig.VisualState;
        var anklet = _lalaRig.Skeleton.GetSocketPose(LalaSocketId.AnkletCompassL);
        var ty = rightPanel.Y + 138f;
        var lh = 22f;
        Text.Draw($"Perfil ativo: {profile.DisplayNamePtBr}", rightPanel.X + 22f, ty, 15f, ToonPalette.ReadText, bold: true);
        Text.Draw($"Ossos FK/IK: {LalaSkeleton2D.BoneCount} (pivô verde 0,0)", rightPanel.X + 22f, ty + lh, 14f, ToonPalette.ReadText);
        Text.Draw(
            _lalaRig.ActiveMesh.IsRigidFallback
                ? "Malha 2D: Rígida 12 partes (LOW)"
                : $"Malha LBS: {_lalaRig.ActiveMesh.VertexCount}v / {_lalaRig.ActiveMesh.TriangleCount}t",
            rightPanel.X + 22f, ty + (lh * 2f), 14f, ToonPalette.ReadText);
        Text.Draw(
            _lalaRig.Crest.UsedBakedAnalyticalFallback
                ? "Topete: Analítico pré-assado (0 XPBD)"
                : $"Topete XPBD: {_lalaRig.Crest.LastSubStepsExecuted} sub-passos",
            rightPanel.X + 22f, ty + (lh * 3f), 14f, ToonPalette.ReadText);
        Text.Draw(
            string.Create(CultureInfo.InvariantCulture, $"Ângulo topete: {_lalaRig.Crest.CurrentAngleRad * (180f / MathF.PI):F1}°"),
            rightPanel.X + 22f, ty + (lh * 4f), 14f, ToonPalette.ReadText);
        Text.Draw(
            string.Create(CultureInfo.InvariantCulture, $"Bico lip-sync: {vis.BeakOpenAngleDeg:F1}° ({vis.Viseme})"),
            rightPanel.X + 22f, ty + (lh * 5f), 14f, ToonPalette.ReadText);
        Text.Draw(
            $"Bússola esq.: VISÍVEL ({(anklet.Mirrored ? "ERRO" : "não espelhada")})",
            rightPanel.X + 22f, ty + (lh * 6f), 14f, Theme.GreenDark, bold: true);
        Text.Draw(
            string.Create(CultureInfo.InvariantCulture, $"Altura ereta: {_lalaRig.Skeleton.CurrentStandingHeightPx / _lalaRig.Skeleton.Scale:F1} px (1,5 blocos)"),
            rightPanel.X + 22f, ty + (lh * 7f), 14f, ToonPalette.ReadText);

        // Toggles de sobreposição de auditoria
        Text.Draw("Camadas de Auditoria", rightPanel.X + 22f, rightPanel.Y + 332f, 16f, ToonPalette.ReadText, bold: true);
        DrawDebugToggle(new Rectangle(rightPanel.X + 20f, rightPanel.Y + 360f, 264f, 36f), "Ossos & Pivô Verde [B]", LalaRigDebugFlags.BonesAndSockets, motionAmp);
        DrawDebugToggle(new Rectangle(rightPanel.X + 20f, rightPanel.Y + 402f, 264f, 36f), "Malha 2D Wireframe [M]", LalaRigDebugFlags.MeshWireframe, motionAmp);
        DrawDebugToggle(new Rectangle(rightPanel.X + 20f, rightPanel.Y + 444f, 264f, 36f), "Topete XPBD (p0-p2)", LalaRigDebugFlags.XpbdCrest, motionAmp);
        DrawDebugToggle(new Rectangle(rightPanel.X + 20f, rightPanel.Y + 486f, 264f, 36f), "Hitbox Asas / Hurtbox [H]", LalaRigDebugFlags.CollisionVolumes, motionAmp);
    }

    private void DrawDebugToggle(Rectangle rect, string label, LalaRigDebugFlags flag, float motionAmp)
    {
        var active = (_lalaDebugFlags & flag) != 0;
        if (ToonUiKit.LabelButton(rect, label, active ? ToonButtonStyle.ActionTeal : ToonButtonStyle.Wood, Time, fontSize: 14f, motionAmplitude: motionAmp))
        {
            Services.Sfx.Play(SfxId.Click);
            _lalaDebugFlags ^= flag;
        }
    }
}
