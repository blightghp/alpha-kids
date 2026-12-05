using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Loads Lexend (OFL) with full Portuguese (Latin-1 + punctuation) glyphs.
/// Rasterised at high resolution (96 px) with mipmaps &amp; bilinear filtering so letters stay crisp at any size.
/// </summary>
public static class Fonts
{
    public static Font Regular { get; private set; }
    public static Font Bold { get; private set; }
    private static bool _loadedCustomRegular;
    private static bool _loadedCustomBold;

    public static void Load()
    {
        var codepoints = BuildPortugueseCodepoints();
        var baseDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts");

        var regPath = Path.Combine(baseDir, "Lexend-Regular.ttf");
        if (File.Exists(regPath))
        {
            Regular = LoadWithMipmaps(regPath, 96, codepoints);
            _loadedCustomRegular = true;
        }
        else
        {
            Regular = Raylib.GetFontDefault();
        }

        var boldPath = Path.Combine(baseDir, "Lexend-SemiBold.ttf");
        if (File.Exists(boldPath))
        {
            Bold = LoadWithMipmaps(boldPath, 96, codepoints);
            _loadedCustomBold = true;
        }
        else
        {
            Bold = Regular;
        }
    }

    public static void Unload()
    {
        if (_loadedCustomBold) Raylib.UnloadFont(Bold);
        if (_loadedCustomRegular) Raylib.UnloadFont(Regular);
        _loadedCustomRegular = false;
        _loadedCustomBold = false;
    }

    private static Font LoadWithMipmaps(string path, int fontSize, int[] codepoints)
    {
        var font = Raylib.LoadFontEx(path, fontSize, codepoints, codepoints.Length);
        var tex = font.Texture;
        Raylib.GenTextureMipmaps(ref tex);
        Raylib.SetTextureFilter(tex, TextureFilter.Trilinear);
        font.Texture = tex;
        return font;
    }

    private static int[] BuildPortugueseCodepoints()
    {
        var list = new List<int>(256);
        for (var c = 0x20; c <= 0x7E; c++) list.Add(c);   // ASCII
        for (var c = 0xA0; c <= 0xFF; c++) list.Add(c);   // Latin-1 (ÁÀÂÃÉÊÍÓÔÕÚÇ, áàâãéêíóôõúç, º, ª, etc.)
        list.AddRange([0x2013, 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2026]); // dashes, quotes, bullet, ellipsis
        return [.. list];
    }
}
