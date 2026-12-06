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
/// Curated, proofread bank of 150 child-friendly Brazilian Portuguese sentences (75 simple + 75 comprehension)
/// for <c>F.FRASE_SIMPLES</c> and <c>F.COMPREENSAO</c> (Stage P-05 / A-12).
/// Every non-null image key strictly references <see cref="Art.ArtKeys.Words"/>.
/// </summary>
public static class SentenceBank
{
    public static readonly IReadOnlyList<SentenceEntry> All =
    [
        // =====================================================================
        // F.FRASE_SIMPLES — 75 short, clear 3–4 word pt-BR sentences
        // =====================================================================
        new("O SAPO PULA.", "QUEM PULA?", "SAPO", "sapo", [("GATO", "gato"), ("PATO", "pato"), ("RATO", "rato")], IsSimple: true),
        new("A BOLA ROLA.", "O QUE ROLA?", "BOLA", "bola", [("PIPA", "pipa"), ("MALA", "mala"), ("CASA", "casa")], IsSimple: true),
        new("O PATO NADA.", "QUEM NADA?", "PATO", "pato", [("TATU", "tatu"), ("VACA", "vaca"), ("GATO", "gato")], IsSimple: true),
        new("A PIPA VOA.", "O QUE VOA?", "PIPA", "pipa", [("BOLA", "bola"), ("DADO", "dado"), ("CARRO", "carro")], IsSimple: true),
        new("O GATO MIA.", "QUEM MIA?", "GATO", "gato", [("SAPO", "sapo"), ("BOTO", "boto"), ("ZEBRA", "zebra")], IsSimple: true),
        new("A LUA BRILHA.", "O QUE BRILHA?", "LUA", "lua", [("CHUVA", "chuva"), ("ILHA", "ilha"), ("MALA", "mala")], IsSimple: true),
        new("O SOL ESQUENTA.", "O QUE ESQUENTA?", "SOL", "sol", [("CHUVA", "chuva"), ("LUA", "lua"), ("PEIXE", "peixe")], IsSimple: true),
        new("A VACA COME.", "QUEM COME?", "VACA", "vaca", [("FOCA", "foca"), ("RATO", "rato"), ("ARARA", "arara")], IsSimple: true),
        new("O TREM APITA.", "O QUE APITA?", "TREM", "trem", [("PRATO", "prato"), ("CHAVE", "chave"), ("NINHO", "ninho")], IsSimple: true),
        new("A FLOR CHEIRA.", "O QUE CHEIRA?", "FLOR", "flor", [("DADO", "dado"), ("FACA", "faca"), ("CARRO", "carro")], IsSimple: true),
        new("O PEIXE NADA.", "QUEM NADA?", "PEIXE", "peixe", [("MACACO", "macaco"), ("TUCANO", "tucano"), ("ONÇA", "onca")], IsSimple: true),
        new("A CHUVA CAI.", "O QUE CAI?", "CHUVA", "chuva", [("CASA", "casa"), ("ILHA", "ilha"), ("VACA", "vaca")], IsSimple: true),
        new("O CARRO ANDA.", "O QUE ANDA?", "CARRO", "carro", [("CASA", "casa"), ("OVO", "ovo"), ("CAJU", "caju")], IsSimple: true),
        new("A ABELHA ZUMBE.", "QUEM ZUMBE?", "ABELHA", "abelha", [("SAPO", "sapo"), ("TATU", "tatu"), ("FOCA", "foca")], IsSimple: true),
        new("O RATO CORRE.", "QUEM CORRE?", "RATO", "rato", [("OVO", "ovo"), ("COCO", "coco"), ("NAVIO", "navio")], IsSimple: true),

        // 16–35: Fauna & nature of Brazil
        new("A ARARA CANTA.", "QUEM CANTA?", "ARARA", "arara", [("TATU", "tatu"), ("SAPO", "sapo"), ("PEIXE", "peixe")], IsSimple: true),
        new("O BOTO SALTA.", "QUEM SALTA?", "BOTO", "boto", [("RATO", "rato"), ("VACA", "vaca"), ("GATO", "gato")], IsSimple: true),
        new("O TUCANO VOA.", "QUEM VOA?", "TUCANO", "tucano", [("TATU", "tatu"), ("ONÇA", "onca"), ("FOCA", "foca")], IsSimple: true),
        new("A FOCA BATE PALMA.", "QUEM BATE PALMA?", "FOCA", "foca", [("VACA", "vaca"), ("ZEBRA", "zebra"), ("PATO", "pato")], IsSimple: true),
        new("O TATU CAVA.", "QUEM CAVA?", "TATU", "tatu", [("BOTO", "boto"), ("ARARA", "arara"), ("PEIXE", "peixe")], IsSimple: true),
        new("O MACACO SALTA.", "QUEM SALTA?", "MACACO", "macaco", [("NAVIO", "navio"), ("CARRO", "carro"), ("PRATO", "prato")], IsSimple: true),
        new("A ONÇA RUGE.", "QUEM RUGE?", "ONÇA", "onca", [("ABELHA", "abelha"), ("PATO", "pato"), ("RATO", "rato")], IsSimple: true),
        new("A ZEBRA CORRE.", "QUEM CORRE?", "ZEBRA", "zebra", [("ILHA", "ilha"), ("FLOR", "flor"), ("CASA", "casa")], IsSimple: true),
        new("O JACARÉ BOIA.", "QUEM BOIA?", "JACARÉ", "jacare", [("GATO", "gato"), ("TUCANO", "tucano"), ("VACA", "vaca")], IsSimple: true),
        new("O ELEFANTE ANDA.", "QUEM ANDA?", "ELEFANTE", "elefante", [("PIPA", "pipa"), ("BOLA", "bola"), ("LUA", "lua")], IsSimple: true),
        new("O HIPOPÓTAMO MERGULHA.", "QUEM MERGULHA?", "HIPOPÓTAMO", "hipopotamo", [("TUCANO", "tucano"), ("ARARA", "arara"), ("ABELHA", "abelha")], IsSimple: true),
        new("A ESTRELA PISCA.", "O QUE PISCA?", "ESTRELA", "estrela", [("MALA", "mala"), ("CHAVE", "chave"), ("PRATO", "prato")], IsSimple: true),
        new("O NAVIO NAVEGA.", "O QUE NAVEGA?", "NAVIO", "navio", [("CARRO", "carro"), ("TREM", "trem"), ("DADO", "dado")], IsSimple: true),
        new("O COCO CAI.", "O QUE CAI?", "COCO", "coco", [("CASA", "casa"), ("SOL", "sol"), ("LUA", "lua")], IsSimple: true),
        new("A BANANA AMADURECE.", "O QUE AMADURECE?", "BANANA", "banana", [("CHAVE", "chave"), ("DADO", "dado"), ("BOLA", "bola")], IsSimple: true),
        new("O CAJU É DOCE.", "O QUE É DOCE?", "CAJU", "caju", [("FACA", "faca"), ("MALA", "mala"), ("CARRO", "carro")], IsSimple: true),
        new("A UVA É ROXA.", "O QUE É ROXA?", "UVA", "uva", [("LEITE", "leite"), ("SOL", "sol"), ("OVO", "ovo")], IsSimple: true),
        new("O ABACAXI TEM COROA.", "O QUE TEM COROA?", "ABACAXI", "abacaxi", [("BOLA", "bola"), ("PIPA", "pipa"), ("DADO", "dado")], IsSimple: true),
        new("O MILHO É AMARELO.", "O QUE É AMARELO?", "MILHO", "milho", [("NAVIO", "navio"), ("GATO", "gato"), ("ZEBRA", "zebra")], IsSimple: true),
        new("O OVO QUEBROU.", "O QUE QUEBROU?", "OVO", "ovo", [("ILHA", "ilha"), ("SOL", "sol"), ("CHUVA", "chuva")], IsSimple: true),

        // 36–55: Home, food, play & school
        new("A CASA É BONITA.", "O QUE É BONITA?", "CASA", "casa", [("RATO", "rato"), ("SAPO", "sapo"), ("PATO", "pato")], IsSimple: true),
        new("A MALA ESTÁ CHEIA.", "O QUE ESTÁ CHEIA?", "MALA", "mala", [("LUA", "lua"), ("FLOR", "flor"), ("PIPA", "pipa")], IsSimple: true),
        new("A CHAVE ABRE A PORTA.", "O QUE ABRE A PORTA?", "CHAVE", "chave", [("BOLA", "bola"), ("PETECA", "peteca"), ("PIPOCA", "pipoca")], IsSimple: true),
        new("O DADO ROLA.", "O QUE ROLA?", "DADO", "dado", [("CASA", "casa"), ("NINHO", "ninho"), ("ILHA", "ilha")], IsSimple: true),
        new("A BONECA SORRI.", "QUEM SORRI?", "BONECA", "boneca", [("FACA", "faca"), ("PRATO", "prato"), ("TREM", "trem")], IsSimple: true),
        new("A PETECA SOBE.", "O QUE SOBE?", "PETECA", "peteca", [("VACA", "vaca"), ("TATU", "tatu"), ("CARRO", "carro")], IsSimple: true),
        new("A PIPOCA PULA.", "O QUE PULA?", "PIPOCA", "pipoca", [("CASA", "casa"), ("MALA", "mala"), ("ILHA", "ilha")], IsSimple: true),
        new("O PÃO É QUENTE.", "O QUE É QUENTE?", "PÃO", "pao", [("CHUVA", "chuva"), ("BOTO", "boto"), ("PEIXE", "peixe")], IsSimple: true),
        new("O QUEIJO É BOM.", "O QUE É BOM?", "QUEIJO", "queijo", [("CHAVE", "chave"), ("DADO", "dado"), ("FACA", "faca")], IsSimple: true),
        new("O LEITE É BRANCO.", "O QUE É BRANCO?", "LEITE", "leite", [("CAJU", "caju"), ("UVA", "uva"), ("MILHO", "milho")], IsSimple: true),
        new("O SUCO ESTÁ GELADO.", "O QUE ESTÁ GELADO?", "SUCO", "suco", [("SOL", "sol"), ("FOGUEIRA", "fogueira"), ("PÃO", "pao")], IsSimple: true),
        new("A XÍCARA É AZUL.", "O QUE É AZUL?", "XÍCARA", "xicara", [("BANANA", "banana"), ("MILHO", "milho"), ("SOL", "sol")], IsSimple: true),
        new("O PRATO ESTÁ LIMPO.", "O QUE ESTÁ LIMPO?", "PRATO", "prato", [("SAPO", "sapo"), ("MACACO", "macaco"), ("ZEBRA", "zebra")], IsSimple: true),
        new("A FACA CORTA O PÃO.", "O QUE CORTA O PÃO?", "FACA", "faca", [("BOLA", "bola"), ("PIPA", "pipa"), ("PETECA", "peteca")], IsSimple: true),
        new("A FOGUEIRA AQUECE.", "O QUE AQUECE?", "FOGUEIRA", "fogueira", [("CHUVA", "chuva"), ("SUCO", "suco"), ("PEIXE", "peixe")], IsSimple: true),
        new("O NINHO É MACIO.", "O QUE É MACIO?", "NINHO", "ninho", [("DADO", "dado"), ("CARRO", "carro"), ("TREM", "trem")], IsSimple: true),
        new("A ILHA É VERDE.", "O QUE É VERDE?", "ILHA", "ilha", [("OVO", "ovo"), ("LEITE", "leite"), ("QUEIJO", "queijo")], IsSimple: true),
        new("A BOLA É NOVA.", "O QUE É NOVA?", "BOLA", "bola", [("VACA", "vaca"), ("GATO", "gato"), ("ONÇA", "onca")], IsSimple: true),
        new("O GATO DORME.", "QUEM DORME?", "GATO", "gato", [("PRATO", "prato"), ("CHAVE", "chave"), ("NAVIO", "navio")], IsSimple: true),
        new("O PATO GRASNA.", "QUEM GRASNA?", "PATO", "pato", [("MALA", "mala"), ("CASA", "casa"), ("PIPA", "pipa")], IsSimple: true),

        // 56–75: Pindorama Sonora & joyful reading sentences (simple 3–4 words)
        new("LALÁ VOA ALTO.", "QUEM VOA ALTO?", "LALÁ", "arara", [("SAPO", "sapo"), ("TATU", "tatu"), ("RATO", "rato")], IsSimple: true),
        new("LUCAS LÊ BEM.", "QUEM LÊ BEM?", "LUCAS", null, [("PATO", "pato"), ("GATO", "gato"), ("FOCA", "foca")], IsSimple: true),
        new("BIA DESENHA FLORES.", "O QUE BIA DESENHA?", "FLORES", "flor", [("CARROS", "carro"), ("DADOS", "dado"), ("CHAVES", "chave")], IsSimple: true),
        new("TICO TOCA O BICO.", "QUEM TOCA O BICO?", "TICO", "tucano", [("CAJU", "caju"), ("GATO", "gato"), ("BOTO", "boto")], IsSimple: true),
        new("CAJU PULA ALTO.", "QUEM PULA ALTO?", "CAJU", "sapo", [("NAVIO", "navio"), ("CASA", "casa"), ("MALA", "mala")], IsSimple: true),
        new("PIPOCA NADA RÁPIDO.", "QUEM NADA RÁPIDO?", "PIPOCA", "boto", [("VACA", "vaca"), ("ZEBRA", "zebra"), ("TATU", "tatu")], IsSimple: true),
        new("O VENTO SOPRA.", "O QUE SOPRA?", "VENTO", null, [("PRATO", "prato"), ("OVO", "ovo"), ("DADO", "dado")], IsSimple: true),
        new("O FAROL ACENDE.", "O QUE ACENDE?", "FAROL", null, [("SAPO", "sapo"), ("PATO", "pato"), ("GATO", "gato")], IsSimple: true),
        new("A MÚSICA TOCA.", "O QUE TOCA?", "MÚSICA", null, [("MALA", "mala"), ("ILHA", "ilha"), ("CASA", "casa")], IsSimple: true),
        new("O LIVRO ABRE.", "O QUE ABRE?", "LIVRO", null, [("PEIXE", "peixe"), ("BOTO", "boto"), ("ONÇA", "onca")], IsSimple: true),
        new("A ONDA QUEBRA.", "O QUE QUEBRA?", "ONDA", null, [("ARARA", "arara"), ("TUCANO", "tucano"), ("MACACO", "macaco")], IsSimple: true),
        new("O RIO CORRE.", "O QUE CORRE?", "RIO", null, [("PRATO", "prato"), ("XÍCARA", "xicara"), ("CHAVE", "chave")], IsSimple: true),
        new("A NOITE CHEGA.", "O QUE CHEGA?", "NOITE", "lua", [("COCO", "coco"), ("MILHO", "milho"), ("CAJU", "caju")], IsSimple: true),
        new("O DIA CLAREIA.", "O QUE CLAREIA?", "DIA", "sol", [("MALA", "mala"), ("DADO", "dado"), ("FACA", "faca")], IsSimple: true),
        new("A FLOR ABRE.", "O QUE ABRE?", "FLOR", "flor", [("TATU", "tatu"), ("RATO", "rato"), ("BOTO", "boto")], IsSimple: true),
        new("A CHUVA MOLHA.", "O QUE MOLHA?", "CHUVA", "chuva", [("PÃO", "pao"), ("QUEIJO", "queijo"), ("PIPOCA", "pipoca")], IsSimple: true),
        new("A ABELHA FAZ MEL.", "QUEM FAZ MEL?", "ABELHA", "abelha", [("FOCA", "foca"), ("ZEBRA", "zebra"), ("JACARÉ", "jacare")], IsSimple: true),
        new("O TREM CORRE.", "O QUE CORRE?", "TREM", "trem", [("ILHA", "ilha"), ("NINHO", "ninho"), ("CASA", "casa")], IsSimple: true),
        new("A PIPA SOBE.", "O QUE SOBE?", "PIPA", "pipa", [("OVO", "ovo"), ("COCO", "coco"), ("SAPO", "sapo")], IsSimple: true),
        new("A LUA SORRI.", "O QUE SORRI?", "LUA", "lua", [("CARRO", "carro"), ("NAVIO", "navio"), ("TREM", "trem")], IsSimple: true),

        // =====================================================================
        // F.COMPREENSAO — 75 rich Brazilian comprehension sentences (4–7 words)
        // =====================================================================
        new("O GATO BEBE LEITE.", "O QUE O GATO BEBE?", "LEITE", "leite", [("SUCO", "suco"), ("PIPA", "pipa"), ("QUEIJO", "queijo")], IsSimple: false),
        new("O MACACO COME BANANA.", "O QUE O MACACO COME?", "BANANA", "banana", [("MILHO", "milho"), ("QUEIJO", "queijo"), ("PIPOCA", "pipoca")], IsSimple: false),
        new("A ARARA VOA NA FLORESTA.", "QUEM VOA NA FLORESTA?", "ARARA", "arara", [("BOTO", "boto"), ("TATU", "tatu"), ("JACARÉ", "jacare")], IsSimple: false),
        new("O BOTO NADA NO RIO.", "ONDE O BOTO NADA?", "RIO", null, [("ILHA", "ilha"), ("CASA", "casa"), ("PRAIA", null)], IsSimple: false),
        new("A MENINA BRINCA DE PETECA.", "COM O QUE A MENINA BRINCA?", "PETECA", "peteca", [("BONECA", "boneca"), ("BOLA", "bola"), ("DADO", "dado")], IsSimple: false),
        new("NA FESTA JUNINA TEM PIPOCA.", "O QUE TEM NA FESTA JUNINA?", "PIPOCA", "pipoca", [("ABACAXI", "abacaxi"), ("PEIXE", "peixe"), ("UVA", "uva")], IsSimple: false),
        new("O RATO ACHOU UM QUEIJO.", "O QUE O RATO ACHOU?", "QUEIJO", "queijo", [("PÃO", "pao"), ("COCO", "coco"), ("OVO", "ovo")], IsSimple: false),
        new("A FOGUEIRA ILUMINA O ARRAIAL.", "O QUE ILUMINA O ARRAIAL?", "FOGUEIRA", "fogueira", [("CHUVA", "chuva"), ("MALA", "mala"), ("NAVIO", "navio")], IsSimple: false),
        new("O TUCANO GOSTA DE CAJU.", "DE QUAL FRUTA O TUCANO GOSTA?", "CAJU", "caju", [("UVA", "uva"), ("ABACAXI", "abacaxi"), ("BANANA", "banana")], IsSimple: false),
        new("O PASSARINHO FAZ SEU NINHO.", "O QUE O PASSARINHO FAZ?", "NINHO", "ninho", [("CARRO", "carro"), ("PRATO", "prato"), ("TREM", "trem")], IsSimple: false),
        new("NO CAFÉ TEM PÃO QUENTINHO.", "O QUE TEM NO CAFÉ?", "PÃO", "pao", [("MILHO", "milho"), ("FLOR", "flor"), ("PIPA", "pipa")], IsSimple: false),
        new("A ESTRELA BRILHA NO CÉU.", "ONDE A ESTRELA BRILHA?", "CÉU", null, [("RIO", null), ("CASA", "casa"), ("ILHA", "ilha")], IsSimple: false),
        new("O ELEFANTE BEBE SUCO DOCE.", "O QUE O ELEFANTE BEBE?", "SUCO", "suco", [("LEITE", "leite"), ("XÍCARA", "xicara"), ("OVO", "ovo")], IsSimple: false),
        new("O JACARÉ DESCANSA NA ILHA.", "ONDE O JACARÉ DESCANSA?", "ILHA", "ilha", [("TREM", "trem"), ("CASA", "casa"), ("NAVIO", "navio")], IsSimple: false),
        new("A ONÇA CORRE PELA MATA.", "QUEM CORRE PELA MATA?", "ONÇA", "onca", [("FOCA", "foca"), ("ZEBRA", "zebra"), ("HIPOPÓTAMO", "hipopotamo")], IsSimple: false),

        // 16–35: Brazilian culture, seasons, food & animals
        new("O MENINO SOLTA PIPA NO VENTO.", "O QUE O MENINO SOLTA?", "PIPA", "pipa", [("BOLA", "bola"), ("MALA", "mala"), ("CHAVE", "chave")], IsSimple: false),
        new("A VACA PASTA PERTO DA CASA.", "ONDE A VACA PASTA?", "CASA", "casa", [("ILHA", "ilha"), ("NAVIO", "navio"), ("TREM", "trem")], IsSimple: false),
        new("O PEIXE PULA NA ÁGUA CLARA.", "QUEM PULA NA ÁGUA?", "PEIXE", "peixe", [("GATO", "gato"), ("RATO", "rato"), ("TATU", "tatu")], IsSimple: false),
        new("A ABELHA VISITA A FLOR AMARELA.", "O QUE A ABELHA VISITA?", "FLOR", "flor", [("CASA", "casa"), ("FACA", "faca"), ("MALA", "mala")], IsSimple: false),
        new("O SAPO CANTA DEPOIS DA CHUVA.", "QUANDO O SAPO CANTA?", "CHUVA", "chuva", [("SOL", "sol"), ("FOGUEIRA", "fogueira"), ("MALA", "mala")], IsSimple: false),
        new("A MENINA GUARDA A BONECA NA MALA.", "ONDE ELA GUARDA A BONECA?", "MALA", "mala", [("XÍCARA", "xicara"), ("PRATO", "prato"), ("NINHO", "ninho")], IsSimple: false),
        new("O COZINHEIRO ASSA MILHO NA BRASA.", "O QUE O COZINHEIRO ASSA?", "MILHO", "milho", [("LEITE", "leite"), ("SUCO", "suco"), ("CHAVE", "chave")], IsSimple: false),
        new("O PATO NADA NA LAGOA CALMA.", "QUEM NADA NA LAGOA?", "PATO", "pato", [("MACACO", "macaco"), ("ZEBRA", "zebra"), ("ONÇA", "onca")], IsSimple: false),
        new("A VOVÓ SERVE CHÁ NA XÍCARA.", "ONDE A VOVÓ SERVE CHÁ?", "XÍCARA", "xicara", [("MALA", "mala"), ("BOLA", "bola"), ("PIPA", "pipa")], IsSimple: false),
        new("O PAI FAZ SUCO DE ABACAXI.", "DE QUAL FRUTA É O SUCO?", "ABACAXI", "abacaxi", [("COCO", "coco"), ("BANANA", "banana"), ("UVA", "uva")], IsSimple: false),
        new("NA PRAIA BEBEMOS ÁGUA DE COCO.", "O QUE BEBEMOS NA PRAIA?", "COCO", "coco", [("QUEIJO", "queijo"), ("MILHO", "milho"), ("PÃO", "pao")], IsSimple: false),
        new("O NAVIO CHEGA PERTO DA ILHA.", "ONDE O NAVIO CHEGA?", "ILHA", "ilha", [("CASA", "casa"), ("NINHO", "ninho"), ("PRATO", "prato")], IsSimple: false),
        new("A CRIANÇA JOGA BOLA NO QUINTAL.", "O QUE A CRIANÇA JOGA?", "BOLA", "bola", [("CHAVE", "chave"), ("XÍCARA", "xicara"), ("FACA", "faca")], IsSimple: false),
        new("O TREM PASSA PELA PONTE ALTA.", "O QUE PASSA PELA PONTE?", "TREM", "trem", [("BOTO", "boto"), ("PEIXE", "peixe"), ("PATO", "pato")], IsSimple: false),
        new("A CHUVA REGOU TODA A FLORESTA.", "O QUE REGOU A FLORESTA?", "CHUVA", "chuva", [("FOGUEIRA", "fogueira"), ("LUA", "lua"), ("PIPOCA", "pipoca")], IsSimple: false),
        new("O SOL AQUECE A AREIA DA PRAIA.", "O QUE AQUECE A AREIA?", "SOL", "sol", [("LUA", "lua"), ("CHUVA", "chuva"), ("PEIXE", "peixe")], IsSimple: false),
        new("A LUA CLAREOU O CAMINHO DA MATA.", "O QUE CLAREOU O CAMINHO?", "LUA", "lua", [("MALA", "mala"), ("CHAVE", "chave"), ("CARRO", "carro")], IsSimple: false),
        new("O TATU SE ESCONDE NA TOCA.", "QUEM SE ESCONDE NA TOCA?", "TATU", "tatu", [("ARARA", "arara"), ("TUCANO", "tucano"), ("BOTO", "boto")], IsSimple: false),
        new("A FOCA BRINCA COM A BOLA AZUL.", "COM O QUE A FOCA BRINCA?", "BOLA", "bola", [("FACA", "faca"), ("PRATO", "prato"), ("CHAVE", "chave")], IsSimple: false),
        new("O HIPOPÓTAMO DESCANSA PERTO DO RIO.", "QUEM DESCANSA PERTO DO RIO?", "HIPOPÓTAMO", "hipopotamo", [("ABELHA", "abelha"), ("RATO", "rato"), ("GATO", "gato")], IsSimple: false),

        // 36–55: Digraphs & complex syllables in meaningful context (Islands 3–5)
        new("A CHAVE DOURADA ABRIU O BAÚ.", "O QUE ABRIU O BAÚ?", "CHAVE", "chave", [("FLOR", "flor"), ("PIPA", "pipa"), ("BOLA", "bola")], IsSimple: false),
        new("O CARRO VERMELHO PASSOU NA RUA.", "O QUE PASSOU NA RUA?", "CARRO", "carro", [("NAVIO", "navio"), ("BOTO", "boto"), ("PEIXE", "peixe")], IsSimple: false),
        new("O PASSARINHO CANTAVA NO GALHO ALTO.", "QUEM CANTAVA NO GALHO?", "PASSARINHO", null, [("SAPO", "sapo"), ("TATU", "tatu"), ("JACARÉ", "jacare")], IsSimple: false),
        new("A GALINHA BOTOU UM OVO NO NINHO.", "O QUE A GALINHA BOTOU?", "OVO", "ovo", [("COCO", "coco"), ("DADO", "dado"), ("CAJU", "caju")], IsSimple: false),
        new("O QUEIJO MINAS ESTÁ NO PRATO.", "ONDE ESTÁ O QUEIJO MINAS?", "PRATO", "prato", [("MALA", "mala"), ("CARRO", "carro"), ("TREM", "trem")], IsSimple: false),
        new("A FOGUEIRA ESTALA NA NOITE JUNINA.", "O QUE ESTALA NA NOITE JUNINA?", "FOGUEIRA", "fogueira", [("CHUVA", "chuva"), ("ILHA", "ilha"), ("LUA", "lua")], IsSimple: false),
        new("A ABELHA VOOU ATÉ A COLMEIA.", "QUEM VOOU ATÉ A COLMEIA?", "ABELHA", "abelha", [("VACA", "vaca"), ("ONÇA", "onca"), ("ZEBRA", "zebra")], IsSimple: false),
        new("O MILHO VERDE VIROU PIPOCA QUENTE.", "O QUE O MILHO VIROU?", "PIPOCA", "pipoca", [("LEITE", "leite"), ("SUCO", "suco"), ("QUEIJO", "queijo")], IsSimple: false),
        new("A CHUVA FINA CAIU SOBRE A ILHA.", "ONDE A CHUVA FINA CAIU?", "ILHA", "ilha", [("XÍCARA", "xicara"), ("DADO", "dado"), ("PRATO", "prato")], IsSimple: false),
        new("O COELHO PULOU PERTO DA FLOR.", "PERTO DE QUE O COELHO PULOU?", "FLOR", "flor", [("NAVIO", "navio"), ("TREM", "trem"), ("FOGUEIRA", "fogueira")], IsSimple: false),
        new("O CACHORRO CORREU ATRÁS DA BOLA.", "ATRÁS DE QUE ELE CORREU?", "BOLA", "bola", [("LUA", "lua"), ("ESTRELA", "estrela"), ("CHUVA", "chuva")], IsSimple: false),
        new("A MENINA COLHEU UVA NO POMAR.", "O QUE A MENINA COLHEU?", "UVA", "uva", [("OVO", "ovo"), ("PÃO", "pao"), ("QUEIJO", "queijo")], IsSimple: false),
        new("O GATO SUBIU NO MURO DA CASA.", "ONDE O GATO SUBIU?", "MURO", null, [("NAVIO", "navio"), ("RIO", null), ("PRATO", "prato")], IsSimple: false),
        new("A ZEBRA TEM LISTRAS PRETAS E BRANCAS.", "QUAL ANIMAL TEM LISTRAS?", "ZEBRA", "zebra", [("FOCA", "foca"), ("SAPO", "sapo"), ("PATO", "pato")], IsSimple: false),
        new("O DADO CAIU EM CIMA DA MESA.", "O QUE CAIU NA MESA?", "DADO", "dado", [("VACA", "vaca"), ("TREM", "trem"), ("NAVIO", "navio")], IsSimple: false),
        new("NO LANCHE COMEMOS PÃO COM QUEIJO.", "O QUE COMEMOS COM PÃO?", "QUEIJO", "queijo", [("CHAVE", "chave"), ("PIPA", "pipa"), ("PETECA", "peteca")], IsSimple: false),
        new("A BONECA DE PANO TEM CHAPÉU.", "QUEM TEM CHAPÉU?", "BONECA", "boneca", [("FACA", "faca"), ("PRATO", "prato"), ("DADO", "dado")], IsSimple: false),
        new("O ELEFANTE MOLHOU A FLOR COM ÁGUA.", "QUEM MOLHOU A FLOR?", "ELEFANTE", "elefante", [("RATO", "rato"), ("GATO", "gato"), ("SAPO", "sapo")], IsSimple: false),
        new("A ESTRELA GUIOU O BARCO NO MAR.", "O QUE GUIOU O BARCO?", "ESTRELA", "estrela", [("MALA", "mala"), ("PIPOCA", "pipoca"), ("XÍCARA", "xicara")], IsSimple: false),
        new("O MACACO DIVIDIU A BANANA COM O AMIGO.", "O QUE O MACACO DIVIDIU?", "BANANA", "banana", [("CHAVE", "chave"), ("DADO", "dado"), ("CARRO", "carro")], IsSimple: false),

        // 56–75: Pindorama Sonora lore & Brazilian storytelling (Islands 1–5)
        new("LALÁ ACENDEU O FAROL DAS VOGAIS.", "O QUE LALÁ ACENDEU?", "FAROL", null, [("CARRO", "carro"), ("PRATO", "prato"), ("MALA", "mala")], IsSimple: false),
        new("TICO TUCANO ENCONTROU UM CAJU MADURO.", "O QUE TICO TUCANO ENCONTROU?", "CAJU", "caju", [("DADO", "dado"), ("CHAVE", "chave"), ("TREM", "trem")], IsSimple: false),
        new("LUCAS GUARDOU A LUPA NA MOCHILA.", "O QUE LUCAS GUARDOU?", "LUPA", null, [("VACA", "vaca"), ("PATO", "pato"), ("PEIXE", "peixe")], IsSimple: false),
        new("BIA ESCREVEU UMA HISTÓRIA NO CADERNO.", "ONDE BIA ESCREVEU A HISTÓRIA?", "CADERNO", null, [("PRATO", "prato"), ("XÍCARA", "xicara"), ("NAVIO", "navio")], IsSimple: false),
        new("CAJU SAPO PULOU NA FOLHA VERDE.", "QUEM PULOU NA FOLHA?", "CAJU", "sapo", [("ONÇA", "onca"), ("ELEFANTE", "elefante"), ("ZEBRA", "zebra")], IsSimple: false),
        new("DONA CAPIVARA TOCOU SANFONA NO ARRAIAL.", "O QUE DONA CAPIVARA TOCOU?", "SANFONA", null, [("BOLA", "bola"), ("PIPA", "pipa"), ("PETECA", "peteca")], IsSimple: false),
        new("PIPOCA DEU UMA PIRUETA NO RIO.", "ONDE PIPOCA DEU UMA PIRUETA?", "RIO", null, [("CASA", "casa"), ("MALA", "mala"), ("TREM", "trem")], IsSimple: false),
        new("O SACI GIROU NO REDEMOINHO DE FOLHAS.", "QUEM GIROU NO REDEMOINHO?", "SACI", null, [("PATO", "pato"), ("FOCA", "foca"), ("VACA", "vaca")], IsSimple: false),
        new("O BOI ESTRELA DANÇOU COM FITAS COLORIDAS.", "QUEM DANÇOU COM FITAS?", "BOI ESTRELA", null, [("RATO", "rato"), ("GATO", "gato"), ("PEIXE", "peixe")], IsSimple: false),
        new("A BRISA FALANTE TROUXE COR À ILHA.", "O QUE A BRISA TROUXE?", "COR", null, [("FACA", "faca"), ("CARRO", "carro"), ("DADO", "dado")], IsSimple: false),
        new("NA PRAIA DAS VOGAIS AS ONDAS CANTAM.", "ONDE AS ONDAS CANTAM?", "PRAIA", null, [("CASA", "casa"), ("MALA", "mala"), ("PRATO", "prato")], IsSimple: false),
        new("NA FLORESTA AS ÁRVORES FORMAM UM TÚNEL.", "O QUE FORMA UM TÚNEL?", "ÁRVORES", null, [("CHAVES", "chave"), ("XÍCARAS", "xicara"), ("DADOS", "dado")], IsSimple: false),
        new("AS BANDEIRINHAS COLOREM O CÉU DO ARRAIAL.", "O QUE COLORE O CÉU?", "BANDEIRINHAS", null, [("PEIXES", "peixe"), ("OVOS", "ovo"), ("CARROS", "carro")], IsSimple: false),
        new("OS VAGA-LUMES BRILHAM COMO PEQUENAS ESTRELAS.", "COMO OS VAGA-LUMES BRILHAM?", "ESTRELAS", "estrela", [("MALAS", "mala"), ("PRATOS", "prato"), ("FACAS", "faca")], IsSimple: false),
        new("A JANGADA DESLIZA SUAVE SOBRE O MAR.", "O QUE DESLIZA SOBRE O MAR?", "JANGADA", null, [("TREM", "trem"), ("CARRO", "carro"), ("CASA", "casa")], IsSimple: false),
        new("A CRIANÇA LEU A FRASE COM ALEGRIA.", "O QUE A CRIANÇA LEU?", "FRASE", null, [("BOLA", "bola"), ("PIPA", "pipa"), ("PETECA", "peteca")], IsSimple: false),
        new("NO SÍTIO DO FOLCLORE HÁ MUITAS CHARADAS.", "ONDE HÁ MUITAS CHARADAS?", "SÍTIO", null, [("PRATO", "prato"), ("XÍCARA", "xicara"), ("DADO", "dado")], IsSimple: false),
        new("LALÁ USA A BÚSSOLA PARA GUIAR AMIGOS.", "O QUE LALÁ USA PARA GUIAR?", "BÚSSOLA", null, [("PIPOCA", "pipoca"), ("BANANA", "banana"), ("QUEIJO", "queijo")], IsSimple: false),
        new("OS AMIGOS CELEBRARAM A VITÓRIA COM MÚSICA.", "COM O QUE ELES CELEBRARAM?", "MÚSICA", null, [("CHUVA", "chuva"), ("MALA", "mala"), ("FACA", "faca")], IsSimple: false),
        new("CADA PALAVRA LIDA ACENDE UMA NOVA LUZ.", "O QUE CADA PALAVRA ACENDE?", "LUZ", "estrela", [("MALA", "mala"), ("CHAVE", "chave"), ("CARRO", "carro")], IsSimple: false),
    ];

    public static readonly IReadOnlyList<SentenceEntry> Simple =
        All.Where(s => s.IsSimple).ToList();

    public static readonly IReadOnlyList<SentenceEntry> Comprehension =
        All.Where(s => !s.IsSimple).ToList();
}
