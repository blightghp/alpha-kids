namespace AlphaKids.Game.Tests;

/// <summary>
/// Testes que precisam da arte privada local (ignorada pelo git). Sem os arquivos eles aparecem como "ignorados" no
/// resultado; nunca passam em silêncio.
/// </summary>
internal static class PrivateArt
{
    public static string? SkipReason(IEnumerable<string> assetPaths)
    {
        var missing = assetPaths.FirstOrDefault(
            path => !File.Exists(Path.Combine(AppContext.BaseDirectory, "Assets", path)));
        return missing is null ? null : $"arte privada ausente: {missing}";
    }

    public static string? SkipReasonInRepository(IEnumerable<string> repositoryPaths)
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
        return missing is null ? null : $"arte privada ausente: {missing}";
    }
}

/// <summary><c>[Fact]</c> que exige os arquivos dados (relativos a <c>Assets/</c> na saída dos testes).</summary>
public sealed class PrivateArtFactAttribute : FactAttribute
{
    public PrivateArtFactAttribute(params string[] assetPaths) => Skip = PrivateArt.SkipReason(assetPaths);
}

/// <summary><c>[Theory]</c> que exige os arquivos dados (relativos a <c>Assets/</c> na saída dos testes).</summary>
public sealed class PrivateArtTheoryAttribute : TheoryAttribute
{
    public PrivateArtTheoryAttribute(params string[] assetPaths) => Skip = PrivateArt.SkipReason(assetPaths);
}

/// <summary><c>[Fact]</c> que exige arquivos privados do repositório (<c>art/</c>, <c>assets/art/</c>, atlas).</summary>
public sealed class PrivateRepoFactAttribute : FactAttribute
{
    public PrivateRepoFactAttribute(params string[] repositoryPaths) =>
        Skip = PrivateArt.SkipReasonInRepository(repositoryPaths);
}

/// <summary><c>[Theory]</c> que exige arquivos privados do repositório (<c>art/</c>, <c>assets/art/</c>, atlas).</summary>
public sealed class PrivateRepoTheoryAttribute : TheoryAttribute
{
    public PrivateRepoTheoryAttribute(params string[] repositoryPaths) =>
        Skip = PrivateArt.SkipReasonInRepository(repositoryPaths);
}
