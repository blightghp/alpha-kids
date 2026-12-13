using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;
using static AlphaKids.Tools.Tests.PackTestKit;

namespace AlphaKids.Tools.Tests;

/// <summary>CWE-22 / CWE-400: ids, nomes de página e caminhos são não confiáveis; nada sai de <c>--out</c>.</summary>
public sealed class PackSecurityTests
{
    [Theory]
    [InlineData("../evil")]
    [InlineData("..\\evil")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("..")]
    [InlineData("C:evil")]
    [InlineData("c:\\evil")]
    [InlineData("/etc/passwd")]
    [InlineData("evil\0name")]
    [InlineData("evil\nname")]
    [InlineData("CON")]
    [InlineData("nul.png")]
    [InlineData("")]
    [InlineData(".hidden.png")]
    [InlineData("trailing.")]
    [InlineData("a b.png")]
    [InlineData("a:stream.png")]
    public void ResolveChild_RejectsEverythingThatIsNotAPlainFileName(string name)
    {
        using var ws = new TempWorkspace();
        Assert.Throws<InvalidDataException>(() => PackFiles.ResolveChild(ws.Root, name));
    }

    [Theory]
    [InlineData("toon_lab@1.5x_0.png")]
    [InlineData("toon_lab.atlas.json")]
    [InlineData("coin_00@3x.png")]
    [InlineData("1.5x")]
    public void ResolveChild_AcceptsPlainNamesAndStaysInsideTheDirectory(string name)
    {
        using var ws = new TempWorkspace();
        var path = PackFiles.ResolveChild(ws.Root, name);

        Assert.Equal(Path.GetFullPath(ws.Root), Path.GetDirectoryName(path));
        Assert.Equal(name, Path.GetFileName(path));
    }

    [Theory]
    [InlineData("../../pwned")]
    [InlineData("..\\..\\pwned")]
    [InlineData("a/../../pwned")]
    [InlineData("C:\\pwned")]
    public void Pack_TraversalInDrawingIds_IsRejectedAndNothingIsCreatedOutsideOut(string id)
    {
        using var ws = new TempWorkspace();
        var job = BuildJob(DefaultSpecs) with
        {
            Drawings = [new ToonAtlasDrawing { Id = id, Width = 8, Height = 8, PivotX = 4, PivotY = 4 }],
            Clips = [],
        };
        WriteJob(ws, job);
        WriteExports(ws, DefaultSpecs, 1f);
        var before = Directory.GetFileSystemEntries(ws.Root, "*", SearchOption.AllDirectories).Length;

        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("é inválido", run.Error, StringComparison.Ordinal);
        Assert.Equal(before, Directory.GetFileSystemEntries(ws.Root, "*", SearchOption.AllDirectories).Length);
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(ws.Root)!, "pwned")));
    }

    [Theory]
    [InlineData("../../pwn")]
    [InlineData("..\\pwn")]
    [InlineData("sub/dir")]
    [InlineData("C:pwn")]
    public void Pack_TraversalInTheContext_IsRejectedAndNothingIsWrittenOutside(string context)
    {
        using var ws = new TempWorkspace();
        WriteJob(ws, BuildJob(DefaultSpecs) with { Context = context });
        WriteExports(ws, DefaultSpecs, 1f);

        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("context", run.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(ws.Out) && Directory.GetFiles(ws.Out, "*", SearchOption.AllDirectories).Length > 0);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(ws.Root)!, "pwn*"));
    }

    [Fact]
    public void Pack_ExportFolderTraversalViaIds_NeverReadsOutsideTheExportsFolder()
    {
        using var ws = new TempWorkspace();
        // Um PNG "isca" fora de exports, no lugar que um id com ".." alcançaria.
        File.WriteAllBytes(ws.Combine("decoy@1x.png"), PngCodec.Encode(CreateArt("decoy", 8, 8)));
        var job = BuildJob(DefaultSpecs) with
        {
            Drawings = [new ToonAtlasDrawing { Id = "..\\..\\decoy", Width = 8, Height = 8, PivotX = 4, PivotY = 4 }],
            Clips = [],
        };
        WriteJob(ws, job);
        WriteExports(ws, DefaultSpecs, 1f);

        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.False(File.Exists(AtlasPath(ws)));
    }

    [Fact]
    public void Staging_FailureBeforeCommit_RemovesTemporariesAndNeverTouchesTheFinalNames()
    {
        using var ws = new TempWorkspace();
        Directory.CreateDirectory(ws.Out);
        var finalPath = Path.Combine(ws.Out, "keep.png");
        File.WriteAllBytes(finalPath, [1, 2, 3]);

        using (var staged = new PackFiles.StagedWrites(ws.Out))
        {
            staged.Stage("keep.png", [9, 9, 9]);
            Assert.True(File.Exists(finalPath + PackFiles.TempSuffix));
            Assert.Throws<InvalidDataException>(() => staged.Stage("../escape.png", [1]));
        }

        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(finalPath));
        Assert.Empty(Directory.GetFiles(ws.Out, "*" + PackFiles.TempSuffix));
        Assert.False(File.Exists(ws.Combine("escape.png")));
    }

    [Fact]
    public void Staging_Commit_ReplacesTheFinalFilesAtomicallyAndLeavesNoTemporaries()
    {
        using var ws = new TempWorkspace();
        Directory.CreateDirectory(ws.Out);
        File.WriteAllBytes(Path.Combine(ws.Out, "a.png"), [1]);

        using (var staged = new PackFiles.StagedWrites(ws.Out))
        {
            staged.Stage("a.png", [7, 7]);
            staged.Stage("b.png", [8]);
            staged.Commit();
            Assert.Equal(["a.png", "b.png"], staged.FileNames);
        }

        Assert.Equal(new byte[] { 7, 7 }, File.ReadAllBytes(Path.Combine(ws.Out, "a.png")));
        Assert.Equal(new byte[] { 8 }, File.ReadAllBytes(Path.Combine(ws.Out, "b.png")));
        Assert.Empty(Directory.GetFiles(ws.Out, "*" + PackFiles.TempSuffix));
    }

    [Fact]
    public void ReadAllBounded_RefusesAFileAboveTheLimit_AndReportsAMissingOne()
    {
        using var ws = new TempWorkspace();
        var path = ws.Combine("big.bin");
        File.WriteAllBytes(path, new byte[100]);

        Assert.Throws<InvalidDataException>(() => PackFiles.ReadAllBounded(path, 99, "Arquivo"));
        Assert.Equal(100, PackFiles.ReadAllBounded(path, 100, "Arquivo").Length);
        Assert.Throws<FileNotFoundException>(() => PackFiles.ReadAllBounded(ws.Combine("nao_existe.bin"), 100, "Arquivo"));
    }

    [Fact]
    public void Printable_ReplacesControlCharactersAndBoundsTheLength()
    {
        Assert.Equal("a?b", PackFiles.Printable("a\0b"));
        Assert.Equal(string.Empty, PackFiles.Printable(null));
        Assert.True(PackFiles.Printable(new string('x', 500)).Length <= 81);
    }
}
