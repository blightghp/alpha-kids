# ADR-0011: Sistema de Nivelamento Gráfico 5-Perfis (*Performance-First*), Auto-Detecção de GPU Local e Fundos Diorama Multi-Camada com Nova Tela Principal

- **Status:** Aceito (Proposto na Sub-Etapa de Revisão Arquitetural pós-v1.5.0; implementação escalonada na **Etapa 3.5 / v1.5.5** e consumida em cascata nas Etapas 4–6)
- **Data:** 2026-12-05
- **Responsável:** Equipe Sênior de Engenharia de Software — Lexikognos Apoio A Educacao LTDA (`CNPJ 68.352.391/0001-47`)
- **Contexto Relacionado:** [V2_MASTER_PLAN.md](../V2_MASTER_PLAN.md), [PERFORMANCE_BENCHMARK_8GB_IGPU.md](../PERFORMANCE_BENCHMARK_8GB_IGPU.md), [MATH_AND_SYSTEMS_SPEC.md](../MATH_AND_SYSTEMS_SPEC.md), [ADR-0009](0009-dod-soa-uma-deterministic-loop-and-frame-pacing.md), [ADR-0010](0010-sdf-radiance-cascades-xpbd-ik-and-deterministic-int8-ai.md)

---

## 1. Contexto e Motivação

Após a conclusão bem-sucedida da **Etapa 3 (`v1.5.0`)**, identificamos duas evoluções estratégicas que devem ser incorporadas ao plano diretor **antes da Etapa 4 (Refinamento 3D Estilizado)** para evitar retrabalho e elevar drasticamente tanto a versatilidade de hardware quanto o impacto visual e emocional do produto:

1. **Nivelamento Gráfico Granular & Governador Dinâmico *Performance-First*:**
   - O modelo anterior (`Auto / Eco / High`) oferecia apenas dois extremos efetivos e não representava claramente a linha de base de mercado (**8 GB RAM + GPU integrada básica = `Médio`**) nem permitia desbloquear sistemas visuais mais ricos em hardware superior (`Alto` e `Ultra`) ou desativar seletivamente recursos em hardware muito modesto (`Baixo`).
   - Precisamos de um sistema de nivelamento gráfico moderno que **leia a GPU local**, classifique o equipamento automaticamente no arranque, exponha **chaves granulares de recursos gráficos** (`GraphicsFeatureFlags`) e **ajuste dinamicamente os recursos em tempo de execução sempre priorizando fluidez (60 FPS constantes) e conforto de leitura acima da beleza gráfica**.

2. **Repaginação Artística dos Fundos (*Diorama Multi-Camada*) & Nova Tela Principal (`SplashScene`) Coerente com a Preferência do Usuário:**
   - Os panos de fundo atuais (`WorldBackgrounds.cs`) e a tela inicial (`SplashScene.cs`) utilizam silhuetas geométricas chapadas com pouca profundidade, ausência de sombras projetadas e baixo nível de detalhamento arquitetônico/botânico; além disso, a tela inicial permanece fixa na praia, sem refletir a preferência de cenário escolhida pelo usuário na triagem ou no perfil.
   - Com os blocos já entregues nas Etapas 1–3 (shaders SDF 2D, atlas BCF1, cache retido GPU, *Radiance Cascades 2D*, XPBD e *Flow Fields*), podemos transformar os 5 biomas e a tela principal em **dioramas ilustrados ricos em 6 camadas, sombras de contato, reflexos animados e paralaxe suave** — mantendo o custo quase constante em 8 GB / iGPU (`Médio`) graças ao pré-cozimento das camadas estáticas em **`RetainedBackdropCache`**.

---

## 2. Decisão Arquitetural

### 2.1 Escala Oficial de 5 Perfis Gráficos (`GraphicsQualityTier` — Schema v4)

| Perfil | Hardware Alvo (Auto-Detecção) | Papel no Sistema |
|---|---|---|
| **`Auto` (Padrão Recomendado)** | Qualquer PC | Lê `GL_RENDERER`, `GL_VENDOR`, `GL_VERSION`, RAM total, núcleos lógicos e mede 60 frames de warm-up; escolhe o preset ideal (`Baixo`..`Ultra`) e habilita o **Governador Dinâmico *Performance-First***. |
| **`Low` (Baixo / Ultra-Leve)** | `< 8 GB` RAM, iGPUs antigas (Intel HD 4000/500, Celeron/Atom), renderizadores software (`llvmpipe`/`Microsoft Basic`) | Desativa iluminação global `RC 2D`, sombras projetadas complexas, reflexos na água e pós-efeitos; mantém 3 camadas limpas de fundo, SDF 2D essencial e **tipografia Lexend 100% nítida a 60 FPS**. |
| **`Medium` (Médio — Linha de Base Oficial)** | **8 GB RAM + GPUs integradas básicas** (Intel UHD 600/620/630, Vega 3/8 integrada) | **Preset de referência do projeto:** `720p 1.0×` (0 MSAA), Diorama completo em **5 camadas retidas** (`RetainedBackdropCache`), sombras de contato suaves, `RadianceCascades2D` (`320×180`, 3 cascatas), XPBD 4 sub-passos, Fauna em *Flow Field* (100% orçamento Eco), Atlas BCF1 pré-decodificado `512×512` e (na Etapa 4) 3D ≤ 10k tris + Oceano Gerstner 2 oitavas. |
| **`High` (Alto)** | iGPUs modernas (Intel Iris Xe, AMD Radeon 680M/780M/890M, Arc integrada) ou dGPUs de entrada (GTX 1650, RTX 2050/3050, RX 6400/6500) + `≥ 12 GB` RAM | Escala `1.25×`, Diorama completo em **6 camadas** com raios de sol suaves (*god rays*), reflexos ondulados na água, sombras projetadas multi-camada, `RadianceCascades2D` em `480×270` (3 cascatas refinadas), Fauna 135%, Atlas BCF1 `1024×1024` e (na Etapa 4) 3D ≤ 18k tris + Oceano Gerstner 3 oitavas + TAA 3D + CAS. |
| **`Ultra` (Ultra)** | GPUs dedicadas robustas (RTX 3060+/40xx/50xx, RX 6600+/7xxx/9xxx, Arc A750+/B580) + `≥ 16 GB` RAM | Escala `1.5×` (supersampling 1080p interno com Lexend vetorial nítida), Diorama **6 camadas + micro-atmosfera** (raios volumétricos, névoa deslizante, partículas de pólen/maré), `RadianceCascades2D` em `640×360` (4 cascatas + oclusão detalhada), decodificação neural BCF1 `D=16` em tempo real, Fauna 160% e (na Etapa 4) 3D ≤ 24k tris + Oceano Gerstner 4 oitavas com espuma e especularidade + TAA 3D + CAS. |

*(Migração retrocompatível de Schema v2/v3 → v4: perfis legados salvos como `Eco` mapeiam automaticamente para `Medium` quando em 8 GB/iGPU ou `Low` se explicitamente reduzido; `High` preserva `High`; `Auto` permanece `Auto`.)*

### 2.2 Matriz de Chaves de Elementos Gráficos (`GraphicsFeatureSet`)

Cada preset resolve uma estrutura imutável `GraphicsFeatureSet` (também editável individualmente em *Configurações Avançadas* para educadores/usuários técnicos):

| Elemento Gráfico Chave | `Low` | `Medium` *(8 GB iGPU)* | `High` | `Ultra` |
|---|:---:|:---:|:---:|:---:|
| **Escala Interna 2D/3D** | `1.0×` | `1.0×` | `1.25×` | `1.5×` |
| **Camadas de Diorama (`WorldBackgrounds`)** | 3 (simples) | 5 (retidas + movimento) | 6 (+ raios & reflexos) | 6 (+ micro-atmosfera) |
| **Sombras Projetadas & Contato** | Contato simples | Contato + projeção suave | Multi-camada | Multi-camada + AO suave |
| **Reflexos Animados na Água** | Off | Brilho especular leve | Reflexo ondulado | Reflexo ondulado + espuma |
| ***Radiance Cascades 2D* (GI)** | Off (glow analítico) | `320×180` (3 cascatas) | `480×270` (3 cascatas) | `640×360` (4 cascatas) |
| **Raios Crepusculares (*God Rays*) & Névoa** | Off | Sutil (1 passe) | Ativo | Volumétrico suave |
| **Física XPBD (Bandeirinhas/Pontes/Cordas)** | 2 sub-passos | 4 sub-passos | 4 sub-passos | 4 sub-passos + folhagem |
| **Fauna Viva (*Flow Fields* $O(1)$)** | 40% | 100% | 135% | 160% |
| **Atlas BCF1 / Decoder Neural** | Atlas `256×256` | Atlas `512×512` | Atlas `1024×1024` | Realtime `D=16` Shader |
| **3D Ilhas & Oceano *(Etapa 4)*** | ≤ 6k tris, plano | ≤ 10k tris, Gerstner 2 oit. | ≤ 18k tris, Gerstner 3 oit. + TAA 3D | ≤ 24k tris, Gerstner 4 oit. + TAA 3D |
| **Tipografia Lexend 2D / Contraste / Áudio** | **100% Nativo (Inviolável)** | **100% Nativo (Inviolável)** | **100% Nativo (Inviolável)** | **100% Nativo (Inviolável)** |

### 2.3 Auto-Detecção da GPU Local & Governador Dinâmico *Performance-First*

1. **Detecção no Arranque (`HardwareProfileDetector` + `GpuClassifier`):**
   - Lê `GL_RENDERER` (`0x1F01`), `GL_VENDOR` (`0x1F00`) e `GL_VERSION` (`0x1F02`) via `opengl32.dll` (pinado em `System32`), além de RAM física e contagem de núcleos lógicos.
   - Classifica a GPU em 4 faixas (`LegacyOrSoftware` → `Low`, `BaselineIntegrated` → `Medium`, `ModernIntegratedOrEntryDiscrete` → `High`, `PerformanceDiscrete` → `Ultra`), com teto de segurança por RAM (`< 7 GB` trava em `Low`; `< 11 GB` trava em `Medium` no modo `Auto` para impedir paginação no Windows!).
2. **Monitoramento Contínuo *Performance-First* (`DynamicQualityGovernor` sobre `AdaptiveFramePacer`):**
   - Mede `EWMA(β = 0,15)` e `P95` do tempo de quadro (0 B/frame no GC).
   - **Regra de ouro (*Performance acima de Beleza*):** Se o tempo suavizado superar `13,8 ms` por 18 frames consecutivos (ou se `P95 > 16,2 ms`), o governador desativa **um elemento gráfico por vez** na ordem de menor impacto pedagógico (`Micro-atmosfera / God Rays` → `Reflexos na água` → `Redução de Fauna` → `Redução/Fallback de RC 2D` → `Redução de Escala 3D via glViewport`), **mesmo que o usuário tenha escolhido `Alto` ou `Ultra` em um PC fraco** (quando o modo *Proteção 60 FPS* estiver ativo, padrão `ON`), garantindo experiência sempre fluida para a criança!
   - Recuperação conservadora com histerese (apenas quando `EWMA < 10,2 ms` por 240 frames = 4 segundos estáveis), evitando oscilações visuais (*pumping*) que prejudicariam crianças com dislexia.

### 2.4 Arquitetura dos 5 Backgrounds Diorama Multi-Camada & Nova Tela Principal (`SplashScene` v2)

1. **`RetainedBackdropCache` (O Segredo para Beleza de Estúdio em 8 GB / iGPU):**
   - As camadas de fundo estáticas complexas (céu com gradiente atmosférico multi-parada, montanhas/morros em perspectiva aérea, arquitetura cultural detalhada, casinhas, farol, dunas sombreadas e troncos estruturais) são renderizadas **uma única vez por bioma** em um `RenderTexture2D` retido sob a política *Single-Biome Residency* (`1280×720` = ~3,6 MB VRAM em `Medium`, `1600×900` em `High`, `1920×1080` em `Ultra`, descartado ao trocar de bioma!).
   - A cada frame, o jogo desenha o backdrop retido em **1 draw call (~0,1 ms)** e sobrepõe apenas as **camadas vivas animadas**: nuvens volumétricas SDF, raios de sol/lua, água com reflexos especulares ondulados, folhagens/coqueiros articulados com sombra projetada no solo, bandeirinhas/cipós em XPBD, fauna em *Flow Field* e iluminação global `RadianceCascades2D`!
   - **Zona Central Calma Inviolável:** toda a riqueza artística enquadra a profundidade e as margens, preservando um contraste limpo, acolhedor e livre de ruído visual no centro onde ficam letras, sílabas e cartões de leitura (BDA / WCAG AAA).
2. **Coerência com a Preferência de Cenário do Usuário:**
   - A preferência selecionada pela criança na Triagem (`IntakeTriage` → `ChildProfile.PreferredTheme`) ou trocada pelo seletor visual discreto de bioma no menu passa a governar o cenário vivo da **Tela Principal (`SplashScene`)**, **Seleção de Perfil** e **Carregamento**, criando senso imediato de pertencimento afetivo.
3. **Nova Tela Principal Cinematográfica (`SplashScene` v2):**
   - Substitui o layout atual simplificado por um **Mirante/Diorama Brasileiro Completo** em profundidade: paisagem detalhada do bioma favorito (padrão: Baía Tropical com morros, farol com feixe giratório em `RC 2D`, deck de madeira em primeiro plano com sombras projetadas, jangada baiana refletida nas ondas, coqueiros multi-camada balançando com nervuras e sombras na areia, bandeirinhas/lanternas em XPBD, nuvens volumétricas SDF) e **Lalá, Tico Tucano, Caju Sapinho e Pipoca o Boto** integrados fisicamente com sombras de contato reais, respingos d'água e acompanhamento suave do olhar/gestos!

---

## 3. Posicionamento no Plano em Cascata (Quando Implantar)

- **Etapa 3.5 (Onda 2.5 — `v1.5.5`, imediatamente ANTES da Etapa 4):**
  1. Implantar o **Sistema de Nivelamento Gráfico 5-Perfis (`Auto / Low / Medium / High / Ultra`) + `GpuClassifier` + `DynamicQualityGovernor` (*Performance-First*) + Schema v4 + UI em `SettingsScene`**.
  2. Implantar **`RetainedBackdropCache` + Repaginação Artística dos 5 Biomas Diorama em 6 Camadas** (com sombras, reflexos e escalonamento nativo por preset).
  3. Implantar a **Nova Tela Principal Cinematográfica (`SplashScene` v2)** integrada à preferência de cenário do usuário (`PreferredTheme` + alternador rápido de bioma) e corrigir o rótulo de versão dinâmica no modal *Sobre*.
- **Etapa 4 (Onda 3 — `v1.6.0`):** Consome diretamente `GraphicsFeatureSet` para escalar malhas 3D (6k / 10k / 18k / 24k tris), Oceano Gerstner (0 / 2 / 3 / 4 oitavas), TAA 3D e decodificação neural `D=16` nos 4 presets.
- **Etapas 5 e 6 (`v1.8.0` / `v2.0.0`):** Todos os 6 novos minijogos herdam automaticamente os Dioramas Multi-Camada e o Governador Dinâmico; o profiler `--perf` valida os 4 perfis (`Low`, `Medium` 8 GB/iGPU, `High` e `Ultra`) com telemetria completa.

---

## 4. Consequências e Riscos Mitigados

- **Benefício:** Elimina retrabalho antes da Etapa 4, transforma imediatamente a primeira impressão do jogo (`SplashScene` e todos os cenários), protege computadores fracos com `Low`/`Medium` + rebaixamento automático *performance-first*, e libera gráficos ainda mais ricos e cinematográficos em PCs com GPUs intermediárias/dedicadas (`High`/`Ultra`).
- **Risco de VRAM na política *Single-Biome Residency*:** `RetainedBackdropCache` consome apenas ~3,6 MB em `Medium` (`1280×720 RGBA8`) e descarrega automaticamente o bioma anterior ao trocar de ilha — mantendo o total de VRAM em **~20 MB** (bem abaixo do teto de 30 MB).
- **Conformidade:** Nenhuma menção a marcas, jogos ou aplicativos de terceiros; arquitetura 100% original em C# / GLSL 330 a partir de primeiros princípios.
