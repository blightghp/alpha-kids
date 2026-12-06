# ADR-0010: Pipeline SDF 2D, Iluminação Global Econômica (SH L2 + RC 2D), Reconstrução Temporal 3D, Cinemática/XPBD e IA Determinística INT8

- **Status:** Aceito (Especificado pré-Etapa 2; Implementação em 4 Ondas nas Etapas 2–6)
- **Data:** 2026-12-05
- **Base Científica:** [STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](../STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md) (Pilares 2, 3 e 4) — Quilez (2008–2024), Ramamoorthi & Hanrahan (2001), Sannikov (2023–2024), Greene et al. (1993), Salvi (2016), Bollo (2016/2018), Holden (2020), Aristidou & Lasenby (2011), Macklin & Müller (2016/2020), Kavan et al. (2007/2008), Habel et al. (2007), Mark & Lewis (2015), Humphreys (2013), Treuille et al. (2006), Teschner et al. (2003), Jacob et al. (2018), Pelánek (2016).

## Contexto
Para atingir visual artístico de nível estúdio de animação, física orgânica e inteligência pedagógica verdadeiramente responsiva dentro do orçamento de **8 GB de RAM compartilhada + GPU integrada (≤ 6,0 ms GPU / ≤ 2,5 ms CPU / ≤ 30 MB VRAM)**, não basta simplificar técnicas pesadas: é necessário substituir força bruta (MSAA 4×, ray tracing, shadow maps múltiplos, bancos gigantes de keyframes, LLMs sempre residentes) por formulações matemáticas analíticas, coerência temporal e estruturas compactas sob medida.

## Decisão
Incorporar aos pilares gráficos, cinemáticos e cognitivos das Etapas 2 a 6:

1. **Geometria Implícita 2D SDF + `smin` + Anti-Aliasing `fwidth` (Etapa 2):**
   - Renderizar cartas táteis, botões, balões de fala, medalhões e trilhas orgânicas com **1 quad (2 triângulos)** em shader SDF analítico com *smooth minimum* polinomial (`smin`) e anti-aliasing por derivadas de tela (`fwidth`), gerando sombra difusa, borda e brilho especular no mesmo passe e eliminando a necessidade de MSAA 4× em 2D.
2. **Iluminação Global Econômica Dual (Etapas 3 e 4):**
   - **3D (Etapa 4) — Harmônicos Esféricos L2:** irradiância difusa de céu, sol e rebote da água comprimida em **9 coeficientes RGB (108 bytes por ilha)** avaliados em ~12 FMAs no fragment shader.
   - **2D (Etapa 3) — *Radiance Cascades 2D* compacto:** 3 cascatas hierárquicas em buffer 1/4 (`320×180`, ~1,2 MB VRAM, < 1,2 ms GPU) para iluminação indireta mágica sem ruído (fogueira do Arraial, vaga-lumes do Folclore, brilho do Livro Mágico), com degradação graciosa para glow analítico no Nível 2 do `AdaptiveFramePacer`.
3. **Culling Hierárquico + Reconstrução Temporal *Variance-Clipped TAA* Exclusiva no Passe 3D (Etapa 4):**
   - Culling antecipado em CPU (Frustum SIMD + Cone de Normais + mini Hi-Z `64×36`) antes de submeter instâncias.
   - Em cenas 3D, aplicar deslocamento sub-pixel **Halton(2, 3)** + acumulação temporal em espaço **YCoCg** recortada pela elipse de variância $3\times 3$ ($\gamma = 1.0$) + nitidez leve (5-tap CAS) **exclusivamente no render target 3D** (~3,5 MB VRAM).
   - **Regra Inegociável de Acessibilidade para Dislexia:** toda tipografia Lexend, cartas e UI 2D são sempre compostas **após** o passe temporal, em resolução nativa `1.0×` nítida — **zero borrão temporal em letras**.
4. **Animação Procedural, Cinemática e Física de Restrições (Etapas 2, 3 e 4):**
   - **Inercialização por Molas Criticamente Amortecidas (Etapa 2):** transições instantâneas $C^1$ em $O(1)$ para expressões da Lalá, avatar percorrendo as trilhas das ilhas e cartas, avaliando sempre apenas 1 estado ativo.
   - **2-Bone IK Analítico + FABRIK Multi-Cadeia (Etapa 3):** Lalá aponta fisicamente para a sílaba/carta de dica em tempo real; pés do avatar acompanham curvas do mapa; espinha do boto-cor-de-rosa flexiona naturalmente no salto.
   - **XPBD com Compliance $\alpha$ e 4 Sub-Passos × 1 Iteração (Etapas 3 e 4):** unifica simulação estável de bandeirinhas juninas, barbantes de balões, pontes elásticas e pilhas de estrelas/moedas do Baú 3D em < 0,15 ms CPU (~32 KB SoA).
   - **Dual Quaternion Skinning (8 floats/osso) + Vento Botânico 100% em Vertex Shader (Etapa 4):** deformação sem colapso de volume para fauna 3D e vegetação orgânica animada em GPU com **0,00 ms de CPU**.
5. **IA Interna Determinística de Microssegundos + Micro-Rede INT8 Pura (Etapas 3 e 5):**
   - **Flow Fields $O(1)$ (`32×18`, ~4,6 KB) + Spatial Hashing & Códigos de Morton (Etapa 3):** fauna decorativa (borboletas, vaga-lumes, peixes) desvia organicamente das áreas de cartas e texto (protegendo a leitura na dislexia!), e a *Areia Mágica* valida traços em $O(1)$.
   - **Utility AI Contínua (IAUS — `UtilityTutorBrain`) + Planejador HTN Pedagógico (`PedagogicalHtnPlanner`, < 0,03 ms) (Etapa 5):** tutoria empática orgânica da Lalá e sequenciamento coerente de micro-arcos por fase.
   - **Micro-Classificador Cognitivo INT8 Puro (`16→24→6`, ~550 bytes `sbyte[]`, aritmética inteira pura sem float, < 0,005 ms) + BKT-Elo/IRT (Etapa 5):** detecta precocemente fadiga visual, hesitação auditiva ou chute impulsivo com **0,0005 MB de RAM**, reservando o **Google Gemma 3 270M local** (ADR-0008) exclusivamente para geração assíncrona de texto criativo em pt-BR.

## Consequências
- **Positivas:** Eleva drasticamente o acabamento visual, orgânico e pedagógico mantendo o orçamento consolidado em **CPU ≤ 2,5 ms, GPU ≤ 6,0 ms (Intel UHD 600), VRAM ≤ 30 MB e RAM base ≤ 170 MB** — além de entregar inteligência adaptativa genuína mesmo quando o pacote opcional Gemma 3 não estiver instalado.
- **Trade-offs:** Exige separação disciplinada entre passe 3D (TAA) e passe 2D (nativo), validação de limites angulares no IK/FABRIK e calibração rigorosa (com testes unitários de invariantes) dos pesos INT8 e curvas de utilidade.
