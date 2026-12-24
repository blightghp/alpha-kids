using System.Reflection;

namespace AlphaKids.Domain.Common;

/// <summary>
/// Single source of truth for the Alpha Kids semantic version (ADR-0015 / Stage P-01).
/// Always derived from assembly metadata compiled from <c>Directory.Build.props</c>
/// with zero duplicated hardcoded version strings across projects or installer scripts.
/// </summary>
public static class AppVersionInfo
{
    public static string Current { get; } = ResolveVersion(typeof(AppVersionInfo).Assembly);

    /// <summary>Product label shown to families, e.g. <c>v0.4.0-alpha.1 (Alpha)</c> (cached: 0 B per frame).</summary>
    public static string DisplayLabel { get; } = FormatDisplayLabel(Current);

    /// <summary><c>v{version}</c> plus the maturity stage of its pre-release tag; a stable version gets no suffix.</summary>
    public static string FormatDisplayLabel(string version)
    {
        ArgumentNullException.ThrowIfNull(version);
        var dash = version.IndexOf('-');
        var tag = dash >= 0 ? version[(dash + 1)..] : string.Empty;
        var stage = tag.StartsWith("alpha", StringComparison.OrdinalIgnoreCase) ? " (Alpha)"
            : tag.StartsWith("beta", StringComparison.OrdinalIgnoreCase) ? " (Beta)"
            : tag.StartsWith("rc", StringComparison.OrdinalIgnoreCase) ? " (Release Candidate)"
            : string.Empty;
        return "v" + version + stage;
    }

    /// <summary>
    /// Resolves the clean semantic version from <paramref name="assembly"/>: the informational version without build
    /// metadata, keeping the pre-release tag (<c>0.4.0-alpha.1</c>).
    /// </summary>
    public static string ResolveVersion(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        var info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            var plusIdx = info.IndexOf('+');
            var clean = (plusIdx >= 0 ? info[..plusIdx] : info).Trim();
            if (clean.Length > 0)
                return clean;
        }

        var v = assembly.GetName().Version;
        return v is not null
            ? $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}"
            : "0.0.0";
    }
}
