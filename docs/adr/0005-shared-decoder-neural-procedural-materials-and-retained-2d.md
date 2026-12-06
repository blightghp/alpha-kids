# ADR-0005: Materiais Compactos Shared-Decoder (BCF1/AMD/Hypernetwork) e Pipeline 2D Smooth

- **Status:** Aceito (Especificado na Etapa 1; Implementação na Etapa 2 — v1.4.0)
- **Data:** 2026-12-05
- **Base Científica:** `arXiv:2506.06040v1`, `arXiv:2608.27888v1`, `arXiv:2606.26913v1`

## Contexto
Na v1.2, toda a arte 2D e UI é redesenhada em modo imediato por primitivas poligonais planas a cada frame, consumindo ciclos de CPU repetitivos e produzindo contornos rígidos sem textura artística natural (papel aquarela, madeira, areia, relevo de carta).

## Decisão
1. **Materiais Compactos com Decoder Compartilhado por Bioma (Otimizado para 8 GB RAM / Vídeo Integrado):**
   - Adotar pirâmides latentes LDR compactas (`BCF1`, Belcour & Benyoub 2025) decodificadas por **um único MLP leve compartilhado por bioma** (`D=16`, ativação `LeakyReLU(0.1)` sem `exp()`, Matai et al. 2026), garantindo divergência $\mathcal{D}(X) \approx 0$ e armazenamento em disco < 1 MB.
   - **Execução Adaptativa (`HardwareTierAdvisor`):** em **GPUs integradas / 8 GB RAM (`Eco` / `Equilibrado`)**, o Shared Decoder pré-decodifica os materiais **uma única vez no carregamento da ilha (< 8 ms)** para um Atlas GPU `512×512` (~2 MB VRAM), reduzindo o shader de gameplay a 1 fetch + 26 ops ALU (≤ 6,0 ms/frame em Intel UHD 600 a 720p `1.0×` sem MSAA 4×!). Apenas em **GPUs dedicadas (`High`)** executa decodificação em tempo real por pixel.
2. **Retained GPU Illustration Cache:**
   - Assar ilustrações e cartas complexas com contornos Bézier suaves e sombreamento pictórico em `RenderTexture2D` atlas, reduzindo ~75% das submissões de vértices por frame.
3. **Sistema de Cartas Táteis (`CardDeckRenderer`):**
   - Cartas de seleção com inclinação 3D guiada por `VariationalSpring2D`, sombras multi-camada suaves, molduras artísticas e medalhões ilustrados.

## Consequências
- **Positivas:** Estética suave, artística e natural ("storybook gouache") a 60 FPS estáveis em GPUs integradas escolares com baixíssima VRAM.
- **Trade-offs:** Exige shaders GLSL 330 testados com fallback seguro para modo software/headless.
