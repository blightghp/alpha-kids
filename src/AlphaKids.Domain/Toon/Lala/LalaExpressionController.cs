using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Simulation;

namespace AlphaKids.Domain.Toon.Lala;

/// <summary>As 6 expressões faciais e corporais canônicas da Lalá (<c>PR-RIG-LALA</c> / T-GDD §4.4).</summary>
public enum LalaExpression : byte
{
    /// <summary>Neutra: olhos abertos com brilho superior-esquerdo, piscada determinística, bico fechado relaxado.</summary>
    Neutral = 0,

    /// <summary>Vitória!: pupilas em estrela dourada, bico aberto sorridente, asas em V e 3 estrelas no socket head_fx.</summary>
    Victory = 1,

    /// <summary>Dúvida Gentil: sobrancelha curiosa, cabeça -13°, asa direita na têmpora e bússola aberta na asa esquerda.</summary>
    GentleDoubt = 2,

    /// <summary>Incentivo: tronco +4,5° à frente, sorriso acolhedor, asa estendida via 2-Bone IK apontando a sílaba.</summary>
    Encouraging = 3,

    /// <summary>Falando / Ativa: bico inferior + 8 visemas guiados por <c>CurrentSpeechAmplitude</c>, asas gesticulando em 12 FPS.</summary>
    Speaking = 4,

    /// <summary>Susto / Dano ("Ufa!"): olhos arregalados cômicos, topete eriçado, asa à testa por 350 ms (sem piscar vermelho).</summary>
    ComicStartle = 5,
}

/// <summary>Os 6 ciclos / cenários canônicos de movimento da Lalá (<c>PR-RIG-LALA</c> colunas 1, 3 e 4).</summary>
public enum LalaPoseMode : byte
{
    IdlePerched = 0,
    HoverAir = 1,
    FastFlight = 2,
    GlideDive = 3,
    WorldMapCarry = 4,
    TutorPerched = 5,
}

/// <summary>8 visemas fonéticos do bico para sincronia labial em tempo real (T-GDD §4.4).</summary>
public enum LalaViseme : byte
{
    Closed = 0,
    SlightOpen = 1,
    AhOpen = 2,
    EeWide = 3,
    OhRound = 4,
    OoPucker = 5,
    ConsonantTap = 6,
    JoySmile = 7,
}

/// <summary>Estado facial e de acessórios calculado pelo <see cref="LalaExpressionController"/> a cada quadro (0 B).</summary>
public readonly record struct LalaExpressionVisualState(
    LalaExpression Expression,
    LalaPoseMode PoseMode,
    LalaViseme Viseme,
    float BeakOpenAngleDeg,
    float EyeBlinkClosed01,
    bool StarPupils,
    bool WideStartleEyes,
    float EyebrowArch01,
    float CrestRuffle01,
    bool ShowHeldOpenCompass,
    bool ShowHeldWorldMap,
    bool ShowVictoryHeadStars,
    int FastFlightFrameIndex,
    float HeadTiltDeg,
    float ChestLeanDeg);

/// <summary>Entradas por quadro para o <see cref="LalaRigController"/> (struct leve, 0 B).</summary>
public readonly record struct LalaRigStepInput(
    Vector2 RootPosition,
    Vector2 Velocity,
    float Scale,
    int FacingDir,
    LalaExpression Expression,
    LalaPoseMode PoseMode,
    float SpeechAmplitude,
    Vector2? WingPointTargetWorld = null,
    LalaRect2D? ProtectedZoneA = null,
    bool UseLeftWingForPointing = false);

/// <summary>
/// Controlador das <b>6 expressões canônicas</b>, <b>8 visemas de lip-sync</b> (<c>0°..22°</c>) e transições suaves via
/// <see cref="InertialSpring1D"/> (<c>τ = 0,14 s</c>, sem salto brusco / <i>pop</i>) — T-GDD §4.4.
/// Estritamente <b>0 B alocados por quadro</b>.
/// </summary>
public sealed class LalaExpressionController
{
    public const float MaxBeakOpenDeg = 22f;
    public const float StartleDurationSeconds = 0.35f;
    public const int FastFlightFrameCount = 6;
    public const float TransitionHalfLifeSeconds = 0.14f;

    private LalaExpression _currentExpression = LalaExpression.Neutral;
    private LalaPoseMode _currentPose = LalaPoseMode.IdlePerched;

    // Molas de inercialização C1 (evitam qualquer "pop" ao alternar expressões ou poses)
    private InertialSpring1D _headTiltSpring = new(TransitionHalfLifeSeconds);
    private InertialSpring1D _chestLeanSpring = new(TransitionHalfLifeSeconds);
    private InertialSpring1D _wingLiftSpring = new(TransitionHalfLifeSeconds);
    private InertialSpring1D _beakOpenSpring = new(0.06f);
    private InertialSpring1D _squashSpring = new(0.11f);
    private InertialSpring1D _eyebrowSpring = new(TransitionHalfLifeSeconds);

    private float _elapsed;
    private float _startleTimer;
    private float _blinkCycleTimer;
    private float _nextBlinkInterval = 3.2f;
    private int _blinkSeedIndex;
    private float _lastTargetBeakDeg;

    public LalaExpressionVisualState CurrentState { get; private set; } = new(
        LalaExpression.Neutral,
        LalaPoseMode.IdlePerched,
        LalaViseme.Closed,
        0f,
        0f,
        false,
        false,
        0f,
        0f,
        false,
        false,
        false,
        0,
        0f,
        0f);

    public float SmoothedHeadTiltRad { get; private set; }
    public float SmoothedChestLeanRad { get; private set; }
    public float SmoothedWingLiftRad { get; private set; }
    public float SmoothedSquashAmount { get; private set; }

    /// <summary>Avança as molas, piscada determinística, lip-sync em tempo real e ciclo de voo (0 B alocados).</summary>
    public LalaExpressionVisualState Update(
        float dt,
        LalaExpression expression,
        LalaPoseMode poseMode,
        float speechAmplitude,
        float motionAmplitude)
    {
        var clampedDt = Math.Clamp(float.IsFinite(dt) ? dt : 0f, 0f, 0.05f);
        var amp = Math.Clamp(float.IsFinite(motionAmplitude) ? motionAmplitude : 1f, 0f, 1f);
        var speech = Math.Clamp(float.IsFinite(speechAmplitude) ? speechAmplitude : 0f, 0f, 1f);

        // Dispara inercialização C1 ao trocar expressão ou pose (zero pop!)
        if (expression != _currentExpression || poseMode != _currentPose)
        {
            var oldHead = SmoothedHeadTiltRad;
            var oldChest = SmoothedChestLeanRad;
            var oldWing = SmoothedWingLiftRad;
            var oldSquash = SmoothedSquashAmount;
            var oldBrow = CurrentState.EyebrowArch01;

            _currentExpression = expression;
            _currentPose = poseMode;

            GetBaseTargets(expression, poseMode, out var newHead, out var newChest, out var newWing, out var newBrow);
            _headTiltSpring.TriggerTransition(oldHead, _headTiltSpring.Velocity, newHead, 0f, TransitionHalfLifeSeconds);
            _chestLeanSpring.TriggerTransition(oldChest, _chestLeanSpring.Velocity, newChest, 0f, TransitionHalfLifeSeconds);
            _wingLiftSpring.TriggerTransition(oldWing, _wingLiftSpring.Velocity, newWing, 0f, TransitionHalfLifeSeconds);
            _eyebrowSpring.TriggerTransition(oldBrow, _eyebrowSpring.Velocity, newBrow, 0f, TransitionHalfLifeSeconds);

            if (expression == LalaExpression.Victory)
                _squashSpring.Impulse(0.14f * amp, 0.9f * amp, halfLifeSeconds: 0.12f);
            else if (expression == LalaExpression.ComicStartle)
            {
                _startleTimer = StartleDurationSeconds;
                _squashSpring.Impulse(-0.12f * amp, -0.7f * amp, halfLifeSeconds: 0.10f);
            }
            else
            {
                _squashSpring.TriggerTransition(oldSquash, _squashSpring.Velocity, 0f, 0f, 0.12f);
            }
        }

        _elapsed += clampedDt;
        if (_startleTimer > 0f)
            _startleTimer = MathF.Max(0f, _startleTimer - clampedDt);

        _headTiltSpring.Advance(clampedDt);
        _chestLeanSpring.Advance(clampedDt);
        _wingLiftSpring.Advance(clampedDt);
        _squashSpring.Advance(clampedDt);
        _eyebrowSpring.Advance(clampedDt);

        GetBaseTargets(expression, poseMode, out var targetHead, out var targetChest, out var targetWing, out var targetBrow);
        SmoothedHeadTiltRad = _headTiltSpring.Evaluate(targetHead);
        SmoothedChestLeanRad = _chestLeanSpring.Evaluate(targetChest);
        SmoothedWingLiftRad = _wingLiftSpring.Evaluate(targetWing);
        SmoothedSquashAmount = Math.Clamp(_squashSpring.Evaluate(0f), -0.18f, 0.20f);
        var eyebrow = Math.Clamp(_eyebrowSpring.Evaluate(targetBrow), 0f, 1f);

        // Piscada determinística (intervalos 2,4–5,6 s, sem Random global!)
        var blinkClosed = AdvanceDeterministicBlink(clampedDt, expression);

        // Lip-sync real: 8 visemas + abertura do bico inferior em 0°..22° guiada por CurrentSpeechAmplitude
        var (viseme, targetBeakDeg) = ResolveLipSync(expression, speech, _elapsed);
        if (MathF.Abs(targetBeakDeg - _lastTargetBeakDeg) > 0.25f)
        {
            var prevBeak = CurrentState.BeakOpenAngleDeg;
            _beakOpenSpring.TriggerTransition(prevBeak, _beakOpenSpring.Velocity, targetBeakDeg, 0f, halfLifeSeconds: 0.055f);
            _lastTargetBeakDeg = targetBeakDeg;
        }

        // Avança depois de retarget: com o alvo mudando em todo quadro (fala), avançar antes deixava o bico parado.
        _beakOpenSpring.Advance(clampedDt);
        var beakOpenDeg = Math.Clamp(_beakOpenSpring.Evaluate(targetBeakDeg), 0f, MaxBeakOpenDeg);

        // Ciclo de 6 frames para Voo Rápido (T-GDD §5.2 / PR-RIG-LALA)
        var fastFlightFrame = ((int)MathF.Floor(_elapsed * 12f)) % FastFlightFrameCount;

        var crestRuffle = expression == LalaExpression.ComicStartle
            ? (_startleTimer > 0f ? 1.0f : 0.72f)
            : 0f;

        CurrentState = new LalaExpressionVisualState(
            Expression: expression,
            PoseMode: poseMode,
            Viseme: viseme,
            BeakOpenAngleDeg: beakOpenDeg,
            EyeBlinkClosed01: blinkClosed,
            StarPupils: expression == LalaExpression.Victory,
            WideStartleEyes: expression == LalaExpression.ComicStartle,
            EyebrowArch01: eyebrow,
            CrestRuffle01: crestRuffle,
            ShowHeldOpenCompass: expression == LalaExpression.GentleDoubt,
            ShowHeldWorldMap: poseMode == LalaPoseMode.WorldMapCarry,
            ShowVictoryHeadStars: expression == LalaExpression.Victory,
            FastFlightFrameIndex: fastFlightFrame,
            HeadTiltDeg: SmoothedHeadTiltRad * (180f / MathF.PI),
            ChestLeanDeg: SmoothedChestLeanRad * (180f / MathF.PI));

        return CurrentState;
    }

    /// <summary>Resolve o visema fonético (8 estados) e o ângulo de abertura da mandíbula (<c>0°..22°</c>).</summary>
    public static (LalaViseme Viseme, float AngleDeg) ResolveLipSync(
        LalaExpression expression,
        float speechAmplitude,
        float elapsedSeconds)
    {
        var amp = Math.Clamp(speechAmplitude, 0f, 1f);

        if (expression == LalaExpression.Speaking || amp > 0.04f)
        {
            var effectiveAmp = expression == LalaExpression.Speaking
                ? MathF.Max(amp, 0.16f + (0.28f * MathF.Abs(MathF.Sin(elapsedSeconds * 8.8f))))
                : amp;
            var deg = Math.Clamp(effectiveAmp * MaxBeakOpenDeg, 0f, MaxBeakOpenDeg);
            var step = (int)MathF.Floor(elapsedSeconds * 12f);

            LalaViseme viseme;
            if (effectiveAmp < 0.08f)
                viseme = LalaViseme.Closed;
            else if (effectiveAmp < 0.22f)
                viseme = (step & 1) == 0 ? LalaViseme.ConsonantTap : LalaViseme.SlightOpen;
            else if (effectiveAmp < 0.48f)
                viseme = (step % 3) switch
                {
                    0 => LalaViseme.EeWide,
                    1 => LalaViseme.OoPucker,
                    _ => LalaViseme.SlightOpen,
                };
            else if (effectiveAmp < 0.74f)
                viseme = (step & 1) == 0 ? LalaViseme.OhRound : LalaViseme.EeWide;
            else
                viseme = LalaViseme.AhOpen;

            return (viseme, deg);
        }

        return expression switch
        {
            LalaExpression.Victory => (LalaViseme.JoySmile, 15.5f),
            LalaExpression.GentleDoubt => (LalaViseme.SlightOpen, 5.5f),
            LalaExpression.Encouraging => (LalaViseme.JoySmile, 7.5f),
            LalaExpression.ComicStartle => (LalaViseme.OhRound, 13.5f),
            _ => (LalaViseme.Closed, 0f),
        };
    }

    private float AdvanceDeterministicBlink(float dt, LalaExpression expression)
    {
        if (expression is LalaExpression.Victory or LalaExpression.ComicStartle)
            return 0f;

        _blinkCycleTimer += dt;
        const float blinkDuration = 0.14f;
        if (_blinkCycleTimer >= _nextBlinkInterval + blinkDuration)
        {
            _blinkCycleTimer = 0f;
            _blinkSeedIndex = (_blinkSeedIndex + 1) & 7;
            // Intervalos determinísticos cobrindo exatamente 2,4 s .. 5,6 s (T-GDD §4.4)
            _nextBlinkInterval = 2.4f + (((_blinkSeedIndex * 5) % 8) * (3.2f / 7f));
        }

        if (_blinkCycleTimer < _nextBlinkInterval)
            return 0f;

        var u = (_blinkCycleTimer - _nextBlinkInterval) / blinkDuration;
        return MathF.Sin(Math.Clamp(u, 0f, 1f) * MathF.PI);
    }

    private static void GetBaseTargets(
        LalaExpression expression,
        LalaPoseMode poseMode,
        out float headTiltRad,
        out float chestLeanRad,
        out float wingLiftRad,
        out float eyebrowArch)
    {
        const float degToRad = MathF.PI / 180f;

        headTiltRad = expression switch
        {
            LalaExpression.GentleDoubt => -13f * degToRad,
            LalaExpression.Encouraging => 3f * degToRad,
            LalaExpression.Victory => -5f * degToRad,
            LalaExpression.ComicStartle => -9f * degToRad,
            _ => 0f,
        };

        chestLeanRad = expression switch
        {
            LalaExpression.Encouraging => 4.5f * degToRad,
            LalaExpression.ComicStartle => -7f * degToRad,
            LalaExpression.Victory => -3f * degToRad,
            _ => 0f,
        };

        if (poseMode == LalaPoseMode.FastFlight)
            chestLeanRad += 34f * degToRad;
        else if (poseMode == LalaPoseMode.GlideDive)
            chestLeanRad += 20f * degToRad;
        else if (poseMode == LalaPoseMode.WorldMapCarry)
            chestLeanRad += 16f * degToRad;

        // Ângulo da asa direita (negativo = sobe em V aberto; positivo = recolhe ao lado do corpo em 3/4)
        wingLiftRad = expression switch
        {
            LalaExpression.Victory => -0.34f,
            LalaExpression.Speaking => -0.22f,
            LalaExpression.Encouraging => 0.10f,
            LalaExpression.GentleDoubt => 0.28f,
            LalaExpression.ComicStartle => -0.18f,
            _ => 0.72f,
        };

        eyebrowArch = expression switch
        {
            LalaExpression.GentleDoubt => 0.92f,
            LalaExpression.Encouraging => 0.45f,
            LalaExpression.ComicStartle => 1.0f,
            _ => 0f,
        };
    }
}

/// <summary>
/// Orquestrador unificado de domínio da Lalá (<see cref="LalaSkeleton2D"/> + <see cref="LalaDeformableMesh2D"/>
/// escalável nos 4 perfis + <see cref="LalaCrestXpbdChain"/> + <see cref="LalaExpressionController"/>).
/// Pré-aloca as 4 malhas por perfil uma única vez para garantir <b>0 B alocados por quadro</b> em 12.000+ ticks,
/// inclusive ao trocar entre <c>LOW / MÉDIO / ALTO / MUITO ALTO</c> em tempo real.
/// </summary>
public sealed class LalaRigController
{
    private readonly LalaDeformableMesh2D[] _meshesByLevel;
    private float _elapsed;

    public LalaRigController()
    {
        Skeleton = new LalaSkeleton2D();
        Crest = new LalaCrestXpbdChain();
        Expressions = new LalaExpressionController();
        _meshesByLevel =
        [
            LalaDeformableMesh2D.ForLevel(GraphicsQualityLevel.Low),
            LalaDeformableMesh2D.ForLevel(GraphicsQualityLevel.Medium),
            LalaDeformableMesh2D.ForLevel(GraphicsQualityLevel.High),
            LalaDeformableMesh2D.ForLevel(GraphicsQualityLevel.VeryHigh),
        ];
        ActiveMesh = _meshesByLevel[(int)GraphicsQualityLevel.Medium];
        Collisions = Skeleton.ComputeCollisionVolumes();
    }

    public LalaSkeleton2D Skeleton { get; }
    public LalaCrestXpbdChain Crest { get; }
    public LalaExpressionController Expressions { get; }
    public LalaDeformableMesh2D ActiveMesh { get; private set; }
    public LalaCollisionVolumes Collisions { get; private set; }
    public LalaExpressionVisualState VisualState => Expressions.CurrentState;
    public float ElapsedTime => _elapsed;

    /// <summary>
    /// Executa 1 passo completo do rig 2D da Lalá (expressões → FK 15 ossos → 2-Bone IK → LBS 2D → XPBD topete → Hitbox/Hurtbox).
    /// Estritamente <b>0 B alocados por quadro</b> em todos os 4 perfis.
    /// </summary>
    public void Step(float dt, in LalaRigStepInput input, GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var clampedDt = Math.Clamp(float.IsFinite(dt) ? dt : 0f, 0f, 0.05f);
        // No Conforto o corpo para (respiração, pulo, cauda, asas); expressão, piscada e bico continuam
        var amp = profile.DecorativeMotionAmplitude;
        var flapAmp = profile.VisualComfortModeActive ? 0f : MathF.Max(0.35f, amp);
        _elapsed += clampedDt;

        // 1) Expressões faciais/corporais, lip-sync 0°..22° e transições C1 (InertialSpring1D)
        var visual = Expressions.Update(clampedDt, input.Expression, input.PoseMode, input.SpeechAmplitude, amp);

        // 2) Monta pose local dos 15 ossos (cadência "em dois" 12 FPS para gestos expressivos)
        var steppedTime = MathF.Floor(_elapsed * 12f) / 12f;
        Skeleton.ResetLocalPose();
        Skeleton.RootPosition = input.RootPosition;
        Skeleton.Scale = MathF.Max(0.05f, float.IsFinite(input.Scale) ? input.Scale : 1f);
        Skeleton.FacingDir = input.FacingDir < 0 ? -1 : 1;
        Skeleton.BeakLowerAngleDeg = visual.BeakOpenAngleDeg;
        Skeleton.SquashScale = CartoonMotion.SquashStretch(Expressions.SmoothedSquashAmount * amp);

        var breathBob = input.PoseMode == LalaPoseMode.IdlePerched
            ? MathF.Sin(_elapsed * 2.8f) * 1.5f * amp
            : MathF.Sin(_elapsed * 5.2f) * 2.2f * amp;

        var hopOffsetY = input.Expression == LalaExpression.Victory
            ? -MathF.Abs(MathF.Sin(_elapsed * 6.0f)) * 4.5f * amp
            : 0f;

        Skeleton.AddLocalOffset(LalaBoneId.Pelvis, new Vector2(0f, breathBob + hopOffsetY));
        Skeleton.SetLocalRotation(LalaBoneId.SpineChest, Expressions.SmoothedChestLeanRad);
        Skeleton.SetLocalRotation(LalaBoneId.Head, Expressions.SmoothedHeadTiltRad);

        // Compensação pendular de cauda (PR-RIG-LALA: "Cauda compensando o peso")
        var tailSway = input.PoseMode is LalaPoseMode.HoverAir or LalaPoseMode.FastFlight or LalaPoseMode.GlideDive
            ? (MathF.Sin(_elapsed * 6.5f) * 0.24f * amp) - Math.Clamp(input.Velocity.Y * 0.0012f, -0.35f, 0.35f)
            : MathF.Sin(_elapsed * 2.6f) * 0.08f * amp;
        Skeleton.SetLocalRotation(LalaBoneId.TailBase, tailSway);
        Skeleton.SetLocalRotation(LalaBoneId.TailTip, tailSway * 0.7f);

        // Movimento das asas por modo de pose (6 frames no Voo Rápido, batida suave no Hover, gesticulação em 12 FPS falando)
        var baseLift = Expressions.SmoothedWingLiftRad;
        float leftFlap;
        float rightFlap;
        switch (input.PoseMode)
        {
            case LalaPoseMode.FastFlight:
            {
                // Ciclo discreto de 6 frames canônico do PR-RIG-LALA
                var phase = (visual.FastFlightFrameIndex / (float)LalaExpressionController.FastFlightFrameCount) * MathF.Tau;
                var flap = MathF.Sin(phase) * 0.75f * flapAmp;
                leftFlap = -0.35f + flap;
                rightFlap = -0.35f - flap;
                break;
            }

            case LalaPoseMode.HoverAir:
            case LalaPoseMode.WorldMapCarry:
            {
                var flap = MathF.Sin(_elapsed * 10.5f) * 0.52f * flapAmp;
                leftFlap = -0.55f + flap;
                rightFlap = -0.55f - flap;
                break;
            }

            case LalaPoseMode.GlideDive:
            {
                var diveTilt = Math.Clamp(input.Velocity.Y * 0.002f, -0.35f, 0.55f);
                leftFlap = -0.78f - diveTilt;
                rightFlap = -0.78f - diveTilt;
                break;
            }

            default:
            {
                var gesture = input.Expression == LalaExpression.Speaking
                    ? MathF.Sin(steppedTime * 7.5f) * 0.22f * amp
                    : MathF.Sin(_elapsed * 2.8f) * 0.05f * amp;
                leftFlap = baseLift + gesture;
                rightFlap = baseLift - gesture;
                break;
            }
        }

        Skeleton.SetLocalRotation(LalaBoneId.WingLShoulder, -leftFlap);
        Skeleton.SetLocalRotation(LalaBoneId.WingLElbow, -leftFlap * 0.45f);
        Skeleton.SetLocalRotation(LalaBoneId.WingRShoulder, rightFlap);
        Skeleton.SetLocalRotation(LalaBoneId.WingRElbow, rightFlap * 0.45f);

        // 3) Avalia FK dos 15 ossos e os 6 sockets (incluindo bússola no tornozelo esquerdo!)
        Skeleton.EvaluateForwardKinematics();

        // 4) Aplica 2-Bone IK analítico nas asas para gestos de expressão ou apontamento pedagógico (sem invadir Zona A!)
        var facing = Skeleton.FacingDir;
        var scale = Skeleton.Scale;
        if (input.WingPointTargetWorld is { } target)
        {
            Skeleton.ApplyWingTwoBoneIk(!input.UseLeftWingForPointing, target, clampedDt, input.ProtectedZoneA);
        }
        else if (input.Expression == LalaExpression.GentleDoubt)
        {
            // PR-RIG-LALA Dúvida Gentil: asa direita levada à têmpora + asa esquerda segurando a bússola aberta
            var headPos = Skeleton.GetBoneWorldPosition(LalaBoneId.Head);
            var templeTarget = headPos + new Vector2(-4f * facing * scale, -3f * scale);
            var compassHoldTarget = Skeleton.GetBoneWorldPosition(LalaBoneId.SpineChest) + new Vector2(18f * facing * scale, 2f * scale);
            Skeleton.ApplyWingTwoBoneIk(isRightWing: true, templeTarget, clampedDt);
            Skeleton.ApplyWingTwoBoneIk(isRightWing: false, compassHoldTarget, clampedDt);
        }
        else if (input.Expression == LalaExpression.ComicStartle)
        {
            // PR-RIG-LALA Susto ("Ufa!"): asa direita levada à testa mantendo olho e bico totalmente legíveis
            var headPos = Skeleton.GetBoneWorldPosition(LalaBoneId.Head);
            var foreheadTarget = headPos + new Vector2(-5f * facing * scale, -8f * scale);
            Skeleton.ApplyWingTwoBoneIk(isRightWing: true, foreheadTarget, clampedDt);
        }
        else
        {
            Skeleton.ClearWingIkTargets();
        }

        // 5) Seleciona malha 2D do perfil (0 / 40 / 112 / 208 vértices) e aplica Linear Blend Skinning (0 B)
        var meshLevel = profile.DeformableMesh2DEnabled ? profile.Level : GraphicsQualityLevel.Low;
        ActiveMesh = _meshesByLevel[(int)meshLevel];
        ActiveMesh.Skin(Skeleton);

        // 6) Atualiza topete físico XPBD (0-baked em LOW/Conforto; 4/6/8 sub-passos em MÉDIO/ALTO/MUITO ALTO)
        var crestSocket = Skeleton.GetSocketPose(LalaSocketId.CrestAnchor);
        var headRot = Skeleton.GetWorldTransform(LalaBoneId.Head).RotationRad;
        Crest.Step(
            clampedDt,
            _elapsed,
            crestSocket.Position,
            Skeleton.FacingDir,
            headRot,
            Skeleton.Scale,
            input.Velocity,
            visual.CrestRuffle01,
            profile);

        // 7) Sincroniza Broadphase AABB, Hurtbox corporal e Hitboxes das pontas das asas + cabeça
        Collisions = Skeleton.ComputeCollisionVolumes();
    }
}
