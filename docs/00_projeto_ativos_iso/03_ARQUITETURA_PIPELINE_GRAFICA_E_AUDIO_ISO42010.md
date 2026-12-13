# 03 — DESCRIÇÃO ARQUITETURAL DA PIPELINE GRÁFICA 2D E DE ÁUDIO (ISO/IEC/IEEE 42010)

- **Identificador do Documento:** `AK-ISO-42010-ARCH-003`
- **Versão:** `1.0.0`
- **Data de Emissão:** `2026-12-13`
- **Status:** `APROVADO — BASELINE GATE 0 (2026-12-13)`
- **Norma de Referência:** `ISO/IEC/IEEE 42010:2022` (*Systems and software engineering — Architecture description*)

---

## 1. Identificação de Stakeholders e Preocupações Arquiteturais (ISO 42010 §5)

| Stakeholder | Preocupações Arquiteturais Primárias (*Concerns*) |
| :--- | :--- |
| **Criança Leitora (6–10 anos, com ou sem dislexia)** | Fluidez absoluta (60 FPS sem engasgos), clareza visual das letras na Zona A, pronúncia humana cristalina de fonemas/sílabas e encantamento visual digno de animação 2D. |
| **Diretor Criativo / Produtor (Patrocinador)** | Fidelidade 100% às 76 pranchetas ilustradas, eliminação definitiva da "arte de programador" procedural, facilidade *plug-and-play* para gravar/atualizar vozes e sprites sem quebrar código. |
| **Escolas e Famílias (Hardware Modesto)** | Execução offline estável em notebooks/PCs com **8 GB de RAM compartilhada e GPU integrada** (Intel UHD / Vega), baixo consumo de disco e inicialização rápida (`< 1,5 s`). |
| **Engenharia de Software e QA** | Preservação inviolável de `AlphaKids.Domain` (`.NET 9`, BKT/ZPD/Leitner, 1.878 testes), desacoplamento total entre código e ativos, determinismo e segurança de memória (`0 unsafe`). |

---

## 2. Decisão Arquitetural de Base Gráfica e Engine (ADR Estrutural)

### 2.1 Diagnóstico da Causa-Raiz do "Mash-Up" Atual
O limite visual observado até a Micro-Fase `B.3` **não decorre de incapacidade da GPU ou da API OpenGL 3.3**, mas exclusivamente da decisão antiga (`ADR-0003`) de **tentar desenhar ilustrações via código C# usando formas geométricas primitivas** (`DrawCircle`, `DrawRectangleRounded`, `BezierCurve`) em vez de renderizar **texturas ilustradas, `9-slice` e malhas 2D UV-mapeadas**. Qualquer engine comercial (Godot, Unity ou Unreal) alimentada por círculos e retângulos via código produziria o mesmo visual sintético; inversamente, qualquer renderizador OpenGL 3.3 alimentado pelas texturas ilustradas recortadas em alta definição, `9-slice` e malhas deformáveis entrega exatamente os pixels das pranchetas a `< 2 ms` por quadro.

### 2.2 Matriz Comparativa Multicritério de Engines / Stacks (Foco: 2D Ilustrado + 60 FPS em 8 GB RAM / iGPU)

| Critério Técnico (ISO 25010) | **Opção A (RECOMENDADA):** Manter `.NET 9 + Raylib 8.1 (OpenGL 3.3)` substituindo 100% do procedural por Pipeline de Ativos Ilustrados + Meshes UV + Manifesto Áudio | **Opção B:** Migrar Camada Visual para **Godot 4.3+ (.NET / C#)** em modo *Compatibility (OpenGL 3.3)* | **Opção C:** Migrar para **PixiJS v8 / Phaser 3** (empacotado via Electron ou Tauri/WebView2) | **Opção D:** Migrar para **Unreal Engine 5 (Paper2D / PaperZD)** |
| :--- | :--- | :--- | :--- | :--- |
| **Fidelidade Visual Máxima às Pranchetas** | **100%** (PNGs/BC7 pré-multiplicados, `NPatch 9-slice`, malhas 2D UV + shaders GLSL 330) | **100%** (`Sprite2D`, `NinePatchRect`, `Polygon2D`/`Skeleton2D` + shaders) | **100%** (WebGL2 batching, `NineSliceSprite`, Spine/Mesh) | **Baixa adequação 2D** (`Paper2D` defasado; pipeline 3D PBR força pós-processamento pesado para 2D puro) |
| **Desempenho em 8 GB RAM + GPU Integrada (UHD 620 / Vega 8)** | **Excelente (60 FPS a ~1,8 ms/frame)**; RAM total `~120–240 MB`; boot `< 1,2 s` | **Muito Bom em GLES3** (`60 FPS`; RAM `~240–360 MB`). *Risco:* renderer Vulkan (*Forward+*) engasga em iGPUs antigas | **Moderado/Ruim em Electron** (`450–800 MB` RAM base + micro-stutters de GC JS); razoável em WebView2 (`~250 MB`) | **Inadequado / Reprovado** (`1,5–3,5 GB` RAM, DX11/12 pesado, `< 25 FPS` em iGPUs escolares modestas) |
| **Preservação do Núcleo Pedagógico `.NET 9` (BKT/ZPD/Leitner + 1.878 Testes)** | **100% Intacto e Nativo** (zero ponte entre linguagens, zero reescrita de domínio/persistência DPAPI) | **Alta** (reaproveita `AlphaKids.Domain.dll` via Godot .NET, mas exige reescrever 100% de `AlphaKids.Game` e testes de cena) | **Baixa** (exige reescrever domínio em TypeScript ou manter servidor local C# / WASM Blazor com latência IPC) | **Nula** (exige reescrita integral em C++/Blueprints, alto risco de regressão pedagógica) |
| **Infraestrutura Já Construída e Testada no Repositório** | Reaproveita `AlphaKids.AtlasPacker` (Voronoi + BC7 + escalas), `GraphicsQualityManager`, `RenderPassGraph` (Zona A isolada) e `LalaSkeleton2D` | Descarta `RenderPassGraph`, cenas, 15 minijogos e testes headless atuais (~3–5 semanas de retrabalho puro de portabilidade) | Descarta 100% da camada `Game` e `Infrastructure` | Descarta 100% do código existente |
| **Formato dos Ativos Produzidos nesta Fase 0** | **Formatos Abertos Universais** (`PNG` + `JSON Atlas/9-slice/Mesh` + `OGG/WAV` + `audio_manifest.json`) | Consome exatamente os mesmos PNGs, JSONs e OGGs | Consome exatamente os mesmos PNGs, JSONs e OGGs | Exige importação fechada `.uasset` |

### 2.3 Veredito Arquitetural
1. **Descarte Imediato da Unreal Engine:** Desproporcional e contraindicada para 2D ilustrado educacional focado em GPUs integradas e PCs de 8 GB RAM.
2. **Descarte de PixiJS/Phaser para Desktop Offline Escolar:** Sobrecarga desnecessária de memória do navegador embutido e quebra da arquitetura nativa `.NET 9` + DPAPI.
3. **Decisão Adotada — Opção A (Pipeline 100% Baseada em Ativos Ilustrados e Pré-Gravados sobre `.NET 9` + `Raylib 8.1 / OpenGL 3.3`), com Padronização Agnóstica de Formato de Ativos:**
   - Expurgamos **100%** da arte procedural e do TTS sintetizado.
   - Adotamos na camada de ativos **formatos abertos padrão da indústria** (`PNG RGBA` + `Atlas/9-Slice JSON` + `DragonBones / Spine / Mesh2D JSON` + `OGG Vorbis / WAV` + `audio_manifest.json`).
   - **Garantia Estratégica Anti-Lock-in:** Como a biblioteca de ativos inteira é agnóstica de engine e o núcleo pedagógico (`AlphaKids.Domain`) é `.NET` puro, o Lote 1 (Prova de Conceito do Mapa das Ilhas) validará imediatamente o visual 1:1 na stack `.NET 9 + Raylib`; e, caso no futuro deseje-se um editor visual de cena como Godot 4 .NET, **100% das bibliotecas de imagens, malhas, áudio e domínio C# são portáveis sem refazer um único ativo**.

---

## 3. Visão Lógica — Desacoplamento Total Código × Ativos (ISO 42010 Viewpoint 1)

```mermaid
flowchart TD
    subgraph DOMAIN["Núcleo Pedagógico Inviolável (.NET 9 Puro — Zero Dependência Gráfica/Áudio)"]
        BKT["BKT / ZPD / Leitner / Dislexia"]
        EX["16 Contratos de Exercise & Lexicon"]
        CAT["Catálogos Puros de IDs:<br/>VisualAssetId / RigId / AudioClipId"]
    end

    subgraph PIPELINE["Pipeline Offline de Build de Ativos (tools/)"]
        RAW["Fontes Abertas & Gravações Master<br/>(.kra/.psd 3x, .png recortados, .wav 48kHz/24b)"]
        IMG_TOOL["Image & Mesh Builder (Python + AtlasPacker)<br/>Trim + Sangria Voronoi + 9-Slice + Malha UV + BC7"]
        AUD_TOOL["Audio Builder (Python + FFmpeg)<br/>Trim Silêncio + EBU R128 LUFS + Envelope LipSync 60Hz"]
        PACKS["Pacotes Runtime Imutáveis (Assets/Packs/)<br/>*.atlas.json + *.png/*.dds + *.rig.json + audio_manifest.json + *.ogg/*.wav"]
        RAW --> IMG_TOOL --> PACKS
        RAW --> AUD_TOOL --> PACKS
    end

    subgraph RUNTIME["Camada de Apresentação Data-Driven (AlphaKids.Game)"]
        GQM["GraphicsQualityManager<br/>(LOW 0.5x | MÉDIO 1x | ALTO 1x+FX | MUITO ALTO 2x)"]
        ATLAS_LIB["Atlas & NineSlice Renderer<br/>(Premultiplied Alpha + DrawTextureNPatch)"]
        MESH_LIB["TexturedMeshRig2DRenderer<br/>(UV Skinning LBS + 2-Bone IK + XPBD)"]
        SHADERS["Shaders GLSL 330 Leves<br/>(Água UV, Feixe Farol, Névoa Mapa, Brisa)"]
        AUDIO_ENG["ManifestAudioEngine<br/>(3 Buses: Voice / SFX / Music + LipSync + Fallback)"]
    end

    CAT --> RUNTIME
    PACKS --> ATLAS_LIB
    PACKS --> MESH_LIB
    PACKS --> AUDIO_ENG
    GQM --> ATLAS_LIB
    GQM --> MESH_LIB
    GQM --> SHADERS
```

---

## 4. Visão da Pipeline de Renderização 2D, 9-Slice e Malhas Deformáveis (Viewpoint 2)

### 4.1 Ordem Estrita de Composição e Preservação da Zona A
1. **Camadas de Cenário / Parallax (`Z = 0..399`):** Quads texturizados a partir dos atlases `env_*` (`L1_sky` -> `L2_midfar` -> `L3_midground` -> `L4_foreground`). No perfil `MÉDIO`+, aplica-se deslocamento suave de UV/vértice para ondas do mar e balanço de folhagens; no perfil `LOW`, renderiza os mesmos PNGs ilustrados em `0.5×` sem shaders pesados.
2. **Atores, Props Animados e Malhas Deformáveis (`Z = 400..699`):**
   - Cada personagem é descrito por um arquivo declarativo `*.rig.json` (compatível com exportação **DragonBones / Spine 2D** ou gerador Delaunay próprio) contendo:
     - Hierarquia de ossos 2D com comprimentos, pivôs e limites angulares de **2-Bone IK**;
     - Lista de *slots* com ordem de desenho (*draw order*) e *attachments* trocáveis (6 expressões de olhos/sobrancelhas, 8 visemas de boca/bico, adereços como bússola aberta, mapa luminoso, caderno da Bia, sanfona);
     - Malhas triangulares UV (`vertices[]`, `uvs[]`, `triangles[]`, `boneWeights[]` até 4 ossos por vértice) deformadas em *buffers* pré-alocados (`ArrayPool` / arrays fixos por instância = **`0 B/frame` de GC!**) e enviadas à GPU em lote único pelo mesmo Texture Atlas do personagem;
     - Cadeias secundárias **XPBD** (`topete`, `lenço`, `fitas`, `maria-chiquinha`) deformando os ossos da ponta conforme velocidade/vento (`4..8` sub-passos em `MÉDIO..MUITO ALTO`; curva harmônica pré-assada em `LOW`).
3. **UI Ilustrada em 9-Slice e Zona A Protegida (`Z = 700..999`):**
   - Renderizada **fora** de qualquer passe de MSAA de mundo ou *bloom*, mantendo nitidez sub-pixel perfeita para `Lexend` e bordas de madeira/pergaminho via `DrawTextureNPatch`.
4. **Overlays de Legenda Acessível e Telemetria (`Z = 1000..1199`).**

### 4.2 Pipeline de Cor e Transparência (Fim Definitivo de Serrilhado e Halos)
- **Espaço e Alpha:** Texturas exportadas em sRGB 8-bit por canal, convertidas no `AlphaKids.AtlasPacker` para **Premultiplied Alpha** (`RGB' = RGB * A`) após aplicar **4 px de dilatação Voronoi** das cores da borda para fora da máscara alpha.
- **Blend State em Runtime:** `RL_BLEND_CUSTOM_SEPARATE` (`GL_ONE, GL_ONE_MINUS_SRC_ALPHA`), eliminando 100% das franjas escuras na filtragem `TEXTURE_FILTER_BILINEAR` / `TRILINEAR` com mipmaps controlados.

---

## 5. Visão do Novo Motor de Áudio Baseado em Manifesto (Viewpoint 3)

### 5.1 Componentes a Remover / Isolar para Descarte Definitivo
Na transição aprovada pós-Gate 0, serão removidos do grafo de produção:
- `src/AlphaKids.Infrastructure/Speech/Sapi5SpeechBackend.cs`
- `src/AlphaKids.Infrastructure/Speech/WinRtOneCoreSpeechBackend.cs`
- `src/AlphaKids.Infrastructure/Speech/PiperOnnxVoiceBackend.cs`
- `src/AlphaKids.Infrastructure/Speech/LayeredVoiceBackend.cs`
- `src/AlphaKids.Infrastructure/Speech/WindowsSpeechService.cs`
- `src/AlphaKids.Game/Audio/ProceduralAudio.cs` e `BrazilianMusicComposer.cs`

### 5.2 Arquitetura do Novo `ManifestAudioEngine`
1. **Carregamento e Residência Enxuta em RAM (`< 24 MB` de áudio residente):**
   - **SFX de UI e Fonemas Curtos (`< 1,5 s`):** Carregados como `Sound` descomprimido em memória (`PCM16 44.1 kHz Mono`) no boot/troca de cena para **latência zero (`< 5 ms`)**.
   - **Falas de Personagens, Frases, Adivinhas, Ambiências e Trilhas Musicais (`>= 1,5 s`):** Reproduzidos via *streaming* `Music` (`OGG Vorbis`) em buffer circular de `64 KB`, consumindo memória desprezível e `0 ms` de travamento de disco.
2. **3 Barramentos Independentes (`AudioBus`):**
   - `Bus.Voice` (volume padrão `100%`, alvo `-16 LUFS`, Mono centralizado);
   - `Bus.Sfx` (volume padrão `80%`, alvo `-18 LUFS`, Mono/Estéreo leve);
   - `Bus.MusicAmbience` (volume padrão `35%`, alvo `-23 LUFS` música / `-28 LUFS` ambiência, Estéreo, com *auto-ducking* suave de `-9 dB` sempre que `Bus.Voice.IsPlaying == true`).
3. **Lip-Sync Determinístico sem DSP em Runtime:**
   - Durante o build offline, o script Python lê a forma de onda final de cada fala, calcula o envelope RMS janelado a cada `16,67 ms` (`60 Hz`), aplica curva perceptual de abertura bucal e grava o array quantizado (`0..255` em Base64 ou `uint8[]`) no campo `lipSyncEnvelope60Hz` do `audio_manifest.json`.
   - Em runtime, `CurrentSpeechAmplitude` é uma simples leitura `O(1)` interpolada `envelope[(int)(playbackTimeSec * 60f)] / 255f` — **custo zero de CPU e 100% sincronizado com o bico da Lalá e as bocas de Lucas, Bia, Tico e chefes!**

---

## 6. Divisão Operacional de Ferramentas (Estação do Criador vs. Automação do Agente)

| Etapa da Pipeline | Ferramentas que **VOCÊ** Instala / Opera Localmente | Ferramentas / Scripts que **EU (Agente)** Opero no Ambiente |
| :--- | :--- | :--- |
| **1. Infraestrutura CLI Base (Instalação Única)** | `winget install Gyan.FFmpeg` + `pip install pillow opencv-python-headless scipy rembg onnxruntime soundfile` (+ opcional `winget install ImageMagick.ImageMagick`) | Execução direta via PowerShell / Python 3.13 / `.NET 9` já presentes na máquina (`C:\Python313`, `C:\Program Files\dotnet`) |
| **2. Separação de Camadas e Retoque de Ilustração** | **Krita** (gratuito, `winget install KDE.Krita`) ou **Photoshop / Affinity Photo** para separar elementos sobrepostos das pranchetas JPEG e preencher fundos (*inpainting*) | Scripts Python (`tools/art_pipeline/`) para recorte automático de objetos isolados, remoção de fundo (`rembg`), *alpha matting*, verificação de dimensões, adição de sangria e geração de guias de `9-slice` |
| **3. Rigging 2D e Malhas Deformáveis** | **DragonBones Pro** (gratuito, exporta JSON aberto de esqueleto + *mesh* + IK) **ou** **Spine 2D** **ou** **Rive** | Conversor/validador `tools/art_pipeline/rig_compiler.py` + gerador automático de malhas triangulares Delaunay UV com pesos LBS para peças PNG fatiadas |
| **4. Empacotamento de Atlases e Compressão GPU** | Nenhuma ação manual necessária | **`AlphaKids.AtlasPacker`** (`.NET 9`, já no repositório): gera escalas `0.5× / 1.0× / 2.0×`, *Voronoi color-bleed*, *premultiplied alpha*, `BC7 DDS` e validação de orçamento VRAM |
| **5. Produção de Vozes, Fonemas e SFX** | **ElevenLabs** (vozes expressivas PT-BR) + **Audacity / Reaper** (gravação humana limpa de 10 min dos 31 fonemas isolados puros) + bibliotecas royalty-free de SFX | Pipeline `tools/audio_pipeline/master_audio.py` (`FFmpeg`): corte exato de silêncio, normalização **EBU R128 (`-16/-18/-23 LUFS`)**, conversão `OGG/WAV`, cálculo do envelope *lip-sync* `60 Hz` e auditoria contra `audio_manifest.schema.json` |
