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
/// Canonical catalog of the 3 fluent pt-BR voice personas calibrated for Alpha Kids v2.1.
/// Keeps pitch shifts subtle (-1%..+4%) so Windows OneCore (Maria/Daniel) and SAPI5 concatenative
/// voices stay natural, clear, warm and completely free of metallic/chipmunk vocoder artifacts.
/// </summary>
public static class VoicePersonaCatalog
{
    public static readonly IReadOnlyList<VoicePersonaDescriptor> All =
    [
        new(
            Persona: VoicePersona.LalaJovem,
            DisplayName: "Lalá — Jovem Alegre",
            ShortName: "Lalá",
            Tagline: "Feminina jovem, clara e alegre",
            Description: "Voz leve, animada e natural — perfeita para brincar e descobrir letras!",
            PreferMaleBaseVoice: false,
            BaseSpeakingRate: 1.07f,
            PitchMultiplier: 1.04f,
            PitchPercent: 4,
            PresenceFreqHz: 2850f,
            PresenceGainDb: 1.6f,
            WarmthFreqHz: 290f,
            WarmthGainDb: 0.8f,
            DeHarshGainDb: -1.4f,
            PreviewPhrase: "Oi! Eu sou a Lalá! Vamos explorar as ilhas e descobrir novas palavras juntos?",
            AccentColorHex: 0x1E6FD9),
        new(
            Persona: VoicePersona.LucasJovem,
            DisplayName: "Lucas — Amigo Curioso",
            ShortName: "Lucas",
            Tagline: "Masculina clara e encorajadora",
            Description: "Voz simpática, fluida e acolhedora — como um amigo de aventuras!",
            PreferMaleBaseVoice: true,
            BaseSpeakingRate: 1.05f,
            PitchMultiplier: 1.02f,
            PitchPercent: 2,
            PresenceFreqHz: 2200f,
            PresenceGainDb: 1.4f,
            WarmthFreqHz: 240f,
            WarmthGainDb: 1.0f,
            DeHarshGainDb: -1.2f,
            PreviewPhrase: "Oi! Eu sou o Lucas! Cada letra que aprendemos abre um novo caminho de aventura!",
            AccentColorHex: 0x3DBE6B),
        new(
            Persona: VoicePersona.BiaSuave,
            DisplayName: "Bia — Contadora Suave",
            ShortName: "Bia",
            Tagline: "Feminina serena e expressiva",
            Description: "Voz natural, macia e articulada — ideal para histórias e leitura tranquila.",
            PreferMaleBaseVoice: false,
            BaseSpeakingRate: 1.01f,
            PitchMultiplier: 0.99f,
            PitchPercent: -1,
            PresenceFreqHz: 2100f,
            PresenceGainDb: 1.1f,
            WarmthFreqHz: 310f,
            WarmthGainDb: 1.2f,
            DeHarshGainDb: -2.0f,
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
    /// Computes the natural continuous speaking-rate multiplier (calibrated for clear, fluid pt-BR cadence
    /// without robotic speeding or sluggish dragging).
    /// </summary>
    public static float ComputeEffectiveRate(VoicePersona persona, SpeechSpeed speed)
    {
        var desc = Get(persona);
        var mult = speed switch
        {
            SpeechSpeed.Slow => 0.88f,    // Calm & clear (~0.89x - 0.94x), never dragged
            SpeechSpeed.Normal => 1.00f,  // Natural fluent human pace (~1.01x - 1.07x)
            SpeechSpeed.Fast => 1.13f,    // Lively & crisp (~1.14x - 1.21x)
            _ => 1.00f,
        };

        return Math.Clamp(desc.BaseSpeakingRate * mult, 0.85f, 1.32f);
    }
}
