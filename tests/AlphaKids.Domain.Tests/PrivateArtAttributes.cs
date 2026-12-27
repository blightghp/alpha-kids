namespace AlphaKids.Domain.Tests;

/// <summary>
/// Atributos xUnit para testes que dependem de ativos privados locais (<c>docs/toons/</c>, <c>art/</c>, <c>assets/</c>).
/// Em clones públicos sem arte privada, os testes reportam <c>SKIP</c> explícito em vez de retornar cedo em silêncio.
/// </summary>
internal static class PrivateRepoAssets
{
    public static string? SkipReason(IEnumerable<string> repositoryPaths)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "AlphaKids.sln")))
            root = root.Parent;
        if (root is null)
            return "raiz do repositório não encontrada";

        var missing = repositoryPaths.FirstOrDefault(path =>
        {
            var full = Path.Combine(root.FullName, path);
            return !File.Exists(full) && !Directory.Exists(full);
        });
        return missing is null ? null : $"acervo privado ausente: {missing}";
    }
}

public sealed class PrivateArtFactAttribute : FactAttribute
{
    public PrivateArtFactAttribute(params string[] repositoryPaths) =>
        Skip = PrivateRepoAssets.SkipReason(repositoryPaths);
}

public sealed class PrivateArtTheoryAttribute : TheoryAttribute
{
    public PrivateArtTheoryAttribute(params string[] repositoryPaths) =>
        Skip = PrivateRepoAssets.SkipReason(repositoryPaths);
}
