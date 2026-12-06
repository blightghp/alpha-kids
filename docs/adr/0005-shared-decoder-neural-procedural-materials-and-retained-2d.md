# ADR-0005: Materiais Compactos Shared-Decoder (BCF1/AMD/Hypernetwork) e Pipeline 2D Smooth

- **Status:** Aceito (Especificado na Etapa 1; Implementação na Etapa 2 — v1.4.0)
- **Data:** 2026-12-05
- **Base Científica:** `arXiv:2506.06040v1`, `arXiv:2608.27888v1`, `arXiv:2606.26913v1` e [STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](../STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md) (complementado por [ADR-0009](0009-dod-soa-uma-deterministic-loop-and-frame-pacing.md) e [ADR-0010](0010-sdf-radiance-cascades-xpbd-ik-and-deterministic-int8-ai.md))

## Contexto
Na v1.2, toda a arte 2D e UI é redesenhada em modo imediato por primitivas poligonais planas a cada frame, consumindo ciclos de CPU repetitivos e produzindo contornos rígidos sem textura artística natural (papel aquarela, madeira, areia, relevo de carta).

## Decisão
1. **Materiais Compactos com Decoder Compartilhado por Bioma (Otimizado para 8 GB RAM / Vídeo Integrado):**
   - Adotar pirâmides latentes LDR compactas (`BCF1`, Belcour & Benyoub 2025) decodificadas por **um único MLP leve compartilhado por bioma** (`D=16`, ativação `LeakyReLU(0.1)` sem `exp()`, Matai et al. 2026), garantindo divergência $\mathcal{D}(X) \approx 0$ e armazenamento em disco < 1 MB.
   - **Execução Adaptativa (`HardwareTierAdvisor`):** em **GPUs integradas / 8 GB RAM (`Eco` / `Equilibrado`)**, o Shared Decoder pré-decodifica os materiais **uma única vez no carregamento da ilha (< 8 ms)** para um Atlas GPU `512×512` (~2 MB VRAM), reduzindo o shader de gameplay a 1 fetch + 26 ops ALU (≤ 6,0 ms/frame em Intel UHD 600 a 720p `1.0×` sem MSAA 4×!). Apenas em **GPUs dedicadas (`High`)** executa decodificação em tempo real por pixel.
2. **Paginação *Single-Biome Residency*, SDF Analítico 2D (`smin` + `fwidth`) & *Retained GPU Illustration Cache*:**
   - Manter residente em VRAM apenas o bioma ativo (liberando o anterior na `LoadingTransitionScene` em < 8 ms).
   - Renderizar UI, balões e cartas em **1 quad (2 triângulos)** via shader SDF analítico com `smin` polinomial e anti-aliasing `fwidth` (eliminando MSAA 4× em 2D), e assar ilustrações complexas em `RenderTexture2D` atlas (−75% submissões de CPU).
3. **Sistema de Cartas Táteis (`CardDeckRenderer`) & Inercialização + SoA Zero-Alloc:**
   - Cartas de seleção com inclinação 3D guiada por `VariationalSpring2D`, transições instantâneas $C^1$ via **Inercialização por Molas Criticamente Amortecidas**, entidades em **`SoAVisualWorld` zero-alloc (SIMD)** e controle preditivo **`AdaptiveFramePacer` (EWMA)**.

## Consequências
- **Positivas:** Estética suave, artística e natural ("storybook gouache") a 60 FPS estáveis em GPUs integradas escolares com baixíssima VRAM.
- **Trade-offs:** Exige shaders GLSL 330 testados com fallback seguro para modo software/headless.
