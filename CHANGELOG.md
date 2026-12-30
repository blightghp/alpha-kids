# Changelog

All notable changes to **Alpha Kids** follow [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and Semantic Versioning.

## [Unreleased]

### Added — Quarta fase por ilha e sub-chefe da Ilha 6 no plano da Fase B (ADR-0032)

- **Fases:** `ToonCastCatalog` passa de 18 para **24 fases**. Cada ilha ganha a fase D, do chefão, com `96 × 24` blocos: um percurso curto e uma arena de 40 blocos (uma tela de 1280 px com a câmera parada). `ToonPhaseSpec` ganha `WidthTiles`, `IsBossPhase` e `BossArenaStartTile`.
- **Elenco:** o Robô-Cofre da prancha `PR-F6B` entra como sub-chefe da Ilha 6 (`robo_cofre`, 22º personagem). A 6-C passa a se chamar "A Subida da Torre", porque o confronto final foi para a 6-D; a prancha mantém o título original.
- **Decisões:** ADR-0032 (quatro fases por ilha e régua de dificuldade, aceito) e ADR-0033 (núcleo de animação próprio, **proposto**).
- **Pendente:** as pranchas das seis fases D e o guia de animação do Robô-Cofre (`PR-RIG-SUB6`). O teste do elenco registra essa lacuna pelo nome e falha quando ela for preenchida, para a lista não envelhecer.
- Nada muda no jogo em execução: nenhuma tela usa essas fases ainda.

### Changed — `--bench-json` mede quadros reais (esquema 2)

- **Medição:** o benchmark abre uma janela (oculta; `--bench-visible` mostra) e roda as cenas principais (título, mapa, mapa da ilha, lição, álbum e resultado) sem VSync nem limite de quadros, esperando a GPU a cada quadro, um processo por perfil. Informa média, p50, p95, p99, pior quadro e 1% mais lento, CPU de atualização e desenho, alocação por quadro e memória do processo. `--scene`, `--minigame`, `--quality`, `--bench-frames` e `--bench-warmup` restringem a medição.
- **Sem GPU:** `--bench-headless` audita só os orçamentos de VRAM e de comandos. Não informa tempo de quadro nem julga o teto de RAM, porque o jogo não roda: `ramWithinBudget` e o que dependeria da placa (`bptcSupported`, perfil recomendado) vêm `null`.
- **VRAM e comandos:** o FBO de mundo previsto pelo perfil, que o jogo não cria, deixou de somar na VRAM medida e aparece à parte (`plannedWorldFboVramMb`). A contagem de comandos do `ToonStage` passou a zerar a cada quadro (antes, as cenas seguintes repetiam a do título).
- **Números honestos:** os FPS e tempos de quadro do esquema 1 eram constantes no código. No esquema 2, o que não foi medido vem `null`; no modo medido, o teto de RAM é comparado com o pico do conjunto de trabalho do processo (antes, com o heap gerenciado de um palco sintético).
- **Código de saída:** 1 quando um orçamento (em qualquer perfil medido) ou a meta de quadro do perfil recomendado no boot (ou de um abaixo) estoura; 2 quando não foi possível medir (cena ou minijogo que não existe, janela fechada antes do fim).

### Fixed — Teclado, Conforto Visual, memória e ferramentas no fechamento (0.4.0-alpha.6)

- **Teclado:** quando o foco está em um controle, o campo de texto deixa de capturar `Enter`, `Espaço` e setas, e ele próprio entra na ordem de foco; o controle desabilitado guarda o lugar, então a virada de página do álbum e a troca de página dos perfis não jogam mais o foco para "Voltar"; no formulário de boas-vindas o `Tab` sai do último campo para os botões e avatares; os botões redondos de voltar passam a ter os 4 estados e o anel de foco (`IllustratedUiKit.RoundButton`); cartões de perfil, de papel e de avatar, o botão de áudio e as figurinhas do álbum entram no `KeyboardFocusNav`; `Esc` volta das telas de perfis e de criação de perfil.
- **Frequência e Modo de Conforto Visual:** batidas e balanços que passavam de `2,80 Hz` foram reduzidos (personagens vetoriais, comemoração da Lalá e do anfitrião da tela inicial, um pictograma de palavra). No Conforto, os enfeites dos minijogos, dos mapas, da tela inicial, da abertura do chefe e dos alto-falantes ficam parados; os rigs deixam de respirar e balançar; a Lalá (texturizada ou desenhada por código) para corpo, cauda, asas e crista; o baú do resultado abre sem girar nem flutuar. Piscada, fala, expressões, apontamento e transições continuam, assim como o que faz parte do exercício: o guia do traçado na Areia Mágica e o nado dos peixes na Pescaria.
- **Memória e recarga:** `PaintedBackdrop` recarrega a variante ao trocar o perfil gráfico; a triagem de nível (`PlacementScene`) e a bancada de minijogos liberam `lexicon_icons` ao sair; os minijogos decidem palavra por palavra se usam a aquarela ou o desenho de reserva com aro.
- **Ferramentas:** `build_ilha6_splash.py` fica confinado ao repositório, recusa links e junções, limita bytes e pixels, grava de forma atômica, trata PNG truncado ou malformado como erro controlado e tem tempo-limite no empacotador; `album_art_fixes.py` ignora recorte vazio.
- **Testes:** 10 casos novos cobrem o teclado nas telas de boas-vindas, perfis e criação, o lugar dos controles desabilitados, a recarga do fundo pintado e, no Conforto, o corpo da Lalá, a asa em voo e o relógio dos minijogos.

### Fixed — Montagem e animação dos personagens, cenários e álbum (0.4.0-alpha.6)

- **Anfitriões das Ilhas 2–5 (Caju, Dona Capivara, Pipoca, Saci e Boi-Bumbá):** cada rig passa a usar o desenho inteiro do personagem, com remendos só no rosto para piscada e fala, no lugar das peças recortadas e remontadas que deixavam emendas e deformações; ganham sombra de chão e movimento de desenho animado (respiração, salto, balanço e cumprimento) pela nova camada de apresentação `CartoonPerformer`.
- **Erros do desenho de origem:** o Saci volta a ter uma perna só (no anfitrião e, no acerto da Adivinha, pelo redemoinho no lugar da pose de duas pernas) e o Boi-Bumbá parado deixa de ter úbere; os retoques ficam no gerador `build_island_hosts_rigs.py`, sem editar a prancha original.
- **Lalá:** o mascote vetorial antigo dá lugar à Lalá texturizada nas telas de carregamento, triagem, plano, perfis, criação de perfil, boas-vindas e mapas das ilhas (`StageGuide`); os pés ficam apoiados na tábua da placa; as placas trazem texto entalhado ("LALÁ", "PRAIA", "TORRE" e inscrições pedagógicas); a cauda dos balões de fala laterais foi corrigida.
- **Cenários:** as telas de casca passam a usar o fundo pintado (`PaintedBackdrop`), que também elimina o mapa duplicado "fantasma" no mapa interno das ilhas; o fundo ilustrado da Ilha 6 (`splash_ilha6`) entra em uso.
- **Álbum de Figurinhas:** o livro respeita a proporção da arte e deixa os objetos da mesa visíveis; a capa gira na lombada; a virada de página curva acontece sobre o próprio livro, levando as figurinhas junto; ao ampliar, a figurinha voa do lugar, dá um lampejo único e depois só brilha devagar conforme é inclinada (sem brilho constante na página); os recortes perderam o halo claro. No resultado, a figurinha premiada dispensa a moldura dupla. Tudo fica instantâneo no Modo de Conforto Visual.

### Added — Cobertura 52/52 dos Pictogramas do Léxico, Acessibilidade Tátil/Teclado/Daltonismo, Aposentadoria do `--classic` e Soak Test (0.4.0-alpha.6)

- **Repaginação completa em aquarela dos pictogramas de palavras (`lexicon_icons` — `123` palavras, `52/52` `ArtKeys.Words`):** incorporados todos os **119 PNGs recortados em aquarela** de `docs/toons/imagens minijogos` (substituindo `48/52` chaves de `ArtKeys.Words` + adicionando `29` palavras já existentes em `Lexicon.Words` e `42` vocábulos/interjeições extras, mantendo `bola`, `estrela`, `lua` e `navio` em seus recortes pintados do Lote 6), empacotados com os `6` medalhões de categoria (`129` ilustrações em página única `4096×2048` indexada de `1,58 MB`). Minijogos que ainda exibiam cartas pré-pintadas legadas (`LivroMagico`, `MemoriaFloresta`, `AdivinhaSaci`, `EscadaMagica`, `PonteSilabas`) passam a renderizar o catálogo unificado sobre suas molduras em branco, e `LexiconIconAtlas.ResolveWordKey` habilita automaticamente as novas aquarelas nas `29` palavras extras do léxico com `0 B/quadro` GC e fallback vetorial 100 % intacto em clones públicos.
- **Ergonomia de toque infantil e 4 estados visuais (`TA-04 / TA-24`):** áreas sensíveis de toque expandidas sem invadir vizinhos nem comprimir a Zona A em controles compactos (`LessonHudKit`: `Dica` com hitbox ergonômica `108×64 px` e botão de ouvir enunciado com raio efetivo `40 px`, mais `ToonUiKit.HitRect` com piso infantil `64 px`); feedback visual unificado em 4 estados (`Idle / Hover / Pressed / Disabled`) em `IllustratedUiKit.Button`/`Toggle` e `ToonUiKit.RoundButton`/`LabelButton`.
- **Navegação completa por teclado (`KeyboardFocusNav`):** foco determinístico com `0 B/quadro` GC via `Tab`, `Shift+Tab`, setas, `Enter`, `Espaço`, `Esc` e `F1` (na lição, repete o áudio de apoio sem consumir a dica nem marcar `HintUsed`), com anel de foco estático (`0 Hz`) de alto contraste (`>= 4,5:1`), cancelamento automático ao mover/clicar com o ponteiro e respeito a campos `TextInput` ativos em todas as 16 cenas.
- **Certificação matemática de daltonismo e segurança fotossensível (`TA-08 / TA-24`):** `AccessibilityContrastAudit` ganha simulação linear-RGB de `Protanopia`, `Deuteranopia` e `Tritanopia` (matrizes de Machado, Oliveira & Fernandes, 2009) e auditoria de frequência de lampejo (`<= 3,0 Hz`, WCAG 2.3.1), validando `SyllableA` (`#1A66CC`) vs. `SyllableB` (`#C62828`) e os estados de UI. As oscilações decorativas contínuas ficam em `<= 2,80 Hz` e paradas no Modo de Conforto Visual; o anel de foco é estático (`0,0 Hz`). A sincronia labial acompanha a fala, move só a boca e fica fora dessa regra.
- **Fechamento `TA-23` (aposentadoria do `--classic`):** `LaunchOptions.ToonPreview` consolidado como caminho único padrão (`true` incondicional), ignorando silenciosamente `--classic` em `LaunchOptions.Parse` para compatibilidade com scripts legados sem manter bifurcações mortas na UI/transições, enquanto o fallback vetorial automático permanece intacto em clones sem arte privada.
- **Bateria de Soak Test multi-cena (`StageAlpha6FullLexiconAccessibilityAndSoakTests`):** pelo menos `320` transições com a arte privada (8 ciclos: 4 perfis × Conforto ligado e desligado) e `240` no caminho público vetorial, percorrendo as 16 cenas, 5 ilhas, 4 spreads do álbum e 15 minijogos sob rotação dinâmica dos 4 perfis (`Baixo..Muito Alto`) e `VisualComfortMode` (`ON/OFF`), comprovando zero contextos residentes órfãos, cumprimento dos tetos de VRAM e `0 B/quadro` GC.
- `validate_art_library.py --require-lote8` atualizado para exigir `52/52` palavras em `lexicon_icons` + `9/9` rigs `color_type == 6`; versão de assemblies e instalador atualizada para **`0.4.0-alpha.6`** (estágio **Alpha**).

### Added — Pictogramas do Léxico, Fechamento Pintado dos Minijogos e Virada Padrão Toon 2D (0.4.0-alpha.5)

- **Miniatura real da figurinha premiada em `ResultScene`:** carrega sob demanda apenas o atlas paginado (`album_stickers_pN`) da figurinha conquistada, exibindo sua ilustração oficial emoldurada e liberando o atlas deterministicamente em `ResultScene.Exit()` (com fallback vetorial em clones sem arte privada); texto de álbum completo atualizado para `48` figurinhas.
- **Atlas `lexicon_icons` (`LexiconIconAtlas`):** `promote_lote8_lexicon_and_polish.py` (com confinamento `CWE-22`, anti-symlink/ReparsePoint `CWE-59`, tetos de bytes/pixels `CWE-400`, bloqueio pós-`v1.0`, gravação atômica e manifesto `art/manifest/lote8_lexicon_polish_provenance.json`) promove **30 pictogramas ilustrados** do léxico fonológico + **6 medalhões de categoria** para os 42 cartões neuroeducativos de `LoadingTransitionScene`, integrados em `IconLibrary` com `0 B/quadro` GC e fallback vetorial peça a peça.
- **Fechamento 100 % pintado nos 3 últimos minijogos com peça central vetorial (`mg_polish`):**
  - `RimasMiniGame` (`mg_04`): bacia de lagoa pintada em aquarela/cáusticas (`mg_04_pond_basin`) + tronco musgoso (`mg_04_scenery_log`) e mourões com corda (`mg_04_scenery_rope_posts`);
  - `PomarMiniGame` (`mg_02`): copa frondosa pintada (`mg_02_tree_canopy`) + tronco tropical esculpido (`mg_02_tree_trunk`);
  - `PonteSilabasMiniGame` (`mg_11`): sapinho pintado parado/saltando (`mg_11_frog_idle`, `mg_11_frog_jump`) + tirantes verticais de corda trançada XPBD (`mg_11_rope_hanger`).
- **Ancoragem segura de legendas sem sobreposição (`SubtitleSafeBand`):** `SubtitleOverlayRenderer` respeita faixas livres declaradas por cena em todas as 16 telas (eliminando colisões de legenda sobre cabeçalhos e textos em `LegalTermsScene`, `IntakeTriageScene`, `StickerAlbumScene`, `IslandMapScene`, `ProfileSelectScene`, `CreateProfileScene`, `WelcomeOnboardingScene`, `LoadingTransitionScene` e `WorldMapScene`), com `0 B/quadro` GC e testes automatizados de interseção zero.
- **Pacotes `TA-05 / TA-08 / TA-23` — Virada Padrão Toon 2D:** `LaunchOptions.ToonPreview` passa a ser **`true` por padrão** (com `--classic` como opt-out temporário por uma versão); `IrisTransition.DrawOverlayComfortAware` aplica a íris cartum nas transições e troca automaticamente para corte suave creme sem movimento circular no Modo de Conforto Visual; acabamento opcional de papel pergaminho e vinheta (`vfx_toon_paper_grain` / `vfx_toon_vignette`) restrito ao palco atrás da Zona A e desligado no perfil `Baixo` e no Modo de Conforto Visual.
- **Otimização de folga do instalador (`<= 88 MB`):** quantização perceptual `--palette` aplicada seletivamente aos 3 grandes atlas não-rig (`world_map`, `splash_ilha1` e `ui_universal`), `PngEncoder` em `CompressionLevel.SmallestSize` nos 9 rigs truecolor (sem `--palette`) e exclusão apenas na pasta `publish` do mapa reservado `island_map_isl06*` (mantido e validado localmente).
- `validate_art_library.py` expandido com `--require-lote8` (validando `lexicon_icons`, `mg_polish`, truecolor nos 9 rigs, `.gitignore` e bloqueio pós-`v1.0`); documentação normativa `docs/toon2d/` atualizada; versão de assemblies e instalador atualizada para **`0.4.0-alpha.5`** (estágio **Alpha**).

### Added — Álbum de Figurinhas 100 % Ilustrado e 48 Figurinhas (0.4.0-alpha.4)

- `StickerCatalog` expandido de 24 para **48 figurinhas** (`24` clássicas preservando 100 % das chaves legadas em perfis salvos em `%USERPROFILE%\.alphakids` + `24` regionais das Ilhas 1–6), distribuídas em 4 páginas duplas navegáveis (`12` figurinhas por página dupla).
- `StickerAlbumScene` e `StickerAlbumArt` repaginados com arte ilustrada (`album_ui`, `album_vfx` e lotes paginados sob demanda `album_stickers_p1`..`p4`): mesa de madeira rústica, capa fechada em couro na abertura/toggle, livro aberto em papel creme com lombada vertical, flipbook de virada de página em 6 quadros, fita *washi-tape*, slot bloqueado `?`, selo `NOVA!`, barra de progresso de madeira/âmbar, placas de título/categoria, balão de dica em pergaminho, medalhões expressivos de Lalá, Lucas, Bia e Tico e flipbooks de confete (12q), poeira dourada (6q) e máscara holográfica furta-cor (pausados no Modo de Conforto Visual).
- Residência enxuta de VRAM no Álbum: apenas a página dupla visível (`album_stickers_pN`) fica residente por vez, e todos os contextos do álbum são liberados em `Exit()`.
- `promote_lote7_album_and_profiles.py` promove com leitura confinada (`CWE-22`), bloqueio de symlinks/ReparsePoints (`CWE-59`), tetos de bytes/pixels (`CWE-400`), guarda estrita contra ativos reservados pós-`v1.0`, gravação atômica e manifesto `art/manifest/lote7_album_profiles_provenance.json` com SHA-256.

### Added — 8 Avatares Infantis, Casca Final Pré-v1.0 e Modo de Conforto Visual (0.4.0-alpha.4)

- Atlas `avatars_ui` com os **8 medalhões de avatares infantis ilustrados** (`PR-UI-04`: Caio, Bia, Lucas, Tainá, Pedro, Mariana, Yumi e Léo) e selos de coleção integrados via `AvatarAtlasKit` em `ProfileSelectScene`, `CreateProfileScene`, `WelcomeOnboardingScene`, HUD do `WorldMapScene` e `StickerAlbumScene`, mantendo mapeamento retrocompatível com IDs antigos (`avatar_arara`..`avatar_jabuti`) e fallback vetorial em clones sem arte privada.
- Casca ilustrada `ui_universal` (`IllustratedUiKit` em 9-slice, pergaminhos, botões táteis e Zona A creme `#FBF5E6`) aplicada às telas finais restantes: `ProfileSelectScene`, `CreateProfileScene`, `WelcomeOnboardingScene`, `LegalTermsScene` (preservando integralmente textos LGPD Art. 14 / ECA e `ParentalGateOverlay`), `IntakeTriageScene`, `LoadingTransitionScene` (42 cartões neuroeducativos) e `PlacementScene` (com bloco creme `typo_zona_a`).
- Controle visível e acessível para alternar o **Modo de Conforto Visual** (`VisualComfortMode`) diretamente na aba de leitura de `SettingsScene`, persistido sem PII.

### Added — Anfitriões Animados das Ilhas 2 a 5 (0.4.0-alpha.4)

- `build_island_hosts_rigs.py` constrói e empacota em mestra única `2x` truecolor (sem `--palette`) os 5 rigs leves (`driver: "poses"`, `45–61` vértices, `<= 364 KB` cada) de **Caju Sapo** (Ilha 2), **Dona Capivara** (Ilha 3), **Pipoca Boto** (Ilha 4), **Saci** (sem cachimbo, adequado a 5–10 anos) e **Boi-Bumbá** (Ilha 5), com respiração, piscada, reação ao toque e sincronia labial.
- `IslandHostActor` substitui os recortes estáticos nos mapas internos (`IslandMapScene`) e nos splashes das Ilhas 2–5 (`SplashParallaxStage`), mantendo estritamente apenas o anfitrião da ilha ativa residente em memória e liberando ao sair/trocar.

### Changed & Fixed — Polimento de Acessibilidade, Minijogos e Testes (0.4.0-alpha.4)

- **Unificação da anfitriã nos minijogos (Decisão 7):** nos 11 minijogos com recorte estático de Lalá roxa (`mg_01`, `mg_02`, `mg_05`, `mg_06`, `mg_07`, `mg_08`, `mg_09`, `mg_11`, `mg_12`, `mg_14`, `mg_15`), a duplicata estática é suprimida quando o guia texturizado já está presente no poleiro (`MiniGameBase.SuppressStaticLalaHost`), preservando cenário e adereços (píer, boi, selos VFX).
- **Contraste WCAG AA em corpo normal na Zona A:** `Theme.SyllableA` e `ToonPaletteTokens.ReadSyllableA` ajustados de `#1E6FD9` (`4,46:1`) para **`#1A66CC`** (`5,06:1` sobre `#FBF5E6` e `5,41:1` sobre `#FFFDF7`), mantendo separação cromática segura para daltônicos contra `SyllableB` (`#C62828`).
- Migrados os 6 últimos testes legados com retorno cedo silencioso para `[PrivateArtFact]`/`[PrivateArtTheory]`/`[PrivateRepoFact]`, garantindo `SKIP` explícito em clones públicos sem acervo privado.
- `validate_art_library.py` expandido com `--require-lote7` (48 figurinhas, 8 avatares, 9-slices do álbum e 5 rigs truecolor das Ilhas 2–5).
- Assemblies, telas e instalador passam a informar **`0.4.0-alpha.4`** (estágio **Alpha**).

### Added — Rigs definitivos (0.4.0-alpha.3)

- Lucas: tronco com a gola fechada e o pescoço inteiro (some a fresta sob o queixo) e oito níveis de boca na fala.
- Bia: braços e mãos da prancha nova, óculos lilás e dois puffs como visual padrão (`sem_oculos` em `looks` mantém o anterior) e sete bocas, cinco delas na fala.
- Lalá: sete bicos da prancha conduzidos pela fala sobre a cabeça sem bico, íris âmbar em todas as cabeças, e a asa aberta não encosta mais no baú da tela de prêmio.
- Tico: o espirro aperta o olho em `><` e eriça as penas, o susto arregala o olho, e a dobradiça do bico fechado ficou limpa.
- O rig aceita visuais alternativos (`looks`) e trocas de peças por clipe (`overrides`); `--scene toon_rigs_sem_oculos` e `toon_rigs_espirro` conferem os dois.

### Added — Cenários ilustrados (0.4.0-alpha.3)

- Tela Inicial com parallax pintado nas Ilhas 2 a 5 (Dona Capivara e Saci entram nas cenas deles) e logotipo ALPHA KIDS de madeira e corda; salão da biblioteca no Livro Mágico.
- Mapas internos ilustrados das Ilhas 1 a 5, com nós de fase, estrelas, trilha, anfitrião e a insígnia da ilha no cabeçalho (medalhão com cadeado até o chefe cair; depois, a letra de recompensa A, E, I, O ou U); o mapa da Ilha 6 fica empacotado para uso futuro. Uma ilha residente por vez, liberada ao sair da tela. Sem a arte local, fica o desenho vetorial.
- `promote_lote5_and_lote6_environments.py` recorta e promove as camadas com leitura confinada, teto de bytes e recusa de link ou junção.

### Added — Minijogos ilustrados (0.4.0-alpha.3)

- Os 15 minijogos usam cenário, peças de toque, personagens e efeitos pintados, com o desenho vetorial como reserva peça a peça; áreas de toque, lógica e sorteio não mudaram.
- A lição usa o bloco creme da Zona A (mantendo Lexend e contraste AAA) e efeitos `vfx_universal` (estrelas, brilhos, bolhas, confete, folhas, vaga-lumes e ondulações).
- No modo de conforto visual o movimento decorativo novo para, e nenhum minijogo aloca memória por quadro com a tela parada.
- `extract_and_promote_lote6_minigames_vfx.py` recorta as pranchas, gera os exports 2x e os jobs do empacotador (`mg_01`–`mg_15`, `vfx_universal`, `typo_zona_a`, com o 9-slice, e `typo_medals`) e registra SHA-256 das fontes; o `AtlasPacker` monta os atlas.

### Changed — Atlas e instalador (0.4.0-alpha.3)

- Nos atlas ilustrados só a mestra 2x vai para o instalador; 0,5x, 1x e 1,5x são montadas na carga, com a mesma memória de vídeo residente (`splash_fx` e `toon_lab`, que são públicos, continuam com todas as escalas).
- `AtlasPacker pack` ganha `--single-master-scale` e `--palette` (PNG indexado, só em cenários grandes); o codec PNG passa a morar no Domain.
- `build-installer.ps1` apaga `publish/win-x64/Assets` antes de publicar, para páginas antigas não irem para o Setup.
- `validate_art_library.py` lê `*.9slice.json` e `*.rig.json` com limite de tamanho e ganha `--require-lote5` e `--require-lote6`.
- Assemblies, telas e instalador passam a informar `0.4.0-alpha.3`.

### Fixed — Minijogos e mapas (0.4.0-alpha.3)

- O balão de fala cresce para cima quando a mensagem quebra em duas ou mais linhas, em vez de o texto vazar da borda.

### Added — Bia e Tico texturizados (0.4.0-alpha.2)

- `build_bia_rig.py` e `build_tico_rig.py` montam os rigs a partir dos kits de retoque: Bia com braço que aponta, Caderno-Semente e sincronia labial; Tico com bico inferior guiado pela fala, lenço em mola e asa que aponta.
- A Bia aparece na lição, no nivelamento, nos chefes e no retrato das Configurações quando a voz dela está escolhida. O Tico vira anfitrião tocável na Ilha 1 e na placa da abertura vetorial. Sem os arquivos locais, ficam os desenhos vetoriais.
- `--scene toon_rigs` mostra os quatro personagens; `validate_art_library.py` ganha `--require-lote3b` e `--require-lote4`.

### Added — Telas ilustradas (0.4.0-alpha.2)

- Atlas local `ui_universal` (86 regiões, 47 em 9-slice), gerado por `promote_lote4_ui_to_art_library.py` e lido por `IllustratedUiKit` com limite de tamanho.
- Configurações, Painel do Educador (três abas) e prêmio ganham a casca ilustrada; o prêmio troca o baú 3D por um 2D em quatro passos. Sem o atlas, as telas voltam ao desenho anterior.

### Changed — Retoques derivados do Lucas (0.4.0-alpha.2)

- Antebraços sem a tampa arredondada no cotovelo, pálpebra, bocas O e U, cava do colete e mochila. A gola sob o queixo continua pedindo pintura manual.

### Changed — Empacotamento do instalador (0.4.0-alpha.2)

- O executável é publicado sem autocompressão e quem comprime é o instalador (LZMA2): o Setup cai de 103 para 94 MB, dentro do orçamento de 95 MB, e o `AlphaKids.exe` instalado passa de 43 para 97 MB.

### Added — Kit bruto do Lote 5 (0.4.0-alpha.2)

- `extract_lote5_wallpapers_and_island_maps.py` recorta, para retoque, as paisagens das Ilhas 2 a 6, as miniaturas de camadas e os mapas internos das seis ilhas.

### Fixed — Desenho depois de um rig texturizado (0.4.0-alpha.2)

- Linhas e triângulos desenhados depois de um rig amostravam o atlas dele e sumiam.

### Fixed — Memória alocada por quadro e carga repetida do mapa (0.4.0-alpha.2)

- Configurações, Resultado, Perfis, Álbum, Painel do Educador, diagnóstico inicial, barra da lição, legendas e cenário de praia montam os textos só quando os dados mudam.
- Mapa do mundo sem o atlas local: uma única tentativa de carga por entrada na tela, com teste.
- Mapas internos das ilhas: nenhum byte alocado por quadro com a tela parada.

### Fixed — Toque no Tico, legenda e guia no prêmio (0.4.0-alpha.2)

- Ilha 1: o Tico texturizado volta a responder em todo o círculo de 48 px, além do próprio corpo.
- Prêmio ilustrado: a legenda do canto superior direito usa até 3 linhas e a Lalá comemora inteira dentro da tela.
- `extract_lote5_wallpapers_and_island_maps.py` limita o que lê do kit e recusa gravar através de link ou junção.

### Changed — Versão 0.4.0-alpha.2 (estágio Alpha)
- Assemblies, telas e instalador passam a informar `0.4.0-alpha.2`.
- `docs/APPSEC_AUDIT_REPORT.md` descreve os dois endereços fixos da checagem de atualização.

### Changed — Versão 0.4.0-alpha.1 (estágio Alpha, numeração reiniciada)
- Assemblies, telas e instalador passam a informar `0.4.0-alpha.1`; o rodapé da Tela Inicial e o painel mostram `v0.4.0-alpha.1 (Alpha)`. A versão vem só de `VersionPrefix`/`VersionSuffix` em `Directory.Build.props`.
- As releases e tags `v1.0.0`–`v3.0.0` são a linha antiga. A checagem de atualização ignora releases `1.0.0` ou superiores publicadas antes de 23/12/2026, e o instalador trata uma instalação sem o valor `VersionScheme` como anterior (atualização, não rebaixamento).
- Instalador `AlphaKids-Setup-v0.4.0-alpha.1-win-x64.exe`, com comparação SemVer 2.0 (`alpha.2 < alpha.10 < beta.1 < rc.1 < 0.4.0`).
- Uma versão instalada mais nova que o instalador só é substituída com a caixa marcada na tela (em modo silencioso, `/ALLOWDOWNGRADE=1`); sem isso o Setup encerra sem alterar nada. `build-installer.ps1 -Version` passa a valer também para o executável.
- Instalações alpha/beta/rc consultam a lista das releases mais novas (`/releases?per_page=5`, até 256 KB), porque o GitHub nunca devolve pré-lançamentos em `releases/latest`; instalações estáveis continuam em `releases/latest`.

### Added — Guias de ensino texturizados: Lalá e Lucas na lição (Lote 3)
- Rig texturizado guiado por dados (`TexturedCharacterRig`, `CharacterRigCatalog`, `CharacterRigActor`), no lugar de `LalaTexturedRig`/`LalaRigDocument`, e rig do Lucas montado a partir das poses canônicas (`tools/art_pipeline/build_lucas_rig.py`; atlas `lucas_rig`, só local).
- O poleiro da lição, do nivelamento e dos minijogos mostra o guia da voz escolhida: braço ou asa com IK apontando a dica, vitória, dúvida gentil, incentivo e sincronia labial. Ajustes ganha retratos texturizados das vozes. Sem a arte local, tudo cai no desenho procedural.
- Cena de desenvolvimento `--scene toon_rigs` com as expressões de cada rig, e `validate_art_library.py --require-lote3`.

### Added — Pranchas de chefes e sub-chefes
- Os 13 guias de animação entram no `ToonBoardRegistry` (89 pranchas) e no `ToonCastCatalog`.

### Added — Poses da Bia e do Tico, kits de retoque e recortes da interface
- 22 masters da Bia (10) e do Tico (12) em `assets/art/characters/` (1024 px, um fator por personagem, sangria de borda) e `art/manifest/lote3b_provenance.json`; os originais com C2PA ficam fora do Git (`tools/art_pipeline/promote_lote3b_bia_tico.py`).
- `extract_lote3b_bia.py` e `extract_lote3b_tico.py`: peças de rig, cabeças, mãos, adereços, projetos `.ora`, folhas de contato e guia de retoque, na pasta local `assets/art/_inbox_raw/lote3b_bia_tico_krita_review/`. Os rigs da Bia e do Tico ainda não foram montados.
- `extract_lote4_ui_shell.py`: molduras 9-slice, botões e ícones sem texto, com `.ora`, em `assets/art/_inbox_raw/lote4_ui_krita_review/`.

### Fixed — Memória por quadro
- **Mapa-Múndi:** depois de uma troca de qualidade que mantinha o mesmo atlas (queda para Baixo, volta de Alto para Médio), o mapa reativava o atlas e alocava 136 B em todos os quadros.
- **Minijogo de rimas:** uma lambda criava um objeto de 24 B em todos os quadros.
- **Ícones das palavras:** cada ícone desenhado criava uma lambda nas telas de lição.
- Testes novos: o mapa depois da troca de qualidade, e o `Update` das 35 fases com as 3 vozes.

### Fixed — Capturas de tela determinísticas
- A mesma cena sai sempre com os mesmos pixels: cartas e desenhos seguiam o relógio real e o `GetHashCode` do texto, e o confete era sorteado a cada execução. A data exibida no painel do educador continua sendo a atual.

### Added — Ativos ISO, Lote 3: poses do Lucas e peças de rig para retoque
- 12 masters do Lucas em `assets/art/characters/lucas/` (1024 px, escala única, sangria de borda) e `art/manifest/lote3_provenance.json`; os originais com C2PA ficam fora do Git.
- `tools/art_pipeline/promote_lote3_to_art_library.py`, `extract_lote3_boards.py` e `extract_lote3_faces.py`: recortam das poses 48 peças (corpo, cabeças, expressões, mãos e adereços), projetos `.ora`, folha de contato e guia de retoque, na pasta local `assets/art/_inbox_raw/lote3_krita_review/`.

### Changed — Visual do Lucas (DEC-10)
- As 12 poses passam a ser a referência de cor e figurino do Lucas. Paleta atualizada no `ToonCastCatalog` e na bíblia de arte; exceção registrada nos requisitos (versão 1.1.0) e no inventário ISO.
- O retrato do Lucas no Mapa-Múndi ganha o busto da pose parada (chapéu, camisa salmão, colete e mochila), montado por `promote_lote1_to_art_library.py`; atlas `world_map` reempacotado.

### Added — Ativos ISO, Lote 2: Tela Inicial da Ilha 1 ilustrada e rig texturizado da Lalá
- **Splash da Ilha 1 (Praia) ilustrada:** 5 camadas parallax (céu, promontório e farol, píer e praia, primeiro plano esquerdo e direito), 3 veleiros em balanço, caranguejo animado, feixe do farol, notas flutuantes e botões 9-slice da biblioteca do Lote 1. As demais ilhas, e o caso de atlas ausente, continuam procedurais. Logotipo, modal Sobre, portão parental e rodapé permanecem procedurais.
- **Lalá texturizada no poleiro:** 18 ossos e 148 vértices, piscar, topete, asa com IK apontando para o JOGAR!, comemoração, susto ao toque e sincronia labial na saudação, com versões reduzidas nos níveis Baixo e Médio.
- **Arte e ferramentas:** masters em `assets/art/environments/wallpapers_parallax/`, `assets/art/vfx/` e `assets/art/characters/lala/rig/` (com `lala.rig.json`); atlas `splash_ilha1` e `lala_rig` (0,5×, 1×, 1,5× e 2×); `tools/art_pipeline/promote_lote2_to_art_library.py` e `build_lala_rig.py`; `art/manifest/lote2_provenance.json`; `validate_art_library.py --require-lote2`.
- **Testes:** 48 novos (conformidade dos ativos, cena de splash e rig da Lalá).
- Na EAP (ISO 21502) este trabalho cobre parte dos pacotes `0.5.2` (rigs) e `0.5.3` (wallpapers); o commit de extração anterior usou o rótulo `0.5.1`.

### Changed — Splash
- JOGAR!, Enter e Espaço esperam 0,6 s (comemoração da Lalá) antes de trocar de tela; sem espera no modo conforto ou de baixo movimento.
- `Shapes.DrawStar` e `Shapes.DrawSparkle` usam `stackalloc`; a splash da Praia deixa de alocar memória por quadro.

### Fixed — Saneamento antes do Lote 3
- **Instalador:** `installer/AlphaKids.iss` passa a levar `Assets/Toon` (atlas e `lala.rig.json`) e `Assets/Audio`; antes a versão instalada não exibia a arte ilustrada. O instalador vai de 38,5 MB para 83 MB (limite do CI: 95 MB).
- **Botão creme (Lote 1):** removido o retalho da prancha no canto inferior direito; atlas `world_map` reempacotado.
- **Bico da Lalá procedural:** a mola avançava antes de receber o novo alvo e o bico quase não se movia durante a fala.
- `promote_lote1_to_art_library.py` não grava mais em um caminho fixo fora do repositório e escreve JSON com fim de linha LF.

### Changed — Governança de ativos
- ADR-0029, Emenda 1: gatilho de revisão da pasta de atlas passa de ~50 MB para 200 MB durante a construção dos lotes.
- `THIRD_PARTY_ASSETS.md` ganha a seção de arte própria e proveniência (arte produzida com IA generativa, manifestos `art/manifest/lote*_provenance.json`).

### Known issues — Lote 2
- As cabeças de comemoração e de apontar da Lalá têm íris castanha (as demais, âmbar); as asas abertas da comemoração cortam na borda esquerda.

### Added — Programa de Repaginação Toon 2D (pacotes `TA-00`, `TA-02` e `TA-04`: higiene das pranchas, atlas/flipbook/sockets e Zona A cartum)
- **Higiene das pranchas (`TA-00`, DEC-02 e DEC-05 fechadas):** todas as antigas pranchas WebP com extensão `.jpg`/`.jpeg` foram substituídas por 76 pranchas JPEG canônicas em alta resolução (podadas as 6 duplicatas `prancha_B*` antigas e normalizado `FASE 3-C`), incluindo 6 wallpapers animados de tela inicial `PR-PAISAGEM-1…6`, 11 modelos repaginados `PR-UI-CONFIG` / `PR-UI-MAPA-ILHAS` / `PR-UI-ILHA-1…6` / `PR-UI-PREMIO-BAU` / `PR-UI-EDUCADOR-RESUMO` / `PR-UI-EDUCADOR-IA`, `PR-C6-INIMIGOS` e os esquemas `PR-F6A`/`PR-F6B`; `docs/toons/` removida do rastreamento remoto e adicionada ao `.gitignore` (permanecendo apenas localmente), com `ToonBoardRegistry` e `ToonCastCatalog` reconciliados e teste de repositório exigindo `IsMislabeled == false` em todas as pranchas.
- **Zona A cartum (`TA-04`):** `ToonZoneA` (`WordCard`, `SentenceCard` com moldura de madeira por fora e creme `#FBF5E6` por dentro, `SpeechBalloon` com quebra à esquerda e sílabas alternadas, botão opcional de áudio infantil ≥ 96 px), pílula de legenda sincronizada WCAG AAA no estilo do kit em `SubtitleOverlayRenderer` sob `--toon` e suíte `StageTA04ToonZoneATests`.
- **Domínio:** `ToonAtlasDocument` + validador (schema v1, `<contexto>.atlas.json`), `ToonAtlasPacker` (empacotamento determinístico com margem e extrusão), `ToonAtlasScalePolicy` (variante por tier e orçamento de textura), `ToonFlipbook` e `ToonSocketMath`; ADR-0028 e ADR-0029 **Aceito** (masters de arte 3× em repositório Git LFS separado, DEC-07 fechada).
- **Runtime `AlphaKids.Game.Toon`:** `ToonAtlas`, `ToonAtlasLibrary` (orçamento por tier, descarga sem vazamento, arte ausente cai no sprite de substituição), `ToonSprite`, `FlipbookPlayer` (0 B alocados por `Update`) e `SocketRig`.
- **Ferramentas:** `tools/AlphaKids.AtlasPacker` (verbos `pack` e `validate --deep`; codec PNG e reamostragem próprios, sem dependências) e `tools/AlphaKids.ArtBake` (`spin`: turntable da malha da moeda-estrela por rasterização em CPU; `glint`: brilho procedural). `scripts/build-toon-lab-atlas.ps1` regenera o atlas de exemplo.
- **Atlas de exemplo `toon_lab`** (`src/AlphaKids.Game/Assets/Toon/atlas`): moeda-estrela girando (8 quadros, 12 qps) e brilho preso ao socket `glint` (8 quadros, 24 qps), em 1×, 1,5×, 2× e 3×. Atribuição da obra derivada (malha Kenney, MIT) em `THIRD_PARTY_ASSETS.md`.
- **Laboratório:** aba **4. Atlas** (`--scene toon_lab_atlas`; tecla `4`; `Espaço` pausa, `M` espelha, `R` recarrega).
### Added — Programa de Repaginação Toon 2D (pacote `TA-01`, flag `--toon`)
- **Fundação de domínio `AlphaKids.Domain.Toon` (C# puro, testada):** `ToonCastCatalog` (21 personagens, 6 ilhas, 18 fases e medidas de plataforma), `ToonBoardRegistry` + `ToonImageSignature` (60 pranchas com formato real detectado pelos primeiros bytes), `ToonPaletteTokens` (24 tokens medidos nas pranchas + invariantes da Zona A), `ToonRenderProfiles` (tiers T0 Essencial → T3 Vitrine, downshift gradual 0–4, modo conforto), `CartoonMotion` (achatar/esticar com área preservada, animação em dois, antecipação e exagero, mola amortecida, arco, linha fervendo determinística, íris, mancha de velocidade) e `ToonAssetManifest` + validador (schema v1).
- **Camada de desenho `AlphaKids.Game.Toon`:** `ToonPalette`, `ToonShapes` (contorno de tinta proporcional, triângulos com recuo exato, linha fervendo), `ToonUiKit` (botões redondos madeira/verde/azul-petróleo, botões com rótulo, retratos com aro dourado, bandeja de coletáveis, contadores em pílula, balão de fala, placa de madeira, 12 ícones; alvo de toque ≥ 96 px) e `IrisTransition`.
- **Laboratório `toon_lab`** (`--scene toon_lab | toon_lab_motion | toon_lab_palette | toon_lab_atlas`): kit de UI fiel à prancha PR-G3, demonstrações de movimento, paleta canônica, matriz de tiers e contrastes WCAG medidos; teclas `1`–`4`, `C` (conforto), `I` (íris), `Esc`.
- **Flag `--toon`** (migração estranguladora, ADR-0027): o `SceneManager` usa a transição de íris cartum no lugar do fade escuro.
- **Manifesto de arte** `art/manifest/toon_assets.json` com 79 assets planejados (elenco, UI, VFX, parallax e tilesets), cada um ligado a uma prancha e a um pacote de trabalho.
- **Documentação do programa** em `docs/toon2d/` (carta, bíblia de arte, arquitetura, tiers e benchmark, UX/UI, lições redesenhadas, pipeline de assets, roadmap `TA-00…TA-24` / `TB-01…TB-11`, gates G1–G7), **ADRs 0023–0027**, índice de ADRs, modelo de PR e modelo de issue de pacote de trabalho.
- **Testes:** 68 novos (53 de domínio e 15 de jogo, headless), incluindo a conformidade do registro de pranchas com o disco e a validade do manifesto.

### Changed
- Planejamento `v4.0`: a repaginação visual passa a seguir o Programa Toon 2D; a engine 2D esquelética prevista dá lugar à animação *flipbook* em dois com sockets e deformação em tempo real (ADR-0024). Proposta de versão em aberto (DEC-04): `v4.0.0` = repaginação; fases jogáveis a partir da `v4.1.0`.

### Known issues
- Os ADRs 0016–0022 citados no código não existem no repositório (DEC-06).

### Planned (Programa de Expansão `v4.0 → v4.1` — *As Ilhas de Pindorama Sonora*)
- **Expansão `v4.0.0` (Rework Visual Geral `docs/toons/` + Engine 2D Esquelética/XPBD/Atlas + 6 Fases-Pilares)** → **`v4.1.0` (Campanha Completa — 18 Fases Extras & 11 Vilões)**: liberada formalmente após a conclusão do marco `v3.0.0`.

## [3.0.0] - 2026-12-06 (Etapa P-06 — Maturidade Industrial, Cobertura Headless Total SwiftHand, Refatoração Modular, 50+ Analisadores Reativados, Contratos `v4.0`, CI Completo & User Testing v2)

### Added & Improved
- **Cobertura Headless Completa Baseada em Máquina de Estados (`SwiftHand` — `tests/AlphaKids.Game.Tests`):**
  - Nova suíte **`StageP06SwiftHandScenesAndMinigamesTests`** exercitando headlessly (sem necessidade de janela OpenGL) **todas as 16 cenas do jogo** (incluindo todas as 5 `IslandMapScene` e `SessionScene` normal + `BossGate`), **todos os 16 `ExerciseType` / minijogos reais** em múltiplos níveis de dificuldade (confirmando `0` fallbacks para `PlaceholderMiniGame`), e **todos os fluxos interativos do `ParentalGateOverlay`** (resposta incorreta bloqueia e gera nova conta, resposta correta desbloqueia, Cancelar e `Escape` fecham sem desbloquear e sem vazamento de clique para a cena inferior).
  - Suporte nativo de injeção de entrada determinística headless em `Input.cs` (`SetHeadlessFrameForTest` / `ResetHeadlessForTest`) com colisão de retângulo 100% gerenciada, proteção de `SingleBiomeAtlasManager.EnsureBiomeLoaded` e guarda `!Raylib.IsWindowReady()` em `SculptedMeshBuilder.BuildMesh` (eliminando um risco real de crash nativo `0xC0000005` descoberto pela exploração SwiftHand em `StyleGuidePilotScene`).
- **Refatoração Modular dos Arquivos Monolíticos (`> 600` linhas → todos `< 570` linhas):**
  - `ExerciseGenerator.cs` (`1538` linhas) decomposto em 4 módulos parciais coesos: `ExerciseGenerator.cs` (`306` L), `ExerciseGenerator.PhonologyAndLetters.cs` (`566` L), `ExerciseGenerator.ListeningAndReading.cs` (`290` L) e `ExerciseGenerator.FluencyAndSynthesis.cs` (`397` L).
  - `BrazilianMap3D.cs` (`1337` linhas) decomposto em 3 módulos parciais: `BrazilianMap3D.cs` (`350` L), `BrazilianMap3D.ArchipelagoDraw.cs` (`532` L) e `BrazilianMap3D.MeshBuilders.cs` (`467` L).
  - `IslandMapScene.cs` (`851` linhas) decomposto em 2 módulos parciais: `IslandMapScene.cs` (`476` L) e `IslandMapScene.Rendering.cs` (`392` L).
- **Reativação Controlada de 50+ Analisadores Críticos & Descarte Determinístico (`Directory.Build.props`):**
  - Reativadas regras críticas de confiabilidade, descarte de recursos, detecção de bugs e performance (`CA1001`, `CA1063`, `CA1508`, `CA1806`, `CA1816`, `CA1823`, `CA1826`, `CA1829`, `CA1851`, `CA1854`, `CA1860`, `CA1868`, `CA2000`, `CA2201`, `CA2208`, `CA2211`, entre outras) com `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`.
  - Corrigidos todos os achados reais revelados: `IslandMapScene`, `ResultScene` e `WorldMapScene` agora implementam `IDisposable` com descarte automático em `SceneManager` (`ApplyPop` / `ExitAndClearStackLifo`), e substituídos enumeradores LINQ desnecessários por indexação direta (`CA1826`).
- **Contratos Plug-and-Play & Plataforma de Encaixe para a Expansão `v4.0.0` (Alinhada às ADRs `0019–0022`):**
  - Novos contratos desacoplados em `AlphaKids.Application.Expansion`: **`IStoryUnlockPolicy`**, **`IPlatformerStageCatalog`** e **`IPlatformerLauncher`**, ligados no `ApplicationFactory` / `AppServices` com implementações *no-op* seguras na `v3.0.0`.
  - **`RenderPassGraph` pronto para `Pass 3.5` (`OptionalWorldPostProcessHook` / `RenderPassSlot.Pass3_5_OptionalWorldPostProcess`):** estruturalmente garantido antes do `Pass 4` (Zona A Lexend `1,0×`), inativo por padrão na `v3.0.0`, desativado em `Low`/`Medium` e bloqueado automaticamente quando *Modo Conforto Dislexia* está ativo.
  - **Determinismo do Relógio & Sub-passo Fixo (`FixedTimestepClock`, `GameApp.StepFixedClock`, `SceneManager.FixedUpdate/Draw(alpha)`):** separação explícita `FixedUpdate(1/60 s)` vs. `Draw(alpha)` com $\alpha \in [0, 1)$ estrito, somada a testes em CI provando determinismo bit-a-bit e `0 B` de alocação GC para `XpbdSolver2D`, `InverseKinematics2D` e `FabrikChain2D`.
  - **Persistência Forward-Compatible (`Schema v6 → v7`):** `ChildProfile.FutureSchemaExtensionData` (`[JsonExtensionData]` com limite CWE-400 de 32 chaves em `JsonProfileRepository`) garante leitura e salvamento sem crash nem downgrade de perfis futuros da `v4.0.0`.
- **CI Industrial Completo no GitHub Actions (`.github/workflows/ci.yml`):**
  - Pipeline em 2 estágios (`build-test-verify` → `build-installer`): auditoria automática de CVEs NuGet transitivos, verificação de `0` blocos `unsafe` / `AllowUnsafeBlocks`, build Release com warnings como erros, execução completa dos `321` testes (incluindo SwiftHand + daltonismo `colord` / WCAG AAA), portão de determinismo `--golden-replay --seed 42` em dupla execução e compilação automática do instalador Inno Setup (`≤ 95 MB` + `SHA256SUMS.txt`).
- **Verificação Empírica, Auditoria AppSec & Release Oficial (`v3.0.0`):**
  - **321 / 321 testes automatizados aprovados** (`196 Domain + 15 Application + 69 Infrastructure + 41 Game`, `0` avisos, `0` CVEs NuGet, `0` blocos `unsafe`, `0` arquivos de crash em `%USERPROFILE%\.alphakids\logs`).
  - Telemetria `--perf` em host real Intel UHD (`Médio`, 8 GB iGPU): **`125,0 FPS` (`8,0 ms` P95)**, **`6,2–9,5 MB VRAM`** (`≤ 28 MB`), **`9,7–11,5 MB` Heap**, **`FSR1:960x540(RCAS)`**.
  - `--golden-replay --seed 42`: `deterministic=True` (`sha256=5b2c278a50556f0bc7b73671ca977a6967b9433929f0625bb34edce8585824f2`).
  - Instalador oficial atualizado: **`AlphaKids-Setup-v3.0.0-win-x64.exe`** (**`38,46 MB`**, Inno Setup 6.7.3, `0` warnings, `SHA-256: 53aedc10d428bf5bc5a05090b0a4bec809e3679d02c4f702e8b01f28fd2ee40e`).

## [2.5.0] - 2026-12-06 (Etapa P-05 — Escala 3D Toon das Ilhas 2–5, Elenco Completo de 5 Anfitriões, Ilha 6, Música em 3 Stems, 150 Frases, Dígrafos & Vinhetas `BossGate`)

### Added & Improved
- **Terrenos 3D Toon Completos nas 5 Ilhas do Arquipélago — Zero Painel Flutuante (`BiomeIslandTerrain3D`, `IslandMapScene`):**
  - Eliminado definitivamente o antigo painel translúcido nas **Ilhas 2, 3, 4 e 5** (*Floresta Amazônica*, *Arraial Junino*, *Rio dos Botos* e *Sítio do Folclore*), todas agora executando sobre `RenderPassGraph` (`FSR 1.0 EASU+RCAS` 3D-only em `Baixo`/`Médio` e `TAA 3D` em `Alto`/`Ultra`, placas em Lexend `1,0×` nativo) com câmera panorâmica arrastável, **Lalá voando** e estrita *Single-Biome Residency* (`6,3 MB VRAM`, `125 FPS` em Intel UHD `Médio`).
  - Cenários povoados com meshes CC0/MIT condicionados de `pindorama_meshes.akpak` e marcos exclusivos esculpidos por bioma: **Grande Samaúma + Vitórias-Régias** (Ilha 2), **Grande Fogueira 3D facetada + Casinhas Coloniais + Balões + Bandeirinhas XPBD** (Ilha 3), **Encontro das Águas + Palafitas** (Ilha 4) e **Moinho do Folclore + Terreiro Estrelado + Vaga-lumes** (Ilha 5).
- **Elenco Completo dos 5 Anfitriões Interativos & Vinhetas Cômicas de `BossGate` (`CastRenderer`, `BossLoreCatalog`, `SessionScene`):**
  - Todos os 5 anfitriões canônicos de *Pindorama Sonora* presentes e interativos ao clique em suas ilhas: **Tico Tucano** (espirro + castanhola), **Caju Sapo** (pulseira de buriti + papo-tambor *"Poim!"*), **Dona Capivara Sanfoneira** (chapéu de palha com fitas, chita e sanfona de 8 baixos), **Pipoca** (Boto-Rosa com boina de vitória-régia e piruetas) e **Saci & Boi Estrela** (redemoinho de folhas + veludo bordado com estrela dourada).
  - Novo catálogo **`BossLoreCatalog`** + retratos cômicos (100% sem violência) introduzindo os 5 vilões do *Consórcio Cifra-Cinza* (**Murilo Muro-Alto**, **Coronel Bento Bauxita**, **Condessa Clotilde Sem-Ritmo**, **Capitão Escória** e **Dr. Espelho-Torto**) no início de cada `BossGate` em `SessionScene`.
- **Silhueta da Ilha 6 (*A Torre Cifra-Cinza*), *Borrão Cinzento* Progressivo & *Caderno da Expedição* (`BrazilianMap3D`, `WorldMapScene`, `StickerCatalog`, `StickerAlbumScene`):**
  - Adicionada no horizonte nordeste do Mapa-Múndi 3D a silhueta misteriosa da **Ilha 6 (*A Torre Cifra-Cinza*)** envolta em névoa serena, preparando o gancho narrativo da `v4.0`, somada ao recuo progressivo do *Borrão Cinzento* em cada ilha conforme o domínio de leitura cresce.
  - Evolução do álbum para ***Caderno da Expedição***: todas as 24 figurinhas agora trazem selo da ilha (`Ilha 1..5`) e micro-anotações narrativas do *Caderno-Semente* da Bia (`FieldNote`) em Lexend `1,0×`, com botão de leitura voluntária pelo guia ativo (`Lalá`/`Lucas`/`Bia`).
- **Música Brasileira Vertical em 3 Stems Sincronizados (`BrazilianMusicComposer` v2, `MusicIntensityTier`, `ProceduralAudio`):**
  - Todas as 5 trilhas brasileiras (Bossa Nova, MPB/Choro Amazônico, Baião/Xote, Samba-Canção e Rock Nacional Acústico) agora operam em **3 stems verticais sincronizados** (`Stem1Base` percussão/baixo → `Stem2Harmony` + violões/arpejos → `Stem3Full` + melodia principal) com *zero-crossing taper* nas fronteiras de loop, adaptando automaticamente a densidade musical ao progresso da criança na ilha.
- **Conteúdo Pedagógico Avançado das Ilhas 3–5 (`SentenceBank`, `Lexicon`, `ExercisePresentationProfile`, `ErrorPatternAnalyzer` v2):**
  - **`SentenceBank` expandido de 30 para 150 frases graduadas pt-BR** (`75` simples + `75` de compreensão) revisadas gramaticalmente e 100% alinhadas a `ArtKeys.Words`, cobrindo cotidiano brasileiro, natureza e o universo de *Pindorama Sonora*.
  - Ampliação da cobertura curada de **dígrafos (`CH, LH, NH, RR, SS, QU/GU`)** com ≥ 11–14 palavras silabificadas por dígrafo em `Lexicon`.
  - Novo **`ExercisePresentationProfile`** promovendo a retirada gradual de apoio visual (`FullSupport` → `HintOnly` → `AutonomousText`) nos desafios de leitura autônoma das Ilhas 3–5, mantendo dicas acessíveis sob demanda.
  - **`ErrorPatternAnalyzer` v2** com **`ComputePhonologicalEditDistance`** (distância de edição fonológico-ortográfica ponderada por pares clínicos da dislexia: espelhamento `0,25`, vozeamento `0,30`, redução de dígrafos `0,35`, vogais `0,40`).
- **Verificação Empírica & Auditoria de Qualidade (`v2.5.0`):**
  - **310 / 310 testes automatizados aprovados** (`196 Domain + 15 Application + 67 Infrastructure + 32 Game`, `0` avisos, `0` CVEs NuGet, `0` blocos `unsafe`).
  - Telemetria `--perf` em host real Intel UHD (`Médio`, Ilhas 2–5 3D Toon): **`125,0 FPS` (`8,0 ms` P95)**, **`6,3 MB VRAM`** (`≤ 28 MB`), **`9,9–14,9 MB` Heap**, **`0` GC0**, **`FSR1:960x540(RCAS)`**.
  - `--golden-replay --seed 42`: `deterministic=True` (`sha256=5b2c278a50556f0bc7b73671ca977a6967b9433929f0625bb34edce8585824f2`).
  - Instalador oficial atualizado: **`AlphaKids-Setup-v2.5.0-win-x64.exe`** (**`38,48 MB`**, Inno Setup 6, `0` warnings, `SHA-256: d0dc1706d1bfb00ec3af5adb130fda14e91697705b8b65f6a3199d8b3d4e8259`).

## [2.4.0] - 2026-12-06 (Etapa P-04 — Piloto Completo da Ilha 1 *Praia das Vogais* em Terreno 3D Toon, Lalá Voando, Lucas & Bia Visíveis, Tico Tucano & Lip-Sync Real)

### Added & Improved
- **Terreno 3D Toon da Ilha 1 — *Praia das Vogais* sem Painel Flutuante (`PraiaIslandTerrain3D`, `IslandMapScene`):**
  - Eliminado completamente o painel translúcido flutuante na Ilha 1: península costeira esculpida em gouache-toon + ilhota do tesouro + oceano Gerstner animado preenchem toda a tela de ponta a ponta sob `RenderPassGraph` (`FSR 1.0 EASU+RCAS` em `Baixo`/`Médio` e `TAA 3D` em `Alto`/`Ultra`, mantendo placas e HUD em Lexend `1,0×` nativo).
  - Cenário povoado com meshes CC0/MIT condicionados de `pindorama_meshes.akpak`: **Farol do A-E-I-O-U** (com **5 lentes coloridas individuais A-E-I-O-U** acendendo e orbitando conforme a criança domina cada etapa), **Barraquinha do Coco**, **Ponte da Restinga**, **Ilhota do Tesouro** com estrela giratória, **Jangada brasileira** ancorada na enseada, árvores tropicais, pedras e nuvens flutuantes, além de câmera panorâmica arrastável com o mouse.
  - **Anfitrião Tico Tucano** pousado na rocha costeira de boas-vindas, interativo ao clique (animação cômica de espirro + estalo de castanhola no bico + partículas douradas + fala dedicada) e marcos físicos já posicionados no terreno para os 3 cenários da futura `v4.0` (*Orla das Jangadas*, *Dunas do Vento Cantante* e *Farol*).
- **Lalá Voando em Todas as 5 Ilhas (`LalaFlightController`, `MascotRenderer.DrawFlying`):**
  - Substituída a caminhada anterior por um **grafo de voo determinístico de 7 estados** (`IdlePerched → AnticipationCrouch (120 ms) → TakeoffBurst → WingbeatCycle (10 poses de asa) ↔ GlideBank → LandingFlare → TouchdownSquash (det(S)=1) → IdlePerched`).
  - Curva Bézier quadrática com arco parabólico de altitude $h(s)=h_{\max}\sin(\pi s)$, inclinação de curva inspirada em grupos de Lie (`±32°`), sombra dinâmica no solo que encolhe e suaviza conforme a altura, movimento secundário de cauda/topete, rastro de faíscas douradas e corrente de ar interagindo com bandeirinhas/pontes XPBD.
- **Corpo Visível de Lucas e Bia + 12 Princípios de Animação & Lip-Sync Real (`CompanionRenderer`, `MascotRenderer`, `CastRenderer`, `IMiniGame`, `WorldMapScene`, `SettingsScene`):**
  - O guia falante exibido nos **16 minijogos**, no **Mapa do Arquipélago** e nos **cartões de voz das Configurações** agora acompanha automaticamente a voz ativa (**Lalá**, **Lucas Explorador** com chapéu do avô pulando na comemoração e lupa, ou **Bia** com seu *Caderno-Semente*), incluindo falas de incentivo próprias para cada personagem.
  - Envelope de fala real (`Services.Speech.CurrentSpeechAmplitude → MascotRenderer.LiveSpeechAmplitude`) acoplado ao bico da Lalá e à boca de Lucas/Bia em tempo real, somado a *squash & stretch* com volume preservado (`det = 1`), acompanhamento do olhar (`gaze tracking`), piscadas estocásticas, respiração suave e a bússola de latão da vovó no tornozelo da Lalá.
- **Repaginação *Pindorama Sonora* na Tela Principal & Gancho de Entrada Contínua v4.0 (`SplashScene`, `Input.Continuous`):**
  - Tela inicial repaginada com a faixa *"As Ilhas de Pindorama Sonora • Aprender a ler brincando"* e elenco completo clicável no mirante de madeira (**Bia**, **Lalá**, **Caju Sapo**, **Lucas** e **Tico Tucano**) com sombras de contato e zero sobreposição nos botões.
  - Novo estado zero-alloc `ContinuousInputState` (`Input.Continuous`: `MoveX`, `MoveY`, `JumpPressed`, `JumpHeld`, `ActionPressed`, `GamepadConnected`) cobrindo teclado (`Setas/WASD/Espaço/E/Enter`) e controle/gamepad enquanto respeita o isolamento de overlays.
- **Verificação Empírica & Auditoria de Qualidade (`v2.4.0`):**
  - **283 / 283 testes automatizados aprovados** (`186 Domain + 15 Application + 62 Infrastructure + 20 Game`, `0` avisos, `0` CVEs NuGet, `0` blocos `unsafe`).
  - Telemetria `--perf` em host real Intel UHD (`Médio`): **`125 FPS` (`8,0 ms` P95)**, **`6,3 MB VRAM`** (`≤ 28 MB`), **`11,7 MB` Heap**, **`0` GC0**, **`FSR1:960x540(RCAS)`**, `10.791` triângulos / `65` draw calls.
  - `--golden-replay --seed 42`: `deterministic=True` (`sha256=2831775962d7420eb1f3a1b224af105df054025263e621294ac0dafd6608c718`).
  - Instalador oficial atualizado: **`AlphaKids-Setup-v2.4.0-win-x64.exe`** (**`38,43 MB`**, Inno Setup 6, `0` warnings, `SHA-256: 866d951b28754a729f23d58c85aa164b0f6aae74d85e3b13073dbaeb058691ce`).

## [2.3.0] - 2026-12-06 (Etapa P-03 — Fundação de Renderização RenderPassGraph + FSR 1.0, Pipeline de Meshes CC0/MIT `.akpak`, Shader Toon-Ink & Guia de Estilo Pindorama Sonora)

### Added & Improved
- **Arquitetura de Renderização em 5 Passes (`RenderPassGraph`, `Fsr1Upscaler3DPass`, Hinted GC — ADR-0015):**
  - Introduzido o **`RenderPassGraph`** (5 passes, `0 B/frame` GC) coordenando *aliasing* mútuo de VRAM entre **`Fsr1Upscaler3DPass`** (`Low 0,67× EASU` / `Medium 0,75× EASU+RCAS`) e **`Taa3DPass`** (`High`/`Ultra`), mantendo a **Zona A de tipografia Lexend `1,0×` nativa 100% fora de qualquer upscaler ou TAA**.
  - Adicionado suporte nativo a **câmera Ortográfica 2.5D** (`CreateOrthographic25DCamera`) alinhada à convenção `1 unidade = 1 tile (32×32 px)` preparando a base da futura `v4.0`.
  - Implantado ***Hinted GC*** não-bloqueante em `LoadingTransitionScene.Enter()`, evitando pausas de coleta durante exercícios.
- **Shader Unificado *Gouache-Toon 3-Bandas + Contorno de Tinta* (`Stylized3DShaderLibrary`):**
  - Evoluído para 3 bandas pictóricas + sombra colorida por bioma + passo *Inverted-Hull Cartoon Ink-Outline* (`GL_FRONT` culling) com contorno quente `#2A2238` (nunca preto puro), atenuação inteligente em folhas finas de coqueiro e acoplamento 1:1 ao vento GPU.
  - Adicionados os uniforms opcionais `uColorWaveOrigin`, `uColorWaveRadius` e `uWaveSoftness` para a transformação ***Borrão Cinzento → Onda de Cor*** (suave e segura contra fotossensibilidade, custo zero quando inativa).
  - Mapa-Múndi 3D (`BrazilianMap3D`) migrado para `RenderPassGraph` + *Cartoon Ink-Outline* (`~6,7 MB VRAM`, `9,5 MB Heap` em `Medium`).
- **Pipeline Offline de Meshes 3D CC0/MIT & Runtime `.akpak` (`tools/asset-pipeline`, `MeshPackFormat`, `MeshPackLoader` — ADR-0012):**
  - Pipeline determinístico em Python 3.13 + NumPy (`condition_meshes.py` + `scripts/build-mesh-pack.ps1`) ingerindo **16 ativos oficiais verificados** sob licença **CC0 1.0** (*KayKit Medieval Hexagon Pack 1.0*) e **MIT** (*KenneyNL Starter Kit 3D Platformer*), com saneamento topológico, harmonização na **Paleta Gouache Pindorama**, *Vertex AO*, normais suavizadas de contorno, **decimação QEM em 4 LODs (`LOD0..LOD3`)**, particionamento espacial em **meshlets** (`≤ 96` tris) e empacotamento `CompactVertex16` + ZLib + **SHA-256** em `pindorama_meshes.akpak` (**`300,9 KB`**).
  - Rastreabilidade legal completa com commits upstream e SHA-256 registrada em **`THIRD_PARTY_ASSETS.md`**; leitor runtime `MeshPackFormat` blindado contra CWE-20/400/409 (zero `unsafe`).
- **Guia de Estilo Validável & Auditoria de Daltonismo (`StyleGuidePilotScene`, `ColorAccessibilityAudit`, `PindoramaPalette`, `docs/STYLE_GUIDE_PINDORAMA_SONORA.md`):**
  - Nova cena interativa acessível pelo Painel do Educador (*Guia de Estilo — Piloto P-03*) ou `--scene style_pilot`, com 3 abas: (1) Piloto 3D Toon da *Praia das Vogais* com toggle **3D Perspectiva ↔ 2.5D Ortográfica**, *Contorno Ink*, *Onda de Cor* e ciclo de LOD; (2) Folhas de Personagem com **Teste de Silhueta** e 5 expressões de **Lalá, Lucas, Bia e Tico Tucano**; (3) Simulação matemática de **Protanopia, Deuteranopia e Tritanopia** (Brettel/Viénot) + validação automática **WCAG AAA (`14,1:1` na Zona A)**.
  - **274 / 274 testes automatizados aprovados** (`0` avisos, `0` CVEs NuGet, `--golden-replay` 100% determinístico).

## [2.2.0] - 2026-12-06 (Etapa P-02 — Acesso às Configurações, Volume da Narração, Correção da 2ª Voz, -16 LUFS & Arquitetura Vocal em 3 Camadas)

### Fixed
- **Segunda voz não assumia todos os exercícios (`GameServices` + `DevicePreferencesStore` + `WinRtOneCoreSpeechBackend` + `Sapi5SpeechBackend`):**
  - Corrigido o bug de estado onde alterar a voz na tela principal antes do perfil era sobrescrito silenciosamente por `SelectProfile()` ao carregar um perfil salvo.
  - Implementada detecção estrita de vozes genuinamente distintas (`HasDistinctVoiceFor`): em sistemas com apenas 2 vozes pt-BR (ex.: Maria e Daniel), a interface exibe apenas as **2 vozes reais distintas** em vez de clonar a mesma voz com pitch alterado; em ambientes só SAPI5 (somente Maria), nunca mascara a persona masculina silenciosamente com voz feminina.
- **Sílabas isoladas lidas como sigla ou cortadas (`SsmlProsodyBuilder`):** adicionado mapa fônico explícito de sílabas canônicas CV, encontros consonantais e dígrafos (`BA → bá`, `LHA → lhá`, `NHA → nhá`, `CHA → chá`, `QUE → quê`, `RRA → rá`, `SSA → sá`), garantindo pronúncia como sílaba falada no método fônico.
- **Fala acelerada e volume irregular (`VoicePersonaCatalog` + `VoiceProsodyDsp`):** ritmo padrão recalibrado para **`1,00×` exato** (`Suave 0,88×`, `Normal 1,00×`, `Rápida 1,12×`, pitch `0%`), e normalização perceptiva **ITU-R BS.1770-4 / EBU R128 (`-16,0 LUFS`)** com teto true-peak `-1,5 dBTP` e `0%` distorção vocálica.

### Added & Improved
- **Configurações acessíveis na Tela Principal e Mapa da Ilha + Separação Criança vs. Adulto (`SplashScene`, `IslandMapScene`, `SettingsScene`, Schema v6):**
  - Novo botão de **Engrenagem (`Ajustes`)** na Tela Principal e no Mapa da Ilha protegidos pelo `ParentalGateOverlay`; `SettingsScene` agora funciona mesmo antes de escolher um perfil (editando preferências de dispositivo salvas em `%USERPROFILE%\.alphakids\device_settings.json`).
  - Separação clara entre controles rápidos infantis (**Volume Geral `Som`**, **Narração ON/OFF**, **Música ON/OFF**) e configurações do adulto (**Vozes, Ritmo, Volume da Narração, Gráficos/GPU, Tipo de Letra, Sílabas Coloridas**).
  - Novo controle deslizante independente de **Volume da Narração (`NarrationVolume`)** ligado a `ISpeechService.Volume`, reproduzindo prévia da voz atual automaticamente ao ajustar.
- **Arquitetura Vocal Híbrida em 3 Camadas (`LayeredVoiceBackend`, `ClosedAudioBankStore`, `PiperOnnxVoiceBackend`, `scripts/build-voice-bank.ps1`):**
  - **Camada 1 (`.akvox` / banco fechado):** carregamento indexado O(1) de clipes pré-gravados/pré-gerados para letras, sílabas, palavras e frases + gerador de manifesto canônico e empacotador `build-voice-bank.ps1`.
  - **Camada 2 (Piper ONNX offline):** backend neural local em `%USERPROFILE%\.alphakids\models\voices\` com verificação SHA-256, anti-symlink (`CWE-59`), `--length_scale` calibrado a `1,00×` e status ao vivo na aba *Sistema & IA*.
  - **Sidechain Ducking `-10 dB` (`ProceduralAudio`) & Envelope Lip-Sync (`WinMmWavePlayer`):** atenuação da música para `-10 dB` (`80 ms` attack / `180 ms` hold / `450 ms` release) dando prioridade absoluta à voz, mais `CurrentSpeechAmplitude` zero-alloc para sincronismo de bico/visemas.

## [2.1.1] - 2026-12-06 (Etapa P-01 — Hotfix de Estabilização P0, SceneManager v2, Crash Flight Recorder Zero-PII & Fonte Única de Versão)

### Fixed
- **Crash P0 ao abrir Painel do Educador e Ajustes (`SceneManager` v2 + `Input` Isolation — ADR-0013):** corrigida definitivamente a exceção `System.InvalidOperationException: Collection was modified` em `SceneManager.Draw()` ao clicar nos 4 botões protegidos pelo `ParentalGateOverlay` (`SplashScene`, `ProfileSelectScene`, `WorldMapScene` Educador e `WorldMapScene` Ajustes). `SceneManager` agora percorre um snapshot pré-alocado (`0 B/frame` GC), adia mutações (`Push`/`Pop`/`Go`) durante `Draw()` para uma fila atômica executada no fim do quadro e isola a interatividade de entrada apenas para a cena do topo.
- **Glifo `→` ausente nas fontes (`Fonts.cs`):** incluídos os codepoints `0x2192` (`→`), `0x2190` (`←`), `0x2191` (`↑`), `0x2193` (`↓`), `0x2605` (`★`), `0x2713` (`✓`) e `0x2715` (`✕`) no atlas de fontes Lexend/Fredoka.
- **Modo demonstração silencioso removido (`GameApp.cs`):** removido o fallback silencioso por `NotImplementedException`; eventuais falhas de acesso à pasta de perfis agora gravam log zero-PII e exibem aviso explícito na tela principal.

### Added & Improved
- **Crash Flight Recorder Zero-PII (`CrashFlightRecorder` + `Program.cs` + `EducatorPanelScene`):** captura global de `AppDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException` e exceções do loop principal com anel de 64 eventos de navegação sem dados pessoais (LGPD Art. 14), sanitização de caminhos de usuário (`<USER_HOME>`/`<USER>`), escrita atômica anti-symlink (`CWE-59`) e rotação para no máximo 10 arquivos em `%USERPROFILE%\.alphakids\logs` — com contador e botão seguro **Abrir Logs** visíveis na aba *Sistema & IA* do Painel do Educador.
- **Fonte Única de Versão (`AppVersionInfo` + `Directory.Build.props` + `build-installer.ps1` + `AlphaKids.iss`):** versão unificada em `Directory.Build.props` (`2.1.1`) sem duplicação no `.csproj`, no código C# ou no script Inno Setup.
- **Higiene do Repositório & Suíte `AlphaKids.Game.Tests`:** adicionado `.gitattributes` padronizando quebras de linha, ajustado `.gitignore` para preservar imagens do `README.md` em `docs/screenshots/`, removidas supressões duplicadas em `Directory.Build.props` e criada a fundação do projeto de testes **`tests/AlphaKids.Game.Tests`** cobrindo regressão de re-entrância do `SceneManager`, glifos e fonte única de versão.

## [2.1.0] - 2026-12-06 (Auditoria Ponto a Ponto & Revitalização — Vozes Naturais, Legendas WCAG AAA, 5 Trilhas Brasileiras & Revisão Gramatical)

### Added & Improved
- **Revitalização das Vozes Naturais & DSP Acústico (`VoicePersonaCatalog`, `SsmlProsodyBuilder`, `VoiceProsodyDsp`, `Sapi5SpeechBackend`)**:
  - **Calibração Vocal Natural**: recalibradas as 3 personas pt-BR (*Lalá Jovem*, *Lucas Jovem* e *Bia Suave*) para timbres humanos naturais sem artefatos robóticos nem ritmo arrastado (`PitchMultiplier ∈ [0,99; 1,04]`, velocidades base `1,07× / 1,05× / 1,01×`, EQ quente antissibilância e frase de prévia inclusiva).
  - **Normalizador Fônico pt-BR Zero-Regex (`PreprocessForSpeech` vs `BuildDisplaySubtitle`)**: separação limpa entre o texto falado pelo sintetizador e o texto exibido na legenda; pronúncia fônica natural para letras isoladas (`"E de elefante"` → `"é, de elefante"`, `"O de ovo"` → `"ó, de ovo"`, `"A de abacaxi"` → `"á, de abacaxi"`), dígrafos (`CH, LH, NH, RR, SS, QU, GU`), siglas (`LGPD, AEE, ECA, ZDP`), pares `B/D`, remoção de lacunas `___` e pausas SSML naturais.
  - **DSP Transparente com 0% de Distorção Vocálica**: remoção de offset DC, compressão inteligente de pausas internas mortas (`TightenInternalPauses`: pausas > 340 ms encurtadas para 165 ms com emenda cosseno de 8 ms), filtro passa-alta 92 Hz e limitador *soft-knee* linear (`<= 0,78` sem distorção harmônica, teto `0,92`, `TargetRms = 0,18`).
  - **Correção Crítica SAPI5**: corrigido bug de aceleração dupla (`_synth.Rate = 0` ao usar `SpeakSsml`).
- **Sistema Global de Legendas Sincronizadas WCAG AAA (`SubtitleOverlayRenderer` + Persistência)**:
  - Faixa de legendas clicável através (*click-through*) em ardósia escura (**contraste ~14:1 WCAG AAA**), sincronizada com `ISpeechService.CurrentSubtitle` / `SubtitleSequence` mesmo no modo silencioso, com indicador pulsante de fala, tempo generoso para leitura disléxica (`3,0–8,0 s`), 4 ancoragens sem sobreposição (`BottomCenter`, `TopCenter`, `MinigameSafe`, `BottomLeft`) e supressão automática quando idêntica ao banner ativo do minijogo.
  - Persistência de **`SubtitlesEnabled`** (padrão `true`) e **`MusicEnabled`** (padrão `true`) no perfil da criança e no Registro do Windows (`HKCU\Software\Lexikognos\AlphaKids`), com novo botão **"Legendas na tela (acessibilidade)"** em `SettingsScene`.
- **5 Trilhas Musicais Atmosféricas Brasileiras & *Voice Ducking* Automático (`BrazilianMusicComposer` + `ProceduralAudio`)**:
  - Compositor 100% em C# gerenciado seguro (`22.050 Hz` mono PCM16, `< 1 MB` por bioma sob *Single-Biome Audio Residency*, loops contínuos sem estalos nem saturação, síntese assíncrona fora da thread de renderização com *crossfade* suave de `220 ms / 320 ms`):
    - **Praia das Vogais**: *Bossa Nova & MPB Praiana* (96 BPM — violão de nylon, contrabaixo acústico, vibrafone, flauta suave e ganzá);
    - **Floresta Amazônica**: *MPB Amazônica & Choro-Ambiente* (90 BPM — baixaria em violão de nylon, marimba de madeira, flauta de bambu e caxixi);
    - **Arraial Junino**: *Baião, Xote & Samba-de-Roda* (104 BPM — sanfona quente, zabumba, triângulo suave e violão);
    - **Rio dos Botos**: *Samba-Canção & MPB Fluvial* (94 BPM — surdo de marcação, pandeiro/tamborim escovados, violão 7 cordas e vibrafone);
    - **Sítio do Folclore**: *Rock Nacional Acústico & Folk Brasileiro* (102 BPM — violão aço, arpejos de guitarra limpa, baixo melódico e bateria escovada).
  - **Atenuação Automática de Voz (*Voice Ducking*)**: ao iniciar qualquer narração (`Speech.IsSpeaking`), a música reduz suavemente para `34%` em `~180 ms` e retorna em `~600 ms` após a fala, garantindo inteligibilidade total da voz infantil.
  - Integração completa em `Splash`, `ProfileSelect`, `Placement`, `WorldMap` (com troca de trilha ao vivo ao clicar nas ilhas!), `IslandMap`, `Session`, `Result`, `LoadingTransition` e `MiniGameHarness`.
- **Auditoria Ponto a Ponto (16 Cenas + 16 Minijogos) & Revisão Gramatical pt-BR Integral**:
  - **Cobertura Total de Narração & Áudio**: todos os botões *Ouvir* passaram a indicar estado mudo e reativar a narração quando clicados; `Exit() => Services.Speech.Stop()` garantido em 100% das cenas; fala dedicada adicionada para transições de traço na `AreiaMagica`, progresso de conchas na `LagoaEspelhada`, sussurro em figurinha bloqueada no `StickerAlbum`, avaliação inicial na `IntakeTriage`, texto clicável no brasão da `PonteSilabas` e medalhão alvo da `EscadaMagica`, e novo botão *Ouvir síntese* no `EducatorPanelScene`.
  - **2-Bone IK em 16/16 Minijogos & Correção de Bugs de Gameplay**: implementado `GetHintTargetPosition()` em `BoiBumba`, `LagoaEspelhada`, `Pescaria`, `Pomar`, `Rimas` e `TremSilabas` (**100% dos 16 minijogos**); corrigido corte da 4ª linha e fala duplicada na dica do *Adivinha do Saci*; corrigido spoiler da resposta e fonética de bolhas em `PhonemeBlend` (`Fábrica de Sons`); corrigida fala duplicada em `WordLadder` (`Escada Mágica`); corrigidas 7 revelações incompletas de 3º erro via `MiniGameBase.BuildRevealMessage()`, faladas as intervenções silenciosas da Utility AI, quebrado texto adaptativo em 2 linhas no balão da Lalá e mapeados os 16 `ExerciseType` em `IntakeTriageScene` e `PlacementScene`.
  - **Revisão Gramatical, Concordância & Glifos**: corrigidas 6 charadas/escadas em `RiddleAndLadderBank` (`"SOU TODO COR-DE-ROSA"`, `"PRESA"`, `"PLOC-PLOC"`, `"DO TOPO ATÉ EMBAIXO"`, `"PRETAS E BRANCAS"`, `"BOLA → BOLO"`), pluralização correta em `ResultScene` (`"1 estrela"` + `"amiguinho"`), `EducatorPanelScene` (`"1 sessão"` / `"1 ocorrência"`), `TremFrasesMiniGame` (`"1 vagão"` / `"N vagões"`), revisão ortográfica/jargão em `NeuroLiteracyInsights` (`"sem estresse"`, `"fim de jogo"`, `"mais de 200 palavras"`), `GemmaLocalPedagogyService`, `WelcomeOnboardingScene` e `IslandStageGraph`; substituídos 3 caracteres fora do atlas Lexend Latin-1 (`ErrorPatternAnalyzer`, `HardwareTierAdvisor`, `GemmaModelManifest`), respeitado `ActivePreferredTheme` nas telas iniciais e removida versão fixa residual na `SplashScene`.
- **Verificação Empírica, Testes & Instalador Oficial `v2.1.0`**:
  - **243 / 243 testes automatizados aprovados** (`175 Domain + 15 Application + 53 Infrastructure`, 0 warnings, 0 vulnerabilidades NuGet, 0 blocos `unsafe`, 0 menções a terceiros) — incluindo 12 novas baterias dedicadas a DSP vocal, normalização fônica, 5 trilhas musicais brasileiras, legendas WCAG AAA, 2-Bone IK em 16 minijogos e revisão ortográfica dos bancos.
  - Replay Determinístico *"Golden Frame"* (`--golden-replay --seed 42`): `frames=180 exercises=16 deterministic=True` (`sha256=2831775962d7420eb1f3a1b224af105df054025263e621294ac0dafd6608c718`).
  - Benchmark empírico 10s contínuos (host real 7,8 GB RAM + Intel UHD): `Splash Baixo/Médio` = **`139,8–140,8 MB`** RAM privada média (`5,2–6,0%` CPU), `Map3D Médio` = **`138,5 MB`** (`4,9%` CPU), `RiddleRead Médio` = **`146,3 MB`** (`5,9%` CPU), `Educator Médio` = **`140,0 MB`** (`3,9%` CPU), `Splash Alto/Ultra` = **`184,9 / 190,6 MB`** (`4,6–5,1%` CPU).
  - Instalador oficial atualizado: **`AlphaKids-Setup-v2.1.0-win-x64.exe`** (**`38,07 MB`**, Inno Setup 6, **0 warnings**).

## [2.0.0] - 2026-12-06 (Programa v2.0 — Etapa 6 / Onda 4B — Instalador Windows, Golden Frame, Gerenciador Local & Update Check)

### Added & Improved
- **Instalador & Desinstalador Oficial para Windows (`installer/AlphaKids.iss` + `scripts/build-installer.ps1`)**:
  - Instalador profissional nativo em Português do Brasil (**`AlphaKids-Setup-v2.0.0-win-x64.exe`**, **`38,09 MB`** em compressão `LZMA2 ultra64`, **0 warnings**):
    - Instala o executável e recursos em **`Arquivos de Programas\Alpha Kids`** (`{autopf}\Alpha Kids`) de qualquer Windows x64;
    - Gera o **desinstalador oficial** ao lado do executável + entrada nativa em *Aplicativos Instalados* do Windows (`HKLM\SOFTWARE\Lexikognos\AlphaKids` e chave `Uninstall`);
    - Cria atalhos no **Menu Iniciar** (*Alpha Kids* e *Desinstalar Alpha Kids*);
    - Pergunta na **tela de conclusão** por caixa de checagem se o usuário deseja **criar ícone na Área de Trabalho** (e se deseja iniciar o Alpha Kids);
    - **Detecção Inteligente de Instalação Existente**: ao ser executado em um PC que já possui o Alpha Kids, oferece **Reparar a instalação atual** ou **Instalar novamente**; se for uma versão mais nova, oferece **Atualizar e substituir a versão atual** preservando todos os perfis das crianças;
    - **Desinstalador com Escolha Clara**: diálogo dedicado perguntando entre **Desinstalar apenas o software** (mantendo perfis, progresso e configurações) ou **Desinstalar tudo** (removendo o programa, a pasta oculta `.alphakids`, registros do Windows e temporários).
- **Armazenamento Oculto, Registro do Windows & Temporários (`UserDataPaths` + `WindowsUserRegistryStore`)**:
  - Perfis de crianças e aceite legal salvos na pasta oculta **`%USERPROFILE%\.alphakids`** (com atributo `Hidden` e migração transparente anti-symlink de perfis legados `%LOCALAPPDATA%\AlphaKids`);
  - Preferências não-PII e metadados espelhados em **`HKCU\Software\Lexikognos\AlphaKids`** (100% conforme LGPD Art. 14 — zero nomes infantis no Registro);
  - Arquivos transitórios isolados e limpos automaticamente em **`%TEMP%\AlphaKids`**.
- **Verificador Online Privado de Atualizações (`GitHubUpdateCheckService` + Banner na Tela Principal & Educador)**:
  - Quando há acesso à internet, faz uma única checagem assíncrona somente leitura ao endpoint fixado `https://api.github.com/repos/blightghp/alpha-kids/releases/latest` (**zero PII**, `AllowAutoRedirect = false`, limite `64 KB`, timeout `4 s`, validação anti-open-redirect `CWE-601`).
  - Exibe aviso discreto *"Nova versão vX.Y.Z! [Baixar instalador]"* na barra superior da Tela Principal e na nova aba `Sistema & IA` do Painel do Educador, abrindo exclusivamente a página oficial de Releases do GitHub — operando 100% silenciosamente quando offline.
- **Gerenciador Local de Pacotes & Replay Determinístico *"Golden Frame"* (`EducatorPanelScene` → Aba `Sistema & IA` + `DeterministicReplayRunner`)**:
  - Nova aba **`Sistema & IA`** protegida por `ParentalGateOverlay`: verifica criptograficamente via **SHA-256** pacotes opcionais locais (**Google Gemma 3 270M**, **Gemma 3 1B** com portão `< 12 GB RAM` e slot **Voz Neural pt-BR ONNX**), alterna `LocalGenerativeAiEnabled`, abre com segurança a pasta de modelos, exibe caminhos do armazenamento Windows e checa atualizações sob demanda.
  - **`DeterministicReplayRunner` (`--golden-replay --seed 42`)**: valida reprodutibilidade bit-a-bit (SHA-256) do motor Q16.16 (`Fixed16`), `SoAVisualWorld`, `CognitiveMicroNetInt8`, `UtilityTutorBrain`, `EloIrtCalibrator` e 16 tipos de exercícios.
- **Auditoria Final WCAG AAA / BDA, AppSec (`SEC-32`–`SEC-35`) & Benchmarks Empíricos (7,8 GB RAM + Intel UHD)**:
  - `AccessibilityContrastAudit`: validado contraste **WCAG AAA (`> 12,5:1`)** em texto principal sobre creme suave (`#FBF5E6`/`#FFFDF7`) e corrigida `Theme.SyllableB` (`#D93B3B` `4,45:1` → **`#C62828` `~5,5:1` WCAG AA+**).
  - **231 / 231 testes aprovados** (`168 Domain + 15 Application + 48 Infrastructure`, 0 warnings, 0 vulnerabilidades NuGet, 0 blocos `unsafe`, 0 menções a terceiros).
  - Benchmark empírico (host real 7,8 GB RAM + Intel UHD): `Splash Auto/Médio` = **`138,3–140,7 MB`** RAM privada média (`4,6–5,3%` CPU), `Map3D Médio` = **`138,5 MB`** (`4,5%` CPU), `Educator Sistema & IA Médio` = **`137,6 MB`** (`5,3%` CPU); instalador oficial = **`38,09 MB`**.

## [1.8.0] - 2026-12-06 (Programa v2.0 — Etapa 5 / Onda 4A — 16 Exercícios, IA Determinística INT8 & Gemma 3 Local)

### Added & Improved
- **Camada 1 — Inteligência Interna Determinística em Microssegundos (`AlphaKids.Domain.Adaptive`, < 12 KB RAM, < 0,04 ms CPU, 0 B/frame GC)**:
  - `CognitiveMicroNetInt8`: micro-rede neural INT8 pura (`16→24→6`, **528 bytes** de pesos `sbyte[]` + 120 bytes de vieses = **648 bytes totais**, aritmética inteira pura sem ponto flutuante na inferência, **0 bytes alocados no GC**) classificando 6 estados cognitivos (*Fluxo Ideal*, *Fadiga Visual*, *Hesitação Auditiva*, *Chute Impulsivo*, *Pronto para Avançar*, *Precisa de Pausa*).
  - `UtilityTutorBrain` (IAUS): curvas contínuas normalizadas com compensação multiplicativa e histerese anti-oscilação `0,08` (**0 B/frame no GC**) guiando autonomamente 7 ações empáticas da Lalá diretamente no `MiniGameBase` (sílabas coloridas automáticas, dica física 2-Bone IK, repetição pausada de áudio e desaceleração acolhedora).
  - `PedagogicalHtnPlanner`: planejador HTN determinístico decompondo padrões disléxicos (*Espelhamento*, *Surdas/Sonoras*, *Ordem Silábica*, *Dígrafos*) e objetivos por bioma em micro-arcos de 3–4 passos integrados às sessões livres e ao Painel do Educador.
  - `EloIrtCalibrator` (3PL-Logístico Elo/IRT, Pelánek 2016): calibração contínua de $\theta$ da criança e dificuldade $b$ por habilidade mirando a Zona de Desenvolvimento Proximal (`P ∈ [0,72; 0,85]`), persistida em **Schema v5 retrocompatível** (`JsonProfileRepository`).
- **Expansão de Exercícios (10 → 16 Tipos) & 6 Novos Minijogos Culturais Brasileiros (`AlphaKids.Game/MiniGames`)**:
  - **Fábrica de Sons da Capivara (`PhonemeBlend`)**: capivara engenheira animada, bolhas de síntese fonêmica clicáveis, sino *JUNTAR!* e cartas ilustradas 3D SDF.
  - **Ponte das Sílabas (`SyllableCloze`)**: ponte de corda sobre riacho com tábua silábica faltante iluminada por `RC 2D`, sapinho que atravessa ao completar e tábuas táteis 3D SDF.
  - **Memória da Floresta (`MemoryMatch`)**: pares palavra ↔ figura com sílabas coloridas, vislumbre inicial acolhedor (1,65 s), giro 3D suave e zero cronômetro punitivo.
  - **Adivinha do Saci (`RiddleRead`)**: pergaminho folclórico ilustrado com gorro do Saci, **20 charadas rimadas brasileiras** (`RiddleAndLadderBank`), vaga-lumes `RC 2D`, botão sob demanda *Ouvir adivinha* e dicas fonológicas via IA.
  - **Trem das Frases (`SentenceBuild`)**: locomotiva Maria-Fumaça com vagões numerados para ordenação sintática de frases culturais brasileiras.
  - **Escada Mágica (`WordLadder`)**: **20 pares mínimos ortográficos letra a letra** (`PATO → GATO`), destacando o fonema/grafema em transformação.
  - Integração das novas estações variadas no grafo de 35 fases das 5 ilhas (`IslandStageCatalog`) e em `Curriculum` / `ExerciseGenerator` / `DevAppServices` / `MiniGameHarnessScene`.
- **Camada 2 — IA Generativa Leve Open-Source Offline (`src/AlphaKids.AI` — Google Gemma 3 270M/1B Local + OWASP LLM)**:
  - Novo projeto `AlphaKids.AI` em C# puro (**0 dependências NuGet externas**, mantendo o executável único em **`42,96 MB`**) implementando `IGenerativePedagogyService` (`GemmaLocalPedagogyService`):
    - `GemmaModelManifest`: validação obrigatória **SHA-256 em tempo constante**, cabeçalho binário GGUF v2/v3, bloqueio de symlinks (`CWE-59`) e portão de 8 GB RAM bloqueando modelos 1B (`AllowLocalLlm1B`).
    - `PromptInjectionGuard` (OWASP LLM01) + `ChildSafetyOutputValidator` (OWASP LLM05): isolamento estrito `<data>...</data>` e portão determinístico de segurança infantil com fallback instantâneo para a Camada 1.
    - `LocalLlamaProcessBackend`: runner local isolado opcional (`UseShellExecute = false`, `ArgumentList`, `--ctx-size 512`, `-n 96`, `--n-gpu-layers 0`, `BelowNormal`, timeout `2,5 s`, limite stdout `4 KB` e **auto-descarga após 90 s ocioso**).
  - Novo bloco **Síntese Pedagógica Inteligente (Offline)** no `EducatorPanelScene` e no relatório HTML exportado (`HtmlReportExporter` com encoding anti-XSS sob CSP), além de telemetria `AI:INT8` / `AI:Gemma3` no HUD `--perf`.
- **Auditoria AppSec (`SEC-28`–`SEC-31`), Inspeção Visual & Benchmark Empírico 4-Perfis (7,8 GB RAM + Intel UHD)**:
  - Remediados e testados na mesma etapa: `SEC-28` (SHA-256 + GGUF + anti-symlink + gate 8 GB), `SEC-29` (OWASP LLM01/LLM05), `SEC-30` (isolamento sem shell + auto-unload 90 s), `SEC-31` (sanitização Schema v5 + anti-XSS HTML), calibração de quantização `M0Hidden = 64` no `CognitiveMicroNetInt8` e 4 correções visuais/glifo no Painel do Educador e novos minijogos após auditoria visual de 100% das telas.
  - **225 / 225 testes aprovados** (`166 Domain + 15 Application + 44 Infrastructure`, 0 warnings, 0 vulnerabilidades NuGet, 0 blocos `unsafe`, 0 chamadas de rede, 0 menções a terceiros).
  - Benchmark empírico (host real 7,8 GB RAM + Intel UHD): `PhonemeBlend Médio` = **`139,1 MB`** RAM média (`141,8 MB` pico) / `5,6%` CPU; `RiddleRead Médio` = **`137,6 MB`** / `4,8%` CPU; `Educator Médio` = **`133,2 MB`** / `3,3%` CPU; `Map3D Médio` = **`139,0 MB`** / `6,4%` CPU; executável único compactado = **`42,96 MB`** (+70 KB sobre `v1.6.0`!).

## [1.6.0] - 2026-12-06 (Programa v2.0 — Etapa 4 / Onda 3 — 3D Estilizado em iGPU)

### Added & Improved
- **Núcleo Matemático 3D Compacto, SH L2, DQS, Culling & Física Rígida (`AlphaKids.Domain.Simulation`)**:
  - `CompactGeometry3D`: `CompactVertex16` (`[StructLayout(Pack=1)]` = exatos **16 bytes/vértice**, `Half` pos + **Normal Octaédrica `int8×2`** < 0,015 rad + `UNORM16` UV/vento + `RGBA8`), `SmallestThreeQuaternion` (4 B, < 0,0035 rad) e **`DualQuaternion`** (`FromRigidTransform`, `Normalize`, `Blend2` antipodal-safe sem colapso de volume *candy-wrapper*).
  - `SphericalHarmonicsL2`: sondas de irradiância difusa indireta **Order-2 SH (9 × RGB = 108 bytes/ilha, ~12 FMAs)** curadas para cada um dos 5 biomas brasileiros + Baú do Tesouro.
  - `VisibilityCulling3D`: `FrustumPlanes` (Gribb-Hartmann + *backface cone culling*) e **`SoftwareHiZBuffer`** (`64×36 → 32×18 → 16×9`, 12.096 B fixos, **0 B/frame no GC**).
  - `GerstnerOceanMath` & `UmaAndRigidCoins3D`: ondas trocoides Gerstner 4-oitavas sincronizadas 1:1 CPU↔GPU, sequência sub-pixel `HaltonJitter23` para TAA 3D, planejador **`TripleRingAllocator`** (`3 × 256 KB = 768 KB`, alinhamento 64 B) e solver **`XpbdRigidCoins3D`** (2 sub-passos, colisão esfera-esfera e pedestal, **0 B/frame no GC**).
- **Pipeline GPU 3D GLSL 330, Malhas Esculpidas Seguras & TAA Exclusivo 3D (`AlphaKids.Game.Rendering`)**:
  - `SculptedMeshBuilder`: construtor procedural **100% C# gerenciado seguro (0 blocos `unsafe`)** via `Mesh.Alloc*()` do Raylib-cs 8.1, empacotando cada ilha por `CompactVertex16` em **1 draw call estático por ilha** com tetos rígidos de segurança (`24k` vértices / `36k` triângulos).
  - `Stylized3DShaderLibrary`: shaders GLSL 330 embutidos com fallback seguro — **Stylized PBR-Toon + SH L2 + Vento Botânico em GPU (0,00 ms CPU!)** (wrap-diffuse, AO analítica de contato, Fresnel rim-light, especular metálico Blinn-Phong racional e névoa atmosférica) e **Gerstner Ocean** (0–4 oitavas por perfil gráfico, lagoas turquesa em torno das 5 ilhas, espuma costeira animada, reflexos Fresnel de céu e fusão alfa suave no horizonte).
  - `Taa3DPass`: **TAA Exclusivo do Passe 3D** (*Halton(2,3)* + *YCoCg 3×3 variance clipping* + *5-tap CAS*, teto `1280×720` ≤ 11,1 MB VRAM) ativo apenas em `Alto`/`Ultra` (**0 B VRAM** em `Baixo`/`Médio` e L3+ do governador), renderizando céu+3D em alvo opaco (zero halos alfa) e mantendo **100% da tipografia 2D Lexend fora do TAA (0% de borrão para dislexia!)**.
- **Arquipélago 3D Repaginado (`BrazilianMap3D` v2) & Baú do Tesouro 3D (`TreasureChest3D` v2)**:
  - **5 Ilhas Esculpidas em 1 Draw Call cada** (redução de ~260 primitivas imediatas para **24–30 draw calls** totais), escalonadas em `Baixo` (`6.915 tris`, 0 oct) / `Médio` (`9.840 tris`, 2 oct) / `Alto` (`16.246 tris`, 3 oct + TAA 3D) / `Ultra` (`18.434 tris`, 4 oct + TAA 3D).
  - **Pipoca (Boto-cor-de-rosa 3D)** saltando sobre o *Rio dos Botos* deformado em tempo real via **espinha `FabrikChain2D` de 5 juntas + `DualQuaternion.Blend2`**, **Veleiro/Jangada 3D** surfando as ondas físicas em mar aberto, nuvens 3D esculpidas no horizonte e selos 2D flutuando limpos acima das copas.
  - **Baú do Tesouro 3D** (`1.894 tris`) em carvalho e ouro real em relevo com tampa em abóbada de berço guiada por **mola variacional Dojo (`VariationalSpring1D`)**, feixes dourados aditivos sem oclusão e **18 moedas douradas e gemas facetadas em física rígida `XpbdRigidCoins3D`**.
  - Telemetria 3D ao vivo adicionada ao HUD `--perf` / `F3` (`SH-L2:ON`, `TAA3D`, `tris/DC`, `Culled`, `Oct`, `UMA`).
- **Auditoria AppSec (`SEC-25`–`SEC-27`), CI, Inspeção Visual & Benchmark 4-Perfis (7,8 GB RAM + Intel UHD)**:
  - Remediados e testados na mesma etapa: sanitização `float.IsFinite` de 100% dos uniforms 3D (`SEC-25`), construtor 100% seguro com tetos rígidos e teardown determinístico em `WorldMapScene.Exit`/`ResultScene.Exit` (`SEC-26`), teto de VRAM + restauração `try/finally` de FBO/DepthMask no `Taa3DPass` e `TreasureChest3D` (`SEC-27`), além de 7 ajustes visuais e de LOD aplicados imediatamente após inspeção pixel a pixel.
  - **213 / 213 testes aprovados** (`159 Domain + 15 Application + 39 Infrastructure`, 0 warnings, 0 vulnerabilidades NuGet, 0 menções a terceiros).
  - Benchmark empírico 12s contínuos (host real 7,8 GB RAM + Intel UHD): `Map3D Auto/Médio` = **`137,6–137,8 MB`** RAM / **`1,0 MB`** VRAM / `30 DC`; `Map3D Baixo` = **`137,2 MB`** RAM / **`0,7 MB`** VRAM / `24 DC`; `Map3D Alto` = **`183,7 MB`** RAM / **`12,0 MB`** VRAM (`TAA3D:ON`); `Map3D Ultra` = **`188,3 MB`** RAM / **`12,4 MB`** VRAM; `Result3D Médio` = **`135,2 MB`** RAM / **`0,8 MB`** VRAM; `GC0 +0` em todos os perfis; executável único compactado = **`42,89 MB`**.

## [1.5.5] - 2026-12-05 (Programa v2.0 — Etapa 3.5 / Onda 2.5 — ADR-0011)

### Added & Improved
- **Sistema de Nivelamento Gráfico 5-Perfis, Leitura de GPU Local & Governador *Performance-First* (`HardwareTierAdvisor` v2 + `HardwareProfileDetector` + `AdaptiveFramePacer`)**:
  - Escala oficial em 5 níveis (`Automático`, `Baixo`, **`Médio` = linha de base 8 GB RAM / GPU integrada básica**, `Alto` e `Ultra`), com leitura direta de `GL_RENDERER`, `GL_VENDOR` e `GL_VERSION` (`opengl32.dll` pinado em `System32`), classificação determinística de GPUs (`LegacyOrSoftware`, `BaselineIntegrated`, `ModernIntegratedOrEntryDiscrete`, `PerformanceDiscrete`) e trava conservadora de RAM contra paginação no Windows.
  - **Governador Dinâmico *Performance-First*** (EWMA > 13,8 ms ou P95 > 16,2 ms por 16 frames, 0 B/frame no GC): reduz ou desativa gradualmente efeitos pesados (*micro-atmosfera* → *reflexos na água* → *resolução/cascatas RC 2D* → *sombras projetadas* → *sub-passos XPBD*) priorizando sempre 60 FPS constantes acima da beleza gráfica — mantendo tipografia Lexend 2D, contraste disléxico, input e voz 100% intactos.
  - **Persistência Schema v4 retrocompatível** (`JsonProfileRepository` com conversor resiliente migrando perfis legados `"Eco"` automaticamente para `Medium`), suportando `DynamicPerformanceProtection`, chaves granulares `GraphicsOverrides` e `PreferredTheme`.
  - **Nova Aba *Gráficos, GPU & Cenário Favorito* em `SettingsScene`**: exibe a GPU local detectada, RAM/núcleos, seletor dos 5 perfis, toggle *Proteção 60 FPS*, 6 chaves individuais de recursos gráficos (*RC 2D*, *Reflexos na Água*, *Sombras Projetadas*, *Raios & Atmosfera*, *Física XPBD*, *Fauna Viva*) e seletor de cenário favorito.
- **Repaginação Artística dos 5 Panos de Fundo em Dioramas 6-Camadas (`RetainedBackdropCache` + `WorldBackgrounds` v2)**:
  - `RetainedBackdropCache` sob política estrita *Single-Biome Residency*: pré-renderiza as camadas estáticas detalhadas (céu multi-parada, morros/dossel em perspectiva atmosférica, Farol da Bahia, Samaúma com raízes sapopemas, casinhas coloniais e igrejinha, palafitas ribeirinhas, casarão do sítio e lua com crateras) **uma única vez por bioma** (`~3,68 MB` em `Médio`, 1 draw call / ~0,1 ms por frame), sobrepondo nuvens sombreadas, raios crepusculares (*god rays*), água refletiva com espuma rendada, folhagens articuladas com **sombras projetadas no solo** e `RadianceCascades2D` escalável (`Off` / `320×180 3c` / `480×270 3c` / `640×360 4c`).
- **Nova Tela Principal Cinematográfica (`SplashScene` v2) & Coerência de Cenário**:
  - Deck de mirante brasileiro em madeira com tábuas em perspectiva, pregos de latão, balaustrada com cordas, baú de histórias, vaso tropical e sombras de contato ancorando **Lalá, Tico Tucano e Caju Sapinho**; jangada com reflexo na água, Pipoca o Boto com anéis de respingo, guirlandas físicas XPBD, fauna em *Flow Fields* contornando logo/botões, seletor rápido de bioma ao vivo no topo (`Cenário: Praia/Floresta/Arraial/Rio/Folclore`), sincronização automática com `PreferredTheme` (da Triagem/Perfil) e versão dinâmica no modal *Sobre*.
- **Hardening AppSec (`SEC-22`–`SEC-24`), Conformidade & Benchmark Completo nos 4 Perfis (7,8 GB RAM + Intel UHD)**:
  - Remediados e testados na mesma etapa: sanitização de caracteres de controle e sufixos `(TM)`/`(R)` na leitura de GPU (`SEC-22`), trava anti-reentrância e tetos rígidos de VRAM em `RetainedBackdropCache` / `RadianceCascades2D` (`SEC-23`) e validação defensiva Schema v4 (`SEC-24`).
  - Higienização total de referências a marcas/produtos de terceiros em 100% do repositório e em todas as GitHub Releases (`v1.2.0`–`v1.5.5`), blindada por teste automatizado varrendo `docs/` e `src/`.
  - **204 / 204 testes aprovados** (`150 Domain + 15 Application + 39 Infrastructure`, 0 warnings, 0 vulnerabilidades NuGet).
  - Benchmark empírico 12s contínuos por perfil (host real 7,8 GB RAM + Intel UHD): `Baixo` = **`136,7 MB`** RAM / **`2,1 MB`** VRAM; `Auto → Médio` = **`139,6–140,5 MB`** RAM / **`3,9 MB`** VRAM; `Alto` = **`169,4 MB`** RAM / **`6,3 MB`** VRAM; `Ultra` = **`177,8 MB`** RAM / **`9,1 MB`** VRAM; `GC0 +0` em todos os perfis; executável portátil compactado = **`42,86 MB`**.

## [1.5.0] - 2026-12-05 (Programa v2.0 — Etapa 3 / Onda 2)

### Added & Improved
- **Mapa Panorâmico Interativo de Fases em Grafo (`IslandStageGraph` + `IslandMapScene` — ADR-0007)**:
  - Arquitetura em dois níveis: **Mapa 3D do Arquipélago (`WorldMapScene`) → Mapa Panorâmico da Ilha (`IslandMapScene`) → Sessão da Etapa (`SessionScene`) → Resultado (`ResultScene`) → Retorno animado ao Mapa da Ilha** com hasteamento de bandeirinha e desbloqueio animado de novas trilhas.
  - **35 fases curadas nas 5 ilhas brasileiras** (`7 Praia`, `8 Floresta`, `7 Arraial`, `7 Rio`, `6 Folclore`) modeladas como grafo acíclico dirigido $G_w = (V_w, E_w)$ com estações `Regular`, `Remediation` (pontes de reforço abertas automaticamente quando padrões de espelhamento/vozeamento/ordem silábica são detectados), `Bonus` (desvios dourados por estrelas) e `BossGate` (portão mestre que celebra o bioma e abre a próxima ilha).
  - Navegação fluida por clique ou teclado (`←`/`→` + `Enter`) com roteamento BFS de menor caminho e caminhada/salto em velocidade linear constante sobre curvas Bézier LUT por comprimento de arco (`CubicBezierPath2D`).
  - Persistência **Schema v3 retrocompatível** (`StageProgressRecord` com 0–3 estrelas, conclusões, acurácia e `LastStageByWorld`), com migração transparente de perfis v1/v2 e escopo adaptativo por estação no `SessionPlanner` e `LearningSessionService.StartStage`.
- **Cinemática Inversa Analítica 2-Bone IK & Multi-Junta FABRIK (`InverseKinematics2D` / `FabrikChain2D`)**:
  - Solvers $O(1)$ e iterativo (2–4 passadas) com **0 bytes/frame no GC**: a **Lalá** agora aponta fisicamente sua asa com centelha dourada na direção do alvo de dica ativo nos minijogos (`LivroMagico`, `Baloes`, `AreiaMagica`, via `MascotRenderer`), e os pés do avatar se apoiam organicamente nas trilhas do `IslandMapScene`.
- **Física Determinística XPBD 2D (4 Sub-passos × 1 Iteração — `XpbdSolver2D`)**:
  - Solver SoA zero-alloc com conformidade física $\tilde{\alpha} = \alpha / h^2$ alimentando as **bandeirinhas festivas do Arraial Junino**, as **pontes pênseis** entre ilhotas/margens e as **cordas elásticas dos balões** em `BaloesMiniGame`, reagindo ao vento e à passagem do cursor/avatar.
- **Navegação $O(1)$ por *Flow Fields* & *Spatial Hashing* (`FlowField2D`, `SpatialHashGrid2D`, `Morton2D`, `AmbientFaunaLayer`)**:
  - `FlowField2D` (`32×18`, ~6 KB fixos, 0 B/frame): fauna viva temática (borboletas, vaga-lumes, fagulhas juninas e libélulas) contorna automaticamente retângulos de leitura, cartões e painéis de texto, mantendo o ambiente vivo sem jamais obstruir letras para crianças com dislexia.
  - `SpatialHashGrid2D` (`512` buckets, sem ponteiros, 0 B/frame) + `Morton2D`: consultas de proximidade em $O(1)$ nos checkpoints de traçado da `AreiaMagicaMiniGame`.
- **Iluminação Global 2D Econômica (*Radiance Cascades 2D* — `RadianceCascades2D`)**:
  - Lightmap de 3 cascatas hierárquicas em `320×180` (**~0,23 MB de VRAM**, 0 B/frame no GC, shader GLSL 330 com penumbra suave de oclusores) iluminando a fogueira do Arraial, vaga-lumes do Folclore, estações ativas/bônus e páginas mágicas do `LivroMagico`, com degradação automática para glow analítico via `AdaptiveFramePacer.AllowRadianceCascades` e status `RC2D:ON/FB` no HUD `--perf`.
- **Qualidade, AppSec (`SEC-18`–`SEC-21`) & Benchmark Empírico (7,8 GB RAM + Intel UHD — Modo `Eco`)**:
  - **4 novos controles AppSec remediados e testados** em [docs/APPSEC_AUDIT_REPORT.md](docs/APPSEC_AUDIT_REPORT.md): guarda `float.IsFinite` anti-NaN nos uniforms GLSL de `RadianceCascades2D` (`SEC-18`), limite de raio/células anti-DoS e deduplicação exata de células em `SpatialHashGrid2D.QueryRadius` (`SEC-19`), sanitização defensiva de chaves duplicadas case-insensitive e clamping de `Stages`/`LastStageByWorld` no `JsonProfileRepository` (`SEC-20`) e verificação atômica de capacidade em `XpbdSolver2D.BuildPinnedChain` (`SEC-21`).
  - **184/184 testes automatizados aprovados** (`130 Domain + 15 Application + 39 Infrastructure`, 0 warnings, 0 vulnerabilidades NuGet).
  - Benchmark contínuo 15s em modo `Eco` (7,8 GB RAM + Intel UHD): RAM privada **`135,3–139,5 MB`** (abaixo da meta de `148 MB`), `CacheVRAM 0,5 MB`, `Managed 6,6 MB`, `GC0 +0`, `EWMA 8,0 ms` (`125 FPS`), executável portátil compactado em **`42,84 MB`**.

## [1.4.0] - 2026-12-05 (Programa v2.0 — Etapa 2 / Onda 1)

### Added & Improved
- **Núcleo DOD *Zero-Allocation*, Passo Fixo & Telemetria Preditiva (`AlphaKids.Domain.Simulation`)**:
  - `Fixed16`: aritmética de ponto fixo determinística **Q16.16** (`int32`) para trajetórias e reprodutibilidade bit-a-bit.
  - `FixedTimestepClock`: acumulador de passo fixo ($h_{\text{fix}} = 1/60\text{ s}$) com teto anti-espiral de 3 sub-passos e interpolação visual $\alpha \in [0, 1)$.
  - `SoAVisualWorld`: arena contígua *Structure of Arrays* (SoA) vetorizada via `Vector<float>` (SIMD) com remoção $O(1)$ *swap-and-pop* e **0 bytes/frame alocados no GC** (verificado por teste automatizado!), agora alimentando todo o `ParticleSystem`.
  - `InertialSpring1D` / `InertialSpring2D`: inercialização por molas criticamente amortecidas em forma fechada ($C^1$ em $O(1)$) aplicada às transições de expressão da **Lalá (`MascotRenderer`)** e às cartas táteis.
  - `AdaptiveFramePacer` + `PerfOverlayRenderer` (`--perf` / `F3`): controlador preditivo EWMA + P95 (0 B/frame no GC) com histerese em 4 degraus preventivos preservando 100% da tipografia Lexend, input e áudio.
- **Motor Gráfico Smooth 2D (GLSL 330 SDF) & Materiais BCF1 *Single-Biome Residency***:
  - `BiomeMaterialCodec` + `SingleBiomeAtlasManager`: pirâmides latentes compactas BCF1 (< 8 KB/bioma) com *Shared Decoder* `D=16` (`LeakyReLU(0.1)`, ZERO `exp()`, acelerado por SIMD `Vector4.Dot`) pré-decodificando apenas o bioma ativo durante a `LoadingTransitionScene` (descarga limpa do bioma anterior).
  - `ShaderLibrary`: 3 shaders GLSL 330 analíticos com fallback seguro — **`SdfCard`** (1 quad = 2 triângulos com anti-aliasing `fwidth`, sombra difusa multi-camada, textura de papel aquarela BCF1, moldura interna e brilho foil 3D), **`SdfOrganic`** (`smin` polinomial para nuvens e silhuetas orgânicas) e **`StorybookSurface`** (lavagem pictórica aquarelada em `WorldBackgrounds`).
  - `RetainedIllustrationCache`: cache retido em tiles GPU (`RenderTexture2D` LRU) para todos os 52 ícones de palavras, 24 figurinhas e 8 avatares via `IconLibrary`, reduzindo drasticamente retesselação por frame (98,7% cache hit rate medido; `CacheVRAM ≈ 0,9 MB`).
- **Sistema Avançado de Cartas Táteis 3D (`CardDeckRenderer`)**:
  - Cartas colecionáveis e de seleção com inclinação 3D guiada por `VariationalSpring2D`, brilho foil especular dinâmico, medalhões ilustrados com paralaxe 3D e tipografia Lexend nativa sempre nítida — integradas em `LivroMagicoMiniGame`, `StickerAlbumScene`, `SettingsScene`, `ProfileSelectScene` e `IntakeTriageScene`, além de upgrade SDF global em `Shapes.DrawCard` e `Widgets.Button`.
- **Qualidade, AppSec & Benchmark Empírico (7,8 GB RAM + Intel UHD — Modo `Eco`)**:
  - **Auditoria AppSec Etapa 2 (`SEC-11`–`SEC-17` em [docs/APPSEC_AUDIT_REPORT.md](docs/APPSEC_AUDIT_REPORT.md))**: validação anti-UNC/NTLM/symlinks/nomes reservados em `--screenshot` (`LaunchOptions`/`GameApp`), aritmética saturante Q16.16 em `Fixed16`, restauração garantida em `finally` no `RetainedIllustrationCache`, teto rígido $O(1)$ de memória no `CardDeckRenderer`, rejeição de `NaN`/`Infinity` e bounds-check em `SoAVisualWorld`/`InertialSpring`/`MascotRenderer`, teto `MaxTileDimension = 2048` no `BiomeMaterialCodec` e teardown determinístico em `try/finally` no `GameApp`.
  - **Saneamento de Documentação**: removidas todas as referências nominais a jogos/apps comerciais externos em toda a documentação e comentários de código, substituídas por especificações técnicas originais detalhadas (com teste automatizado de regressão).
  - **174/174 testes automatizados aprovados** (`123 Domain + 14 Application + 37 Infrastructure`, 0 warnings), incluindo testes estritos de **0 bytes alocados no GC** e suíte de regressão AppSec.
  - RAM Privada medida em execução real `Eco`: **`118,3 MB`** (*Livro Mágico*) e **`131,8 MB`** (*Mapa 3D*), com executável portátil compactado em **`42,81 MB`**.

## [1.3.0] - 2026-12-05 (Programa v2.0 — Etapa 1)

### Added & Improved
- **Arquitetura & Engenharia v2.0 (Plano em 6 Etapas em Cascata)**:
  - Plano Diretor completo ([docs/V2_MASTER_PLAN.md](docs/V2_MASTER_PLAN.md)), Monografia Científica de Baixo Nível nos 5 Pilares para 8 GB UMA / iGPU ([docs/STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](docs/STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md) — 16 técnicas em 4 Ondas de Experimentação), Síntese Científica dos 5 artigos gráficos/físicos ([docs/RESEARCH_SYNTHESIS_GRAPHICS_PHYSICS.md](docs/RESEARCH_SYNTHESIS_GRAPHICS_PHYSICS.md)), Especificação Matemática e de Sistemas ([docs/MATH_AND_SYSTEMS_SPEC.md](docs/MATH_AND_SYSTEMS_SPEC.md)) e ADRs `0004`–`0010`.
- **Motor de Vozes Naturais 3-Perfis (pt-BR) + Controle de Narração ON/OFF**:
  - Fim do áudio arrastado: novo backend **WinRT OneCore (`WinRtOneCoreSpeechBackend`)** desbloqueando vozes pt-BR masculina e feminina (`Microsoft Maria`, `Microsoft Daniel` e vozes Naturais do Windows 11) + fallback SAPI5 com cadência fluida calibrada (`Suave 0.96×`, `Natural 1.15×`, `Dinâmica 1.32×`).
  - **3 Personas Jovens e Fluidas**: **Lalá (Jovem Alegre)**, **Lucas (Amigo Curioso)** e **Bia (Contadora Fluida)** selecionáveis em `SettingsScene` com prévia ao vivo e troca rápida no menu.
  - **Escultura Vocal DSP (`VoiceProsodyDsp`) + Cache LRU**: corte automático de silêncio morto nas pontas (250–450 ms removidos), EQ biquad IIR juvenil de presença/clareza fonêmica, normalizador RMS com limitador suave `tanh` e player assíncrono `WinMmWavePlayer` com cancelamento instantâneo.
  - **Opção de Desligar Narração (`NarrationEnabled`)**: toggle destacado em Configurações + botões rápidos `Voz: ON/OFF` no Menu, Mapa 3D e Sessões + ícone mudo visual nos botões de alto-falante (persistido por perfil com migração automática de schema v1 → v2).
- **Núcleo Matemático-Físico Desacoplado (`AlphaKids.Domain.Simulation`)**:
  - Integradores variacionais estáveis a 20–144 Hz (`VariationalSpring1D/2D`, `VariationalBody3D` com quatérnios unitários e contato suave parametrizado por $\kappa$), curvas `CubicBezierPath2D` com tabela LUT de comprimento de arco e `DecoupledDynamicsWorld` (base em cascata para as Etapas 2, 3 e 4).
  - Seletor de **Qualidade Gráfica LOD** (`Automático` / `Eco (Leve)` / `Alta`) preparado em `ProfileSettings` e `SettingsScene`.
- **Auditoria AppSec & Otimização para Benchmarks 8 GB RAM / Vídeo Integrado**:
  - Relatório completo de segurança ([docs/APPSEC_AUDIT_REPORT.md](docs/APPSEC_AUDIT_REPORT.md)) com 10 controles endurecidos: serialização atômica de handles nativos em `WinMmWavePlayer` + pinning `System32`, CSP estrito (`default-src 'none'`) + containment + proteção contra nomes reservados Windows em `HtmlReportExporter`, validação estrita de `.html` local em `TryOpenInBrowser`, proteção contra overflow CWE-190 no parser WAV, remoção de caracteres de controle XML no SSML, limites de tamanho/profundidade/symlink nos repositórios JSON, `TryParse` defensivo em `LaunchOptions`, remoção de `<AllowUnsafeBlocks>`, `permissions: contents: read` no CI e eliminação de I/O de disco a 60 FPS em `WelcomeOnboardingScene`.
  - Auditoria de orçamento de hardware ([docs/PERFORMANCE_BENCHMARK_8GB_IGPU.md](docs/PERFORMANCE_BENCHMARK_8GB_IGPU.md)) e detecção automática (`HardwareTierAdvisor` + `HardwareProfileDetector` + `VirtualScreen.RenderScale` dinâmico `1.0×` sem `MSAA 4×` em PCs de 8 GB / vídeo integrado, cache de voz limitado a 6 MB, e revisão das Etapas 2–6 para ≤ 6 ms GPU / ≤ 170 MB RAM base / ≤ 480 MB pico com Gemma 3 270M sob demanda).
- **Saneamento Pedagógico**:
  - Removidas todas as citações nominais a autores específicos nas telas de carregamento, triagem e documentação, preservando integralmente os 42 conhecimentos científicos, históricos e afetivos (com teste de regressão automatizado).

## [1.2.0] - 2026-12-05

### Added & Improved
- **Identidade Visual Nível Estúdio & Logo ALPHA KIDS**:
  - Nova logo animada 3D em blocos/adesivos tropicais (`BrandLogoRenderer`) com livrinho mágico aberto, estrelas cintilantes, tipografia **Fredoka** (OFL) para títulos/display combinada à **Lexend** (OFL) para leitura acessível.
  - Botões 3D táteis com profundidade física e base em relevo elevado em todo o jogo (`Widgets.Button` e `Widgets.CircleButton`).
  - Selo vetorial discreto da **Léxikognos** no rodapé (`BrandFooter`) e ícone oficial multi-resolução `AlphaKids.ico` para a janela e o executável Windows.
- **Menu Inicial Cinematográfico & Elenco Brasileiro**:
  - Menu vivo em `SplashScene` com jangada/barquinho à vela, Pipoca (boto-cor-de-rosa), borboletas Morpho, bloquinhos de letras flutuantes, **Lalá** interativa (clique para comemorar!), **Tico Tucano** e **Caju Sapinho**.
  - Modal **Sobre & Apoiar** integrado ao menu com informações da **Lexikognos Apoio A Educacao LTDA (CNPJ 68.352.391/0001-47)**, botão **Copiar Chave Pix** e acesso rápido aos Termos Legais.
- **Auditoria, Empacotamento & Publicação**:
  - Auditoria de fluxos, acessibilidade por teclado (`Tab`/`Enter`/`Esc`), zero vazamento de cliques/recursos e build independente (`win-x64` self-contained).
  - Licença de uso educacional (`LICENSE`), política de segurança infantil (`SECURITY.md`), `.github/FUNDING.yml` (Sponsor + Pix) e Release oficial no GitHub.

## [1.1.0] - 2026-12-05

### Added
- **Aparato Legal & Marca Léxikognos**:
  - Tela obrigatória de primeiro acesso (`LegalTermsScene`) com Termo de Autorização de Direitos de Reprodução, Propriedade Intelectual (LDA 9.610/1998 e Lei de Software 9.609/1998), Licença Educacional e Privacidade Infantil (LGPD Art. 14 / ECA) vinculado à **Lexikognos Apoio A Educacao LTDA (CNPJ 68.352.391/0001-47)**, persistido atomicamente em `legal_consent.json` e consultável a qualquer momento no Painel do Educador.
  - Assinatura discreta `"Desenvolvido por Léxikognos"` no rodapé das telas principais e dos relatórios HTML exportados.
- **Tela Inicial Intuitiva & Autorização Parental (`WelcomeOnboardingScene`)**:
  - Identificação imediata de quem acessa: *Sou Criança*, *Sou Responsável* ou *Sou Professor(a)*.
  - No fluxo infantil, solicita data de nascimento da criança (com cálculo automático de idade) e exige autorização de responsável legal maior de 18 anos com data de nascimento e campo digitável de grau de parentesco (LGPD Art. 14).
- **Sistema de Triagem Inteligente & Customização (`IntakeTriageEngine` & `IntakeTriageScene`)**:
  - Questionário inicial de 7 perguntas de múltipla escolha que calcula o perfil cognitivo-pedagógico em 5 eixos (Consciência Fonológica, Decodificação, Fôlego de Atenção, Risco de Espelhamento e Risco Auditivo/Fonológico).
  - Customiza automaticamente apresentação (`LetterCase`, sílabas coloridas, velocidade da voz, tamanho da sessão), tipos de minijogos priorizados no `SessionPlanner`, ilha recomendada e orientações *"Por Onde Começar"*.
- **Telas de Carregamento Neurocientíficas (`LoadingTransitionScene` & `NeuroLiteracyInsights`)**:
  - Animações temáticas da Lalá voando com rastro mágico e 42 cartões curados sobre neurociência da leitura, ciência da aprendizagem, afetividade na alfabetização, história da leitura, dislexia e dicas práticas, estruturados com neuromarketing ético (*Hook de Curiosidade → Evidência → Ponte Alpha Kids*).

## [1.0.0] - 2026-12-05

### Added
- **Clean Architecture (.NET 9 / C#)**: `AlphaKids.Domain`, `AlphaKids.Application`, `AlphaKids.Infrastructure`, `AlphaKids.Game`, plus automated xUnit test suites across Domain, Application, and Infrastructure.
- **Brazilian Portuguese Structured Literacy Curriculum**:
  - 306 syllabified pt-BR words in `Lexicon` covering all 52 illustrated `ArtKeys.Words`, 60 rhyme groups, 25 voiceless/voiced minimal pairs, 22 phonics key-word cues, 17 consonant syllable families, and 30 Brazilian comprehension sentences.
  - 57 ordered curriculum skills across 5 Brazilian cultural worlds (*Praia das Vogais*, *Floresta Amazônica*, *Arraial Junino*, *Rio dos Botos*, *Sítio do Folclore*).
- **Intelligent Adaptive Assessment Engine (0 → Literate)**:
  - Adaptive 6-tier placement staircase (*Aventura de Boas-Vindas*) mapping children from `PreSilabico` (0) through `Fluente` (5).
  - Bayesian Knowledge Tracing (BKT), ZPD Difficulty Controller (70–85 % target success), Leitner 5-box spaced repetition, dyslexia-specific Error Pattern Analyzer (*Espelhamento*, *SurdaSonora*, *Vogais*, *OrdemSilabas*, *Digrafos*), Reading Level Estimator, and Session Planner.
- **Dyslexia-Friendly Presentation & Accessibility**:
  - Bundled OFL **Lexend** typography with full pt-BR glyph coverage, +8 % letter spacing, cream `#FBF5E6` surface, uppercase *letra bastão* default (lowercase educator toggle), alternating blue/red syllable colouring, pt-BR Windows SAPI speech synthesis with 🔊 replay everywhere, zero punitive timers, and 3-step encouraging scaffolding.
- **2D & 3D Animated Game Experience (Raylib-cs)**:
  - Interactive 3D Brazilian archipelago map (`BrazilianMap3D`) and animated 3D treasure chest (`TreasureChest3D`).
  - Animated **Lalá, a arara-azul** macaw mascot (6 expressive moods), 84 procedural vector illustrations (52 words, 8 avatars, 24 Brazilian stickers), and 5 animated world backgrounds.
  - All 9 animated minigames: *Balões da Lalá*, *Pomar do Cajueiro*, *Trem das Sílabas*, *Sapo da Lagoa*, *Tambor do Boi-Bumbá*, *Lagoa Espelhada*, *Pescaria Junina*, *Livro Mágico*, and *Areia Mágica* (with 26 A–Z stroke guides).
  - Procedural PCM audio: 11 gentle SFX + soothing C-major pentatonic background music.
- **Progress, Rewards & Educator Tools**:
  - Atomic JSON local profile persistence with corrupted-file quarantine.
  - Stars, 24-sticker Brazilian album (*Álbum de Figurinhas*) with spoken fun facts, level-up badges, and island unlock animations.
  - Parental-gated *Painel do Educador*, per-child *Configurações*, and self-contained printable HTML5 report exporter.
