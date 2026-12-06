# Alpha Kids v2.0 — Plano Diretor de Engenharia em Cascata (Master Plan)

> **Programa de Evolução Arquitetural, Gráfica, Sonora, Física e de Inteligência Artificial**
> **Responsável Técnico:** Equipe Sênior de Engenharia de Software — **Léxikognos Apoio à Educação LTDA** (CNPJ 68.352.391/0001-47)
> **Plataforma Alvo:** C# / .NET 9 • Raylib-cs (OpenGL 3.3) • Windows 10/11 (win-x64 portátil e offline-first)
> **Princípio de Execução:** **Desenvolvimento em 6 Etapas Grandes e em Cascata**, com auditoria formal, bateria automatizada de testes, build publicável e validação explícita entre cada etapa.

---

## 1. Visão Executiva e Objetivos Estratégicos (v1.2 → v2.0)

O Alpha Kids v1.2 entregou uma base funcional completa em Clean Architecture com 10 tipos de exercício, 5 ilhas 3D, triagem adaptativa e identidade visual. A geração **v2.0** eleva o produto ao patamar de software educacional de classe mundial em seis frentes sinérgicas, mantendo **zero dependência de nuvem**, **privacidade total de crianças (LGPD)** e **alta economia de processamento** para rodar a 60 FPS constantes até em notebooks escolares com GPU integrada:

| Pilar | Diagnóstico v1.2 | Alvo v2.0 | Etapa |
|---|---|---|---|
| **1. Voz e Narração (pt-BR)** | Voz SAPI5 única (`Microsoft Maria Desktop`), ritmo arrastado (`Rate -3/-1`), sem opção rápida de silenciar narração | **3 personas jovens e fluidas** (Lalá Jovem, Lucas Jovem, Bia Suave) via WinRT OneCore + SSML + DSP de presença/corte de silêncio + cache 0 ms + **botão global de ligar/desligar narração** | **Etapa 1** |
| **2. Conteúdo Científico-Pedagógico** | Cartões mencionavam nomes de autores/obras específicos | Conhecimento neurocientífico e pedagógico **100% preservado**, sem citações nominais a autores restritos, validado por teste automatizado | **Etapa 1** |
| **3. Núcleo Matemático-Físico Desacoplado** | Animações baseadas em senoides isoladas por cena | **Motor Variacional (Dojo) + Tokens Desacoplados (OrbiSim) + Curvas Bézier por Comprimento de Arco** reutilizável por 2D, Cartas, Mapa de Fases e 3D | **Etapa 1** |
| **4. Gráficos 2D Smooth, Materiais & Cartas** | Primitivas geométricas chapadas; cartões simples; retesselação de ícones por frame | **Shaders GLSL 2D NPR/Aquarela + Materiais Compactos Shared-Decoder (BCF1/AMD/Hypernetwork) + Atlas GPU + Sistema Avançado de Cartas Táteis 3D** | **Etapa 2** |
| **5. Ilhas & Mapa de Fases ("Super Mario World")** | Clicar na ilha inicia sessão linear sem noção espacial de fases | **Mapa de Fases e Etapas animado dentro de cada ilha**: trilhas Bézier orgânicas, avatar caminhando/pulando entre nós, bandeiras, fases bônus e portão de ilha | **Etapa 3** |
| **6. Refinamento 3D Avançado** | Primitivas cruas (`DrawCube`/`DrawSphere`) sem iluminação ou água shader | **Malhas 3D orgânicas esculpidas + Shader Stylized PBR-Toon + Oceano Gerstner + Física Natural OrbiSim/Dojo** (palmeiras, bandeirinhas, boto, baú) | **Etapa 4** |
| **7. Exercícios Variados & IA Generativa Local** | 10 minijogos; motor puramente determinístico | **16 sistemas de exercícios variados** (+6 novos minijogos) + **Google Gemma 3 (270M/1B GGUF via LLamaSharp)** 100% local com guardrails fonológicos + fallback offline | **Etapa 5** |
| **8. Otimização, Telemetria & Release v2.0** | Sem profiler nem gerenciador de pacotes neurais | **Budget < 8 ms GPU / < 40 MB VRAM**, Gerenciador Opcional de Pacotes Locais (Gemma/Piper), Auditoria BDA/WCAG completa e Release **v2.0.0** | **Etapa 6** |

---

## 2. Arquitetura em Cascata (Dependências entre Etapas)

```mermaid
flowchart TB
  E1["ETAPA 1 (v1.3.0) — CONCLUÍDA<br/>• Master Plan, Research Synthesis, Math Spec & ADRs<br/>• Motor de Voz Natural 3-Perfis (OneCore+SSML+DSP) + Narração ON/OFF<br/>• Saneamento pedagógico (conhecimento 100% mantido, sem citações nominais)<br/>• Núcleo Matemático-Físico (Dojo Variational + OrbiSim Tokens + Bézier LUT)"]
  E2["ETAPA 2 (v1.4.0) — Aguardando Auditoria E1<br/>• Pipeline Gráfico Smooth 2D (Shaders GLSL NPR/Papel + SDF)<br/>• Materiais Compactos Shared-Decoder (BCF1 + AMD + Multi-Head LOD)<br/>• Retained GPU Illustration Cache (-75% CPU)<br/>• Sistema Avançado de Cartas Táteis & Rework de Ilustrações"]
  E3["ETAPA 3 (v1.5.0) — Aguardando Auditoria E2<br/>• Domínio: Grafo de Fases e Etapas por Ilha (IslandStageMap)<br/>• Cena IslandMapScene animada estilo Super Mario World<br/>• Caminhada Bézier com física variacional, bandeiras e nós bônus"]
  E4["ETAPA 4 (v1.6.0) — Aguardando Auditoria E3<br/>• Malhas 3D Orgânicas Esculpidas (Ilhas, Fauna, Baú)<br/>• Shader 3D Stylized PBR-Toon + Hemisfério + Rim + BCF1 Micro-Detail<br/>• Oceano Gerstner com espuma e horizonte suave<br/>• Dinâmica natural desacoplada (OrbiSim + Dojo)"]
  E5["ETAPA 5 (v1.8.0) — Aguardando Auditoria E4<br/>• +6 Novos Sistemas de Exercícios (10 → 16 Minijogos)<br/>• IA Generativa Leve Open-Source: Google Gemma 3 (270M/1B GGUF / LLamaSharp)<br/>• Validador Fonológico Determinístico + Guardrails LGPD<br/>• Motor Adaptativo Híbrido (BKT + IRT + Error Classifier + IA)"]
  E6["ETAPA 6 (v2.0.0) — Aguardando Auditoria E5<br/>• Otimização Sistêmica (< 8 ms GPU, < 40 MB VRAM, 60 FPS iGPU)<br/>• Gerenciador Opcional de Pacotes Locais (Gemma / Piper ONNX)<br/>• Auditoria Completa de Dislexia, Segurança e Release v2.0.0"]

  E1 --> E2
  E1 --> E3
  E2 --> E3
  E1 --> E4
  E2 --> E4
  E3 --> E4
  E2 --> E5
  E3 --> E5
  E4 --> E6
  E5 --> E6
```

---

## 3. Detalhamento Completo das 6 Etapas

### ETAPA 1 — Fundação Arquitetural v2.0, Motor de Vozes Naturais, Controle de Narração & Núcleo Matemático-Físico *(v1.3.0)*
**Objetivo:** Resolver imediatamente o problema de áudio arrastado e falta de variedade vocal/silenciamento, higienizar referências nominais mantendo 100% da ciência, produzir todos os artefatos de engenharia sênior e implantar o núcleo matemático-físico desacoplado que alimentará as Etapas 2, 3 e 4.

- **Entregáveis de Engenharia, Segurança & Benchmark:**
  - `docs/V2_MASTER_PLAN.md` (este documento)
  - `docs/RESEARCH_SYNTHESIS_GRAPHICS_PHYSICS.md` (estudo técnico dos 5 artigos anexos)
  - `docs/MATH_AND_SYSTEMS_SPEC.md` (equações formais e sistemas de todas as 6 etapas)
  - `docs/APPSEC_AUDIT_REPORT.md` (auditoria completa AppSec / LGPD / CWE / OWASP LLM)
  - `docs/PERFORMANCE_BENCHMARK_8GB_IGPU.md` (auditoria matemática de CPU/GPU/VRAM/RAM para PCs de 8 GB sem placa de vídeo dedicada)
  - ADRs `0004`, `0005`, `0006`, `0007`, `0008`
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
  - `CubicBezierPath2D` com tabela LUT de comprimento de arco ($s \mapsto u$) e tangentes suaves (base para o mapa Super Mario World da Etapa 3 e traçados orgânicos da Etapa 2).
  - `DynamicsWorld` e `EntityDynamicsToken` (arquitetura desacoplada inspirada no OrbiSim: estado físico separado da camada visual).
- **Portão de Auditoria (Gate E1):**
  - `dotnet build -c Release` com 0 warnings (`TreatWarningsAsErrors=true`)
  - 100% dos testes passando (existentes + novos testes de Voz/DSP/SSML/Migração/Física Variacional/Bézier/Conformidade sem autores)
  - Capturas headless verificando visualmente Menu, Configurações (3 vozes + Narração ON/OFF) e Carregamento Educativo
  - Publicação `win-x64` single-file + commit + push + GitHub Release `v1.3.0-etapa1` → **PARAR E AGUARDAR AVALIAÇÃO.**

---

### ETAPA 2 — Motor Gráfico Smooth/Artístico 2D, Materiais Compactos Shared-Decoder & Sistema Avançado de Cartas *(v1.4.0 — Planejada)*
**Cascata sobre Etapa 1:** Consome `DynamicsWorld`, `VariationalSpring2D`, `CubicBezierPath2D` e `GraphicsQualityTier`.
- **Pipeline de Materiais Compactos (Artigos `2506.06040v1` + `2608.27888v1` + `2606.26913v1`) — Calibrado para Vídeo Integrado (8 GB RAM):**
  - Codificação de materiais pictóricos em **pirâmides latentes LDR compactas + 1 Shared Decoder por bioma** (< 1 MB em disco/binário).
  - **Modo `Eco` & `Equilibrado` (padrão em Intel UHD / AMD Vega / 8 GB RAM):** pré-decodifica o Shared Decoder MLP **uma única vez no carregamento da ilha (< 8 ms)** para um **Atlas GPU `512×512` (~2 MB VRAM)**; durante o gameplay a 60 FPS, o shader executa apenas **1 fetch + iluminação analítica (~26 ops ALU, ZERO `exp()`, < 3,8 ms GPU em Intel UHD 600!)**.
  - **Modo `High` (GPU dedicada ≥ 12 GB RAM):** decodificação *Shared-Decoder* em tempo real com **`D=16` e `LeakyReLU(0.1)`** (sem `exp()`, divergência $\mathcal{D}(X) \approx 0$).
- **Motor 2D Smooth & Retained Illustration Cache:**
  - Primitivas SDF anti-serrilhadas em shader (cartões, bordas, sombras suaves gaussianas, brilho especular e grão de papel orgânico).
  - Cache em `RenderTexture2D` atlas para ilustrações estáticas/semi-estáticas (redução de ~75% de chamadas de desenho por frame na CPU).
- **Sistema Avançado de Cartas (`CardDeckRenderer`) & Rework das Imagens de Seleção:**
  - Cartas colecionáveis com inclinação 3D em perspectiva guiada por `VariationalSpring2D`, brilho metálico suave ao passar o mouse, molduras temáticas por bioma, medalhões ilustrados com contornos Bézier suaves, sombreamento cel-aquarela e micro-animações orgânicas em todos os 48+ ícones de palavras e 24 figurinhas.

---

### ETAPA 3 — Sistema de Ilhas e Mapa de Fases Animado Estilo "Super Mario World" *(v1.5.0 — Planejada)*
**Cascata sobre Etapas 1 e 2:** Consome `CubicBezierPath2D` (LUT), `VariationalBody3D`, shaders 2D smooth e `CardDeckRenderer`.
- **Domínio (`IslandStageMap`, `StageNode`, `StageProgress`):**
  - Cada uma das 5 ilhas decomposta em **6 a 10 fases encadeadas** cobrindo habilidades específicas do currículo (fases regulares, pontes de remediação fonológica, fases bônus secretas de estrelas e **Portão Mestre da Ilha**).
  - Persistência de estrelas por fase (0–3 estrelas) e última fase visitada por ilha (Schema v3 retrocompatível).
- **Experiência (`IslandMapScene`):**
  - Transição fluida do Arquipélago 3D para o mapa ilustrado interativo da ilha selecionada.
  - Trilhas sinuosas desenhadas por splines Bézier com texturas do bioma (pegadas na areia, passarelas amazônicas, paralelepípedos festivos, pontes sobre o rio, trilha iluminada por vaga-lumes).
  - **Avatar animado (Lalá / personagem escolhido)** caminhando e saltando suavemente pelos nós via física variacional de pulo (Dojo), orientando-se pela tangente do caminho, hasteando bandeirinhas animadas ao concluir fases e revelando novos caminhos com animação de construção de ponte/estrelas!

---

### ETAPA 4 — Refinamento Avançado do 3D Gráfico com Iluminação Stylized PBR-Toon & Física Natural *(v1.6.0 — Planejada)*
**Cascata sobre Etapas 1, 2 e 3:** Consome `VariationalBody3D`, `DynamicsWorld`, BCF1 Shared-Decoder shaders e progresso do mapa de fases.
- **Malhas Orgânicas Procedurais (`SculptedMeshBuilder`) com Orçamento Estrito de iGPU:**
  - Substituição integral de primitivas cruas (~260 draw calls) por **malhas estáticas agrupadas (1 mesh por ilha = 5 draw calls)** com teto de **≤ 10.000 triângulos (`Eco`) / ≤ 24.000 (`High`)**, normais analíticas suaves, relevo multi-oitava e baú chanfrado (≤ 1.500 tris).
- **Shader 3D Stylized PBR-Toon + Oceano Gerstner Adaptativo:**
  - Iluminação direcional + hemisférica + wrap-diffuse + Fresnel rim-light + sombras suaves de contato analíticas (**0 passes extras de shadow map na iGPU!**) + névoa de horizonte.
  - Oceano Gerstner: **grade 40×28 com 2 oitavas (`Eco`)** ou **72×48 com 4 oitavas (`High`)**, mantendo **≤ 5,8 ms GPU em Intel UHD 600 (720p)**.
- **Animação Natural Desacoplada (OrbiSim + Dojo):**
  - Balanço hierárquico natural de palmeiras ao vento, corrente física de bandeirinhas juninas, salto parabólico suave do boto com gotículas, barquinhos navegando entre ilhas desbloqueadas e órbita de câmera amortecida por mola variacional.

---

### ETAPA 5 — Expansão de Exercícios Variados (10 → 16) & IA Generativa Leve Open-Source (Google Gemma 3 Local) *(v1.8.0 — Planejada)*
**Cascata sobre Etapas 1, 2 e 3:** Consome Cartas 3D, Mapa SMW de Fases e Motor de Voz 3-Perfis.
- **6 Novos Modelos de Exercícios Variados (`AlphaKids.Domain` + `AlphaKids.Game/MiniGames`):**
  1. `PhonemeBlend` (*Fábrica de Sons da Capivara*): síntese fonêmica / junção onset-rima.
  2. `SyllableCloze` (*Ponte das Sílabas*): completar a sílaba faltante da palavra ilustrada.
  3. `MemoryMatch` (*Memória da Floresta*): pares visuais-fonológicos usando o deck de cartas 3D.
  4. `RiddleRead` (*Adivinha do Saci*): charadas rimadas em pt-BR com leitura e inferência semântica.
  5. `SentenceBuild` (*Trem das Frases*): ordenação sintática de palavras em frases culturais brasileiras.
  6. `WordLadder` (*Escada Mágica*): transformação de pares mínimos letra a letra (`PATO → GATO → MATO`), altamente eficaz na dislexia ortográfica.
- **IA Generativa Leve Open-Source Local (`AlphaKids.AI` — Google Gemma 3 270M Local via `LLamaSharp`, Seguro para 8 GB RAM):**
  - **Escolha tecnológica auditada para 8 GB RAM:** **Google Gemma 3 270M-it (Q4_K_M, ~175 MB em disco, ~260 MB RAM total com `ContextSize = 512`)** rodando 100% em CPU local (`GpuLayerCount = 0` em iGPU, `≤ 2 threads` em prioridade `BelowNormal`, **auto-descarga da RAM após 90 s ocioso**!). *(O modelo `Gemma 3 1B` só é liberado automaticamente em PCs com ≥ 12 GB RAM via `HardwareTierAdvisor`; em qualquer máquina, o jogo funciona 100% sem o pacote de IA em ≤ 170 MB RAM).*
  - **Controles AppSec obrigatórios (OWASP LLM + LGPD):** verificação **SHA-256** antes de carregar o `.gguf`, defesa contra *prompt injection* e **Validador Fonológico, Silábico e de Segurança Infantil em C# puro** com fallback determinístico instantâneo.
- **Upgrade do Motor Adaptativo:** BKT + Calibração de Dificuldade estilo IRT (2PL) + Detector de Fadiga/Engajamento + Integração nativa com o Mapa de Fases SMW.

---

### ETAPA 6 — Polimento Sistêmico, Otimização Extrema (Benchmark 8 GB / iGPU), Gerenciador Local de Pacotes & Release v2.0.0 *(v2.0.0 — Planejada)*
- Profiler integrado (`--perf`) validando metas estritas em **Benchmark A (8 GB RAM + Intel UHD 600 / sem GPU dedicada)**: **CPU ≤ 2,5 ms/frame**, **GPU ≤ 6,0 ms/frame (720p `1.0×` Eco)**, **RAM base ≤ 170 MB / pico c/ Gemma 270M ≤ 480 MB**, **VRAM ≤ 30 MB**, **60 FPS constantes sem queda de quadros**.
- Gerenciador opcional na Área do Educador (protegido por `ParentalGateOverlay` + manifesto SHA-256) para instalar/verificar localmente pacotes avançados (Gemma 3 270M GGUF e vozes neurais Piper/Sherpa-ONNX pt-BR), mantendo o app 100% jogável offline sem downloads obrigatórios.
- Auditoria final de acessibilidade (BDA Style Guide, WCAG AAA de contraste, zero timers punitivos), QA end-to-end em todos os 16 minijogos e 5 mapas de ilha, build final e publicação **v2.0.0**.

---

## 4. Governança de Engenharia e Definição de Pronto (DoD por Etapa)

Cada etapa só pode ser encerrada e submetida à auditoria quando cumprir **100%** dos critérios:
1. **Compilação Limpa:** `dotnet build AlphaKids.sln -c Release` com **0 erros e 0 warnings** (`TreatWarningsAsErrors=true`).
2. **Testes Automatizados:** 100% dos testes unitários e de integração verdes (`Domain`, `Application`, `Infrastructure`), incluindo novos testes cobrindo toda matemática e contrato introduzido na etapa.
3. **Integridade de Dados:** Migração automática e retrocompatível de perfis salvos (`SchemaVersion`).
4. **Verificação Visual & Acessibilidade:** Screenshots headless das novas telas inspecionados visualmente; contraste adequado para dislexia; texto 100% pt-BR; controle de narração operacional.
5. **Entrega Executável:** `dotnet publish` portátil `win-x64` single-file validado em execução limpa.
6. **Publicação Controlada:** Commit convencional, push em `origin/main`, release versionada e **pausa obrigatória aguardando aprovação do Product Owner para a etapa seguinte**.
