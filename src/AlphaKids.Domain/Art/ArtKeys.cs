namespace AlphaKids.Domain.Art;

/// <summary>
/// Canonical picture keys shared by the lexicon (Squad Brain) and the procedural icon library (Squad Art).
/// Every key listed here MUST be drawable by <c>AlphaKids.Game.Art.IconLibrary</c>.
/// Lexicon entries may only reference keys from this class.
/// </summary>
public static class ArtKeys
{
    /// <summary>Pictures for words (key = word in lowercase ASCII, no accents).</summary>
    public static readonly IReadOnlyList<string> Words =
    [
        "abacaxi", "abelha", "arara", "banana", "bola", "boneca", "boto", "caju", "carro", "casa",
        "chave", "chuva", "coco", "dado", "elefante", "estrela", "faca", "flor", "foca", "fogueira",
        "gato", "hipopotamo", "ilha", "jacare", "leite", "lua", "macaco", "mala", "milho", "navio",
        "ninho", "onca", "ovo", "pao", "pato", "peixe", "peteca", "pipa", "pipoca", "prato",
        "queijo", "rato", "sapo", "sol", "suco", "tatu", "trem", "tucano", "uva", "vaca",
        "xicara", "zebra",
    ];

    /// <summary>Avatars a child can pick when creating a profile.</summary>
    public static readonly IReadOnlyList<string> Avatars =
    [
        "avatar_arara", "avatar_tucano", "avatar_onca", "avatar_boto",
        "avatar_mico", "avatar_tatu", "avatar_capivara", "avatar_jabuti",
    ];

    public static bool IsWordPicture(string? key) => key is not null && Words.Contains(key);
}
