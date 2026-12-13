# 01 — TERMO DE ABERTURA, GOVERNANÇA E ESCOPO DO PROJETO PRIORITÁRIO (ISO 21502)

- **Identificador do Documento:** `AK-ISO-21502-CHARTER-001`
- **Versão:** `1.0.0`
- **Data de Emissão:** `2026-12-13`
- **Status:** `APROVADO — BASELINE GATE 0 (2026-12-13)`
- **Normas de Referência:** `ABNT NBR ISO 21502:2020` (Gestão de Projetos), `ISO/IEC/IEEE 12207:2017` (Ciclo de Vida de Software)
- **Sistema Alvo:** *Alpha Kids — As Ilhas de Pindorama Sonora* (`Baseline Congelado: commit 5151442`)

---

## 1. Declaração Formal de Parada Controlada (*Feature Freeze*)

Por determinação executiva, **todo o desenvolvimento de novas telas, minijogos, mecânicas de plataforma e fases do planejamento anterior (`Bloco B: B.4..B.6`, `Bloco C` e `Bloco D` do `09_TGDD_MESTRE_REENGENHARIA_E_CASCATA.md`) entra imediatamente em estado formal de espera (`ON HOLD / PÓS-PRÉ-REQUISITO`)** a partir do commit `5151442` na branch `main`.

### 1.1 Justificativa Técnica da Intervenção
A auditoria visual das entregas até a Micro-Fase `B.3` comprovou que a estratégia herdada do `ADR-0003` (tentar desenhar cenários, molduras, ícones e personagens em tempo de execução por geometria primitiva em código C# — círculos, elipses, retângulos arredondados e curvas de Bézier chapadas) atingiu seu **teto estético estrutural**, produzindo um híbrido (*mash-up*) incompatível com a riqueza artística das 76 pranchas oficiais em `docs/toons/` e com a naturalidade fonoaudiológica exigida na alfabetização em Português Brasileiro.

Para atingir **100% de fidelidade visual às pranchetas** e **100% de qualidade sonora e didática**, institui-se à frente de todo o cronograma do jogo este **Projeto Prioritário (Fase 0 / Pré-Requisito Bloqueante)**:

> **PROJETO PRIORITÁRIO (FASE 0):** *Engenharia, Padronização e Construção das Bibliotecas Modulares de Ativos Visuais (Imagens 2D, Sprites, 9-Slice, Malhas Deformáveis/Rigs e Shaders) e Sonoros (Dublagem Pré-Gravada, Banco Fonético, SFX e Ambiências).*

---

## 2. Governança em 3 Macroetapas e Gates Bloqueantes (ISO 21502 §6–§7)

```mermaid
flowchart LR
    G0["GATE 0 (Agora)<br/>Aprovação do Pacote<br/>Documental ISO"] --> M1["MACROETAPA 1<br/>Projeto Prioritário:<br/>Pipeline + Bibliotecas<br/>Visuais 2D e Áudio"]
    M1 --> G1["GATE DE TRANSIÇÃO<br/>Baseline 1.0 de Ativos<br/>+ PoC Lote 1 Validada<br/>(60 FPS / 8 GB RAM)"]
    G1 --> M2["MACROETAPA 2<br/>Reconciliação Documental<br/>Obrigatória (ISO 12207)<br/>47+ Docs do Jogo"]
    M2 --> G2["GATE DE RETOMADA<br/>Descongelamento Formal<br/>do Código de Gameplay"]
```

### 2.1 Macroetapa 1 — Execução do Projeto Prioritário (Fase 0)
1. **Congelamento estrito de gameplay:** Zero criação de novas fases, cenas ou regras pedagógicas.
2. **Descomissionamento de arte procedural e TTS sintetizado:** Isolamento e substituição definitiva de primitivas geométricas de cenário/personagem/UI e de sintetizadores de voz (`SAPI5`, `WinRT OneCore`, `Piper ONNX`, `ProceduralAudio`).
3. **Construção da Pipeline e das Bibliotecas Modulares:**
   - **Lote 1 (Prova de Conceito Visual e Sonora Bloqueante):** Reconstrução completa de **1 tela de referência** (*Tela de Mapa das Ilhas / Mundos*) utilizando exclusivamente PNGs recortados de alta definição, Texture Atlases multi-escala, molduras em `9-slice`, malhas 2D deformáveis texturizadas, shaders leves e áudio pré-gravado via `audio_manifest.json`, comprovando fidelidade 1:1 à prancha `NOVO MODELO REPAGINADO - TELA DE MAPA DAS ILHAS (MUNDOS).jpeg` a 60 FPS em hardware de 8 GB RAM / iGPU.
   - **Lotes 2 a 6 (Escalonamento Modular):** Produção sistemática dos pacotes visuais e sonoros de UI Universal, Protagonistas/Anfitriões/Chefes, 6 Wallpapers Parallax + Mapas Internos, 52 Cartas do Léxico + 24 Figurinhas + 15 Minijogos, e Kits Modulares 32×32 das Fases de Plataforma.

### 2.2 Gate de Transição — Baseline 1.0 de Ativos (Critérios de Saída Bloqueantes)
O desenvolvimento do jogo **SÓ poderá avançar para a Macroetapa 2** quando todos os 7 critérios objetivos abaixo forem assinados pelo Patrocinador:
- **GT-01 (Pacote ISO Aprovado):** Os 6 documentos normativos + `audio_manifest.schema.json` em `/docs/00_projeto_ativos_iso/` revisados e aprovados formalmente.
- **GT-02 (Zero Geometria Primitiva de Arte):** Validador estático confirmando ausência de chamadas de desenho geométrico procedural para cenários, ilhas, personagens, botões ou molduras nos módulos homologados pela nova biblioteca.
- **GT-03 (Zero TTS Sintetizado):** Subsistema de voz operando 100% sobre arquivos de áudio pré-gravados indexados por `audio_manifest.json`, com envelope pré-calculado de *lip-sync* a `60 Hz`, normalização EBU R128 e *fallback* seguro de desenvolvimento.
- **GT-04 (PoC Lote 1 Homologada Visualmente):** *Tela de Mapa das Ilhas* aprovada em inspeção visual lado a lado contra a prancha oficial sem artefatos de recorte, halo escuro, serrilhado ou distorção de `9-slice`.
- **GT-05 (Conformidade de Desempenho ISO 25010):** `60 FPS` estáveis (`p95 <= 16,67 ms`, `0 B/frame` de alocação gerenciada em regime estável, VRAM ativa `<= 128 MB` no perfil MÉDIO 8 GB RAM / iGPU).
- **GT-06 (Integridade de Manifesto e Licenciamento):** `100%` dos ativos empacotados validados via `AlphaKids.AtlasPacker validate` e `AudioManifestValidator` com hashes SHA-256 determinísticos.
- **GT-07 (Inviolabilidade do Núcleo Pedagógico):** `AlphaKids.Domain` (BKT, ZPD, Leitner, análise de dislexia e contratos de `Exercise`) 100% íntegro e com suíte de testes verde.

### 2.3 Macroetapa 2 — Retomada e Reconciliação Documental Obrigatória (ISO 12207)
Aprovado o Gate de Transição, **antes de codificar qualquer tela restante ou mecânica de gameplay**, executa-se obrigatoriamente o protocolo definido em `06_PLANO_RECONCILIACAO_DOCUMENTAL_ISO12207.md`:
- Revisão, versionamento e reconciliação de todos os documentos arquiteturais, ADRs, GDD, T-GDD, guias de UX/UI, matriz de tiers e checklists de QA para refletir a nova pipeline de ativos ilustrados, malhas 2D texturizadas e áudio pré-gravado.

---

## 3. Objetivos Mensuráveis do Projeto Prioritário (SMART)

| ID | Objetivo | Métrica de Sucesso |
| :--- | :--- | :--- |
| **OBJ-01** | Eliminar o *mash-up* entre gráficos procedurais e direção de arte Toon 2D | `0` cenas homologadas desenhando cenários/personagens/UI com primitivas geométricas |
| **OBJ-02** | Padronizar biblioteca modular reutilizável a partir das 76 pranchetas | `100%` dos ativos catalogados com taxonomia, pivô, sangria, `9-slice` e orçamento VRAM |
| **OBJ-03** | Substituir TTS robótico/sintetizado por áudio pré-gravado fonoaudiologicamente correto | `100%` das categorias A, B, C e D mapeadas em `05_ROTEIRO_PRODUCAO_AUDIO.md` e validadas por JSON Schema |
| **OBJ-04** | Garantir fluidez em PCs escolares e domésticos modestos (8 GB RAM / iGPU) | `60 FPS` sustentados, `< 220 MB` Working Set RAM do processo, `< 128 MB` VRAM no perfil MÉDIO |
| **OBJ-05** | Preservar 100% da eficácia pedagógica e acessibilidade para dislexia | `0` regressões nos motores BKT/ZPD/Leitner e proteção absoluta da Zona A de leitura |

---

## 4. Limites de Escopo (Dentro vs. Fora de Escopo na Fase 0)

### 4.1 Dentro do Escopo (Autorizado na Fase 0)
- Documentação normativa ISO (`ISO 21502`, `29148`, `25010`, `42010`, `12207`).
- Especificação, extração, recorte, tratamento de transparência/sangria e empacotamento de PNGs/WebP/BC7 em Texture Atlases.
- Especificação e construção de malhas 2D deformáveis texturizadas (*UV meshes*), esqueletos 2D/IK e metadados de `9-slice`.
- Produção, masterização EBU R128, geração de envelopes de *lip-sync* e catalogação de vozes, fonemas, sílabas, palavras, frases, feedbacks, SFX e trilhas em `audio_manifest.json`.
- Ferramental CLI de automação de ativos (`tools/`) e infraestrutura limpa de carregamento/renderização de sprites, `9-slice`, malhas UV e reprodução de áudio por manifesto (após aprovação do Gate 0).
- Reconstrução do **Lote 1 (PoC Visual e Sonora)** para homologação de padrão industrial.

### 4.2 Fora do Escopo / Estritamente Proibido Durante o Freeze
- Implementar o minigame de plataforma 32×32 (`Blocos C e D`).
- Avançar telas novas do roadmap congelado (`B.4..B.6`) antes da aprovação do Gate 0 e do Lote 1.
- Alterar algoritmos pedagógicos (`Bayesian Knowledge Tracing`, `Leitner`, `ZPD`, `ErrorPatternAnalyzer`).
- Introduzir dependências pesadas incompatíveis com PCs de 8 GB RAM / GPU integrada.
- Rastrear a pasta bruta de referência `docs/toons/` no repositório Git remoto (permanece estritamente local-only conforme `.gitignore` e `DEC-07`).

---

## 5. Estrutura Analítica do Projeto — EAP / WBS (ISO 21502 §7.3)

- **WBS 0.1 — Governança e Engenharia de Requisitos ISO (Entrega Atual — Gate 0)**
  - `0.1.1` Termo de Abertura e Congelamento Formal (`01_TERMO_DE_ABERTURA_E_ESCOPO_ISO21502.md`)
  - `0.1.2` Especificação de Requisitos e Modelo de Qualidade (`02_REQUISITOS_ATIVOS_E_QUALIDADE_ISO29148_25010.md`)
  - `0.1.3` Descrição Arquitetural de Pipeline Gráfica e Sonora (`03_ARQUITETURA_PIPELINE_GRAFICA_E_AUDIO_ISO42010.md`)
  - `0.1.4` Inventário Modular de Arte, 9-Slice e Malhas 2D (`04_INVENTARIO_ASSETS_VISUAIS_E_MESHES.md`)
  - `0.1.5` Roteiro Mestre de Produção de Áudio + Schema (`05_ROTEIRO_PRODUCAO_AUDIO.md` + `audio_manifest.schema.json`)
  - `0.1.6` Plano de Reconciliação Documental Pós-Ativos (`06_PLANO_RECONCILIACAO_DOCUMENTAL_ISO12207.md`)
- **WBS 0.2 — Preparação de Ferramental e Pipeline Automatizada**
  - `0.2.1` Homologação da estação local (FFmpeg, pacotes Python de imagem/recorte, Krita, editor 2D Mesh/Rig)
  - `0.2.2` Scripts automatizados de recorte, limpeza de alpha, sangria de juntas, geração de malhas UV e `AlphaKids.AtlasPacker`
  - `0.2.3` Pipeline CLI de áudio: normalização LUFS, trim de silêncio, extração de envelope RMS `60 Hz` e validador de manifesto
- **WBS 0.3 — Descomissionamento de TTS e Motor de Áudio por Manifesto**
  - `0.3.1` Remoção/isolamento definitivo dos backends TTS sintetizados e áudio procedural
  - `0.3.2` Implementação do `ManifestAudioEngine` (3 barramentos, ducking, anti-spam, lip-sync envelope, fallback dev)
- **WBS 0.4 — Lote 1: Prova de Conceito Visual e Sonora (Tela de Mapa das Ilhas)**
  - `0.4.1` Extração/ilustração dos ~38 ativos reais do Mapa das Ilhas (oceano, 5 ilhas, veleiro, placas 9-slice, HUD, rig da Lalá texturizado)
  - `0.4.2` Gravação/masterização das falas e SFX do Lote 1
  - `0.4.3` Montagem 100% data-driven da tela PoC + auditoria visual 1:1 e benchmark 60 FPS
- **WBS 0.5 — Construção Completa das Bibliotecas Modulares (Lotes 2 a 6)**
  - `0.5.1` Lote 2: Kit Universal de UI 9-Slice, Retratos, Ícones, Baú e Painéis do Educador/Configurações
  - `0.5.2` Lote 3: Rigs e Malhas 2D Completas do Elenco (Lalá, Lucas, Bia, Tico, 5 Anfitriões, 6 Chefes, 5 Sub-chefes)
  - `0.5.3` Lote 4: 6 Wallpapers Parallax de 4 Camadas + 6 Mapas Internos das Ilhas
  - `0.5.4` Lote 5: 52 Cartas Ilustradas do Léxico + 24 Figurinhas + Kits Cênicos dos 15 Minijogos + Banco Fonético/Léxico Completo de Áudio
  - `0.5.5` Lote 6: Kits Modulares 32×32 das 6 Ilhas (Terrenos, Props, Checkpoints, Coletáveis, VFX) para Plataforma
- **WBS 0.6 — Gate de Transição (Baseline 1.0) e Reconciliação Documental (Macroetapa 2)**
  - `0.6.1` Auditoria de encerramento da Fase 0 e assinatura do Baseline 1.0 de Ativos
  - `0.6.2` Atualização controlada dos 47+ documentos do jogo antes do descongelamento de gameplay

---

## 6. Papéis, Responsabilidades e Matriz RACI

| Atividade | Usuário (Patrocinador & Diretor Criativo/Produtor de Mídia) | Agente IA (Diretor Técnico & Engenheiro de Pipeline/Tools) |
| :--- | :---: | :---: |
| Aprovação de Gates (Gate 0, Lote 1, Baseline 1.0) | **A / R** | C |
| Separação criativa / retoque manual de camadas em Krita/PSD e Rigging visual | **R** | C (gera recortes base por script + guias de corte) |
| Gravação/geração externa de vozes humanas/IA PT-BR, fonemas puros e curadoria de SFX | **R** | C (entrega roteiro fechado, IDs, IPA e parâmetros) |
| Automação de recorte, Voronoi bleed, AtlasPacker, BC7, 9-slice JSON e malhas Delaunay | I | **R / A** |
| Masterização em lote (FFmpeg LUFS, trim, OGG/WAV, envelope lip-sync, validação Schema) | I | **R / A** |
| Arquitetura limpa do motor 2D texturizado, remoção de TTS e garantia de 60 FPS | C | **R / A** |

*(Legenda: **R** = Responsável pela execução, **A** = Aprovador final, **C** = Consultado, **I** = Informado)*

---

## 7. Gestão de Riscos e Controle de Mudanças (ISO 21502 §7.8 / §7.10)

| ID | Risco Identificado | Impacto | Mitigação Obrigatória |
| :--- | :--- | :---: | :--- |
| **RSK-01** | Extração direta de pranchetas JPEG achatadas deixar "buracos" atrás de elementos móveis (ex.: ilha sobre oceano, personagem sobre placa) | Alto | Uso combinado de recorte assistido + *inpainting* manual no Krita nas camadas de fundo (`L1..L3`) antes do empacotamento, validado no Lote 1. |
| **RSK-02** | IA de voz pronunciar fonemas isolados com vogal intrusiva (ex.: `"fê"` em vez de `/f/`) prejudicando crianças com dislexia | Crítico | Regra bloqueante em `05_ROTEIRO_PRODUCAO_AUDIO.md`: os 31 fonemas isolados devem ser gravados por voz humana limpa no Audacity/Reaper seguindo tabela IPA. |
| **RSK-03** | Estouro de VRAM em GPUs integradas de 8 GB compartilhados ao carregar texturas 2D grandes | Alto | Empacotamento obrigatório em 3 escalas (`0.5×`, `1.0×`, `2.0×`) + compressão `BC7` + residência única por bioma (`<= 128 MB` VRAM no perfil MÉDIO). |
| **RSK-04** | Halos escuros ou costuras visíveis nas juntas rotacionadas de personagens 2D | Médio | Alpha pré-multiplicado + dilatação de cor Voronoi de `4 px` no `AlphaKids.AtlasPacker` + sangria semicircular de `12–24 px` em toda articulação. |

### 7.1 Protocolo de Controle de Mudanças
Nenhuma alteração nos contratos de `02_REQUISITOS_ATIVOS_E_QUALIDADE_ISO29148_25010.md`, na taxonomia de pastas de `04_INVENTARIO_ASSETS_VISUAIS_E_MESHES.md` ou no schema `audio_manifest.schema.json` poderá ocorrer de forma ad-hoc em código: toda mudança exige incremento de versão semântica (`MAJOR.MINOR.PATCH`) no respectivo documento ISO e aprovação explícita do Patrocinador.
