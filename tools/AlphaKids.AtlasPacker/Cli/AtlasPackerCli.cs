namespace AlphaKids.AtlasPacker;

/// <summary>
/// Ponto de entrada testável do empacotador: <c>AlphaKids.AtlasPacker &lt;verbo&gt; [opções]</c>. Códigos de saída:
/// <see cref="ExitOk"/> (0), <see cref="ExitUsage"/> (1, erro de uso) e <see cref="ExitFailure"/> (2, falha de validação ou de E/S).
/// Todas as mensagens são em pt-BR. Os verbos (<c>pack</c>, <c>validate</c>, <c>bake-*</c>) implementam
/// <see cref="IAtlasPackerVerb"/> e são descobertos automaticamente por <see cref="VerbRegistry"/>.
/// </summary>
public static class AtlasPackerCli
{
    /// <summary>Nome do programa exibido nas mensagens de uso.</summary>
    public const string ToolName = "AlphaKids.AtlasPacker";

    /// <summary>Execução concluída com sucesso.</summary>
    public const int ExitOk = 0;

    /// <summary>Erro de uso: verbo ou opções inválidos.</summary>
    public const int ExitUsage = 1;

    /// <summary>Falha de validação, de leitura ou de gravação.</summary>
    public const int ExitFailure = 2;

    private static readonly Lazy<IReadOnlyList<IAtlasPackerVerb>> DiscoveredVerbs = new(static () => VerbRegistry.Discover());

    /// <summary>Executa a linha de comando e devolve o código de saída; escreve só em <paramref name="output"/> e <paramref name="error"/>.</summary>
    public static int Run(string[] args, TextWriter output, TextWriter error) =>
        Run(args, output, error, DiscoveredVerbs.Value);

    /// <summary>Variante com a lista de verbos injetada (testes).</summary>
    internal static int Run(string[] args, TextWriter output, TextWriter error, IReadOnlyList<IAtlasPackerVerb> verbs)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(verbs);

        if (args.Length == 0)
        {
            error.WriteLine("Erro: nenhum verbo informado.");
            error.WriteLine();
            WriteUsage(error, verbs);
            return ExitUsage;
        }

        var first = args[0];
        if (IsHelpWord(first))
            return RunHelp(args, output, error, verbs);

        if (first.StartsWith('-'))
        {
            error.WriteLine($"Erro: opção desconhecida '{first}' (o verbo vem primeiro). Use --help para ver o uso.");
            return ExitUsage;
        }

        var verb = Find(verbs, first);
        if (verb is null)
        {
            WriteUnknownVerb(error, first, verbs);
            return ExitUsage;
        }

        var rest = new ArraySegment<string>(args, 1, args.Length - 1);
        if (rest.Any(IsHelpOption))
        {
            output.WriteLine(verb.Usage);
            return ExitOk;
        }

        try
        {
            return verb.Run(rest, output, error);
        }
        catch (CliUsageException ex)
        {
            error.WriteLine($"Erro de uso: {ex.Message}");
            error.WriteLine($"Use '{ToolName} {verb.Name} --help' para ver as opções.");
            return ExitUsage;
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            error.WriteLine($"Falha: {ex.Message}");
            return ExitFailure;
        }
    }

    private static int RunHelp(string[] args, TextWriter output, TextWriter error, IReadOnlyList<IAtlasPackerVerb> verbs)
    {
        // "help <verbo>" mostra o uso do verbo; qualquer outra forma mostra a ajuda geral.
        if (string.Equals(args[0], "help", StringComparison.Ordinal) && args.Length >= 2)
        {
            var verb = Find(verbs, args[1]);
            if (verb is null)
            {
                WriteUnknownVerb(error, args[1], verbs);
                return ExitUsage;
            }

            output.WriteLine(verb.Usage);
            return ExitOk;
        }

        WriteUsage(output, verbs);
        return ExitOk;
    }

    private static bool IsHelpWord(string arg) =>
        arg is "help" or "--help" or "-h" or "/?";

    private static bool IsHelpOption(string arg) =>
        arg is "--help" or "-h";

    private static IAtlasPackerVerb? Find(IReadOnlyList<IAtlasPackerVerb> verbs, string name)
    {
        foreach (var verb in verbs)
        {
            if (string.Equals(verb.Name, name, StringComparison.Ordinal))
                return verb;
        }

        return null;
    }

    private static void WriteUnknownVerb(TextWriter error, string name, IReadOnlyList<IAtlasPackerVerb> verbs)
    {
        error.WriteLine($"Erro: verbo desconhecido '{name}'.");
        error.WriteLine(verbs.Count == 0
            ? "Nenhum verbo está disponível nesta compilação."
            : $"Verbos disponíveis: {string.Join(", ", verbs.Select(static v => v.Name))}.");
        error.WriteLine($"Use '{ToolName} --help' para ver o uso.");
    }

    private static void WriteUsage(TextWriter writer, IReadOnlyList<IAtlasPackerVerb> verbs)
    {
        writer.WriteLine($"{ToolName} - empacotador de atlas Toon 2D (PNG + JSON), sem dependências externas.");
        writer.WriteLine();
        writer.WriteLine("Uso:");
        writer.WriteLine($"  {ToolName} <verbo> [opções]");
        writer.WriteLine($"  {ToolName} <verbo> --help");
        writer.WriteLine($"  {ToolName} --help");
        writer.WriteLine();
        writer.WriteLine("Verbos:");
        if (verbs.Count == 0)
        {
            writer.WriteLine("  (nenhum verbo disponível nesta compilação)");
        }
        else
        {
            var width = verbs.Max(static v => v.Name.Length);
            foreach (var verb in verbs)
                writer.WriteLine($"  {verb.Name.PadRight(width)}  {verb.Summary}");
        }

        writer.WriteLine();
        writer.WriteLine("Códigos de saída: 0 = sucesso; 1 = erro de uso; 2 = falha de validação ou de leitura/escrita.");
    }
}
