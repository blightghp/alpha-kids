using System.Numerics;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Game.Art;
using AlphaKids.Game.Core;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Guia texturizado (a Lalá, ou a persona de voz) nas telas que desenhavam o mascote vetorial: mesmo centro e escala,
/// atlas carregado uma vez, pose no relógio da cena. Sem o rig ou o atlas local devolve falso e a tela desenha o vetor
/// antigo. Um objeto por lugar na tela, para cada um respirar no próprio ritmo. 0 B por quadro depois de carregar.
/// </summary>
public sealed class StageGuide
{
    // Centro e escala do mascote vetorial → pés e altura da arte
    private const float FeetBelowCenter = 58f;
    private const float HeightPerScale = 140f;
    private const float FlapHz = 2.6f;
    private const float GlideFlapRad = 0.18f;

    // Cumprimento de bico aberto; depois ela relaxa de bico fechado (parada de bico aberto parecia congelada)
    private const float GreetSeconds = 2.6f;

    private readonly string _characterId;
    private CharacterRigActor? _actor;
    private bool _tried;
    private float _lastTime = float.NaN;
    private LalaExpression _asked;
    private float _askedSeconds;

    public StageGuide(string characterId = "lala") => _characterId = characterId;

    public string CharacterId => _characterId;

    /// <summary>Ângulo das asas pedido ao rig no último quadro de voo (testes).</summary>
    internal float LastFlapRad { get; private set; }

    /// <summary>Expressão da arte para o humor pedido às telas vetoriais.</summary>
    public static LalaExpression ExpressionFor(MascotMood mood) => mood switch
    {
        MascotMood.Talking => LalaExpression.Speaking,
        MascotMood.Happy or MascotMood.Encouraging => LalaExpression.Encouraging,
        MascotMood.Celebrating => LalaExpression.Victory,
        MascotMood.Thinking => LalaExpression.GentleDoubt,
        _ => LalaExpression.Neutral,
    };

    /// <summary>Desenha no lugar do mascote vetorial (centro e escala dele). Falso: a arte não está disponível.</summary>
    /// <param name="time">Relógio da cena, para o passo da animação.</param>
    public bool TryShow(GameServices services, Vector2 center, float scale, MascotMood mood, float time, int facing = 1) =>
        TryShowAt(
            services,
            center + new Vector2(0f, FeetBelowCenter * scale),
            HeightPerScale * scale,
            ExpressionFor(mood),
            time,
            facing);

    /// <summary>Desenha com os pés em <paramref name="feet"/> e a altura pedida.</summary>
    public bool TryShowAt(
        GameServices services,
        Vector2 feet,
        float height,
        LalaExpression expression,
        float time,
        int facing = 1,
        RigFlight? flight = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (!_tried)
        {
            _tried = true;
            _actor = CharacterRigActor.TryCreate(services, _characterId);
        }

        if (_actor is null)
            return false;

        var dt = float.IsNaN(_lastTime) ? 0f : Math.Clamp(time - _lastTime, 0f, 0.1f);
        _lastTime = time;

        _askedSeconds = expression == _asked ? _askedSeconds + dt : 0f;
        _asked = expression;
        if (expression == LalaExpression.Encouraging && _askedSeconds > GreetSeconds)
            expression = LalaExpression.Neutral;

        var speech = services.Speech.IsSpeaking ? services.Speech.CurrentSpeechAmplitude : 0f;
        _actor.Update(
            dt, feet, height, facing, expression, pointTarget: null, speech, protectedZone: null,
            services.QualityManager.ActiveProfile, flight: flight);
        if (!_actor.IsDrawable)
            return false;

        // Sombra de contato só quando está pousada (em voo quem desenha é a cena)
        if (flight is null)
        {
            var rig = _actor.Rig;
            GroundShadow.Draw(feet, height * (rig.RestMax.X - rig.RestMin.X) / rig.RestHeight * 0.6f, rig.CartoonLift);
        }

        _actor.Draw();
        return true;
    }

    /// <summary>
    /// Voo do mapa da ilha: o centro do corpo e a fase do <see cref="LalaFlightPose"/> (agachar, voar e pousar).
    /// </summary>
    public bool TryShowFlying(GameServices services, Vector2 center, float scale, in LalaFlightPose pose, float time)
    {
        var height = HeightPerScale * 1.07f * scale;
        var facing = pose.FacingDir < 0f ? -1 : 1;
        var stretch = new Vector2(Math.Clamp(pose.ScaleX, 0.75f, 1.25f), Math.Clamp(pose.ScaleY, 0.75f, 1.25f));
        var speaking = services.Speech.IsSpeaking;

        if (pose.State is LalaFlightState.IdlePerched)
        {
            return TryShowAt(
                services, center + new Vector2(0f, 48f * scale), height,
                speaking ? LalaExpression.Speaking : LalaExpression.Neutral, time, facing);
        }

        if (pose.State is LalaFlightState.AnticipationCrouch or LalaFlightState.TouchdownSquash)
        {
            return TryShowAt(
                services, center + new Vector2(0f, 48f * scale), height, LalaExpression.Neutral, time, facing,
                new RigFlight(0f, 0f, 0f, 0f, stretch));
        }

        // No modo Conforto as asas ficam no planeio calmo: bater sem parar é o que o modo evita
        var flap = pose.IsGliding || services.QualityManager.ActiveProfile.VisualComfortModeActive
            ? GlideFlapRad
            : MathF.Sin(time * MathF.Tau * FlapHz) * 0.55f;
        LastFlapRad = flap;
        var tilt = (10f + (pose.BankAngleDeg * 0.3f * facing)) * (MathF.PI / 180f);
        return TryShowAt(
            services, center + new Vector2(0f, height * 0.42f), height, LalaExpression.Victory, time, facing,
            new RigFlight(flap, tilt, 0.25f, 0.7f, stretch));
    }

    /// <summary>Voo simples para a barra de carregamento: batida contínua de asas, sem as fases do mapa.</summary>
    public bool TryShowSoaring(GameServices services, Vector2 center, float scale, float time)
    {
        var profile = services.QualityManager.ActiveProfile;
        var motion = Math.Clamp(profile.MotionAmplitude, 0f, 1f);
        var flap = profile.VisualComfortModeActive
            ? GlideFlapRad
            : MathF.Sin(time * MathF.Tau * FlapHz) * 0.5f * MathF.Max(0.35f, motion);
        LastFlapRad = flap;
        var height = HeightPerScale * scale;
        return TryShowAt(
            services, center + new Vector2(0f, height * 0.42f), height, LalaExpression.Victory, time, 1,
            new RigFlight(flap, 10f * (MathF.PI / 180f), 0.25f, 0.7f, Vector2.One));
    }
}
