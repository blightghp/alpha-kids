# 02 — Arquitetura Toon 2D

> **Dono:** Tech Lead · **ADRs relacionados:** [0023](../adr/0023-toon-2d-art-direction.md) (direção de arte),
> [0024](../adr/0024-flipbook-first-animation-on-twos.md) (animação), [0025](../adr/0025-board-registry-and-asset-manifest.md)
> (pranchas e manifesto), [0026](../adr/0026-toon-render-tiers-downshift-and-comfort.md) (tiers),
> [0027](../adr/0027-strangler-migration-behind-toon-flag.md) (migração estranguladora)

## 1. Ponto de partida (`v3.0.0`)

### 1.1 Inventário da camada de apresentação

| Módulo (`src/AlphaKids.Game/`) | Arquivos | Linhas | Linguagem visual atual | Destino na repaginação |
|--------------------------------|---------:|-------:|------------------------|------------------------|
| `Art/` | 11 | 6 030 | Vetor procedural (elenco, ícones, fundos de mundo, logo) | Vira **fallback/placeholder**; flipbooks assumem o elenco (TA-13…15) |
| `Rendering/` | 19 | 5 612 | Grafo de passes, FSR/TAA 3D, RC 2D, caches retidos, texto | **Reaproveitado**: passes 1, 3, 3.5, 4 e 5; FSR/TAA ficam inativos no modo Toon |
| `Map3D/` | 6 | 2 982 | Arquipélago e ilhas em 3D toon | **Congelado** e substituído por dioramas 2D (TA-10/TA-11); removido do caminho padrão na TA-23 |
| `MiniGames/` | 17 | 8 662 | Cartas SDF, vetores, partículas | Lógica mantida; desenho reescrito por lotes (TA-17…20) |
| `Scenes/` | 20 | 8 463 | Painéis creme + vetores | Lógica mantida; desenho migrado cena a cena (TA-07…12, TA-16) |
| `Animation/` | 3 | 370 | Easing, partículas, timeline | Reaproveitado; ganha runtime de flipbook (TA-02) |
| `Audio/` | 3 | 868 | Voz multi-persona, SFX, trilha | Reaproveitado; ganha sincronia de SFX com desenho (TA-21) |
| `Core/`, `UI/`, `Debug/` | 11 | 2 945 | Loop, cenas, entrada headless, overlays | Reaproveitado (flag `--toon`, íris já integradas) |
| **`Toon/` (novo, TA-01)** | 4 | 552 | Kit de UI procedural, formas de tinta, íris, paleta | Base de toda a repaginação |

### 1.2 O que não muda

* `AlphaKids.Domain`, `Application`, `Infrastructure` e `AI`: motor adaptativo, geração de exercícios, perfis,
  persistência, voz e IA local seguem intactos.
* `SceneManager` (fila adiada, transição com sobreposição plugável), `Input` (injeção headless), `HardwareTierAdvisor`
  (detecção de hardware) e `XpbdSolver2D` (física de corpo mole) são reaproveitados.
* Toda lógica de cena continua em `OnUpdate`, o que mantém válidos os testes headless existentes.

## 2. Princípios

| # | Princípio | Consequência prática |
|---|-----------|----------------------|
| P1 | **Regra visual mensurável mora no domínio** | Paleta, tiers, curvas de movimento, elenco, pranchas e manifesto são C# puro em `Domain/Toon`, testáveis sem janela |
| P2 | **Apresentação separada da lógica** | Cenas mantêm `OnUpdate`; o desenho Toon vive em arquivos parciais `XxxScene.Toon.cs` |
| P3 | **Um código, quatro tiers** | Nenhum `if (tier == …)` espalhado: o código consulta `ToonRenderProfile` (camadas, partículas, efeitos) |
| P4 | **Determinismo** | Tempo de desenho quantizado (`CartoonMotion.DrawingStep`), linha fervendo por hash com semente: replays e capturas são reproduzíveis |
| P5 | **Zero alocação por quadro** no caminho quente | Estruturas pré-alocadas, sem LINQ nem closures em `OnDraw` |
| P6 | **Fallback procedural** | Asset ausente (`planned`/`placeholder`) é desenhado pelo kit procedural; o jogo nunca quebra por falta de arte |
| P7 | **Zona A fora de pós-processamento** | Texto de leitura só no Pass 4, depois de qualquer efeito de mundo |

## 3. Visão de camadas

```mermaid
flowchart TB
    subgraph Domain["AlphaKids.Domain/Toon (C# puro, testado)"]
        Cast[ToonCastCatalog]
        Boards[ToonBoardRegistry + ToonImageSignature]
        Palette[ToonPaletteTokens]
        Profiles[ToonRenderProfiles]
        Motion[CartoonMotion]
        Manifest[ToonAssetManifest + Validator]
        AtlasDoc["ToonAtlasDocument + Validator + ScalePolicy + Packer"]
        FlipLogic["ToonFlipbook + ToonSocketMath"]
    end
    subgraph Game["AlphaKids.Game/Toon (Raylib)"]
        Kit[ToonUiKit / ToonShapes / ToonPalette]
        Iris[IrisTransition]
        Atlas["ToonAtlasLibrary + ToonAtlas + ToonSprite"]
        Flip["FlipbookPlayer + SocketRig"]
        Stage["ToonStage: camadas e parallax (TA-05)"]
        Fx["ToonVfx (TA-08)"]
    end
    subgraph Scenes["Cenas e minijogos"]
        Logic["OnUpdate (inalterado)"]
        ToonView["XxxScene.Toon.cs (novo)"]
        Classic["Desenho clássico (até TA-23)"]
    end
    Profiles --> Stage
    Profiles --> Atlas
    Profiles --> Flip
    Palette --> Kit
    Motion --> Kit
    Motion --> FlipLogic
    Manifest -.->|"rastreabilidade (G6)"| AtlasDoc
    AtlasDoc --> Atlas
    FlipLogic --> Flip
    Cast --> Flip
    Kit --> ToonView
    Iris --> ToonView
    Atlas --> Flip
    Flip --> ToonView
    Stage --> ToonView
    Fx --> ToonView
    Logic --> ToonView
    Logic --> Classic
```

### 3.1 Tipos entregues (TA-01, TA-02) e planejados

| Tipo | Camada | Estado | Responsabilidade |
|------|--------|--------|------------------|
| `ToonCastCatalog` | Domínio | ✅ TA-01 | 22 personagens, 6 ilhas, 24 fases, papéis e medidas |
| `ToonBoardRegistry`, `ToonImageSignature` | Domínio | ✅ TA-00/01 | 89 pranchas canônicas em JPEG real (`IsMislabeled == false` em todas; pasta local `docs/toons/` no `.gitignore`), incluindo 6 wallpapers animados, 11 modelos repaginados de telas e 6-A/6-B |
| `ToonPaletteTokens` | Domínio | ✅ TA-01 | 24 tokens medidos + invariantes de leitura |
| `ToonRenderProfiles` | Domínio | ✅ TA-01 | Matriz T0–T3, downshift e conforto ([03](03_MATRIZ_DE_TIERS_E_BENCHMARK.md)) |
| `CartoonMotion` | Domínio | ✅ TA-01 | Achatar/esticar, desenho em dois, antecipação, mola, arco, fervura, íris, mancha |
| `ToonAssetManifest`, `ToonAssetManifestValidator` | Domínio | ✅ TA-01 | Manifesto JSON (schema v1) e suas regras ([06](06_PIPELINE_DE_ASSETS.md)) |
| `ToonPalette`, `ToonShapes`, `ToonUiKit` | Jogo | ✅ TA-01 | Cores Raylib, formas com tinta, componentes de UI procedurais |
| `IrisTransition` | Jogo | ✅ TA-01 | Transição de íris compatível com o `SceneManager` |
| `ToonStyleLabScene` | Jogo | ✅ TA-01/02 | Laboratório `toon_lab` (kit, movimento, paleta/tiers e aba 4 do atlas real `toon_lab`) |
| `ToonAtlasDocument`, `ToonAtlasDocumentValidator`, `ToonAtlasNaming`, `ToonAtlasLimits` | Domínio | ✅ TA-02 | Arquivo de regiões `<contexto>.atlas.json` (schema v1): variantes, desenhos com pivô, sockets e retângulos, clipes; validação nos estágios *job* e *packed*; nomes de arquivo seguros |
| `ToonAtlasScalePolicy` | Domínio | ✅ TA-02 | Variante do atlas por tier (menor ≥ `RenderScale`, limitada por `AtlasScale`) e orçamento de textura em bytes RGBA8 |
| `ToonAtlasPacker` | Domínio | ✅ TA-02 | Empacotamento MaxRects determinístico, sem rotação, páginas de lado potência de dois até 4096 px |
| `ToonFlipbook`, `ToonSocketMath` | Domínio | ✅ TA-02 | Tempo → desenho (`once`, `loop`, `ping_pong`; 12 e 24 desenhos/s) e posição/rotação dos sockets com espelho |
| `ToonAtlas`, `ToonAtlasLibrary`, `ToonSprite`, `ToonPlaceholder` | Jogo | ✅ TA-02 | Carregar atlas por contexto na escala do tier dentro do orçamento, regiões e pivôs, descarregar sem vazar, arte de substituição quando falta arte |
| `FlipbookClip`, `FlipbookPlayer`, `SocketRig` | Jogo | ✅ TA-02 | Tocar desenhos por tempo quantizado com 0 B por quadro; prender boca, olhos e acessórios |
| `ToonZoneA` | Jogo | ✅ TA-04 | Cartões de leitura (madeira por fora, `#FBF5E6` por dentro), balões com quebra à esquerda/sílabas e pílula de legenda WCAG AAA no estilo do kit |
| `ToonStage`, `ParallaxBackdrop` | Jogo | TA-05 | Pilha de camadas, câmera 2D, papel, grão e vinheta |
| `ToonVfx` | Jogo | TA-08 | Explosões de estrelas, confete, poeira e brilho limitados pelo tier |

## 4. Pipeline de renderização

O modo Toon reutiliza o `RenderPassGraph` (ADR-0015) sem o passe 3D:

| Passe (`RenderPassSlot`) | Conteúdo no modo Toon | Tiers |
|--------------------------|-----------------------|-------|
| `Pass1_SkyBackdrop` | Camadas distantes do parallax (L0–L2) e **textura de papel** (multiplicada, 1 *draw*) | T0–T3 (papel a partir de T1) |
| `Pass2_World3DOr25D` | Cenário próximo, props, personagens (flipbooks + sockets), VFX de mundo — câmera ortográfica 2D | T0–T3 |
| `Pass3_RadianceCascades2D` | Luz 2D (`Lighting2D`) | T2–T3 |
| `Pass3_5_OptionalWorldPostProcess` | **Grão de película e vinheta** pelo gancho `OptionalWorldPostProcessHook` (ADR-0022) | T2–T3; desligado no conforto |
| `Pass4_ZoneALexend1xNative` | Kit de UI, balões, cartões de leitura, texto Lexend — **nunca pós-processado** | T0–T3 |
| `Pass5_SubtitlesAndTelemetry` | Legendas e telemetria de desenvolvimento | T0–T3 |
| Sobreposição do `SceneManager` | Íris (`IrisTransition.DrawOverlay`) | T0–T3 |

`Fsr1Upscaler3DPass` e `Taa3DPass` não alocam alvos no modo Toon. A ordenação por camada e o uso de atlas por
contexto mantêm as trocas de textura dentro do orçamento de *draw calls* do tier.

## 5. Runtime de animação

* **Flipbook primeiro** (ADR-0024): cada ação é uma sequência de desenhos autorados "em dois" (12/s). O
  `FlipbookPlayer` converte tempo em índice com `ToonFlipbook.FrameAt` (sobre `CartoonMotion.DrawingStep`): a
  cadência efetiva é `min(fps do clipe, teto do perfil)` — `CharacterFps` para personagens, `EffectsFps` para
  efeitos — e a duração de uma passada é sempre a autorada, em qualquer tier. Clipes de 24 desenhos/s guardam a base
  "em dois" nos índices pares; nos tiers de 12/s só os pares aparecem. O modo conforto **não** pausa flipbooks
  (são estado do desenho, não movimento de câmera). Em `Update`, nos acessores e no desenho: **0 B por quadro**.
* **Conjuntos indexados** (`fps = 0` no manifesto): expressões, visemas e ícones são escolhidos por estado, não por
  tempo.
* **Sockets:** pontos nomeados por desenho (`mouth`, `hand_r`, `wing_l`, `hat`…) onde se prendem boca, acessórios e
  efeitos; a boca recebe os visemas do lip-sync existente. Cada socket tem posição e rotação (graus, sentido
  horário) relativas ao canto superior esquerdo do desenho — o mesmo referencial do pivô —, e o `SocketRig` os
  leva ao mundo: `pivô_mundo + R(rotação) · (escala ⊙ (socket − pivô))`, com espelho X (θ → 180° − θ) e Y (θ → −θ).
* **Deformação de cartum em tempo real:** achatar/esticar (escala anisotrópica com área preservada, pivô na base),
  antecipação/exagero e mancha de velocidade são transformações sobre o desenho — não exigem quadros extras.
* **Movimento secundário:** lenço, penas e caudas via `XpbdSolver2D`, ligado só quando
  `ToonRenderProfile.SecondaryMotion` permitir.
* **Determinismo:** o tempo de desenho é quantizado e a fervura é função pura de (semente, desenho, ponto); a mesma
  semente gera a mesma captura.

## 6. Migração estranguladora (ADR-0027)

1. A flag `--toon` (`LaunchOptions.ToonPreview`) liga o visual novo. Hoje ela troca a transição escura pela íris.
2. Cada pacote migra um conjunto de cenas criando `XxxScene.Toon.cs` (classe parcial) com `DrawToon()`; `OnDraw`
   escolhe entre `DrawToon()` e o desenho clássico. A lógica (`OnUpdate`) não é duplicada.
3. Os serviços passam a expor o perfil efetivo (`ToonRenderProfile`) e a preferência persistida de conforto visual
   (configurações *schema* v7, pacote TA-05), que também alimenta o `dyslexiaComfortActive` do `RenderPassGraph`.
4. **Virada (TA-23):** `--toon` vira o padrão; o caminho clássico fica disponível por uma versão em `--classic` e
   depois é removido junto com `Map3D/` e os renderizadores procedurais que não forem mais usados como fallback.

```mermaid
stateDiagram-v2
    [*] --> Classico: v3.0.0
    Classico --> Paralelo: TA-01 (flag --toon)
    Paralelo --> Paralelo: TA-07…TA-22 (cena a cena)
    Paralelo --> ToonPadrao: TA-23 (virada)
    ToonPadrao --> SoToon: +1 versão (remove --classic)
    SoToon --> [*]
```

## 7. Assets, memória e carregamento

* **Atlas por contexto:** `global_ui`, `cast` (protagonistas), `ilhaN` (cenário + anfitrião + props da ilha) e
  `lesson_<minijogo>`. Carregados na `LoadingTransitionScene`, descarregados ao sair do contexto.
* **Escala do atlas:** a menor variante disponível que seja ≥ `RenderScale`, limitada por
  `ToonRenderProfile.AtlasScale` (1×, 1,5×, 2×, 3×).
* **Orçamento de textura** por tier (96 / 192 / 384 / 768 MB), contado em bytes RGBA8 (`largura × altura × 4`) sobre
  **todos** os atlas residentes; o carregador (`ToonAtlasLibrary`) recusa exceder e cai para a variante menor
  (`FellBackToSmallerVariant`). Se nenhuma cabe, devolve `OverBudget`, descarrega a variante residente daquele
  contexto e os sprites passam a mostrar a arte de substituição. Arquivo ausente ou inválido nunca lança exceção:
  vira `NotFound`/`Invalid`, é registrado **uma única vez** e o jogo segue com a arte de substituição (P6).
* **Descarregar:** `Unload`/`UnloadAll` liberam as texturas e devolvem os bytes liberados; sprites e clipes que
  apontavam para o atlas viram *no-ops* (sem exceção, sem tocar textura liberada). O chamador sugere o GC logo
  depois (`ToonAtlasLibrary.SuggestGcAfterUnload`, ADR-0015). Depois de trocar o tier, recarregue o contexto e
  busque de novo os sprites e clipes: cada recarga cria um atlas novo (outra `Generation`).
* **GC sugerido nas transições** (ADR-0015) logo após descarregar atlas.
* **Texto:** atlas de fonte Lexend gerado por tamanho efetivo; nunca escalonar bitmap de texto de leitura.

## 8. Estratégia de testes

| Nível | O que cobre | Onde |
|-------|-------------|------|
| Domínio | Regras de paleta, tiers, movimento, elenco, pranchas, manifesto | `tests/AlphaKids.Domain.Tests/StageTA01ToonFoundationTests.cs` |
| Conformidade de repositório | Pranchas no disco × registro (formato real), manifesto válido, ausência de marcas de terceiros | Mesmo arquivo + `Stage2SimulationAndMaterialsTests` |
| Cenas headless | Navegação, estados e fluxos sem janela (só `Update`) | `tests/AlphaKids.Game.Tests/StageTA01ToonLabTests.cs` e suítes `StageP06…` |
| Evidência visual | Capturas determinísticas `--screenshot --seed 7 --quality <tier>` anexadas ao PR | `docs/screenshots/toon2d/` |
| Desempenho | Protocolo de benchmark por tier ([03](03_MATRIZ_DE_TIERS_E_BENCHMARK.md)) | TA-06 |

A CI (`windows-latest`) não tem GPU garantida: capturas e benchmark rodam localmente e entram no PR como
evidência; a CI garante build, analisadores e testes.

## 9. Ligação com a Fase B

A Fase B implementa os contratos `v4.0` já existentes em `src/AlphaKids.Application/Expansion/`:

| Contrato | Implementação planejada | Pacote |
|----------|-------------------------|--------|
| `IStoryUnlockPolicy` | Desbloqueio de fases pelo progresso de leitura e pela história | TB-02 |
| `IPlatformerStageCatalog` | Catálogo das fases `1-A…6-D` a partir de `ToonCastCatalog.Islands` | TB-08 |
| `IPlatformerLauncher` | Abre a fase de plataforma Toon 2D a partir do mapa | TB-03 |

Medidas já fixadas no domínio: bloco de 32 px, fase de 160 × 24 blocos, fase do chefão de 96 × 24 com arena de 40
([ADR-0032](../adr/0032-four-phases-per-island-and-difficulty-ruler.md)), altura e *coyote time* de cada
protagonista, prancha de parallax e kit modular de cada ilha.

## 10. Débitos e riscos técnicos

| Item | Risco | Tratamento |
|------|-------|-----------|
| `Map3D/` (≈ 3 mil linhas) | Manutenção dupla durante a migração | Congelado; só correções críticas até a TA-23 |
| Texto em 3× | Atlas de fonte grandes em T3 | Gerar por tamanho efetivo; cache por tamanho |
| Máquinas de 4 GB | Memória ao trocar de ilha | Atlas por contexto, descarregamento explícito, orçamento por tier |
| CI sem GPU | Regressão visual não detectada na CI | Capturas obrigatórias no PR (gate G5) e comparação perceptual local (TA-06) |
| ADR-0022 ausente | Contrato do Pass 3.5 sem registro | DEC-06 |
