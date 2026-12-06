# Síntese Científica e Plano de Economia de Processamento Gráfico e Físico

> **Documento de Arquitetura de Pesquisa Aplicada — Alpha Kids v2.0**
> **Base:** Análise técnica integral dos 5 artigos científicos anexados (6 manuscritos: `2506.06040v1`, `2608.27888v1`, `2606.26913v1`, `2605.16395v1/v2` e `2203.00806v5`), complementada pela investigação aprofundada em 5 pilares de baixo nível ([STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md)) para hardware de **8 GB de RAM unificada e vídeo integrado**.
> **Objetivo:** Extrair princípios matemáticos, arquiteturais e de hardware para produzir gráficos 2D/3D suaves, artísticos e fisicamente naturais com **máxima economia de CPU, GPU e VRAM** em computadores escolares e domésticos comuns.

---

## 1. Mapa de Síntese dos 5 Artigos Científicos

| # | Artigo | Contribuição Central | Insight Aplicado ao Alpha Kids v2.0 | Ganho de Eficiência / Qualidade |
|---|---|---|---|---|
| **1** | **Belcour & Benyoub (Intel Labs, HPG 2025)** — *Hardware Accelerated Neural Block Texture Compression with Cooperative Vectors* (`arXiv:2506.06040v1`) | Armazena múltiplos canais PBR (albedo, normal, roughness, AO) em pirâmides de texturas LDR compactas (`BCF1`: $W\times H, W/2, W/4, W/8$) com **deslocamento de meio texel** nas camadas pares para eliminar artefatos de bloco, decodificadas por um **MLP compacto (1 camada oculta, $D=16..32$)** compatível com filtragem anisotrópica/bilinear de hardware | Substituir texturas pesadas ou cores sólidas chapadas por **pirâmides latentes micro-compactas** (64×64..16×16) por superfície, decodificando albedo pictórico + micro-normal + rugosidade de papel/areia/folha diretamente no fragment shader OpenGL 3.3 | **> 14× a 27× redução de memória** (< 4 MB VRAM total para todos os 5 mundos + cartas), mantendo textura rica e filtragem suave em qualquer zoom |
| **2** | **Matai, Ikeda, Lipski & Harada (AMD Research, 2026)** — *Thread-Efficient Decoding for Neural Texture Compression* (`arXiv:2608.27888v1`) | Demonstra que ter 1 MLP por textura causa severa **divergência de threads/waves na GPU** ($\mathcal{D}(X) > 1$). Propõe **Decoder MLP Compartilhado por cluster semântico de materiais** + **Agenda de Congelamento Gradual por Cosseno** ($\lambda(e)$ a partir de 50% do treino), reduzindo divergência em **25%–52%** e acelerando o decode em **5× a 8.48×** | **1 único shader/decoder MLP compartilhado por bioma** (Praia, Floresta, Arraial, Rio, Folclore) e **1 decoder compartilhado para o sistema de Cartas/UI**. Todos os pixels de uma ilha/cena executam o **mesmo fluxo de instruções sem branching por textura** ($\mathcal{D}(X) \approx 0$) | **Zero divergência de warp/wave na GPU**, eliminando passes extras de classificação de tiles (`ClassificationA/B`) e economizando até **8×** em tempo de fragment shader em iGPUs |
| **3** | **Belcour (Intel Corp., EGSR 2026)** — *Neural Texture Compression using Hypernetworks* (`arXiv:2606.26913v1`) | Usa uma **Hypernetwork** para gerar latentes + pesos de MLP sem otimização lenta por material, com duas extensões cruciais: **(a) Múltiplas Cabeças de Decodificação** ($D_h \in \{16, 32, 64\}$ para o mesmo latente — escalando qualidade/custo sem duplicar VRAM) e **(b) Super-Resolução de Material** (treinar com entrada `mip1` e perda em `mip0` para sintetizar grãos e detalhes finos de alta frequência) | Arquitetura **Multi-Head LOD** (`GraphicsQualityTier.Eco` usa decoder $D_h=16$ ou analítico simplificado; `High` usa $D_h=32$) compartilhando exatamente os mesmos mapas latentes compactos; **super-resolução procedural/neural** adiciona fibra de papel aquarela, grão de areia e nervura de folha sem aumentar resolução das texturas | **Mesmo binário portátil e mesma VRAM** servem desde notebooks educacionais modestos (Eco) até PCs modernos (High) com nitidez artística consistente |
| **4** | **Li, Huang, Gong, Wang, Yang & Wang (SJTU / Doxi AI, 2026)** — *OrbiSim: World Models as Differentiable Physics Engines* (`arXiv:2605.16395v1` & `v2`) | **Arquitetura Desacoplada Dinâmica–Visão**: separa rigorosamente o núcleo físico orientado a objetos (`OrbiSim-Dynamics`: estado explícito $x_t$, atributos estáticos $\bar{x}$, modulação por parâmetros ambientais $\bar{x}_w$) do renderizador (`OrbiSim-Vision` condicionado no estado e mapas espaciais). Evita deriva física em horizontes longos e permite simulação unificada de corpos rígidos, articulados e deformáveis | **Separação total entre `AlphaKids.Game/Engine/Physics` (Dynamics Core) e Camada de Renderização (2D/3D Vision Core)**. Entidades do jogo (ilhas, palmeiras articuladas, bandeirinhas flexíveis, boto, avatar caminhando, cartas flutuantes, baú 3D) evoluem como **tokens físicos leves** em CPU ($O(N)$) e apenas projetam suas poses suaves para os shaders | **CPU extremamente econômica (< 1 ms para física de toda a cena)**, zero acoplamento entre lógica de animação e código Raylib, reutilização do mesmo núcleo em 2D e 3D |
| **5** | **Howell, Le Cleac'h, Brüdigam, Chen, Sun, Kolter, Schwager & Manchester (Stanford / CMU / TUM, 2025)** — *Dojo: A Differentiable Physics Engine for Robotics* (`arXiv:2203.00806v5`) | Apresenta **(a) Integrador Variacional** derivado do Princípio da Mínima Ação de Hamilton com **quatérnios unitários nativos** (conservação superior de energia/momento e estabilidade mesmo em taxas baixas até **20 Hz**) e **(b) Parâmetro de Caminho Central $\kappa$** que controla de forma contínua e analítica a suavidade do contato ($\kappa$ alto = amortecimento macio e elástico; $\kappa \to 0$ = contato rígido sem penetração) | Substituir integrações Euler instáveis e `MathF.Sin` mecânicos por **Integrador Variacional + Contato Suave parametrizado por $\kappa$**: $\kappa$ alto para cartas táteis, balões, mascote elástico e tampa do baú; $\kappa$ baixo para os pés da Lalá pousando firmemente sobre cada estação do mapa espacial de fases em grafo e terrenos 3D sem afundar | **Animações organicamente naturais, sem jitter nem explosão numérica** mesmo quando o PC oscila entre 30 e 60 FPS; 100% determinístico e sem sub-stepping caro |

---

## 2. Estratégia de Economia de Processamento (Hardware Budget)

A combinação sinérgica dos 5 artigos nos permite atingir estética artística nível estúdio indie/AAA estilizado com orçamento de hardware compatível com escolas públicas e notebooks domésticos brasileiros:

```mermaid
flowchart LR
  subgraph CPU["CPU Budget (< 4 ms / frame)"]
    DYN["Dynamics Core (OrbiSim + Dojo)<br/>• Tokens leves de estado x_t<br/>• Integrador Variacional estável a 20–60 Hz<br/>• Bézier LUT O(1) para trilhas de fases"]
    CACHE["Retained Illustration Cache<br/>• Renderiza ícones/fundos estáticos 1× em Atlas<br/>• Zero retesselação por frame (-75% draw calls)"]
  end

  subgraph GPU["GPU Budget (≤ 6,0 ms / frame em Intel UHD 600 — 8 GB RAM)"]
    LAT["Pirâmides Latentes Compactas (BCF1)<br/>• < 1 MB em disco / binário<br/>• 1 Shared Decoder por bioma"]
    MLP["Decodificação Adaptativa ao Hardware<br/>• Eco/iGPU (Padrão 8 GB): Pré-decodifica 1× no Load → Atlas 512² (~2 MB VRAM)<br/>• High (GPU Dedicada): Shared-Decoder tempo real D=16 LeakyReLU"]
    NPR["Stylized PBR-Toon + Oceano Gerstner<br/>• Eco: 720p 1.0×, sem MSAA, ≤ 10k tris, 2 oitavas<br/>• 0 passes extras de shadow map"]
  end

  DYN -->|"Poses & Tokens x_t"| NPR
  CACHE -->|"Atlas Texture Blit"| NPR
  LAT --> MLP --> NPR
```

### Metas Mensuráveis de Desempenho (Revisadas após Auditoria 8 GB RAM / iGPU — ver `PERFORMANCE_BENCHMARK_8GB_IGPU.md`)

| Métrica | v1.2 (Original) | Meta v2.0 (Eco — 8 GB RAM + Intel UHD 600/620 / Vega 3) | Meta v2.0 (High — ≥ 12 GB + GPU dedicada) |
|---|---|---|---|
| **Resolução Interna (`RenderScale`)** | 1080p (`1.5×`) + MSAA 4× fixos | **720p (`1.0×`), sem MSAA 4×** *(−60% a −75% banda GPU)* | **1080p (`1.5×`) + MSAA 4×** |
| **FPS Alvo** | 60 FPS (cenas simples) | **60 FPS constantes (mesmo em Celeron + UHD 600)** | **60–144 FPS constantes** |
| **Tempo de Frame CPU** | ~2,5–6 ms (retesselação 2D) | **≤ 2,5 ms** | **≤ 2,0 ms** |
| **Tempo de Frame GPU** | ~2 ms (primitivas sem shader) | **≤ 6,0 ms** *(Atlas pré-decodificado, 0 MLP/pixel)* | **≤ 2,5 ms** *(Shared-Decoder D=16 LeakyReLU)* |
| **VRAM Total (UMA)** | ~14 MB | **≤ 30 MB** *(Atlas 512² = ~2 MB)* | **≤ 48 MB** |
| **RAM Base (sem LLM)** | ~95 MB | **≤ 170 MB** | **≤ 185 MB** |
| **RAM Pico (com IA local sob demanda)** | — | **≤ 480 MB** *(Gemma 3 270M, ctx=512, auto-unload 90 s)* | **≤ 1,1 GB** *(Gemma 3 1B opcional)* |
| **Tamanho do Executável Portátil** | ~42–85 MB | **< 65 MB** (core sem LLM) | Pacote Gemma 270M opcional à parte (~175 MB) |

---

## 3. Tradução Prática para OpenGL 3.3 / Raylib-cs (.NET 9)

Como o Alpha Kids utiliza **Raylib-cs 8.1 sobre OpenGL 3.3** (garantindo compatibilidade universal com qualquer GPU Windows dos últimos 12 anos, inclusive Intel HD/UHD sem suporte a Vulkan Cooperative Vectors), traduzimos os insights dos artigos de forma pragmaticamente fiel:

1. **Do Cooperative Vectors (`2506.06040v1`) + Shared Decoder (`2608.27888v1`) + NTBC `[FH24]` → Decodificação Híbrida para iGPU:**
   - **Análise de FLOPs crítica:** Rodar um MLP `D=32` com `SiLU` (`exp()`) por pixel em 1080p custaria `~20–40 ms` em Intel UHD 600/620 (quebrando 60 FPS).
   - **Solução adotada:** Em **GPUs integradas / 8 GB RAM (`Eco` / `Equilibrado`)**, o Shared Decoder MLP decodifica as pirâmides latentes compactas **uma única vez ao entrar na ilha (< 8 ms)** para um Atlas GPU `512×512` (~2 MB VRAM), reduzindo o fragment shader de gameplay a **1 fetch + 26 ops ALU (< 6 ms totais em UHD 600!)**. Apenas em **GPUs dedicadas (`High`)** ativa-se o modo tempo real por pixel com **`D=16` e `LeakyReLU(0.1)`** (sem `exp()`, mesma ativação de `2608.27888v1` §4, divergência $\mathcal{D}(X) = 0$).
2. **Do Treino Offline com Gradual Cosine Freezing (`2608.27888v1`) + Hypernetwork Multi-Head (`2606.26913v1`) → Pipeline de Compilação de Materiais Pictóricos:**
   - Um utilitário matemático próprio de build-time (otimizador numérico offline por descida de gradiente, não enviado ao usuário final) ou sintetizador analítico de coeficientes de materiais comprime paletas de superfícies brasileiras (areia da praia, madeira de barco, folhagem amazônica, barro de fogueira, pedra folclórica, papel aquarela) em tabelas de pesos `D=16` e `D=32` + mapas latentes minúsculos embutidos no recurso do jogo.
3. **Do Dojo (`2203.00806v5`) + OrbiSim (`2605.16395v2`) + XPBD/IK/Inercialização (`STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md`) → `AlphaKids.Domain/Simulation` em C# Puro:**
   - Núcleo variacional já construído e testado na Etapa 1 em C# sem alocação no hot-path (`struct`/pool), entregando estabilidade incondicional a 20–144 Hz, conservação de energia nas molas e saltos, quatérnios sem gimbal lock e parâmetro de maciez $\kappa$ ajustável — estendido nas Etapas 2–4 com **Inercialização por Molas Criticamente Amortecidas**, **2-Bone IK / FABRIK**, **XPBD (4 sub-passos × 1 iteração)**, **Dual Quaternion Skinning** e **Vento Botânico em Vertex Shader**.
4. **Sinergia com os 5 Pilares de Baixo Nível (`STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md`):**
   - O pipeline NTC + Variacional acopla-se diretamente à arquitetura **DOD SoA zero-alloc**, **Single-Biome Residency**, **Octahedral Normals (16 B/vértice)**, **Anel Triplo UMA com Fences**, **SDF 2D (`smin` + `fwidth`)**, **Harmônicos Esféricos L2 (108 B/ilha)** + **Radiance Cascades 2D (3 cascatas)**, **TAA *Variance-Clipped* apenas no passe 3D** e **Controlador Preditivo de *Frame Pacing* (EWMA)** — veja [ADR-0009](adr/0009-dod-soa-uma-deterministic-loop-and-frame-pacing.md) e [ADR-0010](adr/0010-sdf-radiance-cascades-xpbd-ik-and-deterministic-int8-ai.md).

---

## 4. Referências dos Artigos Analisados

1. Belcour, L., & Benyoub, A. (2025). *Hardware Accelerated Neural Block Texture Compression with Cooperative Vectors*. High-Performance Graphics (HPG 2025), `arXiv:2506.06040v1`.
2. Matai, J., Ikeda, S., Lipski, L., & Harada, T. (2026). *Thread-Efficient Decoding for Neural Texture Compression*. AMD Research, `arXiv:2608.27888v1`.
3. Belcour, L. (2026). *Neural Texture Compression using Hypernetworks*. Eurographics Symposium on Rendering (EGSR 2026), `arXiv:2606.26913v1`.
4. Li, J., Huang, J., Gong, J., Wang, Q., Yang, X., & Wang, Y. (2026). *OrbiSim: World Models as Differentiable Physics Engines for Embodied Intelligence*. SJTU / Doxi AI, `arXiv:2605.16395v1` e `v2`.
5. Howell, T. A., Le Cleac'h, S., Brüdigam, J., Chen, Q., Sun, J., Kolter, J. Z., Schwager, M., & Manchester, Z. (2025). *Dojo: A Differentiable Physics Engine for Robotics*. Stanford / CMU / TUM, `arXiv:2203.00806v5`.
