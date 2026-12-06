namespace AlphaKids.Domain.Curriculum;

/// <summary>One rhyming Brazilian cultural riddle for <see cref="Exercises.ExerciseType.RiddleRead"/> (Adivinha do Saci).</summary>
public sealed record RiddleEntry(
    string RiddleText,
    string Question,
    string Answer,
    string ImageKey,
    IReadOnlyList<(string Word, string ImageKey)> Distractors);

/// <summary>
/// Single-letter minimal-pair orthographic transformation for <see cref="Exercises.ExerciseType.WordLadder"/> (Escada Mágica).
/// <see cref="StartWord"/> and <see cref="TargetWord"/> have identical length and differ at exactly one letter index.
/// </summary>
public sealed record WordLadderPair(
    string StartWord,
    string? StartImageKey,
    string TargetWord,
    string? TargetImageKey,
    int DiffIndex,
    char TargetChar,
    string PatternTag);

/// <summary>
/// Curated Brazilian Portuguese banks for the Stage 5 exercises:
/// 20 joyful rhyming cultural riddles (<see cref="Riddles"/>) and 20 minimal-pair single-letter ladders (<see cref="Ladders"/>).
/// Every non-null image key is guaranteed to exist in <see cref="Art.ArtKeys.Words"/>.
/// </summary>
public static class RiddleAndLadderBank
{
    public static readonly IReadOnlyList<RiddleEntry> Riddles =
    [
        new(
            "TENHO PENAS BEM AZUIS,\nVOO ALTO NA FLORESTA.\nSOU AMIGA DA LEITURA\nE FAÇO A MAIOR FESTA!",
            "QUEM SOU EU?",
            "ARARA", "arara",
            [("TUCANO", "tucano"), ("SAPO", "sapo"), ("MACACO", "macaco")]),
        new(
            "MORO PERTO DA LAGOA,\nDOU UNS PULOS BEM GRANDÕES.\nCOM MINHA LÍNGUA COMPRIDA\nPEGO MOSQUITOS AOS MONTÕES!",
            "QUEM SOU EU?",
            "SAPO", "sapo",
            [("PATO", "pato"), ("TATU", "tatu"), ("GATO", "gato")]),
        new(
            "SOU REDONDA E COLORIDA,\nROLO FÁCIL PELO CHÃO.\nQUANDO A TURMA ME CHUTA\nÉ PURA DIVERSÃO!",
            "O QUE SOU EU?",
            "BOLA", "bola",
            [("PIPA", "pipa"), ("PETECA", "peteca"), ("DADO", "dado")]),
        new(
            "TENHO COROA NA CABEÇA,\nMAS NÃO SOU NENHUM REI.\nSOU DOCINHO E AMARELO,\nNO VERÃO TE REFRESQUEI!",
            "O QUE SOU EU?",
            "ABACAXI", "abacaxi",
            [("BANANA", "banana"), ("CAJU", "caju"), ("UVA", "uva")]),
        new(
            "TENHO UM BICO COLORIDO\nGRANDE, FORTE E ENFEITADO.\nADORO COMER FRUTINHAS\nNUM GALHO BEM ELEVADO!",
            "QUEM SOU EU?",
            "TUCANO", "tucano",
            [("ARARA", "arara"), ("BOTO", "boto"), ("PEIXE", "peixe")]),
        new(
            "NADO FELIZ NO RIO VERDE,\nSOU TODO COR-DE-ROSA.\nDOU SALTOS PELO AR\nNUMA DANÇA CHARMOSA!",
            "QUEM SOU EU?",
            "BOTO", "boto",
            [("PEIXE", "peixe"), ("FOCA", "foca"), ("JACARÉ", "jacare")]),
        new(
            "ACORDO BEM CEDINHO,\nILUMINO O CÉU INTEIRO.\nESQUENTO A PRAIA TODA\nO ANO BRASILEIRO!",
            "QUEM SOU EU?",
            "SOL", "sol",
            [("LUA", "lua"), ("ESTRELA", "estrela"), ("CHUVA", "chuva")]),
        new(
            "APAREÇO BEM DE NOITE,\nBRILHO JUNTO COM AS ESTRELAS.\nMUDO DE FORMA NO CÉU\nNAS NOITES MAIS BELAS!",
            "QUEM SOU EU?",
            "LUA", "lua",
            [("SOL", "sol"), ("CHUVA", "chuva"), ("FOGUEIRA", "fogueira")]),
        new(
            "FAÇO MEL BEM DOCINHO,\nVOO DE FLOR EM FLOR.\nFAÇO ZUM-ZUM NO JARDIM\nCOM CARINHO E AMOR!",
            "QUEM SOU EU?",
            "ABELHA", "abelha",
            [("FLOR", "flor"), ("SAPO", "sapo"), ("ARARA", "arara")]),
        new(
            "VOO NO VENTO COM RABO,\nPRESA POR UMA LINHA.\nSUBO ALTO NO AZUL\nBRINCANDO COM A TURMINHA!",
            "O QUE SOU EU?",
            "PIPA", "pipa",
            [("BOLA", "bola"), ("PETECA", "peteca"), ("BONECA", "boneca")]),
        new(
            "TENHO MANCHAS NO MEU PELO,\nCORRO RÁPIDO NA MATA.\nSOU FELINO BRASILEIRO,\nCOM PEGADA DE GATA!",
            "QUEM SOU EU?",
            "ONÇA", "onca",
            [("GATO", "gato"), ("ZEBRA", "zebra"), ("MACACO", "macaco")]),
        new(
            "PULO MUITO NA PANELA,\nFAÇO PLOC-PLOC SEM PARAR.\nNO ARRAIAL OU NO CINEMA\nTODO MUNDO VAI AMAR!",
            "O QUE SOU EU?",
            "PIPOCA", "pipoca",
            [("MILHO", "milho"), ("QUEIJO", "queijo"), ("PÃO", "pao")]),
        new(
            "ESTOU NO MEIO DO ARRAIAL,\nAQUEÇO A NOITE DE SÃO JOÃO.\nMINHAS CHAMAS SÃO DOURADAS\nE ALEGRAM O CORAÇÃO!",
            "O QUE SOU EU?",
            "FOGUEIRA", "fogueira",
            [("SOL", "sol"), ("ESTRELA", "estrela"), ("CASA", "casa")]),
        new(
            "ANDO SOBRE OS TRILHOS,\nFAÇO PIUÍ PELO CAMINHO.\nLEVO GENTE E SÍLABAS\nCOM MEU APITO AMIGUINHO!",
            "O QUE SOU EU?",
            "TREM", "trem",
            [("CARRO", "carro"), ("NAVIO", "navio"), ("MALA", "mala")]),
        new(
            "TENHO UMA CASCA BEM DURA\nE ADORO CAVAR O CHÃO.\nQUANDO FICO COM MEDO\nVIRO BOLA DE MONTÃO!",
            "QUEM SOU EU?",
            "TATU", "tatu",
            [("JACARÉ", "jacare"), ("RATO", "rato"), ("MACACO", "macaco")]),
        new(
            "SOU AMARELA E CURVADA,\nFICO PRESA EM UM CACHO.\nO MACACO ME ADORA\nDO TOPO ATÉ EMBAIXO!",
            "O QUE SOU EU?",
            "BANANA", "banana",
            [("ABACAXI", "abacaxi"), ("CAJU", "caju"), ("MILHO", "milho")]),
        new(
            "TENHO LISTRAS PRETAS E BRANCAS,\nPARECENDO UM PIJAMA.\nCORRO LIVRE PELO CAMPO\nONDE CRESCE MUITA GRAMA!",
            "QUEM SOU EU?",
            "ZEBRA", "zebra",
            [("VACA", "vaca"), ("ONÇA", "onca"), ("ELEFANTE", "elefante")]),
        new(
            "TENHO TROMBA BEM COMPRIDA\nE ORELHAS DE ABANAR.\nSOU GIGANTE E GENTIL\nE ADORO ME BANHAR!",
            "QUEM SOU EU?",
            "ELEFANTE", "elefante",
            [("HIPOPÓTAMO", "hipopotamo"), ("VACA", "vaca"), ("ZEBRA", "zebra")]),
        new(
            "ABRO PORTAS E BAÚS,\nSOU PEQUENA E DE METAL.\nCOMIGO VOCÊ DESCOBRE\nUM TESOURO ESPECIAL!",
            "O QUE SOU EU?",
            "CHAVE", "chave",
            [("DADO", "dado"), ("XÍCARA", "xicara"), ("PRATO", "prato")]),
        new(
            "CAIO MANSA LÁ DAS NUVENS\nE MOLHO TODA A FLORESTA.\nFAÇO A PLANTA CRESCER FORTE\nE DEIXO A TERRA EM FESTA!",
            "O QUE SOU EU?",
            "CHUVA", "chuva",
            [("LUA", "lua"), ("SOL", "sol"), ("ILHA", "ilha")]),
    ];

    public static readonly IReadOnlyList<WordLadderPair> Ladders =
    [
        // Voicing / Mirror / Minimal-pair single-letter orthographic ladders (100 % real pt-BR words!)
        new("PATO", "pato", "GATO", "gato", 0, 'G', "cvcv"),
        new("PATO", "pato", "RATO", "rato", 0, 'R', "cvcv"),
        new("GATO", "gato", "PATO", "pato", 0, 'P', "cvcv"),
        new("RATO", "rato", "GATO", "gato", 0, 'G', "cvcv"),
        new("FACA", "faca", "VACA", "vaca", 0, 'V', "voicing"),
        new("VACA", "vaca", "FACA", "faca", 0, 'F', "voicing"),
        new("PATO", "pato", "BATO", null, 0, 'B', "voicing"),
        new("BOLA", "bola", "COLA", null, 0, 'C', "cvcv"),
        new("BOLA", "bola", "BOTA", null, 2, 'T', "cvcv"),
        new("FOCA", "foca", "BOCA", null, 0, 'B', "mirror"),
        new("FACA", "faca", "FOCA", "foca", 1, 'O', "vowels"),
        new("FOCA", "foca", "FACA", "faca", 1, 'A', "vowels"),
        new("MALA", "mala", "SALA", null, 0, 'S', "cvcv"),
        new("MALA", "mala", "BALA", null, 0, 'B', "mirror"),
        new("DADO", "dado", "DEDO", null, 1, 'E', "mirror"),
        new("BOTO", "boto", "BOLO", null, 2, 'L', "cvcv"),
        new("CASA", "casa", "CAPA", null, 2, 'P', "mirror"),
        new("LUA", "lua", "RUA", null, 0, 'R', "vowels"),
        new("PÃO", "pao", "MÃO", null, 0, 'M', "nasal"),
        new("BOLA", "bola", "BOLO", null, 3, 'O', "vowels"),
    ];
}
