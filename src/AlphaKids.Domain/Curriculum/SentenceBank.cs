namespace AlphaKids.Domain.Curriculum;

/// <summary>A short Brazilian Portuguese sentence with a comprehension question and distractors.</summary>
public sealed record SentenceEntry(
    string Sentence,
    string Question,
    string CorrectAnswer,
    string? CorrectImageKey,
    IReadOnlyList<(string Text, string? ImageKey)> Distractors,
    bool IsSimple);

/// <summary>
/// Curated bank of 30 child-friendly Brazilian Portuguese sentences for <c>F.FRASE_SIMPLES</c>
/// and <c>F.COMPREENSAO</c>. Every non-null image key references <see cref="Art.ArtKeys.Words"/>.
/// </summary>
public static class SentenceBank
{
    public static readonly IReadOnlyList<SentenceEntry> All =
    [
        // === F.FRASE_SIMPLES (15 simple 3–4 word sentences) ===
        new(
            "O SAPO PULA.",
            "QUEM PULA?",
            "SAPO", "sapo",
            [("GATO", "gato"), ("PATO", "pato"), ("RATO", "rato")],
            IsSimple: true),
        new(
            "A BOLA ROLA.",
            "O QUE ROLA?",
            "BOLA", "bola",
            [("PIPA", "pipa"), ("MALA", "mala"), ("CASA", "casa")],
            IsSimple: true),
        new(
            "O PATO NADA.",
            "QUEM NADA?",
            "PATO", "pato",
            [("TATU", "tatu"), ("VACA", "vaca"), ("GATO", "gato")],
            IsSimple: true),
        new(
            "A PIPA VOA.",
            "O QUE VOA?",
            "PIPA", "pipa",
            [("BOLA", "bola"), ("DADO", "dado"), ("CARRO", "carro")],
            IsSimple: true),
        new(
            "O GATO MIA.",
            "QUEM MIA?",
            "GATO", "gato",
            [("SAPO", "sapo"), ("BOTO", "boto"), ("ZEBRA", "zebra")],
            IsSimple: true),
        new(
            "A LUA BRILHA.",
            "O QUE BRILHA?",
            "LUA", "lua",
            [("CHUVA", "chuva"), ("ILHA", "ilha"), ("MALA", "mala")],
            IsSimple: true),
        new(
            "O SOL ESQUENTA.",
            "O QUE ESQUENTA?",
            "SOL", "sol",
            [("CHUVA", "chuva"), ("LUA", "lua"), ("PEIXE", "peixe")],
            IsSimple: true),
        new(
            "A VACA COME.",
            "QUEM COME?",
            "VACA", "vaca",
            [("FOCA", "foca"), ("RATO", "rato"), ("ARARA", "arara")],
            IsSimple: true),
        new(
            "O TREM APITA.",
            "O QUE APITA?",
            "TREM", "trem",
            [("PRATO", "prato"), ("CHAVE", "chave"), ("NINHO", "ninho")],
            IsSimple: true),
        new(
            "A FLOR CHEIRA.",
            "O QUE CHEIRA?",
            "FLOR", "flor",
            [("DADO", "dado"), ("FACA", "faca"), ("CARRO", "carro")],
            IsSimple: true),
        new(
            "O PEIXE NADA.",
            "QUEM NADA?",
            "PEIXE", "peixe",
            [("MACACO", "macaco"), ("TUCANO", "tucano"), ("ONÇA", "onca")],
            IsSimple: true),
        new(
            "A CHUVA CAI.",
            "O QUE CAI?",
            "CHUVA", "chuva",
            [("CASA", "casa"), ("ILHA", "ilha"), ("VACA", "vaca")],
            IsSimple: true),
        new(
            "O CARRO ANDA.",
            "O QUE ANDA?",
            "CARRO", "carro",
            [("CASA", "casa"), ("OVO", "ovo"), ("CAJU", "caju")],
            IsSimple: true),
        new(
            "A ABELHA ZUMBE.",
            "QUEM ZUMBE?",
            "ABELHA", "abelha",
            [("SAPO", "sapo"), ("TATU", "tatu"), ("FOCA", "foca")],
            IsSimple: true),
        new(
            "O RATO CORRE.",
            "QUEM CORRE?",
            "RATO", "rato",
            [("OVO", "ovo"), ("COCO", "coco"), ("NAVIO", "navio")],
            IsSimple: true),

        // === F.COMPREENSAO (15 rich Brazilian comprehension sentences, 4–6 words) ===
        new(
            "O GATO BEBE LEITE.",
            "O QUE O GATO BEBE?",
            "LEITE", "leite",
            [("SUCO", "suco"), ("PIPA", "pipa"), ("QUEIJO", "queijo")],
            IsSimple: false),
        new(
            "O MACACO COME BANANA.",
            "O QUE O MACACO COME?",
            "BANANA", "banana",
            [("MILHO", "milho"), ("QUEIJO", "queijo"), ("PIPOCA", "pipoca")],
            IsSimple: false),
        new(
            "A ARARA VOA NA FLORESTA.",
            "QUEM VOA NA FLORESTA?",
            "ARARA", "arara",
            [("BOTO", "boto"), ("TATU", "tatu"), ("JACARÉ", "jacare")],
            IsSimple: false),
        new(
            "O BOTO NADA NO RIO.",
            "ONDE O BOTO NADA?",
            "RIO", null,
            [("ILHA", "ilha"), ("CASA", "casa"), ("PRAIA", null)],
            IsSimple: false),
        new(
            "A MENINA BRINCA DE PETECA.",
            "COM O QUE A MENINA BRINCA?",
            "PETECA", "peteca",
            [("BONECA", "boneca"), ("BOLA", "bola"), ("DADO", "dado")],
            IsSimple: false),
        new(
            "NA FESTA JUNINA TEM PIPOCA.",
            "O QUE TEM NA FESTA JUNINA?",
            "PIPOCA", "pipoca",
            [("ABACAXI", "abacaxi"), ("PEIXE", "peixe"), ("UVA", "uva")],
            IsSimple: false),
        new(
            "O RATO ACHOU UM QUEIJO.",
            "O QUE O RATO ACHOU?",
            "QUEIJO", "queijo",
            [("PÃO", "pao"), ("COCO", "coco"), ("OVO", "ovo")],
            IsSimple: false),
        new(
            "A FOGUEIRA ILUMINA O ARRAIAL.",
            "O QUE ILUMINA O ARRAIAL?",
            "FOGUEIRA", "fogueira",
            [("CHUVA", "chuva"), ("MALA", "mala"), ("NAVIO", "navio")],
            IsSimple: false),
        new(
            "O TUCANO GOSTA DE CAJU.",
            "DE QUAL FRUTA O TUCANO GOSTA?",
            "CAJU", "caju",
            [("UVA", "uva"), ("ABACAXI", "abacaxi"), ("BANANA", "banana")],
            IsSimple: false),
        new(
            "O PASSARINHO FAZ SEU NINHO.",
            "O QUE O PASSARINHO FAZ?",
            "NINHO", "ninho",
            [("CARRO", "carro"), ("PRATO", "prato"), ("TREM", "trem")],
            IsSimple: false),
        new(
            "NO CAFÉ TEM PÃO QUENTINHO.",
            "O QUE TEM NO CAFÉ?",
            "PÃO", "pao",
            [("MILHO", "milho"), ("FLOR", "flor"), ("PIPA", "pipa")],
            IsSimple: false),
        new(
            "A ESTRELA BRILHA NO CÉU.",
            "ONDE A ESTRELA BRILHA?",
            "CÉU", null,
            [("RIO", null), ("CASA", "casa"), ("ILHA", "ilha")],
            IsSimple: false),
        new(
            "O ELEFANTE BEBE SUCO DOCE.",
            "O QUE O ELEFANTE BEBE?",
            "SUCO", "suco",
            [("LEITE", "leite"), ("XÍCARA", "xicara"), ("OVO", "ovo")],
            IsSimple: false),
        new(
            "O JACARÉ DESCANSA NA ILHA.",
            "ONDE O JACARÉ DESCANSA?",
            "ILHA", "ilha",
            [("TREM", "trem"), ("CASA", "casa"), ("NAVIO", "navio")],
            IsSimple: false),
        new(
            "A ONÇA CORRE PELA MATA.",
            "QUEM CORRE PELA MATA?",
            "ONÇA", "onca",
            [("FOCA", "foca"), ("ZEBRA", "zebra"), ("HIPOPÓTAMO", "hipopotamo")],
            IsSimple: false),
    ];

    public static readonly IReadOnlyList<SentenceEntry> Simple =
        All.Where(s => s.IsSimple).ToList();

    public static readonly IReadOnlyList<SentenceEntry> Comprehension =
        All.Where(s => !s.IsSimple).ToList();
}
