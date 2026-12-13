using System.Numerics;
using AlphaKids.Domain.Simulation;

namespace AlphaKids.Domain.Toon.Lala;

/// <summary>Os 15 ossos canônicos do esqueleto 2D da Lalá (<c>PR-RIG-LALA</c> / T-GDD §4.1).</summary>
public enum LalaBoneId : byte
{
    RootGroundPivot = 0,
    Pelvis = 1,
    TailBase = 2,
    TailTip = 3,
    LegLeft = 4,
    LegRight = 5,
    SpineChest = 6,
    WingLShoulder = 7,
    WingLElbow = 8,
    WingLTip = 9,
    WingRShoulder = 10,
    WingRElbow = 11,
    WingRTip = 12,
    Neck = 13,
    Head = 14,
}

/// <summary>Sockets fixos ancorados ao esqueleto da Lalá (T-GDD §4.1).</summary>
public enum LalaSocketId : byte
{
    /// <summary>Bússola dourada SEMPRE visível no tornozelo anatômico esquerdo (nunca espelha o mostrador!).</summary>
    AnkletCompassL = 0,

    /// <summary>Ponta da asa esquerda para segurar a bússola aberta (Dúvida Gentil) ou mapa brilhante (Mapa-Múndi).</summary>
    PropHandL = 1,

    /// <summary>Âncora do topete físico XPBD no topo da cabeça.</summary>
    CrestAnchor = 2,

    /// <summary>Centro do conjunto ocular (íris, brilho, estrela de vitória e piscada).</summary>
    EyeRig = 3,

    /// <summary>Pivô da mandíbula inferior do bico para lip-sync (0°..22°).</summary>
    BeakLower = 4,

    /// <summary>Coroa acima da cabeça para emissão das 3 estrelas douradas em Vitória!.</summary>
    HeadFx = 5,
}

/// <summary>Transformação afim 2D (posição + cosseno/seno + escala) usada em FK e Linear Blend Skinning.</summary>
public readonly record struct LalaBoneTransform2D(
    Vector2 Position,
    float RotationRad,
    float Cos,
    float Sin,
    float Scale)
{
    /// <summary>Aplica esta transformação a um ponto em espaço local do osso (0 B alocados).</summary>
    public Vector2 TransformPoint(Vector2 localPoint)
    {
        var sx = localPoint.X * Scale;
        var sy = localPoint.Y * Scale;
        return new Vector2(
            Position.X + (sx * Cos) - (sy * Sin),
            Position.Y + (sx * Sin) + (sy * Cos));
    }

    public static LalaBoneTransform2D Create(Vector2 position, float rotationRad, float scale)
    {
        var (sin, cos) = MathF.SinCos(rotationRad);
        return new LalaBoneTransform2D(position, rotationRad, cos, sin, scale);
    }
}

/// <summary>Pose resolvida de um socket em coordenadas de mundo.</summary>
/// <param name="Position">Posição mundial do socket.</param>
/// <param name="RotationRad">Orientação em radianos.</param>
/// <param name="Mirrored">Verdadeiro se o sprite anexo deve espelhar horizontalmente (SEMPRE falso na bússola!).</param>
/// <param name="DrawInForeground">Ordem relativa frente/trás (mantém o tornozelo esquerdo visível ao virar à esquerda).</param>
public readonly record struct LalaSocketPose(
    Vector2 Position,
    float RotationRad,
    bool Mirrored,
    bool DrawInForeground);

/// <summary>Retângulo simples de domínio (sem dependência de Raylib) para proteção da Zona A e Broadphase.</summary>
public readonly record struct LalaRect2D(float X, float Y, float Width, float Height)
{
    public float Left => X;
    public float Top => Y;
    public float Right => X + Width;
    public float Bottom => Y + Height;

    public bool Contains(Vector2 p) => p.X >= X && p.X <= Right && p.Y >= Y && p.Y <= Bottom;
}

/// <summary>Círculo de colisão 2D para Hurtbox corporal e Hitboxes das pontas das asas/cabeça.</summary>
public readonly record struct LalaCircle2D(Vector2 Center, float Radius);

/// <summary>
/// Volumes de colisão sincronizados com o esqueleto da Lalá (<c>PR-RIG-LALA</c> / T-GDD §4.5):
/// Hurtbox corporal restrita ao tronco (~65% da largura: pontas das penas, cauda e topete nunca recebem dano)
/// e 3 Hitboxes positivas sincronizadas com as pontas das asas e cabeça.
/// </summary>
public readonly record struct LalaCollisionVolumes(
    LalaRect2D BroadphaseAabb,
    LalaCircle2D BodyHurtbox,
    LalaCircle2D WingTipLHitbox,
    LalaCircle2D WingTipRHitbox,
    LalaCircle2D HeadHitbox);

/// <summary>
/// Esqueleto 2D de <b>15 ossos</b> da Lalá (<c>PR-RIG-LALA</c> / T-GDD §4.1 &amp; §4.5):
/// <list type="bullet">
///   <item>Altura ereta canônica de <b>1,5 blocos (<c>48 px</c> em 1×)</b> com ponto pivô verde <c>(0, 0)</c> entre as garras.</item>
///   <item>Cinemática direta (FK) hierárquica + <b>2-Bone IK analítico</b> para apontamento das asas (com clamp estrito fora da Zona A).</item>
///   <item>Invariante anatômico da <b>bússola dourada no tornozelo esquerdo</b> (<c>anklet_compass_l</c>): jamais some nem espelha o mostrador.</item>
///   <item>Buffers pré-alocados: <b>0 B alocados por quadro</b> em todo o ciclo de atualização.</item>
/// </list>
/// </summary>
public sealed class LalaSkeleton2D
{
    public const int BoneCount = 15;
    public const int SocketCount = 6;

    /// <summary>Altura canônica da Lalá em repouso em 1×: 1,5 blocos × 32 px = 48 px.</summary>
    public const float CanonicalRestHeightPx = 48f;

    /// <summary>Altura de 1 bloco modular da grade do jogo (32 px virtuais em 1×).</summary>
    public const float BlockSizePx = 32f;

    /// <summary>Raio da cabeça em 1× (usado para altura total até o topo do crânio e Hitbox).</summary>
    public const float HeadRadiusPx = 9f;

    /// <summary>Comprimento do segmento superior da asa (ombro → cotovelo) em 1×.</summary>
    public const float WingUpperLengthPx = 10.0f;

    /// <summary>Comprimento do segmento distal da asa (cotovelo → ponta das penas) em 1×.</summary>
    public const float WingLowerLengthPx = 13.0f;

    private static readonly int[] ParentIndices =
    [
        -1, // 0: RootGroundPivot
        0,  // 1: Pelvis
        1,  // 2: TailBase
        2,  // 3: TailTip
        1,  // 4: LegLeft
        1,  // 5: LegRight
        1,  // 6: SpineChest
        6,  // 7: WingLShoulder
        7,  // 8: WingLElbow
        8,  // 9: WingLTip
        6,  // 10: WingRShoulder
        10, // 11: WingRElbow
        11, // 12: WingRTip
        6,  // 13: Neck
        13, // 14: Head
    ];

    /// <summary>Offsets locais em repouso (1×, olhando para a direita, pivô verde em (0, 0) na base das garras).</summary>
    private static readonly Vector2[] RestLocalOffsets =
    [
        new(0f, 0f),     // 0: RootGroundPivot (pivô verde no chão)
        new(0f, -11f),   // 1: Pelvis -> (0, -11)
        new(-6f, 2f),    // 2: TailBase -> (-6, -9)
        new(-15f, 12f),  // 3: TailTip -> (-21, +3)
        new(-3f, 6f),    // 4: LegLeft -> (-3, -5), garra em (-3, 0)
        new(4f, 6f),     // 5: LegRight -> (+4, -5), garra em (+5, 0)
        new(0f, -11f),   // 6: SpineChest -> (0, -22)
        new(-5f, -2f),   // 7: WingLShoulder -> (-5, -24)
        new(-9f, -4f),   // 8: WingLElbow -> (-14, -28)
        new(-11f, -7f),  // 9: WingLTip -> (-25, -35)
        new(6f, -2f),    // 10: WingRShoulder -> (+6, -24)
        new(9f, -4f),    // 11: WingRElbow -> (+15, -28)
        new(11f, -7f),   // 12: WingRTip -> (+26, -35)
        new(1f, -10f),   // 13: Neck -> (+1, -32)
        new(1f, -7f),    // 14: Head -> (+2, -39), topo da cabeça em Y = -48 (1,5 blocos exatos!)
    ];

    private readonly float[] _localRotations = new float[BoneCount];
    private readonly Vector2[] _localOffsets = new Vector2[BoneCount];
    private readonly LalaBoneTransform2D[] _worldTransforms = new LalaBoneTransform2D[BoneCount];
    private readonly LalaBoneTransform2D[] _bindWorldTransforms = new LalaBoneTransform2D[BoneCount];
    private readonly LalaSocketPose[] _sockets = new LalaSocketPose[SocketCount];

    private InertialSpring2D _wingRightIkSpring = new(halfLifeSeconds: 0.14f);
    private InertialSpring2D _wingLeftIkSpring = new(halfLifeSeconds: 0.14f);
    private Vector2 _lastRightIkTarget;
    private Vector2 _lastLeftIkTarget;
    private bool _hasRightIkTarget;
    private bool _hasLeftIkTarget;

    public LalaSkeleton2D()
    {
        FacingDir = 1;
        Scale = 1f;
        ResetLocalPose();
        ComputeBindPose();
        EvaluateForwardKinematics();
    }

    /// <summary>Posição mundial do ponto pivô verde <c>(0, 0)</c> na base das garras.</summary>
    public Vector2 RootPosition { get; set; }

    /// <summary>Escala uniforme do rig (1.0 = 48 px virtuais de altura).</summary>
    public float Scale { get; set; }

    /// <summary>Escala elástica de squash &amp; stretch com volume preservado (<c>det(S) = 1</c>).</summary>
    public Vector2 SquashScale { get; set; } = Vector2.One;

    /// <summary>Direção do olhar: <c>+1</c> (direita) ou <c>-1</c> (esquerda). A bússola do tornozelo esquerdo NUNCA some.</summary>
    public int FacingDir { get; set; }

    /// <summary>Ângulo atual da mandíbula inferior do bico em graus (<c>0°..22°</c> para lip-sync).</summary>
    public float BeakLowerAngleDeg { get; set; }

    /// <summary>Posições de repouso (bind pose em 1×) de cada um dos 15 ossos.</summary>
    public ReadOnlySpan<LalaBoneTransform2D> BindPoseTransforms => _bindWorldTransforms;

    /// <summary>Transformações mundiais correntes de cada um dos 15 ossos.</summary>
    public ReadOnlySpan<LalaBoneTransform2D> WorldTransforms => _worldTransforms;

    /// <summary>Índice do osso pai (-1 para <see cref="LalaBoneId.RootGroundPivot"/>).</summary>
    public static int GetParentIndex(LalaBoneId bone) => ParentIndices[(int)bone];

    /// <summary>Offset local de repouso em 1× de um osso.</summary>
    public static Vector2 GetRestLocalOffset(LalaBoneId bone) => RestLocalOffsets[(int)bone];

    /// <summary>Retorna a transformação mundial resolvida de um osso.</summary>
    public LalaBoneTransform2D GetWorldTransform(LalaBoneId bone) => _worldTransforms[(int)bone];

    /// <summary>Retorna a posição mundial de um osso.</summary>
    public Vector2 GetBoneWorldPosition(LalaBoneId bone) => _worldTransforms[(int)bone].Position;

    /// <summary>Retorna a pose mundial de um socket canônico (ex.: <see cref="LalaSocketId.AnkletCompassL"/>).</summary>
    public LalaSocketPose GetSocketPose(LalaSocketId socket) => _sockets[(int)socket];

    /// <summary>Retorna a altura ereta atual medida do pivô verde até o topo da cabeça (em px virtuais).</summary>
    public float CurrentStandingHeightPx
    {
        get
        {
            var pivotY = _worldTransforms[(int)LalaBoneId.RootGroundPivot].Position.Y;
            var headTopY = _worldTransforms[(int)LalaBoneId.Head].Position.Y - (HeadRadiusPx * MathF.Max(0.01f, Scale));
            return MathF.Max(0f, pivotY - headTopY);
        }
    }

    /// <summary>Restaura rotações e deslocamentos locais à pose canônica de repouso (0 B alocados).</summary>
    public void ResetLocalPose()
    {
        Array.Clear(_localRotations, 0, BoneCount);
        for (var i = 0; i < BoneCount; i++)
            _localOffsets[i] = RestLocalOffsets[i];
    }

    /// <summary>Define a rotação local (em radianos) de um osso antes de <see cref="EvaluateForwardKinematics"/>.</summary>
    public void SetLocalRotation(LalaBoneId bone, float radians)
    {
        _localRotations[(int)bone] = float.IsFinite(radians) ? radians : 0f;
    }

    /// <summary>Soma um deslocamento local extra (ex.: respiração em <c>Pelvis</c>) sobre o offset de repouso.</summary>
    public void AddLocalOffset(LalaBoneId bone, Vector2 delta)
    {
        if (!float.IsFinite(delta.X) || !float.IsFinite(delta.Y))
            return;
        _localOffsets[(int)bone] = RestLocalOffsets[(int)bone] + delta;
    }

    /// <summary>
    /// Executa a Cinemática Direta (FK) nos 15 ossos em ordem topológica estrita e atualiza todos os 6 sockets,
    /// aplicando a regra de espelhamento não-destrutivo da bússola do tornozelo esquerdo (<c>anklet_compass_l</c>).
    /// </summary>
    public void EvaluateForwardKinematics()
    {
        var facing = FacingDir < 0 ? -1f : 1f;
        var scale = MathF.Max(0.05f, float.IsFinite(Scale) ? Scale : 1f);
        var sqX = Math.Clamp(float.IsFinite(SquashScale.X) ? SquashScale.X : 1f, 0.70f, 1.40f);
        var sqY = Math.Clamp(float.IsFinite(SquashScale.Y) ? SquashScale.Y : 1f, 0.70f, 1.40f);

        // Raiz: ponto pivô verde (0, 0) no plano das garras
        _worldTransforms[0] = LalaBoneTransform2D.Create(RootPosition, _localRotations[0] * facing, scale);

        for (var i = 1; i < BoneCount; i++)
        {
            var parentIdx = ParentIndices[i];
            var parent = _worldTransforms[parentIdx];
            var local = _localOffsets[i];

            // Espelhamento horizontal do corpo preserva a orientação anatômica das pernas:
            // ao virar para a esquerda (facing = -1), a perna esquerda anatômica passa à frente (visível)!
            var signedX = local.X * facing * sqX;
            var signedY = local.Y * sqY;
            var worldPos = parent.TransformPoint(new Vector2(signedX, signedY));
            var worldRot = parent.RotationRad + (_localRotations[i] * facing);

            _worldTransforms[i] = LalaBoneTransform2D.Create(worldPos, worldRot, scale);
        }

        UpdateSockets(facing, scale);
    }

    /// <summary>
    /// Resolve <b>2-Bone IK analítico</b> (<see cref="InverseKinematics2D.SolveTwoBone"/>) na asa esquerda ou direita
    /// suavizado por <see cref="InertialSpring2D"/> (<c>τ = 0,14 s</c>), respeitando clamp estrito fora da
    /// <paramref name="protectedZoneA"/> para jamais encobrir sílabas/vogais de leitura.
    /// </summary>
    public TwoBoneIkResult ApplyWingTwoBoneIk(
        bool isRightWing,
        Vector2 targetWorld,
        float dt,
        LalaRect2D? protectedZoneA = null,
        float zoneAMarginPx = 10f)
    {
        var shoulderBone = isRightWing ? LalaBoneId.WingRShoulder : LalaBoneId.WingLShoulder;
        var elbowBone = isRightWing ? LalaBoneId.WingRElbow : LalaBoneId.WingLElbow;
        var tipBone = isRightWing ? LalaBoneId.WingRTip : LalaBoneId.WingLTip;

        var shoulderPos = _worldTransforms[(int)shoulderBone].Position;
        var safeTarget = protectedZoneA is { } zoneA
            ? ClampOutsideRect(targetWorld, shoulderPos, zoneA, MathF.Max(2f, zoneAMarginPx))
            : targetWorld;

        ref var spring = ref (isRightWing ? ref _wingRightIkSpring : ref _wingLeftIkSpring);
        ref var lastTarget = ref (isRightWing ? ref _lastRightIkTarget : ref _lastLeftIkTarget);
        ref var hasLast = ref (isRightWing ? ref _hasRightIkTarget : ref _hasLeftIkTarget);

        if (!hasLast)
        {
            lastTarget = safeTarget;
            hasLast = true;
            spring.Reset();
        }
        else if (Vector2.DistanceSquared(lastTarget, safeTarget) > 4f)
        {
            var prevEvaluated = spring.Evaluate(lastTarget);
            spring.TriggerTransition(prevEvaluated, spring.Velocity, safeTarget, Vector2.Zero, halfLifeSeconds: 0.14f);
            lastTarget = safeTarget;
        }

        spring.Advance(Math.Clamp(dt, 0f, 0.05f));
        var smoothedTarget = spring.Evaluate(safeTarget);
        if (protectedZoneA is { } z2)
            smoothedTarget = ClampOutsideRect(smoothedTarget, shoulderPos, z2, MathF.Max(2f, zoneAMarginPx));

        var scale = MathF.Max(0.05f, Scale);
        var l1 = WingUpperLengthPx * scale;
        var l2 = WingLowerLengthPx * scale;
        var facing = FacingDir < 0 ? -1 : 1;
        var bendClockwise = isRightWing ? (facing > 0) : (facing < 0);

        var ik = InverseKinematics2D.SolveTwoBone(shoulderPos, smoothedTarget, l1, l2, bendClockwise);

        _worldTransforms[(int)shoulderBone] = LalaBoneTransform2D.Create(shoulderPos, ik.UpperAngleRad, scale);
        _worldTransforms[(int)elbowBone] = LalaBoneTransform2D.Create(ik.Elbow, ik.LowerAngleRad, scale);
        _worldTransforms[(int)tipBone] = LalaBoneTransform2D.Create(ik.EndEffector, ik.LowerAngleRad, scale);

        // Atualiza o socket prop_hand_l quando a asa esquerda é movida por IK
        if (!isRightWing)
        {
            _sockets[(int)LalaSocketId.PropHandL] = new LalaSocketPose(
                ik.EndEffector,
                ik.LowerAngleRad,
                Mirrored: false,
                DrawInForeground: true);
        }

        return ik;
    }

    /// <summary>Limpa a memória de inércia de IK das asas (chamado ao sair do modo de apontamento).</summary>
    public void ClearWingIkTargets()
    {
        _hasRightIkTarget = false;
        _hasLeftIkTarget = false;
        _wingRightIkSpring.Reset();
        _wingLeftIkSpring.Reset();
    }

    /// <summary>
    /// Calcula os volumes sincronizados de colisão (T-GDD §4.5):
    /// Broadphase <c>44×50 px</c>, Hurtbox corporal estreita (<c>r = 12,5 px</c>) e 3 Hitboxes positivas
    /// acompanhando em tempo real <c>wing_l_tip</c>, <c>wing_r_tip</c> e <c>head</c>.
    /// </summary>
    public LalaCollisionVolumes ComputeCollisionVolumes()
    {
        var scale = MathF.Max(0.05f, Scale);
        var pivot = _worldTransforms[(int)LalaBoneId.RootGroundPivot].Position;
        var w = 44f * scale;
        var h = 50f * scale;
        var aabb = new LalaRect2D(pivot.X - (w * 0.5f), pivot.Y - h, w, h);

        var bodyHurtbox = new LalaCircle2D(pivot + new Vector2(0f, -21f * scale), 12.5f * scale);
        var wingLHitbox = new LalaCircle2D(_worldTransforms[(int)LalaBoneId.WingLTip].Position, 8f * scale);
        var wingRHitbox = new LalaCircle2D(_worldTransforms[(int)LalaBoneId.WingRTip].Position, 8f * scale);
        var headHitbox = new LalaCircle2D(_worldTransforms[(int)LalaBoneId.Head].Position, 10f * scale);

        return new LalaCollisionVolumes(aabb, bodyHurtbox, wingLHitbox, wingRHitbox, headHitbox);
    }

    /// <summary>
    /// Impede que o alvo de apontamento da asa invada um cartão de leitura da Zona A:
    /// projeta o ponto para a borda externa mais próxima (+ margem) voltada para o ombro da Lalá.
    /// </summary>
    public static Vector2 ClampOutsideRect(Vector2 target, Vector2 origin, LalaRect2D zone, float marginPx)
    {
        var ex = zone.X - marginPx;
        var ey = zone.Y - marginPx;
        var er = zone.Right + marginPx;
        var eb = zone.Bottom + marginPx;

        if (target.X < ex || target.X > er || target.Y < ey || target.Y > eb)
            return target;

        // Projeta preferencialmente para a face voltada à Lalá (origem), mantendo o gesto natural de apontar
        var cx = zone.X + (zone.Width * 0.5f);
        var cy = zone.Y + (zone.Height * 0.5f);
        var dLeft = MathF.Abs(target.X - ex);
        var dRight = MathF.Abs(er - target.X);
        var dTop = MathF.Abs(target.Y - ey);
        var dBottom = MathF.Abs(eb - target.Y);

        if (origin.X <= zone.X)
            return new Vector2(ex, Math.Clamp(target.Y, ey, eb));
        if (origin.X >= zone.Right)
            return new Vector2(er, Math.Clamp(target.Y, ey, eb));

        if (dLeft <= dRight && dLeft <= dTop && dLeft <= dBottom)
            return new Vector2(ex, target.Y);
        if (dRight <= dTop && dRight <= dBottom)
            return new Vector2(er, target.Y);
        if (dTop <= dBottom)
            return new Vector2(target.X, ey);
        return new Vector2(target.X, origin.Y < cy ? ey : eb);
    }

    private void ComputeBindPose()
    {
        _bindWorldTransforms[0] = LalaBoneTransform2D.Create(Vector2.Zero, 0f, 1f);
        for (var i = 1; i < BoneCount; i++)
        {
            var parent = _bindWorldTransforms[ParentIndices[i]];
            _bindWorldTransforms[i] = LalaBoneTransform2D.Create(parent.TransformPoint(RestLocalOffsets[i]), 0f, 1f);
        }
    }

    private void UpdateSockets(float facing, float scale)
    {
        var legL = _worldTransforms[(int)LalaBoneId.LegLeft];
        var wingLTip = _worldTransforms[(int)LalaBoneId.WingLTip];
        var head = _worldTransforms[(int)LalaBoneId.Head];

        // ★ INVARIANTE: Bússola SEMPRE ancorada no tornozelo esquerdo anatômico e NUNCA espelhada!
        // Quando facing == -1 (olhando para a esquerda), o tornozelo esquerdo fica no plano frontal (DrawInForeground = true).
        var ankletLocal = new Vector2(-1.2f * facing, 1.5f);
        _sockets[(int)LalaSocketId.AnkletCompassL] = new LalaSocketPose(
            legL.TransformPoint(ankletLocal),
            RotationRad: legL.RotationRad * 0.35f,
            Mirrored: false,
            DrawInForeground: true);

        _sockets[(int)LalaSocketId.PropHandL] = new LalaSocketPose(
            wingLTip.Position,
            wingLTip.RotationRad,
            Mirrored: false,
            DrawInForeground: true);

        _sockets[(int)LalaSocketId.CrestAnchor] = new LalaSocketPose(
            head.TransformPoint(new Vector2(-2f * facing, -8.5f)),
            head.RotationRad,
            Mirrored: facing < 0f,
            DrawInForeground: true);

        _sockets[(int)LalaSocketId.EyeRig] = new LalaSocketPose(
            head.TransformPoint(new Vector2(2.6f * facing, -1.8f)),
            head.RotationRad,
            Mirrored: facing < 0f,
            DrawInForeground: true);

        var beakRad = (BeakLowerAngleDeg * (MathF.PI / 180f)) * facing;
        _sockets[(int)LalaSocketId.BeakLower] = new LalaSocketPose(
            head.TransformPoint(new Vector2(6.5f * facing, 2.5f)),
            head.RotationRad + beakRad,
            Mirrored: facing < 0f,
            DrawInForeground: true);

        _sockets[(int)LalaSocketId.HeadFx] = new LalaSocketPose(
            head.TransformPoint(new Vector2(0f, -15f)),
            0f,
            Mirrored: false,
            DrawInForeground: true);

        _ = scale;
    }
}
