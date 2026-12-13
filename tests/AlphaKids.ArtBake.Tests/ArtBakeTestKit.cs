using System.Numerics;
using AlphaKids.ArtBake.Mesh;
using AlphaKids.AtlasPacker;

namespace AlphaKids.ArtBake.Tests;

/// <summary>Pasta temporária única, apagada ao final do teste.</summary>
internal sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ak_artbake_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Uma pasta temporária que não saiu não falha o teste.
        }
        catch (UnauthorizedAccessException)
        {
            // Idem.
        }
    }
}

/// <summary>Auxiliares compartilhados pelos testes do baker.</summary>
internal static class ArtBakeTestKit
{
    /// <summary>Raiz do repositório (a pasta do <c>AlphaKids.sln</c>).</summary>
    public static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(System.IO.Path.Combine(dir.FullName, "AlphaKids.sln")))
            dir = dir.Parent;

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    /// <summary>Caminho do pacote de malhas real do repositório.</summary>
    public static string RealPackPath() =>
        System.IO.Path.Combine(FindRepositoryRoot(), "src", "AlphaKids.Game", "Assets", "Packs", "pindorama_meshes.akpak");

    /// <summary>Executa o CLI e devolve o código de saída e os textos escritos.</summary>
    public static (int Code, string Output, string Error) RunCli(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = ArtBakeCli.Run(args, output, error);
        return (code, output.ToString(), error.ToString());
    }

    /// <summary>
    /// Moeda sintética no mesmo perfil da malha real: prisma de 12 lados com borda alta, parede vertical e piso rebaixado
    /// (cada superfície tem vértices próprios — sombreamento plano). Raio 0,38; meia-espessura 0,15; piso em 0,075; vão de raio 0,23.
    /// </summary>
    public static ToonMeshData SyntheticCoin()
    {
        const int Sides = 12;
        const float Outer = 0.38f;
        const float Recess = 0.23f;
        const float Half = 0.15f;
        const float Floor = 0.075f;
        var builder = new MeshBuilder();

        Vector3 Ring(float radius, int i, float z, float yOffset = 0.375f)
        {
            var a = (MathF.PI * 2f * i / Sides) + (MathF.PI / Sides);
            return new Vector3(radius * MathF.Cos(a), yOffset + (radius * MathF.Sin(a)), z);
        }

        for (var side = 0; side < 2; side++)
        {
            var s = side == 0 ? 1f : -1f;
            var normal = new Vector3(0f, 0f, s);
            var center = new Vector3(0f, 0.375f, s * Floor);
            for (var i = 0; i < Sides; i++)
            {
                var j = (i + 1) % Sides;

                // Piso (leque), borda (anel) e parede interna do vão.
                builder.Triangle(center, Ring(Recess, i, s * Floor), Ring(Recess, j, s * Floor), normal);
                builder.Quad(Ring(Recess, i, s * Half), Ring(Recess, j, s * Half), Ring(Outer, j, s * Half), Ring(Outer, i, s * Half), normal);
                var wallA = Ring(Recess, i, 0f);
                var wallB = Ring(Recess, j, 0f);
                var wallNormal = Vector3.Normalize(new Vector3(-(wallA.X + wallB.X), 0.75f - (wallA.Y + wallB.Y), 0f));
                builder.Quad(Ring(Recess, i, s * Floor), Ring(Recess, j, s * Floor), Ring(Recess, j, s * Half), Ring(Recess, i, s * Half), wallNormal);
            }
        }

        for (var i = 0; i < Sides; i++)
        {
            var j = (i + 1) % Sides;
            var a = Ring(Outer, i, 0f);
            var b = Ring(Outer, j, 0f);
            var outward = Vector3.Normalize(new Vector3(a.X + b.X, a.Y + b.Y - 0.75f, 0f));
            builder.Quad(Ring(Outer, i, Half), Ring(Outer, j, Half), Ring(Outer, j, -Half), Ring(Outer, i, -Half), outward);
        }

        return builder.Build("synthetic_coin");
    }

    /// <summary>Cubo unitário centrado na origem (12 triângulos, sombreamento plano).</summary>
    public static ToonMeshData SyntheticCube()
    {
        var builder = new MeshBuilder();
        var h = 0.5f;
        builder.Quad(new(-h, -h, h), new(h, -h, h), new(h, h, h), new(-h, h, h), Vector3.UnitZ);
        builder.Quad(new(h, -h, -h), new(-h, -h, -h), new(-h, h, -h), new(h, h, -h), -Vector3.UnitZ);
        builder.Quad(new(h, -h, h), new(h, -h, -h), new(h, h, -h), new(h, h, h), Vector3.UnitX);
        builder.Quad(new(-h, -h, -h), new(-h, -h, h), new(-h, h, h), new(-h, h, -h), -Vector3.UnitX);
        builder.Quad(new(-h, h, h), new(h, h, h), new(h, h, -h), new(-h, h, -h), Vector3.UnitY);
        builder.Quad(new(-h, -h, -h), new(h, -h, -h), new(h, -h, h), new(-h, -h, h), -Vector3.UnitY);
        return builder.Build("synthetic_cube");
    }

    /// <summary>Caixa (retângulo) alfa &gt; 0 de uma imagem: <c>false</c> se está toda transparente.</summary>
    public static bool TryAlphaBounds(PngImage image, out int minX, out int minY, out int maxX, out int maxY, byte minAlpha = 1)
    {
        minX = int.MaxValue;
        minY = int.MaxValue;
        maxX = -1;
        maxY = -1;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                if (image.GetPixel(x, y).A < minAlpha)
                    continue;

                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }
        }

        return maxX >= 0;
    }

    /// <summary>Quantidade de pixels com alfa ≥ <paramref name="minAlpha"/>.</summary>
    public static int CountOpaque(PngImage image, byte minAlpha = 128)
    {
        var count = 0;
        for (var i = 3; i < image.Pixels.Length; i += PngImage.BytesPerPixel)
        {
            if (image.Pixels[i] >= minAlpha)
                count++;
        }

        return count;
    }

    /// <summary>Verdadeiro se a cor RGB do pixel está a até <paramref name="tolerance"/> por canal de <paramref name="expected"/>.</summary>
    public static bool IsColor(Rgba8 pixel, Rgba8 expected, int tolerance) =>
        Math.Abs(pixel.R - expected.R) <= tolerance
        && Math.Abs(pixel.G - expected.G) <= tolerance
        && Math.Abs(pixel.B - expected.B) <= tolerance;

    /// <summary>Todos os arquivos de uma pasta (caminho relativo → bytes), em ordem estável.</summary>
    public static SortedDictionary<string, byte[]> ReadTree(string root)
    {
        var tree = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            tree[System.IO.Path.GetRelativePath(root, file).Replace('\\', '/')] = File.ReadAllBytes(file);

        return tree;
    }

    /// <summary>Compara duas árvores de arquivos byte a byte (os mesmos nomes e os mesmos conteúdos).</summary>
    public static void AssertTreesEqual(SortedDictionary<string, byte[]> expected, SortedDictionary<string, byte[]> actual)
    {
        Assert.Equal(expected.Keys, actual.Keys);
        foreach (var (name, bytes) in expected)
            Assert.True(bytes.AsSpan().SequenceEqual(actual[name]), $"O arquivo '{name}' difere entre as duas execuções.");
    }

    /// <summary>Monta malhas de teste com normais planas.</summary>
    internal sealed class MeshBuilder
    {
        private readonly List<Vector3> _positions = [];
        private readonly List<Vector3> _normals = [];
        private readonly List<int> _indices = [];

        /// <summary>Triângulo orientado (anti-horário visto de fora, isto é, de onde aponta <paramref name="normal"/>).</summary>
        public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f)
                (b, c) = (c, b);

            var start = _positions.Count;
            _positions.AddRange([a, b, c]);
            _normals.AddRange([normal, normal, normal]);
            _indices.AddRange([start, start + 1, start + 2]);
        }

        /// <summary>Quadrilátero (dois triângulos) com os vértices em ordem em volta do contorno.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            Triangle(a, b, c, normal);
            Triangle(a, c, d, normal);
        }

        public ToonMeshData Build(string id) => new(id, [.. _positions], [.. _normals], [.. _indices]);
    }
}
