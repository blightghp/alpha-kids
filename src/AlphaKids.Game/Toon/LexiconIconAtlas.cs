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
        // 52 chaves canônicas de ArtKeys.Words (48 novas aquarelas do depósito + 4 recortes Lote 6)
        ["abacaxi"] = "lex_word_abacaxi",
        ["abelha"] = "lex_word_abelha",
        ["arara"] = "lex_word_arara",
        ["banana"] = "lex_word_banana",
        ["bola"] = "lex_word_bola",
        ["boneca"] = "lex_word_boneca",
        ["boto"] = "lex_word_boto",
        ["caju"] = "lex_word_caju",
        ["carro"] = "lex_word_carro",
        ["casa"] = "lex_word_casa",
        ["chave"] = "lex_word_chave",
        ["chuva"] = "lex_word_chuva",
        ["coco"] = "lex_word_coco",
        ["dado"] = "lex_word_dado",
        ["elefante"] = "lex_word_elefante",
        ["estrela"] = "lex_word_estrela",
        ["faca"] = "lex_word_faca",
        ["flor"] = "lex_word_flor",
        ["foca"] = "lex_word_foca",
        ["fogueira"] = "lex_word_fogueira",
        ["gato"] = "lex_word_gato",
        ["hipopotamo"] = "lex_word_hipopotamo",
        ["ilha"] = "lex_word_ilha",
        ["jacare"] = "lex_word_jacare",
        ["leite"] = "lex_word_leite",
        ["lua"] = "lex_word_lua",
        ["macaco"] = "lex_word_macaco",
        ["mala"] = "lex_word_mala",
        ["milho"] = "lex_word_milho",
        ["navio"] = "lex_word_navio",
        ["ninho"] = "lex_word_ninho",
        ["onca"] = "lex_word_onca",
        ["ovo"] = "lex_word_ovo",
        ["pao"] = "lex_word_pao",
        ["pato"] = "lex_word_pato",
        ["peixe"] = "lex_word_peixe",
        ["peteca"] = "lex_word_peteca",
        ["pipa"] = "lex_word_pipa",
        ["pipoca"] = "lex_word_pipoca",
        ["prato"] = "lex_word_prato",
        ["queijo"] = "lex_word_queijo",
        ["rato"] = "lex_word_rato",
        ["sapo"] = "lex_word_sapo",
        ["sol"] = "lex_word_sol",
        ["suco"] = "lex_word_suco",
        ["tatu"] = "lex_word_tatu",
        ["trem"] = "lex_word_trem",
        ["tucano"] = "lex_word_tucano",
        ["uva"] = "lex_word_uva",
        ["vaca"] = "lex_word_vaca",
        ["xicara"] = "lex_word_xicara",
        ["zebra"] = "lex_word_zebra",

        // 71 ilustrações adicionais em aquarela do catálogo `docs/toons/imagens minijogos`
        // (29 palavras já existentes em Lexicon.Words + 42 vocábulos e cartões expressivos extras)
        ["agua"] = "lex_word_agua",
        ["ah"] = "lex_word_ah",
        ["ai"] = "lex_word_ai",
        ["aranha"] = "lex_word_aranha",
        ["arvore"] = "lex_word_arvore",
        ["barco"] = "lex_word_barco",
        ["bigode"] = "lex_word_bigode",
        ["boca"] = "lex_word_boca",
        ["boi"] = "lex_word_boi",
        ["bone"] = "lex_word_bone",
        ["braco"] = "lex_word_braco",
        ["cabelo"] = "lex_word_cabelo",
        ["cachorro_cao"] = "lex_word_cachorro_cao",
        ["cadeira"] = "lex_word_cadeira",
        ["cafe"] = "lex_word_cafe",
        ["calca"] = "lex_word_calca",
        ["camisa"] = "lex_word_camisa",
        ["camiseta"] = "lex_word_camiseta",
        ["cavalo"] = "lex_word_cavalo",
        ["chapeu"] = "lex_word_chapeu",
        ["chinelo"] = "lex_word_chinelo",
        ["colher"] = "lex_word_colher",
        ["dedo"] = "lex_word_dedo",
        ["dente"] = "lex_word_dente",
        ["escada"] = "lex_word_escada",
        ["escudo"] = "lex_word_escudo",
        ["espada"] = "lex_word_espada",
        ["fazenda"] = "lex_word_fazenda",
        ["formiga"] = "lex_word_formiga",
        ["galinha"] = "lex_word_galinha",
        ["galo"] = "lex_word_galo",
        ["garfo"] = "lex_word_garfo",
        ["gorro"] = "lex_word_gorro",
        ["hahahaha"] = "lex_word_hahahaha",
        ["inseto"] = "lex_word_inseto",
        ["jaqueta"] = "lex_word_jaqueta",
        ["lago"] = "lex_word_lago",
        ["leao"] = "lex_word_leao",
        ["leitao"] = "lex_word_leitao",
        ["livro"] = "lex_word_livro",
        ["lula"] = "lex_word_lula",
        ["luva"] = "lex_word_luva",
        ["mao"] = "lex_word_mao",
        ["marreco"] = "lex_word_marreco",
        ["mato"] = "lex_word_mato",
        ["meia"] = "lex_word_meia",
        ["mel"] = "lex_word_mel",
        ["menina"] = "lex_word_menina",
        ["menino"] = "lex_word_menino",
        ["mesa"] = "lex_word_mesa",
        ["mula"] = "lex_word_mula",
        ["nariz"] = "lex_word_nariz",
        ["nuvem"] = "lex_word_nuvem",
        ["oi"] = "lex_word_oi",
        ["olho"] = "lex_word_olho",
        ["orelha"] = "lex_word_orelha",
        ["pao_de_queijo"] = "lex_word_pao_de_queijo",
        ["passaro"] = "lex_word_passaro",
        ["pata"] = "lex_word_pata",
        ["pe"] = "lex_word_pe",
        ["perna"] = "lex_word_perna",
        ["planta"] = "lex_word_planta",
        ["porco"] = "lex_word_porco",
        ["sapato"] = "lex_word_sapato",
        ["sshhh"] = "lex_word_sshhh",
        ["tenis"] = "lex_word_tenis",
        ["tigre"] = "lex_word_tigre",
        ["tubarao"] = "lex_word_tubarao",
        ["ui"] = "lex_word_ui",
        ["vaso"] = "lex_word_vaso",
        ["xale"] = "lex_word_xale",

        // Aliases ortográficos pt-BR (0 B/quadro na consulta, sem alocar strings em runtime)
        ["cachorro"] = "lex_word_cachorro_cao",
        ["cao"] = "lex_word_cachorro_cao",
        ["cão"] = "lex_word_cachorro_cao",
        ["café"] = "lex_word_cafe",
        ["chapéu"] = "lex_word_chapeu",
        ["onça"] = "lex_word_onca",
        ["xícara"] = "lex_word_xicara",
        ["jacaré"] = "lex_word_jacare",
        ["hipopótamo"] = "lex_word_hipopotamo",
        ["pão"] = "lex_word_pao",
        ["pão de queijo"] = "lex_word_pao_de_queijo",
        ["pao-de-queijo"] = "lex_word_pao_de_queijo",
        ["braço"] = "lex_word_braco",
        ["calça"] = "lex_word_calca",
        ["mão"] = "lex_word_mao",
        ["leão"] = "lex_word_leao",
        ["pássaro"] = "lex_word_passaro",
        ["tênis"] = "lex_word_tenis",
        ["pé"] = "lex_word_pe",
        ["boné"] = "lex_word_bone",
        ["água"] = "lex_word_agua",
        ["árvore"] = "lex_word_arvore",
        ["árvores"] = "lex_word_arvore",
        ["tubarão"] = "lex_word_tubarao",
        ["leitão"] = "lex_word_leitao",
        ["ãh"] = "lex_word_ah",
        ["flores"] = "lex_word_flor",
        ["estrelas"] = "lex_word_estrela",
    };

    /// <summary>Total de chaves canônicas de <see cref="Domain.Art.ArtKeys.Words"/> cobertas (52/52).</summary>
    public const int CanonicalArtKeysWordCount = 52;

    /// <summary>Total de ilustrações únicas de palavras disponíveis no atlas <c>lexicon_icons</c> (123).</summary>
    public const int TotalIllustratedWordCount = 123;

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
    private long _overBudgetResidentBytes = -1L;

    public LexiconIconAtlas(ToonAtlasLibrary atlases)
    {
        _atlases = atlases ?? throw new ArgumentNullException(nameof(atlases));
    }

    /// <summary>Total de palavras canônicas de <c>ArtKeys.Words</c> com pictograma catalogado no atlas <c>lexicon_icons</c>.</summary>
    public static int CatalogedWordCount => CanonicalArtKeysWordCount;

    /// <summary>
    /// Resolve a melhor chave de imagem para uma palavra sem alocar strings: preserva <paramref name="imageKey"/>
    /// quando definido e, se nulo, aproveita qualquer ilustração adicional disponível em <c>lexicon_icons</c>
    /// para <paramref name="fallbackWord"/> (ex.: <c>CAVALO</c>, <c>CHAPÉU</c>, <c>CACHORRO</c>, <c>LIVRO</c>).
    /// </summary>
    public string? ResolveWordKey(string? imageKey, string? fallbackWord)
    {
        if (!string.IsNullOrWhiteSpace(imageKey))
            return imageKey;

        return HasWord(fallbackWord) ? fallbackWord : null;
    }

    /// <summary>Verdadeiro quando o atlas <c>lexicon_icons</c> está residente e utilizável.</summary>
    public bool IsAvailable => _atlas is { IsDisposed: false };

    /// <summary>Garante residência do atlas sem E/S repetida nem alocações em regime estacionário.</summary>
    public void Prepare(GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var levelChanged = (_loadTried || _overBudgetResidentBytes >= 0L)
            && (profile.Level != _loadedLevel || MathF.Abs(profile.ToonAtlasScale - _loadedScale) >= 0.01f);
        if (_atlas is { IsDisposed: false } && !levelChanged
            && _atlases.TryGetAtlas(ContextName, out var current) && ReferenceEquals(current, _atlas))
        {
            return;
        }

        if (_loadTried && !levelChanged && _atlas is null)
            return;

        // Evita loop de E/S 60 FPS sob OverBudget persistente: só tenta novamente se o perfil mudar ou VRAM for liberada
        if (_overBudgetResidentBytes >= 0L && !levelChanged && _atlases.ResidentBytes >= _overBudgetResidentBytes)
            return;

        _loadedLevel = profile.Level;
        _loadedScale = profile.ToonAtlasScale;
        _overBudgetResidentBytes = -1L;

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
        if (result.Status == ToonAtlasLoadStatus.OverBudget)
        {
            _overBudgetResidentBytes = _atlases.ResidentBytes;
            _loadTried = false;
            return;
        }

        _loadTried = result.Status is ToonAtlasLoadStatus.NotFound or ToonAtlasLoadStatus.Invalid;
    }

    /// <summary>Descarrega o atlas <c>lexicon_icons</c> da biblioteca.</summary>
    public void Release()
    {
        _atlases.Unload(ContextName);
        _atlas = null;
        _loadTried = false;
        _overBudgetResidentBytes = -1L;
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
