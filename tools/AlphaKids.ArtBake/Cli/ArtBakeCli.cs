namespace AlphaKids.ArtBake;

/// <summary>
/// Ponto de entrada testável do baker de arte de exemplo: <c>AlphaKids.ArtBake &lt;verbo&gt; [opções]</c> com os verbos
/// <c>spin</c> (turntable de malha) e <c>glint</c> (brilho procedural). Códigos de saída: <see cref="ExitOk"/> (0),
/// <see cref="ExitUsage"/> (1, erro de uso) e <see cref="ExitFailure"/> (2, falha de validação ou de E/S). Mensagens em pt-BR.
/// </summary>
public static class ArtBakeCli
{
    /// <summary>Nome do programa exibido nas mensagens de uso.</summary>
    public const string ToolName = "AlphaKids.ArtBake";

    /// <summary>Execução concluída com sucesso.</summary>
    public const int ExitOk = 0;

    /// <summary>Erro de uso: verbo ou opções inválidos.</summary>
    public const int ExitUsage = 1;

    /// <summary>Falha de validação, de leitura ou de gravação.</summary>
    public const int ExitFailure = 2;

    private static readonly IBakeVerb[] Verbs = [new GlintVerb(), new SpinVerb(), new SplashVerb()];

    /// <summary>Executa a linha de comando e devolve o código de saída; escreve só em <paramref name="output"/> e <paramref name="error"/>.</summary>
    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if (args.Length == 0)
        {
            error.WriteLine("Erro: nenhum verbo informado.");
            error.WriteLine();
            WriteUsage(error);
            return ExitUsage;
        }

        var first = args[0];
        if (first is "help" or "--help" or "-h" or "/?")
            return RunHelp(args, output, error);

        if (first.StartsWith('-'))
        {
            error.WriteLine($"Erro: opção desconhecida '{first}' (o verbo vem primeiro). Use --help para ver o uso.");
            return ExitUsage;
        }

        var verb = Find(first);
        if (verb is null)
        {
            WriteUnknownVerb(error, first);
            return ExitUsage;
        }

        var rest = new ArraySegment<string>(args, 1, args.Length - 1);
        if (rest.Any(static a => a is "--help" or "-h"))
        {
            output.WriteLine(verb.Usage);
            return ExitOk;
        }

        try
        {
            return verb.Run(rest, output, error);
        }
        catch (BakeUsageException ex)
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

    private static int RunHelp(string[] args, TextWriter output, TextWriter error)
    {
        if (string.Equals(args[0], "help", StringComparison.Ordinal) && args.Length >= 2)
        {
            var verb = Find(args[1]);
            if (verb is null)
            {
                WriteUnknownVerb(error, args[1]);
                return ExitUsage;
            }

            output.WriteLine(verb.Usage);
            return ExitOk;
        }

        WriteUsage(output);
        return ExitOk;
    }

    private static IBakeVerb? Find(string name)
    {
        foreach (var verb in Verbs)
        {
            if (string.Equals(verb.Name, name, StringComparison.Ordinal))
                return verb;
        }

        return null;
    }

    private static void WriteUnknownVerb(TextWriter error, string name)
    {
        error.WriteLine($"Erro: verbo desconhecido '{name}'.");
        error.WriteLine($"Verbos disponíveis: {string.Join(", ", Verbs.Select(static v => v.Name))}.");
        error.WriteLine($"Use '{ToolName} --help' para ver o uso.");
    }

    private static void WriteUsage(TextWriter writer)
    {
        writer.WriteLine($"{ToolName} - baker de arte de exemplo do Toon 2D (rasterizador em software, sem GPU nem pacotes externos).");
        writer.WriteLine();
        writer.WriteLine("Uso:");
        writer.WriteLine($"  {ToolName} <verbo> [opções]");
        writer.WriteLine($"  {ToolName} <verbo> --help");
        writer.WriteLine($"  {ToolName} --help");
        writer.WriteLine();
        writer.WriteLine("Verbos:");
        var width = Verbs.Max(static v => v.Name.Length);
        foreach (var verb in Verbs)
            writer.WriteLine($"  {verb.Name.PadRight(width)}  {verb.Summary}");

        writer.WriteLine();
        writer.WriteLine("Códigos de saída: 0 = sucesso; 1 = erro de uso; 2 = falha de validação ou de leitura/escrita.");
    }
}
