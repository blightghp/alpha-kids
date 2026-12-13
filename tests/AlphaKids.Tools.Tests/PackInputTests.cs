using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;
using static AlphaKids.Tools.Tests.PackTestKit;

namespace AlphaKids.Tools.Tests;

/// <summary>Verbo <c>pack</c>: escolha/detecção de escalas, entradas ausentes/erradas/corrompidas e uso da linha de comando.</summary>
public sealed class PackInputTests
{
    // ───────────────────────────── Escalas ─────────────────────────────

    [Fact]
    public void Pack_AutoDetect_UsesEveryCompleteScaleAndWarnsAboutAMissingVariant()
    {
        using var ws = new TempWorkspace();
        WriteJob(ws, BuildJob(DefaultSpecs));
        WriteExports(ws, DefaultSpecs, 1f, 2f, 3f); // sem 1.5x

        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitOk, run.ExitCode);
        Assert.Equal([1f, 2f, 3f], ReadAtlas(ws).Variants.Select(static v => v.Scale));
        Assert.Contains("Aviso", run.Error, StringComparison.Ordinal);
        Assert.Contains("1.5x ignorada", run.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("1.5x_", string.Join(",", Directory.GetFiles(ws.Out).Select(static f => Path.GetFileName(f))), StringComparison.Ordinal);
        VerifyAtlasPixels(ws, DefaultSpecs, ReadAtlas(ws));
    }

    [Fact]
    public void Pack_AutoDetect_ASingleMissingFileSkipsThatWholeScale()
    {
        using var ws = new TempWorkspace();
        WriteJob(ws, BuildJob(DefaultSpecs));
        WriteExports(ws, DefaultSpecs, 1f, 1.5f, 2f);
        File.Delete(ExportPath(ws, "glint_00", 2f));

        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitOk, run.ExitCode);
        Assert.Equal([1f, 1.5f], ReadAtlas(ws).Variants.Select(static v => v.Scale));
        Assert.Contains("2x ignorada", run.Error, StringComparison.Ordinal);
        Assert.Contains("glint_00@2x.png", run.Error, StringComparison.Ordinal);
        Assert.Contains("faltam 1 de 6", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Pack_AutoDetect_OnlyScaleOne_NeedsNoWarnings()
    {
        using var ws = new TempWorkspace();
        var run = Pack(ws, DefaultSpecs, [1f]);

        Assert.Equal(AtlasPackerCli.ExitOk, run.ExitCode);
        Assert.Equal([1f], ReadAtlas(ws).Variants.Select(static v => v.Scale));
        Assert.Contains("1.5x ignorada", run.Error, StringComparison.Ordinal);
        Assert.Contains("3x ignorada", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Pack_MissingScaleOne_FailsEvenWhenOtherScalesAreComplete()
    {
        using var ws = new TempWorkspace();
        WriteJob(ws, BuildJob(DefaultSpecs));
        WriteExports(ws, DefaultSpecs, 2f, 3f);

        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("escala 1x", run.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(ws.Out) && Directory.GetFiles(ws.Out).Length > 0);
    }

    [Fact]
    public void Pack_ExplicitScales_PacksOnlyThoseAndFailsIfOneIsIncomplete()
    {
        using var ws = new TempWorkspace();
        WriteJob(ws, BuildJob(DefaultSpecs));
        WriteExports(ws, DefaultSpecs, 1f, 2f, 3f);

        var subset = RunPack(ws, "--scales", "3,1");
        Assert.Equal(AtlasPackerCli.ExitOk, subset.ExitCode);
        Assert.Equal([1f, 3f], ReadAtlas(ws).Variants.Select(static v => v.Scale));
        Assert.Equal(string.Empty, subset.Error);

        Directory.Delete(ws.Out, recursive: true);
        var withMissing = RunPack(ws, "--scales", "1,1.5");
        Assert.Equal(AtlasPackerCli.ExitFailure, withMissing.ExitCode);
        Assert.Contains("escala 1.5x", withMissing.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2,3")]
    [InlineData("1,1.5,1.5")]
    [InlineData("1,4")]
    [InlineData("1;2")]
    [InlineData("1,,2")]
    [InlineData("um")]
    public void Pack_InvalidScalesList_IsAUsageError(string scales)
    {
        using var ws = new TempWorkspace();
        var run = Pack(ws, DefaultSpecs, [1f, 2f], "--scales", scales);

        Assert.Equal(AtlasPackerCli.ExitUsage, run.ExitCode);
        Assert.Contains("--scales", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void ParseScales_AcceptsInvariantTextAndSortsAscending()
    {
        Assert.Equal([1f, 1.5f, 2f, 3f], PackScales.Parse("3, 2 ,1.5,1"));
        Assert.Equal([1f], PackScales.Parse("1"));
    }

    [Theory]
    [InlineData(1f, 2)]
    [InlineData(1.5f, 3)]
    [InlineData(2f, 4)]
    [InlineData(3f, 6)]
    public void MarginFor_IsTwiceTheScaleRoundedUp(float scale, int expected) =>
        Assert.Equal(expected, AtlasJobPacker.MarginFor(scale));

    // ───────────────────────────── Entradas ruins ─────────────────────────────

    [Fact]
    public void Pack_MissingExportedPng_FailsListingTheFileAndWritesNothing()
    {
        using var ws = new TempWorkspace();
        WriteJob(ws, BuildJob(DefaultSpecs));
        WriteExports(ws, DefaultSpecs, 1f);
        File.Delete(ExportPath(ws, "coin_01", 1f));

        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("coin_01@1x.png", run.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", run.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(ws.Out) && Directory.GetFiles(ws.Out).Length > 0);
    }

    [Fact]
    public void Pack_WrongSizePng_FailsWithExpectedAndActualSize()
    {
        using var ws = new TempWorkspace();
        WriteJob(ws, BuildJob(DefaultSpecs));
        WriteExports(ws, DefaultSpecs, 1f, 1.5f);
        // odd_63 a 1.5x deve ter 95x95 (63*1.5 = 94.5 arredonda para cima); grava 94x94.
        File.WriteAllBytes(ExportPath(ws, "odd_63", 1.5f), PngCodec.Encode(CreateArt("odd_63", 94, 94)));

        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("odd_63@1.5x.png", run.Error, StringComparison.Ordinal);
        Assert.Contains("94x94", run.Error, StringComparison.Ordinal);
        Assert.Contains("esperado 95x95", run.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(ws.Out) && Directory.GetFiles(ws.Out).Length > 0);
    }

    [Fact]
    public void Pack_CorruptPng_FailsInPortugueseWithoutAStackTrace()
    {
        using var ws = new TempWorkspace();
        WriteJob(ws, BuildJob(DefaultSpecs));
        WriteExports(ws, DefaultSpecs, 1f);
        File.WriteAllText(ExportPath(ws, "coin_00", 1f), "isto nao e um png");

        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("coin_00@1x.png", run.Error, StringComparison.Ordinal);
        Assert.Contains("PNG", run.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Pack_PngCorruptAfterTheHeader_FailsWithoutLeavingTemporaryFilesOrTouchingExistingOutput()
    {
        using var ws = new TempWorkspace();
        Assert.Equal(AtlasPackerCli.ExitOk, Pack(ws, DefaultSpecs, [1f]).ExitCode);
        var before = Snapshot(ws.Out);

        // Cabeçalho válido (passa na conferência de tamanho), dados truncados: a falha ocorre durante a composição.
        var path = ExportPath(ws, "strip_17x5", 1f);
        File.WriteAllBytes(path, File.ReadAllBytes(path).AsSpan(0, PngCodec.HeaderBytes + 6).ToArray());

        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("strip_17x5@1x.png", run.Error, StringComparison.Ordinal);
        AssertSameSnapshot(before, Snapshot(ws.Out)); // nenhum .tmp sobrando e nada alterado
    }

    [Fact]
    public void Pack_InvalidJob_ListsTheViolationsAndFails()
    {
        using var ws = new TempWorkspace();
        var job = BuildJob(DefaultSpecs) with { Context = "Contexto Inválido" };
        WriteJob(ws, job);
        WriteExports(ws, DefaultSpecs, 1f);

        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("é inválido", run.Error, StringComparison.Ordinal);
        Assert.Contains("context", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Pack_JobThatAlreadyHasVariants_IsRejected()
    {
        using var ws = new TempWorkspace();
        var job = BuildJob(DefaultSpecs) with { Variants = [new ToonAtlasVariant { Scale = 1f }] };
        WriteJob(ws, job);
        WriteExports(ws, DefaultSpecs, 1f);

        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("variants", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Pack_JobWithoutDrawings_Fails()
    {
        using var ws = new TempWorkspace();
        WriteJob(ws, BuildJob([]));
        Directory.CreateDirectory(ws.Exports);

        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("não tem desenhos", run.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{ isso não é json")]
    [InlineData("")]
    [InlineData("{\"schema_version\":1,\"context\":\"x\",\"desenhos\":[]}")]
    public void Pack_MalformedJobJson_FailsWithAMessageNotAStackTrace(string text)
    {
        using var ws = new TempWorkspace();
        File.WriteAllText(ws.JobPath, text);
        Directory.CreateDirectory(ws.Exports);

        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.StartsWith("Falha:", run.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Pack_MissingJobFile_AndMissingExportsFolder_FailWithMessages()
    {
        using var ws = new TempWorkspace();
        var noJob = RunPack(ws);
        Assert.Equal(AtlasPackerCli.ExitFailure, noJob.ExitCode);
        Assert.Contains("não encontrado", noJob.Error, StringComparison.Ordinal);

        WriteJob(ws, BuildJob(DefaultSpecs));
        var noExports = RunPack(ws);
        Assert.Equal(AtlasPackerCli.ExitFailure, noExports.ExitCode);
        Assert.Contains("exportações não encontrado", noExports.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Pack_JobAboveTheSizeLimit_IsRefusedBeforeBeingRead()
    {
        using var ws = new TempWorkspace();
        using (var stream = new FileStream(ws.JobPath, FileMode.Create))
        {
            stream.SetLength(PackFiles.MaxJsonBytes + 1);
        }

        Directory.CreateDirectory(ws.Exports);
        var run = RunPack(ws);

        Assert.Equal(AtlasPackerCli.ExitFailure, run.ExitCode);
        Assert.Contains("acima do limite", run.Error, StringComparison.Ordinal);
    }

    // ───────────────────────────── Linha de comando ─────────────────────────────

    [Theory]
    [InlineData("--job")]
    [InlineData("--exports")]
    [InlineData("--out")]
    public void Pack_MissingRequiredOption_IsAUsageError(string omitted)
    {
        var all = new Dictionary<string, string> { ["--job"] = "j.json", ["--exports"] = "e", ["--out"] = "o" };
        all.Remove(omitted);
        var args = new List<string> { "pack" };
        foreach (var (key, value) in all)
        {
            args.Add(key);
            args.Add(value);
        }

        var run = Run([.. args]);

        Assert.Equal(AtlasPackerCli.ExitUsage, run.ExitCode);
        Assert.Contains(omitted, run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Verbs_PackAndValidate_AreRegisteredAndDocumentedInPortuguese()
    {
        var help = Run("--help");
        Assert.Equal(AtlasPackerCli.ExitOk, help.ExitCode);
        Assert.Contains("pack", help.Output, StringComparison.Ordinal);
        Assert.Contains("validate", help.Output, StringComparison.Ordinal);

        var pack = Run("pack", "--help");
        Assert.Equal(AtlasPackerCli.ExitOk, pack.ExitCode);
        foreach (var option in new[] { "--job", "--exports", "--out", "--scales", "--max-page" })
            Assert.Contains(option, pack.Output, StringComparison.Ordinal);

        var validate = Run("validate", "--help");
        Assert.Equal(AtlasPackerCli.ExitOk, validate.ExitCode);
        Assert.Contains("--atlas", validate.Output, StringComparison.Ordinal);
        Assert.Contains("--deep", validate.Output, StringComparison.Ordinal);
    }
}
