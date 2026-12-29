using System.Numerics;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Game.Art;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>Camadas de depuração/auditoria opcionais desenhadas sobre o rig 2D da Lalá (Aba 5 do Laboratório).</summary>
[Flags]
public enum LalaRigDebugFlags
{
    None = 0,
    BonesAndSockets = 1 << 0,
    MeshWireframe = 1 << 1,
    XpbdCrest = 1 << 2,
    CollisionVolumes = 1 << 3,
    All = BonesAndSockets | MeshWireframe | XpbdCrest | CollisionVolumes,
}

/// <summary>
/// Renderizador Toon 2D oficial da <b>Lalá (Arara-Azul)</b> fiel à prancha <c>guia_animacao_lala.jpg</c>
/// (<c>PR-RIG-LALA</c> / Micro-Fase B.2 / T-GDD §4):
/// <list type="bullet">
///   <item>Desenha as malhas deformáveis 2D (<c>40 / 112 / 208</c> vértices em <c>MÉDIO / ALTO / MUITO ALTO</c>) ou
///         primitivas rígidas leves (<c>LOW</c>), sempre com contorno de tinta quente <see cref="ToonPalette.Ink"/>.</item>
///   <item>Mantém a <b>bússola dourada no tornozelo esquerdo</b> (<c>anklet_compass_l</c>) visível em 100% das poses
///         e orientações, sem jamais espelhar seus detalhes assimétricos.</item>
///   <item>Renderiza o topete físico XPBD de 3 penas, as 6 expressões faciais/corporais canônicas, lip-sync em tempo real
///         (<c>0°..22°</c> + 8 visemas), props nas asas (bússola aberta / mapa brilhante) e estrelas de <c>Vitória!</c>.</item>
/// </list>
/// 100% seguro em modo headless (no-op quando <c>!Raylib.IsWindowReady()</c>), zero blocos <c>unsafe</c>.
/// </summary>
public static class LalaRig2DRenderer
{
    // Paleta canônica da Arara-Azul medida diretamente em PR-RIG-LALA e PR-ELENCO (sem preto puro!)
    private static readonly Color BluePrimary = Theme.Hex(0x3678DE);
    private static readonly Color BlueLight = Theme.Hex(0x5A9AF2);
    private static readonly Color BlueDeep = Theme.Hex(0x1E4D9C);
    private static readonly Color EyeRingGold = Theme.Hex(0xFFD13B);
    private static readonly Color BeakUpper = Theme.Hex(0x5C6675);
    private static readonly Color BeakHighlight = Theme.Hex(0x8895A8);
    private static readonly Color BeakLowerCol = Theme.Hex(0x3F4754);
    private static readonly Color MouthCoral = Theme.Hex(0xE86D7A);
    private static readonly Color ClawGrey = Theme.Hex(0x59606B);
    private static readonly Color CompassGold = Theme.Hex(0xF4C430);
    private static readonly Color CompassNeedleRed = Theme.Hex(0xD93829);

    /// <summary>Desenha a Lalá completa a partir do estado atualizado de <paramref name="rig"/>.</summary>
    public static void Draw(
        LalaRigController rig,
        bool drawGroundShadow = true,
        LalaRigDebugFlags debugFlags = LalaRigDebugFlags.None,
        bool calm = false)
    {
        ArgumentNullException.ThrowIfNull(rig);
        if (!Raylib.IsWindowReady())
            return;

        var clock = calm ? 0f : rig.ElapsedTime; // Conforto: mapa, olho-estrela, bússola e estrelas parados

        var sk = rig.Skeleton;
        var mesh = rig.ActiveMesh;
        var vis = rig.VisualState;
        var facing = sk.FacingDir < 0 ? -1f : 1f;
        var s = MathF.Max(0.1f, sk.Scale);
        var inkW = Math.Clamp(1.6f * s, 1.4f, 4.2f);

        var pivot = sk.GetBoneWorldPosition(LalaBoneId.RootGroundPivot);
        var pelvis = sk.GetBoneWorldPosition(LalaBoneId.Pelvis);
        var chest = sk.GetBoneWorldPosition(LalaBoneId.SpineChest);
        var neck = sk.GetBoneWorldPosition(LalaBoneId.Neck);
        var head = sk.GetBoneWorldPosition(LalaBoneId.Head);
        var tailBase = sk.GetBoneWorldPosition(LalaBoneId.TailBase);
        var tailTip = sk.GetBoneWorldPosition(LalaBoneId.TailTip);
        var legL = sk.GetBoneWorldPosition(LalaBoneId.LegLeft);
        var legR = sk.GetBoneWorldPosition(LalaBoneId.LegRight);

        // 1) Sombra de contato no plano do pivô verde (Z 500)
        if (drawGroundShadow)
        {
            var shadowRx = (vis.PoseMode is LalaPoseMode.HoverAir or LalaPoseMode.FastFlight or LalaPoseMode.WorldMapCarry)
                ? 14f * s
                : 19f * s;
            ToonShapes.DropShadow(pivot + new Vector2(0f, 1.5f * s), shadowRx, 4.2f * s, 0.30f);
        }

        // 2) Cauda longa de 3 penas (sempre atrás do corpo)
        DrawTailPlumage(tailBase, tailTip, facing, s, inkW);

        // 3) Asa traseira (LBS deformável em MÉDIO/ALTO/MUITO ALTO + contorno de penas cartum)
        var backWingIsRight = facing < 0f;
        DrawWing(sk, mesh, isRightWing: backWingIsRight, isForeground: false, facing, s, inkW);

        // 4) Perna traseira (ajusta ordem frente/trás preservando SEMPRE a visibilidade do tornozelo esquerdo!)
        var leftLegIsFront = facing < 0f;
        if (leftLegIsFront)
            DrawLegAndClaw(pelvis, legR, facing, s, inkW, isBackLeg: true);
        else
            DrawLegAndClaw(pelvis, legL, facing, s, inkW, isBackLeg: true);

        // 5) Tronco deformável / rígido + peito azul-cobalto + tufos de penas
        DrawTorsoBody(pelvis, chest, neck, mesh, facing, s, inkW);

        // 6) Perna dianteira + ★ BÚSSOLA PERSISTENTE NO TORNOZELO ESQUERDO (anklet_compass_l, NUNCA espelhada!)
        if (leftLegIsFront)
            DrawLegAndClaw(pelvis, legL, facing, s, inkW, isBackLeg: false);
        else
            DrawLegAndClaw(pelvis, legR, facing, s, inkW, isBackLeg: false);

        DrawPersistentAnkletCompass(sk.GetSocketPose(LalaSocketId.AnkletCompassL), s, inkW);

        // 7) Prop opcional do Mapa-Múndi (pequeno mapa brilhante carregado sob as garras)
        if (vis.ShowHeldWorldMap)
            DrawGlowingWorldMapProp(pelvis + new Vector2(2f * facing * s, 10f * s), s, clock, inkW);

        // 8) Cabeça, topete físico XPBD de 3 penas, anel ocular amarelo, bico curvado com lip-sync e 6 expressões
        DrawCrestFeathers(rig.Crest, s, inkW);
        DrawExpressiveHead(sk, vis, head, facing, s, inkW, clock);

        // 9) Asa dianteira (aponta em 2-Bone IK ou segura a bússola aberta em Dúvida Gentil)
        DrawWing(sk, mesh, isRightWing: !backWingIsRight, isForeground: true, facing, s, inkW);

        // 10) Bússola aberta segurada pela asa esquerda em Dúvida Gentil (PR-RIG-LALA)
        if (vis.ShowHeldOpenCompass)
            DrawHeldOpenCompass(sk.GetSocketPose(LalaSocketId.PropHandL).Position, s, clock, inkW);

        // 11) 3 estrelas douradas acima da cabeça em Vitória! (socket head_fx)
        if (vis.ShowVictoryHeadStars)
            DrawVictoryHeadStars(sk.GetSocketPose(LalaSocketId.HeadFx).Position, s, clock);

        // 12) Sobreposição opcional de auditoria técnica (Aba 5 do Laboratório Toon 2D)
        if (debugFlags != LalaRigDebugFlags.None)
            DrawDebugOverlay(rig, debugFlags, s);
    }

    private static void DrawTailPlumage(Vector2 tailBase, Vector2 tailTip, float facing, float s, float inkW)
    {
        var ink = ToonPalette.Ink;
        var axis = tailTip - tailBase;
        var len = MathF.Max(8f * s, axis.Length());
        var angleDeg = MathF.Atan2(axis.Y, axis.X) * (180f / MathF.PI);

        // 3 penas lanceoladas sobrepostas (fiel à PR-RIG-LALA)
        VectorArt.Petal(tailBase, len * 0.94f, 4.4f * s, angleDeg - (9f * facing), ink, 6);
        VectorArt.Petal(tailBase, len * 0.89f, 3.3f * s, angleDeg - (9f * facing), BlueDeep, 6);

        VectorArt.Petal(tailBase, len * 1.06f, 5.2f * s, angleDeg, ink, 6);
        VectorArt.Petal(tailBase, len * 1.00f, 4.0f * s, angleDeg, BluePrimary, 6);

        VectorArt.Petal(tailBase, len * 0.86f, 4.2f * s, angleDeg + (9f * facing), ink, 6);
        VectorArt.Petal(tailBase, len * 0.81f, 3.0f * s, angleDeg + (9f * facing), BlueLight, 6);

        _ = inkW;
    }

    private static void DrawTorsoBody(
        Vector2 pelvis,
        Vector2 chest,
        Vector2 neck,
        LalaDeformableMesh2D mesh,
        float facing,
        float s,
        float inkW)
    {
        var ink = ToonPalette.Ink;
        var midBody = Vector2.Lerp(pelvis, chest, 0.52f);

        // Quando em MÉDIO/ALTO/MUITO ALTO, desenha a malha LBS deformada do tronco com preenchimento cel-shaded uniforme
        if (!mesh.IsRigidFallback)
            DrawMeshPartTriangles(mesh, LalaMeshPartId.BodyAndTail, BluePrimary, BluePrimary);

        // Silhueta cartum arredondada do tronco (preserva proporção 1,5 blocos limpa e contorno quente)
        var rx = 10.6f * s;
        var ry = 13.6f * s;
        Raylib.DrawEllipseV(midBody, rx + inkW, ry + inkW, ink);
        Raylib.DrawEllipseV(midBody, rx, ry, BluePrimary);

        // Luz suave no peito voltada para frente + sombra suave nas costas
        Raylib.DrawEllipseV(midBody + new Vector2(2.4f * facing * s, -1.8f * s), rx * 0.62f, ry * 0.72f, BlueLight.WithAlpha(0.55f));
        Raylib.DrawEllipseV(Vector2.Lerp(chest, neck, 0.5f), 7.2f * s, 6.2f * s, BluePrimary);

        // Tufos delicados de penas no peito (detalhe característico de PR-RIG-LALA)
        var tuftCol = BlueDeep.WithAlpha(0.70f);
        var tuftY = midBody.Y - (1.5f * s);
        for (var i = -1; i <= 1; i++)
        {
            var tx = midBody.X + ((i * 3.4f) + (2.0f * facing)) * s;
            var a = new Vector2(tx - (1.7f * s), tuftY);
            var b = new Vector2(tx, tuftY + (2.4f * s));
            var c = new Vector2(tx + (1.7f * s), tuftY);
            Raylib.DrawLineEx(a, b, MathF.Max(1.2f, inkW * 0.55f), tuftCol);
            Raylib.DrawLineEx(b, c, MathF.Max(1.2f, inkW * 0.55f), tuftCol);
        }
    }

    private static void DrawWing(
        LalaSkeleton2D sk,
        LalaDeformableMesh2D mesh,
        bool isRightWing,
        bool isForeground,
        float facing,
        float s,
        float inkW)
    {
        var ink = ToonPalette.Ink;
        var shoulder = sk.GetBoneWorldPosition(isRightWing ? LalaBoneId.WingRShoulder : LalaBoneId.WingLShoulder);
        var elbow = sk.GetBoneWorldPosition(isRightWing ? LalaBoneId.WingRElbow : LalaBoneId.WingLElbow);
        var tip = sk.GetBoneWorldPosition(isRightWing ? LalaBoneId.WingRTip : LalaBoneId.WingLTip);

        var fillMain = isForeground ? BluePrimary : BlueDeep;
        var fillTip = isForeground ? BlueLight : BluePrimary;
        var partId = isRightWing ? LalaMeshPartId.RightWing : LalaMeshPartId.LeftWing;

        // 1) Malha LBS deformável cel-shaded uniforme (MÉDIO 40v / ALTO 112v / MUITO ALTO 208v; LOW = 0v rígido)
        if (!mesh.IsRigidFallback)
            DrawMeshPartTriangles(mesh, partId, fillMain, fillMain);

        // 2) Penas primárias articuladas seguindo Shoulder -> Elbow -> Tip (mantém silhueta 100% fiel à PR-RIG-LALA)
        var upperVec = elbow - shoulder;
        var upperLen = MathF.Max(6f * s, upperVec.Length());
        var upperAngle = MathF.Atan2(upperVec.Y, upperVec.X) * (180f / MathF.PI);

        var lowerVec = tip - elbow;
        var lowerLen = MathF.Max(7f * s, lowerVec.Length());
        var lowerAngle = MathF.Atan2(lowerVec.Y, lowerVec.X) * (180f / MathF.PI);

        var fanSign = isRightWing ? 1f : -1f;
        fanSign *= facing;

        // Leque de 4 penas primárias na ponta da asa (dá fluidez de voo e gesto de apontar com os "dedos" da pena!)
        for (var f = 3; f >= 0; f--)
        {
            var spreadDeg = (f - 1.2f) * 14f * fanSign;
            var fLen = lowerLen * (1.12f - (f * 0.11f));
            var fThick = (4.2f - (f * 0.35f)) * s;
            var col = f == 0 ? fillTip : fillMain;
            VectorArt.Petal(elbow, fLen + inkW, fThick + inkW, lowerAngle + spreadDeg, ink, 5);
            VectorArt.Petal(elbow, fLen, fThick, lowerAngle + spreadDeg, col, 5);
        }

        // Segmento superior da asa (ombro -> cotovelo) cobrindo a junção sem costura
        VectorArt.Petal(shoulder, upperLen * 1.18f + inkW, 6.0f * s + inkW, upperAngle, ink, 6);
        VectorArt.Petal(shoulder, upperLen * 1.14f, 5.4f * s, upperAngle, fillMain, 6);
        VectorArt.Petal(shoulder, upperLen * 0.85f, 3.2f * s, upperAngle - (6f * fanSign), fillTip.WithAlpha(0.65f), 5);
    }

    private static void DrawLegAndClaw(Vector2 pelvis, Vector2 tarsus, float facing, float s, float inkW, bool isBackLeg)
    {
        var ink = ToonPalette.Ink;
        var col = isBackLeg ? ClawGrey.Darken(0.16f) : ClawGrey;
        var hip = Vector2.Lerp(pelvis, tarsus, 0.30f);
        var foot = tarsus + new Vector2(0.5f * facing * s, 4.8f * s);

        Raylib.DrawLineEx(hip, foot, (3.2f * s) + inkW, ink);
        Raylib.DrawLineEx(hip, foot, 2.4f * s, col);

        // 3 dedinhos/garras curvadas tocando o plano do pivô verde (0, 0)
        for (var toe = -1; toe <= 1; toe++)
        {
            var toeEnd = foot + new Vector2(((toe * 2.5f) + (1.2f * facing)) * s, 1.4f * s);
            Raylib.DrawLineEx(foot, toeEnd, (2.2f * s) + (inkW * 0.5f), ink);
            Raylib.DrawLineEx(foot, toeEnd, 1.6f * s, col);
        }
    }

    private static void DrawPersistentAnkletCompass(LalaSocketPose socket, float s, float inkW)
    {
        var ink = ToonPalette.Ink;
        var c = socket.Position;
        var r = 3.6f * s;

        // Pulseira de couro/ouro envolvendo o tornozelo esquerdo
        Raylib.DrawLineEx(c + new Vector2(-2.8f * s, -1.6f * s), c + new Vector2(2.8f * s, -1.6f * s), MathF.Max(1.8f, 1.6f * s), ink);

        // Aro dourado da bússola (NUNCA espelhado: ponteiro vermelho sempre aponta Norte/NE!)
        Raylib.DrawCircleV(c, r + (inkW * 0.65f), ink);
        Raylib.DrawCircleV(c, r, CompassGold);
        Raylib.DrawCircleV(c, r * 0.68f, ToonPalette.ReadBackground);

        // Ponteiro assimétrico da agulha (vermelho para Norte-Nordeste, azul-escuro para Sul)
        var north = c + new Vector2(r * 0.42f, -r * 0.48f);
        var south = c + new Vector2(-r * 0.36f, r * 0.40f);
        Raylib.DrawLineEx(c, north, MathF.Max(1.2f, 0.9f * s), CompassNeedleRed);
        Raylib.DrawLineEx(c, south, MathF.Max(1.1f, 0.8f * s), BlueDeep);
        Raylib.DrawCircleV(c, MathF.Max(1.0f, 0.7f * s), ink);
    }

    private static void DrawCrestFeathers(LalaCrestXpbdChain crest, float s, float inkW)
    {
        var ink = ToonPalette.Ink;
        var anchor = crest.AnchorWorld;
        var tips = crest.FeatherTips;

        for (var i = tips.Length - 1; i >= 0; i--)
        {
            var tip = tips[i];
            var vec = tip - anchor;
            var len = MathF.Max(4f * s, vec.Length());
            var angleDeg = MathF.Atan2(vec.Y, vec.X) * (180f / MathF.PI);
            var thick = (i == 0 ? 3.2f : 2.5f) * s;
            var col = i == 0 ? BlueLight : BluePrimary;

            VectorArt.Petal(anchor, len + (inkW * 0.7f), thick + (inkW * 0.8f), angleDeg, ink, 5);
            VectorArt.Petal(anchor, len, thick, angleDeg, col, 5);
        }
    }

    private static void DrawExpressiveHead(
        LalaSkeleton2D sk,
        LalaExpressionVisualState vis,
        Vector2 head,
        float facing,
        float s,
        float inkW,
        float elapsedTime)
    {
        var ink = ToonPalette.Ink;
        var headRot = sk.GetWorldTransform(LalaBoneId.Head).RotationRad;
        var headR = LalaSkeleton2D.HeadRadiusPx * s;

        // Crânio azul-cobalto arredondado com contorno quente
        Raylib.DrawCircleV(head, headR + inkW, ink);
        Raylib.DrawCircleV(head, headR, BluePrimary);
        Raylib.DrawCircleV(head + new Vector2(-1.8f * facing * s, -2.5f * s), headR * 0.56f, BlueLight.WithAlpha(0.55f));

        // Meia-lua dourada na base do bico/queixo (marca registrada da Arara-Azul-Grande!)
        var chinPos = RotateLocal(head, new Vector2(4.6f * facing * s, 4.4f * s), headRot);
        Raylib.DrawEllipseV(chinPos, 3.8f * s + (inkW * 0.5f), 2.5f * s + (inkW * 0.5f), ink);
        Raylib.DrawEllipseV(chinPos, 3.6f * s, 2.2f * s, EyeRingGold);

        // Anel ocular amarelo-ouro (#FFD13B) + Olho expressivo (6 estados canônicos!)
        var eyeCenter = RotateLocal(head, new Vector2(2.4f * facing * s, -1.6f * s), headRot);
        var ringRx = (vis.WideStartleEyes ? 5.6f : 5.0f) * s;
        var ringRy = (vis.WideStartleEyes ? 6.0f : 5.4f) * s;
        Raylib.DrawEllipseV(eyeCenter, ringRx + (inkW * 0.65f), ringRy + (inkW * 0.65f), ink);
        Raylib.DrawEllipseV(eyeCenter, ringRx, ringRy, EyeRingGold);

        if (vis.EyeBlinkClosed01 > 0.55f)
        {
            // Pálpebra fechada sorridente em arco
            var pL = eyeCenter + new Vector2(-3.2f * s, 0.5f * s);
            var pM = eyeCenter + new Vector2(0f, -2.0f * s);
            var pR = eyeCenter + new Vector2(3.2f * s, 0.5f * s);
            VectorArt.BezierCurve(pL, pM, pR, MathF.Max(1.6f, inkW * 0.9f), ink, 6);
        }
        else if (vis.StarPupils)
        {
            // Expressão Vitória!: estrela dourada brilhante no centro ocular!
            Raylib.DrawEllipseV(eyeCenter, 3.8f * s, 4.2f * s, ink);
            ToonShapes.InkStar(eyeCenter, 3.6f * s, EyeRingGold, MathF.Sin(elapsedTime * 5f) * 12f);
        }
        else if (vis.WideStartleEyes)
        {
            // Expressão Susto / "Ufa!": olhos brancos arregalados + pupila pontual cômica
            Raylib.DrawEllipseV(eyeCenter, 4.2f * s, 4.6f * s, Color.White);
            Raylib.DrawCircleV(eyeCenter + new Vector2(0.8f * facing * s, 0f), 1.4f * s, ink);
        }
        else
        {
            // Olho brilhante cartum (pupila profunda + brilho superior-esquerdo canônico)
            var gazeOffset = vis.Expression == LalaExpression.GentleDoubt
                ? new Vector2(-0.8f * facing * s, -0.6f * s)
                : new Vector2(0.9f * facing * s, -0.2f * s);
            Raylib.DrawEllipseV(eyeCenter, 3.5f * s, 4.0f * s, Color.White);
            Raylib.DrawEllipseV(eyeCenter + gazeOffset, 2.5f * s, 3.0f * s, ink);
            Raylib.DrawCircleV(eyeCenter + gazeOffset + new Vector2(-0.9f * s, -1.1f * s), 1.0f * s, Color.White);
        }

        // Sobrancelha expressiva (arqueada em Dúvida Gentil / Incentivo / Susto)
        if (vis.EyebrowArch01 > 0.05f)
        {
            var browLift = (5.4f + (1.8f * vis.EyebrowArch01)) * s;
            var bA = eyeCenter + new Vector2(-3.6f * facing * s, -browLift + (1.2f * vis.EyebrowArch01 * s));
            var bM = eyeCenter + new Vector2(0f, -browLift - (1.8f * vis.EyebrowArch01 * s));
            var bB = eyeCenter + new Vector2(3.6f * facing * s, -browLift + (0.6f * s));
            VectorArt.BezierCurve(bA, bM, bB, MathF.Max(1.6f, inkW * 0.95f), ink, 6);
        }

        // Bico curvado de arara com mandíbula inferior articulada (0°..22° + 8 visemas!)
        DrawArticulatedParrotBeak(head, headRot, vis.BeakOpenAngleDeg, vis.Viseme, facing, s, inkW);
    }

    private static void DrawArticulatedParrotBeak(
        Vector2 head,
        float headRot,
        float beakOpenDeg,
        LalaViseme viseme,
        float facing,
        float s,
        float inkW)
    {
        var ink = ToonPalette.Ink;
        var openRad = (Math.Clamp(beakOpenDeg, 0f, 22f) * (MathF.PI / 180f)) * facing;

        var beakRoot = RotateLocal(head, new Vector2(6.0f * facing * s, -2.6f * s), headRot);
        var beakArch = RotateLocal(head, new Vector2(12.4f * facing * s, -2.0f * s), headRot);
        var beakMid = RotateLocal(head, new Vector2(13.8f * facing * s, 1.4f * s), headRot);
        var beakTip = RotateLocal(head, new Vector2(12.2f * facing * s, 5.0f * s), headRot);
        var beakInner = RotateLocal(head, new Vector2(6.2f * facing * s, 2.2f * s), headRot);
        var lowerBase = RotateLocal(head, new Vector2(5.4f * facing * s, 4.0f * s), headRot);

        // Interior coral da boca + língua + mandíbula inferior articulada (0°..22° + 8 visemas)
        if (beakOpenDeg > 2.0f)
        {
            var jawLen = (viseme is LalaViseme.OoPucker or LalaViseme.OhRound ? 4.2f : 5.4f) * s;
            var lowerTipOpen = RotateLocal(beakInner, new Vector2(jawLen * facing, 2.0f * s), headRot + openRad);
            var mouthDepth = viseme is LalaViseme.AhOpen or LalaViseme.JoySmile ? 1.20f : 0.90f;
            var mouthMid = Vector2.Lerp(beakInner, lowerTipOpen, 0.50f) + new Vector2(0.8f * facing * s, 0.5f * s);

            DrawFilledTriSafe(beakInner, beakMid, lowerTipOpen, MouthCoral.Darken(0.32f));
            DrawFilledTriSafe(beakInner, beakTip, lowerTipOpen, MouthCoral.Darken(0.22f));
            Raylib.DrawCircleV(mouthMid, 2.0f * s * mouthDepth, MouthCoral);

            // Mandíbula inferior cinza-chumbo com contorno quente
            DrawFilledTriSafe(beakInner, lowerTipOpen, lowerBase, BeakLowerCol);
            Raylib.DrawLineEx(lowerBase, lowerTipOpen, MathF.Max(1.6f, inkW * 0.85f), ink);
            Raylib.DrawLineEx(beakInner, lowerTipOpen, MathF.Max(1.3f, inkW * 0.65f), ink);
        }
        else
        {
            var lowerClosed = RotateLocal(head, new Vector2(10.6f * facing * s, 3.6f * s), headRot);
            DrawFilledTriSafe(beakInner, lowerClosed, lowerBase, BeakLowerCol);
            Raylib.DrawLineEx(lowerBase, lowerClosed, MathF.Max(1.5f, inkW * 0.80f), ink);
            Raylib.DrawLineEx(beakInner, lowerClosed, MathF.Max(1.3f, inkW * 0.65f), ink);
        }

        // Bico superior curvado de Arara-Azul (gancho suave com 2 triângulos sem inversão de winding!)
        DrawFilledTriSafe(beakRoot, beakArch, beakInner, BeakUpper);
        DrawFilledTriSafe(beakArch, beakMid, beakInner, BeakUpper);
        DrawFilledTriSafe(beakMid, beakTip, beakInner, BeakUpper.Darken(0.10f));

        // Contorno curvo quente contínuo + brilho superior
        VectorArt.BezierCurve(beakRoot, beakArch + new Vector2(1.4f * facing * s, -0.6f * s), beakTip, MathF.Max(1.8f, inkW * 0.95f), ink, 8);
        Raylib.DrawLineEx(beakInner, beakTip, MathF.Max(1.5f, inkW * 0.78f), ink);
        Raylib.DrawLineEx(beakRoot, beakInner, MathF.Max(1.4f, inkW * 0.70f), ink);
        VectorArt.BezierCurve(
            beakRoot + new Vector2(1.2f * facing * s, 0.8f * s),
            beakArch + new Vector2(-0.6f * facing * s, 0.6f * s),
            beakMid + new Vector2(-1.4f * facing * s, -0.4f * s),
            MathF.Max(1.2f, 1.0f * s),
            BeakHighlight,
            5);
    }

    private static void DrawFilledTriSafe(Vector2 a, Vector2 b, Vector2 c, Color color)
    {
        // Garante winding CCW no espaço de tela do Raylib (cross < 0 em Y para baixo -> desenha independente de facing!)
        var cross = ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
        if (cross < 0f)
            Raylib.DrawTriangle(a, b, c, color);
        else
            Raylib.DrawTriangle(a, c, b, color);
    }

    private static void DrawHeldOpenCompass(Vector2 pos, float s, float time, float inkW)
    {
        var ink = ToonPalette.Ink;
        var r = 6.2f * s;
        var glow = 0.75f + (0.25f * MathF.Sin(time * 4.0f));
        Raylib.DrawCircleGradient(pos, r * 2.1f, CompassGold.WithAlpha(0.35f * glow), CompassGold.WithAlpha(0f));

        // Argola superior + corpo dourado + mostrador creme não-espelhado
        Raylib.DrawCircleLines((int)pos.X, (int)(pos.Y - r - (1.8f * s)), 2.2f * s, ink);
        Raylib.DrawCircleV(pos, r + (inkW * 0.7f), ink);
        Raylib.DrawCircleV(pos, r, CompassGold);
        Raylib.DrawCircleV(pos, r * 0.74f, ToonPalette.ReadBackground);

        // Ponteiro girando curiosamente em Dúvida Gentil
        var needleAngle = -0.6f + (MathF.Sin(time * 3.4f) * 0.35f);
        var dir = new Vector2(MathF.Cos(needleAngle), MathF.Sin(needleAngle));
        Raylib.DrawLineEx(pos, pos + (dir * (r * 0.58f)), MathF.Max(1.6f, 1.2f * s), CompassNeedleRed);
        Raylib.DrawLineEx(pos, pos - (dir * (r * 0.48f)), MathF.Max(1.4f, 1.0f * s), BlueDeep);
        Raylib.DrawCircleV(pos, MathF.Max(1.2f, 0.9f * s), ink);
    }

    private static void DrawGlowingWorldMapProp(Vector2 pos, float s, float time, float inkW)
    {
        var ink = ToonPalette.Ink;
        var pulse = 0.80f + (0.20f * MathF.Sin(time * 3.6f));
        Raylib.DrawCircleGradient(pos, 18f * s * pulse, EyeRingGold.WithAlpha(0.48f), EyeRingGold.WithAlpha(0f));

        var rect = new Rectangle(pos.X - (7.5f * s), pos.Y - (5.5f * s), 15f * s, 11f * s);
        ToonShapes.InkRoundedRect(rect, 0.14f, Theme.Hex(0xF6E5B6), MathF.Max(1.4f, inkW * 0.7f));
        // Ilhinha verde e pontilhado no mini-mapa (fiel à PR-RIG-LALA coluna 4!)
        Raylib.DrawCircleV(pos + new Vector2(-2.2f * s, -0.5f * s), 2.4f * s, Theme.Hex(0x63A84B));
        Raylib.DrawCircleV(pos + new Vector2(3.0f * s, 1.2f * s), 2.0f * s, Theme.Hex(0x63A84B));
        Raylib.DrawCircleV(pos + new Vector2(2.6f * s, -2.0f * s), 1.2f * s, CompassNeedleRed);
    }

    private static void DrawVictoryHeadStars(Vector2 headFxPos, float s, float time)
    {
        for (var i = -1; i <= 1; i++)
        {
            var bob = MathF.Sin((time * 5.2f) + (i * 1.1f)) * 2.4f * s;
            var p = headFxPos + new Vector2(i * 10.5f * s, (Math.Abs(i) * 3.5f * s) + bob);
            ToonShapes.InkStar(p, (i == 0 ? 5.2f : 4.2f) * s, EyeRingGold, (time * 35f) + (i * 22f));
        }
    }

    private static void DrawMeshPartTriangles(
        LalaDeformableMesh2D mesh,
        LalaMeshPartId targetPart,
        Color baseColor,
        Color litColor)
    {
        var verts = mesh.WorldPositions;
        var tris = mesh.Triangles;
        var triParts = mesh.TriangleParts;
        var triCount = mesh.TriangleCount;

        for (var t = 0; t < triCount; t++)
        {
            if (triParts[t] != (byte)targetPart)
                continue;

            var a = verts[tris[(t * 3) + 0]];
            var b = verts[tris[(t * 3) + 1]];
            var c = verts[tris[(t * 3) + 2]];
            DrawFilledTriSafe(a, b, c, litColor);
        }
        _ = baseColor;
    }

    private static void DrawDebugOverlay(LalaRigController rig, LalaRigDebugFlags flags, float s)
    {
        var sk = rig.Skeleton;

        // 1) Malha 2D deformável (triângulos LBS reais do perfil ativo: 0 / 40 / 112 / 208 vértices)
        if ((flags & LalaRigDebugFlags.MeshWireframe) != 0 && !rig.ActiveMesh.IsRigidFallback)
        {
            var verts = rig.ActiveMesh.WorldPositions;
            var tris = rig.ActiveMesh.Triangles;
            var wireCol = Theme.Hex(0x16A34A).WithAlpha(0.75f);
            for (var t = 0; t < rig.ActiveMesh.TriangleCount; t++)
            {
                var a = verts[tris[(t * 3) + 0]];
                var b = verts[tris[(t * 3) + 1]];
                var c = verts[tris[(t * 3) + 2]];
                Raylib.DrawLineEx(a, b, 1.1f, wireCol);
                Raylib.DrawLineEx(b, c, 1.1f, wireCol);
                Raylib.DrawLineEx(c, a, 1.1f, wireCol);
            }
        }

        // 2) Volumes de colisão (PR-RIG-LALA: Broadphase azul tracejado, Hurtbox vermelha corporal, Hitboxes azuis nas pontas)
        if ((flags & LalaRigDebugFlags.CollisionVolumes) != 0)
        {
            var col = rig.Collisions;
            var aabb = new Rectangle(col.BroadphaseAabb.X, col.BroadphaseAabb.Y, col.BroadphaseAabb.Width, col.BroadphaseAabb.Height);
            Raylib.DrawRectangleLinesEx(aabb, 1.8f, Theme.Primary.WithAlpha(0.80f));

            // Hurtbox corporal (vermelha — ~65% tronco)
            Raylib.DrawCircleV(col.BodyHurtbox.Center, col.BodyHurtbox.Radius, Theme.Red.WithAlpha(0.24f));
            Raylib.DrawCircleLines((int)col.BodyHurtbox.Center.X, (int)col.BodyHurtbox.Center.Y, col.BodyHurtbox.Radius, Theme.Red);

            // Hitboxes positivas (pontas das asas e cabeça)
            DrawDebugHitbox(col.WingTipLHitbox, Theme.Primary);
            DrawDebugHitbox(col.WingTipRHitbox, Theme.Primary);
            DrawDebugHitbox(col.HeadHitbox, Theme.Hex(0x0EA5E9));
        }

        // 3) 15 ossos do LalaSkeleton2D + Ponto Pivô Verde de Ancoragem (0, 0) + Socket da Bússola
        if ((flags & LalaRigDebugFlags.BonesAndSockets) != 0)
        {
            for (var i = 1; i < LalaSkeleton2D.BoneCount; i++)
            {
                var parentIdx = LalaSkeleton2D.GetParentIndex((LalaBoneId)i);
                var pPos = sk.GetBoneWorldPosition((LalaBoneId)parentIdx);
                var cPos = sk.GetBoneWorldPosition((LalaBoneId)i);
                Raylib.DrawLineEx(pPos, cPos, 2.0f, EyeRingGold.WithAlpha(0.90f));
            }

            for (var i = 1; i < LalaSkeleton2D.BoneCount; i++)
            {
                var pos = sk.GetBoneWorldPosition((LalaBoneId)i);
                Raylib.DrawCircleV(pos, 3.8f, ToonPalette.Ink);
                Raylib.DrawCircleV(pos, 2.6f, EyeRingGold);
            }

            // Ponto pivô VERDE canônico de ancoragem (0, 0)
            var pivot = sk.GetBoneWorldPosition(LalaBoneId.RootGroundPivot);
            Raylib.DrawCircleV(pivot, 6.0f, ToonPalette.Ink);
            Raylib.DrawCircleV(pivot, 4.4f, Theme.Hex(0x22C55E));

            // Anel magenta no socket persistente da bússola
            var anklet = sk.GetSocketPose(LalaSocketId.AnkletCompassL).Position;
            Raylib.DrawCircleLines((int)anklet.X, (int)anklet.Y, MathF.Max(7f, 4.5f * s), Theme.Pink);
        }

        // 4) Cadeia XPBD do topete (p0 -> p1 -> p2)
        if ((flags & LalaRigDebugFlags.XpbdCrest) != 0)
        {
            var crest = rig.Crest;
            var crestCol = crest.UsedBakedAnalyticalFallback ? Theme.Orange : Theme.Hex(0xA855F7);
            Raylib.DrawLineEx(crest.AnchorWorld, crest.MidWorld, 2.4f, crestCol);
            Raylib.DrawLineEx(crest.MidWorld, crest.TipWorld, 2.4f, crestCol);
            Raylib.DrawCircleV(crest.AnchorWorld, 3.6f, ToonPalette.Ink);
            Raylib.DrawCircleV(crest.MidWorld, 3.8f, crestCol);
            Raylib.DrawCircleV(crest.TipWorld, 4.2f, crestCol);
        }
    }

    private static void DrawDebugHitbox(LalaCircle2D c, Color col)
    {
        Raylib.DrawCircleV(c.Center, c.Radius, col.WithAlpha(0.18f));
        Raylib.DrawCircleLines((int)c.Center.X, (int)c.Center.Y, c.Radius, col);
    }

    private static Vector2 RotateLocal(Vector2 origin, Vector2 local, float rad)
    {
        var (sin, cos) = MathF.SinCos(rad);
        return origin + new Vector2((local.X * cos) - (local.Y * sin), (local.X * sin) + (local.Y * cos));
    }
}
