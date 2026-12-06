namespace AlphaKids.Domain.Curriculum;

/// <summary>A curated, syllabified Brazilian Portuguese word entry in the Alpha Kids lexicon.</summary>
public sealed record WordEntry(
    string Word,
    IReadOnlyList<string> Syllables,
    string? ImageKey,
    IReadOnlyList<string> Tags,
    string? RhymeGroup = null);

/// <summary>Keyword-picture-sound association for explicit phonics instruction (docs/PEDAGOGY.md §3).</summary>
public sealed record LetterCue(
    string Letter,
    string KeyWord,
    string ImageKey,
    string SpokenCue);

/// <summary>Voiceless/voiced minimal pair for auditory discrimination (<c>D.SURDAS_SONORAS</c>).</summary>
public sealed record MinimalPair(
    string Voiceless,
    string Voiced,
    string ContrastPair);

/// <summary>
/// Curated Brazilian Portuguese literacy lexicon (200+ words), phonetic cues, syllable families,
/// and minimal pairs. All <see cref="WordEntry.ImageKey"/> values reference <see cref="Art.ArtKeys.Words"/>.
/// </summary>
public static class Lexicon
{
    public static readonly IReadOnlyList<string> Vowels = ["A", "E", "I", "O", "U"];

    /// <summary>Consonants in pedagogical teaching order (docs/PEDAGOGY.md §3).</summary>
    public static readonly IReadOnlyList<string> Consonants =
    [
        "F", "V", "M", "N", "L", "S", "J", "Z", "P", "B", "T", "D", "C", "G", "R", "X", "H",
    ];

    /// <summary>Phonics keyword cues for all 5 vowels + 17 consonants (all 22 pictures exist in ArtKeys.Words).</summary>
    public static readonly IReadOnlyList<LetterCue> LetterCues =
    [
        new("A", "ABACAXI", "abacaxi", "A de abacaxi"),
        new("E", "ELEFANTE", "elefante", "E de elefante"),
        new("I", "ILHA", "ilha", "I de ilha"),
        new("O", "OVO", "ovo", "O de ovo"),
        new("U", "UVA", "uva", "U de uva"),
        new("F", "FOCA", "foca", "F de foca"),
        new("V", "VACA", "vaca", "V de vaca"),
        new("M", "MACACO", "macaco", "M de macaco"),
        new("N", "NAVIO", "navio", "N de navio"),
        new("L", "LUA", "lua", "L de lua"),
        new("S", "SAPO", "sapo", "S de sapo"),
        new("J", "JACARÉ", "jacare", "J de jacaré"),
        new("Z", "ZEBRA", "zebra", "Z de zebra"),
        new("P", "PIPA", "pipa", "P de pipa"),
        new("B", "BOLA", "bola", "B de bola"),
        new("T", "TATU", "tatu", "T de tatu"),
        new("D", "DADO", "dado", "D de dado"),
        new("C", "CAJU", "caju", "C de caju"),
        new("G", "GATO", "gato", "G de gato"),
        new("R", "RATO", "rato", "R de rato"),
        new("X", "XÍCARA", "xicara", "X de xícara"),
        new("H", "HIPOPÓTAMO", "hipopotamo", "H de hipopótamo"),
    ];

    private static readonly Dictionary<string, LetterCue> LetterCueMap =
        LetterCues.ToDictionary(c => c.Letter, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> LetterNamesPtBr = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A"] = "á",
        ["B"] = "bê",
        ["C"] = "cê",
        ["D"] = "dê",
        ["E"] = "é",
        ["F"] = "éfe",
        ["G"] = "gê",
        ["H"] = "agá",
        ["I"] = "i",
        ["J"] = "jóta",
        ["K"] = "cá",
        ["L"] = "éle",
        ["M"] = "éme",
        ["N"] = "éne",
        ["O"] = "ó",
        ["P"] = "pê",
        ["Q"] = "quê",
        ["R"] = "érre",
        ["S"] = "ésse",
        ["T"] = "tê",
        ["U"] = "u",
        ["V"] = "vê",
        ["W"] = "dáblio",
        ["X"] = "xis",
        ["Y"] = "ípsilon",
        ["Z"] = "zê",
    };

    /// <summary>Famílias silábicas for all 17 consonants (C → CA/CO/CU, G → GA/GO/GU).</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> SyllableFamilies =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["F"] = ["FA", "FE", "FI", "FO", "FU"],
            ["V"] = ["VA", "VE", "VI", "VO", "VU"],
            ["M"] = ["MA", "ME", "MI", "MO", "MU"],
            ["N"] = ["NA", "NE", "NI", "NO", "NU"],
            ["L"] = ["LA", "LE", "LI", "LO", "LU"],
            ["S"] = ["SA", "SE", "SI", "SO", "SU"],
            ["J"] = ["JA", "JE", "JI", "JO", "JU"],
            ["Z"] = ["ZA", "ZE", "ZI", "ZO", "ZU"],
            ["P"] = ["PA", "PE", "PI", "PO", "PU"],
            ["B"] = ["BA", "BE", "BI", "BO", "BU"],
            ["T"] = ["TA", "TE", "TI", "TO", "TU"],
            ["D"] = ["DA", "DE", "DI", "DO", "DU"],
            ["C"] = ["CA", "CO", "CU"],
            ["G"] = ["GA", "GO", "GU"],
            ["R"] = ["RA", "RE", "RI", "RO", "RU"],
            ["X"] = ["XA", "XE", "XI", "XO", "XU"],
            ["H"] = ["HA", "HE", "HI", "HO", "HU"],
        };

    /// <summary>Complex syllables for World 4 SyllableHunt exercises.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> ComplexSyllables =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["G.CH"] = ["CHA", "CHE", "CHI", "CHO", "CHU"],
            ["G.LH"] = ["LHA", "LHE", "LHI", "LHO", "LHU"],
            ["G.NH"] = ["NHA", "NHE", "NHI", "NHO", "NHU"],
            ["G.RR"] = ["RRA", "RRE", "RRI", "RRO", "RRU"],
            ["G.SS"] = ["SSA", "SSE", "SSI", "SSO", "SSU"],
            ["G.QU_GU"] = ["QUE", "QUI", "GUE", "GUI"],
            ["C.NASAL"] = ["AN", "EN", "IN", "ON", "UN", "ÃO"],
            ["C.CVC"] = ["AR", "ER", "OR", "AL", "EL", "OL", "AS", "ES", "OS"],
            ["C.CCV"] = ["BRA", "PRA", "TRA", "CRA", "GRA", "DRA", "FRA", "PLA", "FLO", "BRI"],
        };

    /// <summary>Voiceless/voiced minimal pairs (every word exists in <see cref="Words"/>).</summary>
    public static readonly IReadOnlyList<MinimalPair> MinimalPairs =
    [
        new("PATO", "BATO", "P/B"),
        new("POTE", "BOTE", "P/B"),
        new("PICO", "BICO", "P/B"),
        new("PULA", "BULA", "P/B"),
        new("PANDA", "BANDA", "P/B"),
        new("PODE", "BODE", "P/B"),
        new("POLO", "BOLO", "P/B"),
        new("TIA", "DIA", "T/D"),
        new("TELA", "DELA", "T/D"),
        new("TENTE", "DENTE", "T/D"),
        new("MOTO", "MODO", "T/D"),
        new("BOTE", "BODE", "T/D"),
        new("FACA", "VACA", "F/V"),
        new("FILA", "VILA", "F/V"),
        new("FOTO", "VOTO", "F/V"),
        new("CALO", "GALO", "C/G"),
        new("CATO", "GATO", "C/G"),
        new("COLA", "GOLA", "C/G"),
        new("COTA", "GOTA", "C/G"),
        new("SELA", "ZELA", "S/Z"),
        new("SELO", "ZELO", "S/Z"),
        new("CAÇA", "CASA", "S/Z"),
        new("CHATO", "JATO", "X/J"),
        new("QUEIXO", "QUEIJO", "X/J"),
        new("CHÁ", "JÁ", "X/J"),
    ];

    /// <summary>All curated pt-BR words (200+ authentic entries, including all 52 pictured ArtKeys.Words).</summary>
    public static readonly IReadOnlyList<WordEntry> Words =
    [
        // === CVCV (2 syllables) ===
        new("BOLA", ["BO", "LA"], "bola", ["cvcv"], "ola"),
        new("COLA", ["CO", "LA"], null, ["cvcv", "minimal_pair"], "ola"),
        new("MOLA", ["MO", "LA"], null, ["cvcv"], "ola"),
        new("GOLA", ["GO", "LA"], null, ["cvcv", "minimal_pair"], "ola"),
        new("SOLA", ["SO", "LA"], null, ["cvcv"], "ola"),

        new("PATO", ["PA", "TO"], "pato", ["cvcv", "minimal_pair"], "ato"),
        new("GATO", ["GA", "TO"], "gato", ["cvcv", "minimal_pair"], "ato"),
        new("RATO", ["RA", "TO"], "rato", ["cvcv"], "ato"),
        new("MATO", ["MA", "TO"], null, ["cvcv"], "ato"),
        new("BATO", ["BA", "TO"], null, ["cvcv", "minimal_pair"], "ato"),
        new("CATO", ["CA", "TO"], null, ["cvcv", "minimal_pair"], "ato"),
        new("TATO", ["TA", "TO"], null, ["cvcv"], "ato"),
        new("JATO", ["JA", "TO"], null, ["cvcv", "minimal_pair"], "ato"),

        new("FACA", ["FA", "CA"], "faca", ["cvcv", "minimal_pair"], "aca"),
        new("VACA", ["VA", "CA"], "vaca", ["cvcv", "minimal_pair"], "aca"),
        new("MACA", ["MA", "CA"], null, ["cvcv"], "aca"),
        new("JACA", ["JA", "CA"], null, ["cvcv"], "aca"),
        new("PACA", ["PA", "CA"], null, ["cvcv"], "aca"),

        new("DADO", ["DA", "DO"], "dado", ["cvcv"], "ado"),
        new("LADO", ["LA", "DO"], null, ["cvcv"], "ado"),
        new("NADO", ["NA", "DO"], null, ["cvcv"], "ado"),

        new("SAPO", ["SA", "PO"], "sapo", ["cvcv"], "apo"),
        new("PAPO", ["PA", "PO"], null, ["cvcv"], "apo"),

        new("PIPA", ["PI", "PA"], "pipa", ["cvcv"], "ipa"),
        new("RIPA", ["RI", "PA"], null, ["cvcv"], "ipa"),

        new("FOCA", ["FO", "CA"], "foca", ["cvcv"], "oca"),
        new("BOCA", ["BO", "CA"], null, ["cvcv"], "oca"),
        new("TOCA", ["TO", "CA"], null, ["cvcv"], "oca"),

        new("SOPA", ["SO", "PA"], null, ["cvcv"], "opa"),
        new("COPA", ["CO", "PA"], null, ["cvcv"], "opa"),

        new("BOTO", ["BO", "TO"], "boto", ["cvcv"], "oto"),
        new("FOTO", ["FO", "TO"], null, ["cvcv", "minimal_pair"], "oto"),
        new("VOTO", ["VO", "TO"], null, ["cvcv", "minimal_pair"], "oto"),
        new("MOTO", ["MO", "TO"], null, ["cvcv", "minimal_pair"], "oto"),
        new("MODO", ["MO", "DO"], null, ["cvcv", "minimal_pair"]),

        new("CAJU", ["CA", "JU"], "caju", ["cvcv"], "u_ox"),
        new("TATU", ["TA", "TU"], "tatu", ["cvcv"], "u_ox"),

        new("CASA", ["CA", "SA"], "casa", ["cvcv", "minimal_pair"], "asa"),
        new("CAÇA", ["CA", "ÇA"], null, ["cvcv", "minimal_pair"]),

        new("COCO", ["CO", "CO"], "coco", ["cvcv"]),
        new("SUCO", ["SU", "CO"], "suco", ["cvcv"]),

        new("MALA", ["MA", "LA"], "mala", ["cvcv"], "ala"),
        new("SALA", ["SA", "LA"], null, ["cvcv"], "ala"),
        new("BALA", ["BA", "LA"], null, ["cvcv"], "ala"),
        new("FALA", ["FA", "LA"], null, ["cvcv"], "ala"),

        new("VELA", ["VE", "LA"], null, ["cvcv"], "ela"),
        new("TELA", ["TE", "LA"], null, ["cvcv", "minimal_pair"], "ela"),
        new("DELA", ["DE", "LA"], null, ["cvcv", "minimal_pair"], "ela"),
        new("SELA", ["SE", "LA"], null, ["cvcv", "minimal_pair"], "ela"),
        new("ZELA", ["ZE", "LA"], null, ["cvcv", "minimal_pair"], "ela"),

        new("FILA", ["FI", "LA"], null, ["cvcv", "minimal_pair"], "ila"),
        new("VILA", ["VI", "LA"], null, ["cvcv", "minimal_pair"], "ila"),

        new("POTE", ["PO", "TE"], null, ["cvcv", "minimal_pair"], "ote"),
        new("BOTE", ["BO", "TE"], null, ["cvcv", "minimal_pair"], "ote"),
        new("LOTE", ["LO", "TE"], null, ["cvcv"], "ote"),

        new("PICO", ["PI", "CO"], null, ["cvcv", "minimal_pair"], "ico"),
        new("BICO", ["BI", "CO"], null, ["cvcv", "minimal_pair"], "ico"),
        new("MICO", ["MI", "CO"], null, ["cvcv"], "ico"),
        new("RICO", ["RI", "CO"], null, ["cvcv"], "ico"),

        new("CALO", ["CA", "LO"], null, ["cvcv", "minimal_pair"], "alo"),
        new("GALO", ["GA", "LO"], null, ["cvcv", "minimal_pair"], "alo"),
        new("TALO", ["TA", "LO"], null, ["cvcv"], "alo"),

        new("BOLO", ["BO", "LO"], null, ["cvcv", "minimal_pair"], "olo"),
        new("ROLO", ["RO", "LO"], null, ["cvcv"], "olo"),
        new("POLO", ["PO", "LO"], null, ["cvcv", "minimal_pair"]),
        new("BODE", ["BO", "DE"], null, ["cvcv", "minimal_pair"]),
        new("PODE", ["PO", "DE"], null, ["cvcv", "minimal_pair"]),

        new("GOTA", ["GO", "TA"], null, ["cvcv", "minimal_pair"], "ota"),
        new("COTA", ["CO", "TA"], null, ["cvcv", "minimal_pair"], "ota"),
        new("BOTA", ["BO", "TA"], null, ["cvcv"], "ota"),
        new("NOTA", ["NO", "TA"], null, ["cvcv"], "ota"),

        new("SELO", ["SE", "LO"], null, ["cvcv", "minimal_pair"], "elo"),
        new("ZELO", ["ZE", "LO"], null, ["cvcv", "minimal_pair"], "elo"),
        new("PELO", ["PE", "LO"], null, ["cvcv"], "elo"),
        new("GELO", ["GE", "LO"], null, ["cvcv"], "elo"),

        new("FADA", ["FA", "DA"], null, ["cvcv"], "ada"),
        new("NADA", ["NA", "DA"], null, ["cvcv"], "ada"),

        new("LAGO", ["LA", "GO"], null, ["cvcv"], "ago"),
        new("MAGO", ["MA", "GO"], null, ["cvcv"], "ago"),
        new("PAGO", ["PA", "GO"], null, ["cvcv"], "ago"),

        new("PULA", ["PU", "LA"], null, ["cvcv", "minimal_pair"], "ula"),
        new("BULA", ["BU", "LA"], null, ["cvcv", "minimal_pair"], "ula"),
        new("MULA", ["MU", "LA"], null, ["cvcv"], "ula"),

        new("LUVA", ["LU", "VA"], null, ["cvcv"], "uva"),
        new("REDE", ["RE", "DE"], null, ["cvcv"], "ede"),
        new("SEDE", ["SE", "DE"], null, ["cvcv"], "ede"),

        new("DEDO", ["DE", "DO"], null, ["cvcv"], "edo"),
        new("MEDO", ["ME", "DO"], null, ["cvcv"], "edo"),
        new("CEDO", ["CE", "DO"], null, ["cvcv"], "edo"),

        new("XALE", ["XA", "LE"], null, ["cvcv"], "ale"),
        new("VALE", ["VA", "LE"], null, ["cvcv"], "ale"),
        new("FALE", ["FA", "LE"], null, ["cvcv"], "ale"),

        new("NAVE", ["NA", "VE"], null, ["cvcv"], "ave"),

        new("HINO", ["HI", "NO"], null, ["cvcv"], "ino"),
        new("FINO", ["FI", "NO"], null, ["cvcv"], "ino"),
        new("SINO", ["SI", "NO"], null, ["cvcv"], "ino"),
        new("PINO", ["PI", "NO"], null, ["cvcv"], "ino"),

        new("POVO", ["PO", "VO"], null, ["cvcv"], "ovo"),
        new("NOVO", ["NO", "VO"], null, ["cvcv"], "ovo"),

        new("PANO", ["PA", "NO"], null, ["cvcv"], "ano"),
        new("LOBO", ["LO", "BO"], null, ["cvcv"]),
        new("FOGO", ["FO", "GO"], null, ["cvcv"]),
        new("JOGO", ["JO", "GO"], null, ["cvcv"]),
        new("SOFÁ", ["SO", "FÁ"], null, ["cvcv"]),
        new("CAFÉ", ["CA", "FÉ"], null, ["cvcv"]),
        new("SACI", ["SA", "CI"], null, ["cvcv"]),
        new("TUBO", ["TU", "BO"], null, ["cvcv"]),
        new("JÁ", ["JÁ"], null, ["minimal_pair"]),

        // === Vowels / Hiatus / Diphthongs ===
        new("ABACAXI", ["A", "BA", "CA", "XI"], "abacaxi", ["vogal_inicial"]),
        new("OVO", ["O", "VO"], "ovo", ["vogal_inicial"], "ovo"),
        new("UVA", ["U", "VA"], "uva", ["vogal_inicial"], "uva"),
        new("ASA", ["A", "SA"], null, ["vogal_inicial"], "asa"),
        new("AVE", ["A", "VE"], null, ["vogal_inicial"], "ave"),
        new("LUA", ["LU", "A"], "lua", ["hiato"], "ua"),
        new("RUA", ["RU", "A"], null, ["hiato"], "ua"),
        new("SUA", ["SU", "A"], null, ["hiato"], "ua"),
        new("TIA", ["TI", "A"], null, ["hiato", "minimal_pair"], "ia"),
        new("DIA", ["DI", "A"], null, ["hiato", "minimal_pair"], "ia"),
        new("PIA", ["PI", "A"], null, ["hiato"], "ia"),
        new("NAVIO", ["NA", "VI", "O"], "navio", ["hiato"], "io"),
        new("RIO", ["RI", "O"], null, ["hiato"], "io"),
        new("FIO", ["FI", "O"], null, ["hiato"], "io"),
        new("PIANO", ["PI", "A", "NO"], null, ["hiato"], "ano"),
        new("MIOLO", ["MI", "O", "LO"], null, ["hiato"], "olo"),
        new("LEITE", ["LEI", "TE"], "leite", ["ditongo"]),
        new("PEIXE", ["PEI", "XE"], "peixe", ["ditongo"]),
        new("GOIABA", ["GOI", "A", "BA"], null, ["ditongo"]),
        new("HIPOPÓTAMO", ["HI", "PO", "PÓ", "TA", "MO"], "hipopotamo", ["polissilaba"]),
        new("CAPIVARA", ["CA", "PI", "VA", "RA"], null, ["polissilaba"]),

        // === CVCVCV (3 syllables) ===
        new("MACACO", ["MA", "CA", "CO"], "macaco", ["cvcvcv"], "aco"),
        new("CASACO", ["CA", "SA", "CO"], null, ["cvcvcv"], "aco"),
        new("BURACO", ["BU", "RA", "CO"], null, ["cvcvcv"], "aco"),

        new("BANANA", ["BA", "NA", "NA"], "banana", ["cvcvcv"], "ana"),
        new("CABANA", ["CA", "BA", "NA"], null, ["cvcvcv"], "ana"),
        new("SEMANA", ["SE", "MA", "NA"], null, ["cvcvcv"], "ana"),

        new("BONECA", ["BO", "NE", "CA"], "boneca", ["cvcvcv"], "eca"),
        new("PETECA", ["PE", "TE", "CA"], "peteca", ["cvcvcv"], "eca"),
        new("CANECA", ["CA", "NE", "CA"], null, ["cvcvcv"], "eca"),

        new("PIPOCA", ["PI", "PO", "CA"], "pipoca", ["cvcvcv"], "oca"),
        new("TUCANO", ["TU", "CA", "NO"], "tucano", ["cvcvcv"], "ano"),
        new("JACARÉ", ["JA", "CA", "RÉ"], "jacare", ["cvcvcv"]),
        new("ARARA", ["A", "RA", "RA"], "arara", ["cvcvcv", "vogal_inicial"]),
        new("XÍCARA", ["XÍ", "CA", "RA"], "xicara", ["cvcvcv"]),

        new("PANELA", ["PA", "NE", "LA"], null, ["cvcvcv"], "ela"),
        new("JANELA", ["JA", "NE", "LA"], null, ["cvcvcv"], "ela"),
        new("CANELA", ["CA", "NE", "LA"], null, ["cvcvcv"], "ela"),
        new("SALADA", ["SA", "LA", "DA"], null, ["cvcvcv"], "ada"),
        new("TOMATE", ["TO", "MA", "TE"], null, ["cvcvcv"], "ate"),
        new("ABACATE", ["A", "BA", "CA", "TE"], null, ["vogal_inicial"], "ate"),
        new("TAPETE", ["TA", "PE", "TE"], null, ["cvcvcv"], "ete"),
        new("CAVALO", ["CA", "VA", "LO"], null, ["cvcvcv"], "alo"),
        new("SAPATO", ["SA", "PA", "TO"], null, ["cvcvcv"], "ato"),
        new("MENINO", ["ME", "NI", "NO"], null, ["cvcvcv"], "ino"),
        new("MENINA", ["ME", "NI", "NA"], null, ["cvcvcv"], "ina"),
        new("COLINA", ["CO", "LI", "NA"], null, ["cvcvcv"], "ina"),
        new("PAREDE", ["PA", "RE", "DE"], null, ["cvcvcv"], "ede"),
        new("TULIPA", ["TU", "LI", "PA"], null, ["cvcvcv"], "ipa"),
        new("JABUTI", ["JA", "BU", "TI"], null, ["cvcvcv"]),
        new("URUBU", ["U", "RU", "BU"], null, ["cvcvcv", "vogal_inicial"], "u_ox"),
        new("CAMELO", ["CA", "ME", "LO"], null, ["cvcvcv"], "elo"),
        new("GIRAFA", ["GI", "RA", "FA"], null, ["cvcvcv"]),
        new("CORUJA", ["CO", "RU", "JA"], null, ["cvcvcv"]),

        // === Digraphs: CH ===
        new("CHUVA", ["CHU", "VA"], "chuva", ["ch"], "uva"),
        new("CHAVE", ["CHA", "VE"], "chave", ["ch"], "ave"),
        new("CHINELO", ["CHI", "NE", "LO"], null, ["ch"], "elo"),
        new("BICHO", ["BI", "CHO"], null, ["ch"]),
        new("CHATO", ["CHA", "TO"], null, ["ch", "minimal_pair"], "ato"),
        new("CHÁ", ["CHÁ"], null, ["ch", "minimal_pair"]),
        new("CHAPÉU", ["CHA", "PÉU"], null, ["ch"]),
        new("MOCHILA", ["MO", "CHI", "LA"], null, ["ch"], "ila"),
        new("BOLACHA", ["BO", "LA", "CHA"], null, ["ch"]),
        new("CHOCOLATE", ["CHO", "CO", "LA", "TE"], null, ["ch"], "ate"),
        new("CHÁCARA", ["CHÁ", "CA", "RA"], null, ["ch"]),
        new("CHUPETA", ["CHU", "PE", "TA"], null, ["ch"]),
        new("CACHECOL", ["CA", "CHE", "COL"], null, ["ch", "cvc"], "ol"),

        // === Digraphs: LH ===
        new("MILHO", ["MI", "LHO"], "milho", ["lh"], "ilho"),
        new("FILHO", ["FI", "LHO"], null, ["lh"], "ilho"),
        new("BRILHO", ["BRI", "LHO"], null, ["lh", "ccv"], "ilho"),
        new("TRILHO", ["TRI", "LHO"], null, ["lh", "ccv"], "ilho"),
        new("FOLHA", ["FO", "LHA"], null, ["lh"], "olha"),
        new("BOLHA", ["BO", "LHA"], null, ["lh"], "olha"),
        new("ESCOLHA", ["ES", "CO", "LHA"], null, ["lh", "cvc"], "olha"),
        new("ABELHA", ["A", "BE", "LHA"], "abelha", ["lh", "vogal_inicial"], "elha"),
        new("OVELHA", ["O", "VE", "LHA"], null, ["lh", "vogal_inicial"], "elha"),
        new("TELHA", ["TE", "LHA"], null, ["lh"], "elha"),
        new("ILHA", ["I", "LHA"], "ilha", ["lh", "vogal_inicial"], "ilha"),
        new("PILHA", ["PI", "LHA"], null, ["lh"], "ilha"),
        new("TRILHA", ["TRI", "LHA"], null, ["lh", "ccv"], "ilha"),
        new("COELHO", ["CO", "E", "LHO"], null, ["lh"]),

        // === Digraphs: NH ===
        new("NINHO", ["NI", "NHO"], "ninho", ["nh"], "inho"),
        new("PINHO", ["PI", "NHO"], null, ["nh"], "inho"),
        new("CAMINHO", ["CA", "MI", "NHO"], null, ["nh"], "inho"),
        new("PASSARINHO", ["PAS", "SA", "RI", "NHO"], null, ["nh", "ss"], "inho"),
        new("GALINHA", ["GA", "LI", "NHA"], null, ["nh"], "inha"),
        new("LINHA", ["LI", "NHA"], null, ["nh"], "inha"),
        new("RAINHA", ["RA", "I", "NHA"], null, ["nh"], "inha"),
        new("MINHOCA", ["MI", "NHO", "CA"], null, ["nh"], "oca"),
        new("SONHO", ["SO", "NHO"], null, ["nh"]),
        new("ARANHA", ["A", "RA", "NHA"], null, ["nh", "vogal_inicial"]),
        new("DESENHO", ["DE", "SE", "NHO"], null, ["nh"]),
        new("COZINHA", ["CO", "ZI", "NHA"], null, ["nh"], "inha"),
        new("CAMINHÃO", ["CA", "MI", "NHÃO"], null, ["nh", "nasal"], "ao"),

        // === Digraphs: RR ===
        new("CARRO", ["CAR", "RO"], "carro", ["rr"], "arro"),
        new("BARRO", ["BAR", "RO"], null, ["rr"], "arro"),
        new("JARRO", ["JAR", "RO"], null, ["rr"], "arro"),
        new("TERRA", ["TER", "RA"], null, ["rr"]),
        new("SERRA", ["SER", "RA"], null, ["rr"]),
        new("CACHORRO", ["CA", "CHOR", "RO"], null, ["rr", "ch"], "orro"),
        new("MORRO", ["MOR", "RO"], null, ["rr"], "orro"),
        new("GORRO", ["GOR", "RO"], null, ["rr"], "orro"),
        new("BURRO", ["BUR", "RO"], null, ["rr"]),
        new("FERRO", ["FER", "RO"], null, ["rr"]),
        new("BARRACA", ["BAR", "RA", "CA"], null, ["rr"], "aca"),
        new("GARRAFA", ["GAR", "RA", "FA"], null, ["rr"]),
        new("CORRIDA", ["COR", "RI", "DA"], null, ["rr"]),

        // === Digraphs: SS ===
        new("PÁSSARO", ["PÁS", "SA", "RO"], null, ["ss"]),
        new("OSSO", ["OS", "SO"], null, ["ss"]),
        new("MASSA", ["MAS", "SA"], null, ["ss"]),
        new("PASSEIO", ["PAS", "SEI", "O"], null, ["ss"]),
        new("VASSOURA", ["VAS", "SOU", "RA"], null, ["ss"]),
        new("GIRASSOL", ["GI", "RAS", "SOL"], null, ["ss", "cvc"], "ol"),
        new("PÊSSEGO", ["PÊS", "SE", "GO"], null, ["ss"]),
        new("TRAVESSEIRO", ["TRA", "VES", "SEI", "RO"], null, ["ss", "ccv"]),
        new("ASSOBIO", ["AS", "SO", "BI", "O"], null, ["ss", "vogal_inicial"], "io"),
        new("PESSOA", ["PES", "SO", "A"], null, ["ss"]),
        new("BÚSSOLA", ["BÚS", "SO", "LA"], null, ["ss"]),
        new("CARROSSEL", ["CAR", "ROS", "SEL"], null, ["ss", "rr", "cvc"], "el"),

        // === Digraphs: QU / GU ===
        new("QUEIJO", ["QUEI", "JO"], "queijo", ["qu_gu", "minimal_pair"]),
        new("QUEIXO", ["QUEI", "XO"], null, ["qu_gu", "minimal_pair"]),
        new("PEQUENO", ["PE", "QUE", "NO"], null, ["qu_gu"]),
        new("AQUI", ["A", "QUI"], null, ["qu_gu"]),
        new("FOGUETE", ["FO", "GUE", "TE"], null, ["qu_gu"], "ete"),
        new("FOGUEIRA", ["FO", "GUEI", "RA"], "fogueira", ["qu_gu"], "eira"),
        new("MANGUEIRA", ["MAN", "GUEI", "RA"], null, ["qu_gu", "nasal"], "eira"),
        new("GUITARRA", ["GUI", "TAR", "RA"], null, ["qu_gu", "rr"]),
        new("ESQUILO", ["ES", "QUI", "LO"], null, ["qu_gu", "cvc"]),
        new("QUINTAL", ["QUIN", "TAL"], null, ["qu_gu", "nasal", "cvc"]),
        new("PERIQUITO", ["PE", "RI", "QUI", "TO"], null, ["qu_gu"]),
        new("QUEDA", ["QUE", "DA"], null, ["qu_gu"]),
        new("BRINQUEDO", ["BRIN", "QUE", "DO"], null, ["qu_gu", "ccv", "nasal"]),
        new("GUARANÁ", ["GUA", "RA", "NÁ"], null, ["qu_gu"]),
        new("AQUÁRIO", ["A", "QUÁ", "RIO"], null, ["qu_gu", "vogal_inicial"]),

        // === Complex: Nasal ===
        new("PÃO", ["PÃO"], "pao", ["nasal"], "ao"),
        new("MÃO", ["MÃO"], null, ["nasal"], "ao"),
        new("CÃO", ["CÃO"], null, ["nasal"], "ao"),
        new("BALÃO", ["BA", "LÃO"], null, ["nasal"], "ao"),
        new("MAMÃO", ["MA", "MÃO"], null, ["nasal"], "ao"),
        new("LIMÃO", ["LI", "MÃO"], null, ["nasal"], "ao"),
        new("LEÃO", ["LE", "ÃO"], null, ["nasal"], "ao"),
        new("FEIJÃO", ["FEI", "JÃO"], null, ["nasal"], "ao"),
        new("ONÇA", ["ON", "ÇA"], "onca", ["nasal", "vogal_inicial"]),
        new("MANGA", ["MAN", "GA"], null, ["nasal"]),
        new("PONTE", ["PON", "TE"], null, ["nasal"], "onte"),
        new("MONTE", ["MON", "TE"], null, ["nasal"], "onte"),
        new("FONTE", ["FON", "TE"], null, ["nasal"], "onte"),
        new("DENTE", ["DEN", "TE"], null, ["nasal", "minimal_pair"], "ente"),
        new("TENTE", ["TEN", "TE"], null, ["nasal", "minimal_pair"], "ente"),
        new("PENTE", ["PEN", "TE"], null, ["nasal"], "ente"),
        new("QUENTE", ["QUEN", "TE"], null, ["nasal", "qu_gu"], "ente"),
        new("SAMBA", ["SAM", "BA"], null, ["nasal"]),
        new("BAMBU", ["BAM", "BU"], null, ["nasal"], "u_ox"),
        new("PANDA", ["PAN", "DA"], null, ["nasal", "minimal_pair"], "anda"),
        new("BANDA", ["BAN", "DA"], null, ["nasal", "minimal_pair"], "anda"),
        new("VARANDA", ["VA", "RAN", "DA"], null, ["nasal"], "anda"),
        new("BANDEIRA", ["BAN", "DEI", "RA"], null, ["nasal"], "eira"),
        new("ELEFANTE", ["E", "LE", "FAN", "TE"], "elefante", ["nasal", "vogal_inicial"], "ante"),
        new("GIGANTE", ["GI", "GAN", "TE"], null, ["nasal"], "ante"),
        new("ESTUDANTE", ["ES", "TU", "DAN", "TE"], null, ["nasal", "cvc"], "ante"),
        new("TAMBOR", ["TAM", "BOR"], null, ["nasal", "cvc"], "or"),
        new("POMBA", ["POM", "BA"], null, ["nasal"]),
        new("VENTO", ["VEN", "TO"], null, ["nasal"]),
        new("SANFONA", ["SAN", "FO", "NA"], null, ["nasal"]),

        // === Complex: CVC (codas R / S / L) ===
        new("SOL", ["SOL"], "sol", ["cvc"], "ol"),
        new("FAROL", ["FA", "ROL"], null, ["cvc"], "ol"),
        new("MAR", ["MAR"], null, ["cvc"], "ar"),
        new("LAR", ["LAR"], null, ["cvc"], "ar"),
        new("COLAR", ["CO", "LAR"], null, ["cvc"], "ar"),
        new("POMAR", ["PO", "MAR"], null, ["cvc"], "ar"),
        new("MEL", ["MEL"], null, ["cvc"], "el"),
        new("PAPEL", ["PA", "PEL"], null, ["cvc"], "el"),
        new("PASTEL", ["PAS", "TEL"], null, ["cvc"], "el"),
        new("ANEL", ["A", "NEL"], null, ["cvc", "vogal_inicial"], "el"),
        new("CARTA", ["CAR", "TA"], null, ["cvc"]),
        new("FESTA", ["FES", "TA"], null, ["cvc"], "esta"),
        new("CESTA", ["CES", "TA"], null, ["cvc"], "esta"),
        new("BARCO", ["BAR", "CO"], null, ["cvc"]),
        new("PORTA", ["POR", "TA"], null, ["cvc"], "orta"),
        new("HORTA", ["HOR", "TA"], null, ["cvc"], "orta"),
        new("TORTA", ["TOR", "TA"], null, ["cvc"], "orta"),
        new("COR", ["COR"], null, ["cvc"], "or"),
        new("AMOR", ["A", "MOR"], null, ["cvc", "vogal_inicial"], "or"),
        new("SORVETE", ["SOR", "VE", "TE"], null, ["cvc"], "ete"),
        new("CORTINA", ["COR", "TI", "NA"], null, ["cvc"], "ina"),
        new("ESCADA", ["ES", "CA", "DA"], null, ["cvc", "vogal_inicial"], "ada"),

        // === Complex: CCV (consonant blends) ===
        new("PRATO", ["PRA", "TO"], "prato", ["ccv"], "ato"),
        new("FLOR", ["FLOR"], "flor", ["ccv", "cvc"], "or"),
        new("TREM", ["TREM"], "trem", ["ccv", "nasal"]),
        new("ESTRELA", ["ES", "TRE", "LA"], "estrela", ["ccv", "cvc", "vogal_inicial"], "ela"),
        new("ZEBRA", ["ZE", "BRA"], "zebra", ["ccv"]),
        new("BRUXA", ["BRU", "XA"], null, ["ccv"]),
        new("PLACA", ["PLA", "CA"], null, ["ccv"], "aca"),
        new("CRAVO", ["CRA", "VO"], null, ["ccv"]),
        new("BRASA", ["BRA", "SA"], null, ["ccv"], "asa"),
        new("TRAPO", ["TRA", "PO"], null, ["ccv"], "apo"),
        new("TROPA", ["TRO", "PA"], null, ["ccv"], "opa"),
        new("FLORESTA", ["FLO", "RES", "TA"], null, ["ccv", "cvc"], "esta"),
        new("BLOCO", ["BLO", "CO"], null, ["ccv"]),
        new("LIVRO", ["LI", "VRO"], null, ["ccv"]),
        new("TIGRE", ["TI", "GRE"], null, ["ccv"]),
        new("DRAGÃO", ["DRA", "GÃO"], null, ["ccv", "nasal"], "ao"),
        new("FRUTA", ["FRU", "TA"], null, ["ccv"]),
        new("GRAMA", ["GRA", "MA"], null, ["ccv"]),
        new("CLIMA", ["CLI", "MA"], null, ["ccv"]),
        new("PEDRA", ["PE", "DRA"], null, ["ccv"]),
        new("COBRA", ["CO", "BRA"], null, ["ccv"]),
        new("PRAIA", ["PRAI", "A"], null, ["ccv"]),
        new("CRIANÇA", ["CRI", "AN", "ÇA"], null, ["ccv", "nasal"]),
    ];

    private static readonly Dictionary<string, WordEntry> WordMap =
        Words.ToDictionary(w => w.Word, StringComparer.OrdinalIgnoreCase);

    public static WordEntry? FindWord(string word) =>
        WordMap.TryGetValue(word.Trim(), out var entry) ? entry : null;

    public static IReadOnlyList<WordEntry> ByTag(string tag) =>
        Words.Where(w => w.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)).ToList();

    public static IReadOnlyList<WordEntry> PicturedWords() =>
        Words.Where(w => w.ImageKey is not null).ToList();

    public static LetterCue? TryGetLetterCue(string letter) =>
        LetterCueMap.TryGetValue(letter.Trim(), out var cue) ? cue : null;

    public static LetterCue GetLetterCue(string letter) =>
        TryGetLetterCue(letter) ?? throw new KeyNotFoundException($"Unknown letter cue: {letter}");

    public static string LetterSpeech(string letter) =>
        LetterNamesPtBr.TryGetValue(letter.Trim(), out var spoken)
            ? spoken
            : letter.ToLowerInvariant();
}
