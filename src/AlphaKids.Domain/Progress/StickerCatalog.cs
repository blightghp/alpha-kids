namespace AlphaKids.Domain.Progress;

/// <summary>A collectible "figurinha" for the album (docs/GAME_DESIGN.md §6).</summary>
/// <param name="Key">Art key drawn by the icon library (prefix "fig_").</param>
/// <param name="Name">pt-BR display name.</param>
/// <param name="Fact">A short, child-friendly fact read aloud when the sticker is opened.</param>
public sealed record Sticker(string Key, string Name, string Fact);

public static class StickerCatalog
{
    public static readonly IReadOnlyList<Sticker> All =
    [
        new("fig_arara_azul", "Arara-azul", "A arara-azul é a maior arara do mundo e adora comer cocos de palmeira."),
        new("fig_tucano", "Tucano", "O tucano tem um bico enorme, mas bem levinho!"),
        new("fig_onca_pintada", "Onça-pintada", "A onça-pintada é o maior felino das Américas e nada muito bem."),
        new("fig_mico_leao", "Mico-leão-dourado", "O mico-leão-dourado tem pelo cor de ouro e vive na Mata Atlântica."),
        new("fig_boto", "Boto-cor-de-rosa", "O boto-cor-de-rosa vive nos rios da Amazônia."),
        new("fig_tatu_bola", "Tatu-bola", "O tatu-bola vira uma bolinha para se proteger."),
        new("fig_capivara", "Capivara", "A capivara é o maior roedor do mundo e é muito tranquila."),
        new("fig_jabuti", "Jabuti", "O jabuti anda devagarinho e pode viver muitos e muitos anos."),
        new("fig_peixe_boi", "Peixe-boi", "O peixe-boi é grandão, calmo e come plantas aquáticas."),
        new("fig_tamandua", "Tamanduá-bandeira", "O tamanduá-bandeira come formigas com sua língua comprida."),
        new("fig_lobo_guara", "Lobo-guará", "O lobo-guará tem pernas longas e adora comer fruta-do-lobo."),
        new("fig_preguica", "Bicho-preguiça", "O bicho-preguiça passa quase o dia todo pendurado nas árvores."),
        new("fig_saci", "Saci", "O Saci é um menino travesso de uma perna só e gorro vermelho."),
        new("fig_curupira", "Curupira", "O Curupira protege a floresta e tem os pés virados para trás."),
        new("fig_iara", "Iara", "A Iara é a mãe-d'água que canta nos rios."),
        new("fig_boitata", "Boitatá", "O Boitatá é uma cobra de fogo que protege os campos."),
        new("fig_boi_bumba", "Boi-bumbá", "O boi-bumbá dança nas festas de Parintins, no Amazonas."),
        new("fig_caju", "Caju", "O caju é uma fruta brasileira, e a castanha fica do lado de fora!"),
        new("fig_acai", "Açaí", "O açaí é uma frutinha roxa que nasce em palmeiras da Amazônia."),
        new("fig_pipa", "Pipa", "Soltar pipa é uma brincadeira que colore o céu do Brasil."),
        new("fig_peteca", "Peteca", "A peteca foi inventada pelos povos indígenas do Brasil."),
        new("fig_fogueira", "Fogueira junina", "Nas festas juninas tem fogueira, quadrilha e muita pipoca."),
        new("fig_sanfona", "Sanfona", "A sanfona toca forró e baião nas festas do Nordeste."),
        new("fig_pao_de_queijo", "Pão de queijo", "O pão de queijo é uma delícia de Minas Gerais."),
    ];

    public static Sticker? Find(string key) => All.FirstOrDefault(s => s.Key == key);
}
