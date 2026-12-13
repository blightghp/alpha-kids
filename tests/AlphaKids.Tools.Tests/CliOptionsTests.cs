using System.Globalization;
using AlphaKids.AtlasPacker;

namespace AlphaKids.Tools.Tests;

/// <summary>Interpretação das opções <c>--nome valor</c> / <c>--nome=valor</c> dos verbos: sucessos, cada tipo de erro de uso e o texto de ajuda.</summary>
public sealed class CliOptionsTests
{
    private static readonly CliOption[] Specs =
    [
        new("job", "Arquivo do job.", "arquivo", required: true),
        new("margin", "Margem em pixels.", "n"),
        new("verbose", "Mostra detalhes."),
        new("out", "Pasta de saída.", "pasta"),
    ];

    private static CliOptions Parse(params string[] args) => CliOptions.Parse(args, Specs);

    private static string UsageErrorOf(params string[] args) =>
        Assert.Throws<CliUsageException>(() => Parse(args)).Message;

    // ───────────────────────────── Sucessos ─────────────────────────────

    [Fact]
    public void Parse_SeparateValueEqualsFormAndFlag_AreAllUnderstood()
    {
        var options = Parse("--job", "a.json", "--margin=4", "--verbose");

        Assert.Equal("a.json", options.GetValue("job"));
        Assert.Equal("4", options.GetValue("margin"));
        Assert.True(options.Has("verbose"));
        Assert.Null(options.GetValue("verbose")); // sinalizador não tem valor
        Assert.False(options.Has("out"));
        Assert.Null(options.GetValue("out"));
        Assert.False(options.Has("undeclared"));
    }

    [Fact]
    public void Parse_OptionOrderDoesNotMatter()
    {
        var first = Parse("--verbose", "--margin", "3", "--job", "x");
        var second = Parse("--job", "x", "--margin", "3", "--verbose");

        Assert.Equal(first.GetValue("job"), second.GetValue("job"));
        Assert.Equal(first.GetValue("margin"), second.GetValue("margin"));
        Assert.Equal(first.Has("verbose"), second.Has("verbose"));
    }

    [Fact]
    public void Parse_ValuesMayContainEqualsSignsDashesAndSpaces()
    {
        Assert.Equal("a=b=c", Parse("--job=a=b=c").GetValue("job"));
        Assert.Equal("./a--b", Parse("--job", "./a--b").GetValue("job"));
        Assert.Equal("pasta com espaço", Parse("--job", "x", "--out", "pasta com espaço").GetValue("out"));
        Assert.Equal("-5", Parse("--job", "x", "--margin", "-5").GetValue("margin")); // um único traço não é opção
        Assert.Equal("-5", Parse("--job", "x", "--margin=-5").GetValue("margin"));
        Assert.Equal("C:\\dados\\a.json", Parse("--job=C:\\dados\\a.json").GetValue("job"));
    }

    [Fact]
    public void Parse_OnlyOptionalOptionsMayBeOmitted()
    {
        var options = Parse("--job", "x");

        Assert.False(options.Has("margin"));
        Assert.False(options.Has("verbose"));
        Assert.Equal("x", options.GetRequiredValue("job"));
    }

    [Fact]
    public void Parse_NoSpecsAndNoArguments_IsValid()
    {
        var options = CliOptions.Parse([], []);

        Assert.False(options.Has("anything"));
        Assert.Null(options.GetValue("anything"));
    }

    // ───────────────────────────── Erros de uso ─────────────────────────────

    [Fact]
    public void Parse_UnknownOption_IsRejectedByName()
    {
        Assert.Equal("Opção desconhecida: --bogus.", UsageErrorOf("--job", "x", "--bogus"));
        Assert.Equal("Opção desconhecida: --bogus.", UsageErrorOf("--job", "x", "--bogus=1"));
        Assert.Equal("Opção desconhecida: --Job.", UsageErrorOf("--Job", "x")); // nomes diferenciam maiúsculas
        Assert.Equal("Opção desconhecida: --.", UsageErrorOf("--=x"));
    }

    [Fact]
    public void Parse_RepeatedOption_IsRejectedEvenWithDifferentSyntax()
    {
        Assert.Equal("Opção repetida: --margin.", UsageErrorOf("--job", "x", "--margin", "1", "--margin", "2"));
        Assert.Equal("Opção repetida: --margin.", UsageErrorOf("--job", "x", "--margin=1", "--margin", "2"));
        Assert.Equal("Opção repetida: --verbose.", UsageErrorOf("--job", "x", "--verbose", "--verbose"));
    }

    [Fact]
    public void Parse_MissingValue_IsRejected()
    {
        Assert.Contains("--margin requer um valor", UsageErrorOf("--job", "x", "--margin"), StringComparison.Ordinal);
        Assert.Contains("--margin requer um valor", UsageErrorOf("--job", "x", "--margin", "--verbose"), StringComparison.Ordinal);
        Assert.Contains("<n>", UsageErrorOf("--job", "x", "--margin"), StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_EmptyValue_IsRejected()
    {
        Assert.Contains("--margin recebeu um valor vazio", UsageErrorOf("--job", "x", "--margin="), StringComparison.Ordinal);
        Assert.Contains("--margin recebeu um valor vazio", UsageErrorOf("--job", "x", "--margin", string.Empty), StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_FlagWithAValue_IsRejected()
    {
        Assert.Equal("A opção --verbose não aceita valor.", UsageErrorOf("--job", "x", "--verbose=sim"));
        Assert.Equal("A opção --verbose não aceita valor.", UsageErrorOf("--job", "x", "--verbose="));
    }

    [Fact]
    public void Parse_LooseArguments_AreRejected()
    {
        Assert.Contains("Argumento inesperado 'arquivo.png'", UsageErrorOf("arquivo.png"), StringComparison.Ordinal);
        Assert.Contains("Argumento inesperado 'arquivo.png'", UsageErrorOf("--job", "x", "--verbose", "arquivo.png"), StringComparison.Ordinal);
        Assert.Contains("Argumento inesperado '-j'", UsageErrorOf("-j", "x"), StringComparison.Ordinal);
        Assert.Contains("Argumento inesperado '--'", UsageErrorOf("--job", "x", "--"), StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_MissingRequiredOption_NamesItWithItsValueName()
    {
        Assert.Equal("Opção obrigatória ausente: --job <arquivo>.", UsageErrorOf());
        Assert.Equal("Opção obrigatória ausente: --job <arquivo>.", UsageErrorOf("--verbose", "--margin", "2"));
    }

    [Fact]
    public void Parse_RejectsNullArguments()
    {
        Assert.Throws<ArgumentNullException>(() => CliOptions.Parse(null!, Specs));
        Assert.Throws<ArgumentNullException>(() => CliOptions.Parse([], null!));
    }

    [Fact]
    public void GetRequiredValue_ForAnAbsentOptionOrAFlag_IsAUsageError()
    {
        var options = Parse("--job", "x", "--verbose");

        Assert.Throws<CliUsageException>(() => options.GetRequiredValue("margin"));
        Assert.Throws<CliUsageException>(() => options.GetRequiredValue("verbose"));
    }

    [Fact]
    public void CliOption_RequiresANameAndKnowsWhetherItIsAFlag()
    {
        Assert.ThrowsAny<ArgumentException>(() => new CliOption(string.Empty, "descrição"));
        Assert.ThrowsAny<ArgumentException>(() => new CliOption(null!, "descrição"));

        Assert.True(new CliOption("flag", "d").IsFlag);
        Assert.False(new CliOption("valor", "d", "v").IsFlag);
        Assert.False(new CliOption("valor", "d", "v").Required);
        Assert.True(new CliOption("valor", "d", "v", required: true).Required);
    }

    // ───────────────────────────── GetInt32 ─────────────────────────────

    [Fact]
    public void GetInt32_ReturnsTheDefaultWhenAbsentAndTheValueWhenInRange()
    {
        var absent = Parse("--job", "x");
        Assert.Equal(7, absent.GetInt32("margin", 7, 0, 10));

        Assert.Equal(4, Parse("--job", "x", "--margin", "4").GetInt32("margin", 7, 0, 10));
        Assert.Equal(0, Parse("--job", "x", "--margin", "0").GetInt32("margin", 7, 0, 10)); // limites inclusivos
        Assert.Equal(10, Parse("--job", "x", "--margin", "10").GetInt32("margin", 7, 0, 10));
        Assert.Equal(-3, Parse("--job", "x", "--margin", "-3").GetInt32("margin", 7, -5, 5));
        Assert.Equal(3, Parse("--job", "x", "--margin", "+3").GetInt32("margin", 7, -5, 5));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData("1,5")]
    [InlineData("1e3")]
    [InlineData(" 5")]
    [InlineData("5 ")]
    [InlineData("0x10")]
    [InlineData("11")]
    [InlineData("-1")]
    [InlineData("99999999999")]
    public void GetInt32_InvalidOrOutOfRangeValues_AreUsageErrorsThatShowTheTextAndTheRange(string text)
    {
        var options = Parse("--job", "x", "--margin=" + text);

        var ex = Assert.Throws<CliUsageException>(() => options.GetInt32("margin", 7, 0, 10));

        Assert.Contains("--margin", ex.Message, StringComparison.Ordinal);
        Assert.Contains("entre 0 e 10", ex.Message, StringComparison.Ordinal);
        Assert.Contains($"'{text}'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void GetInt32_IgnoresTheCurrentCulture()
    {
        var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        odd.NumberFormat.NegativeSign = "~";
        odd.NumberFormat.PositiveSign = "!";

        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = odd;

            Assert.Equal(-5, Parse("--job", "x", "--margin", "-5").GetInt32("margin", 0, -10, 10));
            Assert.Equal(5, Parse("--job", "x", "--margin", "+5").GetInt32("margin", 0, -10, 10));
            Assert.Throws<CliUsageException>(() => Parse("--job", "x", "--margin", "~5").GetInt32("margin", 0, -10, 10));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    // ───────────────────────────── FormatUsage ─────────────────────────────

    [Fact]
    public void FormatUsage_ShowsSyntaxSummaryAndAlignedOptionTable()
    {
        var text = CliOptions.FormatUsage("pack", "Empacota um atlas.", Specs).Replace("\r\n", "\n", StringComparison.Ordinal);

        const string expected =
            "Uso: AlphaKids.AtlasPacker pack --job <arquivo> [--margin <n>] [--verbose] [--out <pasta>]\n"
            + "\n"
            + "Empacota um atlas.\n"
            + "\n"
            + "Opções:\n"
            + "  --job <arquivo>  Arquivo do job.\n"
            + "  --margin <n>     Margem em pixels.\n"
            + "  --verbose        Mostra detalhes.\n"
            + "  --out <pasta>    Pasta de saída.";
        Assert.Equal(expected, text);
    }

    [Fact]
    public void FormatUsage_WithoutOptions_HasNoOptionsSection()
    {
        var text = CliOptions.FormatUsage("validate", "Valida.", []).Replace("\r\n", "\n", StringComparison.Ordinal);

        Assert.Equal("Uso: AlphaKids.AtlasPacker validate\n\nValida.", text);
    }

    [Fact]
    public void FormatUsage_ValidatesArguments()
    {
        Assert.ThrowsAny<ArgumentException>(() => CliOptions.FormatUsage(string.Empty, "x", Specs));
        Assert.ThrowsAny<ArgumentException>(() => CliOptions.FormatUsage(null!, "x", Specs));
        Assert.Throws<ArgumentNullException>(() => CliOptions.FormatUsage("pack", "x", null!));
    }
}
