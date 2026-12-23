using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Toon.Lala;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>Densidade das malhas por perfil: LOW só os quads, MÉDIO só o tronco completo, ALTO/MUITO ALTO tudo.</summary>
public enum LalaRigDetail : byte
{
    Lite = 0,
    Torso = 1,
    Full = 2,
}

/// <summary>Entradas de um quadro de pose.</summary>
/// <param name="Feet">Pés (pivô do chão) em px da tela virtual.</param>
/// <param name="Scale">Escala da arte (1 = cerca de 231 px de altura).</param>
/// <param name="Facing">+1 olha para a direita (lado da arte), -1 espelha.</param>
/// <param name="Expression">Expressão do domínio, que escolhe o estado dos slots.</param>
/// <param name="PointTarget">Alvo do apontar em px de tela; sem alvo a asa distante não aparece.</param>
/// <param name="SpeechAmplitude">Amplitude de fala 0..1 para a sincronia do bico.</param>
public readonly record struct LalaArtPose(
    Vector2 Feet,
    float Scale,
    int Facing,
    LalaExpression Expression,
    Vector2? PointTarget,
    float SpeechAmplitude);

/// <summary>
/// Pose do rig texturizado da Lalá: o <see cref="LalaRigController"/> do domínio (esqueleto de 48 px) decide a
/// expressão, a respiração e o topete, e aqui só as <b>rotações</b> são repassadas aos ossos da arte, com FK,
/// IK da asa distante e LBS em buffers fixos (<b>0 B alocados por quadro</b>). O bico segue a amplitude da fala.
/// Trabalha sempre de frente para +1; o espelhamento entra na matriz final.
/// </summary>
public sealed class LalaTexturedRig
{
    /// <summary>Escala do esqueleto do domínio (48 px) para acompanhar a altura da arte.</summary>
    public const float DomainSkeletonScale = 4.8f;

    /// <summary>Unidades da arte por px canônico do domínio (deslocamentos verticais).</summary>
    public const float DomainToArtUnits = 4.82f;

    /// <summary>Amplitude da fala que abre o bico; ele só volta a fechar abaixo de <see cref="BeakCloseAtAmplitude"/>.</summary>
    public const float BeakOpenAtAmplitude = 0.45f;

    public const float BeakCloseAtAmplitude = 0.30f;
    public const float BeakHoldSeconds = 0.07f;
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

    private readonly TexturedMeshRig2D _meshes;
    private readonly LalaRigDocument _document;
    private readonly int[] _parents;
    private readonly Vector2[] _bind;
    private readonly float[] _localRotation;
    private readonly float[] _worldRotation;
    private readonly Vector2[] _localOffset;
    private readonly Vector2[] _position;
    private readonly Matrix3x2[] _skin;
    private readonly int[] _slotMesh;
    private readonly string[] _slotRegion;
    private readonly bool[] _bodySlot;

    private InertialSpring2D _wingSpring;
    private Vector2 _wingGoal;
    private bool _wingTracking;
    private bool _beakOpen;
    private float _beakHeld = BeakHoldSeconds;
    private bool _blinking;
    private Vector2 _lastFeet;
    private bool _hasFeet;

    public LalaTexturedRig(TexturedMeshRig2D meshes, LalaRigDocument document)
    {
        ArgumentNullException.ThrowIfNull(meshes);
        ArgumentNullException.ThrowIfNull(document);
        if (document.Bones.Count != meshes.BoneCount)
            throw new ArgumentException("Documento e malhas de rigs diferentes.", nameof(document));

        _meshes = meshes;
        _document = document;

        var bones = document.Bones.Count;
        _parents = new int[bones];
        _bind = new Vector2[bones];
        _localRotation = new float[bones];
        _worldRotation = new float[bones];
        _localOffset = new Vector2[bones];
        _position = new Vector2[bones];
        _skin = new Matrix3x2[bones];
        for (var i = 0; i < bones; i++)
        {
            _parents[i] = document.Bones[i].Parent;
            _bind[i] = document.Bones[i].Bind;
            _position[i] = _bind[i];
            _skin[i] = Matrix3x2.Identity;
        }

        var slots = document.Slots.Count;
        _slotMesh = new int[slots];
        _slotRegion = new string[slots];
        _bodySlot = new bool[slots];
        for (var s = 0; s < slots; s++)
        {
            _slotMesh[s] = -1;
            _slotRegion[s] = string.Empty;
            _bodySlot[s] = document.Slots[s].Id is "tail" or "legs" or "torso" or "head" or "wing_near" or "wing_near_under";
        }
    }

    public TexturedMeshRig2D Meshes => _meshes;
    public LalaRigDocument Document => _document;

    /// <summary>Densidade usada na última pose.</summary>
    public LalaRigDetail Detail { get; private set; }

    public bool IsBeakOpen => _beakOpen;
    public bool IsBlinking => _blinking;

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

    public static LalaRigDetail DetailFor(GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!profile.DeformableMesh2DEnabled)
            return LalaRigDetail.Lite;
        return profile.Level == GraphicsQualityLevel.Medium ? LalaRigDetail.Torso : LalaRigDetail.Full;
    }

    /// <summary>Malha desenhada pelo slot na última pose (<c>-1</c> quando escondido).</summary>
    public int VisibleMesh(int slotIndex) => _slotMesh[slotIndex];

    /// <summary>Região do atlas do slot na última pose (vazia quando escondido).</summary>
    public string VisibleRegion(int slotIndex) => _slotMesh[slotIndex] >= 0 ? _slotRegion[slotIndex] : string.Empty;

    /// <summary>Posição de tela de um osso na última pose.</summary>
    public Vector2 BonePosition(int bone) => Vector2.Transform(_bind[bone], _skin[bone]);

    /// <summary>Avança o domínio, escolhe os anexos e deforma as malhas para este quadro.</summary>
    public void Pose(LalaRigController controller, in LalaArtPose pose, GraphicsQualityProfile profile, float dt)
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

        // O domínio simula sempre de frente para +1 e sem alvo: o IK da arte é resolvido aqui
        var speech = float.IsFinite(pose.SpeechAmplitude) ? pose.SpeechAmplitude : 0f;
        var input = new LalaRigStepInput(
            feet,
            velocity,
            DomainSkeletonScale * scale,
            FacingDir: 1,
            pose.Expression,
            LalaPoseMode.IdlePerched,
            speech);
        controller.Step(step, in input, profile);

        var amp = Math.Clamp(profile.MotionAmplitude, 0f, 1f);
        Detail = DetailFor(profile);

        // Direto da amplitude: o mapeamento do domínio põe um piso em quem fala (o bico quase não fechava) e a mola dele,
        // redisparada a cada variação do envelope, congela o ângulo. A histerese já filtra a troca de desenho.
        UpdateBeak(speech, step);

        var hasTarget = pose.PointTarget is { } target && IsFinite(target);
        SelectAttachments(pose.Expression, hasTarget, controller.VisualState.EyeBlinkClosed01);

        var farWing = _document.FarWingSlot >= 0
            ? _document.GetStateAttachment(pose.Expression, _document.FarWingSlot)
            : LalaRigDocument.HiddenAttachment;
        var wingsOpen = farWing >= 0 && farWing == _document.FarWingOpenAttachment;

        SetLocalPose(controller, pose.Expression, wingsOpen, amp);
        ForwardKinematics();

        // Squash & stretch na figura inteira, ancorado nos pés: só nas distâncias entre ossos, os desenhos se separavam e
        // a comemoração abria uma fresta no pescoço
        var squash = controller.Skeleton.SquashScale;
        var artScale = new Vector2(facing * scale * ClampSquash(squash.X), scale * ClampSquash(squash.Y));

        if (hasTarget && farWing >= 0 && farWing == _document.FarWingPointAttachment)
            AimFarWing((pose.PointTarget.GetValueOrDefault() - feet) / artScale, step);
        else
            _wingTracking = false;

        var toScreen = Matrix3x2.CreateScale(artScale) * Matrix3x2.CreateTranslation(feet);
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
                _meshes.DrawMesh(_slotMesh[s], atlas, _slotRegion[s], Color.White);
        }
    }

    /// <summary>Verdadeiro quando o ponto cai no corpo visível (cabeça, tronco, cauda, pernas ou asa recolhida).</summary>
    public bool HitTest(Vector2 point)
    {
        for (var s = 0; s < _slotMesh.Length; s++)
        {
            var mesh = _slotMesh[s];
            if (mesh < 0 || !_bodySlot[s])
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

    // Histerese entre abrir e fechar, segurando cada desenho por 70 ms (sem tremulação)
    private void UpdateBeak(float amplitude, float dt)
    {
        _beakHeld = MathF.Min(_beakHeld + dt, 1f);
        if (_beakHeld < BeakHoldSeconds || (_beakOpen ? amplitude > BeakCloseAtAmplitude : amplitude < BeakOpenAtAmplitude))
            return;

        _beakOpen = !_beakOpen;
        _beakHeld = 0f;
    }

    private void SelectAttachments(LalaExpression expression, bool hasTarget, float blinkClosed)
    {
        var headState = _document.HeadSlot >= 0
            ? _document.GetStateAttachment(expression, _document.HeadSlot)
            : LalaRigDocument.HiddenAttachment;

        // A pálpebra só existe para as cabeças "base" (as demais têm os olhos pintados)
        _blinking = headState == LalaRigDocument.LipSyncAttachment
            && _document.EyelidAttachment >= 0
            && blinkClosed >= BlinkVisibleAt;

        for (var s = 0; s < _slotMesh.Length; s++)
        {
            var index = _document.GetStateAttachment(expression, s);
            if (s == _document.EyelidSlot)
                index = _blinking ? _document.EyelidAttachment : LalaRigDocument.HiddenAttachment;
            else if (index == LalaRigDocument.LipSyncAttachment)
                index = _beakOpen ? _document.BaseOpenAttachment : _document.BaseClosedAttachment;
            else if (s == _document.FarWingSlot && index == _document.FarWingPointAttachment && !hasTarget)
                index = LalaRigDocument.HiddenAttachment;

            if (index < 0)
            {
                _slotMesh[s] = -1;
                continue;
            }

            var attachment = _document.Slots[s].Attachments[index];
            var full = Detail == LalaRigDetail.Full || (Detail == LalaRigDetail.Torso && s == _document.TorsoSlot);
            _slotMesh[s] = full ? attachment.Mesh : attachment.LiteMesh;
            _slotRegion[s] = attachment.RegionId;
        }
    }

    // Rotações locais (ângulo positivo = horário na tela) lidas do domínio já resolvido
    private void SetLocalPose(LalaRigController controller, LalaExpression expression, bool wingsOpen, float amp)
    {
        Array.Clear(_localRotation);
        Array.Clear(_localOffset);

        var skeleton = controller.Skeleton;
        var expressions = controller.Expressions;
        var time = controller.ElapsedTime;
        var root = skeleton.GetWorldTransform(LalaBoneId.RootGroundPivot);
        var pelvis = skeleton.GetWorldTransform(LalaBoneId.Pelvis);

        // Salto de Vitória na raiz (na pélvis ele esticaria pernas e tornozeleira)
        var lift = ((pelvis.Position.Y - root.Position.Y) / (skeleton.Scale * ClampSquash(skeleton.SquashScale.Y)))
            - LalaSkeleton2D.GetRestLocalOffset(LalaBoneId.Pelvis).Y;
        var hop = expression == LalaExpression.Victory
            ? -MathF.Abs(MathF.Sin(time * HopFrequency)) * HopHeightPx * amp
            : 0f;
        _localOffset[(int)LalaBoneId.RootGroundPivot] = new Vector2(0f, hop * DomainToArtUnits);

        // Respiração: com o tronco deformável, sobem o peito e a cauda, e a barra do tronco, as pernas e a bússola ficam
        // paradas. A cauda vai junto porque a asa recolhida cobre um recorte dela. No LOW o tronco é um quad rígido e se
        // soltaria das pernas, então ali a respiração continua na pélvis.
        var breath = new Vector2(0f, (lift - hop) * DomainToArtUnits);
        if (Detail == LalaRigDetail.Lite)
        {
            _localOffset[(int)LalaBoneId.Pelvis] = breath;
        }
        else
        {
            _localOffset[(int)LalaBoneId.SpineChest] = breath;
            _localOffset[(int)LalaBoneId.TailBase] = breath;
        }

        var tail = skeleton.GetWorldTransform(LalaBoneId.TailBase).RotationRad - pelvis.RotationRad;
        _localRotation[(int)LalaBoneId.TailBase] = tail;
        _localRotation[(int)LalaBoneId.TailTip] = tail * 0.7f;
        _localRotation[(int)LalaBoneId.SpineChest] = expressions.SmoothedChestLeanRad;
        _localRotation[(int)LalaBoneId.Head] = expressions.SmoothedHeadTiltRad;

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

    // Topete: quanto cada segmento da cadeia XPBD saiu do repouso, limitado para a arte não abrir fendas
    private void RetargetCrest(LalaRigController controller, float amp)
    {
        var chain = controller.Crest;
        var head = controller.Skeleton.GetWorldTransform(LalaBoneId.Head).RotationRad;
        var first = SignedAngle(Rotate(new Vector2(-2f, -6f), head), chain.MidWorld - chain.AnchorWorld);
        var second = SignedAngle(Rotate(new Vector2(-3f, -5f), head), chain.TipWorld - chain.MidWorld) - first;

        var crest = _document.Crest;
        if (Detail == LalaRigDetail.Full)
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

    // Sobrescreve os ossos da asa distante: IK de 2 ossos (malha completa) ou giro rígido do ombro (malha leve).
    // O alvo vem no espaço da arte (origem nos pés)
    private void AimFarWing(Vector2 local, float dt)
    {
        var ik = _document.FarWing;
        var upper = _bind[ik.Lower] - _bind[ik.Upper];
        var lower = _bind[ik.Tip] - _bind[ik.Lower];
        var rest = _bind[ik.Tip] - _bind[ik.Upper];
        var upperLength = upper.Length();
        var lowerLength = lower.Length();
        var reach = upperLength + lowerLength;
        var shoulder = _position[ik.Upper];

        var goal = ClampToReach(local, shoulder, reach, ik);
        if (!_wingTracking)
        {
            // Parte da ponta em repouso, então a asa levanta até o alvo sem salto
            _wingSpring.TriggerTransition(shoulder + rest, Vector2.Zero, goal, Vector2.Zero, ik.HalfLifeSeconds);
            _wingTracking = true;
        }
        else if (Vector2.DistanceSquared(goal, _wingGoal) > RetargetDistanceSquared)
        {
            _wingSpring.TriggerTransition(
                _wingSpring.Evaluate(_wingGoal), _wingSpring.Velocity, goal, Vector2.Zero, ik.HalfLifeSeconds);
        }

        _wingGoal = goal;
        _wingSpring.Advance(dt);
        var aim = ClampToReach(_wingSpring.Evaluate(goal), shoulder, reach, ik);

        if (Detail == LalaRigDetail.Full)
        {
            var solved = InverseKinematics2D.SolveTwoBone(shoulder, aim, upperLength, lowerLength, ik.BendClockwise);
            _worldRotation[ik.Upper] = solved.UpperAngleRad - Angle(upper);
            _worldRotation[ik.Lower] = solved.LowerAngleRad - Angle(lower);
            _worldRotation[ik.Tip] = _worldRotation[ik.Lower];
            _position[ik.Lower] = solved.Elbow;
            _position[ik.Tip] = solved.EndEffector;
        }
        else
        {
            var turn = Angle(aim - shoulder) - Angle(rest);
            _worldRotation[ik.Upper] = turn;
            _worldRotation[ik.Lower] = turn;
            _worldRotation[ik.Tip] = turn;
            _position[ik.Lower] = shoulder + Rotate(upper, turn);
            _position[ik.Tip] = shoulder + Rotate(rest, turn);
        }
    }

    // Setor e alcance seguros: perto demais dobra a malha, longe demais come a folga até a área dos botões
    private static Vector2 ClampToReach(Vector2 target, Vector2 shoulder, float reach, in LalaRigFarWingIk ik)
    {
        var delta = target - shoulder;
        var angle = Math.Clamp(Angle(delta), ik.MinAngleRad, ik.MaxAngleRad);
        var distance = Math.Clamp(delta.Length(), ik.MinReach * reach, ik.MaxReach * reach);
        return shoulder + Rotate(new Vector2(distance, 0f), angle);
    }

    private static float ClampSquash(float value) => float.IsFinite(value) ? Math.Clamp(value, 0.70f, 1.40f) : 1f;

    private static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);

    private static float Angle(Vector2 v) => MathF.Atan2(v.Y, v.X);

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
