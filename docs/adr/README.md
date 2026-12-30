# Architecture Decision Records (ADRs)

Registro das decisões arquiteturais do Alpha Kids. Um ADR é imutável depois de aceito: mudanças de rumo geram um
ADR novo que o **substitui** ou o **estende**.

| ADR | Título | Status |
|-----|--------|--------|
| [0001](0001-clean-architecture-and-raylib.md) | Clean Architecture with .NET 9 and Raylib-cs | — |
| [0002](0002-adaptive-engine-bkt-leitner.md) | Adaptive Engine Using BKT, ZPD Difficulty, Leitner, and Dyslexia Error Analysis | — |
| [0003](0003-procedural-art-and-audio.md) | Procedural Vector Art, Procedural Audio, and Native Windows pt-BR TTS | — |
| [0004](0004-natural-multi-voice-tts-and-narration-control.md) | Motor de Voz Natural Multi-Persona (pt-BR) e Controle de Narração | Aceito |
| [0005](0005-shared-decoder-neural-procedural-materials-and-retained-2d.md) | Materiais Compactos Shared-Decoder e Pipeline 2D Smooth | Aceito |
| [0006](0006-decoupled-variational-physics-and-stylized-3d-pipeline.md) | Física Variacional Desacoplada e Refinamento 3D Stylized PBR-Toon | Aceito · parcialmente substituído por 0023 |
| [0007](0007-island-stage-progression-map-architecture.md) | Sistema de Ilhas com Mapa Espacial Interativo de Fases e Trilhas em Grafo | Aceito |
| [0008](0008-local-open-weights-gemma-ai-pedagogy-and-guardrails.md) | IA Generativa Leve Open-Source Local e Novos Exercícios | Aceito |
| [0009](0009-dod-soa-uma-deterministic-loop-and-frame-pacing.md) | Arquitetura DOD, Loop de Passo Fixo Determinístico e *Adaptive Frame Pacing* | Aceito |
| [0010](0010-sdf-radiance-cascades-xpbd-ik-and-deterministic-int8-ai.md) | Pipeline SDF 2D, Iluminação Global Econômica, XPBD e IA INT8 | Aceito |
| [0011](0011-adaptive-graphics-tier-matrix-and-diorama-backdrops.md) | Nivelamento Gráfico 5-Perfis, Auto-Detecção de GPU e Fundos Diorama | Aceito · estendido por 0026 |
| [0012](0012-hybrid-cc0-meshes-toon-ink-and-akpak-pipeline.md) | Arte Híbrida (Meshes 3D CC0/MIT + Shader Cartoon Ink + `.akpak`) | Aceito · parcialmente substituído por 0023 |
| [0013](0013-deferred-scene-command-queue-and-crash-recorder.md) | Fila de Comandos Adiada no `SceneManager`, *Crash Flight Recorder* e Fonte Única de Versão | Aceito e Implantado |
| [0014](0014-three-tier-voice-lufs-and-two-level-settings.md) | Configurações em Dois Níveis, `-16 LUFS` e Voz em 3 Camadas | Aceito e Implantado |
| [0015](0015-render-pass-graph-fsr1-3d-only-and-hinted-gc.md) | `RenderPassGraph` (5 Passes), FSR 1.0 só 3D e *Hinted GC* | Aceito · estendido por 0026 |
| 0016–0022 | **Ausentes do repositório** — ver nota abaixo | — |
| [0023](0023-toon-2d-art-direction.md) | Animação 2D de Cartum Clássico como Linguagem Visual do Produto | Aceito |
| [0024](0024-flipbook-first-animation-on-twos.md) | Animação "Flipbook Primeiro" em Dois, com Sockets e Deformação em Tempo Real | Aceito |
| [0025](0025-board-registry-and-asset-manifest.md) | Registro de Pranchas, Paleta Medida e Manifesto de Assets Validado | Aceito |
| [0026](0026-toon-render-tiers-downshift-and-comfort.md) | Tiers de Renderização Toon (T0–T3), Downshift Gradual e Modo Conforto | Aceito |
| [0027](0027-strangler-migration-behind-toon-flag.md) | Migração Estranguladora Cena a Cena atrás da Flag `--toon` | Aceito |
| [0028](0028-toon-atlas-regions-flipbook-sampling-and-sockets.md) | Atlas Toon: Arquivo de Regiões, Escala por Tier, Alfa Direto com *Bleed*, Flipbooks por Amostragem e Sockets | Aceito |
| [0029](0029-art-masters-storage-dec-07.md) | Onde Guardar os *Masters* de Arte (DEC-07) | Aceito |
| 0030–0031 | Reservados no [plano de reconciliação documental](../00_projeto_ativos_iso/06_PLANO_RECONCILIACAO_DOCUMENTAL_ISO12207.md) | — |
| [0032](0032-four-phases-per-island-and-difficulty-ruler.md) | Quatro Fases por Ilha e Régua de Dificuldade | Aceito |
| [0033](0033-in-house-animation-core.md) | Núcleo de Animação Próprio (Derailed Motor) | Proposto |

## Lacuna 0016–0022

Os números 0016 a 0022 não têm arquivo no repositório. O `ADR-0022` é citado em
`src/AlphaKids.Game/Rendering/RenderPassGraph.cs` como a decisão do slot opcional de pós-processamento fílmico
(Pass 3.5). Encaminhamento: decisão **DEC-06** da
[carta do Programa Toon 2D](../toon2d/00_CARTA_DO_PROGRAMA.md#9-decisões-abertas) — recuperar os textos ou
registrá-los retroativamente (pacote TA-05). Novos ADRs continuam a partir de 0034.

## Como escrever um ADR

1. Copie a estrutura de um ADR recente: título, metadados (Status, Data, Estende/Substitui/Relaciona,
   Conformidade), **Contexto**, **Decisão**, **Consequências**.
2. Use o próximo número livre e um nome de arquivo curto em inglês, em kebab-case.
3. Sem marcas, jogos ou produtos de terceiros (há teste de conformidade sobre `docs/`).
4. Atualize esta tabela no mesmo PR.
