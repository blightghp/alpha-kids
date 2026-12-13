using System.Numerics;
using AlphaKids.ArtBake.Mesh;
using AlphaKids.ArtBake.Raster;
using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake.Tests;

/// <summary>
/// Testes de fumaça com o pacote de malhas real do repositório (<c>pindorama_meshes.akpak</c>, malha <c>plat_moeda_estrela</c>).
/// Se o pacote não existe nesta árvore (checkout parcial), cada teste termina sem verificar nada — nunca falha por isso.
/// </summary>
public class RealPackSmokeTests
{
    private const string MeshId = "plat_moeda_estrela";

    private static bool PackMissing(out string path)
    {
        path = ArtBakeTestKit.RealPackPath();
        return !File.Exists(path);
    }

    private static (int Code, string Output, string Error) Spin(string pack, TempDir temp, string job, int size, int frames, params string[] extra) =>
        ArtBakeTestKit.RunCli(
        [
            "spin", "--pack", pack, "--mesh", MeshId, "--id", "prop_star_coin", "--frames", frames.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--size", size.ToString(System.Globalization.CultureInfo.InvariantCulture), "--exports", temp.Combine("exp"), "--job", job, .. extra,
        ]);

    [Fact]
    public void RealMesh_HasTheCoinProfileTheBakerReliesOn()
    {
        if (PackMissing(out var pack))
            return;

        var mesh = ToonMeshData.Load(pack, MeshId);

        Assert.Equal(252, mesh.TriangleCount);
        Assert.InRange(mesh.BoundsMax.X - mesh.BoundsMin.X, 0.74f, 0.75f);
        Assert.InRange(mesh.BoundsMax.Y - mesh.BoundsMin.Y, 0.74f, 0.76f);
        Assert.InRange(mesh.BoundsMax.Z - mesh.BoundsMin.Z, 0.29f, 0.31f);
        Assert.All(mesh.Normals, static n => Assert.InRange(n.Length(), 0.98f, 1.02f));
        Assert.True(mesh.TryMeasureFace(out var face));
        Assert.InRange(face.FloorZ, 0.07f, 0.08f);
        Assert.InRange(face.RecessRadius, 0.22f, 0.24f);
        Assert.InRange(face.HalfDepth, 0.14f, 0.16f);
    }

    [Fact]
    public void RealMesh_UnknownMeshId_ListsTheAvailableOnes()
    {
        if (PackMissing(out var pack))
            return;

        var ex = Assert.Throws<InvalidDataException>(() => ToonMeshData.Load(pack, "nao_existe"));

        Assert.Contains(MeshId, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RealMesh_Prepare_FlattensTheCentralBarOntoTheFloor()
    {
        if (PackMissing(out var pack))
            return;

        var raw = ToonMeshData.Load(pack, MeshId);
        Assert.True(raw.TryMeasureFace(out var face));
        var center = (raw.BoundsMin + raw.BoundsMax) * 0.5f;
        var rawBar = raw.Positions.Count(p => Radius(p, center) < 0.1f && MathF.Abs(p.Z - center.Z) > face.FloorZ + 0.02f);
        Assert.True(rawBar > 0, "A malha original tem a barrinha em relevo no miolo.");

        var flat = SpinBaker.Prepare(raw);

        for (var i = 0; i < flat.Positions.Length; i++)
        {
            var p = flat.Positions[i];
            if (Radius(p, center) < 0.1f)
            {
                Assert.InRange(MathF.Abs(p.Z - center.Z), face.FloorZ - 0.001f, face.FloorZ + 0.001f);
                Assert.Equal(MathF.Sign(p.Z - center.Z), flat.Normals[i].Z);
            }
        }

        Assert.Equal(raw.Indices, flat.Indices);
        Assert.Equal(raw.BoundsMin, flat.BoundsMin);
        Assert.Equal(raw.BoundsMax, flat.BoundsMax);
    }

    private static float Radius(Vector3 p, Vector3 center) =>
        MathF.Sqrt(((p.X - center.X) * (p.X - center.X)) + ((p.Y - center.Y) * (p.Y - center.Y)));

    [Fact]
    public void RealMesh_Bake_ProducesTheDocumentedStarCoinAsset()
    {
        if (PackMissing(out var pack))
            return;

        using var temp = new TempDir();
        var job = temp.Combine("art", "jobs", "toon_lab.job.json");

        var (code, _, error) = Spin(pack, temp, job, 64, 8);

        Assert.True(code == 0, error);
        var doc = ToonAtlasDocument.Parse(File.ReadAllText(job));
        Assert.Empty(ToonAtlasDocumentValidator.Validate(doc, ToonAtlasStage.Job));
        Assert.Equal(8, doc.Drawings.Count);
        Assert.True(doc.TryGetClip("prop_star_coin", out var clip));
        Assert.Equal(12, clip.Fps);
        Assert.Equal(ToonLoopMode.Loop, clip.Loop);
        Assert.Equal(ToonClipCadence.Effect, clip.Cadence);
        Assert.Equal(Enumerable.Range(0, 8).Select(static i => $"prop_star_coin_{i:D2}"), clip.Frames);

        foreach (var drawing in doc.Drawings)
        {
            Assert.Equal(64, drawing.Width);
            Assert.Equal(64, drawing.Height);
            Assert.Equal(32f, drawing.PivotX);
            Assert.Equal(32f, drawing.PivotY);
            var glint = Assert.Single(drawing.Sockets);
            Assert.Equal("glint", glint.Name);
            Assert.Equal(0f, glint.Rotation);
            Assert.InRange(glint.X, 8f, 56f);
            Assert.InRange(glint.Y, 8f, 56f);
        }

        // De frente (quadro 0) e de costas (quadro 4) o brilho fica no quadrante superior esquerdo da moeda.
        var front = doc.Drawings[0].Sockets[0];
        var back = doc.Drawings[4].Sockets[0];
        Assert.True(front.X < 32f && front.Y < 32f);
        Assert.True(back.X < 32f && back.Y < 32f);

        foreach (var (scale, pixels) in new[] { (1f, 64), (1.5f, 96), (2f, 128), (3f, 192) })
        {
            for (var frame = 0; frame < 8; frame++)
            {
                var png = PngCodec.Decode(File.ReadAllBytes(ExportFiles.DrawingPath(temp.Combine("exp"), $"prop_star_coin_{frame:D2}", scale)));
                Assert.Equal(pixels, png.Width);
                Assert.Equal(pixels, png.Height);
                Assert.True(ArtBakeTestKit.CountOpaque(png) > pixels * pixels / 4, $"Moeda pequena demais no quadro {frame} a {scale}x.");
            }
        }
    }

    [Fact]
    public void RealMesh_FirstFrameShowsAGoldStarEmblemAndAThickInkLine()
    {
        if (PackMissing(out var pack))
            return;

        using var temp = new TempDir();
        Assert.Equal(0, Spin(pack, temp, temp.Combine("toon_lab.job.json"), 64, 8).Code);

        var png = PngCodec.Decode(File.ReadAllBytes(ExportFiles.DrawingPath(temp.Combine("exp"), "prop_star_coin_00", 1f)));
        int ink = 0, light = 0, @base = 0, shade = 0;
        for (var y = 0; y < png.Height; y++)
        {
            for (var x = 0; x < png.Width; x++)
            {
                var p = png.GetPixel(x, y);
                if (p.A != 255)
                    continue;

                ink += ArtBakeTestKit.IsColor(p, ToonLook.Ink, 2) ? 1 : 0;
                light += ArtBakeTestKit.IsColor(p, ToonLook.GoldLight, 2) ? 1 : 0;
                @base += ArtBakeTestKit.IsColor(p, ToonLook.GoldBase, 2) ? 1 : 0;
                shade += ArtBakeTestKit.IsColor(p, ToonLook.GoldShade, 2) ? 1 : 0;
            }
        }

        // Três tons chapados de ouro mais a tinta: todos presentes e a tinta é uma fatia considerável da moeda.
        Assert.True(light > 200, $"luz {light}");
        Assert.True(@base > 60, $"base {@base}");
        Assert.True(shade > 15, $"sombra {shade}");
        Assert.True(ink > 350, $"tinta {ink}");

        // O contorno externo é espesso: a 1x (64 px) mede ao menos 3 px na linha do meio.
        var row = png.Height / 2;
        var run = 0;
        for (var x = 0; x < png.Width && run == 0; x++)
        {
            if (png.GetPixel(x, row).A == 0)
                continue;

            while (x + run < png.Width && ArtBakeTestKit.IsColor(png.GetPixel(x + run, row), ToonLook.Ink, 6))
                run++;
        }

        Assert.InRange(run, 3, 8);
    }

    [Fact]
    public void RealMesh_TurntableLoops_FrameZeroEqualsAFullTurn()
    {
        if (PackMissing(out var pack))
            return;

        var mesh = SpinBaker.Prepare(ToonMeshData.Load(pack, MeshId));
        var layout = new SpinLayout(mesh, new SpinSettings(64, 8));

        var first = SpinRenderer.RenderFrame(mesh, layout, 0, 1f);
        var turn = SpinRenderer.RenderAngle(mesh, layout, 360f, 1f);
        var last = SpinRenderer.RenderFrame(mesh, layout, 7, 1f);
        var beforeFirst = SpinRenderer.RenderAngle(mesh, layout, -45f, 1f);

        Assert.True(first.Image.PixelsEqual(turn.Image));
        Assert.Equal(first.GlintLogical, turn.GlintLogical);
        Assert.True(last.Image.PixelsEqual(beforeFirst.Image));
        Assert.False(first.Image.PixelsEqual(last.Image));
    }

    [Fact]
    public void RealMesh_TwoRunsAndEitherOrderWithTheGlint_ProduceIdenticalFilesAndJob()
    {
        if (PackMissing(out var pack))
            return;

        string[] glintArgs(TempDir t) =>
            ["glint", "--id", "vfx_star_glint", "--frames", "8", "--size", "24", "--exports", t.Combine("exp"), "--job", t.Combine("toon_lab.job.json")];

        using var spinFirst = new TempDir();
        using var glintFirst = new TempDir();

        Assert.Equal(0, Spin(pack, spinFirst, spinFirst.Combine("toon_lab.job.json"), 32, 8).Code);
        Assert.Equal(0, ArtBakeTestKit.RunCli(glintArgs(spinFirst)).Code);

        Assert.Equal(0, ArtBakeTestKit.RunCli(glintArgs(glintFirst)).Code);
        Assert.Equal(0, Spin(pack, glintFirst, glintFirst.Combine("toon_lab.job.json"), 32, 8).Code);

        ArtBakeTestKit.AssertTreesEqual(ArtBakeTestKit.ReadTree(spinFirst.Path), ArtBakeTestKit.ReadTree(glintFirst.Path));

        var doc = ToonAtlasDocument.Parse(File.ReadAllText(spinFirst.Combine("toon_lab.job.json")));
        Assert.Equal(16, doc.Drawings.Count);
        Assert.Equal(2, doc.Clips.Count);
        Assert.Empty(ToonAtlasDocumentValidator.Validate(doc, ToonAtlasStage.Job));
    }

    [Fact]
    public void RealMesh_BothAssets_PackIntoAValidAtlasWithTheAtlasPacker()
    {
        if (PackMissing(out var pack))
            return;

        using var temp = new TempDir();
        var job = temp.Combine("toon_lab.job.json");
        Assert.Equal(0, Spin(pack, temp, job, 64, 8).Code);
        Assert.Equal(0, ArtBakeTestKit.RunCli("glint", "--id", "vfx_star_glint", "--exports", temp.Combine("exp"), "--job", job).Code);

        using var output = new StringWriter();
        using var error = new StringWriter();
        var packed = AtlasPackerCli.Run(["pack", "--job", job, "--exports", temp.Combine("exp"), "--out", temp.Combine("atlas")], output, error);
        Assert.True(packed == 0, error.ToString());

        var atlas = ToonAtlasDocument.Parse(File.ReadAllText(temp.Combine("atlas", "toon_lab.atlas.json")));
        Assert.Empty(ToonAtlasDocumentValidator.Validate(atlas, ToonAtlasStage.Packed));
        Assert.Equal(16, atlas.Drawings.Count);
        Assert.Equal(4, atlas.Variants.Count);

        using var validateOut = new StringWriter();
        using var validateErr = new StringWriter();
        var validated = AtlasPackerCli.Run(["validate", "--atlas", temp.Combine("atlas", "toon_lab.atlas.json"), "--deep"], validateOut, validateErr);
        Assert.True(validated == 0, validateErr.ToString());
    }
}
