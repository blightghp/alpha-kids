# ADR-0009: Arquitetura DOD (SoA Zero-Alloc), UMA Zero-Copy, Loop de Passo Fixo Determinístico e *Adaptive Frame Pacing*

- **Status:** Aceito (Especificado pré-Etapa 2; Implementação progressiva nas Etapas 2, 4 e 6)
- **Data:** 2026-12-05
- **Base Científica:** [STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](../STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md) (Pilares 1 e 5) — Acton (2014), Fabian (2018), Drepper (2007), Cigolle et al. (2014), Everitt et al. (2014), Fiedler (2004), Goldberg (1991), Vlachos (2015).

## Contexto
O Alpha Kids v2.0 precisa operar a **60 FPS constantes, sem *micro-stuttering* e com teto rigoroso de RAM/VRAM** em computadores simples com **8 GB de memória unificada (UMA) e vídeo integrado (Intel UHD 600/620, AMD Vega 3, sem GPU dedicada)**, onde CPU e GPU disputam a mesma largura de banda DDR4 e pausas de Garbage Collector ou cópias redundantes de buffers comprometem imediatamente a fluidez e a sincronia de voz para crianças com dislexia.

## Decisão
Adotar, a partir de fundamentos matemáticos e de arquitetura de memória projetados sob medida em C# / OpenGL 3.3 (sem depender de motores comerciais ou frameworks externos):

1. **Design Orientado a Dados (`SoAVisualWorld` — Etapa 2):**
   - Substituir coleções OOP dispersas de partículas, cartas dinâmicas, vaga-lumes, borboletas e nós de mapa por **arenas pré-alocadas em *Structure of Arrays* (SoA)** contíguas (alinhadas a 64 bytes) com *swap-and-pop* $O(1)$ e atualização vetorizada via `Vector<float>` (SIMD).
   - **Regra Zero-Allocation no Hot-Path:** 0 bytes/frame alocados no heap gerenciado durante `Update`/`Draw`, eliminando pausas de GC Gen0/Gen1.
2. **Compressão Geométrica Compacta e Paginação Estrita por Bioma (Etapas 2 e 4):**
   - **Single-Biome Residency:** apenas o atlas pré-decodificado (`512×512` em Eco) e as malhas do bioma ativo permanecem residentes em VRAM; ao trocar de ilha, a `LoadingTransitionScene` libera o bioma anterior e decodifica o novo sob demanda (< 8 ms).
   - **Vértices 3D Compactos (16 B/vértice):** normais codificadas por **projeção octaédrica (`int8×2`, 2 bytes)** e rotações comprimidas via **Smallest-Three Quaternions (4 bytes)**, reduzindo o tráfego de leitura de vértices na UMA em ~66%.
3. **Transferência UMA Zero-Copy com Anel Triplo + Fences (`InstanceRingBuffer` — Etapa 4):**
   - Em GPUs integradas com suporte a `GL_ARB_buffer_storage`, usar um buffer persistente mapeado em 3 fatias em anel (~768 KB totais) sincronizado por `glFenceSync` / `glClientWaitSync`, eliminando cópias RAM → RAM e *pipeline stalls*.
   - Em drivers OpenGL 3.3 legados sem a extensão, degradar transparentemente para *buffer orphaning* (`glBufferData(NULL)`).
4. **Loop de Passo Fixo com Acumulador, Interpolação Visual e Determinismo Numérico (Etapa 2):**
   - Executar física e simulação em passo fixo $h_{\text{fix}} = 1/60\text{ s}$ com teto `maxFrameDt = 0.05 s` (anti-espiral da morte) e interpolação visual $\alpha = \text{accum}/h_{\text{fix}}$ entre `PrevPose` e `CurrPose`.
   - Adotar **ponto fixo Q16.16** (`int32`, escala $2^{16}$) ou IEEE-754 estrito com ordem determinística de iteração por ID para lógica crítica, sementes pedagógicas e testes automatizados de replay *"Golden Frame"*.
5. **Controlador Preditivo de *Frame Pacing* (`AdaptiveFramePacer` — Etapas 2 e 6):**
   - Ring buffer fixo de 60 amostras (zero alocação) calculando EWMA ($\beta = 0.15$) e P95 do tempo de quadro.
   - Degradação graciosa **preventiva** antes de atingir 16,67 ms (dispara acima de 13,5 ms por 12 quadros; recupera abaixo de 10,5 ms por 180 quadros — histerese anti-oscilação) em 4 degraus que **jamais** reduzem a nitidez da tipografia Lexend 2D, responsividade de input ou continuidade do áudio/voz.
   - Mudanças dinâmicas de resolução reutilizam o mesmo `RenderTexture2D` alterando apenas `glViewport` / sub-retângulo UV (**zero realocação de textura em runtime**).

## Consequências
- **Positivas:** Redução drástica de *cache misses* e banda UMA; zero engasgos de GC; teto constante de VRAM (< 30 MB) independente da quantidade de ilhas; reprodutibilidade determinística para diagnóstico escolar; 60 FPS constantes mesmo sob interferência de processos em segundo plano do Windows.
- **Trade-offs:** Exige disciplina de engenharia no hot-path (proibição de LINQ/boxing/interpolação de strings em `Update`/`Draw`) e validação automatizada de alocações e determinismo na CI.
