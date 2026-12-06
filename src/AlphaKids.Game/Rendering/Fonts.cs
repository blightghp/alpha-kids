using System.Reflection;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Loads typography assets (preferring embedded resources so single-file executables are 100% self-contained,
/// with filesystem fallback):
/// - <b>Lexend</b> (Regular &amp; SemiBold, OFL): dyslexia-friendly font for all reading targets &amp; UI copy.
/// - <b>Fredoka</b> (SemiBold &amp; Bold, OFL): playful rounded display font for the ALPHA KIDS logo &amp; headings.
/// </summary>
public static class Fonts
{
    public static Font Regular { get; private set; }
    public static Font Bold { get; private set; }
    public static Font Display { get; private set; }
    public static Font DisplaySemi { get; private set; }

    private static bool _loadedCustomRegular;
    private static bool _loadedCustomBold;
    private static bool _loadedCustomDisplay;
    private static bool _loadedCustomDisplaySemi;

    public static void Load(bool ecoMode = false)
    {
        var codepoints = BuildPortugueseCodepoints();
        var bodyPx = ecoMode ? 64 : 96;
        var displayPx = ecoMode ? 80 : 112;

        if (TryLoadFont("Lexend-Regular.ttf", bodyPx, codepoints, out var reg))
        {
            Regular = reg;
            _loadedCustomRegular = true;
        }
        else
        {
            Regular = Raylib.GetFontDefault();
        }

        if (TryLoadFont("Lexend-SemiBold.ttf", bodyPx, codepoints, out var bold))
        {
            Bold = bold;
            _loadedCustomBold = true;
        }
        else
        {
            Bold = Regular;
        }

        if (TryLoadFont("Fredoka-Bold.ttf", displayPx, codepoints, out var disp))
        {
            Display = disp;
            _loadedCustomDisplay = true;
        }
        else
        {
            Display = Bold;
        }

        if (TryLoadFont("Fredoka-SemiBold.ttf", bodyPx, codepoints, out var dispSemi))
        {
            DisplaySemi = dispSemi;
            _loadedCustomDisplaySemi = true;
        }
        else
        {
            DisplaySemi = Display;
        }
    }

    public static void Unload()
    {
        if (_loadedCustomDisplaySemi) Raylib.UnloadFont(DisplaySemi);
        if (_loadedCustomDisplay) Raylib.UnloadFont(Display);
        if (_loadedCustomBold) Raylib.UnloadFont(Bold);
        if (_loadedCustomRegular) Raylib.UnloadFont(Regular);
        _loadedCustomDisplaySemi = false;
        _loadedCustomDisplay = false;
        _loadedCustomBold = false;
        _loadedCustomRegular = false;
    }

    private static bool TryLoadFont(string fileName, int fontSize, int[] codepoints, out Font font)
    {
        // 1. Try embedded resource first (guarantees 100% reliability in single-file published executables)
        var bytes = ReadEmbeddedBytes($"AlphaKids.Assets.Fonts.{fileName}");
        if (bytes is { Length: > 0 })
        {
            font = Raylib.LoadFontFromMemory(".ttf", bytes, fontSize, codepoints, codepoints.Length);
            ApplyTrilinearMipmaps(ref font);
            return font.GlyphCount > 0;
        }

        // 2. Fallback to Assets/Fonts on disk
        var diskPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", fileName);
        if (File.Exists(diskPath))
        {
            font = Raylib.LoadFontEx(diskPath, fontSize, codepoints, codepoints.Length);
            ApplyTrilinearMipmaps(ref font);
            return font.GlyphCount > 0;
        }

        font = default;
        return false;
    }

    private static void ApplyTrilinearMipmaps(ref Font font)
    {
        var tex = font.Texture;
        Raylib.GenTextureMipmaps(ref tex);
        Raylib.SetTextureFilter(tex, TextureFilter.Trilinear);
        font.Texture = tex;
    }

    internal static byte[]? ReadEmbeddedBytes(string resourceName)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream(resourceName);
        if (stream is null) return null;
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>Returns the bundled Unicode codepoint table (ASCII + Latin-1 pt-BR + punctuation + U+2192 right arrow).</summary>
    public static int[] BuildPortugueseCodepoints()
    {
        var list = new List<int>(256);
        for (var c = 0x20; c <= 0x7E; c++) list.Add(c);   // ASCII
        for (var c = 0xA0; c <= 0xFF; c++) list.Add(c);   // Latin-1 (ÁÀÂÃÉÊÍÓÔÕÚÇ, áàâãéêíóôõúç, º, ª, etc.)
        list.AddRange([0x2013, 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2026, 0x2192]); // dashes, quotes, bullet, ellipsis, →
        return [.. list];
    }
}
