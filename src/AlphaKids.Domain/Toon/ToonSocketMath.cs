using System.Numerics;

namespace AlphaKids.Domain.Toon;

/// <summary>
/// Matemática de sockets (pontos de encaixe de boca, mãos e acessórios) com a mesma convenção do <c>DrawTexturePro</c>:
/// o desenho é escalado e depois girado em torno do pivô; <b>rotação positiva = sentido horário na tela</b> (eixo Y para baixo).
/// <c>mundo = pivôMundo + R(rotação) · (escala ⊙ (socket − pivô))</c>. Sem alocação e sem exceções: qualquer entrada não finita
/// devolve o próprio pivô (ou rotação 0), nunca NaN — um acessório não "voa" para fora da tela por um valor corrompido.
/// </summary>
public static class ToonSocketMath
{
    private const float DegreesToRadians = MathF.PI / 180f;

    /// <summary>
    /// Posição de mundo de um socket: <c>pivotWorld + R(rotationDegrees) · (scale ⊙ (socketLogical − pivotLogical))</c>.
    /// Escala negativa em X ou Y espelha o desenho em torno do pivô (o pivô não se move). Se alguma entrada (exceto
    /// <paramref name="pivotWorld"/>) ou o resultado não for finito, devolve <paramref name="pivotWorld"/>; componentes não
    /// finitos do próprio pivô de mundo valem 0.
    /// </summary>
    /// <param name="pivotWorld">Posição de mundo do pivô do desenho (onde o sprite é desenhado).</param>
    /// <param name="pivotLogical">Pivô do desenho em px lógicos (a partir do canto superior esquerdo).</param>
    /// <param name="socketLogical">Socket em px lógicos (mesma origem do pivô).</param>
    /// <param name="scale">Escala aplicada ao desenho (pode ser anisotrópica para achatar/esticar e negativa para espelhar).</param>
    /// <param name="rotationDegrees">Rotação do desenho em graus, sentido horário na tela.</param>
    public static Vector2 SocketPosition(Vector2 pivotWorld, Vector2 pivotLogical, Vector2 socketLogical, Vector2 scale, float rotationDegrees)
    {
        var anchor = new Vector2(FiniteOrZero(pivotWorld.X), FiniteOrZero(pivotWorld.Y));
        if (!IsFinite(pivotLogical) || !IsFinite(socketLogical) || !IsFinite(scale) || !float.IsFinite(rotationDegrees))
            return anchor;

        var x = (socketLogical.X - pivotLogical.X) * scale.X;
        var y = (socketLogical.Y - pivotLogical.Y) * scale.Y;
        var (sin, cos) = SinCosDegrees(rotationDegrees);
        var result = new Vector2(
            anchor.X + ((x * cos) - (y * sin)),
            anchor.Y + ((x * sin) + (y * cos)));

        return IsFinite(result) ? result : anchor;
    }

    /// <summary>
    /// Rotação de mundo do socket em graus: <c>rotaçãoDoPai + rotaçãoDoSocket ajustada ao espelhamento</c>. Espelhar só em X
    /// leva θ a 180 − θ; só em Y, a −θ; nos dois eixos, a θ + 180 (o ângulo do vetor de direção do socket depois do espelho).
    /// Só o <b>sinal</b> da escala conta (achatar/esticar não altera o ângulo). O resultado não é normalizado
    /// (veja <see cref="NormalizeDegrees"/>); ângulos não finitos valem 0.
    /// </summary>
    /// <param name="socketRotationDegrees">Rotação gravada no socket (graus, horário na tela).</param>
    /// <param name="scale">Escala do desenho (só o sinal de cada componente importa).</param>
    /// <param name="parentRotationDegrees">Rotação do desenho em graus.</param>
    public static float SocketRotation(float socketRotationDegrees, Vector2 scale, float parentRotationDegrees)
    {
        var socket = float.IsFinite(socketRotationDegrees) ? socketRotationDegrees : 0f;
        var parent = float.IsFinite(parentRotationDegrees) ? parentRotationDegrees : 0f;

        var mirrorX = scale.X < 0f;
        var mirrorY = scale.Y < 0f;
        var adjusted = mirrorX
            ? (mirrorY ? socket + 180f : 180f - socket)
            : (mirrorY ? -socket : socket);

        var result = parent + adjusted;
        return float.IsFinite(result) ? result : parent;
    }

    /// <summary>
    /// Seno e cosseno de um ângulo em graus, <b>exatos</b> nos múltiplos de 90° (0, ±1) — assim rotações de 90° não deixam
    /// ruído de 1e-8 nas posições — e <see cref="MathF.SinCos(float)"/> nos demais. Ângulo não finito vale 0°.
    /// </summary>
    public static (float Sin, float Cos) SinCosDegrees(float degrees)
    {
        if (!float.IsFinite(degrees))
            return (0f, 1f);

        var wrapped = degrees % 360f; // exato (fmod)
        if (wrapped < 0f)
            wrapped += 360f;
        if (wrapped >= 360f) // -1e-10 + 360 arredonda para 360
            wrapped = 0f;

        return wrapped switch
        {
            0f => (0f, 1f),
            90f => (1f, 0f),
            180f => (0f, -1f),
            270f => (-1f, 0f),
            _ => MathF.SinCos(wrapped * DegreesToRadians),
        };
    }

    /// <summary>Normaliza um ângulo para o intervalo (-180, 180]; valor não finito vale 0.</summary>
    public static float NormalizeDegrees(float degrees)
    {
        if (!float.IsFinite(degrees))
            return 0f;

        var wrapped = degrees % 360f; // (-360, 360)
        if (wrapped > 180f)
            wrapped -= 360f;
        else if (wrapped <= -180f)
            wrapped += 360f;
        return wrapped;
    }

    private static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);

    private static float FiniteOrZero(float value) => float.IsFinite(value) ? value : 0f;
}
