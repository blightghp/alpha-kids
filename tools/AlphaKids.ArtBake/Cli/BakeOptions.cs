using System.Globalization;
using System.Text;

namespace AlphaKids.ArtBake;

/// <summary>Erro de uso da linha de comando (opção desconhecida, valor ausente ...): vira código de saída 1.</summary>
internal sealed class BakeUsageException : Exception
{
    public BakeUsageException(string message)
        : base(message)
    {
    }
}

/// <summary>Declaração de uma opção <c>--nome</c> de um verbo (com valor, ou sinalizador sem valor).</summary>
/// <param name="Name">Nome sem os traços (ex.: <c>job</c> para <c>--job</c>).</param>
/// <param name="Description">Descrição em pt-BR para o texto de uso.</param>
/// <param name="ValueName">Nome do valor no texto de uso; <c>null</c> declara um sinalizador sem valor.</param>
/// <param name="Required">Se verdadeiro, a ausência da opção é um erro de uso.</param>
internal sealed record BakeOption(string Name, string Description, string? ValueName = null, bool Required = false)
{
    /// <summary>Verdadeiro para sinalizadores (sem valor).</summary>
    public bool IsFlag => ValueName is null;
}

/// <summary>
/// Opções já interpretadas de um verbo. Aceita <c>--nome valor</c> e <c>--nome=valor</c>; rejeita opção desconhecida, repetida,
/// valor ausente, valor num sinalizador, argumento solto e opção obrigatória ausente — sempre com <see cref="BakeUsageException"/>
/// (código de saída 1) e mensagem em pt-BR. Números são lidos com a cultura invariante.
/// </summary>
internal sealed class BakeOptions
{
    private readonly Dictionary<string, string?> _values;

    private BakeOptions(Dictionary<string, string?> values)
    {
        _values = values;
    }

    /// <summary>Interpreta <paramref name="args"/> segundo <paramref name="specs"/>.</summary>
    /// <exception cref="BakeUsageException">Qualquer violação das regras acima.</exception>
    public static BakeOptions Parse(IReadOnlyList<string> args, IReadOnlyList<BakeOption> specs)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(specs);

        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal) || arg.Length == 2)
                throw new BakeUsageException($"Argumento inesperado '{arg}': as opções têm a forma --nome valor.");

            var equals = arg.IndexOf('=', StringComparison.Ordinal);
            var name = equals >= 0 ? arg[2..equals] : arg[2..];
            var inlineValue = equals >= 0 ? arg[(equals + 1)..] : null;

            var spec = FindSpec(specs, name) ?? throw new BakeUsageException($"Opção desconhecida: --{name}.");
            if (values.ContainsKey(name))
                throw new BakeUsageException($"Opção repetida: --{name}.");

            if (spec.IsFlag)
            {
                if (inlineValue is not null)
                    throw new BakeUsageException($"A opção --{name} não aceita valor.");

                values[name] = null;
                continue;
            }

            string value;
            if (inlineValue is not null)
            {
                value = inlineValue;
            }
            else
            {
                if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new BakeUsageException($"A opção --{name} requer um valor (<{spec.ValueName}>).");

                value = args[++i];
            }

            if (value.Length == 0)
                throw new BakeUsageException($"A opção --{name} recebeu um valor vazio.");

            values[name] = value;
        }

        foreach (var spec in specs)
        {
            if (spec.Required && !values.ContainsKey(spec.Name))
                throw new BakeUsageException($"Opção obrigatória ausente: --{spec.Name} <{spec.ValueName}>.");
        }

        return new BakeOptions(values);
    }

    /// <summary>Verdadeiro se a opção (ou sinalizador) foi informada.</summary>
    public bool Has(string name) => _values.ContainsKey(name);

    /// <summary>Valor da opção, ou <c>null</c> se ausente (e também para sinalizadores).</summary>
    public string? GetValue(string name) => _values.TryGetValue(name, out var value) ? value : null;

    /// <summary>Valor de uma opção que precisa existir.</summary>
    /// <exception cref="BakeUsageException">A opção não foi informada.</exception>
    public string GetRequiredValue(string name) =>
        GetValue(name) ?? throw new BakeUsageException($"Opção obrigatória ausente: --{name}.");

    /// <summary>Valor inteiro (cultura invariante, sinal opcional) em <c>[min, max]</c>, ou <paramref name="defaultValue"/> se ausente.</summary>
    /// <exception cref="BakeUsageException">Valor que não é inteiro ou fora do intervalo.</exception>
    public int GetInt32(string name, int defaultValue, int min, int max)
    {
        if (GetValue(name) is not { } text)
            return defaultValue;

        if (!int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
            || value < min
            || value > max)
        {
            throw new BakeUsageException($"O valor de --{name} deve ser um inteiro entre {min} e {max} (recebido '{text}').");
        }

        return value;
    }

    /// <summary>Monta o texto de uso padrão de um verbo (sintaxe, resumo e tabela de opções) em pt-BR.</summary>
    public static string FormatUsage(string verb, string summary, IReadOnlyList<BakeOption> specs)
    {
        ArgumentException.ThrowIfNullOrEmpty(verb);
        ArgumentNullException.ThrowIfNull(specs);

        var syntax = new StringBuilder($"Uso: {ArtBakeCli.ToolName} {verb}");
        var labels = new List<string>(specs.Count);
        foreach (var spec in specs)
        {
            var label = spec.IsFlag ? $"--{spec.Name}" : $"--{spec.Name} <{spec.ValueName}>";
            labels.Add(label);
            syntax.Append(' ').Append(spec.Required ? label : $"[{label}]");
        }

        var text = new StringBuilder();
        text.AppendLine(syntax.ToString());
        text.AppendLine();
        text.AppendLine(summary);
        if (specs.Count > 0)
        {
            text.AppendLine();
            text.AppendLine("Opções:");
            var width = labels.Max(static l => l.Length);
            for (var i = 0; i < specs.Count; i++)
                text.AppendLine($"  {labels[i].PadRight(width)}  {specs[i].Description}");
        }

        return text.ToString().TrimEnd();
    }

    private static BakeOption? FindSpec(IReadOnlyList<BakeOption> specs, string name)
    {
        foreach (var spec in specs)
        {
            if (string.Equals(spec.Name, name, StringComparison.Ordinal))
                return spec;
        }

        return null;
    }
}
