using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Simulation;

namespace AlphaKids.Domain.Toon.Lala;

/// <summary>
/// Cadeia física dinâmica do topete de penas da Lalá (<c>PR-RIG-LALA</c> / T-GDD §4.3):
/// <list type="bullet">
///   <item><b>MÉDIO / ALTO / MUITO ALTO:</b> instância leve dedicada de <see cref="XpbdSolver2D"/> (<c>8</c> partículas,
///         <c>8</c> restrições) rodando em <c>4 / 6 / 8</c> sub-passos, com restrição inextensível (<c>α = 0,0001</c>),
///         mola de forma para pose ereta (<c>α = 0,0035</c>) e arrasto aerodinâmico proporcional à velocidade da Lalá.</item>
///   <item><b>LOW / Modo Conforto:</b> solver desligado (<c>0</c> sub-passos); ângulo resolvido em 1 linha analítica
///         <c>θ = clamp(-0,0018·vx - 0,0012·vy, -0,48, 0,48) + A·0,05·sin(4,2·t)</c>.</item>
/// </list>
/// Estritamente <b>0 B alocados por quadro</b>.
/// </summary>
public sealed class LalaCrestXpbdChain
{
    public const float Segment1LengthPx = 6.32f; // (-2, -9) -> (-4, -15)
    public const float Segment2LengthPx = 5.83f; // (-4, -15) -> (-7, -20)
    public const float DistanceCompliance = 0.0001f;
    public const float RestPoseTetherCompliance = 0.0035f;

    private readonly XpbdSolver2D _solver = new(maxParticles: 8, maxConstraints: 8);
    private readonly Vector2[] _featherTips = new Vector2[3];

    private Vector2 _anchorWorld;
    private Vector2 _midWorld;
    private Vector2 _tipWorld;
    private float _currentScale = 1f;
    private bool _initialized;

    public LalaCrestXpbdChain()
    {
        RebuildConstraints(Vector2.Zero, facingDir: 1, headRotationRad: 0f, scale: 1f);
    }

    public Vector2 AnchorWorld => _anchorWorld;
    public Vector2 MidWorld => _midWorld;
    public Vector2 TipWorld => _tipWorld;

    /// <summary>As 3 pontas das penas do topete (principal, frontal e traseira) prontas para desenho (0 B).</summary>
    public ReadOnlySpan<Vector2> FeatherTips => _featherTips;

    /// <summary>Ângulo efetivo atual do topete (radianos) relativo ao eixo vertical da cabeça.</summary>
    public float CurrentAngleRad { get; private set; }

    /// <summary>Quantidade de sub-passos XPBD executados no último passo (0 no LOW ou Modo Conforto).</summary>
    public int LastSubStepsExecuted { get; private set; }

    /// <summary>Verdadeiro quando o último passo usou o fallback analítico pré-assado (LOW / Conforto).</summary>
    public bool UsedBakedAnalyticalFallback { get; private set; }

    /// <summary>Reposiciona instantaneamente o topete na pose de repouso (útil em teleporte de cena).</summary>
    public void ResetToAnchor(Vector2 anchorWorld, int facingDir, float headRotationRad, float scale)
    {
        RebuildConstraints(anchorWorld, facingDir, headRotationRad, MathF.Max(0.05f, scale));
    }

    /// <summary>
    /// Avança o topete por <paramref name="dt"/> segundos respondendo à velocidade <paramref name="lalaVelocity"/>,
    /// brisa costeira e <paramref name="crestRuffle"/> (eriçamento cômico em <c>Susto / "Ufa!"</c>).
    /// </summary>
    public void Step(
        float dt,
        float elapsedTime,
        Vector2 anchorWorld,
        int facingDir,
        float headRotationRad,
        float scale,
        Vector2 lalaVelocity,
        float crestRuffle,
        GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var safeScale = MathF.Max(0.05f, float.IsFinite(scale) ? scale : 1f);
        var facing = facingDir < 0 ? -1f : 1f;
        var clampedDt = Math.Clamp(float.IsFinite(dt) ? dt : 0f, 0f, 0.05f);
        var ruffle = Math.Clamp(float.IsFinite(crestRuffle) ? crestRuffle : 0f, 0f, 1f);
        var vel = new Vector2(
            float.IsFinite(lalaVelocity.X) ? lalaVelocity.X : 0f,
            float.IsFinite(lalaVelocity.Y) ? lalaVelocity.Y : 0f);

        // Reconstrói restrições apenas se a escala mudou significativamente (ou no primeiro tick)
        if (!_initialized || MathF.Abs(safeScale - _currentScale) > 0.01f)
            RebuildConstraints(anchorWorld, facingDir, headRotationRad, safeScale);

        // Teleporte (distância > 80 px em 1 frame): realinha sem esticar o topete pela tela
        if (Vector2.DistanceSquared(anchorWorld, _anchorWorld) > (80f * safeScale) * (80f * safeScale))
            RebuildConstraints(anchorWorld, facingDir, headRotationRad, safeScale);

        _anchorWorld = anchorWorld;

        // Perfil LOW ou Modo Conforto Visual: fallback analítico de 1 linha (T-GDD §4.3 — 0 sub-passos XPBD!)
        var useAnalyticalFallback = profile.UseBakedCrestFallback
            || !profile.XpbdPhysicsEnabled
            || profile.XpbdSubSteps <= 0
            || profile.VisualComfortModeActive;

        if (useAnalyticalFallback)
        {
            UsedBakedAnalyticalFallback = true;
            LastSubStepsExecuted = 0;

            var amp = profile.DecorativeMotionAmplitude; // Conforto: crista sem brisa
            var theta = Math.Clamp((-0.0018f * vel.X) - (0.0012f * vel.Y), -0.48f, 0.48f)
                + (amp * 0.05f * MathF.Sin(4.2f * elapsedTime));
            CurrentAngleRad = theta;

            var baseAngle = headRotationRad + (theta * facing) - (0.30f * facing);
            var dir1 = RotateUp(baseAngle);
            var dir2 = RotateUp(baseAngle + (theta * 0.45f * facing) - (0.18f * facing));

            _midWorld = _anchorWorld + (dir1 * (Segment1LengthPx * safeScale));
            _tipWorld = _midWorld + (dir2 * (Segment2LengthPx * safeScale));
            ComputeThreeFeatherTips(facing, safeScale, ruffle);
            return;
        }

        // Perfis MÉDIO (4), ALTO (6) e MUITO ALTO (8): simulação XPBD real com rest-pose tether e arrasto!
        UsedBakedAnalyticalFallback = false;
        LastSubStepsExecuted = Math.Clamp(profile.XpbdSubSteps, 1, 12);

        ComputeRestTargets(anchorWorld, facing, headRotationRad, safeScale, out var restMid, out var restTip);

        _solver.SetParticlePosition(0, anchorWorld.X, anchorWorld.Y);
        _solver.SetParticlePosition(3, restMid.X, restMid.Y);
        _solver.SetParticlePosition(4, restTip.X, restTip.Y);

        // Força externa: arrasto aerodinâmico proporcional à velocidade da Lalá e à escala + brisa costeira + eriçamento
        var breezeX = ((28f * MathF.Sin(elapsedTime * 2.3f)) + (12f * MathF.Cos(elapsedTime * 4.1f))) * safeScale;
        var breezeY = (10f * MathF.Sin(elapsedTime * 3.1f)) * safeScale;
        var dragForce = new Vector2(-4.8f * vel.X * safeScale, -3.2f * vel.Y * safeScale);
        var ruffleLift = new Vector2(0f, -260f * ruffle * safeScale);
        var gravityLight = new Vector2(0f, 22f * safeScale);

        _solver.Step(
            clampedDt,
            gravity: gravityLight + ruffleLift,
            windAcceleration: dragForce + new Vector2(breezeX, breezeY),
            damping: 3.4f,
            subSteps: LastSubStepsExecuted);

        _midWorld = _solver.GetPosition(1);
        _tipWorld = _solver.GetPosition(2);

        var crestVec = _tipWorld - _anchorWorld;
        CurrentAngleRad = crestVec.LengthSquared() > 1e-5f
            ? MathF.Atan2(crestVec.X, -crestVec.Y) - headRotationRad
            : 0f;

        ComputeThreeFeatherTips(facing, safeScale, ruffle);
    }

    private void RebuildConstraints(Vector2 anchorWorld, int facingDir, float headRotationRad, float scale)
    {
        _currentScale = scale;
        _anchorWorld = anchorWorld;
        var facing = facingDir < 0 ? -1f : 1f;
        ComputeRestTargets(anchorWorld, facing, headRotationRad, scale, out var restMid, out var restTip);

        _solver.Clear();
        var p0 = _solver.AddParticle(anchorWorld.X, anchorWorld.Y, invMass: 0f);
        var p1 = _solver.AddParticle(restMid.X, restMid.Y, invMass: 1.0f);
        var p2 = _solver.AddParticle(restTip.X, restTip.Y, invMass: 1.4f);
        var t1 = _solver.AddParticle(restMid.X, restMid.Y, invMass: 0f);
        var t2 = _solver.AddParticle(restTip.X, restTip.Y, invMass: 0f);

        // Restrições estruturais inextensíveis (α = 0,0001)
        _solver.AddDistanceConstraint(p0, p1, Segment1LengthPx * scale, DistanceCompliance);
        _solver.AddDistanceConstraint(p1, p2, Segment2LengthPx * scale, DistanceCompliance);

        // Molas macias de pose de repouso (α = 0,0035) evitando que o topete colapse sobre a cabeça
        _solver.AddDistanceConstraint(p1, t1, 0.5f * scale, RestPoseTetherCompliance);
        _solver.AddDistanceConstraint(p2, t2, 0.8f * scale, RestPoseTetherCompliance);

        _midWorld = restMid;
        _tipWorld = restTip;
        _initialized = true;
        ComputeThreeFeatherTips(facing, scale, ruffle: 0f);
    }

    private static void ComputeRestTargets(
        Vector2 anchor,
        float facing,
        float headRotationRad,
        float scale,
        out Vector2 restMid,
        out Vector2 restTip)
    {
        var (sin, cos) = MathF.SinCos(headRotationRad);
        var localMid = new Vector2(-2.0f * facing * scale, -6.0f * scale);
        var localTip = new Vector2(-5.0f * facing * scale, -11.0f * scale);

        restMid = anchor + new Vector2((localMid.X * cos) - (localMid.Y * sin), (localMid.X * sin) + (localMid.Y * cos));
        restTip = anchor + new Vector2((localTip.X * cos) - (localTip.Y * sin), (localTip.X * sin) + (localTip.Y * cos));
    }

    private void ComputeThreeFeatherTips(float facing, float scale, float ruffle)
    {
        var axis = _tipWorld - _anchorWorld;
        var len = axis.Length();
        var dir = len > 1e-4f ? axis / len : new Vector2(-0.35f * facing, -0.93f);
        var perp = new Vector2(-dir.Y, dir.X);
        var spread = (3.4f + (4.2f * ruffle)) * scale;

        // Pena central alta (principal), pena frontal menor e pena traseira elegante (PR-RIG-LALA)
        _featherTips[0] = _tipWorld;
        _featherTips[1] = _anchorWorld + (dir * (len * 0.78f)) + (perp * (spread * facing));
        _featherTips[2] = _anchorWorld + (dir * (len * 0.86f)) - (perp * (spread * 0.92f * facing));
    }

    private static Vector2 RotateUp(float angleRad)
    {
        var (sin, cos) = MathF.SinCos(angleRad);
        return new Vector2(sin, -cos);
    }
}
