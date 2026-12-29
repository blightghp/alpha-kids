using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Toon.Lala;

namespace AlphaKids.Domain.Tests;

/// <summary>
/// Micro-Fase B.2 (T-GDD §4 &amp; <c>PR-RIG-LALA</c>): valida o esqueleto de 15 ossos, proporção 1,5 blocos,
/// invariante da bússola não espelhada no tornozelo esquerdo, 2-Bone IK com clamp fora da Zona A,
/// malhas deformáveis 2D (<c>0 / 40 / 112 / 208</c> vértices), topete XPBD (<c>0-baked / 4 / 6 / 8</c>),
/// 6 expressões com transições C1 sem pop, lip-sync <c>0°..22°</c>, Hitbox/Hurtbox e <b>0 B em 12.000 ticks</b>.
/// </summary>
public sealed class StageB2LalaRigDomainTests
{
    [Fact]
    public void Skeleton_Has15BonesGreenPivot1Point5BlocksHeightAndPersistentNonMirroredLeftAnkleCompass()
    {
        var sk = new LalaSkeleton2D
        {
            RootPosition = new Vector2(500f, 400f),
            Scale = 1.0f,
            FacingDir = 1,
        };
        sk.EvaluateForwardKinematics();

        Assert.Equal(15, LalaSkeleton2D.BoneCount);
        Assert.Equal(15, sk.WorldTransforms.Length);
        Assert.Equal(-1, LalaSkeleton2D.GetParentIndex(LalaBoneId.RootGroundPivot));
        for (var i = 1; i < LalaSkeleton2D.BoneCount; i++)
            Assert.InRange(LalaSkeleton2D.GetParentIndex((LalaBoneId)i), 0, i - 1);

        // Pivô verde exato em (500, 400) e altura ereta = 1,5 blocos (48 px ± 5%)
        Assert.Equal(new Vector2(500f, 400f), sk.GetBoneWorldPosition(LalaBoneId.RootGroundPivot));
        var expectedHeight = LalaSkeleton2D.CanonicalRestHeightPx; // 48 px = 1.5 * 32 px
        Assert.InRange(sk.CurrentStandingHeightPx, expectedHeight * 0.95f, expectedHeight * 1.05f);

        // Bússola no tornozelo esquerdo visível e NÃO espelhada olhando para a direita
        var compassRight = sk.GetSocketPose(LalaSocketId.AnkletCompassL);
        Assert.False(compassRight.Mirrored);
        Assert.True(compassRight.DrawInForeground);
        Assert.True(Vector2.Distance(compassRight.Position, sk.GetBoneWorldPosition(LalaBoneId.LegLeft)) < 6f);

        // Virar para a esquerda (FacingDir = -1): bússola continua ancorada no tornozelo esquerdo e NUNCA espelha!
        sk.FacingDir = -1;
        sk.EvaluateForwardKinematics();
        var compassLeft = sk.GetSocketPose(LalaSocketId.AnkletCompassL);
        Assert.False(compassLeft.Mirrored);
        Assert.True(compassLeft.DrawInForeground);
        Assert.True(Vector2.Distance(compassLeft.Position, sk.GetBoneWorldPosition(LalaBoneId.LegLeft)) < 6f);
    }

    [Fact]
    public void Skeleton_TwoBoneWingIkReachesTargetAndClampsStrictlyOutsideProtectedZoneA()
    {
        var sk = new LalaSkeleton2D
        {
            RootPosition = new Vector2(400f, 420f),
            Scale = 2.0f,
            FacingDir = 1,
        };
        sk.EvaluateForwardKinematics();

        var zoneA = new LalaRect2D(440f, 320f, 220f, 120f);
        // Alvo intencionalmente DENTRO da Zona A de leitura
        var insideZoneTarget = new Vector2(520f, 370f);
        Assert.True(zoneA.Contains(insideZoneTarget));

        for (var i = 0; i < 40; i++)
        {
            sk.EvaluateForwardKinematics();
            sk.ApplyWingTwoBoneIk(isRightWing: true, insideZoneTarget, dt: 1f / 60f, protectedZoneA: zoneA, zoneAMarginPx: 10f);
        }

        var tip = sk.GetBoneWorldPosition(LalaBoneId.WingRTip);
        Assert.False(zoneA.Contains(tip), $"A ponta da asa IK jamais pode invadir a Zona A! Pos={tip}");
        Assert.True(tip.X <= zoneA.Left - 8f, $"A ponta da asa deveria parar à esquerda da Zona A (X={tip.X}, ZoneLeft={zoneA.Left}).");

        // Hitbox da ponta da asa sincronizada com o osso transformado pelo 2-Bone IK
        var volumes = sk.ComputeCollisionVolumes();
        Assert.Equal(tip, volumes.WingTipRHitbox.Center);
        Assert.Equal(16f, volumes.WingTipRHitbox.Radius, 2); // 8 * scale(2)
        Assert.Equal(25f, volumes.BodyHurtbox.Radius, 2);    // 12.5 * scale(2)
        Assert.True(volumes.BodyHurtbox.Radius < volumes.BroadphaseAabb.Width * 0.40f);
    }

    [Theory]
    [InlineData(GraphicsQualityLevel.Low, 0, 0, true)]
    [InlineData(GraphicsQualityLevel.Medium, 40, 56, false)]
    [InlineData(GraphicsQualityLevel.High, 112, 168, false)]
    [InlineData(GraphicsQualityLevel.VeryHigh, 208, 320, false)]
    public void DeformableMesh2D_MatchesExactProfileBudgetsAndSkinsWithoutNaN(
        GraphicsQualityLevel level,
        int expectedVertices,
        int expectedTriangles,
        bool expectedRigidFallback)
    {
        var profile = GraphicsQualityProfiles.ForLevel(level);
        var mesh = LalaDeformableMesh2D.ForProfile(profile);

        Assert.Equal(profile.LalaMeshVertexCount, mesh.VertexCount);
        Assert.Equal(profile.LalaMeshTriangleCount, mesh.TriangleCount);
        Assert.Equal(expectedVertices, mesh.VertexCount);
        Assert.Equal(expectedTriangles, mesh.TriangleCount);
        Assert.Equal(expectedRigidFallback, mesh.IsRigidFallback);

        var sk = new LalaSkeleton2D
        {
            RootPosition = new Vector2(640f, 380f),
            Scale = 2.5f,
            FacingDir = 1,
        };
        sk.SetLocalRotation(LalaBoneId.WingRShoulder, -0.5f);
        sk.SetLocalRotation(LalaBoneId.TailBase, 0.25f);
        sk.EvaluateForwardKinematics();
        mesh.Skin(sk);

        for (var i = 0; i < mesh.VertexCount; i++)
        {
            Assert.InRange(mesh.Bone0[i], (byte)0, (byte)(LalaSkeleton2D.BoneCount - 1));
            Assert.InRange(mesh.Bone1[i], (byte)0, (byte)(LalaSkeleton2D.BoneCount - 1));
            Assert.InRange(mesh.Weight0[i], 0f, 1f);
            Assert.True(float.IsFinite(mesh.WorldPositions[i].X) && float.IsFinite(mesh.WorldPositions[i].Y));
        }

        for (var t = 0; t < mesh.TriangleCount * 3; t++)
            Assert.InRange(mesh.Triangles[t], (ushort)0, (ushort)(mesh.VertexCount - 1));
    }

    [Fact]
    public void CrestXpbdChain_ReactsToFlightVelocityAcross4ProfilesAndFallsBackAnalyticallyInLowAndComfort()
    {
        var anchor = new Vector2(640f, 300f);

        // 1) LOW -> fallback analítico (0 sub-passos XPBD) reagindo à velocidade
        var low = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Low);
        var lowChain = new LalaCrestXpbdChain();
        lowChain.ResetToAnchor(anchor, facingDir: 1, headRotationRad: 0f, scale: 2f);
        lowChain.Step(1f / 60f, 0.5f, anchor, 1, 0f, 2f, new Vector2(300f, 0f), 0f, low);
        Assert.True(lowChain.UsedBakedAnalyticalFallback);
        Assert.Equal(0, lowChain.LastSubStepsExecuted);
        Assert.True(lowChain.CurrentAngleRad < -0.25f, $"Topete analítico deveria inclinar para trás em voo rápido ({lowChain.CurrentAngleRad}).");

        // 2) MÉDIO (4), ALTO (6), MUITO ALTO (8) -> XPBD ativo com arrasto aerodinâmico real
        (GraphicsQualityLevel Level, int ExpectedSteps)[] xpbdTiers =
        [
            (GraphicsQualityLevel.Medium, 4),
            (GraphicsQualityLevel.High, 6),
            (GraphicsQualityLevel.VeryHigh, 8),
        ];

        foreach (var (level, expectedSteps) in xpbdTiers)
        {
            var prof = GraphicsQualityProfiles.ForLevel(level);
            var chain = new LalaCrestXpbdChain();
            chain.ResetToAnchor(anchor, facingDir: 1, headRotationRad: 0f, scale: 2f);
            var restTipX = chain.TipWorld.X;

            for (var i = 0; i < 30; i++)
                chain.Step(1f / 60f, i / 60f, anchor, 1, 0f, 2f, new Vector2(320f, 0f), 0f, prof);

            Assert.False(chain.UsedBakedAnalyticalFallback);
            Assert.Equal(expectedSteps, chain.LastSubStepsExecuted);
            Assert.True(chain.TipWorld.X < restTipX - 3f, $"Topete XPBD ({level}) deveria arrastar para trás com vx=+320.");
        }

        // 3) Modo Conforto Visual em MUITO ALTO força fallback analítico seguro (0 XPBD)
        var comfortUltra = GraphicsQualityProfiles.ApplyComfortMode(GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.VeryHigh));
        var comfortChain = new LalaCrestXpbdChain();
        comfortChain.Step(1f / 60f, 0.2f, anchor, 1, 0f, 2f, Vector2.Zero, 0f, comfortUltra);
        Assert.True(comfortChain.UsedBakedAnalyticalFallback);
        Assert.Equal(0, comfortChain.LastSubStepsExecuted);
    }

    [Fact]
    public void Expressions_All6CanonicalStatesSmoothInertialTransitionsAndRealTimeLipSync()
    {
        var ctrl = new LalaExpressionController();

        // Estabiliza em Neutra
        for (var i = 0; i < 30; i++)
            ctrl.Update(1f / 60f, LalaExpression.Neutral, LalaPoseMode.IdlePerched, 0f, 1f);
        var neutralTilt = ctrl.CurrentState.HeadTiltDeg;
        Assert.InRange(neutralTilt, -0.5f, 0.5f);

        // Troca abrupta para Dúvida Gentil (-13°): inercialização C1 impede salto brusco ("pop") no 1º quadro!
        var firstDoubt = ctrl.Update(1f / 60f, LalaExpression.GentleDoubt, LalaPoseMode.IdlePerched, 0f, 1f);
        Assert.True(MathF.Abs(firstDoubt.HeadTiltDeg - neutralTilt) < 3.0f, $"Transição teve pop brusco no 1º quadro: {firstDoubt.HeadTiltDeg}°");
        Assert.True(firstDoubt.ShowHeldOpenCompass);

        // Após 0,8 s converge suavemente para ~ -13°
        for (var i = 0; i < 48; i++)
            ctrl.Update(1f / 60f, LalaExpression.GentleDoubt, LalaPoseMode.IdlePerched, 0f, 1f);
        Assert.InRange(ctrl.CurrentState.HeadTiltDeg, -13.5f, -12.0f);

        // Vitória!: pupilas estrela + 3 estrelas no socket head_fx + abertura real do bico (> 13°) após convergência da mola!
        var victory = ctrl.Update(1f / 60f, LalaExpression.Victory, LalaPoseMode.IdlePerched, 0f, 1f);
        Assert.True(victory.StarPupils);
        Assert.True(victory.ShowVictoryHeadStars);
        for (var i = 0; i < 25; i++)
            victory = ctrl.Update(1f / 60f, LalaExpression.Victory, LalaPoseMode.IdlePerched, 0f, 1f);
        Assert.InRange(victory.BeakOpenAngleDeg, 13.0f, 17.0f);

        // Susto / Dano ("Ufa!"): olhos arregalados + topete eriçado
        var startle = ctrl.Update(1f / 60f, LalaExpression.ComicStartle, LalaPoseMode.IdlePerched, 0f, 1f);
        Assert.True(startle.WideStartleEyes);
        Assert.True(startle.CrestRuffle01 >= 0.95f);

        // Lip-sync 0°..22° com amplitude real do TTS + cobertura dos visemas
        var seenVisemes = new HashSet<LalaViseme>();
        for (var step = 0; step < 36; step++)
        {
            var amp = (step % 10) / 9f;
            var (viseme, deg) = LalaExpressionController.ResolveLipSync(LalaExpression.Speaking, amp, step * (1f / 12f));
            Assert.InRange(deg, 0f, LalaExpressionController.MaxBeakOpenDeg);
            seenVisemes.Add(viseme);
        }

        Assert.True(seenVisemes.Count >= 5, $"Lip-sync deveria variar entre múltiplos visemas fonéticos (vistos: {seenVisemes.Count}).");

        // Mapa-Múndi ativa prop do mapa brilhante
        var mapState = ctrl.Update(1f / 60f, LalaExpression.Neutral, LalaPoseMode.WorldMapCarry, 0f, 1f);
        Assert.True(mapState.ShowHeldWorldMap);
    }

    [Fact]
    public void Expressions_BeakFollowsASpeechEnvelopeThatChangesEveryFrame()
    {
        var ctrl = new LalaExpressionController();
        const float dt = 1f / 60f;
        var minDeg = float.MaxValue;
        var maxDeg = float.MinValue;
        var errorSum = 0f;
        const int frames = 180;

        for (var i = 0; i < frames; i++)
        {
            // Envelope de fala: o alvo muda em todos os quadros, como a amplitude real de uma narração.
            var t = i * dt;
            var amp = Math.Clamp(0.45f + (0.38f * MathF.Sin(21f * t)) + (0.17f * MathF.Sin(33f * t)), 0f, 1f);
            var state = ctrl.Update(dt, LalaExpression.Speaking, LalaPoseMode.IdlePerched, amp, 1f);
            var (_, targetDeg) = LalaExpressionController.ResolveLipSync(LalaExpression.Speaking, amp, (i + 1) * dt);

            minDeg = MathF.Min(minDeg, state.BeakOpenAngleDeg);
            maxDeg = MathF.Max(maxDeg, state.BeakOpenAngleDeg);
            errorSum += MathF.Abs(state.BeakOpenAngleDeg - targetDeg);
        }

        Assert.True(maxDeg - minDeg > 8f, $"o bico mal se move: {minDeg:F1}°..{maxDeg:F1}°");
        Assert.True(errorSum / frames < 6f, $"o bico não acompanha a fala: erro médio {errorSum / frames:F1}°");
    }

    [Fact]
    public void RigController_ComfortModeHoldsBodyTailAndCrestStillWhileTheBeakStillSpeaks()
    {
        static (float Travel, float BeakDeg) Run(GraphicsQualityProfile profile)
        {
            var rig = new LalaRigController();
            var input = new LalaRigStepInput(
                RootPosition: new Vector2(560f, 440f), Velocity: Vector2.Zero, Scale: 2f, FacingDir: 1,
                Expression: LalaExpression.Speaking, PoseMode: LalaPoseMode.IdlePerched, SpeechAmplitude: 0.6f);
            for (var i = 0; i < 120; i++)
                rig.Step(1f / 60f, in input, profile); // molas assentadas

            var tail = rig.Skeleton.GetBoneWorldPosition(LalaBoneId.TailTip);
            var chest = rig.Skeleton.GetBoneWorldPosition(LalaBoneId.SpineChest);
            var wing = rig.Skeleton.GetBoneWorldPosition(LalaBoneId.WingLElbow);
            var crest = rig.Crest.CurrentAngleRad;
            var travel = 0f;
            for (var i = 0; i < 90; i++)
            {
                rig.Step(1f / 60f, in input, profile);
                travel = MathF.Max(travel, Vector2.Distance(tail, rig.Skeleton.GetBoneWorldPosition(LalaBoneId.TailTip)));
                travel = MathF.Max(travel, Vector2.Distance(chest, rig.Skeleton.GetBoneWorldPosition(LalaBoneId.SpineChest)));
                travel = MathF.Max(travel, Vector2.Distance(wing, rig.Skeleton.GetBoneWorldPosition(LalaBoneId.WingLElbow)));
                travel = MathF.Max(travel, MathF.Abs(crest - rig.Crest.CurrentAngleRad) * 100f);
            }

            return (travel, rig.Expressions.CurrentState.BeakOpenAngleDeg);
        }

        var normal = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var comfort = Run(GraphicsQualityProfiles.ApplyComfortMode(normal));

        Assert.True(Run(normal).Travel > 1f, "Fora do Conforto o corpo precisa respirar e gesticular.");
        Assert.InRange(comfort.Travel, 0f, 0.05f);
        Assert.True(comfort.BeakDeg > 4f, $"A fala precisa continuar mexendo o bico: {comfort.BeakDeg:F1}°");
    }

    [Fact]
    public void RigController_12000TicksAcrossAll4ProfilesAllocateZeroBytesOnGcHeap()
    {
        var rig = new LalaRigController();
        var profiles = new[]
        {
            GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Low),
            GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Medium),
            GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High),
            GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.VeryHigh),
        };
        var zoneA = new LalaRect2D(700f, 240f, 200f, 120f);

        // Aquecimento de JIT em todos os 4 perfis, expressões e poses antes da medição estrita
        for (var p = 0; p < profiles.Length; p++)
        {
            for (var e = 0; e < 6; e++)
            {
                var warmInput = new LalaRigStepInput(
                    RootPosition: new Vector2(560f, 440f),
                    Velocity: new Vector2(180f, -20f),
                    Scale: 2.0f,
                    FacingDir: (e & 1) == 0 ? 1 : -1,
                    Expression: (LalaExpression)e,
                    PoseMode: (LalaPoseMode)e,
                    SpeechAmplitude: 0.6f,
                    WingPointTargetWorld: e == 3 ? new Vector2(740f, 300f) : null,
                    ProtectedZoneA: zoneA);
                rig.Step(1f / 60f, in warmInput, profiles[p]);
            }
        }

        // DoD B.2: 12.000 ticks consecutivos nos 4 perfis com 0 B alocados no heap!
        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (var tick = 0; tick < 12_000; tick++)
        {
            var profile = profiles[tick / 3_000];
            var expr = (LalaExpression)((tick / 120) % 6);
            var pose = (LalaPoseMode)((tick / 200) % 6);
            var facing = ((tick / 500) & 1) == 0 ? 1 : -1;
            var speech = expr == LalaExpression.Speaking ? 0.5f : 0f;

            var input = new LalaRigStepInput(
                RootPosition: new Vector2(560f, 440f),
                Velocity: new Vector2(pose == LalaPoseMode.FastFlight ? 280f * facing : 0f, 0f),
                Scale: 2.0f,
                FacingDir: facing,
                Expression: expr,
                PoseMode: pose,
                SpeechAmplitude: speech,
                WingPointTargetWorld: expr == LalaExpression.Encouraging ? new Vector2(740f, 300f) : null,
                ProtectedZoneA: zoneA);

            rig.Step(1f / 60f, in input, profile);
        }

        var allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;
        Assert.Equal(0L, allocatedBytes);
    }
}
