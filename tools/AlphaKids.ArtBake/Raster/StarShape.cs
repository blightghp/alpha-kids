namespace AlphaKids.ArtBake.Raster;

/// <summary>
/// Estrela de cinco pontas com uma ponta para cima (+Y), em coordenadas de plano (X direita, Y cima), com distância assinada
/// exata ao polígono. A estrela "gorducha" da Bíblia de Arte vem de usar a distância ao polígono e aceitar tudo até
/// <see cref="Roundness"/> dela: as pontas e os cantos convexos ficam arredondados. Só +, −, ×, ÷ e raiz: determinística.
/// </summary>
internal sealed class StarShape
{
    private const int Points = 5;

    private readonly float[] _x = new float[Points * 2];
    private readonly float[] _y = new float[Points * 2];

    /// <summary>
    /// Cria a estrela cujo alcance total (ponta mais distante, já arredondada) é <paramref name="outerReach"/>; o polígono-base tem
    /// as pontas em <c>outerReach − roundness</c> e os vales em <c>innerRatio · outerReach</c>.
    /// </summary>
    public StarShape(float outerReach, float innerRatio, float roundness)
    {
        if (!(outerReach > 0f) || !(innerRatio > 0f && innerRatio < 1f) || !(roundness >= 0f && roundness < outerReach))
            throw new ArgumentOutOfRangeException(nameof(outerReach), "Estrela inválida: alcance > 0, 0 < razão < 1 e 0 ≤ arredondamento < alcance.");

        OuterReach = outerReach;
        Roundness = roundness;
        var outer = outerReach - roundness;
        var inner = innerRatio * outerReach;
        for (var i = 0; i < Points * 2; i++)
        {
            var radius = i % 2 == 0 ? outer : inner;
            var angle = (MathF.PI * 0.5f) + (i * MathF.PI / Points);
            _x[i] = radius * MathF.Cos(angle);
            _y[i] = radius * MathF.Sin(angle);
        }
    }

    /// <summary>Alcance da ponta mais distante (com o arredondamento).</summary>
    public float OuterReach { get; }

    /// <summary>Quanto a forma se afasta do polígono-base (raio dos cantos arredondados).</summary>
    public float Roundness { get; }

    /// <summary>Distância assinada ao polígono-base: negativa dentro, positiva fora.</summary>
    public float SignedDistance(float x, float y)
    {
        var best = float.PositiveInfinity;
        var inside = false;
        var n = Points * 2;
        for (var i = 0; i < n; i++)
        {
            var j = (i + 1) % n;
            var ax = _x[i];
            var ay = _y[i];
            var bx = _x[j];
            var by = _y[j];

            // Distância ao segmento a-b.
            var abx = bx - ax;
            var aby = by - ay;
            var t = (((x - ax) * abx) + ((y - ay) * aby)) / ((abx * abx) + (aby * aby));
            t = Math.Clamp(t, 0f, 1f);
            var dx = x - (ax + (t * abx));
            var dy = y - (ay + (t * aby));
            best = MathF.Min(best, (dx * dx) + (dy * dy));

            // Paridade de cruzamentos de um raio para +X.
            if ((ay > y) != (by > y) && x < ax + (((y - ay) / (by - ay)) * abx))
                inside = !inside;
        }

        var distance = MathF.Sqrt(best);
        return inside ? -distance : distance;
    }

    /// <summary>Verdadeiro se o ponto está dentro da forma arredondada (distância ao polígono ≤ arredondamento).</summary>
    public bool Contains(float x, float y) => SignedDistance(x, y) <= Roundness;

    /// <summary>Distância (≥ 0) do ponto à borda da forma arredondada: 0 dentro e a folga fora; usada para o anel de tinta.</summary>
    public float DistanceOutside(float x, float y) => MathF.Max(0f, SignedDistance(x, y) - Roundness);
}
