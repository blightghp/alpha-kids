using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Toon.Lala;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>Densidade das malhas por perfil: LOW só os quads, MÉDIO só o tronco completo, ALTO/MUITO ALTO tudo.</summary>
public enum RigDetail : byte
{
    Lite = 0,
    Torso = 1,
    Full = 2,
}

/// <summary>Entradas de um quadro de pose.</summary>
/// <param name="Feet">Pés (pivô do chão) em px da tela virtual.</param>
/// <param name="Scale">Escala da arte (1 = uma unidade do rig por px).</param>
/// <param name="Facing">+1 olha para o lado da arte, -1 espelha.</param>
/// <param name="Expression">Expressão do domínio, que escolhe o estado dos slots.</param>
/// <param name="PointTarget">Alvo do apontar em px de tela.</param>
/// <param name="SpeechAmplitude">Amplitude de fala 0..1 para a sincronia da boca.</param>
/// <param name="ProtectedZone">Área de leitura que os dedos nunca invadem.</param>
/// <param name="Clip">Clipe em curso, quando ele troca anexos (<c>overrides</c>).</param>
/// <param name="Flight">Voo ou agachar/pousar: substitui o salto e a camada de desenho animado neste quadro.</param>
public readonly record struct RigArtPose(
    Vector2 Feet,
    float Scale,
    int Facing,
    LalaExpression Expression,
    Vector2? PointTarget,
    float SpeechAmplitude,
    LalaRect2D? ProtectedZone = null,
    RigClip? Clip = null,
    RigFlight? Flight = null);

/// <summary>Pose de voo (rigs de ave com o esqueleto do domínio): asas batendo, corpo inclinado e pernas recolhidas.</summary>
/// <param name="WingRad">Asas (positivo: para cima).</param>
/// <param name="TiltRad">Inclinação para a frente.</param>
/// <param name="TailRad">Cauda (positivo: levantada).</param>
/// <param name="LegRad">Pernas (positivo: recolhidas para trás).</param>
/// <param name="Stretch">Esticar e achatar da figura.</param>
public readonly record struct RigFlight(float WingRad, float TiltRad, float TailRad, float LegRad, Vector2 Stretch);

/// <summary>
/// Pose e desenho de um personagem texturizado. O <see cref="LalaRigController"/> do domínio decide expressão,
/// respiração, piscada e squash; aqui ele vira rotações da arte (<see cref="RigDriver"/>), com FK, IK de apontar, boca
/// pela amplitude e LBS em buffers fixos (<b>0 B alocados por quadro</b>). Trabalha sempre de frente para +1; o
/// espelhamento entra na matriz final.
/// </summary>
public sealed class TexturedCharacterRig
{
    /// <summary>Escala do esqueleto do domínio (48 px) para acompanhar a altura da arte.</summary>
    public const float DomainSkeletonScale = 4.8f;

    /// <summary>Unidades da arte da Lalá por px canônico do domínio (deslocamentos verticais).</summary>
    public const float DomainToArtUnits = 4.82f;

    public const float BlinkVisibleAt = 0.5f;

    private const float MaxStepSeconds = 0.05f;
    private const float FoldedRestLiftRad = 0.72f;
    private const float FoldedWingGain = 0.12f;
    private const float FoldedWingMinRad = -0.05f;
    private const float FoldedWingMaxRad = 0.17f;
    private const float OpenWingFlapRad = 0.12f;
    private const float OpenWingFlapFrequency = 10.5f;
    private const float HopHeightPx = 4.5f;
    private const float HopFrequency = 6f;
    private const float RetargetDistanceSquared = 16f;
    private const float MaxWristBendRad = 0.6f;
    private const float GestureSpeechFloor = 0.05f;

    private readonly TexturedMeshRig2D _meshes;
    private readonly TexturedRigDocument _document;
    private readonly int[] _parents;
    private readonly Vector2[] _bind;
    private readonly float[] _localRotation;
    private readonly float[] _worldRotation;
    private readonly Vector2[] _localOffset;
    private readonly Vector2[] _position;
    private readonly Matrix3x2[] _skin;
    private readonly int[] _slotMesh;
    private readonly RigAttachment?[] _slotAttachment;
    private int[]? _look;
    private readonly InertialSpring1D[] _poseSprings;
    private readonly float[] _poseTargets;

    private InertialSpring2D _pointSpring;
    private InertialSpring1D _pointBlend;
    private InertialSpring1D _bendSpring;
    private Vector2 _pointGoal;
    private Vector2 _pointTarget;
    private float _bend;
    private bool _pointing;
    private float _releaseUpper;
    private float _releaseLower;
    private float _releaseTip;
    private int _mouthLevel;
    private float _mouthHeld;
    private bool _blinking;
    private bool _posed;
    private Vector2 _lastFeet;
    private bool _hasFeet;

    public TexturedCharacterRig(TexturedMeshRig2D meshes, TexturedRigDocument document)
    {
        ArgumentNullException.ThrowIfNull(meshes);
        ArgumentNullException.ThrowIfNull(document);
        if (document.Bones.Count != meshes.BoneCount)
            throw new ArgumentException("Documento e malhas de rigs diferentes.", nameof(document));

        _meshes = meshes;
        _document = document;
        _mouthHeld = document.LipHoldSeconds;

        var bones = document.Bones.Count;
        _parents = new int[bones];
        _bind = new Vector2[bones];
        _localRotation = new float[bones];
        _worldRotation = new float[bones];
        _localOffset = new Vector2[bones];
        _position = new Vector2[bones];
        _skin = new Matrix3x2[bones];
        _poseSprings = new InertialSpring1D[bones];
        _poseTargets = new float[bones];
        for (var i = 0; i < bones; i++)
        {
            _parents[i] = document.Bones[i].Parent;
            _bind[i] = document.Bones[i].Bind;
            _position[i] = _bind[i];
            _skin[i] = Matrix3x2.Identity;
        }

        var slots = document.Slots.Count;
        _slotMesh = new int[slots];
        _slotAttachment = new RigAttachment?[slots];
        Array.Fill(_slotMesh, -1);

        (RestMin, RestMax) = MeasureRest(static _ => true);
        var head = _document.HeadSlot;
        HeadRestBounds = head < 0
            ? (RestMin, RestMax)
            : MeasureRest(s => s == head || string.Equals(_document.Slots[s].Id, "hat", StringComparison.Ordinal));
    }

    public TexturedMeshRig2D Meshes => _meshes;
    public TexturedRigDocument Document => _document;

    /// <summary>Camada de desenho animado das cenas (<c>null</c>: só a pose do rig, como nos testes e nos retratos).</summary>
    public CartoonPerformer? Performer { get; set; }

    /// <summary>Altura do chão no último pulinho, em fração da altura (para a sombra encolher junto).</summary>
    public float CartoonLift { get; private set; }

    /// <summary>Caixa da pose neutra em unidades do rig (pés na origem, y para baixo).</summary>
    public Vector2 RestMin { get; }

    public Vector2 RestMax { get; }

    /// <summary>Caixa da cabeça (com o chapéu, quando houver) na pose neutra, para retratos.</summary>
    public (Vector2 Min, Vector2 Max) HeadRestBounds { get; }

    /// <summary>Altura da pose neutra em unidades (= px na escala 1).</summary>
    public float RestHeight => MathF.Max(1f, -RestMin.Y);

    /// <summary>Escala que dá ao personagem a altura pedida em px.</summary>
    public float ScaleForHeight(float heightPx) => heightPx / RestHeight;

    /// <summary>Densidade usada na última pose.</summary>
    public RigDetail Detail { get; private set; }

    public int MouthLevel => _mouthLevel;
    public bool IsMouthOpen => _mouthLevel > 0;
    public bool IsBlinking => _blinking;

    /// <summary>Verdadeiro enquanto o braço (ou a asa) segue um alvo.</summary>
    public bool IsPointing => _pointing;

    /// <summary>Visual alternativo em uso (vazio: o normal).</summary>
    public string Look { get; private set; } = string.Empty;

    /// <summary>Escolhe um visual declarado no rig (vazio ou <c>null</c> volta ao normal); falso se o rig não o declara.</summary>
    public bool SetLook(string? lookId)
    {
        var overrides = string.IsNullOrEmpty(lookId) ? null : _document.LookOverrides(lookId);
        if (overrides is null && !string.IsNullOrEmpty(lookId))
            return false;

        _look = overrides;
        Look = lookId ?? string.Empty;
        return true;
    }

    /// <summary>Vértices das malhas visíveis na última pose.</summary>
    public int VisibleVertexCount
    {
        get
        {
            var total = 0;
            foreach (var mesh in _slotMesh)
            {
                if (mesh >= 0)
                    total += _meshes.Meshes[mesh].VertexCount;
            }

            return total;
        }
    }

    public static RigDetail DetailFor(GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!profile.DeformableMesh2DEnabled)
            return RigDetail.Lite;
        return profile.Level == GraphicsQualityLevel.Medium ? RigDetail.Torso : RigDetail.Full;
    }

    /// <summary>Malha desenhada pelo slot na última pose (<c>-1</c> quando escondido).</summary>
    public int VisibleMesh(int slotIndex) => _slotMesh[slotIndex];

    /// <summary>Região do atlas do slot na última pose (vazia quando escondido).</summary>
    public string VisibleRegion(int slotIndex) => _slotAttachment[slotIndex]?.RegionId ?? string.Empty;

    /// <summary>Posição de tela de um osso na última pose.</summary>
    public Vector2 BonePosition(int bone) => Vector2.Transform(_bind[bone], _skin[bone]);

    /// <summary>Rotação de um osso no espaço da arte na última pose (radianos, horário na tela).</summary>
    public float BoneAngle(int bone) => _worldRotation[bone];

    /// <summary>Avança o domínio, escolhe os anexos e deforma as malhas para este quadro.</summary>
    public void Pose(LalaRigController controller, in RigArtPose pose, GraphicsQualityProfile profile, float dt)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(profile);

        var step = float.IsFinite(dt) ? Math.Clamp(dt, 0f, MaxStepSeconds) : 0f;
        var scale = float.IsFinite(pose.Scale) && pose.Scale > 0f ? pose.Scale : 1f;
        var facing = pose.Facing < 0 ? -1f : 1f;
        var feet = IsFinite(pose.Feet) ? pose.Feet : Vector2.Zero;
        var velocity = _hasFeet && step > 0f ? (feet - _lastFeet) / step : Vector2.Zero;
        _lastFeet = feet;
        _hasFeet = true;
        var expression = pose.Expression <= LalaExpression.ComicStartle ? pose.Expression : LalaExpression.Neutral;

        // O domínio simula sempre de frente para +1 e sem alvo: o IK da arte é resolvido aqui
        var speech = float.IsFinite(pose.SpeechAmplitude) ? Math.Clamp(pose.SpeechAmplitude, 0f, 1f) : 0f;
        var input = new LalaRigStepInput(
            feet,
            velocity,
            DomainSkeletonScale * scale,
            FacingDir: 1,
            expression,
            LalaPoseMode.IdlePerched,
            speech);
        controller.Step(step, in input, profile);

        // No modo Conforto o enfeite para de vez (pulinho, balanço, batida de asa); expressão, piscada, fala e apontar seguem
        var amp = profile.VisualComfortModeActive ? 0f : Math.Clamp(profile.MotionAmplitude, 0f, 1f);
        Detail = DetailFor(profile);

        // Direto da amplitude: o mapeamento do domínio põe um piso em quem fala (a boca quase não fechava). A histerese
        // já filtra a troca de desenho.
        UpdateMouth(speech, step);

        var cartoon = pose.Flight is { } air
            ? new CartoonFrame(air.Stretch, air.TiltRad, 0f, 0f, 0f)
            : Performer?.Advance(step, expression, speech, amp, controller.ElapsedTime) ?? CartoonFrame.Rest;
        CartoonLift = cartoon.Lift;

        var target = SafePointTarget(in pose, feet, new Vector2(facing * scale, scale));
        var wantsPoint = target.HasValue && _document.PointIk is { Slot: >= 0 } ik
            && _document.GetStateAttachment(expression, ik.Slot) == ik.Attachment;
        if (!wantsPoint)
            ReleasePoint();

        SelectAttachments(expression, wantsPoint, controller.VisualState.EyeBlinkClosed01, pose.Clip?.Overrides);
        SetLocalPose(controller, expression, speech, amp, step, in cartoon, pose.Flight);
        ForwardKinematics();

        // Squash & stretch na figura inteira, ancorado nos pés: só nas distâncias entre ossos, os desenhos se separavam e
        // a comemoração abria uma fresta no pescoço
        var squash = controller.Skeleton.SquashScale;
        var artScale = new Vector2(
            facing * scale * ClampSquash(squash.X) * cartoon.Stretch.X,
            scale * ClampSquash(squash.Y) * cartoon.Stretch.Y);
        var lean = cartoon.LeanRad * facing;
        var ground = feet - new Vector2(0f, cartoon.Lift * RestHeight * scale);

        if (wantsPoint)
            AimPoint(Rotate(target.GetValueOrDefault() - ground, -lean) / artScale, step);

        var toScreen = Matrix3x2.CreateScale(artScale) * Matrix3x2.CreateRotation(lean)
            * Matrix3x2.CreateTranslation(ground);
        for (var i = 0; i < _skin.Length; i++)
        {
            _skin[i] = Matrix3x2.CreateTranslation(-_bind[i])
                * Matrix3x2.CreateRotation(_worldRotation[i])
                * Matrix3x2.CreateTranslation(_position[i])
                * toScreen;
        }

        _meshes.DeformInPlace(_skin);
    }

    /// <summary>Desenha os slots visíveis em ordem, cada um com a região do seu anexo (sem janela não faz nada).</summary>
    public void Draw(ToonAtlas atlas)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        for (var s = 0; s < _slotMesh.Length; s++)
        {
            if (_slotMesh[s] >= 0)
                _meshes.DrawMesh(_slotMesh[s], atlas, _slotAttachment[s]!.RegionId, Color.White);
        }
    }

    /// <summary>Caixa dos vértices deformados dos slots visíveis, em coordenadas de tela (depois de posar).</summary>
    internal (Vector2 Min, Vector2 Max) MeasureVisible()
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        for (var s = 0; s < _slotMesh.Length; s++)
        {
            if (_slotMesh[s] < 0)
                continue;

            foreach (var vertex in _meshes.GetDeformedVertices(_slotMesh[s]))
            {
                min = Vector2.Min(min, vertex);
                max = Vector2.Max(max, vertex);
            }
        }

        return min.X <= max.X ? (min, max) : (Vector2.Zero, Vector2.Zero);
    }

    /// <summary>Verdadeiro quando o ponto cai no corpo visível (os <c>hitSlots</c> do rig).</summary>
    public bool HitTest(Vector2 point)
    {
        for (var s = 0; s < _slotMesh.Length; s++)
        {
            var mesh = _slotMesh[s];
            if (mesh < 0 || !_document.IsHitSlot(s))
                continue;

            var vertices = _meshes.GetDeformedVertices(mesh);
            var triangles = _meshes.Meshes[mesh].Triangles;
            for (var t = 0; t < triangles.Length; t += 3)
            {
                if (InTriangle(point, vertices[triangles[t]], vertices[triangles[t + 1]], vertices[triangles[t + 2]]))
                    return true;
            }
        }

        return false;
    }

    private (Vector2 Min, Vector2 Max) MeasureRest(Func<int, bool> includes)
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        for (var s = 0; s < _document.Slots.Count; s++)
        {
            if (!includes(s))
                continue;

            var index = s == _document.BlinkSlot
                ? TexturedRigDocument.HiddenAttachment
                : _document.GetStateAttachment(LalaExpression.Neutral, s);
            if (index == TexturedRigDocument.LipSyncAttachment)
                index = _document.GetLipAttachment(LalaExpression.Neutral, 0);
            if (index < 0)
                continue;

            foreach (var vertex in _meshes.Meshes[_document.Slots[s].Attachments[index].Mesh].BindVertices)
            {
                min = Vector2.Min(min, vertex);
                max = Vector2.Max(max, vertex);
            }
        }

        return min.X <= max.X ? (min, max) : (Vector2.Zero, Vector2.One);
    }

    // Histerese entre abrir e fechar, segurando cada desenho (70 ms por padrão, sem tremulação)
    private void UpdateMouth(float amplitude, float dt)
    {
        var levels = _document.LipLevels;
        if (levels.IsEmpty)
            return;

        _mouthHeld = MathF.Min(_mouthHeld + dt, 1f);
        if (_mouthHeld < _document.LipHoldSeconds)
            return;

        var level = _mouthLevel;
        while (level > 0 && amplitude <= levels[level].CloseAt)
            level--;
        while (level < levels.Length - 1 && amplitude >= levels[level + 1].OpenAt)
            level++;

        if (level == _mouthLevel)
            return;

        _mouthLevel = level;
        _mouthHeld = 0f;
    }

    // Alvo que o braço pode seguir: com a zona protegida, os dedos estendidos na direção dele não podem entrar nela
    private Vector2? SafePointTarget(in RigArtPose pose, Vector2 feet, Vector2 artScale)
    {
        if (_document.PointIk is not { } ik || pose.PointTarget is not { } target || !IsFinite(target))
            return null;

        if (pose.ProtectedZone is { } zone)
        {
            var reach = Vector2.Distance(_bind[ik.Upper], _bind[ik.Lower]) + Vector2.Distance(_bind[ik.Lower], _bind[ik.Tip]);
            var direction = ((target - feet) / artScale) - _bind[ik.Upper];
            if (direction.LengthSquared() < 1e-4f)
                return null;

            var angle = Math.Clamp(Angle(direction), ik.MinAngleRad, ik.MaxAngleRad);
            var fingertip = _bind[ik.Upper] + Rotate(new Vector2((reach * ik.MaxReach) + ik.TipLength, 0f), angle);
            if (zone.Contains(feet + (fingertip * artScale)))
                return null;
        }

        return target;
    }

    // Deixou de apontar: a pose assume a partir de onde o IK parou, sem salto
    private void ReleasePoint()
    {
        if (!_pointing)
            return;

        _pointing = false;
        if (_document.Driver != RigDriver.Poses || _document.PointIk is not { } ik || _document.Motion is not { } motion)
            return;

        _poseSprings[ik.Upper].TriggerTransition(
            _releaseUpper, 0f, _poseTargets[ik.Upper], 0f, motion.PoseHalfLifeSeconds);
        _poseSprings[ik.Lower].TriggerTransition(
            _releaseLower, 0f, _poseTargets[ik.Lower], 0f, motion.PoseHalfLifeSeconds);
        _poseSprings[ik.Tip].TriggerTransition(
            _releaseTip, 0f, _poseTargets[ik.Tip], 0f, motion.PoseHalfLifeSeconds);
    }

    private void SelectAttachments(LalaExpression expression, bool pointing, float blinkClosed, int[]? clipOverrides)
    {
        _blinking = _document.BlinkSlot >= 0 && _document.IsBlinkAllowed(expression) && blinkClosed >= BlinkVisibleAt;

        for (var s = 0; s < _slotMesh.Length; s++)
        {
            var index = _document.GetStateAttachment(expression, s);
            if (s == _document.BlinkSlot)
                index = _blinking ? _document.BlinkAttachment : TexturedRigDocument.HiddenAttachment;
            else if (index == TexturedRigDocument.LipSyncAttachment)
                index = _document.GetLipAttachment(expression, _mouthLevel);
            else if (!pointing && _document.PointIk is { } ik && s == ik.Slot && index == ik.Attachment)
                index = ik.Fallback;

            // O visual escolhido e o clipe em curso trocam só os slots que declaram (o clipe tem a palavra final)
            if (_look is not null && _look[s] != TexturedRigDocument.NoOverride)
                index = _look[s];
            if (clipOverrides is not null && clipOverrides[s] != TexturedRigDocument.NoOverride)
                index = clipOverrides[s];

            if (index < 0)
            {
                _slotMesh[s] = -1;
                _slotAttachment[s] = null;
                continue;
            }

            var attachment = _document.Slots[s].Attachments[index];
            var full = Detail == RigDetail.Full || (Detail == RigDetail.Torso && s == _document.TorsoSlot);
            _slotMesh[s] = full ? attachment.Mesh : attachment.LiteMesh;
            _slotAttachment[s] = attachment;
        }
    }

    // Rotações locais (ângulo positivo = horário na tela) lidas do domínio já resolvido
    private void SetLocalPose(
        LalaRigController controller,
        LalaExpression expression,
        float speech,
        float amp,
        float dt,
        in CartoonFrame cartoon,
        RigFlight? flight)
    {
        Array.Clear(_localRotation);
        Array.Clear(_localOffset);

        var skeleton = controller.Skeleton;
        var time = controller.ElapsedTime;
        var root = skeleton.GetWorldTransform(LalaBoneId.RootGroundPivot);
        var pelvis = skeleton.GetWorldTransform(LalaBoneId.Pelvis);

        // Respiração e salto em px do domínio: o salto de Vitória vai na raiz (na pélvis ele esticaria as pernas)
        var lift = ((pelvis.Position.Y - root.Position.Y) / (skeleton.Scale * ClampSquash(skeleton.SquashScale.Y)))
            - LalaSkeleton2D.GetRestLocalOffset(LalaBoneId.Pelvis).Y;
        var hop = expression == LalaExpression.Victory && flight is null
            ? -MathF.Abs(MathF.Sin(time * HopFrequency)) * HopHeightPx * amp
            : 0f;

        if (_document.Driver == RigDriver.DomainSkeleton)
            ApplySkeletonMotion(controller, expression, amp, hop, lift - hop);
        else
            ApplyPoseMotion(controller, expression, speech, amp, hop, lift - hop, dt);

        ApplyCartoonBones(expression, in cartoon);
        if (flight is { } wings && _document.Driver == RigDriver.DomainSkeleton)
            ApplyFlightBones(in wings);
        ApplyBoneAdjustments();
    }

    // Lalá: os ossos espelham o esqueleto do domínio, com a respiração no tronco, a cauda, as asas e o topete
    private void ApplySkeletonMotion(
        LalaRigController controller,
        LalaExpression expression,
        float amp,
        float hop,
        float breathPx)
    {
        var skeleton = controller.Skeleton;
        var expressions = controller.Expressions;
        var time = controller.ElapsedTime;
        _localOffset[(int)LalaBoneId.RootGroundPivot] = new Vector2(0f, hop * DomainToArtUnits);

        // Respiração: com o tronco deformável, sobem o peito e a cauda, e a barra do tronco, as pernas e a bússola ficam
        // paradas. A cauda vai junto porque a asa recolhida cobre um recorte dela. No LOW o tronco é um quad rígido e se
        // soltaria das pernas, então ali a respiração continua na pélvis.
        var breath = new Vector2(0f, breathPx * DomainToArtUnits);
        if (Detail == RigDetail.Lite)
        {
            _localOffset[(int)LalaBoneId.Pelvis] = breath;
        }
        else
        {
            _localOffset[(int)LalaBoneId.SpineChest] = breath;
            _localOffset[(int)LalaBoneId.TailBase] = breath;
        }

        var tail = skeleton.GetWorldTransform(LalaBoneId.TailBase).RotationRad
            - skeleton.GetWorldTransform(LalaBoneId.Pelvis).RotationRad;
        _localRotation[(int)LalaBoneId.TailBase] = tail;
        _localRotation[(int)LalaBoneId.TailTip] = tail * 0.7f;
        _localRotation[(int)LalaBoneId.SpineChest] = expressions.SmoothedChestLeanRad;
        _localRotation[(int)LalaBoneId.Head] = expressions.SmoothedHeadTiltRad;

        var wingsOpen = _document.PointOpenAttachment >= 0 && _document.PointIk is { Slot: >= 0 } ik
            && _document.GetStateAttachment(expression, ik.Slot) == _document.PointOpenAttachment;
        if (wingsOpen)
        {
            var flap = OpenWingFlapRad * MathF.Sin(OpenWingFlapFrequency * time) * amp;
            _localRotation[(int)LalaBoneId.WingLShoulder] = flap;
            _localRotation[(int)LalaBoneId.WingRShoulder] = -flap;
        }
        else
        {
            _localRotation[(int)LalaBoneId.WingLShoulder] = Math.Clamp(
                (FoldedRestLiftRad - expressions.SmoothedWingLiftRad) * FoldedWingGain,
                FoldedWingMinRad,
                FoldedWingMaxRad);
        }

        RetargetCrest(controller, amp);
    }

    // Personagens com papéis: respiração, inclinações, poses por expressão (inercializadas) e gesto ao falar
    private void ApplyPoseMotion(
        LalaRigController controller,
        LalaExpression expression,
        float speech,
        float amp,
        float hop,
        float breathPx,
        float dt)
    {
        var motion = _document.Motion!;
        var expressions = controller.Expressions;
        _localOffset[_document.RootBone] += new Vector2(0f, hop * motion.HopScale);

        var breath = new Vector2(0f, breathPx * motion.BreathScale);
        var breathBones = Detail == RigDetail.Lite ? motion.BreathLiteBones : motion.BreathBones;
        foreach (var bone in breathBones)
            _localOffset[bone] += breath;

        _localRotation[_document.ChestBone] += expressions.SmoothedChestLeanRad * motion.ChestLeanGain;
        if (_document.IsHeadTiltAllowed(expression))
            _localRotation[_document.HeadBone] += expressions.SmoothedHeadTiltRad * motion.HeadTiltGain;

        var targets = _document.PoseOf(expression);
        for (var i = 0; i < targets.Length; i++)
        {
            var target = targets[i];
            if (!_posed)
            {
                _poseTargets[i] = target;
            }
            else if (target != _poseTargets[i])
            {
                _poseSprings[i].TriggerTransition(
                    _poseSprings[i].Evaluate(_poseTargets[i]),
                    _poseSprings[i].Velocity,
                    target,
                    0f,
                    motion.PoseHalfLifeSeconds);
                _poseTargets[i] = target;
            }

            _poseSprings[i].Advance(dt);
            _localRotation[i] += _poseSprings[i].Evaluate(target);
        }

        _posed = true;

        if (speech <= GestureSpeechFloor)
            return;

        var wave = MathF.Sin(controller.ElapsedTime * motion.GestureFrequency) * amp * MathF.Min(1f, speech * 2f);
        for (var g = 0; g < motion.GestureBones.Length; g++)
            _localRotation[motion.GestureBones[g]] += motion.GestureRad[g] * wave;
    }

    // Em voo os ossos das asas, pernas e cauda obedecem à batida, não ao pouso
    private void ApplyFlightBones(in RigFlight flight)
    {
        _localRotation[(int)LalaBoneId.WingLShoulder] = flight.WingRad;
        _localRotation[(int)LalaBoneId.WingRShoulder] = -flight.WingRad;
        _localRotation[(int)LalaBoneId.WingLElbow] += flight.WingRad * 0.35f;
        _localRotation[(int)LalaBoneId.WingRElbow] -= flight.WingRad * 0.35f;
        _localRotation[(int)LalaBoneId.LegLeft] += flight.LegRad;
        _localRotation[(int)LalaBoneId.LegRight] += flight.LegRad;
        _localRotation[(int)LalaBoneId.TailBase] += flight.TailRad;
    }

    // Cabeça que olha em volta e braços que acenam: só onde o rig permite inclinar a cabeça e declara gesto
    private void ApplyCartoonBones(LalaExpression expression, in CartoonFrame cartoon)
    {
        if (cartoon.HeadRad != 0f && _document.HeadBone >= 0 && _document.IsHeadTiltAllowed(expression))
            _localRotation[_document.HeadBone] += cartoon.HeadRad;

        if (cartoon.Gesture == 0f || _document.Motion is not { } motion)
            return;

        for (var g = 0; g < motion.GestureBones.Length; g++)
            _localRotation[motion.GestureBones[g]] += motion.GestureRad[g] * cartoon.Gesture;
    }

    private void ApplyBoneAdjustments()
    {
        for (var s = 0; s < _slotAttachment.Length; s++)
        {
            if (_slotAttachment[s]?.Adjust is { } adjust)
            {
                _localRotation[adjust.Bone] += adjust.RotationRad;
                _localOffset[adjust.Bone] += adjust.Offset;
            }
        }
    }

    // Topete: quanto cada segmento da cadeia XPBD saiu do repouso, limitado para a arte não abrir fendas
    private void RetargetCrest(LalaRigController controller, float amp)
    {
        if (_document.Crest is not { } crest)
            return;

        var chain = controller.Crest;
        var head = controller.Skeleton.GetWorldTransform(LalaBoneId.Head).RotationRad;
        var first = SignedAngle(Rotate(new Vector2(-2f, -6f), head), chain.MidWorld - chain.AnchorWorld);
        var second = SignedAngle(Rotate(new Vector2(-3f, -5f), head), chain.TipWorld - chain.MidWorld) - first;

        if (Detail == RigDetail.Full)
        {
            _localRotation[crest.Mid] = Math.Clamp(first, -crest.MidLimitRad, crest.MidLimitRad) * amp;
            _localRotation[crest.Tip] = Math.Clamp(second, -crest.TipLimitRad, crest.TipLimitRad) * amp;
        }
        else
        {
            _localRotation[crest.Root] = Math.Clamp(first, -crest.LiteLimitRad, crest.LiteLimitRad) * amp;
        }
    }

    private void ForwardKinematics()
    {
        _position[0] = _bind[0] + _localOffset[0];
        _worldRotation[0] = _localRotation[0];
        for (var i = 1; i < _position.Length; i++)
        {
            var p = _parents[i];
            var offset = _bind[i] - _bind[p] + _localOffset[i];
            _position[i] = _position[p] + Rotate(offset, _worldRotation[p]);
            _worldRotation[i] = _worldRotation[p] + _localRotation[i];
        }
    }

    // Sobrescreve a cadeia do apontar: IK de 2 ossos (malha completa) ou giro rígido do ombro (malha leve). O alvo vem no
    // espaço da arte (origem nos pés). Cada junta passa da pose ao IK aos poucos: o braço em repouso fica fora do setor
    // seguro, e recortar o caminho da mão até o alvo fazia o braço saltar no primeiro quadro
    private void AimPoint(Vector2 local, float dt)
    {
        var ik = _document.PointIk.GetValueOrDefault();
        var upper = _bind[ik.Lower] - _bind[ik.Upper];
        var lower = _bind[ik.Tip] - _bind[ik.Lower];
        var rest = _bind[ik.Tip] - _bind[ik.Upper];
        var upperLength = upper.Length();
        var lowerLength = lower.Length();
        var reach = upperLength + lowerLength;
        var shoulder = _position[ik.Upper];

        var goal = ClampToReach(local, shoulder, reach, in ik);
        var engaging = !_pointing;
        if (engaging)
        {
            _pointBlend.TriggerTransition(0f, 0f, 1f, 0f, ik.HalfLifeSeconds);
            _pointSpring.TriggerTransition(goal, Vector2.Zero, goal, Vector2.Zero, ik.HalfLifeSeconds);
            _pointing = true;
        }
        else if (Vector2.DistanceSquared(goal, _pointGoal) > RetargetDistanceSquared)
        {
            _pointSpring.TriggerTransition(
                _pointSpring.Evaluate(_pointGoal), _pointSpring.Velocity, goal, Vector2.Zero, ik.HalfLifeSeconds);
        }

        _pointGoal = goal;
        _pointSpring.Advance(dt);
        _pointBlend.Advance(dt);
        var aim = ClampToReach(_pointSpring.Evaluate(goal), shoulder, reach, in ik);
        var weight = Math.Clamp(_pointBlend.Evaluate(1f), 0f, 1f);

        float solvedUpper;
        float solvedLower;
        if (Detail == RigDetail.Full)
        {
            var solved = InverseKinematics2D.SolveTwoBone(shoulder, aim, upperLength, lowerLength, ik.BendClockwise);
            solvedUpper = solved.UpperAngleRad - Angle(upper);
            solvedLower = solved.LowerAngleRad - Angle(lower);
        }
        else
        {
            solvedUpper = Angle(aim - shoulder) - Angle(rest);
            solvedLower = solvedUpper;
        }

        // Rotações locais: da pose que o FK montou até a solução, pelo caminho mais curto de cada junta
        var parent = _parents[ik.Upper];
        var baseRotation = parent >= 0 ? _worldRotation[parent] : 0f;
        var upperLocal = BlendAngle(_worldRotation[ik.Upper] - baseRotation, solvedUpper - baseRotation, weight);
        var lowerLocal = BlendAngle(_worldRotation[ik.Lower] - _worldRotation[ik.Upper], solvedLower - solvedUpper, weight);
        var tipLocal = _worldRotation[ik.Tip] - _worldRotation[ik.Lower];

        _worldRotation[ik.Upper] = baseRotation + upperLocal;
        _worldRotation[ik.Lower] = _worldRotation[ik.Upper] + lowerLocal;
        _position[ik.Lower] = shoulder + Rotate(upper + _localOffset[ik.Lower], _worldRotation[ik.Upper]);
        _position[ik.Tip] = _position[ik.Lower] + Rotate(lower + _localOffset[ik.Tip], _worldRotation[ik.Lower]);

        var bend = 0f;
        if (ik.AimRad is { } aimRad)
        {
            // O punho gira um pouco para o dedo mirar o alvo, não só a direção do antebraço
            var wanted = Angle(local - _position[ik.Tip]) - aimRad;
            var delta = WrapAngle(wanted - _worldRotation[ik.Lower]);
            // Alvo atrás do antebraço: o giro some aos poucos, para não pular de um lado ao outro ao passar por 180°
            var fade = Math.Clamp((MathF.PI - MathF.Abs(delta)) / (MathF.PI / 2f), 0f, 1f);
            var turn = Math.Clamp(delta, -MaxWristBendRad, MaxWristBendRad) * fade;

            // Alvo novo com o braço levantado: o giro parte de onde estava (no primeiro apontar, o peso já cobre)
            if (engaging)
                _bendSpring.Reset();
            else if (Vector2.DistanceSquared(local, _pointTarget) > RetargetDistanceSquared)
                _bendSpring.TriggerTransition(_bend, _bendSpring.Velocity, turn, 0f, ik.HalfLifeSeconds);

            _bendSpring.Advance(dt);
            bend = _bendSpring.Evaluate(turn);
        }

        _bend = bend;
        _pointTarget = local;
        _worldRotation[ik.Tip] = _worldRotation[ik.Lower] + BlendAngle(tipLocal, bend, weight);
        _releaseUpper = WrapAngle(upperLocal);
        _releaseLower = WrapAngle(lowerLocal);
        _releaseTip = WrapAngle(_worldRotation[ik.Tip] - _worldRotation[ik.Lower]);
    }

    // Setor e alcance seguros: perto demais dobra a malha, longe demais come a folga até a área dos botões
    private static Vector2 ClampToReach(Vector2 target, Vector2 shoulder, float reach, in RigPointIk ik)
    {
        var delta = target - shoulder;
        var angle = Math.Clamp(Angle(delta), ik.MinAngleRad, ik.MaxAngleRad);
        var distance = Math.Clamp(delta.Length(), ik.MinReach * reach, ik.MaxReach * reach);
        return shoulder + Rotate(new Vector2(distance, 0f), angle);
    }

    private static float ClampSquash(float value) => float.IsFinite(value) ? Math.Clamp(value, 0.70f, 1.40f) : 1f;

    private static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);

    private static float Angle(Vector2 v) => MathF.Atan2(v.Y, v.X);

    private static float WrapAngle(float radians) => MathF.IEEERemainder(radians, MathF.Tau);

    private static float BlendAngle(float from, float to, float weight) => from + (WrapAngle(to - from) * weight);

    private static float SignedAngle(Vector2 from, Vector2 to) =>
        MathF.Atan2(Cross(from, to), Vector2.Dot(from, to));

    private static float Cross(Vector2 a, Vector2 b) => (a.X * b.Y) - (a.Y * b.X);

    private static Vector2 Rotate(Vector2 v, float radians)
    {
        var (sin, cos) = MathF.SinCos(radians);
        return new Vector2((v.X * cos) - (v.Y * sin), (v.X * sin) + (v.Y * cos));
    }

    private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        var d1 = Cross(b - a, p - a);
        var d2 = Cross(c - b, p - b);
        var d3 = Cross(a - c, p - c);
        return !((d1 < 0f || d2 < 0f || d3 < 0f) && (d1 > 0f || d2 > 0f || d3 > 0f));
    }
}
