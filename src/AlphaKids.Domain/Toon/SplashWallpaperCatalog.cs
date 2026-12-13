using AlphaKids.Domain.Worlds;

namespace AlphaKids.Domain.Toon;

/// <summary>Identificador canônico dos 6 modelos de wallpaper animado da Tela Inicial (PR-PAISAGEM-1…6).</summary>
public enum SplashWallpaperId
{
    Ilha1Praia = 1,
    Ilha2Floresta = 2,
    Ilha3Arraial = 3,
    Ilha4Rio = 4,
    Ilha5Folclore = 5,
    Ilha6Torre = 6,
}

/// <summary>Tipo de iluminação focal da paisagem de título (escalonável nos 4 perfis).</summary>
public enum SplashFocalLightKind
{
    /// <summary>Ilha 1: Feixe pulsante rotativo do Farol das Vogais.</summary>
    LighthouseBeam = 0,

    /// <summary>Ilha 2: Raios de sol crepusculares atravessando a copa da Samaúma.</summary>
    CanopySunShafts = 1,

    /// <summary>Ilha 3: Fogueira central crepitando + luzes piscantes do Coreto e lanternas.</summary>
    BonfireAndLanterns = 2,

    /// <summary>Ilha 4: Lampiões quentes das palafitas/deque refletidos no rio dourado.</summary>
    RiverLanternGlow = 3,

    /// <summary>Ilha 5: Pôr do sol sobre o moinho d'água + vaga-lumes dourados.</summary>
    SunsetAndFireflies = 4,

    /// <summary>Ilha 6: Farol musical no topo da Torre Cifra-Cinza emitindo anéis sonoros.</summary>
    TowerSoundRings = 5,
}

/// <summary>Paleta medida diretamente da prancha <c>PR-PAISAGEM-1…6</c> (RGB 24 bits sem preto puro).</summary>
public sealed record SplashWallpaperPalette(
    uint SkyTop,
    uint SkyMid,
    uint SkyHorizon,
    uint SunOrMoon,
    uint CloudLight,
    uint CloudShadow,
    uint WaterDeep,
    uint WaterShallow,
    uint WaterFoam,
    uint LandPrimary,
    uint LandAccent,
    uint BeamGlow,
    uint InkOutline);

/// <summary>
/// Especificação determinística de um wallpaper animado em 4 camadas parallax para a Tela Inicial
/// (Micro-Fase B.1 / T-GDD §2.1).
/// </summary>
public sealed record SplashWallpaperSpec(
    SplashWallpaperId Id,
    int IslandNumber,
    WorldTheme? WorldTheme,
    string BoardId,
    string DisplayNamePtBr,
    string ShortLabelPtBr,
    string AtlasFxContext,
    bool IsPostCampaignUnlock,
    SplashFocalLightKind FocalLight,
    float LightOriginX,
    float LightOriginY,
    float SunOrMoonX,
    float SunOrMoonY,
    string HostDisplayName,
    string HostGreetingPtBr,
    IReadOnlyList<string> FloatingGlyphs,
    SplashWallpaperPalette Palette);

/// <summary>
/// Catálogo canônico dos 6 wallpapers animados em 4 camadas parallax (<c>PR-PAISAGEM-1…6</c>),
/// mantendo rastreabilidade direta com <see cref="ToonBoardRegistry"/> e fatores canônicos de profundidade.
/// </summary>
public static class SplashWallpaperCatalog
{
    /// <summary>Fator de parallax da Camada 1 — Fundo (céu, sol/lua, horizonte).</summary>
    public const float Layer1SkyFactor = 0.08f;

    /// <summary>Fator de parallax da Camada 2 — Meio-Fundo (farol/torre/coreto/palafitas/veleiros).</summary>
    public const float Layer2MidBgFactor = 0.25f;

    /// <summary>Fator de parallax da Camada 3 — Plano Médio (píer, ondas em loop, bote, caranguejo/fogueira/Pipoca).</summary>
    public const float Layer3MidgroundFactor = 0.55f;

    /// <summary>Fator de parallax da Camada 4 — Primeiro Plano &amp; FX (coqueiros, Tico na placa, notas e brisa FlowField2D).</summary>
    public const float Layer4ForegroundFactor = 1.00f;

    /// <summary>Os 4 fatores canônicos em ordem crescente de profundidade.</summary>
    public static readonly IReadOnlyList<float> CanonicalLayerFactors =
    [
        Layer1SkyFactor,
        Layer2MidBgFactor,
        Layer3MidgroundFactor,
        Layer4ForegroundFactor,
    ];

    /// <summary>Contexto de atlas empacotado de FX/props dos wallpapers animados.</summary>
    public const string SplashFxAtlasContext = "splash_fx";

    private static readonly SplashWallpaperSpec[] Specs =
    [
        new(
            Id: SplashWallpaperId.Ilha1Praia,
            IslandNumber: 1,
            WorldTheme: Worlds.WorldTheme.Praia,
            BoardId: "PR-PAISAGEM-1",
            DisplayNamePtBr: "Ilha 1 — Praia das Vogais",
            ShortLabelPtBr: "Praia",
            AtlasFxContext: SplashFxAtlasContext,
            IsPostCampaignUnlock: false,
            FocalLight: SplashFocalLightKind.LighthouseBeam,
            LightOriginX: 318f,
            LightOriginY: 162f,
            SunOrMoonX: 525f,
            SunOrMoonY: 325f,
            HostDisplayName: "Tico Tucano",
            HostGreetingPtBr: "Oi! Eu sou o Tico Tucano! O Farol das Vogais está aceso esperando você!",
            FloatingGlyphs: ["A", "E", "I", "O", "U"],
            Palette: new SplashWallpaperPalette(
                SkyTop: 0x8EB8D8u,
                SkyMid: 0xF7C99Bu,
                SkyHorizon: 0xFFE9A8u,
                SunOrMoon: 0xFFF7C9u,
                CloudLight: 0xFFE6C4u,
                CloudShadow: 0xC6A2B8u,
                WaterDeep: 0x3D8FA0u,
                WaterShallow: 0x6EC1C2u,
                WaterFoam: 0xFFF7E4u,
                LandPrimary: 0xEED09Cu,
                LandAccent: 0xC97D4Bu,
                BeamGlow: 0xFFF2AAu,
                InkOutline: ToonPaletteTokens.Ink.Rgb)),

        new(
            Id: SplashWallpaperId.Ilha2Floresta,
            IslandNumber: 2,
            WorldTheme: Worlds.WorldTheme.Floresta,
            BoardId: "PR-PAISAGEM-2",
            DisplayNamePtBr: "Ilha 2 — Floresta Amazônica",
            ShortLabelPtBr: "Floresta",
            AtlasFxContext: SplashFxAtlasContext,
            IsPostCampaignUnlock: false,
            FocalLight: SplashFocalLightKind.CanopySunShafts,
            LightOriginX: 292f,
            LightOriginY: 132f,
            SunOrMoonX: 350f,
            SunOrMoonY: 168f,
            HostDisplayName: "Lalá",
            HostGreetingPtBr: "Oi! Eu sou a Lalá, a arara-azul! Vamos ouvir os sons da Floresta Amazônica!",
            FloatingGlyphs: ["B", "P", "M", "L", "S"],
            Palette: new SplashWallpaperPalette(
                SkyTop: 0x9CC8C2u,
                SkyMid: 0xEBD4A0u,
                SkyHorizon: 0xFFF0B5u,
                SunOrMoon: 0xFFF8CFu,
                CloudLight: 0xFFF0CEu,
                CloudShadow: 0xC8B7A2u,
                WaterDeep: 0x4E8E88u,
                WaterShallow: 0x7EB5A8u,
                WaterFoam: 0xEBF6E8u,
                LandPrimary: 0x5E8B42u,
                LandAccent: 0x7A5334u,
                BeamGlow: 0xFFEFA6u,
                InkOutline: ToonPaletteTokens.Ink.Rgb)),

        new(
            Id: SplashWallpaperId.Ilha3Arraial,
            IslandNumber: 3,
            WorldTheme: Worlds.WorldTheme.Arraial,
            BoardId: "PR-PAISAGEM-3",
            DisplayNamePtBr: "Ilha 3 — Arraial Junino",
            ShortLabelPtBr: "Arraial",
            AtlasFxContext: SplashFxAtlasContext,
            IsPostCampaignUnlock: false,
            FocalLight: SplashFocalLightKind.BonfireAndLanterns,
            LightOriginX: 640f,
            LightOriginY: 515f,
            SunOrMoonX: 230f,
            SunOrMoonY: 130f,
            HostDisplayName: "Dona Capivara",
            HostGreetingPtBr: "Chegue mais! Eu sou a Dona Capivara! Minha sanfona toca o forró das sílabas!",
            FloatingGlyphs: ["CH", "NH", "LH", "SS", "RR"],
            Palette: new SplashWallpaperPalette(
                SkyTop: 0x43487Au,
                SkyMid: 0x8F637Eu,
                SkyHorizon: 0xE79B6Cu,
                SunOrMoon: 0xFFF2C2u,
                CloudLight: 0xE89D7Eu,
                CloudShadow: 0x5C4E78u,
                WaterDeep: 0x6B4A38u,
                WaterShallow: 0xC99864u,
                WaterFoam: 0xFFD98Cu,
                LandPrimary: 0xD9A970u,
                LandAccent: 0xA85F39u,
                BeamGlow: 0xFFC55Cu,
                InkOutline: ToonPaletteTokens.Ink.Rgb)),

        new(
            Id: SplashWallpaperId.Ilha4Rio,
            IslandNumber: 4,
            WorldTheme: Worlds.WorldTheme.Rio,
            BoardId: "PR-PAISAGEM-4",
            DisplayNamePtBr: "Ilha 4 — Rio dos Botos",
            ShortLabelPtBr: "Rio",
            AtlasFxContext: SplashFxAtlasContext,
            IsPostCampaignUnlock: false,
            FocalLight: SplashFocalLightKind.RiverLanternGlow,
            LightOriginX: 1030f,
            LightOriginY: 560f,
            SunOrMoonX: 760f,
            SunOrMoonY: 255f,
            HostDisplayName: "Pipoca",
            HostGreetingPtBr: "Tchibum! Eu sou o Pipoca, o boto-rosa! Vamos mergulhar nos sons nasais!",
            FloatingGlyphs: ["AN", "EM", "IN", "ON", "UN"],
            Palette: new SplashWallpaperPalette(
                SkyTop: 0x8D88A8u,
                SkyMid: 0xE9A572u,
                SkyHorizon: 0xFFE394u,
                SunOrMoon: 0xFFF7C9u,
                CloudLight: 0xF7B882u,
                CloudShadow: 0x9E7E94u,
                WaterDeep: 0x6C7A8Cu,
                WaterShallow: 0xD8A88Cu,
                WaterFoam: 0xFFF1D4u,
                LandPrimary: 0x7A5739u,
                LandAccent: 0x5B7B44u,
                BeamGlow: 0xFFDC7Cu,
                InkOutline: ToonPaletteTokens.Ink.Rgb)),

        new(
            Id: SplashWallpaperId.Ilha5Folclore,
            IslandNumber: 5,
            WorldTheme: Worlds.WorldTheme.Folclore,
            BoardId: "PR-PAISAGEM-5",
            DisplayNamePtBr: "Ilha 5 — Sítio do Folclore",
            ShortLabelPtBr: "Folclore",
            AtlasFxContext: SplashFxAtlasContext,
            IsPostCampaignUnlock: false,
            FocalLight: SplashFocalLightKind.SunsetAndFireflies,
            LightOriginX: 430f,
            LightOriginY: 270f,
            SunOrMoonX: 430f,
            SunOrMoonY: 270f,
            HostDisplayName: "Saci",
            HostGreetingPtBr: "Fiu-fiu! Eu sou o Saci do Sítio do Folclore! Vem descobrir palavras mágicas!",
            FloatingGlyphs: ["BR", "CR", "FL", "GR", "TR"],
            Palette: new SplashWallpaperPalette(
                SkyTop: 0x6D72A6u,
                SkyMid: 0xD6968Eu,
                SkyHorizon: 0xFFE296u,
                SunOrMoon: 0xFFF6C2u,
                CloudLight: 0xF5B98Bu,
                CloudShadow: 0x8E7A9Cu,
                WaterDeep: 0x5A97B5u,
                WaterShallow: 0x8EC3D6u,
                WaterFoam: 0xF7F8EEu,
                LandPrimary: 0x89A64Cu,
                LandAccent: 0xB87E46u,
                BeamGlow: 0xFFE88Eu,
                InkOutline: ToonPaletteTokens.Ink.Rgb)),

        new(
            Id: SplashWallpaperId.Ilha6Torre,
            IslandNumber: 6,
            WorldTheme: null,
            BoardId: "PR-PAISAGEM-6",
            DisplayNamePtBr: "Ilha 6 — A Torre Cifra-Cinza",
            ShortLabelPtBr: "Torre",
            AtlasFxContext: SplashFxAtlasContext,
            IsPostCampaignUnlock: true,
            FocalLight: SplashFocalLightKind.TowerSoundRings,
            LightOriginX: 778f,
            LightOriginY: 165f,
            SunOrMoonX: 472f,
            SunOrMoonY: 138f,
            HostDisplayName: "Kauê e Kari",
            HostGreetingPtBr: "Bem-vindo à Torre Musical! A harmonia das letras voltou a brilhar em toda Pindorama!",
            FloatingGlyphs: ["A", "E", "I", "O", "U", "CH", "AN"],
            Palette: new SplashWallpaperPalette(
                SkyTop: 0x2F3968u,
                SkyMid: 0x6B5A84u,
                SkyHorizon: 0xE8A774u,
                SunOrMoon: 0xF4F2D4u,
                CloudLight: 0xC68C8Cu,
                CloudShadow: 0x45466Eu,
                WaterDeep: 0x49788Cu,
                WaterShallow: 0x8BC4CCu,
                WaterFoam: 0xEAF8FAu,
                LandPrimary: 0x6C6668u,
                LandAccent: 0x9C7242u,
                BeamGlow: 0xFFEE96u,
                InkOutline: ToonPaletteTokens.Ink.Rgb)),
    ];

    /// <summary>Todos os 6 wallpapers canônicos (Ilha 1 a Ilha 6).</summary>
    public static IReadOnlyList<SplashWallpaperSpec> All => Specs;

    public static SplashWallpaperSpec ForId(SplashWallpaperId id) =>
        Specs[Math.Clamp((int)id - 1, 0, Specs.Length - 1)];

    public static SplashWallpaperSpec ForTheme(WorldTheme theme) => theme switch
    {
        WorldTheme.Praia => Specs[0],
        WorldTheme.Floresta => Specs[1],
        WorldTheme.Arraial => Specs[2],
        WorldTheme.Rio => Specs[3],
        WorldTheme.Folclore => Specs[4],
        _ => Specs[0],
    };

    /// <summary>Avança ciclicamente para o próximo wallpaper disponível (inclui Ilha 6 quando desbloqueada).</summary>
    public static SplashWallpaperId Next(SplashWallpaperId current, bool includeIsland6)
    {
        var max = includeIsland6 ? 6 : 5;
        var next = ((int)current % max) + 1;
        return (SplashWallpaperId)next;
    }
}
