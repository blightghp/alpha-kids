using System.Numerics;

namespace AlphaKids.ArtBake.Raster;

/// <summary>Quais triângulos o rasterizador descarta.</summary>
internal enum CullMode
{
    /// <summary>Desenha as duas faces.</summary>
    None = 0,

    /// <summary>Descarta triângulos de costas (convenção: face da frente = anti-horária <b>na tela</b>, com Y para baixo).</summary>
    Back = 1,
}

/// <summary>Vértice já projetado: posição em pixels (<see cref="X"/>, <see cref="Y"/> com Y para baixo), profundidade (maior = mais perto) e um atributo vetorial interpolado (normal).</summary>
internal readonly record struct ScreenVertex(float X, float Y, float Z, Vector3 Attribute);

/// <summary>
/// Alvo do rasterizador: buffer de profundidade, um atributo <see cref="Vector3"/> por pixel (as normais do G-buffer) e o
/// identificador do triângulo que venceu o teste de profundidade. Profundidade <see cref="float.NegativeInfinity"/> = pixel vazio.
/// </summary>
internal sealed class RasterTarget
{
    /// <summary>Cria um alvo vazio de <paramref name="width"/>×<paramref name="height"/> pixels.</summary>
    public RasterTarget(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        Width = width;
        Height = height;
        Depth = new float[checked(width * height)];
        Attribute = new Vector3[Depth.Length];
        Face = new int[Depth.Length];
        Clear();
    }

    /// <summary>Largura em pixels.</summary>
    public int Width { get; }

    /// <summary>Altura em pixels.</summary>
    public int Height { get; }

    /// <summary>Profundidade por pixel, linha a linha.</summary>
    public float[] Depth { get; }

    /// <summary>Atributo interpolado por pixel, linha a linha.</summary>
    public Vector3[] Attribute { get; }

    /// <summary>Identificador do triângulo visível em cada pixel (<c>-1</c> = vazio, ou triângulo sem identificador).</summary>
    public int[] Face { get; }

    /// <summary>Verdadeiro se o pixel foi coberto por algum triângulo.</summary>
    public bool IsCovered(int x, int y) => Depth[(y * Width) + x] > float.NegativeInfinity;

    /// <summary>Quantidade de pixels cobertos.</summary>
    public int CoveredCount()
    {
        var count = 0;
        foreach (var depth in Depth)
        {
            if (depth > float.NegativeInfinity)
                count++;
        }

        return count;
    }

    /// <summary>Esvazia o alvo.</summary>
    public void Clear()
    {
        Array.Fill(Depth, float.NegativeInfinity);
        Array.Clear(Attribute);
        Array.Fill(Face, -1);
    }
}

/// <summary>
/// Rasterizador de triângulos em software (CPU, sem GPU): amostra no centro do pixel, regra "topo-esquerda" nas arestas
/// compartilhadas (cada pixel pertence a exatamente um dos triângulos vizinhos), teste de profundidade (z maior vence; empate
/// mantém o primeiro) e interpolação afim do atributo — exata na projeção ortográfica. A aritmética é <see cref="double"/>
/// pura (+, −, ×, ÷), portanto determinística.
/// </summary>
internal static class SoftRasterizer
{
    /// <summary>
    /// Rasteriza um triângulo no <paramref name="target"/>. Devolve quantos pixels foram escritos (passaram no teste de profundidade).
    /// Triângulos degenerados (área zero) ou de costas com <see cref="CullMode.Back"/> não escrevem nada. <paramref name="faceId"/> é
    /// gravado em <see cref="RasterTarget.Face"/> nos pixels escritos.
    /// </summary>
    public static int DrawTriangle(RasterTarget target, in ScreenVertex a, in ScreenVertex b, in ScreenVertex c, CullMode cull, int faceId = -1)
    {
        ArgumentNullException.ThrowIfNull(target);

        var area = Edge(a.X, a.Y, b.X, b.Y, c.X, c.Y);
        if (!double.IsFinite(area) || area == 0.0)
            return 0;

        if (area > 0.0)
        {
            // Horário na tela (Y para baixo) = de costas.
            if (cull == CullMode.Back)
                return 0;

            return Fill(target, a, c, b, faceId);
        }

        return Fill(target, a, b, c, faceId);
    }

    private static int Fill(RasterTarget target, in ScreenVertex a, in ScreenVertex b, in ScreenVertex c, int faceId)
    {
        // Aqui o triângulo é sempre anti-horário na tela (área < 0): pontos internos têm as três funções de aresta negativas.
        var area = Edge(a.X, a.Y, b.X, b.Y, c.X, c.Y);

        var minX = Math.Max(0, (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X)) - 0.5));
        var maxX = Math.Min(target.Width - 1, (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X)) - 0.5));
        var minY = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y)) - 0.5));
        var maxY = Math.Min(target.Height - 1, (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y)) - 0.5));
        if (minX > maxX || minY > maxY)
            return 0;

        var topLeftBc = IsTopLeft(b.X, b.Y, c.X, c.Y);
        var topLeftCa = IsTopLeft(c.X, c.Y, a.X, a.Y);
        var topLeftAb = IsTopLeft(a.X, a.Y, b.X, b.Y);

        var written = 0;
        for (var y = minY; y <= maxY; y++)
        {
            var py = y + 0.5;
            for (var x = minX; x <= maxX; x++)
            {
                var px = x + 0.5;
                var w0 = Edge(b.X, b.Y, c.X, c.Y, px, py);
                var w1 = Edge(c.X, c.Y, a.X, a.Y, px, py);
                var w2 = Edge(a.X, a.Y, b.X, b.Y, px, py);
                if (!Inside(w0, topLeftBc) || !Inside(w1, topLeftCa) || !Inside(w2, topLeftAb))
                    continue;

                var l0 = (float)(w0 / area);
                var l1 = (float)(w1 / area);
                var l2 = (float)(w2 / area);
                var z = (l0 * a.Z) + (l1 * b.Z) + (l2 * c.Z);
                var index = (y * target.Width) + x;
                if (!(z > target.Depth[index]))
                    continue;

                target.Depth[index] = z;
                target.Attribute[index] = (l0 * a.Attribute) + (l1 * b.Attribute) + (l2 * c.Attribute);
                target.Face[index] = faceId;
                written++;
            }
        }

        return written;
    }

    private static bool Inside(double w, bool topLeft) => w < 0.0 || (w == 0.0 && topLeft);

    /// <summary>
    /// Aresta u→v de um triângulo anti-horário na tela (Y para baixo): "esquerda" desce (dy &gt; 0) e "topo" é horizontal para a esquerda
    /// (dy == 0, dx &lt; 0).
    /// </summary>
    private static bool IsTopLeft(double ux, double uy, double vx, double vy)
    {
        var dx = vx - ux;
        var dy = vy - uy;
        return dy > 0.0 || (dy == 0.0 && dx < 0.0);
    }

    private static double Edge(double ux, double uy, double vx, double vy, double px, double py) =>
        ((vx - ux) * (py - uy)) - ((vy - uy) * (px - ux));
}
