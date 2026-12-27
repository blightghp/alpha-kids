using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Literacy;
using AlphaKids.Game.Core;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Camada ilustrada de pictogramas do léxico e medalhões de categoria dos 42 cartões neuroeducativos
/// sobre o atlas compacto <c>lexicon_icons</c> (Lote 8 Pré-v1.0).
/// Aloca <b>0 B/quadro</b> em regime estacionário e recua peça a peça para <c>WordIconsPart1/2</c> em clones
/// sem arte privada ou em palavras ainda sem recorte ilustrado.
/// </summary>
public sealed class LexiconIconAtlas
{
    public const string ContextName = "lexicon_icons";

    private static readonly Dictionary<string, string> WordRegionIds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["abacaxi"] = "lex_word_abacaxi",
        ["arara"] = "lex_word_arara",
        ["banana"] = "lex_word_banana",
        ["bola"] = "lex_word_bola",
        ["boto"] = "lex_word_boto",
        ["caju"] = "lex_word_caju",
        ["casa"] = "lex_word_casa",
        ["coco"] = "lex_word_coco",
        ["dado"] = "lex_word_dado",
        ["estrela"] = "lex_word_estrela",
        ["flor"] = "lex_word_flor",
        ["fogueira"] = "lex_word_fogueira",
        ["gato"] = "lex_word_gato",
        ["ilha"] = "lex_word_ilha",
        ["lua"] = "lex_word_lua",
        ["macaco"] = "lex_word_macaco",
        ["mala"] = "lex_word_mala",
        ["navio"] = "lex_word_navio",
        ["onca"] = "lex_word_onca",
        ["pao"] = "lex_word_pao",
        ["pato"] = "lex_word_pato",
        ["peixe"] = "lex_word_peixe",
        ["peteca"] = "lex_word_peteca",
        ["pipa"] = "lex_word_pipa",
        ["queijo"] = "lex_word_queijo",
        ["sapo"] = "lex_word_sapo",
        ["sol"] = "lex_word_sol",
        ["tatu"] = "lex_word_tatu",
        ["trem"] = "lex_word_trem",
        ["tucano"] = "lex_word_tucano",
    };

    private static readonly string[] CategoryRegionIds =
    [
        "lex_cat_cerebro",       // InsightCategory.CerebroLeitor = 0
        "lex_cat_aprendizagem",  // InsightCategory.CienciaDaAprendizagem = 1
        "lex_cat_afetividade",   // InsightCategory.LeituraEAfetividade = 2
        "lex_cat_historia",      // InsightCategory.HistoriaDaLeitura = 3
        "lex_cat_dislexia",      // InsightCategory.Dislexia = 4
        "lex_cat_dica",          // InsightCategory.DicaAlfabetizacao = 5
    ];

    private readonly ToonAtlasLibrary _atlases;
    private ToonAtlas? _atlas;
    private bool _loadTried;
    private GraphicsQualityLevel _loadedLevel;
    private float _loadedScale;

    public LexiconIconAtlas(ToonAtlasLibrary atlases)
    {
        _atlases = atlases ?? throw new ArgumentNullException(nameof(atlases));
    }

    /// <summary>Total de palavras com pictograma ilustrado catalogado no atlas <c>lexicon_icons</c>.</summary>
    public static int CatalogedWordCount => WordRegionIds.Count;

    /// <summary>Verdadeiro quando o atlas <c>lexicon_icons</c> está residente e utilizável.</summary>
    public bool IsAvailable => _atlas is { IsDisposed: false };

    /// <summary>Garante residência do atlas sem E/S repetida nem alocações em regime estacionário.</summary>
    public void Prepare(GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var levelChanged = _loadTried && (profile.Level != _loadedLevel || MathF.Abs(profile.ToonAtlasScale - _loadedScale) >= 0.01f);
        if (_atlas is { IsDisposed: false } && !levelChanged
            && _atlases.TryGetAtlas(ContextName, out var current) && ReferenceEquals(current, _atlas))
        {
            return;
        }

        if (_loadTried && !levelChanged && _atlas is null)
            return;

        _loadedLevel = profile.Level;
        _loadedScale = profile.ToonAtlasScale;

        if (!levelChanged && _atlases.TryGetAtlas(ContextName, out var resident) && !resident.IsDisposed)
        {
            _atlas = resident;
            _loadTried = true;
            return;
        }

        if (!File.Exists(Path.Combine(_atlases.AtlasDirectory, ContextName + ".atlas.json")))
        {
            _atlas = null;
            _loadTried = true;
            return;
        }

        var toon = profile.ToToonRenderProfile();
        var result = _atlases.Load(ContextName, toon, profile.WorldRenderScale);
        if (result.IsLoaded && _atlases.TryGetAtlas(ContextName, out var loaded))
        {
            _atlas = loaded;
            _loadTried = true;
            return;
        }

        _atlas = null;
        // Não trava permanentemente em OverBudget transitório; só fixa em ausência/invalidez do arquivo
        _loadTried = result.Status is ToonAtlasLoadStatus.NotFound or ToonAtlasLoadStatus.Invalid;
    }

    /// <summary>Descarrega o atlas <c>lexicon_icons</c> da biblioteca.</summary>
    public void Release()
    {
        _atlases.Unload(ContextName);
        _atlas = null;
        _loadTried = false;
    }

    /// <summary>Indica se a palavra possui região ilustrada pronta no atlas residente (0 B alocados).</summary>
    public bool HasWord(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) || _atlas is not { IsDisposed: false } atlas)
            return false;

        return WordRegionIds.TryGetValue(key, out var regionId) && atlas.TryGetRegion(regionId, out _);
    }

    /// <summary>Indica se a categoria dos cartões educativos possui medalhão ilustrado pronto.</summary>
    public bool HasCategory(InsightCategory category)
    {
        if (_atlas is not { IsDisposed: false } atlas)
            return false;

        var idx = (int)category;
        return idx >= 0 && idx < CategoryRegionIds.Length && atlas.TryGetRegion(CategoryRegionIds[idx], out _);
    }

    /// <summary>
    /// Desenha o pictograma ilustrado da palavra centralizado em <paramref name="center"/> com lado <paramref name="size"/>.
    /// Retorna <c>false</c> quando a arte não está presente (permitindo fallback vetorial peça a peça).
    /// </summary>
    public bool TryDrawWord(string? key, Vector2 center, float size, float alpha = 1f, float rotationDeg = 0f)
    {
        if (string.IsNullOrWhiteSpace(key) || size <= 1f || alpha <= 0.01f)
            return false;

        if (!WordRegionIds.TryGetValue(key, out var regionId))
            return false;

        return TryDrawRegion(regionId, center, size, alpha, rotationDeg);
    }

    /// <summary>Desenha o medalhão ilustrado da categoria dos cartões neuroeducativos de carregamento.</summary>
    public bool TryDrawCategory(InsightCategory category, Vector2 center, float size, float alpha = 1f, float rotationDeg = 0f)
    {
        var idx = (int)category;
        if (idx < 0 || idx >= CategoryRegionIds.Length || size <= 1f || alpha <= 0.01f)
            return false;

        return TryDrawRegion(CategoryRegionIds[idx], center, size, alpha, rotationDeg);
    }

    private bool TryDrawRegion(string regionId, Vector2 center, float size, float alpha, float rotationDeg)
    {
        if (_atlas is not { IsDisposed: false } atlas
            || !atlas.TryGetRegion(regionId, out var region))
        {
            return false;
        }

        if (!Raylib.IsWindowReady())
            return true;

        if (!atlas.TryGetPageTexture(atlas.GetPage(region), out var tex))
            return false;

        var src = atlas.GetSourceRect(region);
        var half = size * 0.5f;
        Raylib.DrawTexturePro(
            tex,
            src,
            new Rectangle(center.X, center.Y, size, size),
            new Vector2(half, half),
            rotationDeg,
            new Color((byte)255, (byte)255, (byte)255, (byte)(Math.Clamp(alpha, 0f, 1f) * 255f)));
        return true;
    }
}
