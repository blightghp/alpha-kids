using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace AlphaKids.Infrastructure.Updates;

/// <summary>
/// Versão SemVer 2.0 (<c>Major.Minor.Patch[-pré][+build]</c>) com a precedência do §11 da especificação:
/// <c>0.4.0-alpha.2 &lt; 0.4.0-alpha.10 &lt; 0.4.0-beta.1 &lt; 0.4.0-rc.1 &lt; 0.4.0</c>. Metadados de build
/// (<c>+sha</c>) são descartados na leitura. Imutável.
/// </summary>
public sealed record SemanticVersion : IComparable<SemanticVersion>
{
    private const int MaxTextLength = 128;
    private const int MaxPrereleaseLength = 64;

    private SemanticVersion(int major, int minor, int patch, string prerelease)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Prerelease = prerelease;
    }

    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }

    /// <summary>Identificadores de pré-lançamento (ex.: <c>alpha.1</c>); vazio numa versão estável.</summary>
    public string Prerelease { get; }

    public bool IsPrerelease => Prerelease.Length > 0;

    /// <summary>Núcleo numérico, sem o sufixo de pré-lançamento.</summary>
    public Version Core => new(Major, Minor, Patch);

    /// <summary>
    /// Interpreta textos como <c>v0.4.0-alpha.1</c>, <c>0.4.0-alpha.1+3f2a9c</c> ou <c>2.1.3</c>. Aceita de 2 a 4
    /// partes numéricas (a quarta, de revisão, é ignorada). Nunca lança.
    /// </summary>
    public static bool TryParse(string? raw, [NotNullWhen(true)] out SemanticVersion? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var text = raw.Trim();
        if (text.Length > MaxTextLength)
            return false;
        if (text[0] is 'v' or 'V')
            text = text[1..];

        var cut = text.IndexOfAny(['+', ' ']);
        if (cut >= 0)
            text = text[..cut];

        var prerelease = string.Empty;
        var dash = text.IndexOf('-');
        if (dash >= 0)
        {
            prerelease = text[(dash + 1)..];
            text = text[..dash];
            if (!IsValidPrerelease(prerelease))
                return false;
        }

        var parts = text.Split('.');
        if (parts.Length is < 2 or > 4)
            return false;

        if (!TryPart(parts[0], 999, out var major) || !TryPart(parts[1], 999, out var minor))
            return false;

        var patch = 0;
        if (parts.Length >= 3 && !TryPart(parts[2], 9999, out patch))
            return false;

        version = new SemanticVersion(major, minor, patch, prerelease);
        return true;
    }

    public int CompareTo(SemanticVersion? other)
    {
        if (other is null)
            return 1;

        var core = Major.CompareTo(other.Major);
        if (core == 0)
            core = Minor.CompareTo(other.Minor);
        if (core == 0)
            core = Patch.CompareTo(other.Patch);
        return core != 0 ? core : ComparePrerelease(Prerelease, other.Prerelease);
    }

    public static bool operator <(SemanticVersion left, SemanticVersion right) => Compare(left, right) < 0;
    public static bool operator >(SemanticVersion left, SemanticVersion right) => Compare(left, right) > 0;
    public static bool operator <=(SemanticVersion left, SemanticVersion right) => Compare(left, right) <= 0;
    public static bool operator >=(SemanticVersion left, SemanticVersion right) => Compare(left, right) >= 0;

    public override string ToString()
    {
        var core = string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Patch}");
        return IsPrerelease ? core + "-" + Prerelease : core;
    }

    private static int Compare(SemanticVersion? left, SemanticVersion? right) =>
        left is null ? (right is null ? 0 : -1) : left.CompareTo(right);

    private static bool TryPart(string text, int max, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value <= max;

    private static bool IsValidPrerelease(string prerelease)
    {
        if (prerelease.Length is 0 or > MaxPrereleaseLength)
            return false;

        foreach (var identifier in prerelease.Split('.'))
        {
            if (identifier.Length == 0)
                return false;

            foreach (var c in identifier)
            {
                if (!char.IsAsciiLetterOrDigit(c) && c != '-')
                    return false;
            }
        }

        return true;
    }

    // SemVer 2.0 §11: sem pré-lançamento vale mais; identificadores numéricos comparam como número e perdem para os
    // alfanuméricos; com prefixo igual, quem tem mais identificadores vale mais.
    private static int ComparePrerelease(string left, string right)
    {
        if (string.Equals(left, right, StringComparison.Ordinal))
            return 0;
        if (left.Length == 0)
            return 1;
        if (right.Length == 0)
            return -1;

        var a = left.Split('.');
        var b = right.Split('.');
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            var aNumeric = IsNumeric(a[i]);
            var bNumeric = IsNumeric(b[i]);
            int order;
            if (aNumeric && bNumeric)
            {
                var x = a[i].TrimStart('0');
                var y = b[i].TrimStart('0');
                order = x.Length != y.Length ? x.Length.CompareTo(y.Length) : string.CompareOrdinal(x, y);
            }
            else if (aNumeric != bNumeric)
            {
                order = aNumeric ? -1 : 1;
            }
            else
            {
                order = string.CompareOrdinal(a[i], b[i]);
            }

            if (order != 0)
                return Math.Sign(order);
        }

        return a.Length.CompareTo(b.Length);
    }

    private static bool IsNumeric(string identifier)
    {
        foreach (var c in identifier)
        {
            if (!char.IsAsciiDigit(c))
                return false;
        }

        return true;
    }
}
