namespace AlphaKids.Domain.Progress;

/// <summary>
/// A collectible "figurinha" for the <i>Caderno da Expedição</i> (Stage P-05, Doc 09 §1).
/// Preserves the canonical 3-argument constructor while adding island metadata and Bia's field note.
/// </summary>
/// <param name="Key">Art key drawn by the icon library (prefix "fig_").</param>
/// <param name="Name">pt-BR display name.</param>
/// <param name="Fact">A short, child-friendly fact read aloud when the sticker is opened.</param>
/// <param name="IslandNumber">Pindorama Sonora island associated with this entry (1..5).</param>
/// <param name="FieldNote">Short narrative note from Bia's Caderno-Semente encouraging voluntary reading.</param>
public sealed record Sticker(
    string Key,
    string Name,
    string Fact,
    int IslandNumber = 1,
    string FieldNote = "");

public static class StickerCatalog
{
    public static readonly IReadOnlyList<Sticker> All =
    [
        new("fig_arara_azul", "Arara-azul", "A arara-azul é a maior arara do mundo e adora comer cocos de palmeira.", 1, "Caderno da Bia: Lalá carrega a bússola de latão da vovó no tornozelo e guia nossa expedição!"),
        new("fig_tucano", "Tucano", "O tucano tem um bico enorme, mas bem levinho!", 1, "Caderno da Bia: Tico Tucano estala o bico feito castanhola quando o Farol das Vogais acende!"),
        new("fig_onca_pintada", "Onça-pintada", "A onça-pintada é o maior felino das Américas e nada muito bem.", 2, "Caderno da Bia: Na Floresta Amazônica, até a onça para para ouvir o coro dos pássaros!"),
        new("fig_mico_leao", "Mico-leão-dourado", "O mico-leão-dourado tem pelo cor de ouro e vive na Mata Atlântica.", 2, "Caderno da Bia: Quando a luz bate no pelo dourado, parece que o sol pousou na árvore!"),
        new("fig_boto", "Boto-cor-de-rosa", "O boto-cor-de-rosa vive nos rios da Amazônia.", 4, "Caderno da Bia: Pipoca usa uma pétala de vitória-régia como boina torta quando faz piruetas!"),
        new("fig_tatu_bola", "Tatu-bola", "O tatu-bola vira uma bolinha para se proteger.", 3, "Caderno da Bia: O tatu-bola adora rolar no compasso da zabumba nas trilhas do sertão!"),
        new("fig_capivara", "Capivara", "A capivara é o maior roedor do mundo e é muito tranquila.", 3, "Caderno da Bia: Dona Capivara bate a patinha marcando cada sílaba na sua sanfona de 8 baixos!"),
        new("fig_jabuti", "Jabuti", "O jabuti anda devagarinho e pode viver muitos e muitos anos.", 2, "Caderno da Bia: Com calma e sem pressa, cada passo leva longe — igual aprender a ler!"),
        new("fig_peixe_boi", "Peixe-boi", "O peixe-boi é grandão, calmo e come plantas aquáticas.", 4, "Caderno da Bia: Os peixes-boi ajudam os viajantes a atravessar o Encontro das Águas em paz!"),
        new("fig_tamandua", "Tamanduá-bandeira", "O tamanduá-bandeira come formigas com sua língua comprida.", 3, "Caderno da Bia: Sua cauda parece uma bandeira fofinha balançando na brisa quente!"),
        new("fig_lobo_guara", "Lobo-guará", "O lobo-guará tem pernas longas e adora comer fruta-do-lobo.", 5, "Caderno da Bia: Ele caminha elegante pelas colinas douradas sob a luz das estrelas!"),
        new("fig_preguica", "Bicho-preguiça", "O bicho-preguiça passa quase o dia todo pendurado nas árvores.", 2, "Caderno da Bia: A preguiça sempre sorri lá do alto da Samaúma torcendo pela leitura!"),
        new("fig_saci", "Saci", "O Saci é um menino travesso de uma perna só e gorro vermelho.", 5, "Caderno da Bia: O Saci usa o Vento das Frases para espantar boatos e espalhar risadas!"),
        new("fig_curupira", "Curupira", "O Curupira protege a floresta e tem os pés virados para trás.", 2, "Caderno da Bia: Nenhuma máquina barulhenta consegue enganar o guardião das trilhas verdes!"),
        new("fig_iara", "Iara", "A Iara é a mãe-d'água que canta nos rios.", 4, "Caderno da Bia: O canto da Iara acorda os ecos mais bonitos das águas amazônicas!"),
        new("fig_boitata", "Boitatá", "O Boitatá é uma cobra de fogo que protege os campos.", 5, "Caderno da Bia: Sua luz dourada protege o bosque dos vaga-lumes durante a noite estrelada!"),
        new("fig_boi_bumba", "Boi-bumbá", "O boi-bumbá dança nas festas de Parintins, no Amazonas.", 5, "Caderno da Bia: O Boi Estrela tem veludo bordado, fitas brilhantes e uma estrela luminosa na testa!"),
        new("fig_caju", "Caju", "O caju é uma fruta brasileira, e a castanha fica do lado de fora!", 1, "Caderno da Bia: Na Praia das Vogais, o cheiro de caju fresco anuncia hora da merenda!"),
        new("fig_acai", "Açaí", "O açaí é uma frutinha roxa que nasce em palmeiras da Amazônia.", 2, "Caderno da Bia: Uma tigela de açaí dá energia de sobra para explorar a floresta inteira!"),
        new("fig_pipa", "Pipa", "Soltar pipa é uma brincadeira que colore o céu do Brasil.", 1, "Caderno da Bia: As pipas dançam na Brisa Falante desenhando letras no azul do céu!"),
        new("fig_peteca", "Peteca", "A peteca foi inventada pelos povos indígenas do Brasil.", 1, "Caderno da Bia: Lucas e eu adoramos contar sílabas enquanto a peteca sobe e desce!"),
        new("fig_fogueira", "Fogueira junina", "Nas festas juninas tem fogueira, quadrilha e muita pipoca.", 3, "Caderno da Bia: Ao redor da fogueira, cada palavra ganha calor, música e amizade!"),
        new("fig_sanfona", "Sanfona", "A sanfona toca forró e baião nas festas do Nordeste.", 3, "Caderno da Bia: Quando a sanfona abre o fole, o Borrão Cinzento derrete na hora!"),
        new("fig_pao_de_queijo", "Pão de queijo", "O pão de queijo é uma delícia de Minas Gerais.", 5, "Caderno da Bia: Na mochila do Lucas sempre sobra espaço para um pão de queijo quentinho!"),
    ];

    public static Sticker? Find(string key) => All.FirstOrDefault(s => s.Key == key);
}
