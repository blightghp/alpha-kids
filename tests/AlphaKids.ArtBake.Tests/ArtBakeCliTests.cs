using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake.Tests;

/// <summary>Linha de comando do baker: códigos de saída 0/1/2, mensagens em pt-BR, verbo glint de ponta a ponta e determinismo.</summary>
public class ArtBakeCliTests
{
    private static (int Code, string Output, string Error) Glint(TempDir temp, string job, params string[] extra) =>
        ArtBakeTestKit.RunCli(["glint", "--id", "vfx_star_glint", "--frames", "4", "--size", "16", "--exports", temp.Combine("exp"), "--job", job, .. extra]);

    // ───────────────────────────── Uso e ajuda ─────────────────────────────

    [Fact]
    public void Run_WithoutArguments_IsAUsageError()
    {
        var (code, output, error) = ArtBakeTestKit.RunCli();

        Assert.Equal(ArtBakeCli.ExitUsage, code);
        Assert.Equal(string.Empty, output);
        Assert.Contains("nenhum verbo", error, StringComparison.Ordinal);
        Assert.Contains("spin", error, StringComparison.Ordinal);
        Assert.Contains("glint", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("help")]
    [InlineData("/?")]
    public void Run_HelpWords_PrintTheVerbListAndSucceed(string word)
    {
        var (code, output, error) = ArtBakeTestKit.RunCli(word);

        Assert.Equal(ArtBakeCli.ExitOk, code);
        Assert.Equal(string.Empty, error);
        Assert.Contains("spin", output, StringComparison.Ordinal);
        Assert.Contains("glint", output, StringComparison.Ordinal);
        Assert.Contains("Códigos de saída", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("spin", "--pack")]
    [InlineData("glint", "--frames")]
    public void Run_VerbHelp_PrintsTheVerbUsage(string verb, string option)
    {
        var viaFlag = ArtBakeTestKit.RunCli(verb, "--help");
        var viaWord = ArtBakeTestKit.RunCli("help", verb);

        Assert.Equal(ArtBakeCli.ExitOk, viaFlag.Code);
        Assert.Contains(option, viaFlag.Output, StringComparison.Ordinal);
        Assert.Equal(viaFlag.Output, viaWord.Output);
        Assert.Contains("--job", viaFlag.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_UnknownVerbOrLeadingOption_IsAUsageError()
    {
        var verb = ArtBakeTestKit.RunCli("pack");
        Assert.Equal(ArtBakeCli.ExitUsage, verb.Code);
        Assert.Contains("verbo desconhecido 'pack'", verb.Error, StringComparison.Ordinal);

        var option = ArtBakeTestKit.RunCli("--id", "x");
        Assert.Equal(ArtBakeCli.ExitUsage, option.Code);
        Assert.Contains("opção desconhecida", option.Error, StringComparison.Ordinal);

        var helpOfUnknown = ArtBakeTestKit.RunCli("help", "nada");
        Assert.Equal(ArtBakeCli.ExitUsage, helpOfUnknown.Code);
    }

    [Theory]
    [InlineData("spin")]
    [InlineData("glint")]
    public void Run_MissingRequiredOptions_IsAUsageErrorNamingTheOption(string verb)
    {
        var (code, output, error) = ArtBakeTestKit.RunCli(verb);

        Assert.Equal(ArtBakeCli.ExitUsage, code);
        Assert.Equal(string.Empty, output);
        Assert.Contains("obrigatória ausente", error, StringComparison.Ordinal);
        Assert.Contains($"'{ArtBakeCli.ToolName} {verb} --help'", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("glint", "--frames", "6")] // não é múltiplo de 4
    [InlineData("glint", "--frames", "2")]
    [InlineData("glint", "--frames", "68")]
    [InlineData("glint", "--frames", "x")]
    [InlineData("glint", "--size", "15")]
    [InlineData("glint", "--size", "513")]
    [InlineData("glint", "--id", "Maiusculas")]
    [InlineData("glint", "--id", "com espaco")]
    [InlineData("glint", "--id", "../fora")]
    [InlineData("glint", "--bogus", "1")]
    [InlineData("glint", "--no-review=1")]
    public void Run_Glint_BadValuesAreUsageErrors_AndNothingIsWritten(params string[] args)
    {
        using var temp = new TempDir();
        var job = temp.Combine("toon_lab.job.json");
        string[] baseline = ["--id", "vfx_star_glint", "--exports", temp.Combine("exp"), "--job", job];

        // As opções do teste sobrescrevem as do baseline quando têm o mesmo nome.
        var extras = args.Skip(1).ToArray();
        var overridden = extras.Where(static e => e.StartsWith("--", StringComparison.Ordinal)).Select(static e => e.Split('=')[0]).ToHashSet(StringComparer.Ordinal);
        var merged = new List<string> { args[0] };
        for (var i = 0; i < baseline.Length; i += 2)
        {
            if (!overridden.Contains(baseline[i]))
                merged.AddRange([baseline[i], baseline[i + 1]]);
        }

        merged.AddRange(extras);
        var (code, _, error) = ArtBakeTestKit.RunCli([.. merged]);

        Assert.Equal(ArtBakeCli.ExitUsage, code);
        Assert.StartsWith("Erro de uso:", error, StringComparison.Ordinal);
        Assert.False(File.Exists(job));
        Assert.False(Directory.Exists(temp.Combine("exp")));
    }

    [Fact]
    public void Run_Spin_BadFramesAndSize_AreUsageErrors()
    {
        using var temp = new TempDir();
        foreach (var bad in new[] { new[] { "--frames", "1" }, ["--frames", "65"], ["--size", "8"], ["--size", "600"] })
        {
            var (code, _, error) = ArtBakeTestKit.RunCli(
            [
                "spin", "--pack", "x.akpak", "--mesh", "m", "--id", "prop_star_coin", "--exports", temp.Combine("exp"), "--job", temp.Combine("a.job.json"), .. bad,
            ]);

            Assert.Equal(ArtBakeCli.ExitUsage, code);
            Assert.Contains(bad[0], error, StringComparison.Ordinal);
        }
    }

    // ───────────────────────────── Falhas (código 2) ─────────────────────────────

    [Fact]
    public void Run_Spin_MissingPack_IsAFailureWithoutWritingAnything()
    {
        using var temp = new TempDir();

        var (code, _, error) = ArtBakeTestKit.RunCli(
            "spin", "--pack", temp.Combine("nao_existe.akpak"), "--mesh", "plat_moeda_estrela", "--id", "prop_star_coin",
            "--exports", temp.Combine("exp"), "--job", temp.Combine("toon_lab.job.json"));

        Assert.Equal(ArtBakeCli.ExitFailure, code);
        Assert.Contains("não encontrado", error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(temp.Combine("exp")));
        Assert.False(File.Exists(temp.Combine("toon_lab.job.json")));
    }

    [Fact]
    public void Run_Spin_CorruptPack_IsAFailure()
    {
        using var temp = new TempDir();
        var pack = temp.Combine("quebrado.akpak");
        File.WriteAllBytes(pack, [1, 2, 3, 4, 5, 6, 7, 8]);

        var (code, _, error) = ArtBakeTestKit.RunCli(
            "spin", "--pack", pack, "--mesh", "plat_moeda_estrela", "--id", "prop_star_coin",
            "--exports", temp.Combine("exp"), "--job", temp.Combine("toon_lab.job.json"));

        Assert.Equal(ArtBakeCli.ExitFailure, code);
        Assert.Contains("inválido", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_Glint_BrokenJobJson_IsAFailureAndNoPngIsWritten()
    {
        using var temp = new TempDir();
        var job = temp.Combine("toon_lab.job.json");
        File.WriteAllText(job, "{ nao e json");

        var (code, _, error) = Glint(temp, job);

        Assert.Equal(ArtBakeCli.ExitFailure, code);
        Assert.StartsWith("Falha:", error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(temp.Combine("exp")));
        Assert.Equal("{ nao e json", File.ReadAllText(job));
    }

    [Fact]
    public void Run_Glint_JobFromAnotherContext_IsAFailure()
    {
        using var temp = new TempDir();
        var job = temp.Combine("toon_lab.job.json");
        File.WriteAllText(job, new ToonAtlasDocument { Context = "cast" }.ToJson());

        var (code, _, error) = Glint(temp, job);

        Assert.Equal(ArtBakeCli.ExitFailure, code);
        Assert.Contains("'cast'", error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(temp.Combine("exp")));
    }

    [Fact]
    public void Run_Glint_JobThatIsAlreadyPacked_IsRefusedAndKeptIntact()
    {
        using var temp = new TempDir();
        var job = temp.Combine("toon_lab.job.json");
        var packed = new ToonAtlasDocument
        {
            Context = "toon_lab",
            Variants = [new ToonAtlasVariant { Scale = 1f, Pages = [new ToonAtlasPage { File = "toon_lab@1x_0.png", Width = 8, Height = 8 }] }],
        }.ToJson();
        File.WriteAllText(job, packed);

        var (code, _, error) = Glint(temp, job);

        Assert.Equal(ArtBakeCli.ExitFailure, code);
        Assert.Contains("não foi gravado", error, StringComparison.Ordinal);
        Assert.Equal(packed, File.ReadAllText(job));
        Assert.False(Directory.Exists(temp.Combine("exp")));
    }

    [Fact]
    public void Run_Glint_JobFileNameWithoutTheConventionNeedsAContext()
    {
        using var temp = new TempDir();
        var job = temp.Combine("meu_job.json");

        var without = Glint(temp, job);
        Assert.Equal(ArtBakeCli.ExitUsage, without.Code);
        Assert.Contains("--context", without.Error, StringComparison.Ordinal);

        var with = Glint(temp, job, "--context", "toon_lab");
        Assert.Equal(ArtBakeCli.ExitOk, with.Code);
        Assert.Equal("toon_lab", ToonAtlasDocument.Parse(File.ReadAllText(job)).Context);
    }

    // ───────────────────────────── Glint de ponta a ponta ─────────────────────────────

    [Fact]
    public void Run_Glint_WritesPngsForEveryScale_ReviewSheets_AndAValidJob()
    {
        using var temp = new TempDir();
        var job = temp.Combine("art", "jobs", "toon_lab.job.json");

        var (code, output, error) = Glint(temp, job);

        Assert.Equal(string.Empty, error);
        Assert.Equal(ArtBakeCli.ExitOk, code);
        Assert.Contains("vfx_star_glint", output, StringComparison.Ordinal);
        Assert.Contains("1.5x: 4 PNG(s) de 24x24 px", output, StringComparison.Ordinal);

        foreach (var (scale, pixels) in new[] { (1f, 16), (1.5f, 24), (2f, 32), (3f, 48) })
        {
            for (var frame = 0; frame < 4; frame++)
            {
                var path = ExportFiles.DrawingPath(temp.Combine("exp"), $"vfx_star_glint_{frame:D2}", scale);
                var png = PngCodec.Decode(File.ReadAllBytes(path));
                Assert.Equal(pixels, png.Width);
                Assert.Equal(pixels, png.Height);
            }
        }

        Assert.True(Directory.Exists(ExportFiles.ReviewDirectory(temp.Combine("exp"))));

        var doc = ToonAtlasDocument.Parse(File.ReadAllText(job));
        Assert.Empty(ToonAtlasDocumentValidator.Validate(doc, ToonAtlasStage.Job));
        Assert.Equal("toon_lab", doc.Context);
        Assert.True(doc.TryGetClip("vfx_star_glint", out var clip));
        Assert.Equal(24, clip.Fps);
        Assert.Equal(ToonLoopMode.Once, clip.Loop);
        Assert.Equal(ToonClipCadence.Effect, clip.Cadence);
        Assert.Equal(4, clip.Frames.Count);
        Assert.All(doc.Drawings, static d =>
        {
            Assert.Equal(16, d.Width);
            Assert.Equal(8f, d.PivotX);
            Assert.Equal(8f, d.PivotY);
        });
    }

    [Fact]
    public void Run_Glint_NoReview_SkipsTheContactSheets()
    {
        using var temp = new TempDir();

        var (code, _, _) = Glint(temp, temp.Combine("toon_lab.job.json"), "--no-review");

        Assert.Equal(ArtBakeCli.ExitOk, code);
        Assert.False(Directory.Exists(ExportFiles.ReviewDirectory(temp.Combine("exp"))));
    }

    [Fact]
    public void Run_Glint_TwiceIntoTwoFolders_ProducesIdenticalBytes()
    {
        using var first = new TempDir();
        using var second = new TempDir();

        Assert.Equal(0, Glint(first, first.Combine("toon_lab.job.json")).Code);
        Assert.Equal(0, Glint(second, second.Combine("toon_lab.job.json")).Code);

        ArtBakeTestKit.AssertTreesEqual(ArtBakeTestKit.ReadTree(first.Path), ArtBakeTestKit.ReadTree(second.Path));
    }

    [Fact]
    public void Run_Glint_RerunningOverTheSameFolder_ChangesNothing()
    {
        using var temp = new TempDir();
        var job = temp.Combine("toon_lab.job.json");
        Assert.Equal(0, Glint(temp, job).Code);
        var before = ArtBakeTestKit.ReadTree(temp.Path);

        Assert.Equal(0, Glint(temp, job).Code);

        ArtBakeTestKit.AssertTreesEqual(before, ArtBakeTestKit.ReadTree(temp.Path));
    }

    [Fact]
    public void Run_Glint_Exports_CanBePackedByTheAtlasPacker()
    {
        using var temp = new TempDir();
        var job = temp.Combine("toon_lab.job.json");
        Assert.Equal(0, Glint(temp, job).Code);

        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = AtlasPackerCli.Run(["pack", "--job", job, "--exports", temp.Combine("exp"), "--out", temp.Combine("atlas")], output, error);

        Assert.True(code == 0, error.ToString());
        var atlas = ToonAtlasDocument.Parse(File.ReadAllText(temp.Combine("atlas", "toon_lab.atlas.json")));
        Assert.Empty(ToonAtlasDocumentValidator.Validate(atlas, ToonAtlasStage.Packed));
        Assert.Equal([1f, 1.5f, 2f, 3f], atlas.Variants.Select(static v => v.Scale));
    }
}
