using System.Globalization;
using System.Runtime.InteropServices;
using AlphaKids.Domain.Graphics;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Detector seguro de suporte de GPU à compressão <b>BC7</b> (<c>GL_ARB_texture_compression_bptc</c> ou
/// núcleo OpenGL ≥ 4.2), com fallback automático e transparente para PNG RGBA8 sem perdas em drivers legados,
/// modo headless ou perfil <see cref="GraphicsQualityLevel.Low"/> (Micro-Fase A.2 / T-GDD §2.2).
/// Zero blocos <c>unsafe</c>.
/// </summary>
public static class GpuCompressionSupport
{
    public const string BptcExtensionName = "GL_ARB_texture_compression_bptc";
    private const uint GlVersion = 0x1F02;
    private const uint GlExtensions = 0x1F03;

    /// <summary>Avaliação pura e determinística a partir das strings <c>GL_VERSION</c> e <c>GL_EXTENSIONS</c>.</summary>
    public static bool SupportsBptc(string? glVersion, string? glExtensions)
    {
        if (!string.IsNullOrWhiteSpace(glExtensions)
            && glExtensions.Contains(BptcExtensionName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return TryParseGlMajorMinor(glVersion, out var major, out var minor)
            && (major > 4 || (major == 4 && minor >= 2));
    }

    /// <summary>
    /// Decide se uma página do atlas deve usar o sidecar BC7 (<c>.bc7.dds</c>) para o perfil de qualidade ativo.
    /// No perfil <see cref="GraphicsQualityLevel.Low"/> (<see cref="TextureCompressionPreference.Rgba8Only"/>) ou sem suporte BPTC,
    /// devolve <c>false</c> e o runtime carrega o PNG RGBA8 sem perdas.
    /// </summary>
    public static bool ShouldPreferBc7ForProfile(GraphicsQualityProfile profile, bool bptcSupported)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return bptcSupported && profile.Compression != TextureCompressionPreference.Rgba8Only;
    }

    /// <summary>Consulta o contexto OpenGL ativo (devolve <c>false</c> com segurança sem janela ou fora do Windows).</summary>
    public static bool DetectFromActiveGlContext()
    {
        if (!OperatingSystem.IsWindows() || !Raylib.IsWindowReady())
            return false;

        try
        {
            var version = TryReadGlString(GlVersion);
            var extensions = TryReadGlString(GlExtensions);
            return SupportsBptc(version, extensions);
        }
        catch
        {
            return false;
        }
    }

    internal static bool TryParseGlMajorMinor(string? glVersion, out int major, out int minor)
    {
        major = 0;
        minor = 0;
        if (string.IsNullOrWhiteSpace(glVersion))
            return false;

        var span = glVersion.AsSpan().Trim();
        var dot = span.IndexOf('.');
        if (dot <= 0 || dot + 1 >= span.Length)
            return false;

        // Encontra os dígitos imediatamente antes e depois do primeiro ponto (tolera prefixos como "OpenGL ES 3.2").
        var majStart = dot - 1;
        while (majStart > 0 && char.IsAsciiDigit(span[majStart - 1]))
            majStart--;

        var minEnd = dot + 1;
        while (minEnd < span.Length && char.IsAsciiDigit(span[minEnd]))
            minEnd++;

        if (minEnd == dot + 1)
            return false;

        return int.TryParse(span[majStart..dot], NumberStyles.None, CultureInfo.InvariantCulture, out major)
            && int.TryParse(span[(dot + 1)..minEnd], NumberStyles.None, CultureInfo.InvariantCulture, out minor);
    }

    private static string TryReadGlString(uint name)
    {
        var ptr = GlGetString(name);
        return ptr == IntPtr.Zero ? string.Empty : (Marshal.PtrToStringAnsi(ptr) ?? string.Empty);
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("opengl32.dll", EntryPoint = "glGetString")]
    private static extern IntPtr GlGetString(uint name);
}
