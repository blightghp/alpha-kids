using System.Text.RegularExpressions;
using AlphaKids.AtlasPacker;

namespace AlphaKids.Tools.Tests;

/// <summary>Verbo de mentira: registra as chamadas e executa o comportamento injetado.</summary>
internal sealed class FakeVerb : IAtlasPackerVerb
{
    private readonly Func<IReadOnlyList<string>, TextWriter, TextWriter, int> _run;

    public FakeVerb(string name, Func<IReadOnlyList<string>, TextWriter, TextWriter, int>? run = null)
    {
        Name = name;
        Summary = $"Resumo de {name}.";
        Usage = $"Uso: fake {name} [opções]";
        _run = run ?? ((_, _, _) => AtlasPackerCli.ExitOk);
    }

    public string Name { get; }

    public string Summary { get; }

    public string Usage { get; }

    public int Calls { get; private set; }

    public IReadOnlyList<string> LastArguments { get; private set; } = [];

    public int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        Calls++;
        LastArguments = args.ToArray();
        return _run(args, output, error);
    }
}

// Tipos para os testes de descoberta (VerbRegistry.FromTypes): o construtor sem parâmetros e o nome são o que importa.
internal sealed class DiscoverableZetaVerb : IAtlasPackerVerb
{
    public string Name => "zeta";

    public string Summary => "Último na ordem alfabética.";

    public string Usage => "Uso: zeta";

    public int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error) => AtlasPackerCli.ExitOk;
}

internal sealed class DiscoverableAlphaVerb : IAtlasPackerVerb
{
    public string Name => "alpha";

    public string Summary => "Primeiro na ordem alfabética.";

    public string Usage => "Uso: alpha";

    public int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error) => AtlasPackerCli.ExitOk;
}

internal sealed class DiscoverableMiddleVerb : IAtlasPackerVerb
{
    private DiscoverableMiddleVerb()
    {
    }

    public string Name => "mid-2";

    public string Summary => "Construtor não público também é aceito.";

    public string Usage => "Uso: mid-2";

    public int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error) => AtlasPackerCli.ExitOk;
}

internal sealed class DuplicateOfAlphaVerb : IAtlasPackerVerb
{
    public string Name => "alpha";

    public string Summary => "Repete o nome de outro verbo.";

    public string Usage => "Uso: alpha";

    public int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error) => AtlasPackerCli.ExitOk;
}

internal abstract class AbstractVerbBase : IAtlasPackerVerb
{
    public string Name => "abstract-verb";

    public string Summary => "Abstrato: nunca instanciado.";

    public string Usage => "Uso: abstract-verb";

    public abstract int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error);
}

internal sealed class NotAVerb
{
}

public sealed class AtlasPackerCliTests
{
    private static (int ExitCode, string Output, string Error) Invoke(string[] args, IReadOnlyList<IAtlasPackerVerb>? verbs = null)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = verbs is null
            ? AtlasPackerCli.Run(args, output, error)
            : AtlasPackerCli.Run(args, output, error, verbs);
        return (exitCode, output.ToString(), error.ToString());
    }

    // ───────────────────────────── Compilação atual (verbos reais, se houver) ─────────────────────────────

    [Fact]
    public void Run_WithoutArguments_ExplainsTheMissingVerbOnStandardErrorAndReturnsUsageError()
    {
        var (exitCode, output, error) = Invoke([]);

        Assert.Equal(AtlasPackerCli.ExitUsage, exitCode);
        Assert.Equal(string.Empty, output);
        Assert.Contains("nenhum verbo informado", error, StringComparison.Ordinal);
        Assert.Contains("Uso:", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("help")]
    [InlineData("/?")]
    public void Run_HelpWords_PrintTheGeneralUsageToStandardOutput(string helpWord)
    {
        var (exitCode, output, error) = Invoke([helpWord]);

        Assert.Equal(AtlasPackerCli.ExitOk, exitCode);
        Assert.Equal(string.Empty, error);
        Assert.Contains("Uso:", output, StringComparison.Ordinal);
        Assert.Contains(AtlasPackerCli.ToolName, output, StringComparison.Ordinal);
        Assert.Contains("Verbos:", output, StringComparison.Ordinal);
        Assert.Contains("Códigos de saída", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_UnknownVerb_IsAUsageErrorThatNamesTheVerb()
    {
        var (exitCode, output, error) = Invoke(["verbo-inexistente", "--x", "1"]);

        Assert.Equal(AtlasPackerCli.ExitUsage, exitCode);
        Assert.Equal(string.Empty, output);
        Assert.Contains("verbo desconhecido 'verbo-inexistente'", error, StringComparison.Ordinal);
        Assert.Contains("--help", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--bogus")]
    [InlineData("-x")]
    [InlineData("--")]
    public void Run_OptionInPlaceOfTheVerb_IsAUsageError(string option)
    {
        var (exitCode, output, error) = Invoke([option]);

        Assert.Equal(AtlasPackerCli.ExitUsage, exitCode);
        Assert.Equal(string.Empty, output);
        Assert.Contains($"opção desconhecida '{option}'", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_NullArguments_Throw()
    {
        using var writer = new StringWriter();

        Assert.Throws<ArgumentNullException>(() => AtlasPackerCli.Run(null!, writer, writer));
        Assert.Throws<ArgumentNullException>(() => AtlasPackerCli.Run([], null!, writer));
        Assert.Throws<ArgumentNullException>(() => AtlasPackerCli.Run([], writer, null!));
    }

    [Fact]
    public void ExitCodes_AreStable()
    {
        Assert.Equal(0, AtlasPackerCli.ExitOk);
        Assert.Equal(1, AtlasPackerCli.ExitUsage);
        Assert.Equal(2, AtlasPackerCli.ExitFailure);
        Assert.Equal("AlphaKids.AtlasPacker", AtlasPackerCli.ToolName);
    }

    // ───────────────────────────── Despacho com verbos injetados ─────────────────────────────

    [Fact]
    public void Run_DispatchesToTheNamedVerbWithTheRemainingArguments()
    {
        var other = new FakeVerb("other");
        var verb = new FakeVerb("pack-test", (args, output, _) =>
        {
            output.WriteLine($"recebi {args.Count}");
            return AtlasPackerCli.ExitOk;
        });

        var (exitCode, output, error) = Invoke(["pack-test", "--job", "x.json", "--verbose"], [other, verb]);

        Assert.Equal(AtlasPackerCli.ExitOk, exitCode);
        Assert.Equal(1, verb.Calls);
        Assert.Equal(0, other.Calls);
        Assert.Equal(["--job", "x.json", "--verbose"], verb.LastArguments);
        Assert.Contains("recebi 3", output, StringComparison.Ordinal);
        Assert.Equal(string.Empty, error);
    }

    [Fact]
    public void Run_ReturnsTheExitCodeChosenByTheVerb()
    {
        var verb = new FakeVerb("failing", (_, _, error) =>
        {
            error.WriteLine("validação reprovada");
            return AtlasPackerCli.ExitFailure;
        });

        var (exitCode, _, error) = Invoke(["failing"], [verb]);

        Assert.Equal(AtlasPackerCli.ExitFailure, exitCode);
        Assert.Contains("validação reprovada", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    public void Run_HelpAfterTheVerbName_PrintsTheVerbUsageWithoutRunningIt(string helpOption)
    {
        var verb = new FakeVerb("pack-test");

        var (exitCode, output, error) = Invoke(["pack-test", "--job", "x", helpOption], [verb]);

        Assert.Equal(AtlasPackerCli.ExitOk, exitCode);
        Assert.Equal(0, verb.Calls);
        Assert.Contains("Uso: fake pack-test [opções]", output, StringComparison.Ordinal);
        Assert.Equal(string.Empty, error);
    }

    [Fact]
    public void Run_HelpWithAVerbName_PrintsThatVerbUsageAndAnUnknownNameIsAUsageError()
    {
        var verb = new FakeVerb("pack-test");

        var known = Invoke(["help", "pack-test"], [verb]);
        Assert.Equal(AtlasPackerCli.ExitOk, known.ExitCode);
        Assert.Contains("Uso: fake pack-test [opções]", known.Output, StringComparison.Ordinal);

        var unknown = Invoke(["help", "nada"], [verb]);
        Assert.Equal(AtlasPackerCli.ExitUsage, unknown.ExitCode);
        Assert.Contains("verbo desconhecido 'nada'", unknown.Error, StringComparison.Ordinal);
        Assert.Contains("pack-test", unknown.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_GeneralHelp_ListsEveryVerbWithAlignedSummaries()
    {
        var (exitCode, output, _) = Invoke(["--help"], [new FakeVerb("ab"), new FakeVerb("longer-name")]);

        Assert.Equal(AtlasPackerCli.ExitOk, exitCode);
        var shortLine = Regex.Match(output, @"^  ab {2,}Resumo de ab\.\r?$", RegexOptions.Multiline);
        var longLine = Regex.Match(output, @"^  longer-name {2,}Resumo de longer-name\.\r?$", RegexOptions.Multiline);
        Assert.True(shortLine.Success, output);
        Assert.True(longLine.Success, output);
        Assert.Equal(shortLine.Value.IndexOf("Resumo", StringComparison.Ordinal), longLine.Value.IndexOf("Resumo", StringComparison.Ordinal));
    }

    [Fact]
    public void Run_UnknownVerb_ListsTheAvailableOnesOrSaysThereAreNone()
    {
        var withVerbs = Invoke(["nada"], [new FakeVerb("ab"), new FakeVerb("cd")]);
        Assert.Equal(AtlasPackerCli.ExitUsage, withVerbs.ExitCode);
        Assert.Contains("Verbos disponíveis: ab, cd.", withVerbs.Error, StringComparison.Ordinal);

        var withoutVerbs = Invoke(["nada"], []);
        Assert.Equal(AtlasPackerCli.ExitUsage, withoutVerbs.ExitCode);
        Assert.Contains("Nenhum verbo está disponível", withoutVerbs.Error, StringComparison.Ordinal);

        var help = Invoke(["--help"], []);
        Assert.Equal(AtlasPackerCli.ExitOk, help.ExitCode);
        Assert.Contains("nenhum verbo disponível", help.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_VerbNamesAreMatchedExactly()
    {
        var verb = new FakeVerb("pack-test");

        Assert.Equal(AtlasPackerCli.ExitUsage, Invoke(["PACK-TEST"], [verb]).ExitCode);
        Assert.Equal(AtlasPackerCli.ExitUsage, Invoke(["pack"], [verb]).ExitCode);
        Assert.Equal(AtlasPackerCli.ExitUsage, Invoke(["pack-test "], [verb]).ExitCode);
        Assert.Equal(0, verb.Calls);
    }

    [Fact]
    public void Run_UsageExceptionFromAVerb_BecomesExitCodeOneWithAHint()
    {
        var verb = new FakeVerb("pack-test", (_, _, _) => throw new CliUsageException("faltou --job"));

        var (exitCode, output, error) = Invoke(["pack-test"], [verb]);

        Assert.Equal(AtlasPackerCli.ExitUsage, exitCode);
        Assert.Equal(string.Empty, output);
        Assert.Contains("Erro de uso: faltou --job", error, StringComparison.Ordinal);
        Assert.Contains($"{AtlasPackerCli.ToolName} pack-test --help", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_ExpectedFailuresFromAVerb_BecomeExitCodeTwoWithTheMessage()
    {
        (Func<Exception> Make, string Message)[] failures =
        [
            (() => new FormatException("PNG inválido: CRC incorreto"), "PNG inválido: CRC incorreto"),
            (() => new IOException("disco cheio"), "disco cheio"),
            (() => new FileNotFoundException("arquivo ausente"), "arquivo ausente"),
            (() => new DirectoryNotFoundException("pasta ausente"), "pasta ausente"),
            (() => new UnauthorizedAccessException("sem permissão"), "sem permissão"),
            (() => new InvalidDataException("zlib corrompido"), "zlib corrompido"),
        ];

        foreach (var (make, message) in failures)
        {
            var verb = new FakeVerb("boom", (_, _, _) => throw make());

            var (exitCode, output, error) = Invoke(["boom"], [verb]);

            Assert.Equal(AtlasPackerCli.ExitFailure, exitCode);
            Assert.Equal(string.Empty, output);
            Assert.Contains($"Falha: {message}", error, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Run_UnexpectedExceptionFromAVerb_IsNotSwallowed()
    {
        var verb = new FakeVerb("boom", (_, _, _) => throw new InvalidOperationException("bug"));

        Assert.Throws<InvalidOperationException>(() => Invoke(["boom"], [verb]));
    }

    // ───────────────────────────── VerbRegistry ─────────────────────────────

    [Fact]
    public void Discover_RealVerbs_AreUniqueSortedWellNamedAndDocumented()
    {
        var verbs = VerbRegistry.Discover();

        Assert.Equal(verbs.Select(v => v.Name).Distinct(StringComparer.Ordinal).Count(), verbs.Count);
        Assert.Equal(verbs.Select(v => v.Name).OrderBy(n => n, StringComparer.Ordinal), verbs.Select(v => v.Name));
        foreach (var verb in verbs)
        {
            Assert.Matches("^[a-z][a-z0-9-]*$", verb.Name);
            Assert.False(string.IsNullOrWhiteSpace(verb.Summary), $"{verb.Name}: resumo vazio");
            Assert.False(string.IsNullOrWhiteSpace(verb.Usage), $"{verb.Name}: uso vazio");
        }
    }

    [Fact]
    public void FromTypes_InstantiatesConcreteVerbsSortedByNameAndIgnoresEverythingElse()
    {
        var verbs = VerbRegistry.FromTypes(
        [
            typeof(DiscoverableZetaVerb),
            typeof(NotAVerb),
            typeof(DiscoverableMiddleVerb),
            typeof(AbstractVerbBase),
            typeof(IAtlasPackerVerb),
            typeof(DiscoverableAlphaVerb),
        ]);

        Assert.Equal(["alpha", "mid-2", "zeta"], verbs.Select(v => v.Name));
    }

    [Fact]
    public void FromTypes_RejectsDuplicateVerbNamesAndNullInput()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => VerbRegistry.FromTypes([typeof(DiscoverableAlphaVerb), typeof(DuplicateOfAlphaVerb)]));

        Assert.Contains("alpha", ex.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>(() => VerbRegistry.FromTypes(null!));
        Assert.Throws<ArgumentNullException>(() => VerbRegistry.Discover(null!));
        Assert.Empty(VerbRegistry.FromTypes([]));
    }
}
