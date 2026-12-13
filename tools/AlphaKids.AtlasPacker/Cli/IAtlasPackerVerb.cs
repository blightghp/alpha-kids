using System.Reflection;

namespace AlphaKids.AtlasPacker;

/// <summary>
/// Um verbo da linha de comando (<c>pack</c>, <c>validate</c>, <c>bake-spin</c> ...). Toda classe concreta deste assembly que
/// implemente esta interface e tenha construtor sem parâmetros (público ou não) é <b>descoberta automaticamente</b> por
/// <see cref="VerbRegistry"/> — basta criar o arquivo; nenhum cadastro central precisa ser editado.
/// </summary>
internal interface IAtlasPackerVerb
{
    /// <summary>Nome na linha de comando: minúsculas, dígitos e hífen (ex.: <c>pack</c>, <c>bake-spin</c>).</summary>
    string Name { get; }

    /// <summary>Resumo de uma linha, em pt-BR, exibido na lista de verbos da ajuda.</summary>
    string Summary { get; }

    /// <summary>Texto de uso completo do verbo (sintaxe e opções), em pt-BR — exibido por <c>&lt;verbo&gt; --help</c> e depois de erros de uso.</summary>
    string Usage { get; }

    /// <summary>
    /// Executa o verbo com os argumentos que vêm <b>depois</b> do nome. Devolve o código de saída
    /// (<see cref="AtlasPackerCli.ExitOk"/>, <see cref="AtlasPackerCli.ExitUsage"/> ou <see cref="AtlasPackerCli.ExitFailure"/>).
    /// Pode lançar <see cref="CliUsageException"/> (→ 1) ou <see cref="FormatException"/>, <see cref="IOException"/>,
    /// <see cref="UnauthorizedAccessException"/>, <see cref="InvalidDataException"/> (→ 2); o despachante imprime a mensagem.
    /// </summary>
    int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error);
}

/// <summary>Erro de uso da linha de comando (opção desconhecida, valor ausente ...): vira código de saída 1.</summary>
internal sealed class CliUsageException : Exception
{
    public CliUsageException(string message)
        : base(message)
    {
    }
}

/// <summary>Descobre, por reflexão, os verbos implementados no assembly (ordenados por nome, ordinal; nomes únicos).</summary>
internal static class VerbRegistry
{
    public static IReadOnlyList<IAtlasPackerVerb> Discover() => Discover(typeof(VerbRegistry).Assembly);

    public static IReadOnlyList<IAtlasPackerVerb> Discover(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        return FromTypes(assembly.GetTypes());
    }

    /// <summary>
    /// Instancia os tipos que são verbos concretos (abstratos, interfaces e tipos alheios ao contrato são ignorados), ordena por nome
    /// (ordinal) e recusa nomes repetidos.
    /// </summary>
    /// <exception cref="InvalidOperationException">Dois verbos com o mesmo nome.</exception>
    public static IReadOnlyList<IAtlasPackerVerb> FromTypes(IEnumerable<Type> types)
    {
        ArgumentNullException.ThrowIfNull(types);

        var verbs = new List<IAtlasPackerVerb>();
        foreach (var type in types)
        {
            if (type.IsAbstract || type.IsInterface || !typeof(IAtlasPackerVerb).IsAssignableFrom(type))
                continue;

            if (Activator.CreateInstance(type, nonPublic: true) is IAtlasPackerVerb verb)
                verbs.Add(verb);
        }

        verbs.Sort(static (a, b) => string.CompareOrdinal(a.Name, b.Name));
        for (var i = 1; i < verbs.Count; i++)
        {
            if (string.Equals(verbs[i - 1].Name, verbs[i].Name, StringComparison.Ordinal))
                throw new InvalidOperationException($"Verbo duplicado na linha de comando: '{verbs[i].Name}'.");
        }

        return verbs;
    }
}
