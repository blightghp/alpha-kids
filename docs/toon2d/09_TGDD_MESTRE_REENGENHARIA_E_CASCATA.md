# 09 — Documento Mestre de Especificação Técnica (T-GDD Revisado)

> **Projeto:** Alpha Kids — *As Ilhas de Pindorama Sonora* (Sistema em Produção `v3.0.0` → Repaginação Toon 2D & Expansão Episódica)
> **Autoria Técnica:** Diretoria Técnica & Engenharia-Chefe de Motores 2D
> **Base Auditada:** Código de produção (`.NET 9`, `Raylib-cs 8.1`, Clean Architecture, 1.806 testes automatizados) + **76 pranchas técnicas e visuais de referência canônicas** mantidas localmente em `docs/toons/` (`.gitignore`, fora do repositório remoto) e catalogadas em `ToonBoardRegistry`
> **Premissa Inegociável:** O núcleo pedagógico, adaptativo e fonoaudiológico para alfabetização e dislexia (crianças de 6 a 10 anos) está validado em produção e é **arquiteturalmente inviolável**.

---

# PARTE 1: AUDITORIA DE CONSISTÊNCIA E ARQUITETURA TÉCNICA

## 1. Auditoria do Legado vs. Novas Pranchas

### 1.1 Diagnóstico Executivo do Sistema em Produção

O repositório atual **não é um protótipo**: trata-se de um produto educacional maduro (`v3.0.0`) com motor adaptativo completo, síntese de voz multi-persona offline, auditoria WCAG AAA / BDA para dislexia, simulação determinística em passo fixo ($h_{\text{fix}} = 1/60\text{ s}$), replay bit-exato por SHA-256 e cobertura *headless* das 16 cenas e dos 16 tipos de exercício. Além disso, os pacotes iniciais da fundação Toon 2D (**TA-00, TA-01, TA-02 e TA-04**) já entregaram o registro auditado das **76 pranchas JPEG canônicas** (locais em `docs/toons/`, fora do remoto via `.gitignore`), o empacotador/runtime de atlas com `0 B/quadro`, o kit procedural inicial e os componentes protegidos da **Zona A cartum** (`ToonZoneA`).

A auditoria cruzada entre o código em disco e as novas pranchas (`PR-RIG-LALA`, `PR-SPR-ELENCO`, `PR-PAISAGEM-1…6`, `PR-UI-MAPA-ILHAS`, `PR-UI-ILHA-1…6`, `PR-UI-CONFIG`, `PR-UI-PREMIO-BAU`, `PR-UI-EDUCADOR-*` e `PR-F1A…PR-F6C`) revela exatamente o que deve ser **preservado intacto**, **encapsulado**, **refatorado** ou **substituído**:

| Subsistema / Módulo Atual | Localização no Código | Veredito da Auditoria | Ação de Engenharia e Justificativa |
|---|---|---|---|
| **Motor Pedagógico e Adaptativo** (`KnowledgeTracer` BKT, `DifficultyController` ZPD 70–85%, `LeitnerScheduler`, `ErrorPatternAnalyzer`, `SessionPlanner`, `PedagogicalHtnPlanner`, `UtilityTutorBrain`) | `src/AlphaKids.Domain/Adaptive/`, `Curriculum/`, `Exercises/` | **INVIOLÁVEL (Preservar 100%)** | Zero dependências externas; lógica 100% pura em C#. Nenhuma classe visual ou de plataforma pode alterar pesos BKT, regras de erro ou adicionar cronômetros. |
| **Voz Multi-Persona, Lip-Sync Amplitude & IA Offline** (`WinRT OneCore`, `VoiceProsodyDsp` -16 LUFS, `GemmaLocalPedagogyService`, `ChildSafetyOutputValidator`) | `src/AlphaKids.Infrastructure/Audio/`, `src/AlphaKids.AI/` | **INVIOLÁVEL (Preservar e Conectar)** | `ISpeechService.CurrentSpeechAmplitude` já entrega envelope vocal em `0 B/quadro`; será conectado diretamente ao osso `beak_lower` e ao socket `mouth` (8 visemas) do Rig 2D da Lalá. |
| **Simuladores Matemáticos 2D** (`FixedTimestepClock`, `Fixed16`, `XpbdSolver2D`, `InverseKinematics2D`, `FabrikChain2D`, `InertialSpring1D`, `FlowField2D`, `SoAVisualWorld`) | `src/AlphaKids.Domain/Simulation/` | **PRESERVAR & REUTILIZAR** | Já operam em SoA com `0 B/quadro`! `XpbdSolver2D` animará o topete físico da Lalá; `InverseKinematics2D.SolveTwoBone` guiará a asa apontando sílabas; `FlowField2D` desviará partículas de brisa da Zona A. |
| **Fundação Toon 2D & Atlas Runtime** (`ToonBoardRegistry`, `ToonAtlasLibrary`, `FlipbookPlayer`, `SocketRig`, `ToonUiKit`, `ToonZoneA`, `IrisTransition`) | `src/AlphaKids.Domain/Toon/`, `src/AlphaKids.Game/Toon/` | **EXPANDIR (Base Pronta)** | Já validados (TA-00 a TA-04). Receberão suporte a malhas deformáveis 2D (`LalaDeformableMesh2D`), compressão BC7/PMA e integração com os 4 perfis estritos do `GraphicsQualityManager`. |
| **Contratos Plug-and-Play da Expansão** (`IStoryUnlockPolicy`, `IPlatformerStageCatalog`, `IPlatformerLauncher`) | `src/AlphaKids.Application/Expansion/` | **PRESERVAR & IMPLEMENTAR NO BLOCO D** | Fronteira limpa já injetada em `v3.0.0` (hoje ligada a *No-Op*). Permite desenvolver o motor de plataforma (Bloco C) e a Fase 1-C (Bloco D) sem tocar nas cenas pedagógicas. |
| **Detecção de Hardware & Governador** (`HardwareProfileDetector`, `HardwareTierAdvisor`, `ToonRenderProfiles`, `AdaptiveFramePacer`) | `src/AlphaKids.Game/Core/`, `Domain/Progress/` | **REFATORAR / UNIFICAR** | Consolidar sob o **`GraphicsQualityManager`** com os 4 perfis estritos (`LOW`, `MÉDIO`, `ALTO`, `MUITO ALTO`), orçamentos rígidos de RAM/VRAM, MSAA/Supersampling e *Zero-Loading Preload* em `MUITO ALTO`. |
| **Grafo de Renderização** (`RenderPassGraph`, `VirtualScreen`, `ShaderLibrary`) | `src/AlphaKids.Game/Rendering/` | **REFATORAR** | Reconfigurar os passes `Pass1..Pass3.5` para o pipeline 2D Cartoon (4 camadas Parallax, shader de ondas/vento, feixe volumétrico do farol, névoa do mapa e bloom leve), mantendo `Pass4` (Zona A `1.0×`) blindado. |
| **Tela Inicial Vetorial Plana** (`SplashScene` atual + `WorldBackgrounds` procedural) | `src/AlphaKids.Game/Scenes/SplashScene.cs`, `Art/WorldBackgrounds.cs` | **SUBSTITUIR NO BLOCO B** | Diverge da prancha `PR-PAISAGEM-1`: hoje usa vetores chapados e deck estático. Será substituída pelo **Wallpaper Animado em 4 Camadas Parallax** fiel às pranchas `PR-PAISAGEM-1…6`. |
| **Mascote Vetorial Antiga** (`MascotRenderer` de elipses procedurais) | `src/AlphaKids.Game/Art/MascotRenderer.cs` | **ENCAPSULAR → SUBSTITUIR NO BLOCO B** | Encapsular atrás de `ILalaCharacterView` e substituir pelo **`LalaRig2DRenderer`** (esqueleto + IK + malha 2D + topete XPBD + 6 expressões + bússola fixa no tornozelo esquerdo + pouso em placa/galho). |
| **Mapa-Múndi 3D & Baú 3D** (`BrazilianMap3D`, `TreasureChest3D`, `Fsr1Upscaler3DPass`, `Taa3DPass`, `Stylized3DShaderLibrary`) | `src/AlphaKids.Game/Map3D/`, `Rendering/` | **APOSENTAR NO FIM DO BLOCO B** | Substituir `WorldMapScene` pelo diorama 2D artesanal (`PR-UI-MAPA-ILHAS`) com dissipação de névoa pela bússola da Lalá, `IslandMapScene` por `PR-UI-ILHA-1…6` e `ResultScene` pelo Baú 2D em 4 etapas (`PR-UI-PREMIO-BAU`). |

### 1.2 Arquitetura de Desacoplamento Estrito (Blindagem do Núcleo Pedagógico)

Para garantir matematicamente que **nenhuma alteração visual ou mecânica de plataforma jamais quebre a pedagogia**, aplica-se isolamento em três barreiras físicas e de compilação:

```mermaid
flowchart TB
    subgraph CORE["NUCLEO PEDAGOGICO INVIOLAVEL (Zero Dependencia Grafica)"]
        DOM["AlphaKids.Domain — Curriculum, Lexicon, BKT, ZPD, Leitner, Dislexia"]
        APP["AlphaKids.Application — ILearningSessionService, Exercise, ExerciseResult"]
        DOM --> APP
    end

    subgraph BRIDGE["FRONTEIRA DE EVENTOS SOMENTE-LEITURA (Adapters)"]
        PORT_UI["IPedagogicalStagePresenter (Le: Prompt, Syllables, Hint, SpeechAmplitude)"]
        PORT_EXP["PlatformerExpansionContracts (IStoryUnlockPolicy, StageCatalog, Launcher)"]
    end

    subgraph VIEW["CAMADA VISUAL TOON 2D E MOTOR DE PLATAFORMA (AlphaKids.Game)"]
        GQM["GraphicsQualityManager (Perfis: LOW, MEDIO, ALTO, MUITO ALTO)"]
        STAGE["ToonStage e RenderPassGraph (Pass 1..3.5: Parallax 4 Camadas, Farol, Nevoa)"]
        ZONA_A["Pass 4: ToonZoneA Blindada 1.0x (#FBF5E6, #2B2B2B, Lexend, FlowField 255)"]
        LALA["LalaRig2DRenderer (15 Ossos, 2-Bone IK, Mesh 2D, Topete XPBD, 6 Expressoes)"]
        PLAT["Motor de Plataforma 32x32 — Blocos C e D (160x24 Tiles em 5 Setores, 96x24 em 3 na fase D, Coyote 150ms)"]
    end

    APP <--> PORT_UI
    APP <--> PORT_EXP
    PORT_UI --> ZONA_A
    PORT_UI --> LALA
    PORT_EXP --> PLAT
    GQM --> STAGE
    GQM --> LALA
    GQM --> PLAT
```

**Regras de Ferro do Desacoplamento:**
1. **Proibição de Referência Reversa:** `AlphaKids.Domain.csproj` e `AlphaKids.Application.csproj` não referenciam `Raylib-cs` nem tipos de `AlphaKids.Game`. Qualquer tentativa quebra o build imediatamente.
2. **Imutabilidade do Ciclo `Exercise → ExerciseResult`:** Os 15 minijogos de leitura continuam recebendo `Exercise` puro e devolvendo `ExerciseResult(FirstTryCorrect, Attempts, SelectedOption)`. A Lalá animada em `LalaRig2DRenderer` apenas **observa** o estado da rodada (apontando a placa/vogal via IK e reagindo com `Vitoria`, `DuvidaGentil` ou `Incentivo`).
3. **Barreira de Hardware na Zona A:** O `RenderPassGraph` executa todos os shaders de mundo (`Pass 1` a `Pass 3.5`) num *RenderTarget* ou estágio anterior e encerra qualquer shader antes de `Pass4_ZoneALexend1xNative`. Simultaneamente, cada retângulo ativo de `ToonZoneA` registra `FlowField2D.AddExclusionRect(..., cost: 255)`, desviando partículas de brisa, notas musicais e vaga-lumes para fora da área de leitura em $O(1)$.
4. **Migração Estranguladora (`Strangler Fig`):** Toda cena repaginada no Bloco B coexiste inicialmente sob chaveamento limpo e testes *headless* `SwiftHand` antes da remoção do código 3D/vetorial legado no fechamento do Bloco B.

---

## 2. Fidelidade Visual Absoluta (Zero Perda de Qualidade)

### 2.1 Decomposição Técnica das Pranchas de Referência

Para atingir **identidade visual 1:1** com as pranchas sem perda de nitidez, cada elemento anotado nas pranchas é traduzido em primitiva determinística do motor:

* **Estilo de Linha e Temperatura Cromática (`PR-G1…G3`, `PR-ELENCO`):** Contorno orgânico em marrom-tinta quente `ui.ink` (`#2B1608`, **nunca preto puro**), iluminação solar quente vinda do quadrante superior-esquerdo, sombreamento *cel-shaded* suave com tolerância perceptual $\Delta E_{00} \le 3{,}0$ em relação à amostragem mediana $9 \times 9\text{ px}$ da prancha.
* **Estrutura Exata das 4 Camadas Parallax (`PR-PAISAGEM-1` — Praia das Vogais e equivalentes `2…6`):**
  1. **`Camada 1 — Fundo` (`parallaxFactor = 0.08`):** Céu em gradiente crepuscular quente, disco solar no horizonte com halo suave e linha oceânica distante.
  2. **`Camada 2 — Meio-Fundo` (`parallaxFactor = 0.25`):** Promontório rochoso costeiro com vegetação, **Farol das Vogais** (com socket `lighthouse_lamp` para emissão do feixe pulsante) e veleiros distantes com oscilação harmônica de arfagem ($\pm 1{,}5^\circ$, $0{,}35\text{ Hz}$).
  3. **`Camada 3 — Plano Médio` (`parallaxFactor = 0.55`):** Píer de madeira em perspectiva com cordas (suportando leve catenária XPBD), **ondas costeiras em loop contínuo** quebrando na faixa de areia molhada, bote ancorado, conchas e Caranguejo-Pinça respirando.
  4. **`Camada 4 — Primeiro Plano & FX` (`parallaxFactor = 1.00`):** Coqueiros laterais emoldurando o palco com deformação suave de brisa nas palmas, **Tico Tucano** (ou anfitrião da ilha) empoleirado na placa de madeira à direita, **notas musicais e letras flutuantes (`A, E, I, O, U`)** emergindo em curva senoidal e partículas douradas de brisa e luz.

### 2.2 Pipeline de Importação de Assets, Compressão Sem Artefatos e Filtragem

O maior inimigo da arte cartoon com contorno escuro sobre cores quentes é o **halo cinza/preto (*alpha dark fringing*)** na filtragem bilinear e a **blocagem $4 \times 4$ em gradientes** causada por compressões antigas (DXT5/BC3). O pipeline elimina ambos na raiz:

```mermaid
flowchart LR
    M["Master 3x (3840x2160) RGBA8 sRGB"] --> L["sRGB -> Linear + Premultiplied Alpha (PMA)"]
    L --> R["Downsample Lanczos-3 (3x, 2x, 1.5x, 1x, 0.5x)"]
    R --> B["Color Bleed 4px + Extrusao 1px + Margem 2..6px"]
    B --> E1["Runtime Universal: PNG RGBA8 Otimizado (UI e Zona A)"]
    B --> E2["Runtime GPU: KTX2/DDS BC7 8 bpp (4:1 sem artefatos)"]
```

1. **Aritmética de Alfa Pré-Multiplicado (PMA) e *Edge Color Bleeding*:**
   * Durante o *bake* offline (`AlphaKids.AtlasPacker`), a redução de escala opera em espaço linear com alfa pré-multiplicado `(R·A, G·A, B·A, A)`.
   * Para compatibilidade com pipelines que amostram alfa direto ou *blend* PMA (`rlSetBlendFactorsSeparate`), todo texel totalmente transparente (`A == 0`) vizinho ao contorno `ui.ink` recebe a cor RGB dilatada dos vizinhos opacos (*voronoi alpha bleed* de 4 px) + **extrusão de 1 px** na borda da região (`ToonAtlasPacker`). Resultado: **zero halo escuro ou branco** sob qualquer rotação ou sub-pixel!
2. **Estratégia Dual de Compressão Sem Artefatos:**
   * **BC7 (`GL_ARB_texture_compression_bptc`, `COMPRESSED_SRGB_ALPHA_BPTC_UNORM`):** Formato primário em GPU Desktop para grandes folhas de Parallax (`2720×1530` / `3840×2160`) e atlas densos de personagens nos perfis `MÉDIO`, `ALTO` e `MUITO ALTO`. O BC7 usa múltiplas partições por bloco $4 \times 4$ com precisão de até 7–8 bits por canal, preservando tanto o gradiente suave do pôr do sol quanto a borda nítida do traço sépia com **redução de 75% no consumo de VRAM** ($3840 \times 2160$ cai de $33{,}1\text{ MB}$ RGBA8 para $8{,}3\text{ MB}$ BC7!).
   * **PNG RGBA8 Lossless Otimizado (com fallback ASTC 4×4 em futuros alvos móveis):** Mantido para `global_ui`, ícones críticos próximos à Zona A e como *fallback* automático transparente caso `GL_ARB_texture_compression_bptc` não seja reportado por um driver OpenGL 3.3 legado no Perfil `LOW`.
3. **Política Estrita de Mipmaps e Filtros de Textura:**
   * **Atlas de Sprites / Flipbooks / UI (`ToonAtlas`):** **Mipmaps DESATIVADOS (`mipmaps = 1`)**! Em vez de deixar a GPU borrar o contorno num mipmap automático mal filtrado, o `ToonAtlasScalePolicy` seleciona a variante pré-filtrada em Lanczos-3 (`0.5× / 1× / 1.5× / 2× / 3×`) exata para a resolução da janela. Filtro: `TEXTURE_FILTER_BILINEAR` + `TEXTURE_WRAP_CLAMP`.
   * **Malhas 2D Deformáveis (Asas/Cauda da Lalá):** Mipmap limitado a **2 níveis (`GL_TEXTURE_MAX_LEVEL = 1`)** gerado com kernel Kaiser + `Anisotropic 2x/4x` nos perfis `ALTO`/`MUITO ALTO`, evitando serrilhado (*shimmering*) quando a asa sofre *foreshortening* ou rotação rápida.
   * **Tipografia da Zona A (`Lexend`):** Coordenadas arredondadas para pixel físico inteiro (`MathF.Round`), escala estrita `1.0×`, filtro bilinear sobre atlas de glifos de alta densidade (`96 px` SDF/raster limpo), **jamais** passando por upscalers ou TAA.

### 2.3 Ordem Canônica de Renderização / Z-Index (12 Faixas Estritas)

| Z-Index | Passe no `RenderPassGraph` | Camada / Conteúdo Visual | Blend Mode | Pós-Processo Afeta? |
|---:|---|---|---|---|
| `0–99` | `Pass1_SkyBackdrop` | **Parallax Camada 1 (Fundo):** Céu, sol, horizonte marítimo + textura sutil de papel artesanal (`T1+`). | Opaque / Multiply | Sim (apenas `T2+`, fora conforto) |
| `100–199` | `Pass1_SkyBackdrop` | **Parallax Camada 2 (Meio-Fundo):** Promontório, Farol das Vogais, veleiros distantes. | Alpha / PMA | Sim |
| `200–299` | `Pass2_World3DOr25D` | **Parallax Camada 3 (Plano Médio):** Píer, ondas em loop, jangadas flutuantes, fundo de caverna/rota secreta. | Alpha / PMA | Sim |
| `300–399` | `Pass2_World3DOr25D` | **Terreno Modular 32×32 & Palco:** Blocos sólidos, rampas, andaimes, plataformas móveis, pontes XPBD. | Alpha / PMA | Sim |
| `400–499` | `Pass2_World3DOr25D` | **Props Interativos & NPCs:** Placas, alavancas azuis, lentes do farol, castelos de areia, conchas, inimigos/amigos. | Alpha / PMA | Sim |
| `500–599` | `Pass2_World3DOr25D` | **Protagonista (Lalá Rig 2D):** Sombra elíptica no chão (`500`), cauda/corpo/bússola no tornozelo/asas IK/topete XPBD (`520–580`). | Alpha / PMA | Sim |
| `600–699` | `Pass2_World3DOr25D` | **Parallax Camada 4 (Primeiro Plano & FX):** Coqueiros laterais, notas musicais flutuantes, partículas de brisa (`FlowField2D`). | Alpha / Additive | Sim |
| `700–749` | `Pass3_RadianceCascades2D` | **Iluminação Atmosférica 2D:** Feixe pulsante do farol, brilho da bússola e máscara de dissipação de névoa no Mapa-Múndi. | Additive / Mask | Sim |
| `750–799` | `Pass3_5_OptionalWorldPostProcess` | **Acabamento Cinematográfico (`ALTO`/`MUITO ALTO`):** Bloom dual-Kawase suave nas luzes + vinheta quente sutil (**desligado no Conforto**). | Post-FX FBO | **ENCERRA AQUI** |
| `800–899` | `Pass4_ZoneALexend1xNative` | **ZONA A INVIOLÁVEL:** Cartões `ToonZoneA` (`#FBF5E6`), placa pedagógica de sílabas, balões com texto, opções de leitura. | Alpha Direto 1.0× | **NUNCA (0%)** |
| `900–999` | `Pass4_ZoneALexend1xNative` | **HUD & Controles Infantis:** Retratos circulares dourados, contadores em pílula, botões touch ($\ge 96\text{ px}$). | Alpha Direto 1.0× | **NUNCA (0%)** |
| `1000–1100` | `Pass5_SubtitlesAndTelemetry` | **Legendas Sincronizadas (`ToonZoneA.DrawKitCaptionPill`)**, transição de íris (`IrisTransition`) e telemetria `F3`. | Alpha Direto 1.0× | **NUNCA (0%)** |

---

## 3. Sistema de Acessibilidade Gráfica e Escalabilidade por Hardware (`GraphicsQualityManager`)

### 3.1 Arquitetura do `GraphicsQualityManager`

O `GraphicsQualityManager` consolida e governa em ponto único os subsistemas já presentes (`HardwareProfileDetector`, `HardwareTierAdvisor`, `ToonRenderProfiles`, `ToonAtlasLibrary` e `AdaptiveFramePacer`), oferecendo:
1. **Seleção Automática Determinística no Boot (`Auto`)** baseada em RAM física total (`GC.GetGCMemoryInfo().TotalAvailableMemoryBytes`), núcleos lógicos e classificação sanitizada de `GL_RENDERER` / `GL_VENDOR` (`GpuClass`).
2. **Seleção Manual Imediata** na tela de Configurações (`PR-UI-CONFIG`: *Automático, Baixo, Médio, Alto, Muito Alto/Ultra*) com persistência dupla em `device_settings.json` (antes do login) e `ChildProfile.Settings` (por criança), aplicando *hot-reload* seguro de variantes no `ToonAtlasLibrary` entre quadros.
3. **Governador Dinâmico *Performance-First* (`60 FPS Lock`):** Monitora o `p95` do tempo de quadro em janela móvel de `2,0 s`. Se `p95 > 18,0 ms`, reduz gradualmente sub-recursos não-pedagógicos (partículas → bloom/feixe → sub-passos XPBD → variante de textura), com histerese de subida de `10,0 s` (`p95 < 12,5 ms`). **Regra pedagógica:** nenhuma troca visual ocorre no meio de uma narração ou tentativa de leitura; aplica-se na transição entre itens.
4. **Modo Conforto Visual / Dislexia (Ortogonal aos 4 Perfis):** Pode ser ativado até no `MUITO ALTO` — zera tremor de câmera, zera fervura de linha, desliga pós-processamento de tela e limita amplitude de movimento a `35%`, mantendo **100% da resolução de texturas e nitidez**.

### 3.2 Matriz Estrita dos 4 Perfis de Hardware e Orçamentos Rígidos

| Especificação Técnica | Perfil 1 — `LOW` | Perfil 2 — `MÉDIO` *(Baseline Escolar)* | Perfil 3 — `ALTO` | Perfil 4 — `MUITO ALTO` |
|---|---|---|---|---|
| **Hardware-Alvo** | `< 8 GB RAM`, sem GPU dedicada / iGPU básica ou legada (`Intel HD 4000–610`, `Radeon R2–R5`, `Vega 3`, Software GL) | `8 GB RAM`, sem GPU dedicada / iGPU moderna (`Intel UHD 620/630`, `Iris Xe`, `Radeon Vega 8 / 660M`) | `>= 8 GB RAM` + GPU Dedicada (`GTX 1650+`, `RTX 2050/3050+`, `RX 580/6600+`, `Arc A380+`) | `>= 16 GB RAM` + GPU Dedicada Performance (`RTX 3060+/40xx/50xx`, `RX 6700+/7xxx`, `Arc A770/B580`) |
| **Meta de Quadros** | **60 FPS estáveis** ($\le 16{,}67\text{ ms}$) | **60 FPS estáveis** ($\le 16{,}67\text{ ms}$) | **60 FPS cravados** ($\le 16{,}67\text{ ms}$) | **60+ FPS / VSync lock** ($p99 \le 12\text{ ms}$) |
| **Resolução Interna do Palco** | `1280 × 720` (`1.0×` virtual) | `1280 × 720` a `1600 × 900` (`1.0×–1.25×`) | `1920 × 1080` (`1.5×` nativo) | `2560 × 1440` (**Supersampling `2.0×`**) ou nativo 4K |
| **Anti-Aliasing** | `MSAA Off` (borda pré-filtrada PMA) | `MSAA Off` (borda analítica PMA) | **`MSAA 2x / 4x`** | **`MSAA 8x`** (ou `SSAA 2.0× + MSAA 4x`) |
| **Escala & Formato de Atlas** | **50%** da base HD (`1×` compacto RGBA8/BC7) | **75%–100%** (`1.5×` com compressão leve BC7) | **100% Nativa** (`2×` BC7 alta precisão) | **Master `3×` Nativa** (BC7 / RGBA8 sem perdas) |
| **Orçamento Máx. RAM (Processo)** | **$\le 320\text{ MB}$** | **$\le 512\text{ MB}$** | **$\le 850\text{ MB}$** | **$\le 1\,536\text{ MB}$** (inclui *Preload Ring*) |
| **Orçamento Máx. VRAM (GPU)** | **$\le 96\text{ MB}$** | **$\le 192\text{ MB}$** | **$\le 384\text{ MB}$** | **$\le 768\text{ MB}$** |
| **Orçamento de Draw Calls/Quadro** | $\le 120$ | $\le 250$ | $\le 500$ | $\le 900$ |
| **Camadas de Parallax (`PR-PAISAGEM`)** | Aparência 4 camadas (C1+C2 pré-fundidas + C3 + C4 em CPU scroll = 3 passes, 0 shader extra) | **Todas as 4 camadas ativas** com *vertex shader* leve de brisa/ondulação | **4 camadas completas** + shader multi-harmônico de ondas costeiras e espuma | **4 camadas em 3×** + ondas completas + micro-atmosfera e refração costeira |
| **Feixe Pulsante do Farol** | **Sprite triangular aditivo simples** (`BlendMode.Additive`, pulso `sin(t)` em CPU) | Sprite aditivo duplo com gradiente suave | **Pixel Shader volumétrico completo** (cone suave, atenuação radial e poeira no feixe) | **Shader volumétrico completo + Bloom dual-Kawase** suave |
| **Névoa do Mapa-Múndi** | Máscara alfa por sprite suave pré-assado (*cross-fade* $0{,}6\text{ s}$) | Máscara SDF de 1 oitava na abertura de ilha | **Shader FBM dinâmico de dissipação de névoa cinzenta** reagindo à bússola da Lalá | **Shader FBM multi-oitava + partículas douradas de trilha** |
| **Densidade de Meshes 2D (Lalá)** | **0 malhas subdivididas** (`12` quads rígidos por osso + flipbook *baked* 12 FPS) | **Moderada:** `40` vértices / `56` triângulos (skinning 2-pesos nas asas e cauda) | **Alta:** `112` vértices / `168` triângulos (asas *rubber-hose* contínuas + tronco/cauda) | **Máxima:** `208` vértices / `320` triângulos (subdivisão fina + penas primárias independentes) |
| **Física XPBD (Topete / Cordas)** | **Fallback pré-assado / analítico** ($0$ sub-passos XPBD; curva fechada $O(1)$ + frames *baked*) | **XPBD ativa padrão:** `4 sub-passos` a `60 Hz` ($\le 64$ partículas SoA) | **XPBD alta precisão:** `6 sub-passos` a `60 Hz` + arrasto aerodinâmico ($\le 192$ partículas) | **XPBD máxima:** `8 sub-passos` a `60 Hz` + acoplamento vento-penas ($\le 384$ partículas) |
| **Partículas Simultâneas (`SoAVisualWorld`)** | Mínimas: **$\le 48$** | Moderadas: **$\le 200$** | Completas: **$\le 600$** | Vitrine + Bloom: **$\le 1\,200$** |
| **Estratégia de Carregamento** | *Single-Context Residency* estrito (descarrega anterior antes de subir novo + `SuggestGcAfterUnload`) | *Global UI + Cast* residentes + `1` contexto de ilha/lição sob demanda | *Global UI + Cast + Mapa + Ilha ativa* residentes em VRAM | **Pré-carregamento Inteligente em RAM (*Zero-Loading*):** `global_ui` + `cast` + ilha ativa + próxima ilha pré-decodificados em *staging pool* assíncrono |
| **Zona A (Leitura / Dislexia)** | **100% Nativa, Lexend 1.0×, `#FBF5E6`, Inviolável** | **100% Nativa, Lexend 1.0×, `#FBF5E6`, Inviolável** | **100% Nativa, Lexend 1.0×, `#FBF5E6`, Inviolável** | **100% Nativa, Lexend 1.0×, `#FBF5E6`, Inviolável** |

### 3.3 Regra Determinística de Detecção Automática no Boot

Executada imediatamente após a criação do contexto OpenGL (`HardwareProfileDetector.DetectAfterWindowInit()`):

```text
FUNÇÃO ResolveBootQualityProfile(ramGb, logicalCores, gpuRenderer, gpuVendor):
  gpuClass ← HardwareTierAdvisor.ClassifyGpu(gpuRenderer, gpuVendor)
  isIntegrated ← HardwareTierAdvisor.IsIntegratedOrSoftware(gpuRenderer, gpuVendor)

  1. SE (ramGb < 7.2) OU (gpuClass == LegacyOrSoftware) OU (logicalCores <= 2):
       RETORNAR Perfil 1 — LOW

  2. SE (isIntegrated == true):
       // 8 GB+ com vídeo integrado moderno (Intel UHD / Iris Xe / Radeon Vega / 680M-780M)
       RETORNAR Perfil 2 — MÉDIO

  3. // Aqui gpuClass é dedicada (GTX/RTX/RX/Arc discreta) e ramGb >= 7.2
     SE (ramGb >= 15.2) E (gpuClass == PerformanceDiscrete) E (logicalCores >= 6):
       RETORNAR Perfil 4 — MUITO ALTO

  4. RETORNAR Perfil 3 — ALTO
```

> **Nota sobre MSAA no Boot:** Como o framebuffer principal do OpenGL precisa conhecer as amostras MSAA na inicialização ou no *RenderTexture* de mundo (`Pass1..Pass3.5`), o `RenderPassGraph` aloca o FBO multisampled **apenas para o palco de mundo (`Pass 1..3.5`)** nos perfis `ALTO` (2x/4x) e `MUITO ALTO` (8x / SSAA 2.0×), mantendo o FBO final da **Zona A (`Pass 4/5`)** sempre em resolução nativa 1:1 cristalina. Isso também permite trocar entre `LOW`, `MÉDIO`, `ALTO` e `MUITO ALTO` em tempo real sem reiniciar a janela!

---

## 4. Engenharia de Animação 2D e Rigging da Lalá (`PR-RIG-LALA` & `PR-SPR-ELENCO`)

### 4.1 Hierarquia de Ossos, Ancoragem e Invariante da Bússola

Conforme o *Model Sheet* oficial (`guia_animacao_lala.jpg`), Lalá mede **`1,5 blocos` (`48 px` virtuais em `1×`; `144 px` no master `3×`)** em pose ereta `3/4`, com o **Ponto Pivô Verde de Ancoragem `(0, 0)`** posicionado exatamente no plano de apoio entre as duas garras.

```text
root_ground_pivot (0, 0)  [Ponto pivô verde de ancoragem no solo/placa/galho]
 └── pelvis (0, -11 px)
      ├── tail_base (-6, +2) ──► tail_mid (-13, +9) ──► tail_tip (-21, +17)  [Compensação pendular de peso no ar]
      ├── leg_l_tarsus (-3, +6) ──► leg_l_claw (-3, +11)
      │    └── [SOCKET FIXO] anklet_compass_l (-4, +7)  ★ Bússola dourada SEMPRE visível no tornozelo esquerdo!
      ├── leg_r_tarsus (+4, +6) ──► leg_r_claw (+5, +11)
      └── spine_chest (0, -11)
           ├── wing_l_shoulder (-5, -2) ──► wing_l_elbow (-14, -6) ──► wing_l_tip (-25, -13)  [2-Bone IK + WingHitboxL]
           │    └── [SOCKET] prop_hand_l (segura bússola aberta em Dúvida Gentil / mapa no Mapa-Múndi)
           ├── wing_r_shoulder (+6, -2) ──► wing_r_elbow (+15, -6) ──► wing_r_tip (+26, -13)  [2-Bone IK + WingHitboxR]
           └── neck (+1, -10)
                └── head (+2, -7)
                     ├── beak_upper (+8, -2)
                     ├── beak_lower (+6, +3)      [Rotação lip-sync 0°..22° guiada por CurrentSpeechAmplitude]
                     ├── eye_rig (+3, -3)         [Troca de íris/pálpebra/estrela por expressão + piscada determinística]
                     └── crest_anchor (-2, -9)    ──► [XPBD Chain] crest_p1 (-4, -15) ──► crest_p2 (-7, -20)
```

**Regra de Espelhamento da Bússola (`anklet_compass_l`):** Quando Lalá vira para a esquerda (`facingDir = -1`), espelhar ingenuamente toda a matriz escalaria `X` por `-1` e trocaria visualmente a perna da frente pela de trás. O `LalaRig2DRenderer` mantém o sub-sprite `anklet_compass` ancorado ao tarso anatômico esquerdo (ajustando ordem de desenho frente/trás da perna) e desenha o mostrador da bússola **sem espelhar seus detalhes assimétricos**.

### 4.2 Malhas Deformáveis 2D (*Linear Blend Skinning* Zero-Allocation)

Para atingir a fluidez elástica *rubber-hose* das asas (especialmente no **Voo Rápido de 6 frames**, no **Planar/Mergulho** e ao **apontar vogais/sílabas na placa de madeira**):

* ** Estrutura `LalaDeformableMesh2D` (SoA):**
  * Posições em repouso `Vector2[] RestPos`, coordenadas `Vector2[] Uv`, índices `ushort[] Triangles` e até **2 ossos por vértice** (`byte[] Bone0`, `byte[] Bone1`, `float[] Weight0`, com `Weight1 = 1f - Weight0`), além do buffer transformado `Vector2[] WorldPos` pré-alocado na carga (`0 B` alocados por quadro):
    $$\mathbf{p}_i^{\text{world}} = w_{i,0}\,\left(\mathbf{M}_{b_{i,0}}\,\mathbf{p}_i^{\text{rest}}\right) + (1 - w_{i,0})\,\left(\mathbf{M}_{b_{i,1}}\,\mathbf{p}_i^{\text{rest}}\right)$$
* **Apontamento Pedagógico via IK Analítico:** Nas telas de exercício/tutoria (`PR-RIG-LALA`, coluna 4 inferior), Lalá fica pousada sobre uma placa lateral de madeira ou galho (`root_ground_pivot` ancorado no topo da placa). Quando uma vogal, sílaba ou opção precisa ser apresentada/destacada, `InverseKinematics2D.SolveTwoBone(wingShoulderWorld, targetSyllableEdgeWorld, L1, L2)` posiciona `wing_elbow` e `wing_tip` suavemente (amortecido por `InertialSpring1D`, $\tau = 0{,}14\text{ s}$), deformando a malha da asa sem quebrar o contorno `ui.ink` — e **parando fora da Zona A** para nunca cobrir o texto!

### 4.3 Física Dinâmica XPBD do Topete (com Fallback Escalável)

O topete de penas da Lalá reage em tempo real à aceleração, velocidade de voo, mergulho e frenagem de pouso:

* **Perfis `MÉDIO` (4 sub-passos), `ALTO` (6 sub-passos) e `MUITO ALTO` (8 sub-passos):**
  * Instância dedicada leve de `XpbdSolver2D(maxParticles: 8, maxConstraints: 8)` rodando no passo fixo $h = 1/60\text{ s}$.
  * Partícula `0` (`crest_anchor`) tem `invMass = 0` e é atualizada a cada tick para a posição mundial do topo da cabeça.
  * Partículas `1` (meio do topete, `invMass = 1.0`) e `2` (ponta do topete, `invMass = 1.4`) possuem:
    1. Restrição de comprimento inextensível ($\alpha_{\text{dist}} = 0{,}0001$);
    2. Restrição de mola de forma (*rest-pose tether* para a posição ereta do topete no referencial da cabeça, com complacência macia $\alpha_{\text{pose}} = 0{,}0035$, evitando que o topete colapse);
    3. Força externa combinada de **arrasto relativo à velocidade da Lalá** e brisa costeira:
       $$\mathbf{f}_{\text{ext}} = -k_{\text{air}}\,\mathbf{v}_{\text{lala}} + \mathbf{f}_{\text{brisa}}(t) + \mathbf{g}_{\text{leve}}$$
* **Fallback Escalável no Perfil `LOW` (e Modo Conforto):**
  * Solver iterativo desligado (`0` sub-passos). O ângulo do osso rígido `crest_bone` é resolvido em `1` linha analítica sem estado iterativo:
    $$\theta_{\text{crest}} = \operatorname{clamp}(-0{,}0018\,v_x - 0{,}0012\,v_y,\;-0{,}48,\;0{,}48) + A_{\text{conforto}}\cdot 0{,}05\sin(4{,}2\,t)$$

### 4.4 Troca de Expressões Faciais e Corporais em Tempo Real (6 Estados Canônicos)

| Enum (`LalaExpression`) | Nome na Prancha `PR-RIG-LALA` | Configuração Facial (`eye_rig` + `mouth/beak`) | Postura Corporal & Props | Gatilho no Jogo |
|---|---|---|---|---|
| `Neutral` (`0`) | **Neutra** | Olhos abertos com brilho superior-esquerdo; piscada determinística a cada `2,4–5,6 s`; bico fechado relaxado. | Respiração senoidal suave (`bobY = 1,5 px`), asas recolhidas em `3/4`. | Repouso, leitura ativa na Zona A (imóvel para não distrair). |
| `Victory` (`1`) | **Vitória!** | Pupilas substituídas por **estrelas douradas** (`eye_star`); bico aberto sorridente; emissão de 3 estrelas no socket `head_fx`. | Asas totalmente abertas em `V` elevado; salto elástico com *squash & stretch* (`det(S)=1`). | Acerto de exercício, conclusão de setor/fase, abertura do Baú. |
| `GentleDoubt` (`2`) | **Dúvida Gentil** | Sobrancelha arqueada curiosa, olhar lateral suave, bico semiaberto pensativo. | Cabeça inclinada $-13^\circ$, asa direita em IK na têmpora, asa esquerda segurando `hand_compass_open`. | Erro de leitura (sem punição!) ou pedido de dica nível 1. |
| `Encouraging` (`3`) | **Incentivo** | Olhar focado acolhedor, sorriso confiante. | Tronco inclinado $+4{,}5^\circ$ à frente, asa estendida via 2-Bone IK apontando a vogal/sílaba-alvo. | Dica níveis 2/3, convite à nova tentativa (*"Vamos lá, você consegue!"*). |
| `Speaking` (`4`) | **Falando / Ativa** | Olhos vivos acompanhando o interlocutor; `beak_lower` + 8 visemas modulados por `CurrentSpeechAmplitude`. | Asas abertas expressivas gesticulando em cadência "em dois" (`12 FPS`). | Narração de instruções, boas-vindas e diálogos de história. |
| `ComicStartle` (`5`) | **Susto / Dano** (*"Ufa!"*) | Olhos arregalados cômicos, penas do topete eriçadas (`crestRuffle = 1.0`), bico em *"Ufa!"*. | Asa levada à testa por `350 ms` + recuo curto sem piscar vermelho agressivo. | Esbarrão em obstáculo/caranguejo nas fases de plataforma (Bloco C/D). |

### 4.5 Sincronização de Hitbox e Hurtbox (`PR-RIG-LALA`)

A prancha `guia_animacao_lala.jpg` especifica separação estrita entre volume vulnerável e volume de interação das asas:
* **AABB Externa de Broadphase:** Retângulo `44 × 50 px` (em `1×`) centrado sobre o personagem para rejeição rápida $O(1)$ no `SpatialHashGrid2D`.
* **Hurtbox Corporal (Círculo Vermelho Inferior/Central):** `Circle2D(center: pivot + (0, -21 px), radius: 12.5 px)`. Cobre exclusivamente o tronco/peito (aprox. `65%` da largura visual), garantindo tolerância generosa para crianças: **as pontas das penas, a cauda e o topete nunca recebem dano de espinhos ou inimigos**.
* **Hitboxes das Pontas das Asas (`WingTipL`, `WingTipR`) e Cabeça:** Três círculos cinemáticos sincronizados a cada tick fixo com as posições mundiais transformadas dos ossos `wing_l_tip` (`r = 8 px`), `wing_r_tip` (`r = 8 px`) e `head` (`r = 10 px`). Usados exclusivamente para **interações positivas**: coletar conchas/notas musicais em voo, acionar alavancas azuis (`Alavanca Hurtbox Azul` das pranchas) com uma batida de asa e dissipar bolhas/névoa.

---

## 5. Engenharia do Minigame de Fases (Level Design 32×32) e Jogabilidade

### 5.1 Arquitetura de Dados da Grade `32×32` (`160 × 24` Tiles em 5 Setores)

Conforme as pranchas `PR-F1A` a `PR-F6C` (em especial **`PR-F1C` — Fase 1-C: Escadaria do Farol Cercado**), toda fase padrão mede exatamente **`160 × 24` tiles de `32 × 32 px` (`5120 × 768 px` virtuais)**, dividida em **5 Setores de `32` colunas (`1024 px`) cada**:

```csharp
// Representação compacta em cache L1: 160 * 24 * 2 bytes = 7.680 bytes por fase (4.608 na fase D, com 96 colunas)!
// Bits 0..9: VisualTileId (atlas PR-B1..B6) | Bits 10..13: TileCollisionKind | Bits 14..15: Flags (OneWay, SecretMask)
public enum TileCollisionKind : byte
{
    Empty = 0,
    Solid = 1,          // Areia compacta, pedra costeira, bloco de concreto
    OneWayTop = 2,      // Andaimes de madeira, píer, plataformas escalonadas de grama
    SlopeUpRight45 = 3, // Rampas de duna/escadaria (PR-B1)
    SlopeDownRight45 = 4,
    HazardSoft = 5,     // Pedras pontiagudas no fosso (aciona recuo suave ao último piso seguro / Modo Assistido, zero morte punitiva!)
    WaterBuoyant = 6,   // Piscina do terraço da Jangada Checkpoint
}
```

* **Fase do chefão (`x-D`, [ADR-0032](../adr/0032-four-phases-per-island-and-difficulty-ruler.md)):** é mais curta, com `96 × 24` tiles em **3 setores**: dois de percurso (`0..31` e `32..55`) e a arena do chefão (`56..95`), uma tela com a câmera parada. Não tem rota secreta.
* **Particionamento em Setores (`SectorDescriptor[]`, 5 nas fases A, B e C e 3 na D):** Cada setor (`cols 0..31`, `32..63`, `64..95`, `96..127`, `128..159`; na D, `0..31`, `32..55` e `56..95`) declara limites opcionais de câmera vertical, tema sonoro local, lista imutável de *spawns* e metadados pedagógicos.
* **Object Pooling Estrito (`PlatformerEntityPool`) & Camera Culling $O(1)$:**
  * Na entrada da fase (`Enter`), um único pool SoA pré-aloca `128` slots reutilizáveis para entidades dinâmicas (conchas, caranguejos, plataformas móveis, castelos de areia `1,5 s`, molas, alavancas, lentes, partículas locais). **Zero `new` durante toda a partida (`0 B/quadro`).**
  * **Tile Frustum Culling:** O renderizador calcula `c0 = Max(0, (int)(camLeft / 32) - 2)` e `c1 = Min(widthTiles - 1, (int)(camRight / 32) + 2)`, iterando apenas sobre as $\sim 44$ colunas visíveis ($\sim 1\,056$ células em vez de $3\,840$ nas fases A, B e C, ou $2\,304$ na D), agrupadas em *sprite batches* de 1 único `DrawTexturePro` de página de atlas!
  * **Entity Activation Window:** Entidades dinâmicas fora da janela `[camLeft - 192 px, camRight + 192 px]` entram em estado `Dormant` (exceto plataformas móveis sincronizadas por tempo global $t_{\text{tick}} \cdot h_{\text{fix}}$, garantindo fase determinística mesmo quando fora da câmera!).

### 5.2 Máquina de Estados e Física de Plataforma em Fixed Timestep (`h = 1/60 s`)

A simulação roda estritamente dentro de `OnFixedUpdate(1f / 60f)`, com interpolação visual `alpha ∈ [0, 1)` na renderização:

| Parâmetro Físico / Estado | Valor Calibrado (`px` e `s` virtuais 720p) | Fundamentação nas Pranchas (`PR-RIG-LALA` & `PR-F1C`) |
|---|---|---|
| **Passo Fixo (`h_fix`)** | `1 / 60 s` (`16,667 ms`) | Determinismo bit-a-bit (ADR-0009) independente de monitor 60/120/144 Hz. |
| **Aceleração / Velocidade no Solo** | $a_{\text{run}} = 1\,450\text{ px/s}^2$, $v_{\max} = 210\text{ px/s}$ (`6,56 tiles/s`) | Travessia confortável de 1 setor (`32 tiles`) em $\sim 5\text{–}8\text{ s}$ para crianças de 6–10 anos. |
| **Atrito e Inércia de Pouso** | $d_{\text{ground}} = 1\,850\text{ px/s}^2$ (derrapagem controlada de $\sim 12\text{ px}$ ao pousar rápido + *squash* $90\text{ ms}$) | Anotação explícita em `PR-RIG-LALA`: *"Atrito e inércia de pouso com 150ms de coyote time"*. |
| **Coyote Time (Tolerância de Borda)** | **`150 ms` exatos (`9 ticks` fixos)** | Anotação explícita em `PR-RIG-LALA` e `ToonCastCatalog` (`lala.CoyoteTimeMs = 150`). |
| **Input Buffering (Buffer de Pulo)** | **`133 ms` (`8 ticks` fixos)** | Aceita o botão de pulo apertado ligeiramente antes de tocar a plataforma ou mola. |
| **Pulo Variável & Impulso Aéreo** | $v_{y0} = -460\text{ px/s}$ (altura $\sim 3{,}4\text{ tiles}$); $g_{\text{up}} = 980$, $g_{\text{cut}} = 2\,150$, $g_{\text{fall}} = 1\,320\text{ px/s}^2$ + `1` impulso aéreo extra (`-360 px/s`) | Permite alcançar os terraços e trilhas parabólicas de conchas desenhados nos Setores 1 a 4 da `PR-F1C`. |
| **Planar (`Glide`) & Mergulho (`Dive`)** | **Planar:** segura pulo na descida → $v_y \le 72\text{ px/s}$, $v_x = 185\text{ px/s}$, cauda compensando o peso.<br>**Mergulho:** direcional baixo no ar → $v_y = 380\text{ px/s}$ com recuperação suave (*flare*). | Ciclo *"Planar / Mergulho"* e *"Idle no Ar (Cauda compensando o peso)"* do `PR-RIG-LALA`. |
| **Voo Rápido (`DashFlight` — 6 Frames)** | $v_{\text{dash}} = 340\text{ px/s}$ por `280 ms` (`17 ticks`), recarga ao tocar chão/corrente de vento; toca clipe `chr_lala_fast_flight` (**6 frames**). | Ciclo *"Voo Rápido (Deslocamento) — Animação de asas em 6 frames"* do `PR-RIG-LALA`. |

### 5.3 Mecânicas de Level Design da Fase 1-C (`PR-F1C` — Escadaria do Farol Cercado)

1. **Gatilhos de Vogais e Sílabas (Setor 1 — Base & Revisão Vogais):** Placa inicial `[A]` + 5 conchas sonoras sobre degraus gramados (`A, E, I, O, U`). Tocar com o corpo ou com a **Hitbox da ponta da asa** coleta a concha, dispara voz fonêmica clara (`-16 LUFS`) e destaca a letra num micro-badge creme da Zona A (sem parar o voo; nos portões de sílaba/lente, abre o cartão `ToonZoneA` estático e sem cronômetro).
2. **Alavancas Azuis, Molas e Barreiras de Concreto (Setor 2 — Subida das Barreiras):** A mola costeira aplica $v_y = -620\text{ px/s}$; a **Alavanca Azul** no piso sob o andaime pode ser acionada por toque ou batida de asa, recolhendo/liberando passagem segura além do bloco de concreto e do Caranguejo-Pinça (padrão previsível de patrulha lenta $56\text{ px/s}$ com pausa de $0{,}8\text{ s}$ nas bordas).
3. **Checkpoint Temático (`Jangada Checkpoint` — Setor 3) & Castelos de Areia (`1,5 s`):** Cruzar a jangada no terraço d'água salva `CheckpointSector = 3` e `SafeSpawnTile`. À frente, plataformas móveis listradas intercalam-se com **Castelos de Areia** marcados com aviso `!`: ao pisar, vibram suavemente por `1,50 s` (`90 ticks`) antes de desfazerem em grãos de areia, reaparecendo intactos `3,0 s` depois. Caso a criança caia no fosso de pedras, retorna imediatamente à Jangada (ou flutua de volta em bolha dourada no **Modo Assistido**).
4. **Desafio das 3 Lentes & Rota Secreta (`Fenda do Caderno` — Setor 4):** Três pedestais ópticos do farol guardam as comportas verticais listradas (`preto/amarelo`); ativar cada lente (por interação sonora/leitura de vogal sem relógio) ilumina a lente e ergue a barreira correspondente. Sob o andaime central (`cols 108..122`), um piso de pedras soltas revela a **Fenda do Caderno**: túnel subterrâneo seguro em curva até a câmara secreta do **`CADERNO`**, registrando `IsSecretRouteUnlocked = true` no perfil.
5. **Cume do Farol das Vogais (Setor 5):** Abertura do portão final, acendimento total do feixe duplo do Farol das Vogais, faixa musical com chuva de confetes/estrelas e recepção animada do **Tico Tucano** no poleiro ao lado da bandeira azul.

---

# PARTE 2: ROADMAP EM CASCATA INCREMENTAL E COMMITS CONTROLADOS

> **Regra Geral de Governança:** Nenhum bloco posterior inicia antes que **100% das micro-fases do bloco anterior** passem em `dotnet build -c Release` (`0` avisos, `0` erros), `dotnet test -c Release` (`100%` verde), replay determinístico `--golden-replay --seed 42` e auditoria nos **4 perfis (`LOW`, `MÉDIO`, `ALTO`, `MUITO ALTO`)**. Commits são pequenos, atômicos e reversíveis via `git revert`.

```mermaid
flowchart TD
    subgraph BA["BLOCO A — Fundacao Tecnica e Escalabilidade (Sem alterar UX atual)"]
        A0["A.0 Pre-Base Validada (76 Pranchas JPEG Locais, Atlas Runtime, ToonZoneA)"] --> A1["A.1 GraphicsQualityManager (4 Perfis Estritos)"]
        A1 --> A2["A.2 Pipeline BC7/PNG PMA e RenderPassGraph Z-Index 2D"]
        A2 --> A3["A.3 Zero-Loading Preload Ring e Telemetria de Orcamento"]
    end

    subgraph BB["BLOCO B — Repaginação Artística Total do Jogo Base (PRIORIDADE MÁXIMA)"]
        B1["B.1 Tela Inicial: Wallpaper 4 Camadas Parallax (PR-PAISAGEM-1..6)"]
        B2["B.2 Rig 2D, Mesh Deformável e Topete XPBD da Lalá (PR-RIG-LALA)"]
        B3["B.3 Lalá na Tutoria/Placa & Moldura dos 15 Minijogos de Leitura"]
        B4["B.4 Mapa-Múndi 2D: Bússola da Lalá e Dissipação de Névoa (PR-UI-MAPA-ILHAS)"]
        B5["B.5 Mapas Internos das Ilhas (PR-UI-ILHA-1..6) & Baú 2D (PR-UI-PREMIO-BAU)"]
        B6["B.6 Casca Completa (Configurações, Educador, Perfis) + Gate 100% Jogo Base"]
        A3 --> B1 --> B2 --> B3 --> B4 --> B5 --> B6
    end

    subgraph BC["BLOCO C — Núcleo do Minigame de Plataforma (Sandbox Isolado)"]
        C1["C.1 Cinemática Fixed-Timestep: Atrito, Coyote 150ms & Pulo Variável"]
        C2["C.2 Voo Rápido (6 Frames), Planar/Mergulho & Hitbox/Hurtbox das Asas"]
        C3["C.3 Câmera 2D Adaptativa, Modo Assistido & PlatformerSandboxScene"]
        B6 --> C1 --> C2 --> C3
    end

    subgraph BD["BLOCO D — Engenharia de Fases 32x32 e Narrativa (Fase 1-C)"]
        D1["D.1 Parser de Grade 32x32 (160x24 em 5 Setores, 96x24 em 3 na fase D), Object Pool & Camera Culling"]
        D2["D.2 Fase 1-C Setores 1 e 2: Revisão Vogais, Molas, Alavancas e Barreiras"]
        D3["D.3 Fase 1-C Setores 3 e 4: Jangada Checkpoint, Castelos 1,5s, Lentes e Fenda do Caderno"]
        D4["D.4 Fase 1-C Setor 5 (Farol & Tico), Conectores Pedagógicos e Mapa da Ilha 1"]
        C3 --> D1 --> D2 --> D3 --> D4
    end
```

---

## BLOCO A — Fundação Técnica e Escalabilidade

*(Nota de ponto de partida: a higiene das 76 pranchas JPEG canônicas mantidas localmente em `.gitignore`, o empacotador/runtime `ToonAtlas` com `0 B/quadro`, o ADR-0029 aceito e a blindagem `ToonZoneA` já estão implementados e verdes na árvore atual; a Micro-Fase A.0 consolida esses artefatos em commits limpos antes de abrir A.1.)*

### Micro-Fase A.0 — Consolidação da Fundação Pronta (76 Pranchas Locais, Atlas Runtime e `ToonZoneA`)
1. **ID e Nome + Dependência Direta:** `A.0 — Consolidação de Higiene de Pranchas, ToonAtlas e Zona A Cartum` · **Dependência:** `v3.0.0` (`main`).
2. **Escopo Técnico Exato:** Remoção do rastreamento remoto de `docs/toons/` (com `/docs/toons/` em `.gitignore`, mantendo as 76 pranchas JPEG canônicas apenas localmente, podadas as 6 duplicatas `prancha_B*` e normalizado `FASE 3-C ... .jpeg`), aceite formal do ADR-0029 (`DEC-07`), `ToonAtlasDocument` + `AlphaKids.AtlasPacker` + `AlphaKids.ArtBake` + atlas de amostra `toon_lab`, `FlipbookPlayer` / `SocketRig` e `ToonZoneA` + pílula de legenda do kit.
3. **Padrão de Commits Controlados:**
   * `chore(art): untrack and gitignore local docs/toons boards, normalize 76 canonical JPEGs and accept ADR-0029`
   * `feat(toon-atlas): add ToonAtlas domain, deterministic CLI packer, ArtBake, runtime and lab tab 4`
   * `feat(zone-a): implement ToonZoneA reading cards, wrapped balloons and WCAG AAA kit captions`
   * `docs(toon2d): add Master Technical Specification (T-GDD) and sync TA-00/TA-02/TA-04 documentation`
4. **Critérios de Auditoria e Aceite (DoD):** Build `Release` com `0` avisos; `1.806` testes verdes; `--golden-replay --seed 42` inalterado; experiência padrão do usuário (`sem --toon`) 100% idêntica à `v3.0.0`.

---

### Micro-Fase A.1 — `GraphicsQualityManager` e os 4 Perfis Estritos de Hardware
1. **ID e Nome + Dependência Direta:** `A.1 — GraphicsQualityManager (LOW / MÉDIO / ALTO / MUITO ALTO)` · **Dependência:** `A.0`.
2. **Escopo Técnico Exato:**
   * Criar `GraphicsQualityProfile` e `GraphicsQualityManager` unificando `HardwareProfileDetector`, `HardwareTierAdvisor`, `ToonRenderProfiles` e `AdaptiveFramePacer`.
   * Implementar a função `ResolveBootQualityProfile` (regras exatas de `< 8 GB / Legacy`, `8 GB iGPU`, `>= 8 GB dGPU`, `>= 16 GB Performance dGPU`), os tetos rígidos de RAM (`320 / 512 / 850 / 1536 MB`) e VRAM (`96 / 192 / 384 / 768 MB`), escalas de atlas (`50% / 75–100% / 100% / 3x`), sub-passos XPBD (`0-baked / 4 / 6 / 8`), densidade de meshes 2D e histerese do governador (`18 ms` down / `12,5 ms` up, bloqueado durante leitura ativa).
   * Persistir `QualityMode` (`Auto` ou manual) + `VisualComfortMode` em `ProfileSettings` (migração limpa de schema) sem alterar nenhuma tela visível ainda.
3. **Padrão de Commits Controlados:**
   * `feat(graphics): add strict 4-tier GraphicsQualityProfile budgets and boot auto-detection`
   * `feat(graphics): implement GraphicsQualityManager with hysteresis governor and comfort orthogonality`
   * `test(graphics): verify hardware classification, VRAM caps and zero degradation of Zone A across 4 tiers`
4. **Critérios de Auditoria e Aceite (DoD):** Testes unitários cobrindo matriz completa de GPUs/RAM (`4 GB HD 4000 → LOW`, `8 GB UHD 620 → MÉDIO`, `8 GB GTX 1650 → ALTO`, `16 GB RTX 4060 → MUITO ALTO`); verificação de que o Modo Conforto jamais reduz escala de atlas; `0` mudança visual na UI atual.

---

### Micro-Fase A.2 — Pipeline BC7 / PNG PMA, FBO Multisampled Seletivo e Z-Index no `RenderPassGraph`
1. **ID e Nome + Dependência Direta:** `A.2 — Pipeline de Importação Sem Artefatos (PMA/BC7) e Grafo de Passes 2D` · **Dependência:** `A.1`.
2. **Escopo Técnico Exato:**
   * Estender `AlphaKids.AtlasPacker` com exportação na escala `0.5x` (`LOW`), *voronoi alpha color-bleed* de 4 px e geração opcional de páginas `BC7` (KTX2/DDS) ao lado do `PNG RGBA8` otimizado, com detecção em runtime de `GL_ARB_texture_compression_bptc` e fallback transparente para RGBA8.
   * Configurar o `ToonStage` dentro do `RenderPassGraph` com as **12 faixas canônicas de Z-Index (`0..1100`)**, FBO de mundo com `MSAA 2x/4x` (`ALTO`) ou `Supersampling 2.0× / MSAA 8x` (`MUITO ALTO`) restrito aos passes `Pass1..Pass3.5`, e composição `1.0×` direta no `Pass4` (Zona A) e `Pass5` (Legendas).
3. **Padrão de Commits Controlados:**
   * `feat(packer): add 0.5x LOW scale, 4px alpha color-bleed and optional BC7 page output`
   * `feat(renderer): configure ToonStage 12-band Z-index and world-only MSAA/SSAA in RenderPassGraph`
   * `test(renderer): assert pixel-exact Zone A isolation from MSAA/SSAA and Pass 3.5 post-processing`
4. **Critérios de Auditoria e Aceite (DoD):** Teste automatizado de imagem provando ausência de *dark fringing* em contornos `#2B1608` rotacionados; `ToonZoneA.IsIsolatedFromWorldPostProcess` verde; orçamento de FBO $\le 18\text{ MB}$ no `MÉDIO` e zero FBO extra no `LOW`.

---

### Micro-Fase A.3 — *Zero-Loading Preload Ring* (`MUITO ALTO`) e Telemetria Auditável por Perfil
1. **ID e Nome + Dependência Direta:** `A.3 — Preload Inteligente em RAM e HUD de Auditoria dos 4 Perfis` · **Dependência:** `A.2`.
2. **Escopo Técnico Exato:**
   * Implementar `ToonAtlasPreloadCoordinator`: em `LOW` aplica *Single-Context Residency* estrito; em `MUITO ALTO` pré-carrega assincronamente em *staging buffers* de RAM os contextos adjacentes (`global_ui`, `cast`, mapa e próxima ilha recomendada pelo BKT) para transições com `0 ms` de espera de disco.
   * Atualizar `PerfOverlayRenderer` (`F3` / `--perf`) e modo `--bench-json` para reportar em tempo real: perfil ativo (`LOW..MUITO ALTO`), RAM do processo, VRAM de atlas+FBOs, *draw calls*, vértices de mesh 2D, sub-passos XPBD e `p95/p99` ms.
3. **Padrão de Commits Controlados:**
   * `feat(memory): add tier-aware ToonAtlasPreloadCoordinator with RAM staging for VeryHigh profile`
   * `feat(telemetry): expose 4-profile RAM/VRAM, mesh vertices, XPBD steps and p95 metrics in PerfOverlay`
4. **Critérios de Auditoria e Aceite (DoD):** Simulação de troca rápida de 20 contextos consecutivos com `0 B` de vazamento de textura; tempo de troca `< 1 frame` no `MUITO ALTO` e memória residente estritamente $\le 96\text{ MB}$ no `LOW`.

---

## BLOCO B — Repaginação Artística Total do Jogo Base *(PRIORIDADE MÁXIMA ANTES DO MINIGAME)*

> **Trava de Engenharia:** Nenhuma linha de código de física ou fases do minigame de plataforma (Blocos C e D) pode ser iniciada até que `B.1` a `B.6` estejam concluídas e o jogo completo de alfabetização esteja 100% repaginado, funcional e aprovado nos 4 perfis.

### Micro-Fase B.1 — Nova Tela Inicial com Wallpaper Animado em 4 Camadas Parallax (`PR-PAISAGEM-1…6`)
1. **ID e Nome + Dependência Direta:** `B.1 — SplashScene Repaginada: Wallpaper 4 Camadas, Farol, Ondas e Brisa` · **Dependência:** `A.3`.
2. **Escopo Técnico Exato:**
   * Empacotar os 6 cenários de capa (`PR-PAISAGEM-1…6`: Praia das Vogais como padrão inicial, sincronizado com `ActivePreferredTheme`, e Ilha 6 pós-campanha) nas 4 camadas definidas na prancha (`Fundo`, `Meio-Fundo`, `Plano Médio`, `Primeiro Plano & FX`).
   * Implementar os comportamentos visuais exatos por perfil:
     * **Feixe Pulsante do Farol:** sprite triangular aditivo simples em `LOW`/`MÉDIO`; pixel shader volumétrico com poeira iluminada em `ALTO`; + bloom dual-Kawase suave em `MUITO ALTO`.
     * **Ondas em Loop, Jangadas e Coqueiros:** deslocamento UV contínuo nas ondas costeiras, balanço harmônico das jangadas e *vertex sway* de brisa nas folhas dos coqueiros + notas musicais `A, E, I, O, U` e partículas de luz guiadas por `FlowField2D` (desviando do botão verde `"Jogar"` e das legendas!).
3. **Padrão de Commits Controlados:**
   * `feat(art-splash): pack 4-layer parallax atlases for Island 1-6 animated title wallpapers`
   * `feat(shaders): add scalable lighthouse pulsing beam, looping coastal waves and palm breeze shaders`
   * `refactor(splash): replace flat vector SplashScene with 4-layer Toon 2D animated wallpaper stage`
4. **Critérios de Auditoria e Aceite (DoD):** Comparação visual lado a lado com `PR-PAISAGEM-1` ($\Delta E_{00} \le 3$); `60 FPS` estáveis e dentro do teto de VRAM nos 4 perfis (`--quality low|medium|high|ultra`); navegação sem leitura, voz de boas-vindas e legenda `ToonZoneA` intactas.

---

### Micro-Fase B.2 — Engenharia do Rig 2D, Mesh Deformável e Topete XPBD da Lalá (`PR-RIG-LALA`)
1. **ID e Nome + Dependência Direta:** `B.2 — LalaRig2DRenderer: Esqueleto, 2-Bone IK, Mesh 2D, Topete XPBD e 6 Expressões` · **Dependência:** `B.1`.
2. **Escopo Técnico Exato:**
   * Codificar `LalaSkeleton2D` (15 ossos, pivô verde `(0,0)` na base das garras, altura `1,5 blocos`), `LalaDeformableMesh2D` (densidade adaptativa: rígido em `LOW`, `40` vértices em `MÉDIO`, `112` em `ALTO`, `208` em `MUITO ALTO`) e `LalaCrestXpbdChain` (`0-baked` em `LOW`, `4/6/8` sub-passos nos demais).
   * Implementar as **6 expressões faciais/corporais** (`Neutra`, `Vitória!`, `Dúvida Gentil` com bússola na asa, `Incentivo` com IK apontando, `Falando` com lip-sync real `CurrentSpeechAmplitude` + 8 visemas, `Susto/Ufa`), mantendo a **bússola sempre visível no tornozelo esquerdo** (`anklet_compass_l`) em qualquer orientação.
   * Adicionar aba/modo de inspeção no `ToonStyleLabScene` para auditar cada osso, malha, expressão e curva do topete.
3. **Padrão de Commits Controlados:**
   * `feat(lala-rig): implement 15-bone LalaSkeleton2D, persistent left-ankle compass and 2-bone wing IK`
   * `feat(lala-mesh): add tier-scalable 2D linear-blend skinning and XPBD dynamic crest with LOW fallback`
   * `feat(lala-expressions): wire 6 canonical expressions and real-time TTS amplitude lip-sync`
4. **Critérios de Auditoria e Aceite (DoD):** Inspeção quadro a quadro contra `guia_animacao_lala.jpg` (proporção `1,5 blocos ± 5%`, bússola presente em 100% das poses, transição suave `InertialSpring1D` sem *pop*, `0 B/quadro` alocados em `12.000` ticks de animação nos 4 perfis).

---

### Micro-Fase B.3 — Lalá na Tutoria/Placa Lateral e Repaginação dos 15 Minijogos de Alfabetização
1. **ID e Nome + Dependência Direta:** `B.3 — Integração da Lalá Pousada na Placa/Galho e Moldura Toon nos 15 Minijogos` · **Dependência:** `B.2`.
2. **Escopo Técnico Exato:**
   * Substituir `MascotRenderer` nas cenas de exercício (`SessionScene`, `PlacementScene` e os 15 `IMiniGame`) pelo `LalaRig2DRenderer` no modo **Tutoria (`PR-RIG-LALA`, coluna 4 inferior)**: Lalá pousada sobre a placa de madeira ou galho lateral, apontando com a asa (2-Bone IK) para as vogais/sílabas ativas sem jamais invadir a Zona A.
   * Aplicar a moldura comum de lição (`PR-G1…G3` + `ToonZoneA`): barra superior de madeira, `PillCounter` de estrelas (zero barra de tempo!), cartões de leitura `ToonZoneA` estáticos durante a narração e reações `Vitória!`, `Dúvida Gentil` e `Incentivo` sincronizadas com os 3 níveis de dica pedagógica.
3. **Padrão de Commits Controlados:**
   * `feat(tutor-view): mount LalaRig2DRenderer perched on wooden sign/branch with IK syllable pointing`
   * `refactor(lessons): migrate SessionScene, PlacementScene and lesson HUD to Toon 2D kit and ToonZoneA`
   * `refactor(minigames): reskin all 15 literacy minigames with Toon 2D stage props preserving Exercise contracts`
4. **Critérios de Auditoria e Aceite (DoD):** Suíte `StageP06SwiftHandScenesAndMinigamesTests` 100% verde nos 16 `ExerciseType` (dificuldades 1, 3 e 5); auditoria fonoaudiológica/pedagógica confirmando **zero alteração em BKT/ZPD/Leitner**, zero cronômetro, contraste WCAG AAA na Zona A e `60 FPS` nos 4 perfis.

---

### Micro-Fase B.4 — Repaginação do Mapa-Múndi 2D com Bússola Brilhante e Dissipação de Névoa (`PR-UI-MAPA-ILHAS`)
1. **ID e Nome + Dependência Direta:** `B.4 — WorldMapScene 2D Artesanal, Voo da Lalá com Bússola e Dissipação de Névoa` · **Dependência:** `B.3`.
2. **Escopo Técnico Exato:**
   * Reimplementar `WorldMapScene` fielmente à prancha `PR-UI-MAPA-ILHAS`: oceano ilustrado em camadas, dioramas 2D das ilhas com placas de madeira e barras de progresso, barra superior com retrato de perfil + contadores + botões `Álbum`, `Educador`, `Ajustes`, `Trocar Perfil`, e painel inferior em madeira/corda com retrato animado da Lalá, botão de voz e CTA verde `"Explorar Ilha!"`.
   * Integrar o voo da Lalá (`LalaFlightController` + `LalaRig2DRenderer`) carregando o **pequeno mapa/bússola brilhante** (`PR-RIG-LALA`, coluna 4 meio) e o efeito escalável de **dissipação da névoa cinzenta** ao desbloquear ou sobrevoar novas rotas (cross-fade baked em `LOW`, SDF 1-oitava em `MÉDIO`, shader FBM + trilha luminosa em `ALTO`/`MUITO ALTO`).
3. **Padrão de Commits Controlados:**
   * `feat(world-map): build 2D archipelago diorama, island signposts and bottom narrator deck (PR-UI-MAPA-ILHAS)`
   * `feat(world-map-fx): integrate Lala compass flight and tier-scalable gray fog dissipation shader`
4. **Critérios de Auditoria e Aceite (DoD):** Paridade visual com `PR-UI-MAPA-ILHAS`; desbloqueio de ilhas idêntico à regra de domínio (`ChildProfile.UnlockedWorlds`); `0 B` de malhas 3D carregadas no mapa; fluidez `60 FPS` validada de `LOW` a `MUITO ALTO`.

---

### Micro-Fase B.5 — Mapas Internos das 6 Ilhas (`PR-UI-ILHA-1…6`) e Tela de Prêmio do Baú 2D (`PR-UI-PREMIO-BAU`)
1. **ID e Nome + Dependência Direta:** `B.5 — IslandMapScene 2D e ResultScene (Timeline 4 Etapas do Baú 2D)` · **Dependência:** `B.4`.
2. **Escopo Técnico Exato:**
   * Repaginar `IslandMapScene` conforme `PR-UI-ILHA-1…6`: pergaminho costeiro sobre o mar, nós circulares numerados `1..5` + nó dourado de Fase Bônus (`Tesouro das Vogais`) + Portão do Chefe (`Farol das Vogais`), e a trilha inferior sinalizada pela placa `"MINIJOGOS BÔNUS — Opcionais • Não bloqueiam as fases!"` (já preparada visualmente com estado bloqueado/oculto limpo até os minijogos bônus existirem). As fases de plataforma do Bloco D têm medalhões próprios no mesmo mapa, liberados por `IStoryUnlockPolicy` ([ADR-0032](../adr/0032-four-phases-per-island-and-difficulty-ruler.md)).
   * Repaginar `ResultScene` conforme a timeline exata de 4 etapas da prancha `PR-UI-PREMIO-BAU`:
     1. `0.0s–0.6s`: Chegada & tremor suave do baú 2D artesanal com poeira (sem tremor no Modo Conforto);
     2. `0.6s–1.2s`: Abertura da tampa & explosão de luz, notas e confetes + Lalá celebrando;
     3. `1.2s–2.2s`: Voo das estrelas douradas e revelação da Nova Figurinha do Álbum;
     4. `2.2s+`: Idle & painel de resumo em madeira (`ToonZoneA`) com botões `Ver Álbum`, `Voltar ao Mapa`, `Jogar de Novo`.
3. **Padrão de Commits Controlados:**
   * `refactor(island-map): redesign IslandMapScene for all 6 islands following PR-UI-ILHA-1..6 boards`
   * `refactor(result-scene): implement 4-stage 2D treasure chest reward timeline per PR-UI-PREMIO-BAU`
4. **Critérios de Auditoria e Aceite (DoD):** Comparação visual com `PR-UI-ILHA-1` e `PR-UI-PREMIO-BAU`; persistência de estrelas, figurinhas e subida de nível (`ReadingLevelEstimator`) 100% intacta; substituição completa de `TreasureChest3D`.

---

### Micro-Fase B.6 — Casca Restante, Áreas Adultas (`PR-UI-CONFIG`, `PR-UI-EDUCADOR-*`) e Gate Final do Bloco B
1. **ID e Nome + Dependência Direta:** `B.6 — Configurações, Educador, Perfis, Aposentadoria do Legado 3D e Gate do Bloco B` · **Dependência:** `B.5`.
2. **Escopo Técnico Exato:**
   * Repaginar `SettingsScene` fielmente a `PR-UI-CONFIG` (exibindo GPU detectada, seletores `Automático / Baixo / Médio / Alto / Muito Alto`, proteção `60 FPS`, toggles finos, Modo Conforto e Cenário Favorito), `EducatorPanelScene` (`PR-UI-EDUCADOR-RESUMO` e `PR-UI-EDUCADOR-IA`), `ProfileSelectScene`, `CreateProfileScene`, `WelcomeOnboardingScene`, `LegalTermsScene`, `ParentalGateOverlay`, `IntakeTriageScene`, `StickerAlbumScene` e `LoadingTransitionScene`.
   * Promover o visual Toon 2D a padrão do produto e desativar/remover `Map3D/` do caminho ativo de execução.
3. **Padrão de Commits Controlados:**
   * `refactor(settings-ui): reskin SettingsScene to PR-UI-CONFIG wired to GraphicsQualityManager`
   * `refactor(adult-shell): reskin EducatorPanel, Onboarding, Profiles, Album and ParentalGate to Toon 2D`
   * `chore(cutover): promote Toon 2D as default visual pipeline and retire legacy 3D map/chest passes`
4. **Critérios de Auditoria e Aceite — GATE OBRIGATÓRIO DE CONCLUSÃO DO BLOCO B (DoD):**
   * **16 de 16 cenas** e **15 de 15 minijogos de alfabetização** 100% no novo padrão cartoon das pranchas.
   * Suíte completa de testes (`Domain`, `Application`, `Infrastructure`, `Game SwiftHand`, `Tools`, `ArtBake`) 100% verde + `--golden-replay --seed 42` íntegro.
   * Benchmark formal de 60 segundos aprovado nos **4 perfis (`LOW`, `MÉDIO`, `ALTO`, `MUITO ALTO`)** respeitando RAM, VRAM e `60 FPS` (`p95 <= 16,67 ms`), **antes de iniciar C.1**.

---

## BLOCO C — Núcleo do Minigame de Plataforma (Motor e Controles em Sandbox)

### Micro-Fase C.1 — Física de Plataforma em Fixed Timestep (`150 ms` Coyote Time, Atrito e Pulo Variável)
1. **ID e Nome + Dependência Direta:** `C.1 — PlatformerKinematics2D: Passo Fixo, Atrito, Inércia, Coyote 150ms e Input Buffer` · **Dependência:** `B.6` (**Bloco B 100% aprovado**).
2. **Escopo Técnico Exato:**
   * Criar em `AlphaKids.Domain/Platformer/` (puro C#, zero Raylib, 100% determinístico) o resolvedor `PlatformerMotor2D` sobre colisão de grade abstrata `ITileCollisionQuery` (`Solid`, `OneWayTop`, `Slope45`, `WaterBuoyant`).
   * Calibrar passo fixo $h = 1/60\text{ s}$: aceleração $1\,450\text{ px/s}^2$, atrito e inércia de pouso $1\,850\text{ px/s}^2$, **`CoyoteTime = 150 ms` (`9 ticks`)**, **`JumpBuffer = 133 ms` (`8 ticks`)** e gravidade assimétrica de pulo variável.
3. **Padrão de Commits Controlados:**
   * `feat(platformer-core): implement deterministic fixed-timestep PlatformerMotor2D with slopes and one-way tiles`
   * `test(platformer-core): verify exact 150ms coyote time, 133ms jump buffer and landing inertia curves`
4. **Critérios de Auditoria e Aceite (DoD):** Testes unitários determinísticos provando que um salto comandado no tick `9` (`150 ms`) após sair da plataforma decola com sucesso e no tick `10` não decola; `0 B/tick` de alocação no GC.

---

### Micro-Fase C.2 — Mecânicas Aéreas da Lalá (Voo Rápido 6 Frames, Planar/Mergulho) e Hitbox/Hurtbox das Asas
1. **ID e Nome + Dependência Direta:** `C.2 — Máquina de Estados Aéreos da Lalá e Colisão Sincronizada Asa/Tronco` · **Dependência:** `C.1`.
2. **Escopo Técnico Exato:**
   * Expandir `PlatformerMotor2D` com os estados exclusivos da Lalá (`IdleAir`, `FastFlight6Frames`, `Glide`, `ControlledDive`, `ComicStartleRecovery`) e acoplar seus sinais (`velocity`, `grounded`, `gliding`, `dashing`) ao `LalaRig2DRenderer` (compensação pendular da cauda, inclinação aerodinâmica, *squash & stretch* de pouso e reação física do topete XPBD).
   * Implementar `LalaCollisionRig2D`: **Hurtbox circular central** (`r = 12,5 px` no tronco) separada das **Hitboxes cinemáticas das pontas das asas** (`wing_l_tip`, `wing_r_tip`) para coleta aérea e acionamento de alavancas.
3. **Padrão de Commits Controlados:**
   * `feat(platformer-lala): add 6-frame fast flight, glide, dive and tail-balance state machine`
   * `feat(platformer-collision): synchronize forgiving torso hurtbox and wing-tip interaction hitboxes`
4. **Critérios de Auditoria e Aceite (DoD):** Testes de colisão provando que um obstáculo tocando apenas a ponta da asa **não** aciona dano no tronco, enquanto uma concha/alavanca tocada pela ponta da asa é acionada com precisão; `0` regressão nas cenas do jogo base.

---

### Micro-Fase C.3 — Câmera 2D Adaptativa, Modo Assistido Inclusivo e `PlatformerSandboxScene`
1. **ID e Nome + Dependência Direta:** `C.3 — Câmera 2D, Modo Assistido Sem Game Over e Cena Isolada de Sandbox` · **Dependência:** `C.2`.
2. **Escopo Técnico Exato:**
   * Implementar `PlatformerCamera2D` (*look-ahead* horizontal suave, plataforma *snap* vertical somente ao pousar para evitar enjoo, e redução automática de deslocamento no **Modo Conforto**).
   * Implementar **Modo Assistido Inclusivo** (resgate automático em bolha dourada ao cair em fosso, sem perda punitiva, controles touch $\ge 96\text{ px}$ espelhando teclado/gamepad) e montar `PlatformerSandboxScene` acessível apenas via `--scene platformer_sandbox` (totalmente isolada do fluxo infantil de produção).
3. **Padrão de Commits Controlados:**
   * `feat(platformer-camera): implement comfort-aware 2D platformer camera with vertical landing deadzone`
   * `feat(platformer-sandbox): add isolated PlatformerSandboxScene with bubble-rescue assisted mode and touch HUD`
4. **Critérios de Auditoria e Aceite (DoD):** Execução de pista de obstáculos completa em `--scene platformer_sandbox` validando física, estados de animação da Lalá, replay determinístico e `60 FPS` cravados nos 4 perfis (`LOW` com topete baked a `MUITO ALTO` com XPBD 8 sub-passos).

---

## BLOCO D — Engenharia de Fases e Narrativa (Grade 32×32 e Fase 1-C)

### Micro-Fase D.1 — Parser de Grade `32×32` (`160 × 24` em 5 Setores, `96 × 24` em 3 na fase D), Object Pooling e Camera Culling
1. **ID e Nome + Dependência Direta:** `D.1 — Parser/Validador de Fase 32x32, SoA Entity Pool e Frustum Culling` · **Dependência:** `C.3`.
2. **Escopo Técnico Exato:**
   * Criar `PlatformerStageDocument` + `PlatformerStageValidator` (garantindo célula `32 × 32`, setores contíguos, presença de spawn, checkpoint e saída, sem sobreposição ilegal de colisores). A grade é `160 × 24` com `5` setores nas fases A, B e C, onde a rota secreta é obrigatória, e `96 × 24` com `3` setores na fase D, que tem a arena no lugar dela ([ADR-0032](../adr/0032-four-phases-per-island-and-difficulty-ruler.md)).
   * Implementar `TilemapChunkRenderer2D` (culling horizontal $O(1)$ desenhando apenas as $\sim 44$ colunas visíveis sobre o parallax costeiro de 4 camadas) e `PlatformerEntityPool` (`128` entidades SoA pré-alocadas, `0 B/quadro`).
3. **Padrão de Commits Controlados:**
   * `feat(stage-grid): add 160x24 and 96x24 (32x32) stage schema, parser and structural validator`
   * `feat(stage-runtime): implement O(1) camera column culling and zero-allocation SoA entity pool`
4. **Critérios de Auditoria e Aceite (DoD):** Varredura de câmera de `x = 0` até o fim da fase (`5120 px`, ou `3072 px` na fase D) mantendo `0 B` alocados no GC, `< 45` *draw calls* totais no `LOW` e validação de rejeição segura para JSONs de fase malformados.

---

### Micro-Fase D.2 — Fase 1-C (`PR-F1C`): Setores 1 e 2 (Base das Vogais, Molas, Alavancas e Barreiras)
1. **ID e Nome + Dependência Direta:** `D.2 — Construção da Fase 1-C (Setores 1 e 2): Escadaria Inicial, Vogais e Andaimes` · **Dependência:** `D.1`.
2. **Escopo Técnico Exato:**
   * Empacotar os tiles e props costeiros de `PR-B1`, `PR-G1` e `PR-C1-INIMIGOS/AMIGOS` no atlas `ilha1_stage`.
   * Construir e calibrar os **Setores 1 (`cols 0..31`) e 2 (`cols 32..63`) da Fase 1-C (`Escadaria do Farol Cercado`)**: placa `[A]`, degraus com trilha fonêmica `A, E, I, O, U`, mola costeira, andaimes `OneWayTop`, bloco de concreto, **Alavanca Azul** acionável pelas asas e patrulha legível do Caranguejo-Pinça.
3. **Padrão de Commits Controlados:**
   * `feat(stage-1c): pack Island 1 modular tileset (PR-B1) and coastal interactive props`
   * `feat(stage-1c): build Sectors 1 and 2 of Fase 1-C with vowel shell triggers, spring, lever and crab patrol`
4. **Critérios de Auditoria e Aceite (DoD):** Geometria e posicionamento conferidos contra os Setores 1 e 2 de `FASE 1-C ESCADARIA DO FAROL CERCADO (ILHA 1).jpeg`; pronúncia fonêmica clara ao tocar cada vogal; travessia testada com e sem Modo Assistido.

---

### Micro-Fase D.3 — Fase 1-C (`PR-F1C`): Setores 3 e 4 (Jangada Checkpoint, Castelos `1,5 s`, Lentes e `Fenda do Caderno`)
1. **ID e Nome + Dependência Direta:** `D.3 — Construção da Fase 1-C (Setores 3 e 4): Checkpoint, Lentes do Farol e Rota Secreta` · **Dependência:** `D.2`.
2. **Escopo Técnico Exato:**
   * Construir o **Setor 3 (`cols 64..95`)**: terraço inundado com **`Jangada Checkpoint`**, cavidade inferior do caranguejo, plataformas móveis listradas (`preto/amarelo`) sincronizadas pelo relógio global e **Castelos de Areia (`1,5 s` com aviso `!`)** sobre os fossos de pedra.
   * Construir o **Setor 4 (`cols 96..127`)**: pátio de andaimes com o **Desafio das 3 Lentes do Farol** (cada lente abre um micro-gatilho calmo de leitura de vogal/sílaba na `ToonZoneA` estática e sem cronômetro para erguer a comporta vertical listrada correspondente) + passagem oculta descendente da **`Fenda do Caderno`** até o colecionável secreto `CADERNO`.
3. **Padrão de Commits Controlados:**
   * `feat(stage-1c): implement Jangada checkpoint, synced moving blocks and 1.5s sandcastle platforms (Sector 3)`
   * `feat(stage-1c): implement 3 lighthouse lens gates with calm Zone A prompts and secret Caderno cave (Sector 4)`
4. **Critérios de Auditoria e Aceite (DoD):** Verificação de que o `ToonZoneA` congela o mundo durante a leitura na lente (zero perigo, zero relógio); respawn exato na `Jangada Checkpoint`; descoberta e persistência do `CADERNO` na rota secreta testadas *headlessly*.

---

### Micro-Fase D.4 — Fase 1-C: Setor 5 (Cume do Farol & Tico) e Integração Narrativa com o Mapa da Ilha 1
1. **ID e Nome + Dependência Direta:** `D.4 — Setor 5 da Fase 1-C, Conectores Narrativos e Desbloqueio no Mapa da Ilha 1` · **Dependência:** `D.3`.
2. **Escopo Técnico Exato:**
   * Construir o **Setor 5 (`cols 128..159`)**: portão libertado, **Farol das Vogais** reacendendo seu feixe pulsante máximo, faixa musical de vitória, recepção animada do **Tico Tucano** no poleiro e transição em íris para a recompensa.
   * Substituir `NoOpStoryUnlockPolicy`, `EmptyPlatformerStageCatalog` e `IPlatformerLauncher` pelas implementações reais da Ilha 1: liberar no Mapa Interno da Ilha 1 (`PR-UI-ILHA-1`) os quatro medalhões das fases de plataforma, que são próprios e não usam a trilha dos minijogos bônus ([ADR-0032](../adr/0032-four-phases-per-island-and-difficulty-ruler.md)), em harmonia com o domínio pedagógico (regra inclusiva de trilha dupla: o minigame recompensa com figurinhas/caderno e encantamento narrativo, **sem jamais bloquear** o avanço de alfabetização de uma criança que prefira focar só nas lições).
3. **Padrão de Commits Controlados:**
   * `feat(stage-1c): complete Sector 5 lighthouse summit celebration with Tico reception`
   * `feat(expansion): wire IStoryUnlockPolicy, StageCatalog and PlatformerLauncher into Island 1 map`
   * `test(e2e): add headless end-to-end traversal and 4-profile benchmark audit for Fase 1-C`
4. **Critérios de Auditoria e Aceite (DoD):**
   * Travessia completa dos 5 setores da Fase 1-C (`inicio → Jangada → Lentes → Fenda do Caderno → Farol/Tico`) aprovada visualmente contra `PR-F1C`.
   * Progresso pedagógico (`ChildProfile`, BKT, Leitner, figurinhas e caderno) íntegro antes, durante e após a fase.
   * Auditoria final de desempenho aprovada nos **4 perfis (`LOW <= 96 MB VRAM`, `MÉDIO <= 192 MB`, `ALTO <= 384 MB MSAA`, `MUITO ALTO <= 768 MB SSAA/MSAA 8x + Zero-Loading`)** a **60 FPS estáveis** com `0` avisos de compilação e `100%` da suíte de testes verde.
