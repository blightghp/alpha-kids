# 05 — AUDIO DESIGN DOCUMENT E ROTEIRO MESTRE DE PRODUÇÃO DE ÁUDIO, FONEMAS E SFX

- **Identificador do Documento:** `AK-ISO-AUD-ADD-005`
- **Versão:** `1.0.0`
- **Data de Emissão:** `2026-12-13`
- **Status:** `APROVADO — BASELINE GATE 0 (2026-12-13)`
- **Schema Vinculado:** `audio_manifest.schema.json` (JSON Schema Draft 2020-12)

> **DIRETRIZ EXECUTIVA (`REQ-ARC-002`):** Todo o sistema legado de síntese de voz em tempo de execução (`WindowsSpeechService`, `Sapi5SpeechBackend`, `WinRtOneCoreSpeechBackend`, `PiperOnnxVoiceBackend`) e de áudio procedural (`ProceduralAudio`, `BrazilianMusicComposer`) está **descomissionado para descarte definitivo**. `100%` das vozes, fonemas, sílabas, palavras, frases, efeitos sonoros e trilhas passam a ser arquivos de áudio pré-gravados e masterizados, carregados via `/assets/audio/audio_manifest.json`.

---

## 1. Perfis Vocais do Elenco e Direção Geral de Atuação (PT-BR Neutro Acolhedor)

- **Regra Pedagógica Fundamental:** Jamais infantilizar com voz caricata estridente ("voz de desenho estridente") nem usar dicção robótica/apressada. A prosódia deve ser **natural, calorosa, articulada nas consoantes e sorridente**, respeitando o ritmo de processamento fonológico de crianças de 6 a 10 anos com dislexia (~`130 a 145 palavras/minuto` em diálogos; dicção pausada e cristalina nos itens fonéticos).

| Código | Personagem | Papel no Jogo | Timbre / Idade Aparente | Direção de Atuação |
| :--- | :--- | :--- | :--- | :--- |
| `LALA` | **Lalá (Arara-Azul)** | Guia principal padrão (Tutoria, Mapas e Feedback) | Feminina jovem (`16–22 anos`), clara, luminosa, médio-aguda suave | Alegre, curiosa, encorajadora; zero tom de bronca no erro. |
| `LUCAS` | **Lucas (Explorador)** | Guia alternativo selecionável / Protagonista | Masculina juvenil (`14–18 anos`), simpática e limpa | Aventureiro companheiro, entusiasmado e paciente. |
| `BIA` | **Bia (Contadora)** | Guia alternativa / Narradora do Caderno de Figurinhas | Feminina jovem serena (`16–22 anos`), aveludada | Contadora de histórias calma, afetuosa e observadora. |
| `TICO` | **Tico Tucano** | Anfitrião da Ilha 1 (*Praia das Vogais*) | Masculina leve e musical, ritmo praiano | Brincalhão, acolhedor, ritmo solar. |
| `CAJU` | **Caju Sapo** | Anfitrião da Ilha 2 (*Floresta Amazônica*) | Masculina amigável, levemente grave-elástica | Bem-humorado, curioso pelos sons da mata. |
| `CAPI` | **Dona Capivara** | Anfitriã da Ilha 3 (*Arraial Junino*) | Feminina madura maternal (`35–45 anos`), sotaque nordestino suave e musical | Acolhedora, festiva, cadência de contadora de cordel/forró. |
| `PIPO` | **Pipoca (Boto)** | Anfitrião da Ilha 4 (*Rio dos Botos*) | Juvenil vibrante e ágil | Brincalhão, fluido como água cristalina. |
| `SACI` | **Saci-Pererê** | Coanfitrião da Ilha 5 (*Sítio do Folclore* / Adivinhas) | Juvenil matreira, risonha e expressiva | Contador de charadas rimadas com brilho na voz. |
| `CHEF` | **6 Chefes Cômicos** | Vinhetas de `BossGate` (Ilhas 1–6) | Teatral cômico não-assustador (estilo teatro infantil clássico) | Atrapalhados e engraçados; **jamais** ameaçadores ou agressivos. |
| `NARR` | **Voz Institucional / Fonética** | Termos/Triagem de Adultos (ou `LALA` no banco fonético padrão) | Feminina fonoaudiológica cristalina (`LALA` em registro didático neutro) | Dicção de estúdio 100% neutra sem variação melódica exagerada em fonemas isolados. |

> **Escopo de Personas na Baseline 1.0:** A voz **`LALA`** deve gravar `100%` da Tabela Mestre (Categorias A, B e C) como banco obrigatório completo. As personas **`BIA`** (obrigatória nas 24 notas do Caderno de Figurinhas + falas próprias) e **`LUCAS`** podem gravar inicialmente suas falas de personagem + feedbacks + amostras, expandindo o espelhamento completo do banco B em lote complementar se desejado.

---

## 2. Arquitetura de Pastas da Biblioteca Sonora

```text
/assets/
  /audio/
    audio_manifest.json
    /vozes/
      /ui_onboarding/          # Categoria A.1 — Boas-vindas, perfis, menus, termos
      /mapas_historia/         # Categoria A.2 — Mapa-múndi, ilhas, anfitriões, chefes
      /instrucoes_minijogos/   # Categoria A.3 — Enunciados dos 15 minijogos
      /album_figurinhas/       # Categoria A.4 — 24 fatos + 24 notas do Caderno da Bia
      /feedbacks/              # Categoria C — 40 variações (acerto, erro gentil, dica, vitória)
    /fonetica/
      /nomes_letras/           # Categoria B.1 — 26 nomes das letras (A..Z)
      /fonemas_isolados/       # Categoria B.2 — 31 fonemas puros (/a/, /f/, /v/, /s/...) + 22 pistas
      /silabas_simples/        # Categoria B.3a — 79 sílabas CV das 17 famílias
      /silabas_complexas/      # Categoria B.3b — 54 sílabas (dígrafos, nasais, CVC, CCV)
      /palavras_lexico/        # Categoria B.4a — 317 palavras curadas do Lexicon.cs
      /frases_perguntas/       # Categoria B.4b — 150 frases + perguntas de compreensão
      /adivinhas_saci/         # Categoria B.4c — 20 charadas rimadas
    /sfx/
      /ui_madeira/             # Categoria D.1 — Cliques táteis de madeira, pergaminho, botões
      /pedagogico_recompensas/ # Categoria D.2 — Acerto, tentativa gentil, dica, estrelas, baú
      /minijogos_foley/        # Categoria D.3 — Trem, bolha, fruta, água, areia, zabumba, livro
      /plataforma_movimento/   # Categoria D.4 — Asas, passos, pouso, checkpoints, enguiço vilões
    /musica_ambiencia/
      /ambiencias_ilhas/       # Categoria D.5 — 6 loops contínuos de natureza brasileira
      /trilhas_stems/          # Categoria D.6 — 6 temas × 3 stems adaptativos (Base, Harmonia, Full)
```

---

## 3. TABELA MESTRE INDEXADA DE GRAVAÇÃO (CATEGORIAS A, B, C e D)

### CATEGORIA A — Vozes de Personagens (Interface, Tutoriais, Mapas, Minijogos, História e Álbum)

#### A.1 — Interface, Seleção de Perfil, Onboarding e Diagnóstico (`vozes/ui_onboarding/`)

| ID Único | Nome Exato do Arquivo | Personagem | Direção de Atuação / Emoção | Texto Exato para Locução | Evento de Disparo no Jogo |
| :--- | :--- | :---: | :--- | :--- | :--- |
| `VOX-UI-001` | `vox_ui_001_splash_boas_vindas.ogg` | `LALA` | Sorridente, acolhedora, energia solar | *"Olá! Bem-vindo às Ilhas de Pindorama Sonora! Vamos aprender a ler brincando?"* | Abertura da `SplashScene` |
| `VOX-UI-002` | `vox_ui_002_splash_cta_jogar.ogg` | `LALA` | Convidativa e clara | *"Toque no botão verde Jogar para começar nossa aventura!"* | Botão de áudio da `SplashScene` |
| `VOX-UI-003` | `vox_ui_003_onb_quem_acessa.ogg` | `NARR` | Calma, institucional acolhedora | *"Quem está acessando agora? Toque em Sou Criança, Sou Responsável ou Sou Professor."* | `WelcomeOnboardingScene` |
| `VOX-UI-004` | `vox_ui_004_legal_resumo.ogg` | `NARR` | Serena, clara e transparente | *"Seus dados ficam protegidos apenas neste computador, sem anúncios e com total segurança para a criança."* | `LegalTermsScene` (botão ouvir) |
| `VOX-UI-005` | `vox_ui_005_perfil_primeiro.ogg` | `LALA` | Entusiasmada, amigável | *"Oi! Eu sou a Lalá! Vamos criar o seu perfil de explorador para começar a brincar?"* | `ProfileSelectScene` (0 perfis) |
| `VOX-UI-006` | `vox_ui_006_perfil_escolher.ogg` | `LALA` | Alegre e calorosa | *"Quem vai brincar hoje? Toque no seu retrato!"* | `ProfileSelectScene` (com perfis) |
| `VOX-UI-007` | `vox_ui_007_perfil_saudacao.ogg` | `LALA` | Afetuosa (sem nome variável para pureza de estúdio!) | *"Que alegria te ver de novo! Preparado para explorar as ilhas hoje?"* | Seleção de perfil existente |
| `VOX-UI-008` | `vox_ui_008_preview_lala.ogg` | `LALA` | Brilhante e articulada | *"Oi! Eu sou a Lalá! Vamos explorar as ilhas e descobrir novas palavras juntos?"* | Seletor de voz (Lalá) |
| `VOX-UI-009` | `vox_ui_009_preview_lucas.ogg` | `LUCAS` | Amigável e aventureiro | *"Oi! Eu sou o Lucas! Cada letra que aprendemos abre um novo caminho de aventura!"* | Seletor de voz (Lucas) |
| `VOX-UI-010` | `vox_ui_010_preview_bia.ogg` | `BIA` | Suave, pausada e expressiva | *"Olá! Eu sou a Bia. Vamos ler com calma, no seu tempo, aproveitando cada história!"* | Seletor de voz (Bia) |
| `VOX-UI-011` | `vox_ui_011_plac_intro.ogg` | `LALA` | Muito acolhedora, zero pressão de prova | *"Antes de viajar pelo arquipélago, vamos fazer uma pequena aventura de boas-vindas para eu conhecer o que você já sabe. Não tem problema errar, é só brincar!"* | `PlacementScene` (Intro) |
| `VOX-UI-012` | `vox_ui_012_plac_concluida.ogg` | `LALA` | Celebração calorosa | *"Aventura de boas-vindas concluída! Você ganhou sua insígnia de explorador! Vamos abrir o mapa das ilhas!"* | `PlacementScene` (Conclusão) |
| `VOX-UI-013` | `vox_ui_013_modal_sair_sessao.ogg` | `LALA` | Gentil e compreensiva | *"Você está indo super bem! Quer continuar brincando ou voltar para o mapa agora?"* | Modal de pausa/voltar em `SessionScene` |

#### A.2 — Mapa das Ilhas, Anfitriões e Vinhetas Cômicas dos Chefes (`vozes/mapas_historia/`)

| ID Único | Nome Exato do Arquivo | Personagem | Direção de Atuação / Emoção | Texto Exato para Locução | Evento de Disparo no Jogo |
| :--- | :--- | :---: | :--- | :--- | :--- |
| `VOX-MAP-001` | `vox_map_001_escolha_ilha.ogg` | `LALA` | Convidativa, brisa marítima | *"Escolha uma ilha iluminada no mapa e toque em Explorar Ilha!"* | Entrada na `WorldMapScene` |
| `VOX-MAP-002` | `vox_map_002_nova_ilha_aberta.ogg` | `LALA` | Maravilhada, descoberta mágica | *"Uau! A névoa cinzenta se espalhou e uma nova ilha surgiu brilhando no mar!"* | Desbloqueio de nova ilha no Mapa |
| `VOX-MAP-003` | `vox_map_003_ilha_bloqueada.ogg` | `LALA` | Encorajadora, nunca frustrante | *"Essa ilha ainda está coberta pela névoa! Vamos conquistar mais estrelas nas ilhas anteriores para iluminar o caminho!"* | Clique em ilha com cadeado |
| `VOX-MAP-004` | `vox_map_004_ilha1_praia_lala.ogg` | `LALA` | Solar e alegre | *"Bem-vindo à Praia das Vogais! Vamos brincar com rimas, palmas e acender o farol das cinco vogais!"* | Seleção da Ilha 1 no Mapa |
| `VOX-MAP-005` | `vox_map_005_ilha1_tico_host.ogg` | `TICO` | Musical, vibrante | *"Olá, navegante! Eu sou o Tico Tucano! As ondas da Praia das Vogais estão cantando pra você!"* | Saudação do anfitrião Ilha 1 |
| `VOX-MAP-006` | `vox_map_006_ilha2_floresta_lala.ogg` | `LALA` | Curiosa e encantada | *"Bem-vindo à Floresta Amazônica! Aqui moram as consoantes e as famílias silábicas!"* | Seleção da Ilha 2 no Mapa |
| `VOX-MAP-007` | `vox_map_007_ilha2_caju_host.ogg` | `CAJU` | Bem-humorado, elástico | *"Weba! Eu sou o Caju Sapo! Vamos pular de folha em folha juntando cada sílaba da floresta!"* | Saudação do anfitrião Ilha 2 |
| `VOX-MAP-008` | `vox_map_008_ilha3_arraial_lala.ogg` | `LALA` | Festiva e animada | *"Olha a festa junina! No Arraial vamos ler e montar palavras inteiras!"* | Seleção da Ilha 3 no Mapa |
| `VOX-MAP-009` | `vox_map_009_ilha3_capivara_host.ogg` | `CAPI` | Maternal, musical nordestina | *"Chegue mais perto da fogueira! Aqui na minha sanfona toda palavra vira música boa!"* | Saudação da anfitriã Ilha 3 |
| `VOX-MAP-010` | `vox_map_010_ilha4_rio_lala.ogg` | `LALA` | Fluida e aventureira | *"Bem-vindo ao Rio dos Botos! Vamos descobrir os dígrafos e as sílabas especiais!"* | Seleção da Ilha 4 no Mapa |
| `VOX-MAP-011` | `vox_map_011_ilha4_pipoca_host.ogg` | `PIPO` | Risonho e ágil | *"Oiê! Eu sou o Pipoca! Vamos mergulhar nas águas claras e destravar todos os sons do rio!"* | Saudação do anfitrião Ilha 4 |
| `VOX-MAP-012` | `vox_map_012_ilha5_folclore_lala.ogg` | `LALA` | Encantada, contadora | *"Bem-vindo ao Sítio do Folclore! O Saci e o Boi Estrela querem ler frases e histórias com você!"* | Seleção da Ilha 5 no Mapa |
| `VOX-MAP-013` | `vox_map_013_ilha5_saci_host.ogg` | `SACI` | Travesso amigável | *"Haha! Trouxe um redemoinho cheio de adivinhas e histórias brasileiras pra gente desvendar!"* | Saudação do anfitrião Ilha 5 |
| `VOX-MAP-014` | `vox_map_014_ilha6_torre_lala.ogg` | `LALA` | Épica gentil, confiante | *"Chegamos à Torre Cifra-Cinza! Com tudo o que você aprendeu a ler, vamos devolver as cores para todo o arquipélago!"* | Seleção da Ilha 6 Secreta |
| `VOX-BOS-001` | `vox_bos_001_murilo_intro.ogg` | `LALA` | Bem-humorada, confiante | *"Olha quem chegou: o atrapalhado Murilo Muro-Alto tentou tampar as vogais do Farol com placas cinzas! Vamos responder com calma para devolver todas as cores da praia!"* | `BossGate` Ilha 1 — Intro |
| `VOX-BOS-002` | `vox_bos_002_murilo_vitoria.ogg` | `LALA` | Risonha, festiva | *"Murilo tropeçou no próprio megafone e recuou soltando confete colorido! O Farol das Vogais brilha de novo!"* | `BossGate` Ilha 1 — Vitória |
| `VOX-BOS-003` | `vox_bos_003_bauxita_intro.ogg` | `LALA` | Animada, aventureira | *"O Coronel Bento Bauxita misturou as placas da Grande Samaúma! Mostre o poder das consoantes e sílabas para fazer a floresta cantar!"* | `BossGate` Ilha 2 — Intro |
| `VOX-BOS-004` | `vox_bos_004_bauxita_vitoria.ogg` | `LALA` | Alegre, encantada | *"A máquina do Coronel Bauxita soltou bolhas de sabão e flores de ipê! A Grande Samaúma voltou a brilhar!"* | `BossGate` Ilha 2 — Vitória |
| `VOX-BOS-005` | `vox_bos_005_clotilde_intro.ogg` | `LALA` | Ritmada e calorosa | *"A Condessa Clotilde Sem-Ritmo tentou esconder as palavras da festa junina! Leia cada desafio para a sanfona da Dona Capivara voltar a tocar!"* | `BossGate` Ilha 3 — Intro |
| `VOX-BOS-006` | `vox_bos_006_clotilde_vitoria.ogg` | `LALA` | Empolgada, musical | *"A peruca-metrônomo da Condessa Clotilde começou a dançar xote! O Arraial explodiu em cores e música!"* | `BossGate` Ilha 3 — Vitória |
| `VOX-BOS-007` | `vox_bos_007_escoria_intro.ogg` | `LALA` | Determinada e serena | *"O Capitão Escória trancou as placas de dígrafos no Encontro das Águas! Desvende cada som para o Pipoca voltar a dar piruetas no rio!"* | `BossGate` Ilha 4 — Intro |
| `VOX-BOS-008` | `vox_bos_008_escoria_vitoria.ogg` | `LALA` | Radiante | *"O papagaio de lata do Capitão Escória aplaudiu você e a barcaça virou um jardim flutuante! O rio está cristalino!"* | `BossGate` Ilha 4 — Vitória |
| `VOX-BOS-009` | `vox_bos_009_espelho_intro.ogg` | `LALA` | Clara e inspiradora | *"O Doutor Espelho-Torto embaralhou as histórias do Sítio do Folclore! Leia as frases com atenção ao lado do Saci e do Boi Estrela!"* | `BossGate` Ilha 5 — Intro |
| `VOX-BOS-010` | `vox_bos_010_espelho_vitoria.ogg` | `LALA` | Triunfante e carinhosa | *"As antenas tortas do Doutor Espelho-Torto giraram em espiral e viraram vaga-lumes dourados! Você conquistou a Coroa do Leitor!"* | `BossGate` Ilha 5 — Vitória |

#### A.3 — Enunciados Canônicos dos 15 Minijogos de Alfabetização (`vozes/instrucoes_minijogos/`)

| ID Único | Nome Exato do Arquivo | Personagem | Minijogo (`ExerciseType`) | Texto Exato para Locução |
| :--- | :--- | :---: | :--- | :--- |
| `VOX-INS-001` | `vox_ins_001_baloes_letra_som.ogg` | `LALA` | Balões (`LetterSound`) | *"Estoure o balão com a letra deste som:"* |
| `VOX-INS-002` | `vox_ins_002_areia_traco.ogg` | `LALA` | Areia Mágica (`LetterTrace`) | *"Desenhe a letra na areia seguindo os pontinhos:"* |
| `VOX-INS-003` | `vox_ins_003_lagoa_espelhada.ogg` | `LALA` | Lagoa Espelhada (`MirrorLetters`) | *"Encontre todas as conchas com a letra:"* |
| `VOX-INS-004` | `vox_ins_004_rimas_sapo.ogg` | `LALA` | Sapo da Lagoa (`Rhyme` — rima) | *"Qual palavra rima com:"* |
| `VOX-INS-005` | `vox_ins_005_som_inicial_sapo.ogg` | `LALA` | Sapo da Lagoa (`Rhyme` — aliteração) | *"Qual palavra começa com o mesmo som de:"* |
| `VOX-INS-006` | `vox_ins_006_tambor_contagem.ogg` | `LALA` | Tambor do Boi-Bumbá (`SyllableCount`) | *"Bata o tambor uma vez para cada sílaba da palavra:"* |
| `VOX-INS-007` | `vox_ins_007_pomar_silaba.ogg` | `LALA` | Pomar do Cajueiro (`SyllableHunt`) | *"Colha a fruta que tem a sílaba:"* |
| `VOX-INS-008` | `vox_ins_008_ponte_silabas.ogg` | `LALA` | Ponte das Sílabas (`SyllableCloze`) | *"Qual sílaba completa a ponte da palavra?"* |
| `VOX-INS-009` | `vox_ins_009_trem_silabas.ogg` | `LALA` | Trem das Sílabas (`WordBuild`) | *"Monte a palavra colocando as sílabas nos vagões do trem:"* |
| `VOX-INS-010` | `vox_ins_010_fabrica_sons.ogg` | `LALA` | Fábrica de Sons (`PhonemeBlend`) | *"Junte os sons da fábrica e descubra qual é a palavra!"* |
| `VOX-INS-011` | `vox_ins_011_pescaria_ouvir.ogg` | `LALA` | Pescaria (`WordListen`) | *"Ouça com atenção e pesque o peixe com a palavra certa:"* |
| `VOX-INS-012` | `vox_ins_012_escada_magica.ogg` | `LALA` | Escada Mágica (`WordLadder`) | *"Troque apenas uma letra para transformar a palavra:"* |
| `VOX-INS-013` | `vox_ins_013_memoria_floresta.ogg` | `LALA` | Memória da Floresta (`MemoryMatch`) | *"Vire duas cartas para juntar cada palavra com a sua figura!"* |
| `VOX-INS-014` | `vox_ins_014_livro_palavra.ogg` | `LALA` | Livro Mágico (`WordRead`) | *"Leia a palavra com calma e toque na figura certa:"* *(nota: não fala a palavra-alvo antes da criança ler!)* |
| `VOX-INS-015` | `vox_ins_015_livro_frase.ogg` | `LALA` | Livro Mágico (`SentenceRead`) | *"Leia a frase na página do livro e responda à pergunta:"* |
| `VOX-INS-016` | `vox_ins_016_adivinha_saci.ogg` | `SACI` | Adivinha do Saci (`RiddleRead`) | *"Leia a adivinha do Saci e descubra qual é a resposta!"* |
| `VOX-INS-017` | `vox_ins_017_trem_frases.ogg` | `LALA` | Trem das Frases (`SentenceBuild`) | *"Coloque as palavras em ordem nos vagões para formar a frase:"* |

#### A.4 — Álbum "Caderno da Expedição": 24 Figurinhas + 24 Notas da Bia (`vozes/album_figurinhas/`)
- `VOX-FIG-000` (`vox_fig_000_instrucao_album.ogg`, `BIA`): *"Toque em uma figurinha colorida do nosso Caderno da Expedição para ouvir uma curiosidade brasileira!"*
- Para cada uma das **24 figurinhas** de `StickerCatalog.All` (`01` a `24`), gravar pela personagem **`BIA`** (tom encantado de diário de campo) a curiosidade seguida da nota do caderno (`vox_fig_001_arara_azul.ogg` .. `vox_fig_024_pao_de_queijo.ogg`):
  1. `VOX-FIG-001` (`arara_azul`): *"Arara-azul. A arara-azul é a maior arara do mundo e adora comer cocos de palmeira. Nota do caderno: Lalá carrega a bússola de latão da vovó no tornozelo e guia nossa expedição!"*
  2. `VOX-FIG-002` (`tucano`): *"Tucano. O tucano tem um bico enorme, mas bem levinho! Nota do caderno: Tico Tucano estala o bico feito castanhola quando o Farol das Vogais acende!"*
  3. `VOX-FIG-003` (`onca_pintada`): *"Onça-pintada. A onça-pintada é o maior felino das Américas e nada muito bem. Nota do caderno: Na Floresta Amazônica, até a onça para para ouvir o coro dos pássaros!"*
  4. `VOX-FIG-004` (`mico_leao`): *"Mico-leão-dourado. O mico-leão-dourado tem pelo cor de ouro e vive na Mata Atlântica. Nota do caderno: Quando a luz bate no pelo dourado, parece que o sol pousou na árvore!"*
  5. `VOX-FIG-005` (`boto`): *"Boto-cor-de-rosa. O boto-cor-de-rosa vive nos rios da Amazônia. Nota do caderno: Pipoca usa uma pétala de vitória-régia como boina torta quando faz piruetas!"*
  6. `VOX-FIG-006` (`tatu_bola`): *"Tatu-bola. O tatu-bola vira uma bolinha para se proteger. Nota do caderno: O tatu-bola adora rolar no compasso da zabumba nas trilhas do sertão!"*
  7. `VOX-FIG-007` (`capivara`): *"Capivara. A capivara é o maior roedor do mundo e é muito tranquila. Nota do caderno: Dona Capivara bate a patinha marcando cada sílaba na sua sanfona de oito baixos!"*
  8. `VOX-FIG-008` (`jabuti`): *"Jabuti. O jabuti anda devagarinho e pode viver muitos e muitos anos. Nota do caderno: Com calma e sem pressa, cada passo leva longe, igual aprender a ler!"*
  9. `VOX-FIG-009` (`peixe_boi`): *"Peixe-boi. O peixe-boi é grandão, calmo e come plantas aquáticas. Nota do caderno: Os peixes-boi ajudam os viajantes a atravessar o Encontro das Águas em paz!"*
  10. `VOX-FIG-010` (`tamandua`): *"Tamanduá-bandeira. O tamanduá-bandeira come formigas com sua língua comprida. Nota do caderno: Sua cauda parece uma bandeira fofinha balançando na brisa quente!"*
  11. `VOX-FIG-011` (`lobo_guara`): *"Lobo-guará. O lobo-guará tem pernas longas e adora comer fruta-do-lobo. Nota do caderno: Ele caminha elegante pelas colinas douradas sob a luz das estrelas!"*
  12. `VOX-FIG-012` (`preguica`): *"Bicho-preguiça. O bicho-preguiça passa quase o dia todo pendurado nas árvores. Nota do caderno: A preguiça sempre sorri lá do alto da Samaúma torcendo pela leitura!"*
  13. `VOX-FIG-013` (`saci`): *"Saci. O Saci é um menino travesso de uma perna só e gorro vermelho. Nota do caderno: O Saci usa o Vento das Frases para espantar boatos e espalhar risadas!"*
  14. `VOX-FIG-014` (`curupira`): *"Curupira. O Curupira protege a floresta e tem os pés virados para trás. Nota do caderno: Nenhuma máquina barulhenta consegue enganar o guardião das trilhas verdes!"*
  15. `VOX-FIG-015` (`iara`): *"Iara. A Iara é a mãe-d'água que canta nos rios. Nota do caderno: O canto da Iara acorda os ecos mais bonitos das águas amazônicas!"*
  16. `VOX-FIG-016` (`boitata`): *"Boitatá. O Boitatá é uma cobra de fogo que protege os campos. Nota do caderno: Sua luz dourada protege o bosque dos vaga-lumes durante a noite estrelada!"*
  17. `VOX-FIG-017` (`boi_bumba`): *"Boi-bumbá. O boi-bumbá dança nas festas de Parintins, no Amazonas. Nota do caderno: O Boi Estrela tem veludo bordado, fitas brilhantes e uma estrela luminosa na testa!"*
  18. `VOX-FIG-018` (`caju`): *"Caju. O caju é uma fruta brasileira, e a castanha fica do lado de fora! Nota do caderno: Na Praia das Vogais, o cheiro de caju fresco anuncia hora da merenda!"*
  19. `VOX-FIG-019` (`acai`): *"Açaí. O açaí é uma frutinha roxa que nasce em palmeiras da Amazônia. Nota do caderno: Uma tigela de açaí dá energia de sobra para explorar a floresta inteira!"*
  20. `VOX-FIG-020` (`pipa`): *"Pipa. Soltar pipa é uma brincadeira que colore o céu do Brasil. Nota do caderno: As pipas dançam na Brisa Falante desenhando letras no azul do céu!"*
  21. `VOX-FIG-021` (`peteca`): *"Peteca. A peteca foi inventada pelos povos indígenas do Brasil. Nota do caderno: Lucas e eu adoramos contar sílabas enquanto a peteca sobe e desce!"*
  22. `VOX-FIG-022` (`fogueira`): *"Fogueira junina. Nas festas juninas tem fogueira, quadrilha e muita pipoca. Nota do caderno: Ao redor da fogueira, cada palavra ganha calor, música e amizade!"*
  23. `VOX-FIG-023` (`sanfona`): *"Sanfona. A sanfona toca forró e baião nas festas do Nordeste. Nota do caderno: Quando a sanfona abre o fole, o Borrão Cinzento derrete na hora!"*
  24. `VOX-FIG-024` (`pao_de_queijo`): *"Pão de queijo. O pão de queijo é uma delícia de Minas Gerais. Nota do caderno: Na mochila do Lucas sempre sobra espaço para um pão de queijo quentinho!"*

---

### CATEGORIA B — Banco Fonético e Pedagógico Completo (Letras vs. Fonemas, Sílabas, Palavras, Frases e Adivinhas)

> **ATENÇÃO FONOAUDIOLÓGICA CRÍTICA (`REQ-AUD-001`):** Crianças com dislexia falham na síntese fonêmica (`F` + `A` -> `FA`) quando um software ensina o **nome da letra** (*"éfe"*) achando que é o **som da letra** (*"éfe" + "a" = "éfea"*, erro clássico!). Por isso, a Tabela B.1 (**Nome da Letra**) e a Tabela B.2 (**Fonema Isolado Puro**) são **100% separadas** e jamais podem ser confundidas na gravação!

#### B.1 vs. B.2 — Nomes das 26 Letras (`fonetica/nomes_letras/*.wav`) × 31 Fonemas Isolados Puros (`fonetica/fonemas_isolados/*.wav`) + 22 Pistas Fônicas

| Grafema | **B.1 Nome da Letra** (`ID` / `Arquivo` / `Locução`) | **B.2 Fonema Isolado Puro** (`ID` / `Arquivo` / `IPA`) | Nota Técnica Obrigatória de Pronúncia do Fonema Isolado (Gravação Humana Limpa!) | **Pista Fônica Associada** (`VOX-CUE-*` em `fonemas_isolados/`) |
| :---: | :--- | :--- | :--- | :--- |
| **A** | `VOX-LET-A` (`let_a.wav`) -> *"á"* | `VOX-FON-001` (`fon_001_a_aberto.wav`) -> `/a/`<br/>`VOX-FON-002` (`fon_002_a_nasal.wav`) -> `/ɐ̃/` | Vogal oral aberta limpa `[aː]` (`~450 ms`); variante nasal `[ɐ̃ː]` para `Ã/AN/AM`. | `vox_cue_a.ogg`: *"A, de abacaxi. Som: /a/."* |
| **B** | `VOX-LET-B` (`let_b.wav`) -> *"bê"* | `VOX-FON-003` (`fon_003_b.wav`) -> `/b/` | Bilabial oclusiva **sonora** curta `[b]` (`~140 ms`). Vibração laríngea real, **proibido falar "bê" ou "bã"!** | `vox_cue_b.ogg`: *"B, de bola."* |
| **C** | `VOX-LET-C` (`let_c.wav`) -> *"cê"* | `VOX-FON-004` (`fon_004_k.wav`) -> `/k/`<br/>`VOX-FON-005` (`fon_005_s_ceci.wav`) -> `/s/` | `/k/` (`CA/CO/CU`): plosão velar **surda** seca `[k]` sem vogal! `/s/` (`CE/CI`): fricativa `[sː]`. | `vox_cue_c.ogg`: *"C, de caju."* |
| **D** | `VOX-LET-D` (`let_d.wav`) -> *"dê"* | `VOX-FON-006` (`fon_006_d.wav`) -> `/d/` | Alveolar oclusiva **sonora** limpa `[d]` (evitar africada `[dʒ]` no fonema puro para não confundir com `J`). | `vox_cue_d.ogg`: *"D, de dado."* |
| **E** | `VOX-LET-E` (`let_e.wav`) -> *"é"* | `VOX-FON-007` (`fon_007_e_aberto.wav`) -> `/ɛ/`<br/>`VOX-FON-008` (`fon_008_e_fechado.wav`) -> `/e/`<br/>`VOX-FON-009` (`fon_009_e_nasal.wav`) -> `/ẽ/` | Gravar separadamente timbre aberto (*"pé"* `/ɛ/`), fechado (*"elefante"* `/e/`) e nasal (`/ẽ/`). | `vox_cue_e.ogg`: *"E, de elefante."* |
| **F** | `VOX-LET-F` (`let_f.wav`) -> *"éfe"* | `VOX-FON-010` (`fon_010_f.wav`) -> `/f/` | **Apenas sopro labiodental contínuo surdo `[ffff]` (`~500 ms`)!** Zero corda vocal, zero vogal *"fê"*! | `vox_cue_f.ogg`: *"F, de foca. Ouça o ventinho: /ffff/."* |
| **G** | `VOX-LET-G` (`let_g.wav`) -> *"gê"* | `VOX-FON-011` (`fon_011_g.wav`) -> `/g/`<br/>`VOX-FON-012` (`fon_012_j_gegi.wav`) -> `/ʒ/` | `/g/` (`GA/GO/GU`): oclusiva velar sonora curta `[g]`; `/ʒ/` (`GE/GI`): fricativa sonora `[ʒː]`. | `vox_cue_g.ogg`: *"G, de gato."* |
| **H** | `VOX-LET-H` (`let_h.wav`) -> *"agá"* | *(mudo inicial — pista explicativa)* | No início da palavra em PT-BR não tem som próprio; explicado na pista `vox_cue_h.ogg`. | `vox_cue_h.ogg`: *"H, de hipopótamo. No começo da palavra o H fica quietinho!"* |
| **I** | `VOX-LET-I` (`let_i.wav`) -> *"i"* | `VOX-FON-013` (`fon_013_i.wav`) -> `/i/`<br/>`VOX-FON-014` (`fon_014_i_nasal.wav`) -> `/ĩ/` | Vogal anterior alta `[iː]` limpa (`~450 ms`) + variante nasal `[ĩː]`. | `vox_cue_i.ogg`: *"I, de ilha. Som: /i/."* |
| **J** | `VOX-LET-J` (`let_j.wav`) -> *"jóta"* | `VOX-FON-015` (`fon_015_j.wav`) -> `/ʒ/` | Fricativa pós-alveolar **sonora** contínua `[ʒʒʒʒ]` (`~500 ms`, como motor suave; contraste com `/ʃ/`). | `vox_cue_j.ogg`: *"J, de jacaré. Som: /ʒʒʒ/."* |
| **K** | `VOX-LET-K` (`let_k.wav`) -> *"cá"* | *(reutiliza `VOX-FON-004` `/k/`)* | Mesmo fonema oclusivo velar surdo `[k]`. | — |
| **L** | `VOX-LET-L` (`let_l.wav`) -> *"éle"* | `VOX-FON-016` (`fon_016_l.wav`) -> `/l/` | Lateral alveolar sonora sustentada `[llll]` (`~500 ms`), língua tocando atrás dos incisivos superiores, sem vogal! | `vox_cue_l.ogg`: *"L, de lua. Som: /llll/."* |
| **M** | `VOX-LET-M` (`let_m.wav`) -> *"éme"* | `VOX-FON-017` (`fon_017_m.wav`) -> `/m/` | Nasal bilabial contínua lábios fechados `[mmmm]` (`~500 ms`), sem abrir a boca no final! | `vox_cue_m.ogg`: *"M, de macaco. Som: /mmmm/."* |
| **N** | `VOX-LET-N` (`let_n.wav`) -> *"éne"* | `VOX-FON-018` (`fon_018_n.wav`) -> `/n/` | Nasal alveolar contínua lábios entreabertos `[nnnn]` (`~500 ms`), língua no alvéolo, sem vogal final! | `vox_cue_n.ogg`: *"N, de navio. Som: /nnnn/."* |
| **O** | `VOX-LET-O` (`let_o.wav`) -> *"ó"* | `VOX-FON-019` (`fon_019_o_aberto.wav`) -> `/ɔ/`<br/>`VOX-FON-020` (`fon_020_o_fechado.wav`) -> `/o/`<br/>`VOX-FON-021` (`fon_021_o_nasal.wav`) -> `/õ/` | Timbre aberto (*"sol"* `/ɔ/`), fechado (*"ovo"* `/o/`) e nasal (`/õ/`). | `vox_cue_o.ogg`: *"O, de ovo."* |
| **P** | `VOX-LET-P` (`let_p.wav`) -> *"pê"* | `VOX-FON-022` (`fon_022_p.wav`) -> `/p/` | Plosão bilabial **surda** seca `[p]` (`~110 ms`, zero voz laríngea, zero *"pê"*!). Contraste puro com `/b/`. | `vox_cue_p.ogg`: *"P, de pipa."* |
| **Q** | `VOX-LET-Q` (`let_q.wav`) -> *"quê"* | *(reutiliza `VOX-FON-004` `/k/`)* | Sempre acompanhado de `U` (`QUE/QUI/QUA`). | — |
| **R** | `VOX-LET-R` (`let_r.wav`) -> *"érre"* | `VOX-FON-023` (`fon_023_r_forte.wav`) -> `/ʁ/`<br/>`VOX-FON-024` (`fon_024_r_brando.wav`) -> `/ɾ/` | `/ʁ/` forte inicial/`RR` (`"rato"`, sopro glotal/velar `[hhh/χ]`) vs. `/ɾ/` tepe brando intervocálico (`"arara"`). | `vox_cue_r.ogg`: *"R, de rato."* |
| **S** | `VOX-LET-S` (`let_s.wav`) -> *"ésse"* | `VOX-FON-025` (`fon_025_s.wav`) -> `/s/` | Fricativa alveolar **surda** contínua `[ssss]` (`~500 ms`, som da cobrinha/vento, zero corda vocal!). | `vox_cue_s.ogg`: *"S, de sapo. Som: /ssss/."* |
| **T** | `VOX-LET-T` (`let_t.wav`) -> *"tê"* | `VOX-FON-026` (`fon_026_t.wav`) -> `/t/` | Plosão alveolar **surda** seca `[t]` (`~110 ms`, sem africada `[tʃ]` e sem vogal!). Contraste puro com `/d/`. | `vox_cue_t.ogg`: *"T, de tatu."* |
| **U** | `VOX-LET-U` (`let_u.wav`) -> *"u"* | `VOX-FON-027` (`fon_027_u.wav`) -> `/u/`<br/>`VOX-FON-028` (`fon_028_u_nasal.wav`) -> `/ũ/` | Vogal posterior arredondada `[uː]` (`~450 ms`) + variante nasal `[ũː]`. | `vox_cue_u.ogg`: *"U, de uva. Som: /u/."* |
| **V** | `VOX-LET-V` (`let_v.wav`) -> *"vê"* | `VOX-FON-029` (`fon_029_v.wav`) -> `/v/` | Fricativa labiodental **sonora** contínua `[vvvv]` (`~500 ms`, vibração nítida nos lábios; contraste puro com `/f/`!). | `vox_cue_v.ogg`: *"V, de vaca. Som: /vvvv/."* |
| **W / Y** | `VOX-LET-W` (`let_w.wav`) -> *"dáblio"*<br/>`VOX-LET-Y` (`let_y.wav`) -> *"ípsilon"* | *(vogais/semivogais `/w/`, `/j/`)* | Apenas reconhecimento alfabético complementar. | — |
| **X / CH** | `VOX-LET-X` (`let_x.wav`) -> *"xis"* | `VOX-FON-030` (`fon_030_x_ch.wav`) -> `/ʃ/` | Fricativa pós-alveolar **surda** contínua `[ʃʃʃʃ]` (`~500 ms`, som de chuva/silêncio gentil, sem vogal!). | `vox_cue_x.ogg`: *"X, de xícara. Som: /ʃʃʃ/."* |
| **Z** | `VOX-LET-Z` (`let_z.wav`) -> *"zê"* | `VOX-FON-031` (`fon_031_z.wav`) -> `/z/` | Fricativa alveolar **sonora** contínua `[zzzz]` (`~500 ms`, som da abelhinha; contraste puro com `/s/`!). | `vox_cue_z.ogg`: *"Z, de zebra. Som: /zzzz/."* |
| **LH / NH** | *(Dígrafos Ilha 4)* | `VOX-FON-032` (`fon_032_lh.wav`) -> `/ʎ/`<br/>`VOX-FON-033` (`fon_033_nh.wav`) -> `/ɲ/` | Palatal lateral `/ʎ/` e palatal nasal `/ɲ/` sustentadas suaves (`~400 ms`) para apoio na Ilha 4. | — |

#### B.3 — Matriz Completa das 133 Sílabas Canônicas (`fonetica/silabas_simples/` e `silabas_complexas/`)
- **Padrão de ID e Arquivo:** `VOX-SIL-<SILABA>` -> `sil_<silaba_ascii>.wav` (ex.: `VOX-SIL-FA` -> `sil_fa.wav`, `VOX-SIL-CAO` -> `sil_cao.wav`, `VOX-SIL-LHA` -> `sil_lha.wav`).
- **Direção de Pronúncia:** Vogal aberta/neutra natural de leitura silábica escolar brasileira (`FA = /fa/`, `FE = /fe/` neutro claro, `FI = /fi/`, `FO = /fo/`, `FU = /fu/`; `RA..RU` em `silabas_simples/` pronunciadas com `/ʁ/` inicial de palavra como em *rato*, e `RRA..RRU` em `silabas_complexas/` idênticas ao `/ʁ/` forte para os exercícios de dígrafo!).
- **Lista Fechada das 79 Sílabas Simples (`fonetica/silabas_simples/`):**
  - `FA, FE, FI, FO, FU` | `VA, VE, VI, VO, VU` | `MA, ME, MI, MO, MU` | `NA, NE, NI, NO, NU` | `LA, LE, LI, LO, LU` | `SA, SE, SI, SO, SU` | `JA, JE, JI, JO, JU` | `ZA, ZE, ZI, ZO, ZU` | `PA, PE, PI, PO, PU` | `BA, BE, BI, BO, BU` | `TA, TE, TI, TO, TU` | `DA, DE, DI, DO, DU` | `CA, CE, CI, CO, CU` | `GA, GE, GI, GO, GU` | `RA, RE, RI, RO, RU` | `XA, XE, XI, XO, XU` | `HA, HE, HI, HO, HU` *(85 incluindo `CE/CI/GE/GI` + 6 sílabas tônicas acentuadas do léxico: `FÁ, FÉ, JÁ, PÓ, XÍ, RÉ` = **91 arquivos curtos `.wav`**)*.
- **Lista Fechada das 58 Sílabas Complexas, Dígrafos, Nasais, CVC e CCV (`fonetica/silabas_complexas/`):**
  - **Dígrafos `CH / LH / NH / RR / SS / QU / GU`:** `CHA, CHE, CHI, CHO, CHU, CHÁ, CHOR` | `LHA, LHE, LHI, LHO, LHU` | `NHA, NHE, NHI, NHO, NHU, NHÃO` | `RRA, RRE, RRI, RRO, RRU` | `SSA, SSE, SSI, SSO, SSU` | `QUA, QUE, QUI, QUÁ, QUEI, QUIN, QUEN, GUA, GUE, GUI, GUEI`
  - **Nasais e Ditongos do Léxico:** `AN, EN, IN, ON, UN, ÃO, ÇA, PÃO, MÃO, CÃO, LÃO, MÃO, JÃO, GÃO, LEI, PEI, GOI, PRAI, SEI, SOU, DEI, FEI`
  - **CVC (Codas `R / S / L`):** `AR, ER, IR, OR, UR, AL, EL, IL, OL, UL, AS, ES, IS, OS, US, CAR, BAR, JAR, TER, SER, MOR, GOR, BUR, FER, COR, PAS, PÁS, MAS, VAS, RAS, PÊS, VES, PES, BÚS, ROS, SEL, COL, TAL, SOL, ROL, MEL, PEL, TEL, NEL, FES, CES, POR, HOR, TOR, SOR, RES`
  - **CCV (Encontros Consonantais):** `BRA, PRA, TRA, CRA, GRA, DRA, FRA, PLA, FLO, BRI, TRI, BLO, VRO, GRE, FRU, CLI, CRI`.

#### B.4 — Léxico Completo de 317 Palavras, 150 Frases e 20 Adivinhas (`fonetica/palavras_lexico/`, `frases_perguntas/`, `adivinhas_saci/`)

1. **Banco Completo das 317 Palavras de `Lexicon.Words` (`VOX-PAL-001` a `VOX-PAL-317` -> `fonetica/palavras_lexico/pal_<NNN>_<palavra_ascii>.ogg`):**
   - **Lote Prioritário P1 — As 52 Palavras Ilustradas (`ArtKeys.Words`, usadas em 12 dos 15 minijogos):**
     `001 abacaxi`, `002 abelha`, `003 arara`, `004 banana`, `005 bola`, `006 boneca`, `007 boto`, `008 caju`, `009 carro`, `010 casa`, `011 chave`, `012 chuva`, `013 coco`, `014 dado`, `015 elefante`, `016 estrela`, `017 faca`, `018 flor`, `019 foca`, `020 fogueira`, `021 gato`, `022 hipopotamo` (*hipopótamo*), `023 ilha`, `024 jacare` (*jacaré*), `025 leite`, `026 lua`, `027 macaco`, `028 mala`, `029 milho`, `030 navio`, `031 ninho`, `032 onca` (*onça*), `033 ovo`, `034 pao` (*pão*), `035 pato`, `036 peixe`, `037 peteca`, `038 pipa`, `039 pipoca`, `040 prato`, `041 queijo`, `042 rato`, `043 sapo`, `044 sol`, `045 suco`, `046 tatu`, `047 trem`, `048 tucano`, `049 uva`, `050 vaca`, `051 xicara` (*xícara*), `052 zebra`.
   - **Lote Prioritário P2 — Pares Mínimos Surda/Sonora (`D.SURDAS_SONORAS` — articulação consonantal ultra-nítida no ataque inicial!):**
     `053 bato`, `054 pote`, `055 bote`, `056 pico`, `057 bico`, `058 pula`, `059 bula`, `060 panda`, `061 banda`, `062 pode`, `063 bode`, `064 polo`, `065 bolo`, `066 tia`, `067 dia`, `068 tela`, `069 dela`, `070 tente`, `071 dente`, `072 moto`, `073 modo`, `074 fila`, `075 vila`, `076 foto`, `077 voto`, `078 calo`, `079 galo`, `080 cato`, `081 cola`, `082 gola`, `083 cota`, `084 gota`, `085 sela`, `086 zela`, `087 selo`, `088 zelo`, `089 caca` (*caça*), `090 chato`, `091 jato`, `092 queixo`, `093 cha` (*chá*), `094 ja` (*já*).
   - **Lote P3 — Demais 223 Palavras Curadas do `Lexicon.Words` (`095` a `317`, na ordem exata do código):**
     `095 mola`, `096 sola`, `097 mato`, `098 tato`, `099 maca`, `100 jaca`, `101 paca`, `102 lado`, `103 nado`, `104 papo`, `105 ripa`, `106 boca`, `107 toca`, `108 sopa`, `109 copa`, `110 sala`, `111 bala`, `112 fala`, `113 vela`, `114 lote`, `115 mico`, `116 rico`, `117 talo`, `118 rolo`, `119 bota`, `120 nota`, `121 pelo`, `122 gelo`, `123 fada`, `124 nada`, `125 lago`, `126 mago`, `127 pago`, `128 mula`, `129 luva`, `130 rede`, `131 sede`, `132 dedo`, `133 medo`, `134 cedo`, `135 xale`, `136 vale`, `137 fale`, `138 nave`, `139 hino`, `140 fino`, `141 sino`, `142 pino`, `143 povo`, `144 novo`, `145 pano`, `146 lobo`, `147 fogo`, `148 jogo`, `149 sofa` (*sofá*), `150 cafe` (*café*), `151 saci`, `152 tubo`, `153 asa`, `154 ave`, `155 rua`, `156 sua`, `157 pia`, `158 rio`, `159 fio`, `160 piano`, `161 miolo`, `162 goiaba`, `163 capivara`, `164 casaco`, `165 buraco`, `166 cabana`, `167 semana`, `168 caneca`, `169 panela`, `170 janela`, `171 canela`, `172 salada`, `173 tomate`, `174 abacate`, `175 tapete`, `176 cavalo`, `177 sapato`, `178 menino`, `179 menina`, `180 colina`, `181 parede`, `182 tulipa`, `183 jabuti`, `184 urubu`, `185 camelo`, `186 girafa`, `187 coruja`, `188 chinelo`, `189 bicho`, `190 chapeu` (*chapéu*), `191 mochila`, `192 bolacha`, `193 chocolate`, `194 chacara` (*chácara*), `195 chupeta`, `196 cachecol`, `197 filho`, `198 brilho`, `199 trilho`, `200 folha`, `201 bolha`, `202 escolha`, `203 ovelha`, `204 telha`, `205 pilha`, `206 trilha`, `207 coelho`, `208 pinho`, `209 caminho`, `210 passarinho`, `211 galinha`, `212 linha`, `213 rainha`, `214 minhoca`, `215 sonho`, `216 aranha`, `217 desenho`, `218 cozinha`, `219 caminhao` (*caminhão*), `220 barro`, `221 jarro`, `222 terra`, `223 serra`, `224 cachorro`, `225 morro`, `226 gorro`, `227 burro`, `228 ferro`, `229 barraca`, `230 garrafa`, `231 corrida`, `232 passaro` (*pássaro*), `233 osso`, `234 massa`, `235 passeio`, `236 vassoura`, `237 girassol`, `238 pessego` (*pêssego*), `239 travesseiro`, `240 assobio`, `241 pessoa`, `242 bussola` (*bússola*), `243 carrossel`, `244 pequeno`, `245 aqui`, `246 foguete`, `247 mangueira`, `248 guitarra`, `249 esquilo`, `250 quintal`, `251 periquito`, `252 queda`, `253 brinquedo`, `254 guarana` (*guaraná*), `255 aquario` (*aquário*), `256 mao` (*mão*), `257 cao` (*cão*), `258 balao` (*balão*), `259 mamao` (*mamão*), `260 limao` (*limão*), `261 leao` (*leão*), `262 feijao` (*feijão*), `263 manga`, `264 ponte`, `265 monte`, `266 fonte`, `267 pente`, `268 quente`, `269 samba`, `270 bambu`, `271 varanda`, `272 bandeira`, `273 gigante`, `274 estudante`, `275 tambor`, `276 pomba`, `277 vento`, `278 sanfona`, `279 farol`, `280 mar`, `281 lar`, `282 colar`, `283 pomar`, `284 mel`, `285 papel`, `286 pastel`, `287 anel`, `288 carta`, `289 festa`, `290 cesta`, `291 barco`, `292 porta`, `293 horta`, `294 torta`, `295 cor`, `296 amor`, `297 sorvete`, `298 cortina`, `299 escada`, `300 bruxa`, `301 placa`, `302 cravo`, `303 brasa`, `304 trapo`, `305 tropa`, `306 floresta`, `307 bloco`, `308 livro`, `309 tigre`, `310 dragao` (*dragão*), `311 fruta`, `312 grama`, `313 clima`, `314 pedra`, `315 cobra`, `316 praia`, `317 crianca` (*criança*).

2. **Banco das 150 Frases e Perguntas de Compreensão (`SentenceBank.All` -> `fonetica/frases_perguntas/`):**
   - `VOX-FRA-001` a `VOX-FRA-075` (`fra_001.ogg`..`fra_075.ogg`): As 75 frases simples de 3–4 palavras (ex.: `001` *"O sapo pula."*, `002` *"A bola rola."*, ..., `056` *"Lalá voa alto."*), acompanhadas de suas respectivas perguntas `VOX-PRG-001` a `VOX-PRG-075` (`prg_001.ogg` *"Quem pula?"*, etc.) — gravadas por **`LALA`** ou **`BIA`** em cadência pausada.
   - `VOX-FRA-076` a `VOX-FRA-150` (`fra_076.ogg`..`fra_150.ogg`) + `VOX-PRG-076` a `VOX-PRG-150`: As 75 frases de compreensão textual de `SentenceBank.Comprehension` (ex.: `076` *"O gato bebe leite."* / *"O que o gato bebe?"* até `150` *"Cada palavra lida acende uma nova luz."* / *"O que cada palavra acende?"*).
   - *(Script `tools/audio_pipeline/export_recording_csv.py` exportará automaticamente as 150 linhas de `SentenceBank.cs` em planilha `.csv` / lote JSON pronta para geração em lote ou teleprompter de estúdio).*

3. **Banco das 20 Adivinhas Rimadas do Saci (`RiddleAndLadderBank.Riddles` -> `fonetica/adivinhas_saci/adv_001..020.ogg`):**
   - Gravadas pela voz do **`SACI`** (ou **`BIA`**) com ritmo poético de quadra popular + pergunta final (*"Quem sou eu?"* / *"O que sou eu?"*):
     `VOX-ADV-001` (`arara`), `002` (`sapo`), `003` (`bola`), `004` (`abacaxi`), `005` (`tucano`), `006` (`boto`), `007` (`sol`), `008` (`lua`), `009` (`abelha`), `010` (`pipa`), `011` (`onca`), `012` (`pipoca`), `013` (`fogueira`), `014` (`trem`), `015` (`tatu`), `016` (`banana`), `017` (`zebra`), `018` (`elefante`), `019` (`chave`), `020` (`chuva`) — textos integrais já congelados em `src/AlphaKids.Domain/Curriculum/RiddleAndLadderBank.cs`.

---

### CATEGORIA C — Variações de Feedback Não-Mecânico (40 Clipes = 5 Variações × 8 Situações — `vozes/feedbacks/`)

| Grupo de Variação (`variationGroup`) | IDs (`VOX-FDB-*`) | Arquivos (`vozes/feedbacks/`) | Voz | As 5 Variações Obrigatórias (Sorteio Sem Repetição Consecutiva) |
| :--- | :--- | :--- | :---: | :--- |
| **C.1 Acerto de 1ª Tentativa** (`fdb_correct_first`) | `VOX-FDB-001..005` | `fdb_acerto1_v01..v05.ogg` | `LALA` | `v01`: *"Isso mesmo! Você acertou de primeira!"*<br/>`v02`: *"Brilhou! Que leitura caprichada!"*<br/>`v03`: *"Muito bem! Seu ouvido está super afiado!"*<br/>`v04`: *"Maravilha! Mais uma estrela pro nosso caminho!"*<br/>`v05`: *"Certinho! Continue assim, explorador!"* |
| **C.2 Acerto Após Dica / Persistência** (`fdb_correct_retry`) | `VOX-FDB-006..010` | `fdb_acertopersist_v01..v05.ogg` | `LALA` | `v01`: *"Aê! Viu como tentar de novo deu certo?"*<br/>`v02`: *"Muito bem! Com calma você descobriu a resposta!"*<br/>`v03`: *"Isso! Cada tentativa deixa sua leitura mais forte!"*<br/>`v04`: *"Conseguiu! Eu sabia que você ia encontrar!"*<br/>`v05`: *"Boa! Passo a passo a gente chega lá!"* |
| **C.3 1º Erro — Dúvida Gentil** (`fdb_gentle_error_1`) | `VOX-FDB-011..015` | `fdb_erro1_v01..v05.ogg` | `LALA` | `v01`: *"Quase! Vamos ouvir o som mais uma vez com calma?"*<br/>`v02`: *"Hmm, será que é essa? Tente olhar as outras opções!"*<br/>`v03`: *"Boa tentativa! Escute devagarinho e tente de novo."*<br/>`v04`: *"Ainda não é essa, mas você está pertinho!"*<br/>`v05`: *"Sem pressa! Vamos observar cada pedacinho outra vez?"* |
| **C.4 2º Erro — Incentivo + Apontamento IK** (`fdb_scaffold_error_2`) | `VOX-FDB-016..020` | `fdb_erro2_v01..v05.ogg` | `LALA` | `v01`: *"Olhe para onde minha asa está apontando! Essa dica ajuda bastante!"*<br/>`v02`: *"Vamos juntos! Deixei uma luz dourada brilhando perto do caminho certo."*<br/>`v03`: *"Repare no som do comecinho... olhe a carta que está brilhando!"*<br/>`v04`: *"Você consegue! Siga o brilho dourado que eu acendi pra você!"*<br/>`v05`: *"Olha só essa pista especial que separei pra te ajudar!"* |
| **C.5 3º Erro — Modelagem Guiada Acolhedora** (`fdb_modeled_error_3`) | `VOX-FDB-021..025` | `fdb_erro3_v01..v05.ogg` | `LALA` | `v01`: *"Vamos descobrir essa juntos! Olhe a resposta brilhando e toque nela comigo."*<br/>`v02`: *"Eu te mostro essa agora, e na próxima a gente pratica de novo!"*<br/>`v03`: *"Aprender juntos é mais gostoso! Veja qual era o par certinho."*<br/>`v04`: *"Olha aqui a resposta iluminada! Toque nela para seguirmos viagem."*<br/>`v05`: *"Sem problema nenhum! Guardamos essa palavra na memória e seguimos em frente!"* |
| **C.6 Pausa / Hesitação (`> 6,5 s`)** (`fdb_idle_nudge`) | `VOX-FDB-026..030` | `fdb_pausa_v01..v05.ogg` | `LALA` | `v01`: *"Se quiser ouvir de novo, é só tocar no botão azul de som!"*<br/>`v02`: *"Pode ir no seu tempo! Se precisar de ajuda, toque em Dica."*<br/>`v03`: *"Estou aqui do seu lado! Quer uma dica brilhante?"*<br/>`v04`: *"Toque no alto-falante quantas vezes quiser para escutar o som."*<br/>`v05`: *"Respire fundo e escolha com calma, não tem relógio correndo!"* |
| **C.7 Botão Dica Ativado** (`fdb_hint_activated`) | `VOX-FDB-031..035` | `fdb_dica_v01..v05.ogg` | `LALA` | `v01`: *"Olhe a dica brilhando em dourado!"*<br/>`v02`: *"Acendi uma pista especial! Escute o som com atenção."*<br/>`v03`: *"Minha bússola apontou o caminho! Veja onde está brilhando."*<br/>`v04`: *"Aqui vai uma ajudinha luminosa pra você!"*<br/>`v05`: *"Preste atenção na peça iluminada e no som que vou repetir!"* |
| **C.8 Vitória de Fase / Baú** (`fdb_stage_victory`) | `VOX-FDB-036..040` | `fdb_vitoria_v01..v05.ogg` | `LALA` | `v01`: *"Isso é mega-hiper-estrambólico! Você completou a jornada com brilho total!"*<br/>`v02`: *"Uau, quantas estrelas! Sua leitura iluminou toda a ilha!"*<br/>`v03`: *"Parabéns, grande leitor! Vamos abrir o nosso prêmio?"*<br/>`v04`: *"Festa em Pindorama Sonora! Você mandou super bem em todos os desafios!"*<br/>`v05`: *"Que orgulho da sua aventura! O caminho para a próxima etapa está aberto!"* |

---

### CATEGORIA D — Efeitos Sonoros (SFX), Foley, Ambiências e Trilhas Musicais (`/assets/audio/sfx/` e `/musica_ambiencia/`)

| Subcategoria | ID Único | Nome Exato do Arquivo | Formato / Canal | Descrição Acústica / Timbre e Evento de Disparo |
| :--- | :--- | :--- | :---: | :--- |
| **D.1 UI Madeira** | `SFX-UI-001..003` | `sfx_ui_wood_tap_01..03.wav` | `WAV Mono` | Toque tátil seco e quente em madeira nobre oca (`45 ms`, 3 micro-variações de pitch) — clique em botões padrão. |
| **D.1 UI Madeira** | `SFX-UI-004` | `sfx_ui_wood_hover_tick.wav` | `WAV Mono` | Roçar sutil de bambu/madeira (`22 ms`, `-24 LUFS`) — *hover* em botões e ilhas. |
| **D.1 UI Madeira** | `SFX-UI-005` | `sfx_ui_cta_green_confirm.wav` | `WAV Mono` | Clique de madeira + acorde curto ascendente de marimba/kalimba (`180 ms`) — botões `Jogar` / `Começar` / `Explorar Ilha`. |
| **D.1 UI Madeira** | `SFX-UI-006` | `sfx_ui_back_soft.wav` | `WAV Mono` | Toque duplo descendente suave de madeira (`110 ms`) — botão `Voltar` / fechar modal. |
| **D.1 UI Madeira** | `SFX-UI-007` | `sfx_ui_parchment_unroll.wav` | `WAV Mono` | Desenrolar macio de papel pergaminho (`280 ms`) — abertura de modais e mapas internos. |
| **D.1 UI Madeira** | `SFX-UI-008` | `sfx_ui_card_flip.wav` | `WAV Mono` | Virar carta de papel cartão (`120 ms`) — `Memória da Floresta` e cartas de leitura. |
| **D.2 Pedagógico** | `SFX-PED-001..003` | `sfx_ped_correct_chime_01..03.wav` | `WAV Estéreo` | Arpejo cristalino quente de marimba + harpa + sininho (`420 ms`, Lá Maior) — resposta correta. |
| **D.2 Pedagógico** | `SFX-PED-004..005` | `sfx_ped_gentle_try_01..02.wav` | `WAV Mono` | Duas notas graves aveludadas de cabaça/xilofone de madeira (`240 ms`) — **zero timbre de erro/buzzer!** |
| **D.2 Pedagógico** | `SFX-PED-006` | `sfx_ped_hint_sparkle.wav` | `WAV Estéreo` | Brilho mágico cintilante de carrilhão suave (`550 ms`) — ativação do botão `Dica` / bússola da Lalá. |
| **D.2 Pedagógico** | `SFX-PED-007..009` | `sfx_ped_star_pop_1..3.wav` | `WAV Estéreo` | Conquista progressiva da 1ª, 2ª e 3ª estrela (subida harmônica I -> III -> V, `350 ms` cada). |
| **D.2 Pedagógico** | `SFX-PED-010` | `sfx_ped_chest_unlock_open.ogg` | `OGG Estéreo` | Trava de latão abrindo + tampa de madeira + cascata dourada alegre (`1,8 s`) — `Tela de Prêmio do Baú`. |
| **D.2 Pedagógico** | `SFX-PED-011` | `sfx_ped_sticker_stamp.wav` | `WAV Mono` | Colagem suave de figurinha + brilho curto (`260 ms`) — nova figurinha no álbum. |
| **D.2 Pedagógico** | `SFX-PED-012` | `sfx_ped_fog_clear_whoosh.ogg` | `OGG Estéreo` | Sopro de brisa cálida + harmônico solar (`1,4 s`) — dissipação da névoa cinzenta no Mapa das Ilhas. |
| **D.3 Minijogos** | `SFX-MG-001..012` | `sfx_mg_{balloon_pop,sand_brush,shell_clink,frog_hop,zabumba_hit,fruit_pluck,bridge_plank_snap,train_whistle_friendly,brass_funnel_blend,water_splash_fish,book_page_turn,accordion_chord}.wav` | `WAV Mono` | 12 efeitos de *foley* cartum orgânico dedicados às interações físicas dos 15 minijogos de alfabetização. |
| **D.4 Plataforma** | `SFX-PLT-001..010` | `sfx_plt_{wing_flap_soft,jump_impulse,glide_breeze_loop,land_sand,land_wood,land_stone,collect_caju,collect_note_coin,checkpoint_bell,villain_spring_boing}.wav` | `WAV Mono` | Conjunto preparado para os Lotes de Plataforma (incluindo enguiço cômico de mola `Kit_universal_2.jpg`). |
| **D.5 Ambiências** | `AMB-ISL-01..06` | `amb_ilha01_ondas_gaivotas.ogg` .. `amb_ilha06_engrenagens_vento.ogg` | `OGG Estéreo` | 6 *loops* contínuos (`30–45 s`, *zero-crossing seamless loop*, `-28 LUFS`): (1) Ondas calmas e brisa; (2) Floresta tropical suave e riacho; (3) Noite junina com fogueira crepitando suave; (4) Águas amazônicas; (5) Grilos suaves e vento nos ipês; (6) Engrenagens distantes cômicas. |
| **D.6 Trilhas** | `MUS-ISL-01..06-S1..S3` | `mus_ilha01_bossa_stem1_base.ogg`, `_stem2_harm.ogg`, `_stem3_full.ogg` (× 6 ilhas + `mus_tema_mapa_mundi.ogg`) | `OGG Estéreo` | Trilhas instrumentais brasileiras acústicas (`60–90 s` *seamless loop*, `-23 LUFS`): Ilha 1 Bossa/Violão; Ilha 2 Marimba/Flauta Amazônica; Ilha 3 Baião/Xote de Sanfona e Zabumba; Ilha 4 Choro/Violão 7 Cordas Aquático; Ilha 5 Ciranda/Viola Caipira; Ilha 6 Marchinha Cômica Misteriosa. |

---

## 4. Manual Técnico Plug-and-Play de Gravação, Edição e Salvamento

### 4.1 Padrão de Formato: Master de Arquivamento vs. Runtime do Jogo

| Parâmetro Técnico | **Master de Estúdio (Arquivo Bruto Local)** | **Runtime — Fonemas & SFX Curtos (`< 1,5 s`)** | **Runtime — Falas, Palavras & Frases** | **Runtime — Músicas & Ambiências em Loop** |
| :--- | :--- | :--- | :--- | :--- |
| **Formato / Codec** | `WAV PCM Linear` sem compressão | `WAV PCM 16-bit Little-Endian` | `OGG Vorbis` (`-q:a 5`, `~96–112 kbps`) | `OGG Vorbis` (`-q:a 6`, `~160–192 kbps`) |
| **Taxa de Amostragem** | `48.000 Hz` | `44.100 Hz` | `44.100 Hz` | `44.100 Hz` |
| **Profundidade / Canais** | `24-bit`, **Mono** (Voz/SFX) / **Estéreo** (Música) | `16-bit`, **Mono (`1 ch`)** | **Mono (`1 ch`)** | **Estéreo (`2 ch`)** |
| **Loudness Integrado (EBU R128)** | Pico bruto entre `-12 dBFS` e `-6 dBFS` (sem clipping) | **`-16,0 LUFS`** (Fonemas) / **`-18,0 LUFS`** (SFX) | **`-16,0 LUFS ± 0,5 LU`** | **`-23,0 LUFS`** (Música) / **`-28,0 LUFS`** (Ambiência) |
| **Teto True Peak (`dBTP`)** | `<= -3,0 dBTP` | **`<= -1,0 dBTP`** | **`<= -1,0 dBTP`** | **`<= -2,0 dBTP`** |
| **Corte de Silêncio Inicial (*Lead-in*)** | Manter `200 ms` de *room tone* para limpeza de ruído | **`5 ms a 12 ms` máx.** (ataque imediato ao clique!) | **`20 ms a 30 ms`** (com *fade-in* cosseno `5 ms`) | **`0 amostras`** (*sample-accurate loop*!) |
| **Corte de Silêncio Final (*Tail*)** | Manter cauda natural | **`30 ms a 60 ms`** (`fade-out` `10 ms`) | **`60 ms a 100 ms`** (`fade-out` `15 ms` até `-60 dBFS`) | **`0 amostras`** (cruzamento exato no *zero-crossing*) |

### 4.2 Higiene Acústica Obrigatória na Captação
1. **Filtro Passa-Alta (*High-Pass Filter*):** Aplicar corte suave em `80 Hz` (`12 dB/oitava`) em todas as vozes para eliminar *rumble* de mesa/ar-condicionado e plosivas graves de `/p/` e `/b/`.
2. **Ruído de Fundo (*Noise Floor*):** Deve ser inferior a `-60 dBFS` antes da normalização (usar ambiente silencioso + *pop filter* a `12–15 cm` do microfone).
3. **Zero Reverb Artificial nas Vozes Fonéticas:** Os bancos `nomes_letras/`, `fonemas_isolados/`, `silabas_*` e `palavras_lexico/` devem ser **100% secos (*dry*)** — reverberação borra transientes consonantais (`/p/` vs. `/t/` vs. `/k/`) essenciais para crianças com dislexia!

---

## 5. Checklist de Engenharia de Áudio (Contratos do Runtime)

- [ ] **CHK-AUD-01 — Sincronia de Legendas:** Todo clipe de fala carrega `transcriptPtBr` obrigatório e `subtitleSpans[]` opcional (`startMs`, `endMs`, `word`) no `audio_manifest.json` para destaque sincronizado na pílula WCAG AAA.
- [ ] **CHK-AUD-02 — Lip-Sync Determinístico a `60 Hz`:** Script de masterização gera `lipSyncEnvelope60Hz` (string Base64 de bytes `0..255`, 60 amostras por segundo de áudio), dirigindo a abertura do bico da Lalá/Tico e os visemas de Lucas/Bia/Chefes sem FFT em runtime.
- [ ] **CHK-AUD-03 — Matriz de Prioridade e Anti-Spam de Cliques:**
  - `Debounce` global de `180 ms` para o mesmo `AudioClipId`;
  - Hierarquia de interrupção no barramento `Voice`: `Priority 3 (Modal/Navegação Crítica)` > `Priority 2 (Enunciado/Fonema Clicado pela Criança)` > `Priority 1 (Feedback de Tentativa)` > `Priority 0 (Incentivo de Pausa/Ambiente)`;
  - Ao interromper uma fala ativa, aplicar micro-rampa de volume de `15 ms` antes do `Stop` para evitar estalo acústico.
- [ ] **CHK-AUD-04 — Mixagem em 3 Barramentos + Auto-Ducking:** Controles independentes persistidos no perfil/configurações (`Volume Voz`, `Volume Efeitos`, `Volume Música`) + atenuador automático de `-9 dB` na música enquanto `Voice` estiver ativo.
- [ ] **CHK-AUD-05 — Fallback Seguro para Arquivos Ausentes em Desenvolvimento:** Se `File.Exists == false` para um `id` durante o desenvolvimento incremental, o jogo **nunca falha**: mantém legenda ativa por `durationMs` estimado, anima envelope senoidal suave de fala, exibe indicador discreto `[AUDIO PENDENTE: VOX-...]` apenas em build de diagnóstico (`F3`) e contabiliza no relatório de cobertura.

---

## 6. Guia Recomendado de Ferramentas de Produção de Áudio

1. **Vozes Expressivas de Personagens, Palavras, Frases e Histórias (PT-BR):**
   - **Plataforma Recomendada:** **ElevenLabs** (*Eleven Multilingual v2* para estabilidade máxima de dicção longa + *Voice Design* para fixar 1 voz exclusiva por personagem: Lalá, Lucas, Bia, Tico, Dona Capivara, Saci).
   - **Dica de Ouro (*Speech-to-Speech*):** Para falas com entonação muito específica (como charadas do Saci ou comemorações da Lalá), grave uma guia rápida no seu próprio microfone com o ritmo/emoção exatos e use o modo **Speech-to-Speech** da ElevenLabs no timbre do personagem — o resultado tem atuação humana real e zero sotaque estrangeiro!
   - **Configuração sugerida para o Léxico/Instruções:** `Stability: 65%–75%`, `Similarity: 80%`, `Style Exaggeration: 15%–25%` (evita distorções em palavras curtas).
2. **Gravação Limpa dos 31 Fonemas Isolados Puros (`/f/`, `/v/`, `/s/`, `/z/`, `/p/`, `/b/`...):**
   - **Ferramenta Recomendada:** **Audacity** (gratuito, `winget install Audacity.Audacity`) ou **REAPER** com microfone humano real.
   - **Por que não usar IA nos 31 fonemas isolados?** Modelos TTS/IA foram treinados em palavras inteiras e sempre injetam uma vogal fantasma (*"pê"*, *"fã"*) em consoantes isoladas. Uma única sessão humana de **15 minutos** no Audacity gravando os 31 sons puros da Tabela B.2 resolve 100% da precisão fonoaudiológica do jogo!
3. **Efeitos Sonoros (SFX), Foley de Madeira e Ambiências Brasileiras:**
   - **Bibliotecas Comerciais Limpas (Royalty-Free):** **Sonniss GDC Game Audio Bundles** (gratuitos para uso comercial), **Freesound.org (filtro estrito `CC0 Public Domain`)**, **Artlist** ou **Epidemic Sound**.
   - **Edição e Layering:** **REAPER** ou **Audacity** para combinar camadas orgânicas (ex.: clique real de bloco de madeira + nota suave de marimba = assinatura sonora tátil de *Pindorama Sonora*).
4. **Masterização Automatizada Plug-and-Play (Operada pelo Agente via `FFmpeg`):**
   - Basta você salvar os arquivos brutos (WAV ou MP3 exportados da ElevenLabs/Audacity) numa pasta `_inbox_raw/` com o ID no nome (ex.: `VOX-UI-001.mp3`, `VOX-FON-010.wav`); o script automatizado do projeto converterá tudo em lote com `FFmpeg` (`loudnorm=I=-16:TP=-1.0:LRA=7`, `silenceremove`, `44100 Hz`, geração automática de `lipSyncEnvelope60Hz` e atualização de `audio_manifest.json`).
