using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Literacy;

public enum InsightCategory
{
    NeurocienciaDehaene,
    ComoAprendemos,
    PauloFreire,
    HistoriaDaLeitura,
    Dislexia,
    DicaAlfabetizacao,
}

/// <summary>
/// A neurologically crafted loading-screen card following ethical neuromarketing principles:
/// Curiosity Hook → Evidence-based Insight → Authoritative Citation → Alpha Kids Value Bridge.
/// </summary>
public sealed record LiteracyInsight(
    string Id,
    InsightCategory Category,
    string CategoryBadge,
    string HookQuestion,
    string Body,
    string SourceCitation,
    string AlphaKidsBridge,
    string IconKey,
    IReadOnlyList<string> ContextTags);

/// <summary>
/// Curated Brazilian Portuguese knowledge bank of 42 insights covering Stanislas Dehaene
/// ("Os Neurônios da Leitura" and "Como Aprendemos"), Paulo Freire, dyslexia neuroscience,
/// history of reading, and practical family/classroom literacy tips.
/// </summary>
public static class NeuroLiteracyInsights
{
    public static readonly IReadOnlyList<LiteracyInsight> All =
    [
        // === OS NEURÔNIOS DA LEITURA — STANISLAS DEHAENE (8) ===
        new(
            "dehaene_nl_01",
            InsightCategory.NeurocienciaDehaene,
            "NEUROCIÊNCIA • OS NEURÔNIOS DA LEITURA",
            "Você sabia que o cérebro humano tem uma 'caixa de letras'?",
            "Ao aprender a ler, uma região no hemisfério esquerdo se especializa em reconhecer letras e conectá-las aos sons da fala. Stanislas Dehaene chama esse processo fascinante de reciclagem neuronal.",
            "Baseado em Stanislas Dehaene, Os Neurônios da Leitura",
            "No Alpha Kids, cada desafio ativa essa conexão entre olho, ouvido e significado no ritmo exato da criança.",
            "estrela",
            ["general", "world_1", "world_2", "educator"]),
        new(
            "dehaene_nl_02",
            InsightCategory.NeurocienciaDehaene,
            "NEUROCIÊNCIA • OS NEURÔNIOS DA LEITURA",
            "Por que quase toda criança confunde B com D e P com Q?",
            "Nosso cérebro evoluiu para reconhecer um rosto ou um animal olhando para a esquerda ou direita. Para ler, ele precisa 'desaprender' a simetria em espelho e perceber que a direção da letra muda o som!",
            "Baseado em Stanislas Dehaene, Os Neurônios da Leitura",
            "A Lagoa Espelhada e a Areia Mágica foram desenhadas exatamente para ajudar o cérebro a vencer o espelhamento sem stress.",
            "bola",
            ["mirror", "world_3", "dyslexia", "educator"]),
        new(
            "dehaene_nl_03",
            InsightCategory.NeurocienciaDehaene,
            "NEUROCIÊNCIA • OS NEURÔNIOS DA LEITURA",
            "Ler é transformar marcas de luz em música falada dentro da mente!",
            "Antes de reconhecer palavras inteiras num piscar de olhos, o cérebro precisa decodificar letra por letra em som. Ensinar sistematicamente a relação letra-som acelera em meses a formação do leitor.",
            "Baseado em Stanislas Dehaene, Os Neurônios da Leitura",
            "Por isso o Alpha Kids segue a progressão fônica estruturada — das vogais às famílias silábicas e frases.",
            "arara",
            ["world_1", "world_2", "placement"]),
        new(
            "dehaene_nl_04",
            InsightCategory.NeurocienciaDehaene,
            "NEUROCIÊNCIA • OS NEURÔNIOS DA LEITURA",
            "O cérebro não nasceu pronto para ler — ele se reinventa!",
            "A escrita existe há apenas cerca de 5 mil anos, tempo curto demais para a evolução criar um 'órgão da leitura'. Cada criança que aprende a ler recicla circuitos visuais antigos em uma nova superpotência.",
            "Baseado em Stanislas Dehaene, Os Neurônios da Leitura",
            "Cada estrelinha conquistada aqui representa novas sinapses se fortalecendo com alegria.",
            "sol",
            ["general", "history", "world_1"]),
        new(
            "dehaene_nl_05",
            InsightCategory.NeurocienciaDehaene,
            "NEUROCIÊNCIA • OS NEURÔNIOS DA LEITURA",
            "Por que o espaçamento entre letras faz tanta diferença?",
            "Na visão periférica, letras muito grudadas se 'empurram' — um efeito chamado apinhamento visual (crowding), mais intenso na dislexia. Aumentar o espaço entre letras destrava a leitura na hora!",
            "Baseado em Stanislas Dehaene, Os Neurônios da Leitura",
            "O Alpha Kids usa fonte Lexend com espaçamento ampliado e fundo creme para oferecer conforto visual máximo.",
            "flor",
            ["dyslexia", "mirror", "settings", "educator"]),
        new(
            "dehaene_nl_06",
            InsightCategory.NeurocienciaDehaene,
            "NEUROCIÊNCIA • OS NEURÔNIOS DA LEITURA",
            "Desenhar a letra com a mão ajuda os olhos a lembrarem dela!",
            "Quando a criança traça uma letra enquanto ouve seu som, o cérebro une memória motora, visual e auditiva — acelerando o fim das trocas de letras espelhadas.",
            "Baseado em Stanislas Dehaene, Os Neurônios da Leitura",
            "Na Areia Mágica, traçar cada letra na praia cria um caminho multissensorial inesquecível.",
            "abacaxi",
            ["mirror", "world_1", "world_2"]),
        new(
            "dehaene_nl_07",
            InsightCategory.NeurocienciaDehaene,
            "NEUROCIÊNCIA • OS NEURÔNIOS DA LEITURA",
            "O cérebro leitor reconhece palavras em menos de um quinto de segundo!",
            "Com prática gentil e frequente, a leitura deixa de exigir esforço consciente em cada sílaba e libera a memória da criança para imaginar histórias inteiras.",
            "Baseado em Stanislas Dehaene, Os Neurônios da Leitura",
            "Do Trem das Sílabas ao Livro Mágico, o Alpha Kids guia essa travessia no ritmo único de cada criança.",
            "trem",
            ["world_3", "world_4", "world_5"]),
        new(
            "dehaene_nl_08",
            InsightCategory.NeurocienciaDehaene,
            "NEUROCIÊNCIA • OS NEURÔNIOS DA LEITURA",
            "Consciência dos sons da fala é o segredo antes mesmo do alfabeto!",
            "Brincar de rimas e perceber os pedacinhos sonoros das palavras prepara o cérebro para entender que letras representam sons — e não desenhos aleatórios.",
            "Baseado em Stanislas Dehaene, Os Neurônios da Leitura",
            "Começar rimando com o Sapo da Lagoa e batucando no Boi-Bumbá constrói a base mais sólida da leitura.",
            "sapo",
            ["world_1", "auditory", "placement"]),

        // === COMO APRENDEMOS — STANISLAS DEHAENE (8) ===
        new(
            "dehaene_ca_01",
            InsightCategory.ComoAprendemos,
            "NEUROCIÊNCIA • COMO APRENDEMOS",
            "O erro NÃO é inimigo — para o cérebro, errar é o motor do aprendizado!",
            "Stanislas Dehaene mostra que o cérebro aprende comparando sua previsão com o retorno recebido. Porém, punição e medo bloqueiam a aprendizagem; feedback gentil e imediato multiplica as sinapses.",
            "Baseado em Stanislas Dehaene, Como Aprendemos",
            "Aqui nunca existe 'game over': a Lalá acolhe cada tentativa, oferece dica brilhante e comemora o avanço.",
            "tucano",
            ["general", "educator", "dyslexia"]),
        new(
            "dehaene_ca_02",
            InsightCategory.ComoAprendemos,
            "NEUROCIÊNCIA • COMO APRENDEMOS",
            "Você conhece os 4 Pilares da Aprendizagem do cérebro?",
            "A ciência identifica quatro ingredientes essenciais para aprender de verdade: Atenção focada, Engajamento ativo, Retorno sobre o erro e Consolidação (com repetição espaçada e sono).",
            "Baseado em Stanislas Dehaene, Como Aprendemos",
            "Cada sessão do Alpha Kids combina os 4 pilares — incluindo revisão espaçada inteligente (Leitner).",
            "estrela",
            ["general", "educator", "placement"]),
        new(
            "dehaene_ca_03",
            InsightCategory.ComoAprendemos,
            "NEUROCIÊNCIA • COMO APRENDEMOS",
            "Enquanto a criança dorme, o cérebro treina tudo o que leu hoje!",
            "Durante o sono, o cérebro 'repassa' em alta velocidade as conexões aprendidas no dia, transferindo sílabas e palavras para a memória de longo prazo.",
            "Baseado em Stanislas Dehaene, Como Aprendemos",
            "Por isso 10 minutos brincando todo dia valem muito mais do que 1 hora cansativa uma vez por semana!",
            "lua",
            ["general", "tip", "world_5", "educator"]),
        new(
            "dehaene_ca_04",
            InsightCategory.ComoAprendemos,
            "NEUROCIÊNCIA • COMO APRENDEMOS",
            "Curiosidade funciona como uma recompensa natural no cérebro!",
            "Quando o desafio não é fácil demais nem difícil demais — a chamada zona de desafio ideal — o circuito da dopamina acende e a criança quer continuar descobrindo.",
            "Baseado em Stanislas Dehaene, Como Aprendemos",
            "Nosso motor adaptativo calibra a dificuldade para manter a criança sempre motivada, entre 70% e 85% de acerto.",
            "pipa",
            ["general", "world_2", "world_3", "educator"]),
        new(
            "dehaene_ca_05",
            InsightCategory.ComoAprendemos,
            "NEUROCIÊNCIA • COMO APRENDEMOS",
            "Atenção é um holofote: menos poluição visual = mais aprendizado!",
            "Telas cheias de estímulos competindo entre si esgotam a atenção da criança. Ambientes limpos direcionam o holofote cerebral exatamente para a letra ou sílaba em foco.",
            "Baseado em Stanislas Dehaene, Como Aprendemos",
            "Todas as ilhas do Alpha Kids mantêm o centro da tela calmo, limpo e acolhedor.",
            "ilha",
            ["general", "dyslexia", "settings"]),
        new(
            "dehaene_ca_06",
            InsightCategory.ComoAprendemos,
            "NEUROCIÊNCIA • COMO APRENDEMOS",
            "Engajamento ativo: o cérebro aprende fazendo, não só olhando!",
            "Estourar balões, montar vagões de trem e pescar palavras exige que a criança formule hipóteses e teste ideias — ativando circuitos muito mais profundos que a leitura passiva.",
            "Baseado em Stanislas Dehaene, Como Aprendemos",
            "Em nossos 9 minijogos, a criança é protagonista de cada descoberta fonológica.",
            "peixe",
            ["world_3", "world_4", "general"]),
        new(
            "dehaene_ca_07",
            InsightCategory.ComoAprendemos,
            "NEUROCIÊNCIA • COMO APRENDEMOS",
            "Espaçar a revisão vence a curva do esquecimento!",
            "Rever uma sílaba difícil um dia depois, depois em dois, quatro e oito dias sinaliza ao cérebro: 'esta informação é importante, guarde para sempre!'",
            "Baseado em Stanislas Dehaene, Como Aprendemos",
            "O agendador Leitner do Alpha Kids traz de volta na hora certa cada letra que precisa de carinho extra.",
            "caju",
            ["educator", "world_2", "world_4"]),
        new(
            "dehaene_ca_08",
            InsightCategory.ComoAprendemos,
            "NEUROCIÊNCIA • COMO APRENDEMOS",
            "A mente da criança é um cientista incrível desde o berço!",
            "Crianças testam padrões estatísticos de sons e palavras intuitivamente. Quando oferecemos pistas claras e celebração sincera, a autoconfiança floresce.",
            "Baseado em Stanislas Dehaene, Como Aprendemos",
            "Celebrar o esforço e a persistência cria leitores corajosos para a vida inteira.",
            "boto",
            ["general", "placement", "world_4"]),

        // === PAULO FREIRE & AFETIVIDADE NA ALFABETIZAÇÃO (7) ===
        new(
            "freire_01",
            InsightCategory.PauloFreire,
            "INSPIRAÇÃO • PAULO FREIRE",
            "\"A leitura do mundo precede a leitura da palavra.\"",
            "Antes de decifrar sílabas no papel, a criança já lê o céu, os animais, o sorriso da família e as brincadeiras da sua cultura. Conectar as letras à vida real dá sentido à alfabetização!",
            "Paulo Freire, A Importância do Ato de Ler (1982)",
            "Por isso nosso léxico celebra o Brasil: caju, arara, peteca, pipoca, boi-bumbá e o nosso folclore.",
            "peteca",
            ["general", "world_1", "world_3", "educator"]),
        new(
            "freire_02",
            InsightCategory.PauloFreire,
            "INSPIRAÇÃO • PAULO FREIRE",
            "\"Ensinar não é transferir conhecimento, mas criar as possibilidades para a sua própria produção.\"",
            "Quando a criança descobre sozinha que MA + CA + CO forma MACACO, o brilho nos olhos marca o nascimento de uma leitora autônoma.",
            "Paulo Freire, Pedagogia da Autonomia (1996)",
            "Cada desafio do Alpha Kids convida a criança a construir, ouvir e conquistar a palavra com autonomia.",
            "macaco",
            ["world_2", "world_3", "educator"]),
        new(
            "freire_03",
            InsightCategory.PauloFreire,
            "INSPIRAÇÃO • PAULO FREIRE",
            "\"Não há saber mais ou saber menos: há saberes diferentes.\"",
            "Cada criança chega à leitura com sua história, seu tempo e seu modo singular de aprender. Respeitar esse ritmo é o primeiro gesto de uma educação transformadora.",
            "Paulo Freire, Pedagogia do Oprimido",
            "O Alpha Kids adapta o caminho do nível 0 ao leitor fluente — sem comparações e sem pressa.",
            "flor",
            ["general", "dyslexia", "placement", "educator"]),
        new(
            "freire_04",
            InsightCategory.PauloFreire,
            "INSPIRAÇÃO • PAULO FREIRE",
            "\"A alegria não chega apenas no encontro do achado, mas faz parte do processo da busca.\"",
            "Aprender a ler não precisa ser sinônimo de cansaço ou frustração. O lúdico e o afeto abrem as portas da memória e da curiosidade.",
            "Paulo Freire, Pedagogia da Autonomia (1996)",
            "A Lalá acompanha cada conquista com música suave, cores brasileiras e figurinhas colecionáveis!",
            "fogueira",
            ["general", "world_3", "world_5"]),
        new(
            "freire_05",
            InsightCategory.PauloFreire,
            "INSPIRAÇÃO • PAULO FREIRE",
            "\"Sem a curiosidade que me move, que me inquieta, não aprendo nem ensino.\"",
            "A pergunta desperta o pensamento. Quando a criança se envolve com uma história ou enigma, ler deixa de ser obrigação e vira descoberta.",
            "Paulo Freire, Pedagogia da Autonomia (1996)",
            "No Livro Mágico, cada frase traz uma pequena pergunta que transforma decodificação em compreensão viva.",
            "estrela",
            ["world_5", "general"]),
        new(
            "freire_06",
            InsightCategory.PauloFreire,
            "INSPIRAÇÃO • PAULO FREIRE",
            "\"Se a educação sozinha não transforma a sociedade, sem ela tampouco a sociedade muda.\"",
            "Garantir o direito pleno à leitura — especialmente para crianças com dislexia — é abrir portas de cidadania, autoestima e futuro.",
            "Paulo Freire, Pedagogia da Indignação",
            "A Léxikognos nasceu com a missão de levar alfabetização científica e acolhedora para cada criança brasileira.",
            "casa",
            ["educator", "general"]),
        new(
            "freire_07",
            InsightCategory.PauloFreire,
            "INSPIRAÇÃO • PAULO FREIRE",
            "\"Ninguém educa ninguém, ninguém educa a si mesmo: os homens se educam entre si.\"",
            "O apoio de pais, familiares e professores ao lado da criança durante o jogo multiplica o impacto pedagógico e o vínculo afetivo.",
            "Paulo Freire, Pedagogia do Oprimido",
            "Use o Painel do Educador para transformar cada sessão em uma ponte entre escola, AEE e família.",
            "sol",
            ["educator", "placement"]),

        // === HISTÓRIA DA LEITURA NA HUMANIDADE (7) ===
        new(
            "hist_01",
            InsightCategory.HistoriaDaLeitura,
            "HISTÓRIA DA LEITURA",
            "Você sabia que as primeiras palavras escritas eram marcadas no barro?",
            "Há mais de 5.200 anos, na Mesopotâmia, os sumérios usavam um caniço sobre tabuinhas de argila úmida para criar a escrita cuneiforme — o começo da memória escrita da humanidade!",
            "História da Escrita • Mesopotâmia (~3200 a.C.)",
            "Hoje, na Areia Mágica, sua criança revive esse gesto ancestral desenhando letras com a ponta dos dedos!",
            "ilha",
            ["world_1", "history", "general"]),
        new(
            "hist_02",
            InsightCategory.HistoriaDaLeitura,
            "HISTÓRIA DA LEITURA",
            "De onde nasceu o alfabeto que usamos hoje no Brasil?",
            "Há cerca de 3.000 anos, os mercadores fenícios criaram símbolos para os sons das consoantes. Depois os gregos acrescentaram as vogais — nascendo o alfabeto que chegou até o português!",
            "História da Leitura • Fenícios e Gregos",
            "A letra A começou inspirada no desenho de um boi virado! Cada letra guarda milhares de anos de história.",
            "navio",
            ["world_1", "world_2", "history"]),
        new(
            "hist_03",
            InsightCategory.HistoriaDaLeitura,
            "HISTÓRIA DA LEITURA",
            "Antigamente, TODO mundo lia em voz alta — até sozinho!",
            "Na Antiguidade, os textos eram escritos sem espaço entre as palavras! Ler em silêncio era tão raro que espantava as pessoas. Os espaços entre palavras só se popularizaram séculos depois.",
            "História da Leitura • Antiguidade & Idade Média",
            "Ler em voz alta continua sendo uma técnica poderosa na alfabetização: ouvir a própria voz reforça a memória sonora!",
            "jacare",
            ["history", "auditory", "world_5"]),
        new(
            "hist_04",
            InsightCategory.HistoriaDaLeitura,
            "HISTÓRIA DA LEITURA",
            "A letra 'A' e os hieróglifos: desenhos que viraram sons!",
            "No Egito Antigo, os escribas desenhavam aves, ondas de água e flores para registrar histórias em papiros. Aos poucos, os desenhos ficaram simples até virarem as letras do nosso alfabeto.",
            "História da Leitura • Egito Antigo",
            "Associar cada letra a uma imagem marcante (A de Abacaxi, M de Macaco) usa o mesmo atalho visual da história!",
            "abacaxi",
            ["world_1", "history", "general"]),
        new(
            "hist_05",
            InsightCategory.HistoriaDaLeitura,
            "HISTÓRIA DA LEITURA",
            "Como um livro deixou de custar uma fortuna e chegou às escolas?",
            "Em 1450, Johannes Gutenberg aperfeiçoou a prensa de tipos móveis. Antes disso, cada livro era copiado à mão por meses! A imprensa espalhou histórias e conhecimento pelo mundo inteiro.",
            "História da Leitura • Imprensa de Gutenberg (1450)",
            "Hoje, a tecnologia educativa leva livros mágicos e personalizados para cada criança aprender no seu tempo.",
            "trem",
            ["history", "world_5", "educator"]),
        new(
            "hist_06",
            InsightCategory.HistoriaDaLeitura,
            "HISTÓRIA DA LEITURA",
            "Um menino de 15 anos inventou um novo jeito de ler com os dedos!",
            "Em 1824, o jovem Louis Braille criou o sistema de pontos em relevo que permitiu a milhões de pessoas cegas ler e escrever com autonomia. A leitura sempre encontra novos caminhos!",
            "História da Leitura • Louis Braille (1824)",
            "A inclusão está no coração do Alpha Kids: cada cérebro merece ferramentas feitas para o seu jeito de aprender.",
            "estrela",
            ["history", "dyslexia", "educator"]),
        new(
            "hist_07",
            InsightCategory.HistoriaDaLeitura,
            "HISTÓRIA DA LEITURA",
            "O português brasileiro mistura raízes europeias, indígenas e africanas!",
            "Palavras deliciosas como abacaxi, tatu, jacaré, caju e pipoca vêm do tupi; já samba, moleque e caçula têm raízes africanas. Ler em português é celebrar toda a riqueza do Brasil!",
            "História da Língua Portuguesa no Brasil",
            "Nosso banco de mais de 300 palavras celebra essa cultura viva para engajar a criança desde a primeira sílaba.",
            "tatu",
            ["world_2", "world_3", "world_4", "history"]),

        // === CURIOSIDADES SOBRE DISLEXIA & SUPERPODERES COGNITIVOS (6) ===
        new(
            "dislexia_01",
            InsightCategory.Dislexia,
            "DISLEXIA • CIÊNCIA & ACOLHIMENTO",
            "Dislexia tem alguma relação com inteligência? NENHUMA!",
            "A dislexia é uma diferença neurobiológica no processamento fonológico — ou seja, na velocidade com que o cérebro conecta letras e sons. Crianças com dislexia têm inteligência normal ou acima da média!",
            "International Dyslexia Association (IDA) & ABD",
            "Com apoio fônico estruturado, tempo gentil e encorajamento, crianças com dislexia se tornam excelentes leitoras.",
            "onca",
            ["dyslexia", "general", "educator", "placement"]),
        new(
            "dislexia_02",
            InsightCategory.Dislexia,
            "DISLEXIA • CIÊNCIA & ACOLHIMENTO",
            "Muitos cérebros com dislexia brilham no pensamento visual e criativo!",
            "Estudos mostram que pessoas com dislexia frequentemente se destacam na visão espacial, imaginação narrativa, arte, arquitetura e resolução criativa de problemas.",
            "Pesquisa em Neurodiversidade & Aprendizagem",
            "Por isso o Alpha Kids aposta em ilustrações vibrantes, mapas 3D e histórias interativas que falam a língua do cérebro visual!",
            "arara",
            ["dyslexia", "general", "world_4"]),
        new(
            "dislexia_03",
            InsightCategory.Dislexia,
            "DISLEXIA • CIÊNCIA & ACOLHIMENTO",
            "Por que colorir sílabas alternadas ajuda tanto na dislexia?",
            "Alternar duas cores contrastantes (como azul e vermelho) marca visualmente onde termina uma sílaba e começa a próxima, reduzindo a sobrecarga da memória de trabalho durante a decodificação.",
            "Práticas Baseadas em Evidências em Dislexia",
            "No Alpha Kids, as sílabas coloridas entram automaticamente quando a criança precisa de apoio — e podem ficar sempre ativas nos Ajustes.",
            "sapo",
            ["dyslexia", "mirror", "world_2", "world_3"]),
        new(
            "dislexia_04",
            InsightCategory.Dislexia,
            "DISLEXIA • CIÊNCIA & ACOLHIMENTO",
            "P/B, T/D e F/V: por que esses pares são tão parecidos para o ouvido?",
            "Essas consoantes são articuladas quase na mesma posição da boca! A diferença está apenas na vibração das pregas vocais (surdas vs. sonoras). Na dislexia, o cérebro precisa de treino explícito para distingui-las.",
            "Fonoaudiologia Educacional & PNA",
            "A Pescaria Junina treina pares mínimos (como PATO e BATO) de forma leve e divertida — e nosso algoritmo detecta esse padrão automaticamente!",
            "pato",
            ["dyslexia", "auditory", "world_3", "educator"]),
        new(
            "dislexia_05",
            InsightCategory.Dislexia,
            "DISLEXIA • CIÊNCIA & ACOLHIMENTO",
            "Por que começar com LETRA BASTÃO (maiúscula)?",
            "As letras maiúsculas têm formatos muito mais distintos entre si do que as minúsculas (compare B/D/P/Q com b/d/p/q!). Isso diminui confusões visuais nos primeiros passos da leitura.",
            "Diretrizes de Alfabetização e BDA Style Guide",
            "O Alpha Kids inicia em letra bastão por padrão e permite ao educador ativar minúsculas quando a criança estiver pronta.",
            "dado",
            ["dyslexia", "mirror", "settings", "world_1"]),
        new(
            "dislexia_06",
            InsightCategory.Dislexia,
            "DISLEXIA • CIÊNCIA & ACOLHIMENTO",
            "Identificação precoce muda tudo — e o cérebro jovem é super plástico!",
            "A neuroplasticidade infantil responde maravilhosamente a intervenções fônicas sistemáticas e lúdicas. Quanto mais cedo o apoio começa, menor o desgaste emocional na escola.",
            "Neurociência Educacional & ABD",
            "Os relatórios exportáveis do Alpha Kids dão evidências claras para família, escola e psicopedagogia trabalharem juntas.",
            "abelha",
            ["dyslexia", "educator", "placement"]),

        // === DICAS PRÁTICAS DE ALFABETIZAÇÃO (6) ===
        new(
            "dica_01",
            InsightCategory.DicaAlfabetizacao,
            "DICA DE ALFABETIZAÇÃO",
            "Experimente o 'Jogo das Palmas' na hora do lanche!",
            "Escolha frutas e objetos da casa e bata uma palma para cada sílaba: BA-NA-NA (3 palmas), CA-JU (2 palmas), O-VO (2 palmas). Em 2 minutos por dia, a consciência silábica dispara!",
            "Estratégia Prática • Consciência Fonológica",
            "No Tambor do Boi-Bumbá, a criança pratica exatamente essa contagem rítmica enquanto o boi dança!",
            "banana",
            ["tip", "world_1", "auditory"]),
        new(
            "dica_02",
            InsightCategory.DicaAlfabetizacao,
            "DICA DE ALFABETIZAÇÃO",
            "Elogie o esforço e a estratégia, não apenas o acerto!",
            "Trocar 'Você é muito esperto' por 'Gostei de ver você ouvindo com calma e tentando de novo!' desenvolve a mentalidade de crescimento e reduz o medo de errar.",
            "Psicologia da Aprendizagem • Carol Dweck",
            "Todas as falas da Lalá foram escritas para fortalecer a autoestima e a coragem de tentar.",
            "tucano",
            ["tip", "general", "educator"]),
        new(
            "dica_03",
            InsightCategory.DicaAlfabetizacao,
            "DICA DE ALFABETIZAÇÃO",
            "A regra de ouro da rotina: curtinha, previsível e gostosa!",
            "Para crianças com dislexia, 10 minutos diários em um horário tranquilo rendem muito mais do que longas sessões quando a criança já está com sono ou exausta da escola.",
            "Boas Práticas Psicopedagógicas",
            "Cada sessão do Alpha Kids é calibrada para durar cerca de 8 a 10 minutos, com lembrete carinhoso de pausa ao final.",
            "xicara",
            ["tip", "settings", "educator"]),
        new(
            "dica_04",
            InsightCategory.DicaAlfabetizacao,
            "DICA DE ALFABETIZAÇÃO",
            "Ler histórias em voz alta para a criança alimenta o vocabulário!",
            "Mesmo quando a criança ainda está nos primeiros passos das letras, ouvir histórias lidas por um adulto amplia o vocabulário, a imaginação e o amor pelos livros.",
            "Política Nacional de Alfabetização (PNA) • Literacia Familiar",
            "Depois da sessão, abra o Álbum de Figurinhas juntos e ouça as curiosidades sobre a fauna e o folclore do Brasil!",
            "pipoca",
            ["tip", "general", "world_5"]),
        new(
            "dica_05",
            InsightCategory.DicaAlfabetizacao,
            "DICA DE ALFABETIZAÇÃO",
            "Brinque de 'Caça ao Som' no caminho da escola!",
            "Pergunte: 'O que começa com o mesmo som de SAPO? Sofá! Sorvete! Sol!'. Associar sons reais do ambiente desperta a atenção fonêmica de forma leve e sem papel.",
            "Estratégia Prática • Método Fônico",
            "É o mesmo princípio que guia os Balões da Lalá e o Pomar do Cajueiro aqui no jogo.",
            "sol",
            ["tip", "world_1", "world_2"]),
        new(
            "dica_06",
            InsightCategory.DicaAlfabetizacao,
            "DICA DE ALFABETIZAÇÃO",
            "Dê tempo extra de resposta — o silêncio também é leitura!",
            "Crianças com dislexia muitas vezes precisam de alguns segundos a mais para recuperar o som de uma letra. Evite completar a palavra rápido demais: esperar com um sorriso gera segurança.",
            "Apoio Educacional Especializado (AEE)",
            "Por isso o Alpha Kids nunca usa cronômetro regressivo: aqui o tempo é amigo da criança.",
            "gato",
            ["tip", "dyslexia", "general"]),
    ];

    /// <summary>
    /// Selects the highest-impact insight for the current transition context and child profile,
    /// avoiding recently displayed cards so every loading screen feels fresh and personal.
    /// </summary>
    public static LiteracyInsight PickContextual(
        string? contextTag,
        ChildProfile? profile,
        Random rng,
        ISet<string>? recentlyShownIds = null)
    {
        var desiredTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(contextTag))
            desiredTags.Add(contextTag);

        if (profile?.Triage is { } triage)
        {
            if (triage.VisualMirrorRisk >= 50)
            {
                desiredTags.Add("mirror");
                desiredTags.Add("dyslexia");
            }

            if (triage.AuditoryDiscriminationRisk >= 50)
            {
                desiredTags.Add("auditory");
                desiredTags.Add("dyslexia");
            }
        }

        // Prefer unseen cards matching desired context tags first
        var unseen = All.Where(i => recentlyShownIds is null || !recentlyShownIds.Contains(i.Id)).ToList();
        if (unseen.Count == 0)
        {
            recentlyShownIds?.Clear();
            unseen = [.. All];
        }

        var contextual = desiredTags.Count == 0
            ? unseen
            : unseen.Where(i => i.ContextTags.Any(t => desiredTags.Contains(t))).ToList();

        var pool = contextual.Count > 0 ? contextual : unseen;
        var picked = pool[rng.Next(pool.Count)];
        recentlyShownIds?.Add(picked.Id);
        return picked;
    }
}
