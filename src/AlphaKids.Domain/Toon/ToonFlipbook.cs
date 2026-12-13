namespace AlphaKids.Domain.Toon;

/// <summary>
/// Lógica pura do flipbook (ADR-0024): converte tempo em índice de desenho respeitando a cadência autorada do clipe e o limite do
/// tier. Sem estado, sem alocação, sem <see cref="Random"/> e sem cultura — o mesmo tempo produz o mesmo desenho em qualquer
/// máquina (golden replay, ADR-0009). Usa <see cref="CartoonMotion.DrawingStep"/>, que já tolera limites exatos (t = k/fps).
/// </summary>
/// <remarks>
/// <para>Convenção de clipes de 24 qps: os desenhos "em dois" (base) ficam nos índices <b>pares</b> e as intercalações opcionais
/// nos <b>ímpares</b>. Com 12 desenhos/s efetivos só os pares aparecem (docs/toon2d/07 §7: "sem eles, o runtime usa 12/s").</para>
/// <para>O índice amostra a linha do tempo autorada: <c>quadro = passo × fpsAutorado / fpsEfetivo</c>. A duração de uma passada
/// é sempre a autorada (<see cref="Duration"/>), em qualquer tier; trocar o fps efetivo no meio da reprodução, mantendo o tempo,
/// move o desenho no máximo para um vizinho — nunca volta ao quadro 0.</para>
/// <para>Tempo NaN, infinito ou negativo vale 0. Tempos tão grandes que os passos estourariam saturam em
/// <see cref="int.MaxValue"/> passos (mais de 2 anos a 24 qps) em vez de produzir índice inválido.</para>
/// </remarks>
public static class ToonFlipbook
{
    // Passo máximo: garante passo × fps (ambos ≤ 2^31) < 2^62, sem estouro de 64 bits.
    private const long MaxStep = int.MaxValue;

    /// <summary>
    /// Cadência efetiva: 0 permanece 0 (conjunto indexado); caso contrário <c>min(clipFps, limite do perfil)</c>, onde o limite é
    /// <see cref="ToonRenderProfile.CharacterFps"/> para <see cref="ToonClipCadence.Character"/> e
    /// <see cref="ToonRenderProfile.EffectsFps"/> para os demais. Um limite de perfil ≤ 0 (inválido) é ignorado.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="profile"/> é nulo.</exception>
    public static int EffectiveFps(int clipFps, ToonClipCadence cadence, ToonRenderProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (clipFps <= 0)
            return 0;

        var limit = cadence == ToonClipCadence.Character ? profile.CharacterFps : profile.EffectsFps;
        return limit > 0 ? Math.Min(clipFps, limit) : clipFps;
    }

    /// <summary>
    /// Índice (0…<paramref name="frameCount"/>-1) do desenho no instante <paramref name="time"/>.
    /// <c>passo = DrawingStep(time, effectiveFps)</c>; <c>bruto = passo × clipFps / effectiveFps</c> (inteiro, piso);
    /// <see cref="ToonLoopMode.Once"/> → <c>min(bruto, n-1)</c>; <see cref="ToonLoopMode.Loop"/> → <c>bruto % n</c>;
    /// <see cref="ToonLoopMode.PingPong"/> → período <c>2n-2</c>, <c>p = bruto % período</c>, <c>p &lt; n ? p : período - p</c>.
    /// Devolve 0 para conjunto indexado (<paramref name="clipFps"/> ou <paramref name="effectiveFps"/> = 0), para
    /// <paramref name="frameCount"/> ≤ 1 e para tempo NaN/negativo. Um <paramref name="loop"/> indefinido conta como Loop.
    /// </summary>
    public static int FrameAt(float time, int clipFps, int effectiveFps, int frameCount, ToonLoopMode loop)
    {
        if (frameCount <= 1 || clipFps <= 0 || effectiveFps <= 0)
            return 0;

        var step = CartoonMotion.DrawingStep(time, effectiveFps);
        if ((ulong)step > MaxStep) // também cobre passo negativo (conversão não saturante em plataformas antigas)
            step = MaxStep;

        var raw = step * clipFps / effectiveFps;
        switch (loop)
        {
            case ToonLoopMode.Once:
                return (int)Math.Min(raw, frameCount - 1L);

            case ToonLoopMode.PingPong:
            {
                var period = (2L * frameCount) - 2L;
                var p = raw % period;
                return (int)(p < frameCount ? p : period - p);
            }

            default:
                return (int)(raw % frameCount);
        }
    }

    /// <summary>
    /// Duração, em segundos, de uma passada do clipe na cadência <b>autorada</b>: <c>n / clipFps</c>; em
    /// <see cref="ToonLoopMode.PingPong"/> o período completo de ida e volta <c>(2n-2) / clipFps</c> (com 1 desenho vale
    /// <c>1 / clipFps</c>). Vale 0 para conjunto indexado (<paramref name="clipFps"/> ≤ 0) ou sem desenhos.
    /// </summary>
    public static float Duration(int clipFps, int frameCount, ToonLoopMode loop)
    {
        if (clipFps <= 0 || frameCount <= 0)
            return 0f;

        var drawings = loop == ToonLoopMode.PingPong && frameCount > 1 ? (2L * frameCount) - 2L : frameCount;
        return drawings / (float)clipFps;
    }

    /// <summary>
    /// Verdadeiro só para <see cref="ToonLoopMode.Once"/> depois que o <b>último desenho terminou de ser exibido</b>
    /// (<c>DrawingStep(time, clipFps) ≥ frameCount</c>, a mesma tolerância de limite de <see cref="FrameAt"/>). Independe do
    /// tier: o fim é medido na cadência autorada. Conjuntos indexados e os demais modos nunca terminam.
    /// </summary>
    public static bool IsFinished(float time, int clipFps, int frameCount, ToonLoopMode loop)
    {
        if (loop != ToonLoopMode.Once || clipFps <= 0 || frameCount <= 0)
            return false;

        return CartoonMotion.DrawingStep(time, clipFps) >= frameCount;
    }
}
