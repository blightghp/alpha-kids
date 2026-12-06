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
/// Canonical catalog of natural pt-BR voice personas calibrated for Alpha Kids v2.2 (Stage P-02).
/// Uses natural 1.00x base speaking rate and zero artificial pitch-shifting (1.00x / 0%) on distinct
/// voices so narration sounds clear, warm, and free of metallic vocoder artifacts.
/// Only personas backed by a genuinely distinct underlying voice are surfaced in the UI.
/// </summary>
public static class VoicePersonaCatalog
{
    public static readonly IReadOnlyList<VoicePersonaDescriptor> All =
    [
        new(
            Persona: VoicePersona.LalaJovem,
            DisplayName: "Lalá — Jovem Alegre",
            ShortName: "Lalá",
            Tagline: "Feminina clara e alegre",
            Description: "Voz leve, articulada e natural — perfeita para brincar e descobrir letras!",
            PreferMaleBaseVoice: false,
            BaseSpeakingRate: 1.00f,
            PitchMultiplier: 1.00f,
            PitchPercent: 0,
            PresenceFreqHz: 2850f,
            PresenceGainDb: 1.2f,
            WarmthFreqHz: 280f,
            WarmthGainDb: 0.7f,
            DeHarshGainDb: -1.5f,
            PreviewPhrase: "Oi! Eu sou a Lalá! Vamos explorar as ilhas e descobrir novas palavras juntos?",
            AccentColorHex: 0x1E6FD9),
        new(
            Persona: VoicePersona.LucasJovem,
            DisplayName: "Lucas — Amigo Curioso",
            ShortName: "Lucas",
            Tagline: "Masculina clara e encorajadora",
            Description: "Voz simpática, fluida e acolhedora — como um amigo de aventuras!",
            PreferMaleBaseVoice: true,
            BaseSpeakingRate: 1.00f,
            PitchMultiplier: 1.00f,
            PitchPercent: 0,
            PresenceFreqHz: 2200f,
            PresenceGainDb: 1.1f,
            WarmthFreqHz: 240f,
            WarmthGainDb: 0.8f,
            DeHarshGainDb: -1.3f,
            PreviewPhrase: "Oi! Eu sou o Lucas! Cada letra que aprendemos abre um novo caminho de aventura!",
            AccentColorHex: 0x3DBE6B),
        new(
            Persona: VoicePersona.BiaSuave,
            DisplayName: "Bia — Contadora Suave",
            ShortName: "Bia",
            Tagline: "Feminina serena e expressiva",
            Description: "Voz natural, macia e articulada — ideal para histórias e leitura tranquila.",
            PreferMaleBaseVoice: false,
            BaseSpeakingRate: 1.00f,
            PitchMultiplier: 1.00f,
            PitchPercent: 0,
            PresenceFreqHz: 2100f,
            PresenceGainDb: 0.9f,
            WarmthFreqHz: 300f,
            WarmthGainDb: 1.0f,
            DeHarshGainDb: -1.8f,
            PreviewPhrase: "Olá! Eu sou a Bia. Vamos ler com calma, no seu tempo, aproveitando cada história!",
            AccentColorHex: 0x8E6CEF),
    ];

    public static VoicePersonaDescriptor Get(VoicePersona persona) =>
        All.FirstOrDefault(v => v.Persona == persona) ?? All[0];

    public static VoicePersona Next(VoicePersona current) =>
        Next(current, [VoicePersona.LalaJovem, VoicePersona.LucasJovem, VoicePersona.BiaSuave]);

    /// <summary>Cycles cleanly across only the genuinely distinct available voices on this PC.</summary>
    public static VoicePersona Next(VoicePersona current, IReadOnlyList<VoicePersona>? distinctAvailable)
    {
        if (distinctAvailable is null || distinctAvailable.Count == 0)
            return VoicePersona.LalaJovem;

        if (distinctAvailable.Count == 1)
            return distinctAvailable[0];

        for (var i = 0; i < distinctAvailable.Count; i++)
        {
            if (distinctAvailable[i] == current)
                return distinctAvailable[(i + 1) % distinctAvailable.Count];
        }

        return distinctAvailable[0];
    }

    /// <summary>
    /// Computes the natural continuous speaking-rate multiplier calibrated for clear pt-BR literacy:
    /// Slow = 0.88x, Normal = 1.00x (exact natural human cadence), Fast = 1.12x.
    /// </summary>
    public static float ComputeEffectiveRate(VoicePersona persona, SpeechSpeed speed)
    {
        var desc = Get(persona);
        var mult = speed switch
        {
            SpeechSpeed.Slow => 0.88f,    // Calm & clear (0.88x) for early decoding & digraph review
            SpeechSpeed.Normal => 1.00f,  // Exact natural human pace (1.00x)
            SpeechSpeed.Fast => 1.12f,    // Lively & crisp (1.12x) for fluent readers
            _ => 1.00f,
        };

        return Math.Clamp(desc.BaseSpeakingRate * mult, 0.85f, 1.25f);
    }
}
