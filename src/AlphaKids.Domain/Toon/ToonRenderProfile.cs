using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Toon;

/// <summary>
/// Tier de renderização do pipeline Toon 2D (ADR-0026). Derivado 1:1 do <see cref="GraphicsQualityTier"/> efetivo,
/// para que a detecção de hardware existente (ADR-0011) continue sendo a única fonte de decisão.
/// </summary>
public enum ToonRenderTier
{
    /// <summary>T0 — Essencial: sem GPU dedicada, iGPU antiga ou renderizador por software.</summary>
    Essential = 0,

    /// <summary>T1 — Padrão: notebook escolar 8 GB com iGPU básica (baseline oficial).</summary>
    Standard = 1,

    /// <summary>T2 — Rico: iGPU moderna ou GPU dedicada de entrada.</summary>
    Rich = 2,

    /// <summary>T3 — Vitrine: GPU dedicada de desempenho (material de demonstração e trailer).</summary>
    Showcase = 3,
}

/// <summary>Orçamentos e recursos visuais de um tier Toon 2D (docs/toon2d/03_MATRIZ_DE_TIERS_E_BENCHMARK.md).</summary>
/// <param name="Tier">Tier.</param>
/// <param name="DisplayName">Nome exibido em Configurações (pt-BR).</param>
/// <param name="AtlasScale">Variante de atlas carregada (1 = 720p, 1.5 = 1080p, 2 = 1440p, 3 = 2160p).</param>
/// <param name="MaxRenderScale">Escala máxima do alvo de render sobre a tela virtual 1280×720.</param>
/// <param name="CharacterFps">Cadência de desenho dos personagens (12 = "em dois", 24 = "em um").</param>
/// <param name="EffectsFps">Cadência dos efeitos (bursts, poeira, brilhos).</param>
/// <param name="ParallaxLayers">Camadas de parallax ativas por cenário.</param>
/// <param name="MaxParticles">Teto de partículas simultâneas.</param>
/// <param name="InkBoil">Contorno "fervendo" (variação sutil de linha a cada passo de animação).</param>
/// <param name="PaperGrain">Textura de papel/guache sobre o cenário (nunca sobre a Zona A).</param>
/// <param name="FilmGrainAndVignette">Grão de película e vinheta (nunca sobre a Zona A).</param>
/// <param name="Lighting2D">Luz 2D (rampas e brilhos por Radiance Cascades 2D).</param>
/// <param name="SecondaryMotion">Movimento secundário físico (penas, lenços, caudas) via XPBD.</param>
/// <param name="ScreenShake">Tremor de câmera em impactos.</param>
/// <param name="MotionAmplitude">Multiplicador global de amplitude de movimento (1 = normal; menor em modo conforto).</param>
/// <param name="DrawCallBudget">Teto de draw calls por quadro.</param>
/// <param name="TextureBudgetMb">Teto de memória de textura residente (MB).</param>
public sealed record ToonRenderProfile(
    ToonRenderTier Tier,
    string DisplayName,
    float AtlasScale,
    float MaxRenderScale,
    int CharacterFps,
    int EffectsFps,
    int ParallaxLayers,
    int MaxParticles,
    bool InkBoil,
    bool PaperGrain,
    bool FilmGrainAndVignette,
    bool Lighting2D,
    bool SecondaryMotion,
    bool ScreenShake,
    float MotionAmplitude,
    int DrawCallBudget,
    int TextureBudgetMb);

/// <summary>Resolução determinística de <see cref="ToonRenderProfile"/> a partir do hardware, do governador de quadros e do modo conforto.</summary>
public static class ToonRenderProfiles
{
    /// <summary>Meta de quadros por segundo em todos os tiers (T0 tolera piso de 30 em renderizador por software).</summary>
    public const int TargetFps = 60;

    /// <summary>Amplitude de movimento no modo conforto (reduz deslocamentos, mantém legibilidade e respostas).</summary>
    public const float ComfortMotionAmplitude = 0.35f;

    /// <summary>Escala ultra-compacta de 50% (Perfil LOW, Micro-Fase A.2).</summary>
    public const float LowHalfScale = 0.5f;

    /// <summary>Variantes de atlas canônicas dos 4 tiers Toon (masters 3× de 720p).</summary>
    public static readonly IReadOnlyList<float> AtlasScales = [1f, 1.5f, 2f, 3f];

    /// <summary>Todas as escalas aceitas pelo empacotador e validador, incluindo a variante opcional 0,5× do Perfil LOW.</summary>
    public static readonly IReadOnlyList<float> SupportedPackScales = [LowHalfScale, 1f, 1.5f, 2f, 3f];

    private static readonly ToonRenderProfile[] Profiles =
    [
        new(ToonRenderTier.Essential, "Essencial", 1f, 1f, 12, 12, 2, 64,
            InkBoil: false, PaperGrain: false, FilmGrainAndVignette: false, Lighting2D: false, SecondaryMotion: false,
            ScreenShake: true, MotionAmplitude: 1f, DrawCallBudget: 120, TextureBudgetMb: 96),
        new(ToonRenderTier.Standard, "Padrão", 1.5f, 1.5f, 12, 24, 3, 200,
            InkBoil: true, PaperGrain: true, FilmGrainAndVignette: false, Lighting2D: false, SecondaryMotion: true,
            ScreenShake: true, MotionAmplitude: 1f, DrawCallBudget: 250, TextureBudgetMb: 192),
        new(ToonRenderTier.Rich, "Rico", 2f, 2f, 24, 24, 5, 600,
            InkBoil: true, PaperGrain: true, FilmGrainAndVignette: true, Lighting2D: true, SecondaryMotion: true,
            ScreenShake: true, MotionAmplitude: 1f, DrawCallBudget: 500, TextureBudgetMb: 384),
        new(ToonRenderTier.Showcase, "Vitrine", 3f, 3f, 24, 24, 6, 1500,
            InkBoil: true, PaperGrain: true, FilmGrainAndVignette: true, Lighting2D: true, SecondaryMotion: true,
            ScreenShake: true, MotionAmplitude: 1f, DrawCallBudget: 900, TextureBudgetMb: 768),
    ];

    public static IReadOnlyList<ToonRenderProfile> All => Profiles;

    public static ToonRenderProfile ForTier(ToonRenderTier tier) =>
        Profiles[Math.Clamp((int)tier, 0, Profiles.Length - 1)];

    /// <summary>Mapeamento 1:1 do tier de qualidade efetivo (Auto ainda não resolvido cai no baseline Padrão).</summary>
    public static ToonRenderTier TierFor(GraphicsQualityTier effectiveTier) => effectiveTier switch
    {
        GraphicsQualityTier.Low => ToonRenderTier.Essential,
        GraphicsQualityTier.Medium => ToonRenderTier.Standard,
        GraphicsQualityTier.High => ToonRenderTier.Rich,
        GraphicsQualityTier.Ultra => ToonRenderTier.Showcase,
        _ => ToonRenderTier.Standard,
    };

    /// <summary>
    /// Resolve o perfil efetivo: tier de hardware → degraus do governador dinâmico (0..4) → modo conforto.
    /// Tipografia, contraste de leitura, latência de entrada e áudio de voz nunca são degradados (invariantes).
    /// </summary>
    public static ToonRenderProfile Resolve(GraphicsQualityTier effectiveTier, int dynamicDownshiftLevel = 0, bool comfortMode = false)
    {
        var profile = ApplyDownshift(ForTier(TierFor(effectiveTier)), dynamicDownshiftLevel);
        return comfortMode ? ApplyComfort(profile) : profile;
    }

    /// <summary>Atalho a partir do conjunto de recursos efetivo já calculado pelo <see cref="HardwareTierAdvisor"/>.</summary>
    public static ToonRenderProfile FromFeatures(GraphicsFeatureSet features, bool comfortMode = false)
    {
        ArgumentNullException.ThrowIfNull(features);
        return Resolve(features.EffectiveTier, features.DynamicDownshiftLevel, comfortMode);
    }

    /// <summary>
    /// Degraus do governador: 1 desliga cosméticos de tela; 2 também corta partículas/parallax e movimento secundário;
    /// 3 desce um tier; 4 força o Essencial.
    /// </summary>
    public static ToonRenderProfile ApplyDownshift(ToonRenderProfile profile, int level)
    {
        ArgumentNullException.ThrowIfNull(profile);
        level = Math.Clamp(level, 0, 4);
        if (level >= 4)
            return ForTier(ToonRenderTier.Essential);
        if (level == 3)
            return ForTier((ToonRenderTier)Math.Max(0, (int)profile.Tier - 1));

        var p = profile;
        if (level >= 1)
            p = p with { FilmGrainAndVignette = false, InkBoil = false };
        if (level >= 2)
        {
            p = p with
            {
                MaxParticles = Math.Max(32, p.MaxParticles / 2),
                ParallaxLayers = Math.Max(2, p.ParallaxLayers - 1),
                SecondaryMotion = false,
                Lighting2D = false,
            };
        }

        return p;
    }

    /// <summary>Modo conforto (sensibilidade visual/vestibular): sem tremor, sem linha fervendo, sem grão; movimento reduzido.</summary>
    public static ToonRenderProfile ApplyComfort(ToonRenderProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile with
        {
            ScreenShake = false,
            InkBoil = false,
            FilmGrainAndVignette = false,
            MotionAmplitude = Math.Min(profile.MotionAmplitude, ComfortMotionAmplitude),
        };
    }
}
