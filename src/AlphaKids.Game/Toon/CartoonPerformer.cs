using System.Numerics;
using AlphaKids.Domain.Toon.Lala;

namespace AlphaKids.Game.Toon;

/// <summary>Temperamento de desenho animado de um personagem (amplitudes com a intensidade do perfil em 1).</summary>
/// <param name="Breath">Esticar e achatar da respiração, em fração da altura.</param>
/// <param name="BreathHz">Frequência da respiração.</param>
/// <param name="SwayDegrees">Balanço do corpo em torno dos pés.</param>
/// <param name="SwayHz">Frequência do balanço.</param>
/// <param name="LookDegrees">Giro máximo da cabeça ao olhar em volta.</param>
/// <param name="IdleGesture">Fração do gesto de fala usada em repouso (braço, chapéu).</param>
/// <param name="Pop">Força da antecipação com mola na troca de expressão.</param>
/// <param name="HopEvery">Segundos entre pulinhos espontâneos (0: não pula).</param>
/// <param name="Bob">Sobe e desce flutuando, em fração da altura.</param>
public readonly record struct CartoonStyle(
    float Breath,
    float BreathHz,
    float SwayDegrees,
    float SwayHz,
    float LookDegrees,
    float IdleGesture,
    float Pop,
    float HopEvery = 0f,
    float Bob = 0f)
{
    /// <summary>Temperamento de cada personagem; desconhecidos recebem um repouso discreto.</summary>
    public static CartoonStyle For(string characterId) => characterId switch
    {
        "lala" => new(0.012f, 0.42f, 1.4f, 0.23f, 4.5f, 0f, 0.085f),
        "tico" => new(0.010f, 0.38f, 1.1f, 0.19f, 3.5f, 0f, 0.075f),
        "lucas" => new(0.007f, 0.33f, 0.9f, 0.17f, 3.5f, 0.22f, 0.060f),
        "bia" => new(0.007f, 0.35f, 1.0f, 0.18f, 3.5f, 0.22f, 0.060f),
        IslandHostActor.CajuId => new(0.022f, 0.55f, 0.9f, 0.21f, 3.0f, 0.45f, 0.110f, HopEvery: 4.2f),
        IslandHostActor.CapivaraId => new(0.014f, 0.30f, 1.2f, 0.16f, 3.5f, 0.35f, 0.080f),
        IslandHostActor.PipocaId => new(0.012f, 0.40f, 2.2f, 0.28f, 4.0f, 0.50f, 0.100f, Bob: 0.018f),
        IslandHostActor.SaciId => new(0.012f, 0.45f, 2.4f, 0.45f, 4.0f, 0.50f, 0.110f, HopEvery: 3.1f),
        IslandHostActor.BoiBumbaId => new(0.010f, 0.32f, 2.0f, 0.50f, 4.0f, 0.60f, 0.090f, HopEvery: 5.0f),
        _ => new(0.008f, 0.35f, 1.0f, 0.20f, 3.0f, 0.20f, 0.060f),
    };
}

/// <summary>Deformação de um quadro: a figura gira e estica em torno dos pés, e a cabeça e os braços acompanham.</summary>
/// <param name="Stretch">Escala da figura (volume mais ou menos conservado).</param>
/// <param name="LeanRad">Inclinação em torno dos pés (positivo: para o lado que olha).</param>
/// <param name="Lift">Altura do chão, em fração da altura do personagem.</param>
/// <param name="HeadRad">Giro extra da cabeça.</param>
/// <param name="Gesture">Fator (-1..1) sobre o gesto de braços declarado no rig.</param>
public readonly record struct CartoonFrame(Vector2 Stretch, float LeanRad, float Lift, float HeadRad, float Gesture)
{
    public static readonly CartoonFrame Rest = new(Vector2.One, 0f, 0f, 0f, 0f);
}

/// <summary>
/// Camada de desenho animado sobre a pose do rig (só apresentação): respiração com esticar e achatar, balanço, olhar em
/// volta, antecipação e mola na troca de expressão, pulinhos com gravidade e gestos de chegada. Tudo é contínuo, abaixo
/// de 3 Hz, proporcional à intensidade de movimento do perfil (no modo de conforto o rig passa zero) e sem alocação por
/// quadro.
/// </summary>
public sealed class CartoonPerformer
{
    private const float DegToRad = MathF.PI / 180f;
    private const float LookOmega = MathF.Tau * 1.1f;
    private const float LookDamping = 0.55f;
    private const float MaxStepSeconds = 0.05f;
    private const float Anticipation = 0.09f;
    private const float Rise = 0.12f;
    private const float Crouch = 0.12f;
    private const float Airtime = 0.38f;
    private const float Landing = 0.20f;
    private const float HopHeight = 0.075f;
    private const float WaveSeconds = 1.6f;
    private const float VictoryHopFrequency = 6f; // o mesmo do salto de Vitória do rig

    private float _time;
    private LalaExpression _expression = LalaExpression.Neutral;
    private bool _started;
    private float _beatTime = 10f;
    private float _beatGain;
    private float _speech;
    private float _look;
    private float _lookVelocity;
    private float _lookTarget;
    private float _nextLook;
    private float _nextHop;
    private float _hopTime = 10f;
    private uint _random;

    public CartoonPerformer(in CartoonStyle style, uint seed = 0x9E3779B9u)
    {
        Style = style;
        _random = seed == 0u ? 1u : seed;
        _time = Next() * 10f; // personagens lado a lado não se mexem em uníssono
        _nextLook = _time + 1.2f + (Next() * 2f);
        _nextHop = style.HopEvery > 0f ? _time + (style.HopEvery * (0.5f + (Next() * 0.5f))) : float.PositiveInfinity;
    }

    public CartoonStyle Style { get; }

    /// <summary>Semente estável por personagem (FNV-1a), para cada um ter o próprio ritmo.</summary>
    public static uint SeedFor(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        var hash = 2166136261u;
        foreach (var c in id)
            hash = (hash ^ c) * 16777619u;

        return hash;
    }

    /// <summary>Avança o temporizador e devolve a deformação deste quadro.</summary>
    /// <param name="dt">Segundos desde o quadro anterior.</param>
    /// <param name="expression">Expressão em cena: a troca dispara a antecipação.</param>
    /// <param name="speech">Amplitude de fala 0..1.</param>
    /// <param name="intensity">Intensidade de movimento do perfil (0..1).</param>
    /// <param name="hopClock">Relógio do salto de Vitória, para o achatar cair junto do chão.</param>
    public CartoonFrame Advance(float dt, LalaExpression expression, float speech, float intensity, float hopClock)
    {
        var step = float.IsFinite(dt) ? Math.Clamp(dt, 0f, MaxStepSeconds) : 0f;
        var amp = float.IsFinite(intensity) ? Math.Clamp(intensity, 0f, 1f) : 0f;
        var voice = float.IsFinite(speech) ? Math.Clamp(speech, 0f, 1f) : 0f;
        _time += step;

        if (!_started)
        {
            _started = true;
            _expression = expression;
        }
        else if (expression != _expression)
        {
            _expression = expression;
            _beatTime = 0f;
            _beatGain = BeatGain(expression);
        }
        else
        {
            _beatTime = MathF.Min(_beatTime + step, 10f);
        }

        _speech += (voice - _speech) * (1f - MathF.Exp(-step / 0.07f));

        var breath = MathF.Sin(_time * MathF.Tau * Style.BreathHz) * Style.Breath;
        var pop = Beat(_beatTime) * _beatGain * Style.Pop;
        var victory = expression == LalaExpression.Victory ? VictorySquash(hopClock) : 0f;
        var talk = _speech * 0.022f * MathF.Sin(_time * MathF.Tau * 2.3f);
        var stretch = breath + pop + victory + talk;

        var (lift, hopSquash) = Hop(step, expression, amp);
        stretch += hopSquash;
        if (Style.Bob > 0f)
            lift += MathF.Sin(_time * MathF.Tau * 0.34f) * Style.Bob;

        var lean = (MathF.Sin(_time * MathF.Tau * Style.SwayHz)
            + (0.35f * MathF.Sin((_time * MathF.Tau * Style.SwayHz * 0.53f) + 1.7f))) * Style.SwayDegrees * DegToRad;
        if (expression == LalaExpression.ComicStartle)
            lean -= 4f * DegToRad * MathF.Exp(-_beatTime / 0.4f); // recua no susto

        var head = LookAround(step) + (MathF.Sin(_time * MathF.Tau * 1.6f) * _speech * 2.4f * DegToRad);

        return new CartoonFrame(
            new Vector2(1f - (stretch * 0.6f * amp), 1f + (stretch * amp)),
            lean * amp,
            lift * amp,
            head * amp,
            Gesture(expression) * amp);
    }

    // Antecipação (achata), mola para cima e assentamento amortecido
    private static float Beat(float t)
    {
        if (t < Anticipation)
            return -0.7f * Smooth(t / Anticipation);
        if (t < Anticipation + Rise)
            return -0.7f + (1.7f * Smooth((t - Anticipation) / Rise));

        var u = t - Anticipation - Rise;
        return u > 1.2f ? 0f : MathF.Exp(-u / 0.16f) * MathF.Cos(MathF.Tau * 2.6f * u);
    }

    private static float BeatGain(LalaExpression expression) => expression switch
    {
        LalaExpression.Victory => 1f,
        LalaExpression.ComicStartle => 1.15f,
        LalaExpression.Encouraging => 0.75f,
        LalaExpression.GentleDoubt => 0.45f,
        LalaExpression.Speaking => 0.35f,
        _ => 0.30f,
    };

    // No salto de Vitória: achata ao tocar o chão e estica no alto
    private static float VictorySquash(float clock)
    {
        var height = MathF.Abs(MathF.Sin(clock * VictoryHopFrequency));
        return height < 0.35f ? -0.075f * (1f - (height / 0.35f)) : 0.04f * ((height - 0.35f) / 0.65f);
    }

    // Pulinho espontâneo em repouso: agacha, sobe em parábola e amortece a queda
    private (float Lift, float Squash) Hop(float step, LalaExpression expression, float amp)
    {
        if (_time >= _nextHop)
        {
            _nextHop = _time + (Style.HopEvery * (0.7f + (Next() * 0.6f)));
            if (expression == LalaExpression.Neutral && amp > 0.5f)
                _hopTime = 0f;
        }

        if (_hopTime >= Crouch + Airtime + Landing)
            return (0f, 0f);

        _hopTime += step;
        var t = _hopTime;
        if (t < Crouch)
            return (0f, -0.08f * MathF.Sin(t / Crouch * (MathF.PI / 2f)));

        if (t < Crouch + Airtime)
        {
            var u = (t - Crouch) / Airtime;
            var squash = u < 0.25f ? -0.08f + (0.15f * Smooth(u / 0.25f)) : 0.07f * (1f - ((u - 0.25f) / 0.75f));
            return (HopHeight * 4f * u * (1f - u), squash);
        }

        var landing = MathF.Min(1f, (t - Crouch - Airtime) / Landing);
        return (0f, -0.07f * MathF.Sin(MathF.PI * landing));
    }

    // Olhar em volta com mola levemente sobrando (assenta com um balancinho)
    private float LookAround(float step)
    {
        if (_time >= _nextLook)
        {
            _lookTarget = Next() < 0.35f ? 0f : ((Next() * 2f) - 1f) * Style.LookDegrees * DegToRad;
            _nextLook = _time + 1.8f + (Next() * 2.6f);
        }

        var acceleration = (LookOmega * LookOmega * (_lookTarget - _look)) - (2f * LookDamping * LookOmega * _lookVelocity);
        _lookVelocity += acceleration * step;
        _look += _lookVelocity * step;
        return _look;
    }

    // Aceno na chegada e no incentivo; em repouso, um balanço lento dos braços
    private float Gesture(LalaExpression expression)
    {
        var idle = expression == LalaExpression.Neutral
            ? MathF.Sin(_time * MathF.Tau * 0.42f) * Style.IdleGesture
            : 0f;
        if (_beatTime >= WaveSeconds || expression is not (LalaExpression.Encouraging or LalaExpression.Victory))
            return idle;

        var gain = expression == LalaExpression.Encouraging ? 1.3f : 0.8f;
        return idle + (MathF.Sin(MathF.Tau * 2.2f * _beatTime) * (1f - (_beatTime / WaveSeconds)) * gain);
    }

    private static float Smooth(float x)
    {
        var t = Math.Clamp(x, 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    private float Next()
    {
        _random ^= _random << 13;
        _random ^= _random >> 17;
        _random ^= _random << 5;
        return (_random & 0xFFFFFFu) / 16777216f;
    }
}
