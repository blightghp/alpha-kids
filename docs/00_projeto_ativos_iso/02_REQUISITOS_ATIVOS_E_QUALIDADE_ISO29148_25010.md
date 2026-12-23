# 02 — ESPECIFICAÇÃO DE REQUISITOS DE ATIVOS E MODELO DE QUALIDADE (ISO/IEC/IEEE 29148 & ISO/IEC 25010)

- **Identificador do Documento:** `AK-ISO-29148-25010-REQ-002`
- **Versão:** `1.1.0`
- **Data de Emissão:** `2026-12-13`
- **Status:** `APROVADO — BASELINE GATE 0 (2026-12-13)`
- **Alteração `1.1.0` (`2026-12-23`):** exceção de `DEC-10` em `REQ-VIS-001`, aprovada pelo Patrocinador.
- **Normas de Referência:** `ISO/IEC/IEEE 29148:2018` (Engenharia de Requisitos), `ISO/IEC 25010:2023` (Modelo de Qualidade de Produto de Software), `WCAG 2.2 Nível AAA` (Acessibilidade Visual e Cognitiva)

---

## 1. Convenções Normativas (ISO/IEC/IEEE 29148 §5.2.5)

Cada requisito deste documento é atômico, não ambíguo, rastreável e verificável:
- **DEVE (*SHALL*):** Requisito obrigatório e bloqueante no Gate de Transição.
- **NÃO DEVE (*SHALL NOT*):** Proibição arquitetural absoluta verificada por análise estática ou teste automatizado.
- **Métodos de Verificação:**
  - `A` = Análise Estática / Linter de Código e Manifesto
  - `T` = Teste Automatizado de Unidade / Integração / Benchmark
  - `I` = Inspeção Visual ou Auditiva Lado a Lado contra Prancha/Roteiro
  - `D` = Demonstração em Runtime no Hardware Alvo

---

## 2. Regras Arquiteturais Inegociáveis (Restrições de Projeto)

| ID | Declaração Normativa do Requisito | Método | Critério Objetivo de Aceite |
| :--- | :--- | :---: | :--- |
| **REQ-ARC-001** | **Proibição de Arte por Geometria Primitiva:** O código de runtime das cenas, mapas, minijogos, personagens e componentes de UI **NÃO DEVE** desenhar cenários, ilhas, vegetação, personagens, ícones, botões ou molduras utilizando primitivas geométricas (`DrawCircle*`, `DrawEllipse*`, `DrawRectangle*`, `DrawTriangle*`, `DrawPoly*`, `DrawLine*`, `BezierCurve` procedural). | `A`, `I` | `0` chamadas de desenho geométrico em código de apresentação homologado; primitivas permitidas **exclusivamente** em: (a) overlay de diagnóstico `F3`/`F12` de hitboxes, (b) retângulos de recorte `BeginScissorMode`, e (c) fundo sólido uniforme de área estrita de leitura Zona A quando embutido dentro de moldura ilustrada `9-slice`. |
| **REQ-ARC-002** | **Remoção Total de TTS Sintetizado e Áudio Procedural:** O sistema **DEVE** remover/desativar definitivamente todos os sintetizadores de fala em tempo de execução (`SAPI5`, `WinRT OneCore`, `Piper ONNX`) e geradores procedurais de música/SFX (`ProceduralAudio`, `BrazilianMusicComposer`), reproduzindo **100%** dos sons a partir de arquivos pré-gravados indexados em `audio_manifest.json`. | `A`, `T` | `0` referências a `System.Speech`, `Windows.Media.SpeechSynthesis` ou síntese PCM procedural no grafo de execução do jogo; `100%` dos disparos de áudio resolvidos por `AudioClipId` no manifesto. |
| **REQ-ARC-003** | **Inviolabilidade do Núcleo Pedagógico:** A refatoração visual e sonora **NÃO DEVE** alterar contratos, fórmulas matemáticas ou estados de `AlphaKids.Domain` e `AlphaKids.Application` (`BKT`, `ZPD`, `Leitner`, `ErrorPatternAnalyzer`, `ExerciseGenerator`, `IslandStageMap`). | `A`, `T` | `100%` dos testes de `AlphaKids.Domain.Tests` e `AlphaKids.Application.Tests` aprovados e hash do `--golden-replay --seed 42` inalterado. |
| **REQ-ARC-004** | **Desacoplamento Dados-Código (*Data-Driven Assets*):** Nenhum caminho físico de arquivo `.png`, `.ogg` ou `.wav`, coordenada de recorte UV, margem de `9-slice` ou duração de clipe **DEVE** ser codificado em literais espalhados pelas cenas; toda resolução **DEVE** ocorrer via manifestos tipados validados no boot/build (`*.atlas.json`, `*.rig.json`, `audio_manifest.json`). | `A`, `T` | Falha imediata em tempo de build (`dotnet test` / `AtlasPacker validate`) caso um ID referenciado no catálogo não exista no manifesto ou viole o JSON Schema. |

---

## 3. Requisitos Funcionais da Biblioteca Visual (ISO 29148)

| ID | Declaração Normativa do Requisito | Método | Critério Objetivo de Aceite |
| :--- | :--- | :---: | :--- |
| **REQ-VIS-001** | **Fidelidade 1:1 às Pranchetas:** Todo ativo visual renderizado em tela **DEVE** preservar integralmente o traço orgânico caligráfico, a textura pictórica (madeira, corda, folhagem, água, penas, tecidos), a paleta cromática e a iluminação quente das 76 pranchetas de `docs/toons/`. **Exceção (DEC-10, 23/12/2026):** no Lucas, cor e figurino seguem as poses ilustradas de `assets/art/characters/lucas/`; as pranchetas continuam valendo para pose e movimento. | `I` | Aprovação visual lado a lado (`1280×720` e `1920×1080`) sem aspecto chapado/vetorial sintético. |
| **REQ-VIS-002** | **UI Escalável por 9-Slice (`NPatch`):** Painéis de pergaminho, placas de madeira, molduras com corda, barras de instrução, balões de fala e botões redimensionáveis **DEVEM** ser renderizados via `9-slice` (`NPatchInfo` com cantos preservados 1:1 e miolo esticado/repetido sem distorcer bordas ou chanfros). | `T`, `I` | Razão de aspecto dos 4 cantos mantida em `1,00 ± 0,01` em qualquer largura/altura válida do componente. |
| **REQ-VIS-003** | **Rigging 2D e Malhas Deformáveis Texturizadas:** Personagens animados (Lalá, Lucas, Bia, Tico, anfitriões e chefes) **DEVEM** ser compostos por peças PNG ilustradas independentes por articulação, vinculadas a esqueletos 2D (`IK 2-Bone`) e malhas triangulares UV deformáveis (*Linear Blend Skinning* + física secundária *XPBD* em topetes, lenços, orelhas/maria-chiquinhas e sanfona). | `T`, `D` | Zero rasgos/fendas nas juntas em toda a amplitude angular permitida; troca instantânea das 6 expressões faciais canônicas e visemas de boca/bico. |
| **REQ-VIS-004** | **Alpha Pré-Multiplicado e Sangria Voronoi:** Todos os Texture Atlases gerados **DEVEM** aplicar dilatação de cor de borda (*Voronoi color-bleed* `>= 4 px`) nos pixels transparentes e pipeline de *Premultiplied Alpha* para eliminar halos brancos ou pretos na filtragem bilinear e em rotações/deformações de malha. | `T`, `I` | Zero pixels de halo cinza/preto nas silhuetas inspecionadas com zoom de `400%` sobre fundos claros e escuros. |
| **REQ-VIS-005** | **Multi-Escala Nativa por Perfil de Hardware:** A pipeline de build **DEVE** gerar variantes de atlas em três escalas sincronizadas (`2.0×` para `MUITO ALTO`, `1.0×` para `MÉDIO`/`ALTO` e `0.5×` para `LOW`), preservando coordenadas lógicas em unidades virtuais `1280×720`. | `T` | Layout visual idêntico nos 4 perfis, variando apenas densidade de texels, compressão (`BC7` vs. `RGBA8`) e subdivisão de malha/partículas. |

---

## 4. Requisitos Funcionais da Biblioteca Sonora (ISO 29148)

| ID | Declaração Normativa do Requisito | Método | Critério Objetivo de Aceite |
| :--- | :--- | :---: | :--- |
| **REQ-AUD-001** | **Distinção Pedagógica Estrita Letra vs. Fonema:** O banco de áudio **DEVE** separar em IDs e pastas distintas o **nome da letra** (ex.: `VOX-LET-F` = *"éfe"*) e o **som do fonema isolado puro** (ex.: `VOX-FON-F` = `/f/` contínuo sem vogal de apoio), evitando erro indutor de dislexia na síntese fonêmica. | `I`, `T` | `26` nomes de letras e `31` fonemas puros do PT-BR auditados individualmente sem vogal intrusiva (*schwa*). |
| **REQ-AUD-002** | **Anti-Repetição de Feedback:** Toda categoria de retorno recorrente ao aluno (acerto imediato, acerto persistente, 1º erro gentil, 2º erro com dica, 3º erro modelado, pausa/hesitação, ativação de dica e vitória) **DEVE** possuir entre **3 e 5 variações gravadas** selecionadas por sorteio sem repetição consecutiva (*shuffle bag / non-repeating round-robin*). | `T` | Probabilidade `0%` de tocar exatamente o mesmo arquivo de feedback em duas tentativas consecutivas da mesma categoria. |
| **REQ-AUD-003** | **Sincronia de Lip-Sync Pré-Calculada:** Todo clipe de voz no `audio_manifest.json` **DEVE** conter um vetor compacto de amplitude normalizada amostrado a `60 Hz` (`lipSyncEnvelope60Hz`), alimentando a abertura do bico/boca e a troca de visemas dos personagens a custo `0%` de DSP em tempo real. | `T`, `D` | Correlação temporal `<= 16,7 ms` (1 quadro) entre o áudio ouvido e a abertura bucal do personagem. |
| **REQ-AUD-004** | **Política de Interrupção, Fila e Auto-Ducking:** O motor de áudio **DEVE** operar 3 barramentos independentes (`Voice`, `Sfx`, `Music`), aplicar atenuação suave (*auto-ducking* de `-9 dB` com ataque de `120 ms` e retorno de `350 ms`) na música durante qualquer fala ativa, e impedir sobreposição caótica de vozes em cliques rápidos (*debounce* `180 ms` + cancelamento com *fade-out* de `15 ms` da fala anterior). | `T`, `D` | Zero cliques audíveis (*pops*) no corte de fala e no máximo `1` voz principal reproduzida simultaneamente. |
| **REQ-AUD-005** | **Fallback Determinístico de Desenvolvimento:** Quando um `AudioClipId` válido no catálogo ainda não possuir arquivo físico gravado durante a produção incremental, o motor **NÃO DEVE** lançar exceção nem travar a cena; **DEVE** exibir a legenda correspondente pelo tempo estimado de leitura (`max(1,8s, caracteres / 14)`), animar o *lip-sync* sintético de envelope calmo e registrar `1` aviso estruturado no coletor de diagnóstico. | `T` | `100%` das cenas navegáveis com `0` arquivos presentes na pasta de áudio, sem crash e com relatório exato de pendências. |

---

## 5. Requisitos Não Funcionais — Modelo de Qualidade ISO/IEC 25010:2023

### 5.1 Eficiência de Desempenho (*Performance Efficiency*)
Hardware de referência obrigatório para homologação (**Baseline Escolar/Doméstico Modesto**):
- **CPU:** Dual-Core / Quad-Core x64 `>= 2,0 GHz` (ex.: Intel Core i3-8130U / Celeron N5100 / Ryzen 3 3200U).
- **RAM do Sistema:** `8 GB DDR4` compartilhada com o vídeo integrado (Windows 10/11 consumindo ~3,2 GB).
- **GPU:** Integrada compatível com OpenGL 3.3 (`Intel UHD Graphics 620`, `Intel Iris Xe` ou `AMD Radeon Vega 8`).

| ID | Subcaracterística ISO 25010 | Meta Quantitativa Estrita | Perfil Aplicável |
| :--- | :--- | :--- | :--- |
| **REQ-PERF-001** | Comportamento Temporal (*Frame Rate*) | **60 FPS constantes** (`Frame Time p95 <= 16,67 ms`, `p99 <= 18,5 ms`) | Todos (`LOW`, `MÉDIO`, `ALTO`, `MUITO ALTO`) |
| **REQ-PERF-002** | Comportamento Temporal (*CPU Render*) | Tempo de CPU de submissão gráfica + deformação de malhas `<= 2,5 ms/frame`; `<= 120 draw calls/frame` via batching por atlas | `LOW` e `MÉDIO` |
| **REQ-PERF-003** | Utilização de Recursos (*GC Zero-Alloc*) | **`0 Bytes` de alocação gerenciada na heap por quadro** no loop estável `Update` + `Draw` + `Audio.Update` | Todos os 4 perfis |
| **REQ-PERF-004** | Utilização de Recursos (*RAM Processo*) | Working Set RAM total do executável `<= 180 MB` (`LOW`), `<= 260 MB` (`MÉDIO` 8 GB), `<= 380 MB` (`ALTO`), `<= 640 MB` (`MUITO ALTO` com anel de preload) | Escalonado por perfil |
| **REQ-PERF-005** | Utilização de Recursos (*VRAM Texturas*) | VRAM ativa residente `<= 64 MB` (`LOW` `0.5×`), `<= 128 MB` (`MÉDIO` `1.0×`/BC7), `<= 256 MB` (`ALTO` `1.0×`), `<= 512 MB` (`MUITO ALTO` `2.0×`) | Escalonado por perfil |
| **REQ-PERF-006** | Comportamento Temporal (*Latência Áudio*) | Latência de disparo para fonemas isolados e cliques de UI `<= 10 ms`; streaming de música/frases sem bloqueio da *main thread* (`0 ms` I/O síncrono no frame loop) | Todos os 4 perfis |

### 5.2 Capacidade de Interação e Acessibilidade (*Interaction Capability & Accessibility — Dislexia*)
| ID | Requisito de Acessibilidade Cognitiva, Visual e Auditiva | Critério de Verificação |
| :--- | :--- | :--- |
| **REQ-ACC-001** | **Isolamento da Zona A de Leitura:** Toda superfície contendo letras, sílabas, palavras ou frases alvo de decodificação pela criança **DEVE** manter interior limpo em creme papel (`#FBF5E6`) com tipografia `Lexend` em tinta sépia escura (`#2B2B2B`, contraste `>= 12,4:1`, superando WCAG AAA `7:1`), **sem** bloom, **sem** partículas cruzando sobre as letras e **sem** tremor contínuo. | `T`, `I` |
| **REQ-ACC-002** | **Modo Conforto Visual:** Quando ativado, **DEVE** reduzir amplitude de balanço ambiental/vento a `<= 15%`, desativar partículas secundárias e manter transições calmas sem flashes luminosos (`0` variações bruscas `> 3 Hz`, conforme WCAG 2.3.1). | `T`, `D` |
| **REQ-ACC-003** | **Legendas Sincronizadas WCAG AAA:** Toda fala reproduzida pelo `ManifestAudioEngine` **DEVE** exibir simultaneamente sua transcrição fiel em pílula de alto contraste posicionada fora de áreas interativas e placas de leitura. | `T`, `I` |
| **REQ-ACC-004** | **Normalização Acústica Confortável:** Nenhum efeito sonoro de tentativa incorreta **DEVE** usar timbres punitivos/estridentes (buzzers, sirenes); todos os clipes **DEVEM** respeitar teto estrito de `-1,0 dBTP` (*True Peak*) e loudness integrado padronizado por barramento. | `A`, `I` |

### 5.3 Compatibilidade, Confiabilidade e Manutenibilidade (ISO 25010)
- **REQ-CMP-001 (Compatibilidade de GPU):** Todos os shaders GLSL **DEVEM** compilar estritamente em `#version 330` (OpenGL 3.3 Core) sem extensões proprietárias, possuindo *fallback* automático para *sprite* pré-assado no perfil `LOW`.
- **REQ-SEC-001 (Segurança e Confiabilidade de I/O):** Todo carregador de atlas, malha JSON e manifesto de áudio **DEVE** rejeitar *symlinks/reparse points* (`CWE-59`), *path traversal* (`..`, `CWE-22`), dimensões de imagem `> 4096×4096` ou pacotes acima do teto de memória (`CWE-400`), e operar com `0` blocos `unsafe` em C#.
- **REQ-MNT-001 (Modularidade Hot-Reload/Plug-and-Play):** Substituir ou adicionar uma gravação `.ogg`/`.wav` ou um sprite `.png` reempacotado **NÃO DEVE** exigir recompilação de `AlphaKids.Domain` ou `AlphaKids.Application`.

---

## 6. Matriz de Verificação Automatizada para o Gate de Transição

| Ferramenta / Validador | Escopo Auditado | Comando / Execução Previsto na Pipeline |
| :--- | :--- | :--- |
| `AlphaKids.AtlasPacker validate` | Integridade de PNG/BC7, UV bounds, `9-slice`, sangria Voronoi, teto VRAM por tier e SHA-256 | `dotnet run --project tools/AlphaKids.AtlasPacker -- validate` |
| `AudioManifestValidator` | Validação contra `audio_manifest.schema.json`, existência de arquivos, sample rate, canais, LUFS/dBTP e envelope `60 Hz` | `python tools/audio_pipeline/validate_audio_manifest.py` |
| `NoProceduralArtGuardTests` | Análise estática AST/regex proibindo primitivas geométricas de arte e referências a TTS legado nas cenas migradas | `dotnet test tests/AlphaKids.Game.Tests --filter Category=IsoAssetCompliance` |
| `PerfBudget8GbIgpuTests` | Medição de `0 B/frame` GC, orçamento VRAM `<= 128 MB` e tempo de deformação de malhas UV | `dotnet test tests/AlphaKids.Game.Tests --filter Category=Iso25010Perf` |
