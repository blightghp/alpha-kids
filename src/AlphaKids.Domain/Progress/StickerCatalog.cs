namespace AlphaKids.Domain.Progress;

/// <summary>
/// A collectible "figurinha" for the <i>Caderno da Expedição</i> (Stage P-05, Doc 09 §1; expanded to 48 in v0.4.0-alpha.4).
/// Preserves the canonical 3-argument constructor and the exact 24 legacy keys (01–24) for 100% profile compatibility.
/// </summary>
/// <param name="Key">Art key drawn by the icon library and album atlases (prefix "fig_").</param>
/// <param name="Name">pt-BR display name.</param>
/// <param name="Fact">A short, child-friendly fact read aloud when the sticker is opened.</param>
/// <param name="IslandNumber">Pindorama Sonora island associated with this entry (1..6).</param>
/// <param name="FieldNote">Short narrative note from Bia's Caderno-Semente encouraging voluntary reading.</param>
/// <param name="Category">Collection seal category for album navigation and progress milestones.</param>
public sealed record Sticker(
    string Key,
    string Name,
    string Fact,
    int IslandNumber = 1,
    string FieldNote = "",
    string Category = "Fauna");

public static class StickerCatalog
{
    public const int StickersPerSpread = 12;

    /// <summary>Total number of double-page spreads in the 48-sticker album (4 spreads = 8 pages).</summary>
    public const int SpreadCount = 4;

    public static readonly IReadOnlyList<Sticker> All =
    [
        // ── Spread 1 (Páginas 1–2): Clássicos da Fauna Brasileira (Nº 01–12 — chaves legadas preservadas) ──
        new("fig_arara_azul", "Arara-azul", "A arara-azul é a maior arara do mundo e adora comer cocos de palmeira.", 1, "Caderno da Bia: Lalá carrega a bússola de latão da vovó no tornozelo e guia nossa expedição!", "Fauna"),
        new("fig_tucano", "Tucano", "O tucano tem um bico enorme, mas bem levinho!", 1, "Caderno da Bia: Tico Tucano estala o bico feito castanhola quando o Farol das Vogais acende!", "Fauna"),
        new("fig_onca_pintada", "Onça-pintada", "A onça-pintada é o maior felino das Américas e nada muito bem.", 2, "Caderno da Bia: Na Floresta Amazônica, até a onça para para ouvir o coro dos pássaros!", "Fauna"),
        new("fig_mico_leao", "Mico-leão-dourado", "O mico-leão-dourado tem pelo cor de ouro e vive na Mata Atlântica.", 2, "Caderno da Bia: Quando a luz bate no pelo dourado, parece que o sol pousou na árvore!", "Fauna"),
        new("fig_boto", "Boto-cor-de-rosa", "O boto-cor-de-rosa vive nos rios da Amazônia.", 4, "Caderno da Bia: Pipoca usa uma pétala de vitória-régia como boina torta quando faz piruetas!", "Fauna"),
        new("fig_tatu_bola", "Tatu-bola", "O tatu-bola vira uma bolinha para se proteger.", 3, "Caderno da Bia: O tatu-bola adora rolar no compasso da zabumba nas trilhas do sertão!", "Fauna"),
        new("fig_capivara", "Capivara", "A capivara é o maior roedor do mundo e é muito tranquila.", 3, "Caderno da Bia: Dona Capivara bate a patinha marcando cada sílaba na sua sanfona de 8 baixos!", "Fauna"),
        new("fig_jabuti", "Jabuti", "O jabuti anda devagarinho e pode viver muitos e muitos anos.", 2, "Caderno da Bia: Com calma e sem pressa, cada passo leva longe — igual aprender a ler!", "Fauna"),
        new("fig_peixe_boi", "Peixe-boi", "O peixe-boi é grandão, calmo e come plantas aquáticas.", 4, "Caderno da Bia: Os peixes-boi ajudam os viajantes a atravessar o Encontro das Águas em paz!", "Fauna"),
        new("fig_tamandua", "Tamanduá-bandeira", "O tamanduá-bandeira come formigas com sua língua comprida.", 3, "Caderno da Bia: Sua cauda parece uma bandeira fofinha balançando na brisa quente!", "Fauna"),
        new("fig_lobo_guara", "Lobo-guará", "O lobo-guará tem pernas longas e adora comer fruta-do-lobo.", 5, "Caderno da Bia: Ele caminha elegante pelas colinas douradas sob a luz das estrelas!", "Fauna"),
        new("fig_preguica", "Bicho-preguiça", "O bicho-preguiça passa quase o dia todo pendurado nas árvores.", 2, "Caderno da Bia: A preguiça sempre sorri lá do alto da Samaúma torcendo pela leitura!", "Fauna"),

        // ── Spread 2 (Páginas 3–4): Folclore, Festas & Cultura Brasileira (Nº 13–24 — chaves legadas preservadas) ──
        new("fig_saci", "Saci", "O Saci é um menino travesso de uma perna só e gorro vermelho.", 5, "Caderno da Bia: O Saci usa o Vento das Frases para espantar boatos e espalhar risadas!", "Folclore"),
        new("fig_curupira", "Curupira", "O Curupira protege a floresta e tem os pés virados para trás.", 2, "Caderno da Bia: Nenhuma máquina barulhenta consegue enganar o guardião das trilhas verdes!", "Folclore"),
        new("fig_iara", "Iara", "A Iara é a mãe-d'água que canta nos rios.", 4, "Caderno da Bia: O canto da Iara acorda os ecos mais bonitos das águas amazônicas!", "Folclore"),
        new("fig_boitata", "Boitatá", "O Boitatá é uma cobra de fogo que protege os campos.", 5, "Caderno da Bia: Sua luz dourada protege o bosque dos vaga-lumes durante a noite estrelada!", "Folclore"),
        new("fig_boi_bumba", "Boi-bumbá", "O boi-bumbá dança nas festas de Parintins, no Amazonas.", 5, "Caderno da Bia: O Boi Estrela tem veludo bordado, fitas brilhantes e uma estrela luminosa na testa!", "Folclore"),
        new("fig_caju", "Caju", "O caju é uma fruta brasileira, e a castanha fica do lado de fora!", 1, "Caderno da Bia: Na Praia das Vogais, o cheiro de caju fresco anuncia hora da merenda!", "Flora"),
        new("fig_acai", "Açaí", "O açaí é uma frutinha roxa que nasce em palmeiras da Amazônia.", 2, "Caderno da Bia: Uma tigela de açaí dá energia de sobra para explorar a floresta inteira!", "Flora"),
        new("fig_pipa", "Pipa", "Soltar pipa é uma brincadeira que colore o céu do Brasil.", 1, "Caderno da Bia: As pipas dançam na Brisa Falante desenhando letras no azul do céu!", "Festas"),
        new("fig_peteca", "Peteca", "A peteca foi inventada pelos povos indígenas do Brasil.", 1, "Caderno da Bia: Lucas e eu adoramos contar sílabas enquanto a peteca sobe e desce!", "Festas"),
        new("fig_fogueira", "Fogueira junina", "Nas festas juninas tem fogueira, quadrilha e muita pipoca.", 3, "Caderno da Bia: Ao redor da fogueira, cada palavra ganha calor, música e amizade!", "Festas"),
        new("fig_sanfona", "Sanfona", "A sanfona toca forró e baião nas festas do Nordeste.", 3, "Caderno da Bia: Quando a sanfona abre o fole, o Borrão Cinzento derrete na hora!", "Festas"),
        new("fig_pao_de_queijo", "Pão de queijo", "O pão de queijo é uma delícia de Minas Gerais.", 5, "Caderno da Bia: Na mochila do Lucas sempre sobra espaço para um pão de queijo quentinho!", "Festas"),

        // ── Spread 3 (Páginas 5–6): Tesouros Regionais das Ilhas 1–3 (Nº 25–36) ──
        new("fig_cuica_de_couro", "Cuíca de couro", "A cuíca faz um som divertido que parece risada quando se esfrega a vareta de bambu por dentro!", 1, "Caderno da Bia: Cada risada da cuíca marca uma vogal brilhante na areia da praia!", "Festas"),
        new("fig_maraca", "Maracá", "O maracá é um chocalho indígena feito de cabaça e sementes que marca o ritmo das histórias.", 1, "Caderno da Bia: Tico acompanha o chacoalhar do maracá balançando o lenço ao vento!", "Festas"),
        new("fig_rabeca_do_sertao", "Rabeca do sertão", "A rabeca é um violino artesanal feito de madeira brasileira com som doce e alegre.", 1, "Caderno da Bia: Quando a rabeca toca, as sílabas parecem flutuar feito notas de ouro!", "Festas"),
        new("fig_coroa_do_fandango", "Coroa do fandango", "A coroa colorida de fitas gira nas festas do fandango celebrando música e poesia popular.", 1, "Caderno da Bia: Cada fita da coroa guarda uma rima que descobrimos juntos no litoral!", "Festas"),
        new("fig_lobo_guara_e_lobeira", "Lobo-guará e lobeira", "O lobo-guará espalha as sementes da fruta-do-lobo ajudando novas árvores a nascerem no cerrado.", 2, "Caderno da Bia: Natureza e leitura são iguais: quem espalha uma semente colhe uma floresta!", "Flora"),
        new("fig_chuveirinho_do_cerrado", "Chuveirinho do cerrado", "O chuveirinho é uma flor delicada que parece estrelinhas brancas balançando ao vento do campo.", 2, "Caderno da Bia: Desenhei um buquê de chuveirinhos na margem do meu Caderno-Semente!", "Flora"),
        new("fig_cacho_de_buriti", "Cacho de buriti", "O buriti é a palmeira das veredas de água limpa e dá cachos brilhantes cor de cobre.", 2, "Caderno da Bia: Onde há buriti, sempre existe água fresca e passarinho cantando!", "Flora"),
        new("fig_olho_dagua_do_sumidouro", "Olho d'água do sumidouro", "As nascentes cristalinas brotam entre pedras e alimentam os riachos do Brasil inteiro.", 2, "Caderno da Bia: Lucas olhou com a lupa e viu cada pedrinha brilhando no fundo da nascente!", "Mitos"),
        new("fig_guara_vermelho", "Guará-vermelho", "O guará nasce cinzento e ganha penas vermelho-vivo por causa dos caranguejos que come no mangue!", 3, "Caderno da Bia: Um bando de guarás voando no pôr do sol parece um arco-íris de fogo!", "Fauna"),
        new("fig_aratu_das_raizes", "Aratu das raízes", "O aratu é um caranguejo equilibrista que escala os troncos do mangue quando a maré sobe.", 3, "Caderno da Bia: Ele sobe rapidinho pelas raízes igual quem domina novas sílabas!", "Fauna"),
        new("fig_raizes_escora", "Raízes-escora", "As raízes altas do mangue sustentam as árvores na lama e viram berçário de peixes e aves.", 3, "Caderno da Bia: Juntas e entrelaçadas, as raízes seguram firme contra qualquer onda!", "Flora"),
        new("fig_tambor_da_mare_cheia", "Tambor da maré cheia", "O tambor artesanal ressoa nas margens avisando a chegada da maré e abrindo a roda de canto.", 3, "Caderno da Bia: Tum-tá-tum! Contar sílabas no tambor da maré deixa tudo mais fácil!", "Festas"),

        // ── Spread 4 (Páginas 7–8): Tesouros Regionais das Ilhas 4–6 (Nº 37–48) ──
        new("fig_xique_xique_em_flor", "Xique-xique em flor", "Mesmo no sol forte do sertão, o cacto xique-xique guarda água por dentro e abre lindas flores brancas.", 4, "Caderno da Bia: Até nos lugares mais secos a vida encontra um jeitinho bonito de florescer!", "Flora"),
        new("fig_calango_do_lajedo", "Calango do lajedo", "O calango adora tomar banho de sol nas pedras quentes e corre ligeiro feito raio.", 4, "Caderno da Bia: Ele balança a cabecinha como quem diz: vamos ler mais uma palavra!", "Fauna"),
        new("fig_cumbuca_de_alua", "Cumbuca de aluá", "O aluá é uma bebida tradicional refrescante feita de abacaxi, milho ou gengibre servida em cuia.", 4, "Caderno da Bia: Depois de um desafio longo, nada melhor que refrescar a garganta!", "Festas"),
        new("fig_pedra_do_letreiro", "Pedra do letreiro", "As pinturas rupestres nas pedras brasileiras guardam histórias desenhadas há milhares de anos.", 4, "Caderno da Bia: Os antigos já contavam histórias nas pedras muito antes de existirem livros!", "Mitos"),
        new("fig_uirapuru_do_sub_bosque", "Uirapuru do sub-bosque", "Diz a lenda que quando o passarinho uirapuru canta na mata, toda a floresta silencia para escutar.", 5, "Caderno da Bia: O canto do uirapuru parece uma flauta mágica escondida entre as folhas!", "Mitos"),
        new("fig_cipo_escada", "Cipó-escada", "O cipó-escada cresce em ondas largas subindo pelas árvores gigantes até alcançar o sol.", 5, "Caderno da Bia: Degrau por degrau, a gente também sobe na leitura até o alto da copa!", "Flora"),
        new("fig_beiju_na_folha", "Beiju na folha", "O beiju quentinho de mandioca servido na folha de bananeira é um tesouro da culinária indígena.", 5, "Caderno da Bia: Crocante por fora e macio por dentro — receita aprovada pela expedição!", "Festas"),
        new("fig_eco_da_mata_fechada", "Eco da mata fechada", "Na mata úmida envolta em névoa, cada palavra falada com carinho volta em forma de eco suave.", 5, "Caderno da Bia: Ler em voz alta faz a palavra ganhar corpo e ecoar na memória!", "Mitos"),
        new("fig_quero_quero_sentinela", "Quero-quero sentinela", "O quero-quero vigia os campos abertos do Sul e dá um grito forte para proteger o seu ninho.", 6, "Caderno da Bia: Atento e corajoso, o quero-quero nunca tira os olhos do horizonte!", "Fauna"),
        new("fig_butiazal_rasteiro", "Butiazal rasteiro", "O butiá é uma palmeira baixa dos pampas que dá coquinhos dourados, doces e perfumados.", 6, "Caderno da Bia: O vento dos campos balança as folhas do butiazal como um mar verde!", "Flora"),
        new("fig_panela_de_ferro", "Panela de ferro", "A panela de ferro guarda o calor do fogão e reúne famílias ao redor de histórias contadas à noite.", 6, "Caderno da Bia: Em volta da mesa quentinha sempre nasce uma história nova para ler!", "Festas"),
        new("fig_centelha_do_pampa", "Centelha do pampa", "Sob o céu estrelado dos campos, uma centelha dourada anuncia o amanhecer de novas descobertas.", 6, "Caderno da Bia: Parabéns, explorador! Você ilumina o Brasil inteiro com o poder da leitura!", "Mitos"),
    ];

    private static readonly string[] SpreadAtlasContexts =
    [
        "album_stickers_p1",
        "album_stickers_p2",
        "album_stickers_p3",
        "album_stickers_p4",
    ];

    public static Sticker? Find(string key) => All.FirstOrDefault(s => s.Key == key);

    /// <summary>Atlas paginated context for a 0-based spread index (0..3 -> album_stickers_p1..p4; zero-alloc).</summary>
    public static string AtlasContextForSpread(int spreadIndex) =>
        SpreadAtlasContexts[Math.Clamp(spreadIndex, 0, SpreadCount - 1)];

    /// <summary>Returns the 0-based spread index (0..3) containing the given sticker index.</summary>
    public static int SpreadIndexForSticker(int stickerIndex) =>
        Math.Clamp(stickerIndex / StickersPerSpread, 0, SpreadCount - 1);
}
