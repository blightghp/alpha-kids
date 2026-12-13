using System.Text;

namespace AlphaKids.AtlasPacker;

/// <summary>
/// Falha de validação com uma lista de problemas (job inválido, PNGs ausentes ou com tamanho errado, atlas inválido). Vira código de
/// saída 2 (é um <see cref="IOException"/>, que o despachante já trata); a mensagem traz a manchete e um problema por linha (no máximo <see cref="MaxListed"/>; o excedente vira uma linha-resumo).
/// </summary>
internal sealed class PackProblemsException : IOException
{
    /// <summary>Máximo de problemas listados na mensagem.</summary>
    public const int MaxListed = 30;

    public PackProblemsException(string headline, IReadOnlyList<string> problems)
        : base(Format(headline, problems))
    {
        Problems = problems;
    }

    /// <summary>Todos os problemas encontrados (a mensagem lista só os primeiros).</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>Formata a manchete seguida de um problema por linha, com o resumo do excedente.</summary>
    public static string Format(string headline, IReadOnlyList<string> problems)
    {
        var text = new StringBuilder(headline);
        var listed = Math.Min(problems.Count, MaxListed);
        for (var i = 0; i < listed; i++)
            text.Append("\n  - ").Append(problems[i]);

        if (problems.Count > listed)
            text.Append("\n  - … e mais ").Append(problems.Count - listed).Append(" problema(s).");

        return text.ToString();
    }
}
