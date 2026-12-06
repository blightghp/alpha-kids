# Changelog

All notable changes to **Alpha Kids** follow [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and Semantic Versioning.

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
