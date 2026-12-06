# ADR-0015: `RenderPassGraph` (5 Passes), Upscaling 3D-Only FSR 1.0 (`EASU+RCAS`) & *Hinted GC* em Transições

- **Status:** Aceito (Etapa P-03 — `v2.3.0`)
- **Estende:** `ADR-0009` (Loop Determinístico & Frame Pacing), `ADR-0011` (Matriz de Perfis Gráficos)

## Contexto

Com a introdução de meshes 3D condicionados e contorno de tinta (*Cartoon Ink-Outline*), o orçamento de GPU em sistemas de entrada (`8 GB RAM + Intel UHD / iGPU`, perfil oficial `Medium`) precisa permanecer rigorosamente abaixo de `13,5 ms` (P95) a `60 FPS` e `≤ 28 MB VRAM`, sem jamais comprometer a nitidez tipográfica da **Zona A de leitura disléxica (Lexend nativa `1.0×`, WCAG AAA)**.

## Decisão

1. **`RenderPassGraph` (FrameGraph Leve, 5 Passes, `0 B/frame` GC):**
   - Formaliza a execução determinística por quadro em 5 estágios explícitos:
     1. `Pass 1 — Sky & Backdrop` (camada opaca de fundo)
     2. `Pass 2 — 3D / 2.5D World` (suporta câmera **Perspectiva 3D** para mapas e **Ortográfica 2.5D** pronta para as fases extras da `v4.0`)
     3. `Pass 3 — Radiance Cascades 2D` (GI leve opcional conforme tier)
     4. `Pass 4 — Zona A / UI & Tipografia Lexend 1.0×` (**sempre em resolução nativa, fora de qualquer upscaler ou TAA!**)
     5. `Pass 5 — Legendas WCAG AAA & Telemetry HUD`
   - Realiza *aliasing* mútuo entre `Fsr1Upscaler3DPass` (`Low`/`Medium`) e `Taa3DPass` (`High`/`Ultra`): apenas o pipeline ativo do tier atual mantém *render targets* alocados em VRAM (`0 B` de desperdício no pipeline inativo).
2. **FSR 1.0 (`EASU` + `RCAS`) Estritamente 3D-Only (`Low` / `Medium`):**
   - Em `Low`, o passe 3D renderiza em `0,67×` (`854×480`); em `Medium`, renderiza em `0,75×` (`960×540`), reduzindo em até **44% o fill-rate 3D** em iGPUs integradas.
   - Um passe GLSL 330 de **EASU** (amostragem direcional adaptativa de bordas) seguido por **RCAS** (nitidez adaptativa robusta com proteção contra halos) reconstroi o quadro 3D para `1280×720` antes da composição da UI 2D.
   - Em `High`/`Ultra`, o FSR 1.0 é descarregado (`0 B VRAM`) e o `Taa3DPass` assume em resolução plena (`1280×720`).
3. ***Hinted GC* em `LoadingTransitionScene.Enter()`:**
   - Executa coleta geracional não-bloqueante (`GC.Collect(2, GCCollectionMode.Optimized, blocking: false, compacting: false)`) exclusivamente na entrada da tela de carregamento entre cenas/biomas, drenando objetos transitórios de cena anterior para impedir pausas de GC durante exercícios ou gameplay.

## Consequências

- **Positivas:** margem térmica e de frame time ampliada em GPUs integradas (`8 GB / Intel UHD`), silhuetas 3D limpas sem serrilhado pesado, texto Lexend 100% imune a borrão temporal/espacial, e infraestrutura de câmera ortográfica 2.5D já validada para `v4.0`.
- **Trade-offs:** 2 targets offscreen de `960×540` (~4,1 MB VRAM) no perfil `Medium` quando uma cena 3D está ativa (estritamente dentro do teto `≤ 28 MB` de *Single-Biome Residency*).
