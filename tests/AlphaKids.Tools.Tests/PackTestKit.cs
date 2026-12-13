using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.Tools.Tests;

/// <summary>Pasta temporária única, apagada ao final do teste.</summary>
internal sealed class TempWorkspace : IDisposable
{
    public TempWorkspace()
    {
        Root = Path.Combine(Path.GetTempPath(), "akpack_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public string Exports => Path.Combine(Root, "exports");

    public string Out => Path.Combine(Root, "out");

    public string JobPath => Path.Combine(Root, "job.json");

    public string Combine(params string[] parts) => Path.Combine([Root, .. parts]);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // Limpeza de melhor esforço (antivírus/indexador podem segurar a pasta por instantes).
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>Resultado de uma execução da CLI.</summary>
internal sealed record CliRun(int ExitCode, string Output, string Error);

/// <summary>
/// Arte sintética e utilitários dos testes de <c>pack</c>/<c>validate</c>: desenhos gerados em código (cor sólida variada, borda
/// semitransparente, cantos e "furos" transparentes com RGB não nulo — para provar o <i>alpha bleed</i>), escrita das exportações
/// e do <i>job</i> e verificação pixel a pixel das páginas produzidas.
/// </summary>
internal static class PackTestKit
{
    public const string Context = "toon_test";

    /// <summary>Descrição de um desenho do job de teste (tamanho lógico em 1×).</summary>
    public sealed record Spec(string Id, int Width, int Height);

    public static readonly Spec[] DefaultSpecs =
    [
        new("coin_00", 64, 64),
        new("coin_01", 64, 64),
        new("glint_00", 48, 40),
        new("dot_1x1", 1, 1),
        new("odd_63", 63, 63),
        new("strip_17x5", 17, 5),
    ];

    public static CliRun Run(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exit = AtlasPackerCli.Run(args, output, error);
        return new CliRun(exit, output.ToString(), error.ToString());
    }

    /// <summary>Desenho sintético determinístico no tamanho real (já escalado) pedido.</summary>
    public static PngImage CreateArt(string id, int width, int height)
    {
        var hash = 17;
        foreach (var c in id)
            hash = unchecked((hash * 31) + c);

        var baseR = 40 + (Math.Abs(hash) % 150);
        var baseG = 40 + (Math.Abs(hash / 7) % 150);
        var baseB = 40 + (Math.Abs(hash / 13) % 150);
        var image = PngImage.CreateTransparent(width, height);
        var small = width < 3 || height < 3;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var onEdge = x == 0 || y == 0 || x == width - 1 || y == height - 1;
                var corner = (x == 0 || x == width - 1) && (y == 0 || y == height - 1);
                var hole = !small && x == width / 2 && y == height / 2;
                if ((corner && !small) || hole)
                {
                    // Totalmente transparente, mas com RGB de lixo: o bleed precisa trocá-lo pela cor vizinha.
                    image.SetPixel(x, y, new Rgba8(9, 99, 199, 0));
                    continue;
                }

                var alpha = onEdge && !small ? (byte)128 : (byte)255;
                image.SetPixel(x, y, new Rgba8(
                    (byte)((baseR + (x * 3)) & 255),
                    (byte)((baseG + (y * 5)) & 255),
                    (byte)((baseB + x + y) & 255),
                    alpha));
            }
        }

        return image;
    }

    public static ToonAtlasDocument BuildJob(IReadOnlyList<Spec> specs, string context = Context)
    {
        var drawings = specs.Select(static s => new ToonAtlasDrawing
        {
            Id = s.Id,
            Width = s.Width,
            Height = s.Height,
            PivotX = s.Width / 2f,
            PivotY = s.Height / 2f,
            Sockets = s.Id.StartsWith("coin", StringComparison.Ordinal)
                ? [new ToonAtlasSocket { Name = "glint", X = 20.5f, Y = 14f, Rotation = 15f }]
                : [],
        }).ToList();

        var coins = specs.Where(static s => s.Id.StartsWith("coin", StringComparison.Ordinal)).Select(static s => s.Id).ToList();
        return new ToonAtlasDocument
        {
            Context = context,
            Drawings = drawings,
            Clips = coins.Count == 0
                ? []
                : [new ToonAtlasClip { Id = "coin_spin", Fps = 12, Loop = ToonLoopMode.Loop, Cadence = ToonClipCadence.Effect, Frames = coins }],
        };
    }

    public static void WriteJob(TempWorkspace ws, ToonAtlasDocument job) => File.WriteAllText(ws.JobPath, job.ToJson());

    /// <summary>Escreve as exportações de todos os desenhos nas escalas dadas (tamanho = <c>ScaledSize</c>).</summary>
    public static void WriteExports(TempWorkspace ws, IReadOnlyList<Spec> specs, params float[] scales)
    {
        foreach (var scale in scales)
        {
            var directory = Path.Combine(ws.Exports, ToonAtlasNaming.ScaleText(scale) + "x");
            Directory.CreateDirectory(directory);
            foreach (var spec in specs)
            {
                var image = CreateArt(spec.Id, ToonAtlasScalePolicy.ScaledSize(spec.Width, scale), ToonAtlasScalePolicy.ScaledSize(spec.Height, scale));
                File.WriteAllBytes(Path.Combine(directory, ToonAtlasNaming.ExportFileName(spec.Id, scale)), PngCodec.Encode(image));
            }
        }
    }

    public static string ExportPath(TempWorkspace ws, string id, float scale) =>
        Path.Combine(ws.Exports, ToonAtlasNaming.ScaleText(scale) + "x", ToonAtlasNaming.ExportFileName(id, scale));

    /// <summary>Monta job + exportações e executa <c>pack</c> (todas as escalas detectadas, salvo <paramref name="extraArgs"/>).</summary>
    public static CliRun Pack(TempWorkspace ws, IReadOnlyList<Spec> specs, float[] scales, params string[] extraArgs)
    {
        WriteJob(ws, BuildJob(specs));
        WriteExports(ws, specs, scales);
        return RunPack(ws, extraArgs);
    }

    public static CliRun RunPack(TempWorkspace ws, params string[] extraArgs) =>
        Run(["pack", "--job", ws.JobPath, "--exports", ws.Exports, "--out", ws.Out, .. extraArgs]);

    public static string AtlasPath(TempWorkspace ws) => Path.Combine(ws.Out, Context + ".atlas.json");

    public static ToonAtlasDocument ReadAtlas(TempWorkspace ws) => ToonAtlasDocument.Parse(File.ReadAllText(AtlasPath(ws)));

    public static PngImage ReadPage(TempWorkspace ws, string file) => PngCodec.Decode(File.ReadAllBytes(Path.Combine(ws.Out, file)));

    /// <summary>
    /// Confere, pixel a pixel, o atlas produzido contra as artes de origem: região = original com <i>bleed</i>; anel de extrusão =
    /// pixel de borda; todo pixel fora das pegadas (extrusão incluída) é (0, 0, 0, 0); vão entre pegadas ≥ margem.
    /// </summary>
    public static void VerifyAtlasPixels(TempWorkspace ws, IReadOnlyList<Spec> specs, ToonAtlasDocument atlas)
    {
        Assert.Empty(ToonAtlasDocumentValidator.Validate(atlas, ToonAtlasStage.Packed));
        foreach (var variant in atlas.Variants)
        {
            var scale = variant.Scale;
            var margin = AtlasJobPacker.MarginFor(scale);
            var pages = variant.Pages.Select(p => ReadPage(ws, p.File)).ToList();
            var covered = pages.Select(static p => new bool[p.Width * p.Height]).ToList();
            var footprints = new List<(int Page, int X0, int Y0, int X1, int Y1, string Id)>();

            foreach (var spec in specs)
            {
                Assert.True(atlas.TryGetDrawing(spec.Id, out var drawing));
                Assert.True(drawing.TryGetRect(scale, out var rect));
                var page = pages[rect.Page];
                var expected = ImageOps.BleedTransparent(
                    CreateArt(spec.Id, ToonAtlasScalePolicy.ScaledSize(spec.Width, scale), ToonAtlasScalePolicy.ScaledSize(spec.Height, scale)),
                    AtlasJobPacker.BleedRadius);

                Assert.Equal(expected.Width, rect.Width);
                Assert.Equal(expected.Height, rect.Height);
                for (var y = -1; y <= rect.Height; y++)
                {
                    for (var x = -1; x <= rect.Width; x++)
                    {
                        var actual = page.GetPixel(rect.X + x, rect.Y + y);
                        var source = expected.GetPixel(Math.Clamp(x, 0, rect.Width - 1), Math.Clamp(y, 0, rect.Height - 1));
                        Assert.True(actual == source, $"{spec.Id} {scale}x ({x}, {y}): esperado {source}, obtido {actual}.");
                        covered[rect.Page][((rect.Y + y) * page.Width) + rect.X + x] = true;
                    }
                }

                footprints.Add((rect.Page, rect.X - 1, rect.Y - 1, rect.X + rect.Width, rect.Y + rect.Height, spec.Id));
            }

            for (var p = 0; p < pages.Count; p++)
            {
                for (var i = 0; i < covered[p].Length; i++)
                {
                    if (covered[p][i])
                        continue;

                    var o = i * PngImage.BytesPerPixel;
                    Assert.True(
                        pages[p].Pixels[o] == 0 && pages[p].Pixels[o + 1] == 0 && pages[p].Pixels[o + 2] == 0 && pages[p].Pixels[o + 3] == 0,
                        $"página {p} ({scale}x): pixel de fundo ({i % pages[p].Width}, {i / pages[p].Width}) não é transparente.");
                }
            }

            for (var a = 0; a < footprints.Count; a++)
            {
                var fa = footprints[a];
                Assert.True(fa.X0 >= margin && fa.Y0 >= margin, $"{fa.Id}: pegada a menos de {margin} px da borda da página.");
                Assert.True(fa.X1 + 1 + margin <= pages[fa.Page].Width && fa.Y1 + 1 + margin <= pages[fa.Page].Height, $"{fa.Id}: pegada a menos de {margin} px da borda oposta.");
                for (var b = a + 1; b < footprints.Count; b++)
                {
                    var fb = footprints[b];
                    if (fa.Page != fb.Page)
                        continue;

                    var gapX = Math.Max(fb.X0 - (fa.X1 + 1), fa.X0 - (fb.X1 + 1));
                    var gapY = Math.Max(fb.Y0 - (fa.Y1 + 1), fa.Y0 - (fb.Y1 + 1));
                    Assert.True(Math.Max(gapX, gapY) >= margin, $"{fa.Id} e {fb.Id}: vão {Math.Max(gapX, gapY)} < margem {margin} ({scale}x).");
                }
            }
        }
    }

    /// <summary>Copia todos os arquivos de uma pasta (não recursivo) para outra.</summary>
    public static void CopyFiles(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from))
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
    }

    /// <summary>Lê todos os arquivos de uma pasta como mapa nome → bytes (ordenado), para comparar saídas.</summary>
    public static SortedDictionary<string, byte[]> Snapshot(string directory)
    {
        var map = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(directory))
            map[Path.GetFileName(file)] = File.ReadAllBytes(file);

        return map;
    }

    public static void AssertSameSnapshot(SortedDictionary<string, byte[]> expected, SortedDictionary<string, byte[]> actual)
    {
        Assert.Equal(expected.Keys, actual.Keys);
        foreach (var (name, bytes) in expected)
            Assert.True(bytes.AsSpan().SequenceEqual(actual[name]), $"O arquivo '{name}' difere entre as execuções.");
    }
}
