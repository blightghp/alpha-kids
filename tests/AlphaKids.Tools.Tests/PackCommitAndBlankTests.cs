using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;
using static AlphaKids.Tools.Tests.PackTestKit;

namespace AlphaKids.Tools.Tests;

/// <summary>
/// Exportações em branco (<c>pack</c> e <c>validate --deep</c> precisam concordar) e a troca final transacional: um destino que não
/// pode ser substituído, ou uma troca que falha no meio, nunca deixa <c>--out</c> com páginas novas e <c>.atlas.json</c> antigo.
/// </summary>
public sealed class PackCommitAndBlankTests
{
    private static readonly Spec[] Specs =
    [
        new("coin_00", 24, 24),
        new("coin_01", 24, 24),
        new("glint_00", 16, 12),
    ];

    private static void WriteBlankExport(TempWorkspace ws, Spec spec, float scale)
    {
        var width = ToonAtlasScalePolicy.ScaledSize(spec.Width, scale);
        var height = ToonAtlasScalePolicy.ScaledSize(spec.Height, scale);
        File.WriteAllBytes(ExportPath(ws, spec.Id, scale), PngCodec.Encode(PngImage.CreateTransparent(width, height)));
    }

    private static string[] OutputNames(TempWorkspace ws) =>
        Directory.GetFileSystemEntries(ws.Out).Select(static p => Path.GetFileName(p)).Order(StringComparer.Ordinal).ToArray();

    // ───────────────────────────── Exportação em branco ─────────────────────────────

    [Theory]
    [InlineData(1f)]
    [InlineData(2f)]
    public void Pack_FullyTransparentExport_FailsNamingTheFileAndWritesNothing(float blankScale)
    {
        using var ws = new TempWorkspace();
        WriteJob(ws, BuildJob(Specs));
        WriteExports(ws, Specs, 1f, 2f);
        WriteBlankExport(ws, Specs[2], blankScale);

        var run = RunPack(ws, "--scales", "1,2");

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains(ToonAtlasNaming.ExportFileName("glint_00", blankScale), run.Error, StringComparison.Ordinal);
        Assert.Contains("totalmente transparente", run.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(ws.Out) && Directory.GetFileSystemEntries(ws.Out).Length > 0);
    }

    [Fact]
    public void Pack_FullyTransparentExport_KeepsAPreviousOutputUntouched()
    {
        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, Specs, [1f]).ExitCode);
        var before = Snapshot(ws.Out);
        WriteBlankExport(ws, Specs[0], 1f);

        var run = RunPack(ws, "--scales", "1");

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        AssertSameSnapshot(before, Snapshot(ws.Out));
    }

    [Fact]
    public void Pack_ThenValidateDeep_AgreeForADrawingWithASingleVisiblePixel()
    {
        using var ws = new TempWorkspace();
        WriteJob(ws, BuildJob(Specs));
        WriteExports(ws, Specs, 1f, 2f, 3f);
        foreach (var scale in new[] { 1f, 2f, 3f })
        {
            var spec = Specs[1];
            var image = PngImage.CreateTransparent(ToonAtlasScalePolicy.ScaledSize(spec.Width, scale), ToonAtlasScalePolicy.ScaledSize(spec.Height, scale));
            image.SetPixel(3, 4, new Rgba8(200, 10, 10, 1)); // o quase vazio ainda é um desenho: pack aceita e o deep também
            File.WriteAllBytes(ExportPath(ws, spec.Id, scale), PngCodec.Encode(image));
        }

        var pack = RunPack(ws);
        var deep = Run("validate", "--atlas", AtlasPath(ws), "--deep");

        Assert.Equal(AtlasPackerCli.ExitOk, pack.ExitCode);
        Assert.Equal(AtlasPackerCli.ExitOk, deep.ExitCode);
    }

    // ───────────────────────────── Troca final transacional ─────────────────────────────

    [Fact]
    public void Pack_ReadOnlyTargetPage_FailsBeforeChangingAnything_AndNamesTheFile()
    {
        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, Specs, [1f, 2f]).ExitCode);
        var before = Snapshot(ws.Out);
        var page2x = ReadAtlas(ws).Variants[1].Pages[0].File;
        var path2x = Path.Combine(ws.Out, page2x);

        // Muda a arte de 1x: a página de 1x nova seria diferente (e seria trocada antes da de 2x).
        File.WriteAllBytes(ExportPath(ws, "coin_00", 1f), PngCodec.Encode(CreateArt("outra_cor", 24, 24)));
        File.SetAttributes(path2x, FileAttributes.ReadOnly);
        try
        {
            var run = RunPack(ws, "--scales", "1,2");

            Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
            Assert.Contains(page2x, run.Error, StringComparison.Ordinal);
            Assert.Contains("somente leitura", run.Error, StringComparison.Ordinal);
            Assert.Contains("nada foi alterado", run.Error, StringComparison.Ordinal);
            Assert.DoesNotContain("Access to the path", run.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.SetAttributes(path2x, FileAttributes.Normal);
        }

        AssertSameSnapshot(before, Snapshot(ws.Out));
        Assert.Empty(Directory.GetFiles(ws.Out, "*" + PackFiles.TempSuffix));
        Assert.Empty(Directory.GetFiles(ws.Out, "*" + PackFiles.StagedWrites.BackupSuffix));
    }

    [Fact]
    public void Pack_FolderWhereTheAtlasFileShouldBe_FailsBeforeAnyPageIsReplaced()
    {
        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, Specs, [1f]).ExitCode);
        var atlasPath = AtlasPath(ws);
        var page = ReadAtlas(ws).Variants[0].Pages[0].File;
        var pageBefore = File.ReadAllBytes(Path.Combine(ws.Out, page));
        File.Delete(atlasPath);
        Directory.CreateDirectory(atlasPath);
        File.WriteAllBytes(ExportPath(ws, "coin_00", 1f), PngCodec.Encode(CreateArt("outra_cor", 24, 24)));

        var run = RunPack(ws, "--scales", "1");

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains(Path.GetFileName(atlasPath), run.Error, StringComparison.Ordinal);
        Assert.Contains("pasta", run.Error, StringComparison.Ordinal);
        Assert.Equal(pageBefore, File.ReadAllBytes(Path.Combine(ws.Out, page)));
        Assert.Empty(Directory.GetFiles(ws.Out, "*" + PackFiles.TempSuffix));
    }

    [Fact]
    public void Pack_LockedTargetPage_FailsBeforeChangingAnything()
    {
        if (!OperatingSystem.IsWindows())
            return; // FileShare.None só é imposto pelo Windows

        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, Specs, [1f, 2f]).ExitCode);
        var before = Snapshot(ws.Out);
        var page2x = ReadAtlas(ws).Variants[1].Pages[0].File;
        File.WriteAllBytes(ExportPath(ws, "coin_00", 1f), PngCodec.Encode(CreateArt("outra_cor", 24, 24)));

        CliRun run;
        using (new FileStream(Path.Combine(ws.Out, page2x), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            run = RunPack(ws, "--scales", "1,2");
        }

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains(page2x, run.Error, StringComparison.Ordinal);
        AssertSameSnapshot(before, Snapshot(ws.Out));
    }

    [Fact]
    public void Staging_CommitThatFailsMidway_RestoresEveryFileAndRemovesTheNewOnes()
    {
        using var ws = new TempWorkspace();
        Directory.CreateDirectory(ws.Out);
        File.WriteAllBytes(Path.Combine(ws.Out, "a.png"), [1]);
        File.WriteAllBytes(Path.Combine(ws.Out, "b.png"), [2]);
        // c.png e ctx.atlas.json ainda não existem.

        using (var staged = new PackFiles.StagedWrites(ws.Out))
        {
            staged.Stage("a.png", [11]);
            staged.Stage("b.png", [22]);
            staged.Stage("c.png", [33]);
            staged.Stage("ctx.atlas.json", [44]);
            var placements = 0;
            staged.BeforePlace = _ =>
            {
                if (++placements == 3)
                    throw new IOException("disco cheio simulado");
            };

            var ex = Assert.Throws<IOException>(staged.Commit);

            Assert.Contains("c.png", ex.Message, StringComparison.Ordinal);
            Assert.Contains("desfeitas", ex.Message, StringComparison.Ordinal);
            Assert.Contains("disco cheio simulado", ex.Message, StringComparison.Ordinal);
        }

        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(Path.Combine(ws.Out, "a.png")));
        Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(Path.Combine(ws.Out, "b.png")));
        Assert.Equal(["a.png", "b.png"], OutputNames(ws));
    }

    [Fact]
    public void Staging_CommitThatFailsOnTheLastFile_NeverLeavesNewPagesWithAnOldAtlas()
    {
        using var ws = new TempWorkspace();
        Directory.CreateDirectory(ws.Out);
        File.WriteAllBytes(Path.Combine(ws.Out, "p.png"), [1]);
        File.WriteAllBytes(Path.Combine(ws.Out, "p.atlas.json"), [2]);

        using (var staged = new PackFiles.StagedWrites(ws.Out))
        {
            staged.Stage("p.png", [9]);
            staged.Stage("p.atlas.json", [8]);
            staged.BeforePlace = final =>
            {
                if (final.EndsWith(".atlas.json", StringComparison.Ordinal))
                    throw new UnauthorizedAccessException("acesso negado simulado");
            };

            Assert.Throws<IOException>(staged.Commit);
        }

        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(Path.Combine(ws.Out, "p.png")));
        Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(Path.Combine(ws.Out, "p.atlas.json")));
        Assert.Equal(["p.atlas.json", "p.png"], OutputNames(ws));
    }

    [Fact]
    public void Staging_SuccessfulCommit_LeavesNoBackupsAndReplacesAStaleBackup()
    {
        using var ws = new TempWorkspace();
        Directory.CreateDirectory(ws.Out);
        File.WriteAllBytes(Path.Combine(ws.Out, "a.png"), [1]);
        File.WriteAllBytes(Path.Combine(ws.Out, "a.png" + PackFiles.StagedWrites.BackupSuffix), [5]); // sobra de uma execução interrompida

        using (var staged = new PackFiles.StagedWrites(ws.Out))
        {
            staged.Stage("a.png", [7]);
            staged.Commit();
        }

        Assert.Equal(["a.png"], OutputNames(ws));
        Assert.Equal(new byte[] { 7 }, File.ReadAllBytes(Path.Combine(ws.Out, "a.png")));
    }
}
