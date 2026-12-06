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

    /// <summary>Resolves the clean <c>Major.Minor.Patch</c> version from <paramref name="assembly"/>.</summary>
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
