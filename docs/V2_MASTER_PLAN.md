# Alpha Kids v2.0 — Plano Diretor de Engenharia em Cascata (Master Plan)

> **Programa de Evolução Arquitetural, Gráfica, Sonora, Física e de Inteligência Artificial**
> **Responsável Técnico:** Equipe Sênior de Engenharia de Software — **Léxikognos Apoio à Educação LTDA** (CNPJ 68.352.391/0001-47)
> **Plataforma Alvo:** C# / .NET 9 • OpenGL 3.3 / GLSL (via binding fino Raylib-cs) • Windows 10/11 (win-x64 portátil e offline-first)
> **Restrição Estrutural de Hardware:** **8 GB de RAM unificada/compartilhada e vídeo integrado básico = perfil padrão `Médio`** (com perfil `Baixo` para sistemas mais simples e desbloqueio automático/manual para `Alto` e `Ultra` em GPUs intermediárias/dedicadas, sempre priorizando 60 FPS acima da beleza gráfica — [STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md), [ADR-0009](adr/0009-dod-soa-uma-deterministic-loop-and-frame-pacing.md), [ADR-0010](adr/0010-sdf-radiance-cascades-xpbd-ik-and-deterministic-int8-ai.md), [ADR-0011](adr/0011-adaptive-graphics-tier-matrix-and-diorama-backdrops.md)).
> **Princípio de Execução:** **Desenvolvimento em Etapas Grandes em Cascata (Etapas 1 → 2 → 3 → 3.5 → 4 → 5 → 6)**, com auditoria formal, bateria automatizada de testes, build publicável e validação explícita entre cada etapa.

---

## 1. Visão Executiva e Objetivos Estratégicos (v1.2 → v2.0)

O Alpha Kids v1.2 entregou uma base funcional completa em Clean Architecture com 10 tipos de exercício, 5 ilhas 3D, triagem adaptativa e identidade visual. A geração **v2.0** eleva o produto ao patamar de software educacional de classe mundial em seis frentes sinérgicas, mantendo **zero dependência de nuvem**, **privacidade total de crianças (LGPD)** e **alta economia de processamento** para rodar a 60 FPS constantes até em notebooks escolares com GPU integrada:

| Pilar | Diagnóstico v1.2 | Alvo v2.0 | Etapa |
|---|---|---|---|
| **1. Voz e Narração (pt-BR)** | Voz SAPI5 única (`Microsoft Maria Desktop`), ritmo arrastado (`Rate -3/-1`), sem opção rápida de silenciar narração | **3 personas jovens e fluidas** (Lalá Jovem, Lucas Jovem, Bia Suave) via WinRT OneCore + SSML + DSP de presença/corte de silêncio + cache 0 ms + **botão global de ligar/desligar narração** | **Etapa 1** |
| **2. Conteúdo Científico-Pedagógico** | Cartões mencionavam nomes de autores/obras específicos | Conhecimento neurocientífico e pedagógico **100% preservado**, sem citações nominais a autores restritos, validado por teste automatizado | **Etapa 1** |
| **3. Núcleo Matemático-Físico Desacoplado** | Animações baseadas em senoides isoladas por cena | **Motor Variacional (Dojo) + Tokens Desacoplados (OrbiSim) + Curvas Bézier por Comprimento de Arco** reutilizável por 2D, Cartas, Mapa de Fases e 3D | **Etapa 1** |
| **4. Gráficos 2D Smooth, Memória DOD & Cartas *(Onda 1)*** | Primitivas geométricas chapadas; OOP com alocações; retesselação de ícones por frame | **Loop de Passo Fixo Determinístico + `SoAVisualWorld` Zero-Alloc (SIMD) + Shaders SDF 2D (`smin`/`fwidth`) + Atlas Pré-Decodificado por Bioma (*Single-Biome Residency*) + Cache Retido GPU + Inercialização Criticamente Amortecida + `AdaptiveFramePacer` (EWMA) + Cartas Táteis 3D** | **Etapa 2** |
| **5. Ilhas & Mapa Espacial de Fases em Grafo *(Onda 2)*** | Clicar na ilha inicia sessão linear sem noção espacial de fases | **Mapa Panorâmico Interativo de Fases e Trilhas em Grafo** (estações sequenciais e ramificadas conectadas por trilhas sinuosas Bézier, avatar caminhando/saltando entre etapas, bandeirinhas hasteáveis, desvios de remediação, fases bônus secretas e portão mestre) + **2-Bone IK & FABRIK** + **XPBD 4-Substeps** + ***Flow Fields* $O(1)$ & *Spatial Hashing*** + ***Radiance Cascades 2D*** leve | **Etapa 3** |
| **5B. Nivelamento Gráfico 5-Perfis & Fundos Diorama + Nova Tela Principal *(Onda 2.5)*** | Apenas `Eco`/`High`; panos de fundo geométricos simples e tela inicial básica fixa na praia | **Sistema de Nivelamento Gráfico (`Automático / Baixo / Médio [8 GB iGPU] / Alto / Ultra`) com leitura de GPU local e Governador Dinâmico *Performance-First*** + **5 Biomas Diorama Artísticos em 6 Camadas (`RetainedBackdropCache`, sombras, reflexos, movimento)** coerentes com a preferência do usuário + **Nova Tela Principal Cinematográfica (`SplashScene` v2)** | **Etapa 3.5** |
| **6. Refinamento 3D Estilizado em iGPU *(Onda 3)*** | Primitivas cruas (`DrawCube`/`DrawSphere`) sem iluminação, culling ou água shader | **Malhas Esculpidas com Vértices Compactos 16 B (*Octahedral Normals*) + Harmônicos Esféricos L2 (108 B/ilha) + Vento Botânico em Vertex Shader (0 ms CPU) + *Dual Quaternion Skinning* + Culling Frustum/Cone/Hi-Z + Anel Triplo UMA + TAA *Variance-Clipped* só no passe 3D + Oceano Gerstner**, totalmente escalonado pelos presets `Baixo/Médio/Alto/Ultra` da Etapa 3.5 | **Etapa 4** |
| **7. 16 Exercícios + IA Determinística INT8 + Gemma 3 *(Onda 4)*** | 10 minijogos; motor puramente baseado em regras estáticas | **16 sistemas de exercícios (+6) + *Utility AI* (IAUS) & *HTN* Pedagógico (< 0,03 ms) + Micro-Rede Neural INT8 Pura (< 1 KB `sbyte[]`, < 0,005 ms) + BKT-Elo/IRT + Google Gemma 3 270M Local sob demanda (auto-descarga 90 s, SHA-256)** | **Etapa 5** |
| **8. Telemetria, Determinismo & Release v2.0 *(Onda 4)*** | Sem profiler, sem replay determinístico nem gerenciador de pacotes | **Budget ≤ 6,0 ms GPU / ≤ 2,5 ms CPU / ≤ 30 MB VRAM / 0 B GC hot-path (Intel UHD 600), Profiler `--perf`, Replay *"Golden Frame"* (Q16.16), Gerenciador Local (Gemma/Piper) + Auditoria BDA/WCAG AAA e Release v2.0.0** | **Etapa 6** |

---

## 2. Arquitetura em Cascata (Dependências entre Etapas)

```mermaid
flowchart TB
  E1["ETAPA 1 (v1.3.0) — CONCLUÍDA & AUDITADA<br/>• Master Plan, SOTA Low-Spec Research (5 Pilares), Math Spec, AppSec & ADRs 0004–0010<br/>• Motor de Voz Natural 3-Perfis (OneCore+SSML+DSP) + Narração ON/OFF<br/>• HardwareTierAdvisor + Eco 1.0x (-114 MB RAM medidos) + Saneamento Pedagógico<br/>• Núcleo Matemático-Físico (Dojo Variational + OrbiSim Tokens + Bézier LUT)"]
  E2["ETAPA 2 (v1.4.0 — Onda 1) — CONCLUÍDA & AUDITADA<br/>• Fixed-Timestep Accumulator + Q16.16/IEEE-754 + SoAVisualWorld Zero-Alloc (SIMD)<br/>• SDF 2D (smin + fwidth AA) + Single-Biome Atlas (BCF1) + Retained Cache (-75% CPU)<br/>• Inercialização Criticamente Amortecida + AdaptiveFramePacer (EWMA + --perf HUD)<br/>• Sistema Avançado de Cartas Táteis 3D (CardDeckRenderer) & Rework de Ilustrações"]
  E3["ETAPA 3 (v1.5.0 — Onda 2) — CONCLUÍDA & AUDITADA<br/>• Domínio: Grafo de Fases e Trilhas por Ilha (IslandStageMap, 35 fases) + IslandMapScene<br/>• Mapa Panorâmico de Estações/Trilhas Bézier, Bandeiras, Desvios Bônus & Avatar<br/>• 2-Bone IK + FABRIK (Lalá apontando dicas, pés no terreno)<br/>• XPBD 4-Substeps (bandeirinhas, balões, pontes) + Flow Fields O(1) & RC 2D"]
  E35["ETAPA 3.5 (v1.5.5 — Onda 2.5) — CONCLUÍDA & AUDITADA (ADR-0011)<br/>• Nivelamento Gráfico 5-Perfis: Automático / Baixo / Médio (8 GB iGPU) / Alto / Ultra<br/>• Auto-Detecção GPU Local (GL_RENDERER/VENDOR) + Governador Dinâmico Performance-First<br/>• Repaginação Artística dos 5 Fundos em Dioramas 6-Camadas (RetainedBackdropCache, Sombras, Reflexos)<br/>• Nova Tela Principal Cinematográfica (SplashScene v2) coerente com preferência de cenário"]
  E4["ETAPA 4 (v1.6.0 — Onda 3) — CONCLUÍDA & AUDITADA<br/>• Malhas 3D Esculpidas com Vértices Compactos 16 B (Octahedral Normals)<br/>• Shader 3D PBR-Toon + Harmônicos Esféricos L2 (108 B/ilha) + Oceano Gerstner<br/>• Vento Botânico 100% Vertex Shader (0 ms CPU) + Dual Quaternion Skinning + XPBD Baú<br/>• Culling Frustum/Cone/Hi-Z + Anel Triplo UMA + TAA 3D escalonado em Baixo/Médio/Alto/Ultra"]
  E5["ETAPA 5 (v1.8.0 — Onda 4A) — CONCLUÍDA & AUDITADA<br/>• +6 Novos Sistemas de Exercícios (10 → 16 Minijogos)<br/>• Utility AI (IAUS) + HTN Pedagógico (< 0,03 ms) + Micro-MLP INT8 Puro (< 1 KB)<br/>• Motor Híbrido BKT + Elo/IRT (Pelánek) + Detecção Precoce de Fadiga Disléxica<br/>• Google Gemma 3 270M Local (Q4_K_M, auto-descarga 90s, SHA-256, Guardrails)"]
  E6["ETAPA 6 (v2.0.0 — Onda 4B) — CONCLUÍDA & AUDITADA<br/>• Profiler --perf (EWMA/P95/0 B GC) + Replay Determinístico Golden Frame Q16.16<br/>• Instalador/Desinstalador Windows (Inno Setup 6), Pasta Oculta .alphakids & Update Check<br/>• Gerenciador Local (Gemma/ONNX SHA-256) + Auditoria BDA/WCAG AAA & Release v2.0.0"]
  E7["REVISÃO v2.1.0 — CONCLUÍDA & AUDITADA<br/>• Vozes Naturais pt-BR (DSP 0% distorção, normalizador fônico, fix taxa SAPI5)<br/>• Legendas Globais Sincronizadas WCAG AAA (~14:1) em 16 Cenas e 16 Minijogos<br/>• 5 Trilhas Brasileiras Atmosféricas (< 1 MB/bioma) + Voice Ducking Automático<br/>• Auditoria Ponto a Ponto, 2-Bone IK 16/16, Revisão Gramatical & Instalador v2.1.0"]

  E1 --> E2
  E1 --> E3
  E2 --> E3
  E2 --> E35
  E3 --> E35
  E35 --> E4
  E35 --> E5
  E4 --> E6
  E5 --> E6
  E6 --> E7
```

---

## 3. Detalhamento Completo das 6 Etapas

### ETAPA 1 — Fundação Arquitetural v2.0, Motor de Vozes Naturais, Controle de Narração & Núcleo Matemático-Físico *(v1.3.0)*
**Objetivo:** Resolver imediatamente o problema de áudio arrastado e falta de variedade vocal/silenciamento, higienizar referências nominais mantendo 100% da ciência, produzir todos os artefatos de engenharia sênior e implantar o núcleo matemático-físico desacoplado que alimentará as Etapas 2, 3 e 4.

- **Entregáveis de Engenharia, Segurança & Benchmark:**
  - `docs/V2_MASTER_PLAN.md` (este documento)
  - `docs/STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md` (investigação científica profunda nos 5 pilares sob 8 GB UMA / iGPU — 16 técnicas + Plano de Experimentação em 4 Ondas)
  - `docs/RESEARCH_SYNTHESIS_GRAPHICS_PHYSICS.md` (estudo técnico dos 5 artigos anexos)
  - `docs/MATH_AND_SYSTEMS_SPEC.md` (equações formais e sistemas de todas as 6 etapas)
  - `docs/APPSEC_AUDIT_REPORT.md` (auditoria completa AppSec / LGPD / CWE / OWASP LLM)
  - `docs/PERFORMANCE_BENCHMARK_8GB_IGPU.md` (auditoria matemática e empírica de CPU/GPU/VRAM/RAM para PCs de 8 GB sem placa de vídeo dedicada)
  - ADRs `0004`, `0005`, `0006`, `0007`, `0008`, `0009` e `0010`
  - `HardwareTierAdvisor` + `HardwareProfileDetector` + `VirtualScreen.RenderScale` dinâmico (`1.0×` Eco sem MSAA em PCs de 8 GB / vídeo integrado; `1.25×` iGPU moderna; `1.5×` GPU dedicada)
  - Atualização de `docs/ARCHITECTURE.md`, `docs/ROADMAP.md`, `SECURITY.md`, `README.md`, `CHANGELOG.md`
- **Entregáveis de Conteúdo Pedagógico:**
  - Remoção integral de citações nominais a autores específicos (e títulos de obras vinculadas) em `NeuroLiteracyInsights.cs`, `IntakeTriage.cs`, `LoadingTransitionScene.cs`, `SplashScene.cs`, docs e testes, preservando **100% dos 42 conhecimentos científicos, históricos e afetivos**.
  - Teste automatizado de regressão garantindo conformidade contínua.
- **Entregáveis de Áudio & Voz (`AlphaKids.Domain`, `AlphaKids.Application`, `AlphaKids.Infrastructure`, `AlphaKids.Game`):**
  - `VoicePersona` (`LalaJovem`, `LucasJovem`, `BiaSuave`) + `VoicePersonaCatalog` + `GraphicsQualityTier` (`Auto`, `Eco`, `High`) em `ProfileSettings` (Schema v2 com migração transparente de perfis v1).
  - Novo contrato `ISpeechService` com `VoicePersona Persona`, `bool Enabled` (liga/desliga narração instantaneamente), `IReadOnlyList<VoicePersonaDescriptor> AvailablePersonas`, e `SpeakPreview(VoicePersona)`.
  - Arquitetura em camadas (`IVoiceSynthesizerBackend`):
    1. `WinRtOneCoreSpeechBackend` (Windows 10/11 WinRT `Windows.Media.SpeechSynthesis`, destravando `Microsoft Maria` + `Microsoft Daniel` + vozes Naturais do Windows 11, com SSML 1.1 nativo).
    2. `Sapi5SpeechBackend` (fallback seguro com SSML e taxas corrigidas `0 / +2 / +4`).
    3. Slot arquitetural pronto para `PiperOnnxVoiceBackend` (Etapa 6).
  - `VoiceProsodyDsp`: corte automático de silêncio inicial/final (elimina o atraso arrastado de 250–450 ms do Windows TTS), filtros biquad IIR de brilho/presença juvenil, filtro passa-alta de limpeza sub-110 Hz, normalizador RMS suave anti-clipping e micro-fade anti-estalo.
  - `WinMmWavePlayer`: player assíncrono de baixíssima latência via `winmm.dll` com cancelamento imediato e cache LRU em RAM (64 falas = 0 ms em repetições).
  - Nova tela `SettingsScene` com **botão grande Narração Ligada/Desligada**, **3 cartões de voz interativos com prévia ao clicar**, velocidades recalibradas (`Suave 0.96×`, `Natural 1.15×`, `Dinâmica 1.32×`), além de **controle rápido de Narração ON/OFF** na barra superior do Menu, Mapa e Sessão!
- **Entregáveis do Núcleo Matemático-Físico (`AlphaKids.Game/Engine/Physics`):**
  - `VariationalSpring1D`, `VariationalSpring2D`, `VariationalBody3D` (integrador variacional de Dojo com conservação de energia, quatérnios unitários e parâmetro de suavidade de contato $\kappa$).
  - `CubicBezierPath2D` com tabela LUT de comprimento de arco ($s \mapsto u$) e tangentes suaves (base para o mapa espacial interativo de fases e trilhas da Etapa 3 e traçados orgânicos da Etapa 2).
  - `DynamicsWorld` e `EntityDynamicsToken` (arquitetura desacoplada inspirada no OrbiSim: estado físico separado da camada visual).
- **Portão de Auditoria (Gate E1):**
  - `dotnet build -c Release` com 0 warnings (`TreatWarningsAsErrors=true`)
  - 100% dos testes passando (existentes + novos testes de Voz/DSP/SSML/Migração/Física Variacional/Bézier/Conformidade sem autores)
  - Capturas headless verificando visualmente Menu, Configurações (3 vozes + Narração ON/OFF) e Carregamento Educativo
  - Publicação `win-x64` single-file + commit + push + GitHub Release `v1.3.0-etapa1` → **PARAR E AGUARDAR AVALIAÇÃO.**

---

### ETAPA 2 — Onda 1: Fundação DOD Zero-Alloc, Motor Gráfico Smooth 2D (SDF/Atlas), Inercialização, Frame Pacing & Cartas Táteis *(v1.4.0 — CONCLUÍDA)*
**Cascata sobre Etapa 1:** Consome `DecoupledDynamicsWorld`, `VariationalSpring2D`, `CubicBezierPath2D` e `HardwareTierAdvisor` (`GraphicsQualityTier`). Baseada integralmente na **Onda 1** de [STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md), [ADR-0005](adr/0005-shared-decoder-neural-procedural-materials-and-retained-2d.md), [ADR-0009](adr/0009-dod-soa-uma-deterministic-loop-and-frame-pacing.md) e [ADR-0010](adr/0010-sdf-radiance-cascades-xpbd-ik-and-deterministic-int8-ai.md).
- **Loop de Passo Fixo Determinístico & Arquitetura DOD *Zero-Allocation* (`Engine/Core` + `Engine/SoA`):**
  - **Fixed-Timestep Accumulator + Interpolação Visual:** simulação em $h_{\text{fix}} = 1/60\text{ s}$ com teto anti-espiral `maxFrameDt = 0.05 s`, interpolação $\alpha = \text{accum}/h_{\text{fix}}$ entre `PrevPose` e `CurrPose`, e tipo de ponto fixo **`Fixed16` (Q16.16)** para trajetórias e sementes 100% reprodutíveis.
  - **`SoAVisualWorld` (< 500 linhas em C# puro):** arenas pré-alocadas contíguas (*Structure of Arrays* alinhadas a 64 B, ~128 KB fixos para até 2.048 entidades) com *swap-and-pop* $O(1)$ e atualização vetorizada via `Vector<float>` (SIMD) para partículas, estrelas, vaga-lumes, borboletas, bolhas e cartas — **0 bytes/frame alocados no GC** (< 0,05 ms CPU)!
- **Controlador Preditivo de *Frame Pacing* (`AdaptiveFramePacer`):**
  - Ring buffer fixo de 60 amostras calculando EWMA ($\beta=0.15$) e P95; aciona degradação preventiva em 4 degraus acima de `13,5 ms` (recuperação com histerese abaixo de `10,5 ms` por 180 frames) variando `glViewport`/UV sobre o mesmo `RenderTexture2D` (**zero realocação de textura**), **jamais** degradando tipografia Lexend 2D, input ou áudio!
- **Pipeline de Materiais Compactos & *Single-Biome Residency* (Artigos `2506.06040v1` + `2608.27888v1` + `2606.26913v1`):**
  - Codificação de materiais pictóricos em **pirâmides latentes LDR compactas + 1 *Shared Decoder* por bioma** (< 1 MB em disco/binário).
  - **Paginação Estrita por Bioma (*Single-Biome Residency*):** apenas o bioma ativo permanece residente em VRAM; na troca de ilha (`LoadingTransitionScene`), libera o bioma anterior e pré-decodifica o novo (< 8 ms) para um **Atlas GPU `512×512` (~2 MB VRAM em `Eco` / `1024×1024` em `Equilibrado`)**; durante o gameplay, 1 fetch + ~26 ops ALU (ZERO `exp()`, ≤ 3,8 ms GPU em Intel UHD 600!). Apenas em GPU dedicada (`High`) ativa decodificação em tempo real `D=16` com `LeakyReLU(0.1)` ($\mathcal{D}(X) \approx 0$).
- **Motor 2D Smooth SDF (`smin` + `fwidth`) & *Retained Illustration Cache*:**
  - Shader SDF analítico 2D unificado (1 quad = 2 triângulos por carta/botão/balão) com *smooth-minimum* polinomial (`smin`) e anti-aliasing `fwidth` — produzindo bordas mais suaves que MSAA 4× em 720p `1.0×`, sombra gaussiana analítica, contorno colorido e grão de papel aquarela no mesmo passe!
  - Cache retido em `RenderTexture2D` atlas para os 52 ícones de palavras e 24 figurinhas redesenhados com primitivas SDF orgânicas e contornos Bézier suaves (−75% de CPU por frame).
- **Inercialização Criticamente Amortecida & Sistema Avançado de Cartas (`CardDeckRenderer`):**
  - Transições instantâneas $C^1$ em $O(1)$ (*Spring-Damper Inertialization*, Bollo/Holden) para todas as expressões da Lalá e retorno tátil das cartas (avaliando sempre apenas 1 estado ativo).
  - Cartas colecionáveis com inclinação 3D guiada por `VariationalSpring2D`, brilho metálico suave (foil sheen), molduras temáticas por bioma e micro-animações orgânicas.

---

### ETAPA 3 — Onda 2: Ilhas Vivas com Mapa Espacial Interativo de Fases em Grafo, Cinemática IK/FABRIK, XPBD, *Flow Fields* & *Radiance Cascades 2D* *(v1.5.0 — CONCLUÍDA)*
**Cascata sobre Etapas 1 e 2:** Consome `CubicBezierPath2D` (LUT), `SoAVisualWorld`, shaders SDF 2D, Inercialização e `CardDeckRenderer`. Baseada na **Onda 2** de [STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md), [ADR-0007](adr/0007-island-stage-progression-map-architecture.md) e [ADR-0010](adr/0010-sdf-radiance-cascades-xpbd-ik-and-deterministic-int8-ai.md).
- **Conceito do Mapa Espacial Interativo de Fases em Grafo (`IslandStageMap`, `StageNode`, `StageProgress`):**
  - Ao entrar em qualquer uma das 5 ilhas do arquipélago, a criança visualiza um **mapa panorâmico ilustrado interativo** onde a jornada de alfabetização da ilha é representada fisicamente como um **grafo acíclico dirigido $G_w = (V_w, E_w)$ de 6 a 10 estações de fase** conectadas por trilhas sinuosas e ramificações visíveis:
    - **Estações Regulares (`Regular`):** avançam pela sequência fonológica do bioma com medalhões de 0 a 3 estrelas e bandeirinhas coloridas que se erguem ao vencer cada etapa;
    - **Pontes de Remediação (`Remediation`):** desvios opcionais que se abrem suavemente quando o motor adaptativo identifica padrões recorrentes de confusão (espelhamento `b/d/p/q`, pares surda/sonora), oferecendo reforço focado sem punição;
    - **Fases Bônus Secretas (`Bonus`):** caminhos alternativos com brilho dourado desbloqueados por conquistas de estrelas;
    - **Portão Mestre da Ilha (`BossGate`):** estação integradora final que celebra o domínio do bioma e libera a próxima ilha do arquipélago.
  - Persistência de estrelas por estação (0–3 estrelas) e última estação visitada por ilha (Schema v3 retrocompatível).
- **Experiência Animada (`IslandMapScene`):**
  - Transição fluida do Arquipélago 3D para o mapa panorâmico ilustrado da ilha selecionada, com trilhas Bézier vestidas pela identidade do bioma (pegadas na areia da praia, passarelas de madeira amazônica, paralelepípedos festivos, pontes pênseis sobre o rio, trilha iluminada por vaga-lumes).
  - **Avatar animado (Lalá / personagem escolhido)** caminhando em velocidade constante (LUT) e saltando entre estações via física variacional de pulo (Dojo) + inercialização $C^1$, hasteando bandeirinhas coloridas ao concluir etapas e revelando novas conexões ao vivo com animação de construção de ponte/pedrinhas e faíscas douradas!
- **Cinemática Inversa Analítica (2-Bone IK) & FABRIK Multi-Cadeia (< 0,02 ms CPU):**
  - **Lalá apontando dicas em tempo real:** quando o andaime pedagógico ativa uma dica em qualquer minijogo, o braço/asa da Lalá resolve 2-Bone IK para apontar fisicamente para a carta ou sílaba correta na tela!
  - Pés do avatar ajustados aos declives das trilhas sinuosas da ilha e cadeia FABRIK de 5 vértebras para a cauda/espinha flexível da fauna brasileira.
- **Simulação Física de Restrições XPBD (4 Sub-Passos × 1 Iteração, < 0,15 ms CPU, ~32 KB SoA):**
  - Cordas de bandeirinhas juninas ondulando ao vento e reagindo ao cursor, barbantes elásticos reais nos *Balões da Lalá*, frutas penduradas no *Pomar* e pontes pênseis balançando quando o avatar atravessa as trilhas entre estações!
- **Percepção Espacial *Flow Fields* $O(1)$ (`32×18`, ~4,6 KB) & *Spatial Hashing* + Códigos de Morton:**
  - **Fauna Viva que Respeita a Dislexia:** áreas com cartas e palavras recebem alto custo no *Flow Field*, fazendo borboletas, vaga-lumes e peixes desviarem organicamente ao redor do texto em $O(1)$ — zero obstrução da leitura!
  - Validação de traçado da *Areia Mágica* em $O(1)$ constante via *Spatial Hashing* sem ponteiros.
- **Iluminação Global 2D Econômica — *Radiance Cascades 2D* (3 Cascatas a `320×180`, ~1,2 MB VRAM, < 1,2 ms GPU):**
  - Luz indireta mágica sem ruído nas cenas noturnas/especiais (*Fogueira do Arraial*, *Vaga-lumes do Sítio do Folclore*, brilho do *Livro Mágico* e estações recém-desbloqueadas no mapa panorâmico da ilha), colorindo suavemente folhas, cartas e a Lalá — com fallback automático para glow analítico no Nível 2 do `AdaptiveFramePacer`!

---

### ETAPA 3.5 — Onda 2.5: Sistema de Nivelamento Gráfico 5-Perfis (*Performance-First*), Repaginação Artística dos 5 Fundos Diorama & Nova Tela Principal Cinematográfica *(v1.5.5 — CONCLUÍDA, ADR-0011)*
**Cascata sobre Etapas 1, 2 e 3 (e fundação obrigatória antes da Etapa 4):** Consome `HardwareTierAdvisor`, `AdaptiveFramePacer`, `ShaderLibrary`, `SingleBiomeAtlasManager`, `RadianceCascades2D`, `XpbdSolver2D`, `FlowField2D` e `InverseKinematics2D`. Documentada integralmente em [ADR-0011](adr/0011-adaptive-graphics-tier-matrix-and-diorama-backdrops.md).

- **Por que implantar agora (antes da Etapa 4)?**
  1. Toda a Etapa 4 (malhas 3D, Oceano Gerstner, SH L2, TAA 3D) e a Etapa 5 (+6 minijogos) passam a nascer plugadas diretamente na matriz **`Baixo / Médio (8 GB iGPU) / Alto / Ultra`** sem retrabalho.
  2. Os panos de fundo e a Tela Principal (`SplashScene`) aparecem em 100% das sessões e são o campo ideal para validar visualmente os 4 degraus de qualidade e o rebaixamento dinâmico *performance-first*.

- **1. Sistema de Nivelamento Gráfico Dinâmico & Auto-Detecção da GPU Local (`AlphaKids.Domain` + `AlphaKids.Game/Core`):**
  - Expansão de `GraphicsQualityTier` (Schema v4 retrocompatível): **`Auto` (Recomendado)**, **`Low` (Baixo / Ultra-Leve)**, **`Medium` (Médio — linha de base oficial para 8 GB RAM + GPU integrada básica)**, **`High` (Alto — iGPU moderna / dGPU de entrada)** e **`Ultra` (Ultra — GPU dedicada robusta)**.
  - **Leitura Detalhada da GPU Local (`HardwareProfileDetector` + `GpuClassifier`):** consulta `GL_RENDERER`, `GL_VENDOR` e `GL_VERSION` (`opengl32.dll` com pinning `System32`), RAM física e núcleos lógicos para classificar o hardware automaticamente em `Low` / `Medium` / `High` / `Ultra` (com trava de segurança de RAM para impedir paginação no Windows).
  - **Matriz Granular de Elementos Gráficos (`GraphicsFeatureSet`):** ativa/desativa ou ajusta resolução independentemente para *Escala de Renderização*, *Camadas de Diorama*, *Sombras Projetadas & Contato*, *Reflexos Animados na Água*, *Radiance Cascades 2D* (`Off` / `320×180 3-casc.` / `480×270 3-casc.` / `640×360 4-casc.`), *Raios Crepusculares & Névoa*, *Sub-passos XPBD*, *Densidade de Fauna Viva*, *Atlas BCF1 vs Decoder Neural `D=16`* e *Orçamento 3D/Oceano*.
  - **Governador Dinâmico *Performance-First* (`DynamicQualityGovernor`):** estende `AdaptiveFramePacer` (EWMA + P95, 0 B/frame GC) para desativar dinamicamente elementos gráficos em ordem de menor impacto pedagógico caso o frame ultrapasse `13,8 ms` sustentadamente — **sempre privilegiando 60 FPS constantes e leitura confortável acima da beleza gráfica**, com histerese estável na recuperação (4 s abaixo de `10,2 ms`) e **proteção inviolável da tipografia Lexend 2D, contraste e áudio**.
  - **Nova Seção Gráfica em `SettingsScene`:** mostra a GPU detectada localmente, o preset efetivo, seletor visual dos 5 perfis (`Auto / Baixo / Médio / Alto / Ultra`), toggle *"Proteção Automática 60 FPS"* e chaves individuais opcionais por recurso.

- **2. Repaginação Artística dos 5 Panos de Fundo — Dioramas Multi-Camada (`RetainedBackdropCache` + `WorldBackgrounds` v2):**
  - **Arquitetura Econômica em 6 Camadas:** as camadas de profundidade estáticas detalhadas (céu atmosférico multi-parada, montanhas/morros em perspectiva aérea, arquitetura cultural brasileira, troncos e dunas com sombreamento) são pré-renderizadas **1 vez por bioma** em um `RenderTexture2D` retido sob *Single-Biome Residency* (`~3,6 MB` VRAM no `Médio`, liberado ao trocar de bioma = **1 draw call / ~0,1 ms por frame!**). Sobre ele atuam as camadas animadas (nuvens SDF volumétricas, raios de sol/lua, água com reflexos especulares ondulados, folhagens articuladas com **sombras projetadas no solo**, bandeirinhas/cipós XPBD, fauna em *Flow Field* e `RadianceCascades2D`), mantendo a **área central de leitura sempre limpa e calma**.
  - **5 Biomas Repaginados:** *Praia das Vogais* (baía com morros, farol com feixe giratório `RC 2D`, coqueiros detalhados com casca/nervuras/sombras, jangada refletida e espuma rendada), *Floresta Amazônica* (dossel em profundidade, raios de sol entre copas, Samaúma com raízes sapopemas, cipós XPBD e bromélias), *Arraial Junino* (entardecer violeta-dourado, casinhas coloniais acesas, igrejinha ao fundo, fogueira com brasas e luz global `RC 2D` aquecendo fachadas, bandeirinhas multi-plano), *Rio dos Botos* (pôr-do-sol reflexivo amazônico, palafitas ribeirinhas e floresta espelhada na água, vitórias-régias sombreadas e canoa ancorada) e *Sítio do Folclore* (noite estrelada com lua detalhada, casarão com lampião `RC 2D`, araucárias/ipês estratificados, névoa baixa e vaga-lumes).
  - **Coerência com a Preferência do Usuário:** conecta `ChildProfile.PreferredTheme` (da Triagem ou escolha do usuário) aos cenários do Menu Principal, Seleção de Perfil e Telas de Carregamento.

- **3. Nova Tela Principal Cinematográfica (`SplashScene` v2):**
  - Diorama interativo rico do bioma favorito (ou Baía Brasileira de Boas-Vindas) com deck/mirante de madeira em primeiro plano com sombras projetadas, farol aceso em `RC 2D`, jangada refletida na água, bandeirinhas/lanternas em XPBD, seletor rápido e discreto de bioma no canto superior para experimentar os 5 cenários ao vivo, **Lalá, Tico Tucano, Caju Sapinho e Pipoca o Boto** integrados ao piso/água com sombras de contato reais, respingos animados e olhar acompanhando o cursor, mantendo destaque total aos botões centrais e corrigindo a versão dinâmica exibida no modal *Sobre*.

---

### ETAPA 4 — Onda 3: Refinamento 3D Estilizado Nível Animação em iGPU (Vértices Compactos, SH L2, DQS/Vento GPU, UMA Ring Buffer & TAA 3D) *(v1.6.0 — CONCLUÍDA E AUDITADA)*
**Cascata sobre Etapas 1, 2, 3 e 3.5:** Consome `GraphicsFeatureSet` (`Baixo / Médio / Alto / Ultra`), `VariationalSpring1D`, `XPBD`, `FABRIK`, `Single-Biome Atlas` e progresso do mapa de fases. Baseada na **Onda 3** de [STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md), [ADR-0006](adr/0006-decoupled-variational-physics-and-stylized-3d-pipeline.md), [ADR-0009](adr/0009-dod-soa-uma-deterministic-loop-and-frame-pacing.md), [ADR-0010](adr/0010-sdf-radiance-cascades-xpbd-ik-and-deterministic-int8-ai.md) e [ADR-0011](adr/0011-adaptive-graphics-tier-matrix-and-diorama-backdrops.md).
- **Malhas Esculpidas Compactas (`SculptedMeshBuilder`) & Compressão Geométrica (`CompactGeometry3D`):**
  - Substituição integral das ~260 primitivas imediatas por **malhas estáticas agrupadas (1 mesh por ilha = 5 draw calls; 24–30 DC no arquipélago completo!)**, escalonadas pela matriz da Etapa 3.5: **`6.915` tris (`Baixo`) / `9.840` tris (`Médio` — 8 GB iGPU ≤ 10k) / `16.246` tris (`Alto` ≤ 18k) / `18.434` tris (`Ultra` ≤ 24k)** — 100% em C# gerenciado seguro (**0 blocos `unsafe`**).
  - **Vértices Compactos de 16 bytes alinhados (`CompactVertex16`)** (`pos_half3` 6 B + **Normal Octaédrica `int8×2`** 2 B + `uv_unorm16` 4 B + `color_rgba8` 4 B — **−66% de tráfego de vértices na UMA!**) e rotações comprimidas via **Smallest-Three Quaternions (`4 B`, erro < 0,0035 rad)**.
- **Iluminação 3D Stylized PBR-Toon + Harmônicos Esféricos L2 (`SphericalHarmonicsL2`, 108 B/ilha) + Oceano Gerstner (`GerstnerOceanMath` / `Stylized3DShaderLibrary`):**
  - Cada uma das 5 ilhas brasileiras carrega sua assinatura de irradiância indireta **SH L2 (9 coeficientes RGB = 108 bytes, ~12 FMAs)** capturando céu tropical, sol e rebote colorido da água/fogueira/vaga-lumes, somada a wrap-diffuse estilizado, Fresnel rim-light, AO analítica de contato (**0 passes extras de shadow map!**), realce metálico especular (ouro e gemas) e névoa de horizonte.
  - **Oceano Gerstner Trocoide GLSL 330** sincronizado 1:1 com a CPU (`GerstnerOceanMath`): **0 oitavas (`Baixo`) / 2 oitavas (`Médio`) / 3 oitavas (`Alto`) / 4 oitavas (`Ultra`)**, lagoas turquesa ao redor das 5 ilhas, espuma costeira animada, reflexos Fresnel de céu e fusão alfa suave no horizonte integrando-se ao céu tropical 2D.
- **Vento Botânico 100% em Vertex Shader (0,00 ms CPU) + *Dual Quaternion Skinning* (DQS) + Física XPBD/Dojo:**
  - Frondes arqueadas de coqueiros, copas amazônicas, bandeirinhas do Arraial e velas da jangada brasileira codificam `(windWeight, windPhase)` em `CompactVertex16` (`vertexTexCoord`) e ondulam 100% no Vertex Shader com **0,00 ms CPU**!
  - **Pipoca (Boto-cor-de-rosa 3D) sobre o Rio dos Botos** deformado em tempo real via **espinha `FabrikChain2D` de 5 juntas + *Dual Quaternion Skinning* (`DualQuaternion.Blend2`)** (volume orgânico preservado sem colapso *candy-wrapper*, atualizado via `UpdateMeshBuffer` em anel UMA) e **Veleiro/Jangada 3D** navegando em mar aberto sobre as ondas físicas de `GerstnerOceanMath`.
  - **Baú do Tesouro 3D (`TreasureChest3D`)** (`1.894 tris` esculpidos em carvalho e ouro real em relevo com tampa em abóbada de berço) impulsionado por **mola variacional Dojo (`VariationalSpring1D`)**, feixes dourados aditivos sem oclusão e **18 moedas douradas + gemas facetadas em física rígida `XpbdRigidCoins3D`** (0 B/frame no GC).
- **Culling Hierárquico + Planejador UMA Zero-Copy + TAA 3D-Only (`VisibilityCulling3D`, `TripleRingAllocator`, `Taa3DPass`):**
  - Culling antecipado em CPU (**`FrustumPlanes` + Backface Cone + `SoftwareHiZBuffer` `64×36` ~12 KB fixos, 0 B/frame GC**) e alocador **`TripleRingAllocator` (`3 × 256 KB = 768 KB` alinhado a 64 B)** com telemetria 3D ao vivo no HUD `--perf` (`SH-L2:ON`, `TAA3D`, `tris/DC`, `Culled`, `Oct`, `UMA`).
  - **TAA Exclusivo do Passe 3D (`Taa3DPass`: Halton(2,3) + YCoCg 3×3 variance clipping + 5-tap CAS)** ativo apenas em `Alto`/`Ultra` (**0 B VRAM** em `Baixo`/`Médio` e no degrau L3+ do governador), renderizando céu+3D em alvo opaco (zero halos alfa) e **compondo 100% dos selos e tipografia 2D Lexend por cima (0% de borrão para leitura disléxica!)**.
- **Validação Empírica & AppSec (`v1.6.0` — Host Real 7,8 GB RAM + Intel UHD):**
  - **213 / 213 testes automatizados aprovados** (`159 Domain + 15 Application + 39 Infrastructure`, 0 warnings, 0 vulnerabilidades NuGet), controles `SEC-25`–`SEC-27` remediados e verificados, e benchmark 12s contínuos: `Map3D Auto/Médio` = **`137,6–137,8 MB`** RAM privada / **`1,0 MB`** VRAM / `30 DC` / `GC0 +0`; `Result3D Médio` = **`135,2 MB`** RAM / **`0,8 MB`** VRAM; `Map3D Ultra (TAA 3D + 4 oct)` = **`188,3 MB`** RAM / **`12,4 MB`** VRAM; binário único compactado = **`42,89 MB`**.

---

### ETAPA 5 — Onda 4 (Parte A): Expansão de Exercícios (10 → 16), IA Interna Determinística (Utility/HTN/INT8) & Google Gemma 3 Local *(v1.8.0 — CONCLUÍDA E AUDITADA)*
**Cascata sobre Etapas 1, 2, 3, 3.5 e 4:** Consome Cartas 3D SDF, Mapa Espacial de Fases em Grafo, 2-Bone IK da Lalá, Radiance Cascades 2D, Motor de Voz 3-Perfis e `HardwareTierAdvisor`. Baseada na **Onda 4** de [STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md), [ADR-0008](adr/0008-local-open-weights-gemma-ai-pedagogy-and-guardrails.md) e [ADR-0010](adr/0010-sdf-radiance-cascades-xpbd-ik-and-deterministic-int8-ai.md).
- **6 Novos Modelos de Exercícios Variados (`AlphaKids.Domain` + `AlphaKids.Game/MiniGames` — 10 → 16 tipos):**
  1. `PhonemeBlend` (*Fábrica de Sons da Capivara*): síntese fonêmica / junção onset-rima com capivara engenheira animada, bolhas sonoras clicáveis e cartas ilustrativas 3D SDF.
  2. `SyllableCloze` (*Ponte das Sílabas*): ponte pênsil sobre riacho com tábua silábica faltante brilhante, sapinho que atravessa ao completar e tábuas táteis 3D SDF.
  3. `MemoryMatch` (*Memória da Floresta*): pares palavra ↔ figura com sílabas coloridas, vislumbre inicial acolhedor de 1,65 s (anti-sobrecarga de memória de trabalho) e giro 3D suave sem cronômetro punitivo.
  4. `RiddleRead` (*Adivinha do Saci*): pergaminho folclórico ilustrado com gorro do Saci, 20 charadas rimadas culturais brasileiras (`RiddleAndLadderBank`), vaga-lumes `RC 2D`, botão opcional *Ouvir adivinha* e dicas fonológicas via IA.
  5. `SentenceBuild` (*Trem das Frases*): locomotiva Maria-Fumaça puxando vagões numerados para ordenação sintática de frases brasileiras (com proteção que nunca apaga palavras corretas futuras).
  6. `WordLadder` (*Escada Mágica*): 20 pares mínimos ortográficos letra a letra (`PATO → GATO`), iluminando a posição exata da troca e reforçando discriminação visual e surdas/sonoras.
- **Camada 1 de IA — Inteligência Interna Determinística em Microssegundos (< 12 KB RAM, < 0,04 ms CPU, 0 B/frame GC, 100% sempre ativa sem LLM!):**
  - **`CognitiveMicroNetInt8` (`16→24→6`, 528 B pesos `sbyte[]` + 120 B vieses = 648 B totais, CVPR 2018):** inferência 100% inteira (0 operações float na passagem, `M0Hidden = 64 / 16384` anti-saturação, **0 B alocados no GC**), classificando 6 estados cognitivos (*Fluxo Ideal*, *Fadiga Visual*, *Hesitação Auditiva*, *Chute Impulsivo*, *Pronto para Avançar*, *Precisa de Pausa*) integrados ao `LearningSessionService`.
  - **`UtilityTutorBrain` (Utility AI — IAUS):** avalia 7 ações empáticas da Lalá com curvas contínuas, compensação multiplicativa e histerese `0,08` (**0 B/frame no GC**), acionando automaticamente sílabas coloridas, dica 2-Bone IK, repetição de áudio pausado ou calma diante de toques impulsivos diretamente no `MiniGameBase`.
  - **`PedagogicalHtnPlanner` (HTN Determinístico):** decompõe padrões disléxicos (*Espelhamento*, *Surdas/Sonoras*, *Ordem Silábica*, *Dígrafos*) e metas por bioma em micro-arcos coerentes de 3–4 passos executados nas sessões livres e exibidos no Painel do Educador.
  - **`EloIrtCalibrator` (BKT + 3PL-Logístico Elo/IRT, Pelánek 2016):** calibração contínua de $\theta$ da criança e dificuldade $b$ da habilidade mirando a Zona de Desenvolvimento Proximal (`P ∈ [0,72; 0,85]`), persistida em **Schema v5 retrocompatível** (`JsonProfileRepository`).
- **Camada 2 de IA — IA Generativa Leve Open-Source Sob Demanda (`AlphaKids.AI` — Google Gemma 3 270M/1B Local):**
  - Novo projeto puro C# `src/AlphaKids.AI` (**0 pacotes NuGet externos**, mantendo `AlphaKids.exe` portátil em **`42,96 MB`**!) implementando `IGenerativePedagogyService` (`GemmaLocalPedagogyService`):
    - **`GemmaModelManifest` (`CWE-59`/`CWE-494`):** verificação obrigatória **SHA-256 em tempo constante**, validação de cabeçalho binário GGUF v2/v3, bloqueio de symlinks/reparse points, limites de tamanho e **portão de 8 GB RAM bloqueando 1B automaticamente** (`AllowLocalLlm1B`).
    - **`PromptInjectionGuard` (OWASP LLM01):** sanitização estrita de nome da criança (`[A-Za-zÀ-ÿ ]`, máx. 18 chars) e confinamento de todos os campos dinâmicos dentro de tags `<data>...</data>` no formato `<start_of_turn>` do Gemma 3.
    - **`ChildSafetyOutputValidator` (OWASP LLM05):** portão determinístico C# bloqueando vocabulário punitivo/violento/impróprio, vazamento de prompt, URLs, diagnósticos médicos e repetições degeneradas, com fallback instantâneo para a Camada 1 determinística.
    - **`LocalLlamaProcessBackend` (`CWE-78`/`CWE-400`):** runner local isolado opcional (`UseShellExecute = false`, `ArgumentList`, `--ctx-size 512`, `-n 96`, `--n-gpu-layers 0`, `BelowNormal`, timeout `2,5 s`, limite stdout `4 KB` e **auto-descarga após 90 s ocioso**).
  - Síntese Pedagógica Inteligente (Offline) integrada ao **`EducatorPanelScene`**, ao **`HtmlReportExporter`** (100% HTML-encoded sob CSP) e status `AI:INT8` / `AI:Gemma3` no HUD `--perf`.
- **Validação Empírica & AppSec (`v1.8.0` — Host Real 7,8 GB RAM + Intel UHD):**
  - **225 / 225 testes automatizados aprovados** (`166 Domain + 15 Application + 44 Infrastructure`, 0 warnings, 0 vulnerabilidades NuGet, 0 blocos `unsafe`, 0 chamadas de rede, 0 menções a terceiros), controles **`SEC-28`–`SEC-31`** remediados e verificados, e benchmark empírico em host real 7,8 GB + Intel UHD: `PhonemeBlend Médio` = **`139,1 MB`** RAM média (`141,8 MB` pico) / `5,6%` CPU; `RiddleRead Médio` = **`137,6 MB`** RAM / `4,8%` CPU; `Educator Médio` = **`133,2 MB`** RAM / `3,3%` CPU; `Map3D Médio` = **`139,0 MB`** RAM / `6,4%` CPU; binário único compactado = **`42,96 MB`** (+70 KB sobre `v1.6.0`!).

---

### ETAPA 6 — Onda 4 (Parte B): Replay *"Golden Frame"*, Gerenciador Local, Instalador/Desinstalador Windows, Checagem Online Segura & Release Final `v2.0.0` *(v2.0.0 — CONCLUÍDA E AUDITADA)*
- **Telemetria & Verificação Determinística (`--perf` + `--golden-replay` — `DeterministicReplayRunner`):**
  - Motor determinístico [DeterministicReplay.cs](../src/AlphaKids.Domain/Simulation/DeterministicReplay.cs) executando passo fixo Q16.16 (`Fixed16`), `SoAVisualWorld`, `CognitiveMicroNetInt8`, `UtilityTutorBrain`, `EloIrtCalibrator` e todos os 16 tipos de exercício sob semente fixa, produzindo digest criptográfico **SHA-256 idêntico bit a bit** (`--golden-replay --seed 42` -> `2831775962d7420eb1f3a1b224af105df054025263e621294ac0dafd6608c718`, `deterministic=True`) também acionável ao vivo no Painel do Educador.
- **Gerenciador Local Opcional sob Controle Parental (`EducatorPanelScene` → Aba `Sistema & IA`):**
  - Exibe status criptográfico **SHA-256** dos pacotes locais opcionais (**Google Gemma 3 270M-it**, **Gemma 3 1B-it** com trava `< 12 GB RAM`, e slot **Voz Neural pt-BR ONNX**), chave liga/desliga `LocalGenerativeAiEnabled`, botão de reverificação SHA-256 e acesso seguro à pasta de modelos — mantendo 100% do jogo funcional offline sem downloads obrigatórios.
- **Instalador & Desinstalador Oficial para Windows (`installer/AlphaKids.iss` + `scripts/build-installer.ps1`):**
  - Compilado com Inno Setup 6 (`LZMA2 ultra64`, **0 warnings**, **`38,09 MB`**): instala binários em **`Arquivos de Programas\Alpha Kids`**, gera o desinstalador oficial ao lado do executável + entrada nativa em Aplicativos do Windows, cria ícone no **Menu Iniciar**, pergunta na **tela de conclusão** via caixa de checagem se deseja criar **ícone na Área de Trabalho**, detecta versões já instaladas oferecendo **Reparar**, **Instalar novamente** ou **Atualizar e substituir** (preservando 100% dos perfis!), e na desinstalação oferece escolha clara entre **Desinstalar apenas o software** (mantendo perfis) ou **Desinstalar tudo** (removendo também pasta oculta, registros e temporários).
- **Armazenamento Oculto, Registro do Windows & Temporários (`UserDataPaths` + `WindowsUserRegistryStore`):**
  - Perfis e consentimento salvos na pasta oculta **`%USERPROFILE%\.alphakids`** (com atributo `Hidden` e migração transparente sem perda de dados a partir de `%LOCALAPPDATA%\AlphaKids`), preferências não-PII espelhadas no Registro **`HKCU\Software\Lexikognos\AlphaKids`** (LGPD Art. 14) e arquivos transitórios isolados em **`%TEMP%\AlphaKids`**.
- **Checagem Online Privada de Atualizações (`GitHubUpdateCheckService`):**
  - Quando há internet, consulta de forma assíncrona, somente leitura e **zero PII** a API fixada do GitHub Releases (`HTTPS`, `AllowAutoRedirect = false`, limite `64 KB`, timeout `4 s`, validação anti-open-redirect `CWE-601`), exibindo aviso discreto na Tela Principal e na aba `Sistema & IA` para o usuário baixar o novo instalador oficial.
- **Auditoria Final de Acessibilidade (BDA / WCAG AAA), AppSec (`SEC-32`–`SEC-35`) & Validação Empírica (`v2.0.0`):**
  - `AccessibilityContrastAudit` validando WCAG AAA (`>= 7,0:1`) em texto principal sobre creme suave (`#FBF5E6`/`#FFFDF7`, sem branco puro `#FFFFFF`) e elevando `Theme.SyllableB` de `#D93B3B` (`4,45:1`) para **`#C62828` (`~5,5:1` WCAG AA+)**; tipografia Lexend 100% fora do passe TAA; zero timers punitivos nos 16 minijogos.
  - **231 / 231 testes aprovados** (`168 Domain + 15 Application + 48 Infrastructure`, 0 warnings, 0 vulnerabilidades NuGet, 0 blocos `unsafe`, 0 menções a terceiros); benchmark real 7,8 GB RAM + Intel UHD: `Splash Auto/Médio` = **`138,3–140,7 MB`** RAM privada média (`4,6–5,3%` CPU), `Map3D Médio` = **`138,5 MB`** (`4,5%` CPU), `Educator Sistema & IA Médio` = **`137,6 MB`** (`5,3%` CPU), instalador final **`AlphaKids-Setup-v2.0.0-win-x64.exe` = `38,09 MB`**.

---

### REVISÃO PÓS-v2.0 — Revitalização Vocal, Legendas WCAG AAA, 5 Trilhas Brasileiras & Auditoria Ponto a Ponto *(v2.1.0 — CONCLUÍDA E AUDITADA)*
- **Vozes Naturais & DSP Limpo (`VoicePersonaCatalog`, `SsmlProsodyBuilder`, `VoiceProsodyDsp`, `Sapi5SpeechBackend`):** recalibração natural de pitch/ritmo das 3 personas pt-BR, separação `PreprocessForSpeech` vs `BuildDisplaySubtitle`, normalização fônica pt-BR zero-regex, encurtamento de pausas mortas > 340 ms, limitador *soft-knee* com 0% distorção vocálica e correção da taxa dupla SAPI5.
- **Legendas Globais Sincronizadas WCAG AAA (`SubtitleOverlayRenderer`):** pill não-intrusivo (`~14:1` contraste) ativo em 100% das 16 cenas e 16 minijogos (mesmo no modo mudo), com 4 modos de ancoragem anti-sobreposição, persistência de `SubtitlesEnabled` e `MusicEnabled` no perfil + Registro Windows.
- **5 Trilhas Musicais Atmosféricas Brasileiras + *Voice Ducking* (`BrazilianMusicComposer`, `ProceduralAudio`):** Bossa Nova/MPB Praiana (*Praia*), MPB Amazônica/Choro (*Floresta*), Baião/Xote/Samba-de-Roda (*Arraial*), Samba-Canção (*Rio*) e Rock Nacional Acústico/Folk Brasileiro (*Folclore*), sob *Single-Biome Audio Residency* (`< 1 MB`/bioma, 100% C# seguro, síntese assíncrona) e atenuação automática para `34%` durante qualquer fala.
- **Auditoria Ponto a Ponto & Revisão Gramatical pt-BR:** cobertura total de narração e botões Ouvir, 2-Bone IK em **16/16 minijogos**, correção da 4ª linha do *Adivinha do Saci*, remoção de spoilers/duplicidades em `PhonemeBlend`/`WordLadder`, revisão ortográfica/concordância/pluralização em 100% dos bancos e telas, **243 / 243 testes aprovados** (0 warnings, 0 CVEs), benchmark empírico `138,5–146,3 MB` RAM privada em `Médio` (7,8 GB RAM + Intel UHD) e instalador oficial **`AlphaKids-Setup-v2.1.0-win-x64.exe` (`38,07 MB`)**.

---

## 4. Governança de Engenharia e Definição de Pronto (DoD por Etapa)

Cada etapa só pode ser encerrada e submetida à auditoria quando cumprir **100%** dos critérios:
1. **Compilação Limpa:** `dotnet build AlphaKids.sln -c Release` com **0 erros e 0 warnings** (`TreatWarningsAsErrors=true`).
2. **Testes Automatizados:** 100% dos testes unitários e de integração verdes (`Domain`, `Application`, `Infrastructure`), incluindo novos testes cobrindo toda matemática e contrato introduzido na etapa.
3. **Integridade de Dados & Orçamento de Hardware (8 GB / iGPU):** Migração automática e retrocompatível de perfis salvos (`SchemaVersion`), **zero alocações GC no hot-path** (`SoAVisualWorld` / simulação), determinismo verificado por seed fixa e respeito rigoroso aos tetos de CPU/GPU/VRAM/RAM em `Eco` (720p `1.0×`, Intel UHD 600).
4. **Verificação Visual & Acessibilidade:** Screenshots headless das novas telas inspecionados visualmente; contraste adequado para dislexia; tipografia Lexend 100% fora do passe temporal (TAA); texto 100% pt-BR; controle de narração operacional.
5. **Entrega Executável:** `dotnet publish` portátil `win-x64` single-file validado em execução limpa.
6. **Publicação Controlada:** Commit convencional, push em `origin/main`, release versionada e **pausa obrigatória aguardando aprovação do Product Owner para a etapa seguinte**.
