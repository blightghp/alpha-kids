# 06 — PLANO DE GESTÃO DE CONFIGURAÇÃO E RECONCILIAÇÃO DOCUMENTAL OBRIGATÓRIA (ISO/IEC/IEEE 12207)

- **Identificador do Documento:** `AK-ISO-12207-RECON-006`
- **Versão:** `1.0.0`
- **Data de Emissão:** `2026-12-13`
- **Status:** `APROVADO — BASELINE GATE 0 (2026-12-13)`
- **Normas de Referência:** `ISO/IEC/IEEE 12207:2017` (§6.2.2 Gestão de Configuração, §6.2.3 Gestão da Informação/Documentação, §6.4.9 Verificação)

---

## 1. Propósito e Regra Bloqueante de Retomada (Macroetapa 2)

Em conformidade com a governança instituída em `01_TERMO_DE_ABERTURA_E_ESCOPO_ISO21502.md`:
1. **Durante a Macroetapa 1 (Projeto Prioritário — Fase 0):** Todos os **52 documentos estruturais existentes** do planejamento anterior do jogo encontram-se formalmente **em espera (`ON HOLD`)** ou classificados para reconciliação, servindo a pasta `/docs/00_projeto_ativos_iso/` como **única fonte autoritativa ativa**.
2. **Na Macroetapa 2 (Imediatamente após a aprovação da Baseline 1.0 de Ativos e ANTES de retomar o código de gameplay):** É **obrigatório** executar o protocolo completo de reconciliação listado neste documento, atualizando e versionando toda a documentação estrutural do jogo para refletir:
   - A proibição definitiva de desenho por geometria primitiva em código (`REQ-ARC-001`);
   - A nova arquitetura de diretórios `/assets/art/` + Texture Atlases + `9-slice` + Malhas 2D UV (`04_INVENTARIO_ASSETS_VISUAIS_E_MESHES.md`);
   - A remoção definitiva do TTS sintetizado e do áudio procedural em favor de `/assets/audio/` + `audio_manifest.json` (`05_ROTEIRO_PRODUCAO_AUDIO.md`);
   - A reordenação dos pacotes de trabalho restantes (`B.1..B.6` reconciliados sobre ativos reais, seguidos de `Bloco C` e `Bloco D`).

---

## 2. Matriz Exaustiva de Reconciliação dos 52 Documentos Atuais do Repositório

### Legenda de Status de Configuração
- **`INVIOLÁVEL (INTACTO)`**: Documento pedagógico/segurança cujo conteúdo permanece 100% válido sem alteração de regras.
- **`ON HOLD -> RECONCILIAR`**: Documento de planejamento/arquitetura congelado; exige atualização estrutural obrigatória na Macroetapa 2 antes de retomar gameplay.
- **`SUPERADO (SUPERSEDED)`**: ADR histórico cuja decisão técnica (arte procedural ou TTS sintetizado) foi revogada pelo Projeto Prioritário; receberá cabeçalho formal `Status: Superseded by ADR-0030 / ADR-0031` sem apagar o histórico auditável.

---

### 2.1 Documentos de Raiz e Governança Geral (`6 documentos`)

| Caminho do Documento | Status na Fase 0 | Alteração Exata Obrigatória na Macroetapa 2 (Reconciliação) |
| :--- | :---: | :--- |
| `README.md` | `ON HOLD -> RECONCILIAR` | Remover menções a "100% procedural vector art & Windows OneCore/SAPI5 TTS"; documentar a arquitetura baseada em bibliotecas modulares de ativos ilustrados (`PNG/BC7 + 9-slice + Meshes 2D`) e dublagem pré-gravada (`audio_manifest.json`), estrutura `/assets/` e requisitos de build de pacotes. |
| `CHANGELOG.md` | `ON HOLD -> RECONCILIAR` | Registrar a entrada oficial da **Baseline 1.0 de Ativos (Fase 0 ISO)**, o descomissionamento do TTS/arte procedural e o marco de reconciliação documental antes da v3.1+. |
| `THIRD_PARTY_ASSETS.md` | `ON HOLD -> RECONCILIAR` | Adicionar atribuições e licenças auditadas de eventuais bibliotecas de SFX royalty-free/CC0 utilizadas na Categoria D de áudio e fontes (`Lexend`), mantendo zero ativos sem licença comercial limpa. |
| `CONTRIBUTING.md` | `ON HOLD -> RECONCILIAR` | Incluir as regras bloqueantes `REQ-ARC-001` (proibição de primitivas geométricas para arte/UI) e `REQ-ARC-002` (fluxo de adição de ativos via `AlphaKids.AtlasPacker` e `audio_manifest.json`). |
| `SECURITY.md` | `INVIOLÁVEL (INTACTO)` | Manter políticas de proteção infantil offline, DPAPI e validação `CWE-22/CWE-59/CWE-400` nos carregadores de pacotes. |
| `CODE_OF_CONDUCT.md` | `INVIOLÁVEL (INTACTO)` | Nenhuma alteração necessária. |

---

### 2.2 Documentos Mestres de Engenharia, Pedagogia e Design em `docs/` (`12 documentos`)

| Caminho do Documento | Status na Fase 0 | Alteração Exata Obrigatória na Macroetapa 2 (Reconciliação) |
| :--- | :---: | :--- |
| `docs/PEDAGOGY.md` | `INVIOLÁVEL (INTACTO)` | Preservar 100% do currículo fônico PT-BR, BKT, ZPD, Leitner e regras de dislexia; apenas adicionar referência cruzada ao banco fonético gravado (`VOX-LET-*` vs. `VOX-FON-*`). |
| `docs/ARCHITECTURE.md` | `ON HOLD -> RECONCILIAR` | Substituir diagramas de `ProceduralAudio`, `WindowsSpeechService`, `IconLibrary` e `WorldBackgrounds` pela nova camada `Assets/Packs` (`Atlas + NineSlice + TexturedMeshRig2D + ManifestAudioEngine`), preservando a Clean Architecture (`Domain -> Application -> Infrastructure/Game`). |
| `docs/GAME_DESIGN.md` | `ON HOLD -> RECONCILIAR` | Atualizar referências de apresentação visual dos 5+1 mundos, 15 minijogos e feedback sonoro para apontar diretamente aos IDs canônicos de `04_INVENTARIO_ASSETS_VISUAIS_E_MESHES.md` e `05_ROTEIRO_PRODUCAO_AUDIO.md`. |
| `docs/STYLE_GUIDE_PINDORAMA_SONORA.md` | `ON HOLD -> RECONCILIAR` | Remover instruções legadas de desenho vetorial procedural em código (`VectorArt`, `MascotRenderer`) e consolidar como guia derivado subordinado à biblioteca ilustrada modular. |
| `docs/ROADMAP.md` | `ON HOLD -> RECONCILIAR` | Inserir a **Fase 0 (Projeto Prioritário ISO — Baseline 1.0 de Ativos)** como marco concluído e resequenciar as entregas subsequentes sobre a base ilustrada/dublada. |
| `docs/V2_MASTER_PLAN.md` | `SUPERADO (HISTÓRICO)` | Adicionar banner de arquivo histórico (`v2.x encerrada`), apontando para `/docs/00_projeto_ativos_iso/` e para o T-GDD reconciliado `v4.0`. |
| `docs/MATH_AND_SYSTEMS_SPEC.md` | `ON HOLD -> RECONCILIAR` | Manter equações intactas de BKT, Leitner, IK 2-Bone, LBS Skinning, XPBD e câmera; remover seções de síntese DSP de voz TTS (`VoiceProsodyDsp`) e materiais procedurais `BCF1` obsoletos, adicionando especificação do envelope `lipSyncEnvelope60Hz` e `NPatch 9-slice`. |
| `docs/PERFORMANCE_BENCHMARK_8GB_IGPU.md` | `ON HOLD -> RECONCILIAR` | Atualizar tabelas de orçamento de RAM/VRAM e telemetria de draw calls para refletir os Texture Atlases multi-escala (`0.5×/1.0×/2.0×` + `BC7`) e streaming `OGG Vorbis` homologados na ISO 25010 (`72 MB` VRAM ativa no perfil MÉDIO). |
| `docs/QA_CHECKLIST.md` | `ON HOLD -> RECONCILIAR` | Incorporar os validadores obrigatórios `NoProceduralArtGuard`, `AtlasPacker validate`, `AudioManifestValidator` (EBU R128 `-16/-18/-23 LUFS`), auditoria de fonemas puros sem *schwa* e inspeção visual 1:1 contra pranchetas. |
| `docs/APPSEC_AUDIT_REPORT.md` | `ON HOLD -> RECONCILIAR` | Adicionar seção de auditoria de superfície de ataque dos novos carregadores `*.rig.json` e `audio_manifest.json` (limites de tamanho, validação de schema, bloqueio de *path traversal* e `0 unsafe`). |
| `docs/RESEARCH_SYNTHESIS_GRAPHICS_PHYSICS.md` | `INVIOLÁVEL (REFERÊNCIA)` | Manter como base teórica de XPBD, LBS 2D e *frame pacing*; adicionar nota de escopo priorizando texturas ilustradas sobre SDF procedural. |
| `docs/STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md` | `INVIOLÁVEL (REFERÊNCIA)` | Manter pesquisa de otimização para iGPUs de 8 GB RAM compartilhados. |

---

### 2.3 Especificações do Programa Toon 2D em `docs/toon2d/` (`11 documentos`)

| Caminho do Documento | Status na Fase 0 | Alteração Exata Obrigatória na Macroetapa 2 (Reconciliação) |
| :--- | :---: | :--- |
| `docs/toon2d/README.md` | `ON HOLD -> RECONCILIAR` | Atualizar índice mestre integrando `/docs/00_projeto_ativos_iso/` como fundação normativa obrigatória do programa. |
| `docs/toon2d/00_CARTA_DO_PROGRAMA.md` | `ON HOLD -> RECONCILIAR` | Resolver decisões abertas (`DEC-01..DEC-08`) alinhadas à Baseline 1.0 de Ativos, oficializando proibição de arte procedural e fim do TTS. |
| `docs/toon2d/01_BIBLIA_DE_ARTE_TOON2D.md` | `ON HOLD -> RECONCILIAR` | Sincronizar paletas medidas das 76 pranchetas (a do Lucas vem das poses ilustradas, `DEC-10`), regras de traço caligráfico raster, `9-slice` de madeira/corda e anatomia modular de corte para rigging. |
| `docs/toon2d/02_ARQUITETURA_TOON2D.md` | `ON HOLD -> RECONCILIAR` | Substituir qualquer fallback procedural (`ToonPlaceholder` geométrico em produção, `ToonShapes` para botões/painéis) pelos componentes texturizados `NineSliceRenderer`, `TexturedMeshRig2DRenderer` e `ManifestAudioEngine`. |
| `docs/toon2d/03_MATRIZ_DE_TIERS_E_BENCHMARK.md` | `ON HOLD -> RECONCILIAR` | Reconciliar os 4 perfis (`LOW`, `MÉDIO`, `ALTO`, `MUITO ALTO`) com os orçamentos exatos de VRAM (`48 / 72 / 140 / 414 MB`) e densidade de malhas UV (`0 / 48 / 120 / 220` vértices). |
| `docs/toon2d/04_UX_UI_ESPECIFICACAO.md` | `ON HOLD -> RECONCILIAR` | Trocar especificações de botões/painéis desenhados via `ToonShapes` pelas referências exatas aos arquivos `9-slice` (`UI-FRM-01..06`, `UI-BTN-01..05`, `UI-RND-01..06`), mantendo intactas as regras da Zona A para dislexia. |
| `docs/toon2d/05_LICOES_REDESENHADAS.md` | `ON HOLD -> RECONCILIAR` | Mapear cada um dos 15 minijogos para seu kit ilustrado `mg_*`, as 52 cartas `lex_word_*` e os enunciados/feedbacks pré-gravados `VOX-INS-*` e `VOX-FDB-*`. |
| `docs/toon2d/06_PIPELINE_DE_ASSETS.md` | `ON HOLD -> RECONCILIAR` | Unificar com a pipeline automatizada de imagem/malha (`Python + AlphaKids.AtlasPacker`) e de áudio (`FFmpeg + audio_manifest.json`) definida na Fase 0. |
| `docs/toon2d/07_ROADMAP_E_PACOTES_DE_TRABALHO.md` | `ON HOLD -> RECONCILIAR` | Reestruturar os pacotes `TA-*` para refletir o consumo direto da Biblioteca 1.0 já pronta, eliminando retrabalho de protótipos procedurais. |
| `docs/toon2d/08_GATES_DE_QUALIDADE_E_DOD.md` | `ON HOLD -> RECONCILIAR` | Integrar os critérios ISO 25010 e os testes de conformidade (`REQ-ARC-001`, `REQ-ARC-002`, LUFS, zero halo Voronoi) na Definição de Pronto (DoD). |
| `docs/toon2d/09_TGDD_MESTRE_REENGENHARIA_E_CASCATA.md` | `ON HOLD -> RECONCILIAR` | **Revisão Maior (`v2.0` do T-GDD):** (a) Substituir as implementações procedurais provisórias de `B.1..B.3` pela montagem sobre os ativos reais dos Lotes 2–5; (b) Atualizar `B.4..B.6` para partir diretamente do Lote 1 (PoC do Mapa das Ilhas) e Lote 2; (c) Atualizar `Blocos C e D` (plataforma 32×32) para consumir diretamente o Lote 6 (`tilesets/` e `characters/*/rig/`). |

---

### 2.4 Registros de Decisão Arquitetural em `docs/adr/` (`23 arquivos existentes + 2 novos ADRs a emitir`)

| ADR(s) | Classificação na Reconciliação | Ação Exata na Macroetapa 2 |
| :--- | :---: | :--- |
| `0001-clean-architecture-and-raylib.md` | `ON HOLD -> RECONCILIAR` | Manter Clean Architecture + `.NET 9` + `Raylib 8.1`; atualizar nota de renderização para pipeline 100% texturizada/meshes. |
| `0002-adaptive-engine-bkt-leitner.md` | `INVIOLÁVEL (INTACTO)` | Manter integralmente (núcleo pedagógico intocável). |
| `0003-procedural-art-and-audio.md` | **`SUPERADO (SUPERSEDED)`** | Marcar formalmente `Status: Superseded by ADR-0030 and ADR-0031`. |
| `0004-natural-multi-voice-tts-and-narration-control.md` | **`SUPERADO (SUPERSEDED)`** | Marcar formalmente `Status: Superseded by ADR-0031 (Pre-Recorded Studio Audio Manifest)`. |
| `0005` (neural/procedural materials) & `0006` (3D stylized pipeline) | **`SUPERADO (SUPERSEDED)`** | Já superados pela direção 2D; atualizar cabeçalho apontando para `ADR-0023` e `ADR-0030`. |
| `0007-island-stage-progression-map-architecture.md` | `INVIOLÁVEL (DOMÍNIO)` | Grafo `G_w = (V_w, E_w)` permanece intacto em `AlphaKids.Domain`; apenas nota visual atualizada para pergaminhos ilustrados. |
| `0008-local-open-weights-gemma-ai-pedagogy-and-guardrails.md` | `ON HOLD -> RECONCILIAR` | Manter guardrails infantis e relatórios para educador; garantir que respostas para a criança usem apenas falas pré-gravadas aprovadas (zero TTS aberto!). |
| `0009` (deterministic loop), `0013` (deferred scene queue & crash recorder) | `INVIOLÁVEL (INTACTO)` | Fundações de estabilidade e determinismo mantidas 100%. |
| `0010`, `0011`, `0012`, `0015` | `ON HOLD -> RECONCILIAR` | Preservar `XPBD/IK`, `RenderPassGraph` e `GraphicsQualityManager`; marcar partes de meshes 3D CC0 e materiais procedurais como superadas por `ADR-0030`. |
| `0014-three-tier-voice-lufs-and-two-level-settings.md` | `ON HOLD -> RECONCILIAR` | Manter metas LUFS e configurações em 2 níveis; remover camadas de fallback TTS ONNX/SAPI5, apontando para `ManifestAudioEngine`. |
| `0023`, `0024`, `0025`, `0026`, `0028`, `0029` | `ON HOLD -> RECONCILIAR` | Alinhar manifestos de pranchas, escalas de atlas, rigging UV/flipbooks e guarda de masters `3×` com os contratos fechados da Baseline 1.0 de Ativos. |
| `0027-strangler-migration-behind-toon-flag.md` | `ON HOLD -> RECONCILIAR` | Definir a remoção definitiva do código procedural legado assim que cada cena receber seu lote ilustrado definitivo (sem manter dois renderizadores eternamente). |
| `docs/adr/README.md` | `ON HOLD -> RECONCILIAR` | Atualizar índice de ADRs incluindo `ADR-0030` e `ADR-0031` e os status `Superseded`. |
| **NOVO `ADR-0030`** *(emitir na Macroetapa 2)* | `NOVO` | *Proibição de Geometria Primitiva de Arte e Adoção de Biblioteca Modular Ilustrada (Atlases, 9-Slice e Malhas 2D UV).* |
| **NOVO `ADR-0031`** *(emitir na Macroetapa 2)* | `NOVO` | *Descomissionamento Definitivo de TTS Sintetizado e Adoção do Motor de Áudio Pré-Gravado Dirigido por Manifesto (`audio_manifest.json`).* |

---

## 3. Protocolo Obrigatório de Execução da Macroetapa 2 (ISO 12207 §6.2.2)

Ao atingir o **Gate de Transição (Baseline 1.0 de Ativos)**, a retomada seguirá estritamente estes 6 passos sequenciais auditáveis:

1. **Passo 1 — Emissão dos ADRs `0030` e `0031` e Marcação `Superseded`:** Atualizar `docs/adr/` em commit atômico dedicado (`docs(adr): ratify ADR-0030 and ADR-0031 and supersede procedural/TTS ADRs`).
2. **Passo 2 — Reconciliação de Arquitetura, Matemática e Performance:** Atualizar `ARCHITECTURE.md`, `MATH_AND_SYSTEMS_SPEC.md`, `PERFORMANCE_BENCHMARK_8GB_IGPU.md`, `02_ARQUITETURA_TOON2D.md` e `03_MATRIZ_DE_TIERS_E_BENCHMARK.md` (`docs(arch): reconcile architecture and 8GB iGPU budgets with Asset Baseline 1.0`).
3. **Passo 3 — Reconciliação de Arte, UX/UI, Lições e Pipeline:** Atualizar `GAME_DESIGN.md`, `STYLE_GUIDE_PINDORAMA_SONORA.md` e `docs/toon2d/00, 01, 04, 05, 06` (`docs(design): reconcile art bible, UI 9-slice and 15 minigame specs with Asset Baseline 1.0`).
4. **Passo 4 — Reconciliação do T-GDD Mestre, Roadmaps e QA:** Atualizar `09_TGDD_MESTRE_REENGENHARIA_E_CASCATA.md` (`v2.0`), `07_ROADMAP_E_PACOTES_DE_TRABALHO.md`, `08_GATES_DE_QUALIDADE_E_DOD.md`, `ROADMAP.md`, `QA_CHECKLIST.md`, `APPSEC_AUDIT_REPORT.md`, `README.md`, `CONTRIBUTING.md`, `THIRD_PARTY_ASSETS.md` e `CHANGELOG.md` (`docs(roadmap): publish reconciled T-GDD v2.0 and QA gates for post-Baseline 1.0 resume`).
5. **Passo 5 — Verificação Cruzada de Links e Consistência:** Validação automatizada garantindo `0` links quebrados, `0` referências ativas a TTS/arte procedural como arquitetura vigente e `100%` de rastreabilidade de IDs (`UI-*`, `chr_*`, `VOX-*`, `SFX-*`).
6. **Passo 6 — Assinatura do Gate de Retomada (Gate 2):** Liberação formal pelo Patrocinador para retomar o código das telas restantes e do gameplay.
