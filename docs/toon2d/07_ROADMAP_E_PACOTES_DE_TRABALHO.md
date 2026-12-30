# 07 — Roadmap e Pacotes de Trabalho

> **Donos:** PO (A) e Tech Lead (R) · **Modelo de pacote:** `.github/ISSUE_TEMPLATE/toon2d_work_package.md`
> · **Gates:** [08](08_GATES_DE_QUALIDADE_E_DOD.md)

## 1. Como ler este roadmap

Um **pacote** (`TA-nn` na Fase A, `TB-nn` na Fase B) é a menor unidade auditável do programa: cabe em até duas
semanas, gera um PR principal, tem entregáveis e critérios de aceite fechados antes de começar e termina com
evidências anexadas (capturas, testes, relatório de benchmark).

**Tamanhos:** **P** ≤ 3 dias · **M** ≤ 1 semana · **G** ≤ 2 semanas. Pacote que não cabe em G é dividido.

Cada pacote abaixo traz: objetivo · entradas (pranchas e pacotes) · entregáveis · aceite · tamanho.

## 2. Marcos

| Marco | Nome | Pacotes | Saída verificável |
|-------|------|---------|-------------------|
| **A0** | Fundação | TA-00…TA-06 | Laboratório com arte real, palco em camadas e benchmark por tier |
| **A1** | Casca do jogo | TA-07…TA-12 | Todas as telas fora das lições no visual Toon (padrão desde `TA-23`) |
| **A2** | Elenco animado | TA-13…TA-15 | Protagonistas e anfitriões animados em flipbook |
| **A3** | Lições | TA-16…TA-22 | Os 15 minijogos repaginados, áudio sincronizado e vinhetas dos chefes |
| **A4** | Lançamento da repaginação | TA-23, TA-24 | Visual Toon como padrão; testes com usuários; versão pública |
| **B0** | História e mapa | TB-01, TB-02 | Roteiro aprovado e mapa de fases navegável |
| **B1** | Plataforma — fatia vertical | TB-03…TB-08 | Ilha 1 jogável em plataforma (fases 1-A a 1-C) |
| **B2** | Chefes e ilhas 2–5 | TB-09, TB-10 | Campanha das ilhas 1–5, com as fases do chefão (1-D a 5-D) |
| **B3** | Final | TB-11 | Ilha 6 e desfecho |

```mermaid
flowchart LR
    TA00[TA-00 pranchas ✅] --> TA02
    TA01[TA-01 fundação ✅] --> TA02[TA-02 atlas e flipbook ✅]
    TA01 --> TA04[TA-04 Zona A cartum ✅]
    TA02 --> TA03[TA-03 kit de UI final ✅]
    TA02 --> TA05[TA-05 palco em camadas ✅]
    TA05 --> TA06[TA-06 benchmark ✅]
    TA02 --> TA13[TA-13 protagonistas I ✅]
    TA13 --> TA14[TA-14 protagonistas II ✅]
    TA13 --> TA15[TA-15 anfitriões ✅]
    TA03 --> A1[TA-07…TA-12 casca ✅]
    TA05 --> A1
    TA04 --> TA16[TA-16 moldura da lição ✅]
    A1 --> TA16
    TA16 --> LOTES[TA-17…TA-20 15 minijogos ✅]
    TA15 --> TA22[TA-22 chefes pós-v1.0 ⏸️]
    LOTES --> TA23[TA-23 virada padrão ✅]
    TA22 -.-> TA24
    TA23 --> TA24[TA-24 validação e v1.0 ⏳]
    TA24 --> B[Fase B pós-v1.0]
```

**Linha do tempo indicativa** (equipe de 2 desenvolvedores, 1 ilustrador(a), 1 animador(a), 1 artista técnico(a);
sprints de 2 semanas): A0 ≈ 3 sprints · A1 ≈ 3 sprints (em paralelo com A2 na arte) · A2 ≈ 3 sprints · A3 ≈ 4
sprints · A4 ≈ 2 sprints → **Fase A em cerca de 6 meses**. Recalibrar ao fim de A0 com a velocidade real.

## 3. Pacotes da Fase A

### Marco A0 — Fundação

**TA-00 — Higiene das pranchas** · P · ✅ **entregue**
* Objetivo: eliminar a divergência entre extensão e formato real das pranchas (DEC-02).
* Entradas: [06 §2](06_PIPELINE_DE_ASSETS.md#2-higiene-das-pranchas).
* Entregáveis: substituição das antigas pranchas WebP por JPEG reais em alta resolução; `ToonBoardRegistry` e
  `ToonCastCatalog` reconciliados (`89` pranchas canônicas sem duplicatas `prancha_B*`, incluindo `PR-PAISAGEM-1…6`,
  `PR-C6-INIMIGOS`, os modelos repaginados de Configurações/Mapa/Mapas Internos/Prêmio/Educador e `PR-F6A`/`PR-F6B`,
  fechando também a DEC-05; pasta `docs/toons/` mantida apenas localmente em `.gitignore`);
  teste exigindo `IsMislabeled == false` em todas as pranchas.
* Aceite: teste de repositório verde com zero pranchas com extensão divergente.

**TA-01 — Fundação Toon** · G · ✅ **entregue**
* Domínio: `ToonCastCatalog`, `ToonBoardRegistry` + `ToonImageSignature`, `ToonPaletteTokens`,
  `ToonRenderProfiles`, `CartoonMotion`, `ToonAssetManifest` + validador.
* Jogo: `ToonPalette`, `ToonShapes`, `ToonUiKit`, `IrisTransition`, laboratório `toon_lab` (3 abas), flag `--toon`
  com íris no `SceneManager`.
* Arte: manifesto inicial com 79 assets; Bíblia de Arte; documentação do programa; ADRs 0023–0027.
* Testes: 53 de domínio + 15 de jogo (headless).
* Evidências: [kit de UI](../screenshots/toon2d/ta01_kit_ui.png) · [movimento](../screenshots/toon2d/ta01_movimento.png)
  · [paleta e tiers](../screenshots/toon2d/ta01_paleta_tiers.png) · [íris](../screenshots/toon2d/ta01_iris.png)

**TA-02 — Atlas, flipbook e sockets** · G · ✅ **entregue**
* Objetivo: tocar arte real com fallback procedural.
* Entradas: TA-01; DEC-07 (**Aceita** no ADR-0029).
* Entregáveis: `ToonAtlas` (escolha de escala por tier, regiões, pivôs, sockets), `FlipbookClip`, `FlipbookPlayer`,
  `SocketRig`, empacotador `tools/AlphaKids.AtlasPacker` (`pack` e `validate --deep`), gerador procedural de exemplo
  `tools/AlphaKids.ArtBake`, atlas `toon_lab` e aba **4. Atlas** (`--scene toon_lab_atlas`).
* Aceite: 0 B alocados por quadro ao tocar flipbooks; descarregamento sem vazamento; asset ausente cai no
  placeholder; testes de seleção de escala, empacotamento determinístico e leitura de regiões.
* Evidências: [aba 4 — atlas](../screenshots/toon2d/ta02_atlas.png)

**TA-03 — Kit de UI final (PR-G3)** · M
* Objetivo: trocar os placeholders procedurais do kit por arte final, mantendo a API do `ToonUiKit`.
* Entradas: PR-G3; TA-02; DEC-08.
* Entregáveis: assets `ui_*` em `final` (9-slice onde couber); fonte display só no logotipo.
* Aceite: captura do laboratório lado a lado com PR-G3 aprovada pela DA; contrastes do [01 §3.2](01_BIBLIA_DE_ARTE_TOON2D.md#32-regras-de-uso) mantidos.

**TA-04 — Zona A cartum** · M · ✅ **entregue**
* Objetivo: componentes de leitura no novo visual sem tocar nas invariantes.
* Entradas: TA-01; [01 §10](01_BIBLIA_DE_ARTE_TOON2D.md#10-zona-a--invariantes-de-leitura).
* Entregáveis: `ToonZoneA` (`WordCard`, `SentenceCard` com moldura de madeira por fora e `#FBF5E6` por dentro),
  `SpeechBalloon` com quebra à esquerda e sílabas alternadas, e pílula de legenda sincronizada WCAG AAA no estilo do
  kit em `SubtitleOverlayRenderer` sob `--toon`.
* Aceite: testes de invariantes (`StageTA04ToonZoneATests`: cores, contraste AAA, pisos tipográficos, entrelinha ≥ 1,5,
  isolamento contra pós-processo `Pass 3.5` e alvos infantis ≥ 96 px).

**TA-05 — Palco em camadas, papel e pós-processo** · G
* Objetivo: `ToonStage` com parallax, câmera 2D e cosméticos por tier dentro do `RenderPassGraph`.
* Entradas: TA-02; [02 §4](02_ARQUITETURA_TOON2D.md#4-pipeline-de-renderização); DEC-06.
* Entregáveis: `ToonStage`, `ParallaxBackdrop`, textura de papel (Pass 1), grão e vinheta (Pass 3.5), perfil
  efetivo nos serviços, preferência de conforto persistida (configurações schema v7), ADR-0022 registrado.
* Aceite: Zona A comprovadamente fora do pós-processo; conforto desliga tremor, fervura, grão e vinheta.

**TA-06 — Benchmark de tiers** · M
* Objetivo: medir e calibrar a matriz de tiers.
* Entradas: TA-05; [03 §7](03_MATRIZ_DE_TIERS_E_BENCHMARK.md#7-protocolo-de-benchmark).
* Entregáveis: cenas `toon_bench_*`, coleta de métricas, relatórios das máquinas H0–H3, comparação perceptual de
  capturas, emenda ao ADR-0026.
* Aceite: metas de [03 §8](03_MATRIZ_DE_TIERS_E_BENCHMARK.md#8-critérios-de-aceite-por-tier-metas-iniciais)
  atingidas (ou revisadas com justificativa).

### Marco A1 — Casca do jogo

**TA-07 — Tela inicial** · M — `SplashScene`: palco com cortina, logotipo, elenco em idle, abertura em íris, botão
"Jogar". Entradas: PR-ELENCO, PR-G3, TA-03, TA-05. Aceite: [04 §2](04_UX_UI_ESPECIFICACAO.md#2-inventário-de-telas-e-tratamento-toon) item 1.

**TA-08 — Transições, carregamento e VFX globais** · M — íris como padrão do modo Toon, `ToonVfx` (estrelas,
confete, poeira, brilho), `LoadingTransitionScene`. Entradas: PR-G2, TA-05. Aceite: nenhum efeito pisca mais de
3 vezes por segundo; partículas dentro do limite do tier.

**TA-09 — Perfis, boas-vindas, termos e portão parental** · M — cinco cenas. Entradas: PR-G3, TA-03, TA-04.
Aceite: navegação sem leitura; testes headless existentes verdes.

**TA-10 — Arquipélago 2D** · G — `WorldMapScene` com ilhas em diorama 2D, parallax PR-PLX-1…6, Lalá voando entre
ilhas, ilhas bloqueadas. Entradas: PR-PLX-1…6, TA-05, TA-14 (placeholder aceito). Aceite: T0 dentro do orçamento;
tokens `bg.ilhaN.*` registrados.

**TA-11 — Mapas de fases das ilhas** · G — `IslandMapScene` nas cinco ilhas (e silhueta da sexta) sobre os kits
PR-B1…B6: nós, caminho pontilhado, estrelas, cadeados e portão do chefe. Entradas: TA-10. Aceite: mesmos
desbloqueios do `IslandStageGraph`.

**TA-12 — Configurações, álbum, triagem e painel do educador** · M — variante sóbria nas áreas adultas; seletor
de tier com prévia; modo conforto. Entradas: TA-03, TA-05. Aceite: [04 §10](04_UX_UI_ESPECIFICACAO.md#10-áreas-adultas).

### Marco A2 — Elenco animado

**TA-13 — Protagonistas I** · G — idle, seis expressões e visemas de Lalá, Lucas, Bia e Tico. Entradas:
PR-ELENCO, PR-RIG-*, PR-SPR-ELENCO, TA-02. Aceite: lip-sync existente dirigindo o socket `mouth`; assets em
`review` ou `final`.

**TA-14 — Protagonistas II** · G — celebrar, caminhar e voar (Lalá). Entradas: TA-13. Aceite: timing conforme
guias de animação.

**TA-15 — Anfitriões das ilhas** · G — Caju Sapo, Dona Capivara, Pipoca, Saci, Boi Estrela (idle, fala,
expressões); paletas medidas (DEC-03). Entradas: PR-ANF, TA-13.

### Marco A3 — Lições

**TA-16 — Moldura da lição e resultado** · G — `SessionScene`, `PlacementScene` e `ResultScene` conforme
[05 §2](05_LICOES_REDESENHADAS.md#2-moldura-comum-da-lição). Entradas: TA-04, TA-08. Aceite: dica em três níveis;
nenhum cronômetro; testes headless verdes.

**TA-17 — Lote 1 de minijogos (Ilha 1)** · G — Balões, Sapo da Lagoa, Tambor do Boi-Bumbá, Fábrica de Sons,
Areia Mágica. Entradas: TA-16, prancha do lote (DEC-09).

**TA-18 — Lote 2** · G — Pomar do Cajueiro, Lagoa Espelhada, Ponte das Sílabas.

**TA-19 — Lote 3** · G — Trem das Sílabas, Pescaria Junina, Memória da Floresta.

**TA-20 — Lote 4** · G — Livro Mágico, Adivinha do Saci, Trem das Frases, Escada Mágica.

Aceite dos lotes: checklist de [05 §5](05_LICOES_REDESENHADAS.md#5-lotes-e-critérios-de-aceite).

**TA-21 — Áudio cartum sincronizado** · M — sons disparados no desenho de contato; volumes abaixo da voz.
Entradas: TA-08, TA-13.

**TA-22 — Vinhetas dos chefes no portão** · M — idle/fala dos cinco chefes e do Barão; vinheta cômica do
`BossLoreCatalog` ao vencer cada ilha (sem combate na Fase A). Entradas: PR-CHF, PR-SPR-CHF, TA-11, TA-15.

### Marco A4 — Lançamento da repaginação

**TA-23 — Virada** · M · ✅ **encerrado (`v0.4.0-alpha.6`)** — visual Toon 2D consolidado como caminho único padrão após o ciclo transitório de `--classic` em `alpha.5` (`--classic` aposentado e ignorado silenciosamente em `LaunchOptions.Parse`); `Map3D/` restrito ao fallback vetorial em clones sem arte privada (piloto 3D mantido apenas como rota diagnóstica no Painel do Educador). Aceite: suíte completa verde; nenhuma cena de produto sem desenho Toon.

**TA-24 — Polimento, certificação de acessibilidade, soak test e validação com usuários** · G · 🟡 **certificação técnica entregue em `v0.4.0-alpha.6`; validação empírica de campo pendente para `v1.0`** — auditoria técnica completa de acessibilidade (alvos táteis infantis `>= 96×64 px`, 4 estados visuais, navegação por teclado `KeyboardFocusNav` 0 B/quadro, simulação matemática de daltonismo `Protanopia`/`Deuteranopia`/`Tritanopia`, segurança fotossensível `<= 3 Hz`), cobertura `52/52` dos pictogramas do léxico e Soak Test determinístico (`>= 240` transições) concluídos; resta teste empírico de apelo com crianças/educadores (meta média ≥ 4,2 na escala de carinhas) e kit de imprensa para a publicação `v1.0` (DEC-04).

## 4. Pacotes da Fase B (planejados)

| Pacote | Tamanho | Objetivo | Entradas |
|--------|---------|----------|----------|
| **TB-01** Bíblia narrativa e roteiro | M | Arco das seis ilhas, falas, papel de cada vilão; fecha DEC-01 | Lore existente, pranchas de fase |
| **TB-02** Mapa de fases em vista superior | G | Caminhos, fases secretas e saídas alternativas; implementa `IStoryUnlockPolicy` | TA-11, TB-01 |
| **TB-03** Motor de plataforma 2D | G | Personagem determinístico em passo fixo (ADR-0009), *coyote time*, buffer de pulo, blocos de 32 px, câmera; **modo assistido** (flutuar em bolha ao cair, sem "fim de jogo"); implementa `IPlatformerLauncher` | Medidas de `ToonCastCatalog` |
| **TB-04** Tilesets e editor de fases | G | Kits PR-B1…B6 e PR-G1; formato JSON de fase (160 × 24 blocos; 96 × 24 na fase do chefão) com validador | TB-03 |
| **TB-05** Animação de plataforma | G | Correr, pular, cair, planar/voar (Lalá) | TA-14 |
| **TB-06** Inimigos e capangas | G | Inimigos comuns e projéteis (`PR-C1…C6-INIMIGOS`, `PR-G2`), capangas (PR-CAP, PR-SPR-CAP) com padrões legíveis | TB-03 |
| **TB-07** Checkpoints, coletáveis e portões de leitura | M | A leitura abre caminhos; portões **nunca** cronometrados | TB-03, TA-16 |
| **TB-08** Fatia vertical da Ilha 1 | G | Fases 1-A, 1-B e 1-C; implementa `IPlatformerStageCatalog` | TB-03…TB-07 |
| **TB-09** Chefes vencidos por leitura | G | Padrões de chefe intercalados com momentos de leitura, sem reflexo cronometrado; fase 1-D, a primeira de chefão ([ADR-0032](../adr/0032-four-phases-per-island-and-difficulty-ruler.md)) | PR-CHF, PR-SPR-CHF, prancha da 1-D (a desenhar), TB-08 |
| **TB-10** Ilhas 2 a 5 | 4 × G | Dezesseis fases em lotes de quatro (A, B, C e D) | TB-08, TB-09, pranchas das fases D (a desenhar) |
| **TB-11** Ilha 6 e final | G | Fases 6-A, 6-B, com o Robô-Cofre, e 6-C (`PR-F6A`, `PR-F6B`, `PR-F6C`); fase 6-D, com Barão Aurélio e Cofre-Aranha | PR-CHF-FINAL, PR-F6A…F6C, prancha da 6-D e PR-RIG-SUB6 (a desenhar) |

Regra da Fase B herdada da Fase A: **a leitura nunca tem relógio.** Desafios de plataforma têm modo assistido e
nunca bloqueiam o progresso de leitura.

## 5. Cadência

* **Planejamento do sprint:** só entram pacotes *Ready* ([08 §1](08_GATES_DE_QUALIDADE_E_DOD.md#1-definition-of-ready)).
* **Revisão de arte semanal:** prancha e captura lado a lado, por tier.
* **Demonstração quinzenal:** build jogável no visual Toon 2D padrão (com fallback vetorial automático em clones públicos sem arte privada).
* **Retrospectiva por marco** e revisão deste roadmap (tamanhos, ordem, riscos).

## 6. Estado atual (`v0.4.0-alpha.6` — Estágio Alpha)

| Pacote | Estado |
|--------|--------|
| **TA-00** | ✅ Entregue (`89` pranchas canônicas verificadas em `.gitignore`, `IsMislabeled == false`; DEC-02 e DEC-05 fechadas) |
| **TA-01** | ✅ Entregue (fundação Toon, laboratório, documentação, ADRs) |
| **TA-02** | ✅ Entregue (atlas mestra única `2x`, flipbook, sockets, `AtlasPacker`, `ArtBake`) |
| **TA-03** | ✅ Entregue (`ui_universal` em 9-slice, 4 estados unificados `Idle/Hover/Pressed/Disabled`, logotipo madeira/corda e fallback vetorial) |
| **TA-04** | ✅ Entregue (`ToonZoneA`, contraste WCAG AA/AAA com `#1A66CC` `5,06:1`, balões, legendas ancoradas sem colisão e alvos táteis infantis ergonômicos) |
| **TA-05** | ✅ Entregue (`ToonStage` 12 faixas, parallax das ilhas, papel pergaminho e vinheta fora da Zona A, desligados no `Baixo` e no Conforto Visual) |
| **TA-06** | ✅ Entregue (`--bench-json` mede quadros reais nos 4 perfis; `--bench-headless` mantém a auditoria determinística de VRAM e de comandos). Na medição de 29/12/2026 (Intel UHD, 8 GB) as metas de quadro passam até o perfil recomendado (`Médio`) e no `Alto`, o `Muito Alto` oscila em torno da meta de 12 ms (p95 de 9,5 a 13,1 ms entre rodadas) e o teto de RAM não é cumprido em `Baixo`, `Médio` e `Alto` |
| **TA-07…TA-12** | ✅ Entregue (casca 100 % ilustrada: Splash, Transições/Íris/Loading com 42 cartões, Perfis com 8 avatares, Boas-Vindas, Termos LGPD, Triagem, Arquipélago, Mapas Internos Ilhas 1–5, Álbum 48 figurinhas, Configurações com botão de Conforto Visual e Painel do Educador + navegação por teclado `KeyboardFocusNav`) |
| **TA-13…TA-15** | ✅ Entregue (`9` rigs animados truecolor: Lalá, Lucas, Bia, Tico + Caju, Dona Capivara, Pipoca, Saci sem cachimbo e Boi-Bumbá) |
| **TA-16…TA-20** | ✅ Entregue (moldura da lição, `ResultScene` com baú 2D e figurinha real ilustrada, `15/15` minijogos 100 % pintados e cobertura **`52/52` (`100 %`)** dos pictogramas do léxico em `lexicon_icons`) |
| **TA-21** | 🟡 Parcial (manifesto ISO de 1.151 clipes validado e gatilhos sincronizados prontos; gravação/masterização final de voz fora do escopo visual) |
| **TA-22** | ⏸️ Reservado pós-`v1.0` (acervos de Chefes das Ilhas 1–6 catalogados em reserva estrita pós-`v1.0`) |
| **TA-23** | ✅ Encerrado (`v0.4.0-alpha.6`: visual Toon 2D e `IrisTransition` com Conforto Visual como caminho único padrão; `--classic` aposentado; `Map3D/` apenas no fallback vetorial e piloto diagnóstico) |
| **TA-24** | 🟡 Certificação técnica concluída em `v0.4.0-alpha.6` (tátil, teclado, CVD `Protanopia`/`Deuteranopia`/`Tritanopia`, `<= 3 Hz`, Soak Test `>= 240` transições); resta validação empírica com crianças/educadores para `v1.0` |
| **TB-01…TB-11** | ⏸️ Planejados para Fase B pós-`v1.0` (jogos eletrônicos de plataforma) |
