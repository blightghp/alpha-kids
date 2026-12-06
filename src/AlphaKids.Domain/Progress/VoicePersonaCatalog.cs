namespace AlphaKids.Domain.Progress;

/// <summary>
/// Pedagogical and acoustic profile for one of the three natural, youthful Brazilian Portuguese voice personas.
/// </summary>
public sealed record VoicePersonaDescriptor(
    VoicePersona Persona,
    string DisplayName,
    string ShortName,
    string Tagline,
    string Description,
    bool PreferMaleBaseVoice,
    float BaseSpeakingRate,
    float PitchMultiplier,
    int PitchPercent,
    float PresenceFreqHz,
    float PresenceGainDb,
    float WarmthFreqHz,
    float WarmthGainDb,
    float DeHarshGainDb,
    string PreviewPhrase,
    uint AccentColorHex);

/// <summary>
/// Canonical catalog of the 3 fluent pt-BR voice personas designed for Alpha Kids v2.0.
/// Calibrated for natural human cadence (eliminating sluggish SAPI defaults).
/// </summary>
public static class VoicePersonaCatalog
{
    public static readonly IReadOnlyList<VoicePersonaDescriptor> All =
    [
        new(
            Persona: VoicePersona.LalaJovem,
            DisplayName: "Lalá — Jovem Alegre",
            ShortName: "Lalá",
            Tagline: "Feminina jovem e vibrante",
            Description: "Voz leve, animada e cristalina — perfeita para brincar e descobrir letras!",
            PreferMaleBaseVoice: false,
            BaseSpeakingRate: 1.17f,
            PitchMultiplier: 1.13f,
            PitchPercent: 13,
            PresenceFreqHz: 2650f,
            PresenceGainDb: 2.8f,
            WarmthFreqHz: 360f,
            WarmthGainDb: 0.4f,
            DeHarshGainDb: -0.8f,
            PreviewPhrase: "Oi! Eu sou a Lalá! Vamos explorar as ilhas e descobrir novas palavras juntos?",
            AccentColorHex: 0x1E6FD9),
        new(
            Persona: VoicePersona.LucasJovem,
            DisplayName: "Lucas — Amigo Curioso",
            ShortName: "Lucas",
            Tagline: "Masculina jovem e energética",
            Description: "Voz simpática, fluida e encorajadora — como um amigo de aventuras!",
            PreferMaleBaseVoice: true,
            BaseSpeakingRate: 1.15f,
            PitchMultiplier: 1.14f,
            PitchPercent: 14,
            PresenceFreqHz: 2350f,
            PresenceGainDb: 2.3f,
            WarmthFreqHz: 420f,
            WarmthGainDb: 1.1f,
            DeHarshGainDb: -0.6f,
            PreviewPhrase: "E aí, explorador! Eu sou o Lucas! Cada letra que a gente aprende abre um novo caminho!",
            AccentColorHex: 0x3DBE6B),
        new(
            Persona: VoicePersona.BiaSuave,
            DisplayName: "Bia — Contadora Fluida",
            ShortName: "Bia",
            Tagline: "Feminina suave e expressiva",
            Description: "Voz natural, serena e articulada — ideal para histórias e leitura tranquila.",
            PreferMaleBaseVoice: false,
            BaseSpeakingRate: 1.10f,
            PitchMultiplier: 1.04f,
            PitchPercent: 4,
            PresenceFreqHz: 1950f,
            PresenceGainDb: 1.6f,
            WarmthFreqHz: 320f,
            WarmthGainDb: 1.0f,
            DeHarshGainDb: -1.8f,
            PreviewPhrase: "Olá! Eu sou a Bia. Vamos ler com calma, no seu tempo, aproveitando cada história!",
            AccentColorHex: 0x8E6CEF),
    ];

    public static VoicePersonaDescriptor Get(VoicePersona persona) =>
        All.FirstOrDefault(v => v.Persona == persona) ?? All[0];

    public static VoicePersona Next(VoicePersona current) => current switch
    {
        VoicePersona.LalaJovem => VoicePersona.LucasJovem,
        VoicePersona.LucasJovem => VoicePersona.BiaSuave,
        _ => VoicePersona.LalaJovem,
    };

    /// <summary>
    /// Computes the natural continuous speaking-rate multiplier (calibrated to avoid dragged speech).
    /// </summary>
    public static float ComputeEffectiveRate(VoicePersona persona, SpeechSpeed speed)
    {
        var desc = Get(persona);
        var mult = speed switch
        {
            SpeechSpeed.Slow => 0.85f,    // Clear & gentle (~0.94x - 1.00x), never dragged
            SpeechSpeed.Normal => 1.00f,  // Natural fluent human pace (~1.10x - 1.17x)
            SpeechSpeed.Fast => 1.15f,    // Lively & snappy (~1.26x - 1.35x)
            _ => 1.00f,
        };

        return Math.Clamp(desc.BaseSpeakingRate * mult, 0.88f, 1.45f);
    }
}
