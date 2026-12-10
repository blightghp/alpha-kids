using System.Numerics;

namespace AlphaKids.Domain.Toon;

/// <summary>
/// Matemática pura e determinística dos princípios de animação cartum usados pela repaginação Toon 2D
/// (squash &amp; stretch com área constante, antecipação/exagero, desenho "em dois", linha fervendo, íris, smear).
/// Sem estado, sem alocação e sem <see cref="Random"/>: o mesmo tempo produz o mesmo quadro em qualquer máquina
/// (requisito do golden replay — ADR-0009).
/// </summary>
public static class CartoonMotion
{
    /// <summary>Esticamento máximo permitido (silhueta continua legível — Bíblia de Arte §6).</summary>
    public const float MaxStretch = 0.8f;

    /// <summary>Achatamento máximo permitido.</summary>
    public const float MaxSquash = -0.6f;

    /// <summary>Cadência de desenho "em dois" (12 desenhos/s sobre a base de 24 qps do cinema de animação).</summary>
    public const int OnTwos = 12;

    /// <summary>Cadência de desenho "em um" (24 desenhos/s) para ações rápidas e smears.</summary>
    public const int OnOnes = 24;

    // Tolerância para que limites exatos (ex.: t = 1/12) não caiam no desenho anterior por arredondamento de float.
    private const float StepEpsilon = 1e-4f;

    /// <summary>
    /// Escala (X, Y) de squash &amp; stretch preservando a área: <c>sy = 1 + s</c>, <c>sx = 1 / sy</c>.
    /// Valores positivos esticam na vertical; negativos achatam. Limitado a [<see cref="MaxSquash"/>, <see cref="MaxStretch"/>].
    /// </summary>
    public static Vector2 SquashStretch(float stretch)
    {
        var s = float.IsFinite(stretch) ? Math.Clamp(stretch, MaxSquash, MaxStretch) : 0f;
        var sy = 1f + s;
        return new Vector2(1f / sy, sy);
    }

    /// <summary>Número do passo de desenho no instante <paramref name="time"/> para a cadência dada.</summary>
    public static long DrawingStep(float time, int drawingsPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(drawingsPerSecond);
        if (!float.IsFinite(time) || time <= 0f)
            return 0;
        return (long)MathF.Floor((time * drawingsPerSecond) + StepEpsilon);
    }

    /// <summary>Quantiza o tempo para a cadência de desenho (o "segurar" característico da animação tradicional).</summary>
    public static float QuantizeTime(float time, int drawingsPerSecond) =>
        DrawingStep(time, drawingsPerSecond) / (float)drawingsPerSecond;

    /// <summary>Índice do desenho de um flipbook com <paramref name="frameCount"/> desenhos.</summary>
    public static int FrameIndex(float time, int drawingsPerSecond, int frameCount, bool loop = true)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        var step = DrawingStep(time, drawingsPerSecond);
        return loop ? (int)(step % frameCount) : (int)Math.Min(step, frameCount - 1);
    }

    /// <summary>
    /// Curva de antecipação → ação → exagero → acomodação, normalizada: <c>f(0) = 0</c>, <c>f(1) = 1</c>,
    /// mínimo <c>-anticipation</c> em t = 0,2 e máximo <c>1 + overshoot</c> em t = 0,7.
    /// </summary>
    public static float AnticipateOvershoot(float t, float anticipation = 0.12f, float overshoot = 0.10f)
    {
        t = float.IsFinite(t) ? Math.Clamp(t, 0f, 1f) : 1f;
        anticipation = Math.Clamp(anticipation, 0f, 0.5f);
        overshoot = Math.Clamp(overshoot, 0f, 0.5f);
        const float windUpEnd = 0.2f;
        const float peakAt = 0.7f;

        if (t <= windUpEnd)
            return Lerp(0f, -anticipation, SmoothStep(t / windUpEnd));
        if (t <= peakAt)
            return Lerp(-anticipation, 1f + overshoot, SmoothStep((t - windUpEnd) / (peakAt - windUpEnd)));
        return Lerp(1f + overshoot, 1f, SmoothStep((t - peakAt) / (1f - peakAt)));
    }

    /// <summary>
    /// Mola amortecida para o "boing" de botões e pousos: 1 no impacto, oscila e acomoda em 0.
    /// Use como <c>escala = 1 + amplitude * ElasticSettle(t)</c>.
    /// </summary>
    public static float ElasticSettle(float timeSinceImpact, float frequencyHz = 3.2f, float damping = 7f)
    {
        if (!float.IsFinite(timeSinceImpact) || timeSinceImpact <= 0f)
            return 1f;
        if (timeSinceImpact >= 3f)
            return 0f;
        return MathF.Exp(-damping * timeSinceImpact) * MathF.Cos(2f * MathF.PI * frequencyHz * timeSinceImpact);
    }

    /// <summary>Arco de salto normalizado (parábola): 0 no chão em t = 0 e t = 1, altura 1 em t = 0,5.</summary>
    public static float HopArc(float t)
    {
        t = float.IsFinite(t) ? Math.Clamp(t, 0f, 1f) : 0f;
        return 4f * t * (1f - t);
    }

    /// <summary>
    /// Deslocamento determinístico da "linha fervendo" (boil) de um ponto de contorno: muda apenas a cada passo de desenho,
    /// nunca a cada quadro, para imitar a variação natural do traço à mão sem tremer em 60 qps.
    /// </summary>
    public static Vector2 BoilOffset(int seed, long drawingStep, int pointIndex, float amplitude)
    {
        if (!float.IsFinite(amplitude) || amplitude <= 0f)
            return Vector2.Zero;

        var h = Hash(unchecked((uint)seed), unchecked((uint)drawingStep), unchecked((uint)pointIndex));
        var x = ((h & 0xFFFFu) / 65535f * 2f) - 1f;
        var y = (((h >> 16) & 0xFFFFu) / 65535f * 2f) - 1f;
        return new Vector2(x, y) * amplitude;
    }

    /// <summary>Raio da transição de íris para um fechamento em [0 = aberta, 1 = fechada], com aceleração cartum (in-out cúbica).</summary>
    public static float IrisRadius(float closedness, float openRadius)
    {
        var c = float.IsFinite(closedness) ? Math.Clamp(closedness, 0f, 1f) : 1f;
        var eased = c < 0.5f ? 4f * c * c * c : 1f - (MathF.Pow((-2f * c) + 2f, 3f) / 2f);
        return Math.Max(0f, openRadius) * (1f - eased);
    }

    /// <summary>Raio que descobre a tela inteira a partir do centro da íris (distância ao canto mais distante, com folga).</summary>
    public static float IrisOpenRadius(float width, float height, float centerX, float centerY)
    {
        var dx = Math.Max(Math.Abs(centerX), Math.Abs(width - centerX));
        var dy = Math.Max(Math.Abs(centerY), Math.Abs(height - centerY));
        return MathF.Sqrt((dx * dx) + (dy * dy)) + 2f;
    }

    /// <summary>Esticamento de "smear" proporcional à velocidade, acima de um limiar (quadros de borrão cartum).</summary>
    public static float SmearStretch(float speedPxPerSecond, float thresholdPxPerSecond = 900f, float maxStretch = 0.6f)
    {
        if (!float.IsFinite(speedPxPerSecond) || thresholdPxPerSecond <= 0f || speedPxPerSecond <= thresholdPxPerSecond)
            return 0f;
        var over = (speedPxPerSecond - thresholdPxPerSecond) / thresholdPxPerSecond;
        return Math.Min(Math.Clamp(maxStretch, 0f, MaxStretch), over * 0.5f);
    }

    private static float Lerp(float a, float b, float t) => a + ((b - a) * t);

    private static float SmoothStep(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - (2f * x));
    }

    private static uint Hash(uint a, uint b, uint c)
    {
        unchecked
        {
            var h = (a * 0x9E3779B1u) ^ (b * 0x85EBCA77u) ^ (c * 0xC2B2AE3Du);
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return h;
        }
    }
}
