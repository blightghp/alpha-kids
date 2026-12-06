# Auditoria de Custo Computacional e Benchmarks — 8 GB RAM + Vídeo Integrado (Sem GPU Dedicada)

> **Meta de Engenharia Inegociável (Alpha Kids v2.0):**
> **Funcionamento liso a 60 FPS constantes em computadores simples de 8 GB de RAM sem placa de vídeo dedicada (Intel UHD / HD Graphics, AMD Radeon Vega integrada, Celeron/Pentium/Core i3/Ryzen 3, Windows 10/11).**

---

## 1. Realidade dos Benchmarks-Alvo (Brasil — Escolas & Residências)

Em um computador Windows 10/11 com **8 GB de RAM física e vídeo integrado (UMA — memória compartilhada entre CPU e GPU)**:

| Componente do Sistema (PC 8 GB RAM, sem dGPU) | Consumo Típico | Margem Restante |
|---|---|---|
| Windows 10/11 + Windows Defender + serviços base | 3,2 – 4,2 GB | ~3,8 – 4,8 GB |
| Reserva compartilhada da GPU Integrada (Intel UHD / Vega UMA) | 0,5 – 1,0 GB | ~2,8 – 4,0 GB |
| Outros apps abertos (navegador / sala de aula) | 1,0 – 1,5 GB | **~1,3 – 2,5 GB livres reais** |
| **Orçamento Seguro do Alpha Kids (Core — sem LLM)** | **≤ 180 MB RAM / ≤ 28 MB VRAM** | **Folga > 1 GB (zero swap/paginação!)** |
| **Orçamento Seguro do Alpha Kids (Pico com Gemma 3 270M sob demanda)** | **≤ 480 MB RAM (auto-descarga após 90 s)** | **Folga > 800 MB (zero travamento!)** |

### Perfis de Referência de Benchmark

| Perfil | Hardware Típico | Poder GPU Integrada (Real) | Largura de Banda UMA | Modo Padrão (`Auto`) | Meta FPS |
|---|---|---|---|---|---|
| **Benchmark A (Mínimo Escolar)** | Celeron N4020 / Pentium N5030 • **8 GB RAM** • **Intel UHD 600 (12 EUs)** | ~75 GFLOPS | ~19 GB/s (single-ch DDR4) | **`Eco` (720p `1.0×`, sem MSAA, Atlas Pré-Decodificado)** | **60 FPS** (< 8 ms GPU) |
| **Benchmark B (Doméstico Padrão)** | Core i3-8130U / i3-10110U / Ryzen 3 3250U • **8 GB RAM** • **Intel UHD 620 / Vega 3** | ~150–240 GFLOPS | ~25–34 GB/s | **`Eco` (720p `1.0×`, sem MSAA, Atlas Pré-Decodificado)** | **60 FPS** (< 4,5 ms GPU) |
| **Benchmark C (Notebook Integrado Moderno)** | Core i5-1135G7 / Ryzen 5 5500U • **12–16 GB RAM** • **Iris Xe / Vega 7** | ~650–900 GFLOPS | ~50–64 GB/s | **`Auto → Equilibrado` (900p `1.25×`, Atlas Pré-Decodificado)** | **60 FPS** (< 3,5 ms GPU) |
| **Benchmark D (Desktop / GPU Dedicada)** | ≥ 16 GB RAM • **GTX / RTX / RX / Arc** | > 3.000 GFLOPS | > 200 GB/s | **`High` (1080p `1.5×`, MSAA 4×, Shader BCF1 `D=16` tempo real)** | **60–144 FPS** (< 2,0 ms GPU) |

---

## 2. Gargalos Críticos Descobertos na Revisão do Planejamento (e Suas Correções)

A revisão matemática rigorosa dos documentos de planejamento originais detectou **4 gargalos que comprometeriam a fluidez em PCs de 8 GB / Intel UHD** caso fossem implementados literalmente sem ajuste de hardware:

### Gargalo 1 (CRÍTICO): `RenderScale = 1.5f` (1080p) + `MSAA 4×` fixos em `VirtualScreen` / `GameApp`
- **Cálculo:** Renderizar internamente a `1920×1080` (`2.073.600` pixels) em vez de `1280×720` (`921.600` pixels) custa **2,25× mais invocações de fragment shader e 2,25× mais banda de memória UMA**, e `MSAA 4×` multiplica o *bandwidth* de escrita em framebuffer e *resolve* em iGPUs single-channel.
- **Correção Aplicada AGORA na Etapa 1 (`HardwareTierAdvisor` + `HardwareProfileDetector`):**
  - Detecção automática de RAM, núcleos e `GL_RENDERER` na inicialização;
  - Em PCs **≤ 8 GB RAM ou vídeo integrado (Intel UHD/HD/Vega/Basic)**, `Auto` resolve automaticamente para **`Eco` (`RenderScale = 1.0f` = 720p nativo limpo, sem `MSAA 4×`)**, cortando o custo de preenchimento de GPU em **60%–75%** já na Etapa 1!
  - Na Etapa 2, o anti-aliasing analítico SDF (`fwidth`) e as fontes Lexend com mipmaps trilineares garantem bordas perfeitamente suaves em 720p **sem o peso do MSAA 4×**.

### Gargalo 2 (CRÍTICO): MLP Por Pixel (`D=32` com `SiLU`) na Etapa 2 / Etapa 4 em Intel UHD 600/620
- **Cálculo Exato de FLOPs:**
  - Um MLP `16 → 32 → 7` com `SiLU` executa `16×32 + 32×7 = 736 FMAs` (**1.472 FLOPs**) + **32 avaliações transcendentais `exp()`** + **4 fetches de textura** por pixel.
  - Em `1920×1080` (`2,07M` pixels), isso exige **3,05 GFLOPs/frame** → em uma **Intel UHD 620 (~150 GFLOPS reais)** custaria **~20,3 ms/frame** (caindo para ~35–40 FPS) e em uma **Intel UHD 600 (~75 GFLOPS reais)** custaria **> 40 ms/frame (~20 FPS)**!
- **Correção Arquitetural (Fiel aos 3 Artigos NTC — `2506.06040v1`, `2608.27888v1`, `2606.26913v1`):**
  - **Modo `Eco` & `Equilibrado` (Todos os Vídeos Integrados — Padrão em 8 GB):**
    - Mantemos a **compressão neural compacta em disco/executável** (pirâmides latentes BCF1 + 1 Shared Decoder por bioma = **< 1 MB no binário**), exatamente como em Fujieda & Harada `[FH24]` (NTBC) + Matai et al. (`2608.27888v1`).
    - **No carregamento da ilha (uma única vez, < 8 ms durante a `LoadingTransitionScene`!)**, o Shared Decoder MLP **pré-decodifica os materiais do bioma ativo para um Atlas GPU compacto (`512×512` em Eco ≈ 2 MB VRAM / `1024×1024` em Equilibrado ≈ 6 MB VRAM)**!
    - Durante o gameplay a **60 FPS**, o fragment shader faz apenas **1 leitura de textura + iluminação Stylized PBR-Toon / Papel analítica (~26 instruções ALU, ZERO `exp()`, ZERO MLP por frame!)**.
    - **Custo GPU resultante no Benchmark A (Intel UHD 600, 720p):**
      `921k pixels × 26 ops ≈ 24 MFLOPs/frame` → **`< 0,8 ms` de ALU + `~2,5 ms` de banda = ~3,5–5,5 ms totais por frame (60 FPS folgados!)**.
  - **Modo `High` (Apenas GPU Dedicada):**
    - Real-time Shared-Decoder BCF1 reduzido para **`D=16` com `LeakyReLU(0.1)`** (mesma ativação validada pela AMD em `2608.27888v1` §4 — elimina 100% dos `exp()`!), mantendo `< 2,5 ms` em GTX/RTX/RX/Arc.

### Gargalo 3 (CRÍTICO): Google Gemma 3 1B em PC de 8 GB RAM na Etapa 5
- **Cálculo Exato de Memória:**
  - `Gemma 3 1B Q4_K_M` (~780 MB) + KV Cache `ctx=2048` (~260 MB) + runtime `llama.cpp` (~150 MB) = **~1,19 GB** extras → somado ao jogo (~180 MB) e Windows 11 (4,2 GB) + iGPU (1 GB) + browser (1,5 GB) = **8,07 GB → SWAP EM DISCO E TRAVAMENTOS!**
- **Correção Arquitetural Obrigatória (Etapa 5 — `ADR-0008` revisado):**
  1. **Modelo Padrão para 8 GB RAM = `Google Gemma 3 270M-it (Q4_K_M)`:**
     - Pesos: **~175 MB** • KV Cache com `ContextSize = 512`: **~32 MB** • Overhead `llama.cpp`: **~55 MB** → **Total LLM = ~262 MB!**
     - Pico total do jogo + Gemma 3 270M em 8 GB RAM: **~440–480 MB** (confortavelmente dentro do orçamento seguro sem paginação!).
  2. **Portão Automático de RAM (`HardwareTierAdvisor`):**
     - `Gemma 3 1B` só é habilitado automaticamente em PCs com **≥ 12 GB de RAM e ≥ 4 núcleos** (`AllowLocalLlm1B`).
     - Em PCs `< 6,5 GB` livres/totais, opera em modo 100% determinístico (**≤ 160 MB RAM**).
  3. **Carregamento Preguiçoso + Auto-Descarga (Idle TTL 90 s) + Proteção de CPU:**
     - `Threads = Clamp(LogicalCores / 2, 1, 2)` em CPUs de 2–4 núcleos (nunca ocupa todos os núcleos!).
     - `ThreadPriority.BelowNormal` (prioridade estritamente abaixo do loop de 60 FPS e da thread de áudio `WinMmWavePlayer`!).
     - `GpuLayerCount = 0` em GPUs integradas (jamais compete por banda UMA com o OpenGL!).
     - Descarrega automaticamente o modelo da RAM após **90 segundos ocioso** (ex.: durante o meio de uma partida), devolvendo a RAM total do Alpha Kids para **< 160 MB**!

### Gargalo 4 (MÉDIO): Geometria 3D Imediata e Oceano na Etapa 4 + I/O a 60 FPS na Etapa 1
- **I/O a 60 FPS (`WelcomeOnboardingScene.cs:100`):** Corrigido AGORA na Etapa 1 (zero leitura de disco durante `OnDraw`).
- **Cache de Áudio (`WindowsSpeechService.cs`):** Limitado AGORA na Etapa 1 para **máx. 48 itens E 6 MB totais** (antes até 16 MB).
- **Orçamento 3D para Vídeo Integrado (Etapa 4):**
  - Malhas das 5 ilhas pré-agrupadas (**1 mesh estático por ilha = 5 draw calls** em vez das ~260 chamadas `DrawCube`/`DrawSphere`/`DrawCylinder` atuais!).
  - Teto de triângulos da cena inteira: **≤ 10.000 triângulos (`Eco`)** / **≤ 24.000 (`High`)**.
  - Oceano Gerstner: grade **40×28 (2.240 tris) com 2 oitavas** no modo `Eco` vs **72×48 (6.912 tris) com 4 oitavas** no modo `High`.
  - Sombras suaves por **contato analítico / blob projetado no shader** (0 passes extras de Shadow Map na iGPU!).

---

## 3. Medição Empírica Real no Executável Publicado (Host Real 7,8 GB RAM)

Executando o binário single-file publicado (`publish/win-x64/AlphaKids.exe`, cena **Mapa 3D** por 3 segundos a partir de cold-start) em máquina real com **7,8 GB de RAM físicos + Intel UHD Graphics**:

| Cenário Medido (`AlphaKids.exe` — Mapa 3D) | Peak Working Set | Private Commit RAM | Observação |
|---|---|---|---|
| **Antes da otimização** (`RenderScale 1.5×` + `MSAA 4×` + fontes 96/112 px) | `322,0 MB` | ~245 MB | Excesso de 2,25× pixels + 4 atlas de fontes gigantes |
| **Etapa 1 — Modo `Eco` automático** (`RenderScale 1.0×`, sem `MSAA 4×`, fontes 64/80 px) | **`208,2 MB`** *(inclui DLLs Windows/OpenGL)* | **`135,7 MB`** | **−113,8 MB de pico (−35,3%!)** |
| **Etapa 2 (`v1.4.0`) — Livro Mágico `Eco`** (Shaders GLSL SDF + BCF1 Atlas + Retained Cache + SoA + CardDeckRenderer) | **`190,3 MB`** | **`118,3 MB`** | **Cache VRAM = `0,9 MB` • Heap C# = `6,4 MB` • `GC0 +0` • 98,7% cache hit rate (235 hits / 3 tiles)!** |
| **Etapa 2 (`v1.4.0`) — Mapa 3D `Eco`** (Pipeline completo v1.4.0 em 720p `1.0×`) | **`201,9 MB`** | **`131,8 MB`** | **Mais leve que a Etapa 1 mesmo com shaders SDF + materiais BCF1 + caches GPU ativos!** |
| **Etapa 3 (`v1.5.0`) — Mapa Panorâmico Arraial `Eco`** (15s contínuos: XPBD bandeirinhas + RC 2D fogueira `320×180` + Flow Field + IK) | **`217,4 MB`** | **`139,5 MB`** | **Abaixo do orçamento de 148 MB! `SDF:ON RC2D:ON` • `CacheVRAM 0,5 MB` • `Managed 6,6 MB` • `GC0 +0` • `EWMA 8,0 ms` (`125 FPS`)!** |
| **Etapa 3 (`v1.5.0`) — Mapa Panorâmico Folclore `Eco`** (15s contínuos: RC 2D vaga-lumes + lanternas + Flow Field) | **`217,2 MB`** | **`136,7 MB`** | **Folga > 11 MB abaixo do teto de 148 MB; ~0,23 MB VRAM para lightmap 3-cascatas `320×180`!** |
| **Etapa 3 (`v1.5.0`) — Mapa Panorâmico Praia `Eco`** (15s contínuos: Ponte Pênsil XPBD + Bézier LUT + Flow Field + IK) | **`218,7 MB`** | **`138,3 MB`** | **Ponte pênsil física 4-substeps + borboletas em Flow Field $O(1)$ sem alocações GC!** |
| **Etapa 3 (`v1.5.0`) — Balões & Livro Mágico `Eco`** (15s contínuos: Cordas XPBD + RC 2D + 2-Bone IK Lalá + Flow Field) | **`215,8–218,2 MB`** | **`135,3–138,8 MB`** | **Binário single-file comprimido = `42,84 MB` (+30 KB sobre v1.4.0)!** |
| **Etapa 3.5 (`v1.5.5`) — Splash Praia `Auto` (`→ Médio`)** (12s contínuos: auto-detecção `Intel UHD` + `7,8 GB`) | **`224,7 MB`** | **`139,6 MB`** | **Abaixo do orçamento de 145 MB! `Diorama 5L (4,7 ms bake)` • `VRAM 3,9 MB` • `RC2D 320×180 (3c)` • `GC0 +0`!** |
| **Etapa 3.5 (`v1.5.5`) — Splash Praia `Baixo` (Ultra-Leve)** (12s contínuos: 3 camadas, `RC2D:OFF`, sem sombras) | **`218,6 MB`** | **`136,7 MB`** | **`VRAM 2,1 MB` • `Heap 6,3 MB` • `GC0 +0` • `EWMA 8,0 ms` (`125 FPS`) — ideal para PCs < 8 GB / vídeo legado!** |
| **Etapa 3.5 (`v1.5.5`) — Splash Praia / Folclore / Arraial `Médio` (Padrão 8 GB iGPU)** (12s contínuos) | **`223,4–224,9 MB`** | **`139,6–140,5 MB`** | **Linha de base 8 GB / iGPU validada em todos os biomas diorama com folga > 4 MB abaixo do teto de 145 MB!** |
| **Etapa 3.5 (`v1.5.5`) — Splash Praia `Alto` (900p 6L + Raios + Reflexos + RC2D 480p)** (12s contínuos) | **`256,8 MB`** | **`169,4 MB`** | **`VRAM 6,3 MB` • `Diorama 6L (5,3 ms bake)` • `RC2D 480×270 (3c)` • `GC0 +0`!** |
| **Etapa 3.5 (`v1.5.5`) — Splash Praia `Ultra` (1080p 6L + Micro-Atmosfera + RC2D 640p 4c)** (12s contínuos) | **`270,4 MB`** | **`177,8 MB`** | **`VRAM 9,1 MB` • `Diorama 6L (4,2 ms bake)` • `RC2D 640×360 (4c)` • `GC0 +0` • EXE único = `42,86 MB`!** |
| **Etapa 4 (`v1.6.0`) — Mapa 3D `Auto` (`→ Médio`, 720p, 2 oitavas Gerstner, SH L2, DQS Boto)** (12s contínuos) | **`220,2 MB`** | **`137,6 MB`** | **20,4 MB abaixo do teto de 158 MB! `9.840 tris / 30 DC` • `VRAM 1,0 MB` • `SH-L2:ON` • `TAA3D:OFF` • `GC0 +0` • CPU `6,3%`!** |
| **Etapa 4 (`v1.6.0`) — Mapa 3D `Baixo` (720p, 0 oitavas, ultra-leve)** (12s contínuos) | **`219,9 MB`** | **`137,2 MB`** | **`6.915 tris / 24 DC` • `VRAM 0,7 MB` • `Heap 6,5 MB` • `GC0 +0` • CPU `4,4%` (5,91 ms/f proc. total)!** |
| **Etapa 4 (`v1.6.0`) — Mapa 3D `Médio` (720p, 2 oitavas, padrão 8 GB iGPU)** (12s contínuos) | **`220,4 MB`** | **`137,8 MB`** | **`9.840 tris / 30 DC` (vs ~260 antigas!) • `VRAM 1,0 MB` • `UMA Ring 3,0 KB` • `GC0 +0` • CPU `5,0%`!** |
| **Etapa 4 (`v1.6.0`) — Mapa 3D `Alto` (900p, 3 oitavas + `TAA3D:1280×720`)** (12s contínuos) | **`276,9 MB`** | **`183,7 MB`** | **`16.246 tris / 30 DC` • `VRAM 12,0 MB` (3D TAA ativo, 2D Lexend 100% fora do TAA!) • `GC0 +0` • CPU `5,7%`!** |
| **Etapa 4 (`v1.6.0`) — Mapa 3D `Ultra` (1080p, 4 oitavas + `TAA3D:1280×720`)** (12s contínuos) | **`284,7 MB`** | **`188,3 MB`** | **`18.434 tris / 30 DC` • `VRAM 12,4 MB` • `GC0 +0` • CPU `5,0%` • EXE único comprimido = `42,89 MB`!** |
| **Etapa 4 (`v1.6.0`) — Baú 3D Resultado `Médio` / `Ultra` (Dojo Lid + 18 Moedas XPBD 3D)** (12s contínuos) | **`217,4 / 276,9 MB`** | **`135,2 / 185,2 MB`** | **`1.894 tris / 24 DC` • `VRAM 0,8 MB` (`Médio`) • `GC0 +0` • CPU `5,1% / 3,7%`!** |
| **Etapa 5 (`v1.8.0`) — Fábrica de Sons (`PhonemeBlend`) `Baixo` / `Médio` (8 GB iGPU)** (10s contínuos) | **`225,0 / 230,2 MB`** | **`138,8 / 141,8 MB`** | **AvgPriv `133,4 / 139,1 MB` (> 20 MB abaixo do teto de 162 MB!) • CPU `5,5% / 5,6%` • IA INT8 + Utility = 0 B GC!** |
| **Etapa 5 (`v1.8.0`) — Fábrica de Sons (`PhonemeBlend`) `Alto` / `Ultra`** (10s contínuos) | **`288,6 / 301,9 MB`** | **`187,9 / 197,2 MB`** | **AvgPriv `183,8 / 191,3 MB` • CPU `5,4% / 5,1%` • RC 2D 480p/640p + Cartas 3D SDF!** |
| **Etapa 5 (`v1.8.0`) — Adivinha do Saci (`RiddleRead`) & Painel do Educador `Médio`** (10s contínuos) | **`229,1 / 218,5 MB`** | **`139,9 / 135,2 MB`** | **AvgPriv `137,6 / 133,2 MB` • CPU `4,8% / 3,3%` • Síntese Offline + HTN + Elo/IRT ativos!** |
| **Etapa 5 (`v1.8.0`) — Mapa 3D `Médio` (Regressão Completa c/ 16 Jogos + `AlphaKids.AI`)** (10s contínuos) | **`227,2 MB`** | **`141,0 MB`** | **AvgPriv `139,0 MB` (+1,2 MB vs `v1.6.0`!) • CPU `6,4%` • EXE único compactado = `42,96 MB` (+70 KB vs `v1.6.0`)!** |
| **Etapa 6 (`v2.0.0`) — Splash `Auto` / `Baixo` / `Médio` (8 GB iGPU, c/ UpdateCheck + Registry + `.alphakids`)** (10s contínuos) | **`228,6–234,4 MB`** | **`139,9–143,8 MB`** | **AvgPriv `137,7–140,7 MB` (**29 MB abaixo do teto `170 MB`!**) • CPU `4,6%–5,3%`!** |
| **Etapa 6 (`v2.0.0`) — Splash `Alto` / `Ultra`** (10s contínuos) | **`289,1 / 300,7 MB`** | **`190,4 / 199,4 MB`** | **AvgPriv `185,0 / 194,2 MB` • CPU `6,0% / 5,3%` • RC 2D 480p/640p + Diorama 6L!** |
| **Etapa 6 (`v2.0.0`) — Mapa 3D & Educador `Sistema & IA` `Médio` (Final v2.0.0)** (10s contínuos) | **`228,6 / 229,1 MB`** | **`140,8 / 139,8 MB`** | **AvgPriv `138,5 / 137,6 MB` • CPU `4,5% / 5,3%` • Instalador Windows `AlphaKids-Setup-v2.0.0-win-x64.exe` = `38,09 MB`!** |
| **Revisão `v2.1.0` — Splash `Baixo` / `Médio` (8 GB iGPU, c/ 5 Trilhas Brasileiras + Voice Ducking + Legendas WCAG AAA)** (10s contínuos) | **`235,8 / 238,7 MB`** | **`146,4 / 150,1 MB`** | **AvgPriv `139,8 / 140,8 MB` (**29 MB abaixo do teto `170 MB`!**) • CPU `5,2% / 6,0%` • Áudio `< 1 MB`/bioma!** |
| **Revisão `v2.1.0` — Splash `Alto` / `Ultra` (Diorama 6L + RC 2D 480p/640p + Trilha Bossa Nova + Legendas)** (10s contínuos) | **`296,3 / 309,2 MB`** | **`194,2 / 204,0 MB`** | **AvgPriv `184,9 / 190,6 MB` • CPU `5,1% / 4,6%`!** |
| **Revisão `v2.1.0` — Mapa 3D / Adivinha do Saci / Educador `Médio` (8 GB iGPU, Final v2.1.0)** (10s contínuos) | **`234,9 / 245,5 / 235,7 MB`** | **`147,7 / 153,4 / 147,0 MB`** | **AvgPriv `138,5 / 146,3 / 140,0 MB` • CPU `4,9% / 5,9% / 3,9%` • Instalador `AlphaKids-Setup-v2.1.0-win-x64.exe` = `38,07 MB`!** |

---

## 4. Tabela Consolidada de Orçamento de Processamento por Etapa — Integrada às 16 Técnicas SOTA (Benchmark A: 8 GB RAM + Intel UHD 600)

Incluindo integralmente todas as técnicas dos 5 pilares de [STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md) (`SoAVisualWorld` 128 KB, `Single-Biome Residency`, `Radiance Cascades 2D` 3 cascatas ~1,2 MB, `InstanceRingBuffer` UMA 768 KB, vértices octaédricos 16 B, SH L2 108 B, TAA exclusivo 3D ~3,5 MB, XPBD/IK < 0,17 ms, Utility/HTN/INT8 < 0,04 ms e `AdaptiveFramePacer` EWMA):

| Etapa (Onda SOTA) | CPU / Frame | GPU / Frame (720p Eco) | Alocações GC / Frame | VRAM Total (UMA) | RAM Privada Base | RAM Pico (c/ IA sob demanda) | FPS Alvo (UHD 600) |
|---|---|---|---|---|---|---|---|
| **Etapa 1 (v1.3.0 — Medido)** | ~1,8 ms | ~2,4 ms | Baixo | ~14 MB | **`135,7 MB` (medido)** | — | **60 FPS** |
| **Etapa 2 (v1.4.0 — Medido: SoA + SDF + Atlas + Inercialização + EWMA)** | **~1,1 ms** *(−75%+ via Cache Atlas + SIMD SoA)* | ~3,5 ms *(SDF `fwidth`, 0 MSAA)* | **0 B/frame** *(testado)* | ~15 MB *(CacheVRAM `0,9 MB`)* | **`118,3–131,8 MB` (medido)** | — | **60 FPS** |
| **Etapa 3 (v1.5.0 — Medido: Mapa de Fases em Grafo + IK/FABRIK + XPBD + Flow Fields + RC 2D)** | **~1,4 ms** *(+0,17 ms IK/XPBD +0,02 ms Flow)* | **~4,6 ms** *(RC 2D `320×180` ~0,23 MB VRAM; degradável)* | **0 B/frame** *(testado)* | ~16 MB *(CacheVRAM `0,5 MB` + RC2D `0,23 MB`)* | **`135,3–139,5 MB` (medido)** | — | **60 FPS** *(125 FPS no host Intel UHD!)* |
| **Etapa 3.5 (v1.5.5 — Medido: Nivelamento `Baixo/Médio/Alto/Ultra` + 5 Fundos Diorama Retidos + Nova Tela Principal)** | **~1,5 ms** *(camadas estáticas em 1 draw call = ~0,1 ms)* | **~4,8 ms (`Médio`)** *(≤ 2,8 ms `Baixo`; `Alto`/`Ultra` em iGPU moderna/dGPU)* | **0 B/frame** *(testado)* | **`3,9 MB` (`Médio`)** *(`2,1 MB` Baixo / `6,3 MB` Alto / `9,1 MB` Ultra)* | **`136,7–140,5 MB` (`Baixo`/`Médio` medidos)** | — | **60 FPS constantes** *(125 FPS no host Intel UHD!)* |
| **Etapa 4 (v1.6.0 — Medido: 3D Octahedral 16 B + SH L2 + Vento GPU + Gerstner + DQS Boto + Hi-Z + UMA Ring + TAA 3D)** | **~1,5 ms** *(5 draw calls ilha + 0,00 ms vento GPU + Hi-Z 64×36)* | **~4,9 ms (`Médio`)** *(`9.840 tris / 30 DC`, SH L2 12 FMAs, 2 oitavas; `TAA3D` em Alto/Ultra)* | **0 B/frame** *(testado)* | **`1,0 MB` (`Médio`)** *(`0,7 MB` Baixo / `12,0 MB` Alto / `12,4 MB` Ultra)* | **`135,2–137,8 MB` (`Médio` medidos)** | — | **60 FPS constantes** *(125 FPS no host Intel UHD!)* |
| **Etapa 5 (v1.8.0 — Medido: 16 Jogos + Utility/HTN/Elo + INT8 MLP 648 B + `AlphaKids.AI` Gemma 3 Local)** | **~1,6 ms** *(INT8+Utility+HTN < 0,04 ms; 0 B GC; Gemma `BelowNormal` ≤2 threads)* | **~4,9 ms (`Médio`)** *(CPU total medida `3,3%–6,4%` em 8 threads)* | **0 B/frame** *(INT8 & Utility testados!)* | **`1,0–3,9 MB` (`Médio`)** | **`133,2–141,8 MB` (`Médio` medidos!)** | **≤ 460 MB** *(auto-unload 90 s testado)* | **60 FPS constantes** |
| **Etapa 6 (v2.0.0 — Medido: Golden Frame Q16.16 + Gerenciador Local + Instalador Windows + UpdateCheck + WCAG AAA)** | **~1,6 ms** *(CPU real `4,5%–5,3%` em 8 threads; Golden Frame bit-exact)* | **~4,9 ms (`Médio`)** *(folga > 11 ms p/ 16,67 ms)* | **0 B/frame** *(testado)* | **`1,0–3,9 MB` (`Médio`)** | **`137,6–143,8 MB` (`Médio` medidos!)** | **≤ 460 MB** *(auto-unload 90 s)* | **60 FPS constantes** |
| **Revisão v2.1.0 (Medido: Vozes Naturais DSP + Legendas WCAG AAA + 5 Trilhas Brasileiras `< 1 MB` + Voice Ducking + 16/16 IK)** | **~1,6 ms** *(síntese musical assíncrona off-thread; CPU `3,9%–6,0%` em 8 threads)* | **~4,9 ms (`Médio`)** *(legenda em 1 pill leve; 0 impacto na leitura)* | **0 B/frame** *(hot-path simulação)* | **`1,0–3,9 MB` (`Médio`)** *(áudio PCM16 `< 1 MB`/bioma)* | **`138,5–146,3 MB` (`Médio` medidos!)** | **≤ 460 MB** *(auto-unload 90 s)* | **60 FPS constantes** |

### Escada Preventiva de Proteção em Tempo Real (`DynamicQualityGovernor` + `AdaptiveFramePacer` — *Performance-First*, ADR-0011)
A partir da **Etapa 3.5**, o sistema adota **5 perfis oficiais** (`Automático`, `Baixo`, **`Médio` = linha de base 8 GB RAM + GPU integrada básica**, `Alto` e `Ultra`) com leitura direta da GPU local (`GL_RENDERER` / `GL_VENDOR`) e monitoramento contínuo por EWMA + P95 (acionamento em `EWMA > 13,8 ms` por 18 frames; retorno conservador em `EWMA < 10,2 ms` por 240 frames / 4 s):
- **Regra de Ouro:** O governador **sempre privilegia fluidez (60 FPS estáveis) acima da beleza gráfica**, desligando ou reduzindo elementos caros em degraus graduais sem jamais afetar tipografia Lexend 2D, contraste disléxico, input ou voz:
  - **Degrau 1:** Desliga micro-atmosfera (*god rays* / névoa volumétrica) e reduz fauna/partículas decorativas em 40% (−12% carga) — *0% impacto na leitura*.
  - **Degrau 2:** Desliga reflexos ondulados na água e reduz *Radiance Cascades 2D* (`640×360 → 320×180 → glow analítico`) + oceano 2 oitavas (−25% GPU) — *0% impacto na leitura*.
  - **Degrau 3:** Reduz escala do **passe 3D** para `0.85×` via `glViewport` (sem realocar textura!) e simplifica sombras projetadas para contato simples, mantendo **tipografia Lexend 2D em `1.0×` nativa** (−35% GPU) — *0% impacto na leitura*.
  - **Degrau 4 (Emergência):** Simulação secundária (XPBD/fauna) a 30 Hz interpolado mantendo UI, input e áudio/voz a 60 Hz (−50% carga) — *áudio e texto intactos!*

| Perfil Gráfico | Hardware Típico (Auto-Detecção) | Escala | Diorama & Sombras | RC 2D (GI) | VRAM Est. (Etapa 3.5 / 4) | GPU/Frame Alvo |
|---|---|---|---|---|---|---|
| **`Baixo`** | `< 8 GB` RAM / iGPU legada / software | `1.0×` | 3 camadas, sombra contato | Off (glow analítico) | `~14 / 18 MB` | **≤ 2,8 ms** |
| **`Médio` *(Padrão 8 GB iGPU)*** | **8 GB RAM + Intel UHD / Vega integrada** | `1.0×` | **5 camadas retidas + projeção suave** | `320×180` (3 casc.) | **`~20 / 28 MB`** | **≤ 4,8 / 5,7 ms** |
| **`Alto`** | Iris Xe / Radeon 680M–780M / GTX 1650–RTX 3050 (`≥ 12 GB`) | `1.25×` | 6 camadas + raios & reflexos na água | `480×270` (3 casc.) | `~34 / 46 MB` | **≤ 6,5 ms** |
| **`Ultra`** | GPU dedicada RTX/RX robusta (`≥ 16 GB`) | `1.5×` | 6 camadas + micro-atmosfera & decoder `D=16` | `640×360` (4 casc.) | `~54 / 72 MB` | **≤ 8,0 ms** |

> **Conclusão da Auditoria de Performance (Revisada Pós-Pesquisa SOTA):** A incorporação das 16 técnicas de baixo nível — **DOD SoA zero-alloc**, **Single-Biome Residency**, **Atlas Pré-Decodificado (`Eco`)**, **SDF 2D (`fwidth`) sem MSAA 4×**, **Vértices Octaédricos 16 B**, **SH L2 (108 B/ilha)**, **Vento Botânico em GPU (0 ms CPU)**, **Anel Triplo UMA**, **TAA restrito ao passe 3D**, **IA Determinística INT8 (< 12 KB)** e **Gemma 3 270M sob demanda com auto-descarga** — permite entregar estética e comportamento de estado da arte mantendo **folga > 60% do orçamento de frame (≤ 6,0 ms de 16,67 ms)**, **0 B/frame de GC**, **VRAM ≤ 30 MB** e **RAM ≤ 170 MB base / ≤ 480 MB pico**, garantindo funcionamento perfeitamente liso nos PCs de 8 GB sem GPU dedicada mais simples do mercado atual.
