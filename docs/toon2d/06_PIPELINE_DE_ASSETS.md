# 06 — Pipeline de Assets Toon 2D

> **Dono:** Artista Técnico(a) · **ADR:** [0025](../adr/0025-board-registry-and-asset-manifest.md)
> · **Código:** `ToonBoardRegistry`, `ToonImageSignature`, `ToonAssetManifest`, `ToonAssetManifestValidator`
> · **Manifesto:** [`art/manifest/toon_assets.json`](../../art/manifest/toon_assets.json)

## 1. Fluxo de produção

```mermaid
flowchart LR
    P[Prancha PR-…] --> R[Rascunho]
    R --> L[Arte-final de linha]
    L --> C[Cor e luz]
    C --> A[Animação / desenhos]
    A --> E[Exportação 1× 1,5× 2× 3×]
    E --> M[Manifesto atualizado]
    M --> T[Atlas]
    T --> V[Revisão DA lado a lado]
    V -->|aprovado| F[final]
    V -->|ajustes| L
```

Estados no manifesto: `planned` → `placeholder` → `in_progress` → `review` → `final` (ver [§8](#8-estados-e-revisão)).

## 2. Higiene das pranchas

O `ToonBoardRegistry` registra as 76 pranchas canônicas de `docs/toons/` (mantidas localmente via `.gitignore`, fora do repositório remoto/CI) com o **formato real** detectado pelos
primeiros bytes do arquivo (`ToonImageSignature`), além da conferência da extensão (`IsMislabeled`). Um teste de repositório
(`Repository_BoardRegistryMatchesFilesOnDiskAndTheirRealFormats`) garante, sempre que `docs/toons/` está presente localmente, que:

* todo arquivo em `docs/toons/` está registrado (com normalização Unicode NFC do nome);
* todo registro existe no disco;
* o formato real do arquivo bate com o registrado.

**Higiene concluída (TA-00 / DEC-02):** todas as antigas pranchas WebP salvas com extensão `.jpg`/`.jpeg` foram
substituídas por pranchas JPEG reais de alta resolução (`2720×1530` / `2752×1536`), corrigindo também a rotulagem da
Ilha 1 na `Prancha C1` e adicionando `PR-PAISAGEM-1…6`, `PR-C6-INIMIGOS`, `PR-UI-CONFIG`, `PR-UI-MAPA-ILHAS`,
`PR-UI-ILHA-1…6`, `PR-UI-PREMIO-BAU`, `PR-UI-EDUCADOR-RESUMO`, `PR-UI-EDUCADOR-IA` e os esquemas `PR-F6A`/`PR-F6B` (DEC-05).
O teste `Boards_IdsAndFileNamesAreUnique` exige `IsMislabeled == false` para **todas** as pranchas.

Novas pranchas só entram no repositório já registradas (mesmo PR) e sem divergir entre extensão e conteúdo real.

## 3. Nomenclatura e IDs

* IDs em **snake_case ASCII** (`^[a-z0-9]+(_[a-z0-9]+)*$`), únicos no manifesto.
* **Prefixo obrigatório por tipo:**

  | Tipo (`kind`) | Prefixo | Exemplo |
  |---------------|---------|---------|
  | `character` | `chr_` | `chr_lala_idle`, `chr_bia_mouths` |
  | `prop` | `prop_` | `prop_collectibles`, `prop_train_engine` |
  | `ui` | `ui_` | `ui_btn_round_green`, `ui_speech_balloon` |
  | `vfx` | `vfx_` | `vfx_burst_star` |
  | `backdrop` | `bg_` | `bg_ilha3_parallax` |
  | `tileset` | `tile_` | `tile_ilha1` |

* Personagens: `chr_<chave do elenco>_<ação>` — a chave é a de `ToonCastCatalog` (`lala`, `caju_sapo`, …).
* Sockets em snake_case começando por letra: `mouth`, `hand_r`, `wing_l`, `hat`, `glasses`, `scarf`.
* Arquivos exportados: `<id>@<escala>x.png` (ex.: `chr_lala_idle@1.5x.png`).

## 4. Masters e variantes de escala

* **Master** em 3× da tela virtual 720p (uma arte de tela cheia tem 3840 × 2160; um personagem de 1,5 bloco tem
  144 px de altura em 3×).
* Linha desenhada no master com a espessura de [01 §2](01_BIBLIA_DE_ARTE_TOON2D.md#2-linha-e-forma) × 3.
* **Variantes exportadas:** 1×, 1,5×, 2× e 3× (`ToonRenderProfiles.AtlasScales`). A 1× é obrigatória para
  qualquer asset; `final` exige as quatro.
* Redução com filtro de boa qualidade e **alfa pré-multiplicado** (só durante o reamostragem: as páginas do atlas
  guardam alfa direto, com *bleed* — [ADR-0028](../adr/0028-toon-atlas-regions-flipbook-sampling-and-sockets.md));
  revisar a legibilidade do contorno em 1×.
* Camadas de parallax são exportadas também na versão "fundida" para os tiers com menos camadas
  ([01 §7](01_BIBLIA_DE_ARTE_TOON2D.md#7-cenários-e-parallax)).

## 5. Manifesto (schema v1)

Arquivo JSON em snake_case, comentários e vírgulas finais tolerados na leitura.

| Campo | Tipo | Obrigatório | Regra |
|-------|------|-------------|-------|
| `schema_version` | inteiro | sim | `1` |
| `assets[].id` | texto | sim | Padrão e prefixo de [§3](#3-nomenclatura-e-ids); único |
| `assets[].kind` | enum | sim | `character`, `prop`, `ui`, `vfx`, `backdrop`, `tileset` |
| `assets[].board_ref` | texto | sim | ID registrado em `ToonBoardRegistry` |
| `assets[].status` | enum | não (padrão `planned`) | `planned`, `placeholder`, `in_progress`, `review`, `final` |
| `assets[].frames` | inteiro | não (padrão 1) | ≥ 1 |
| `assets[].fps` | inteiro | não (padrão 0) | Estático: 0. Flipbook: 6, 8, 12 ou 24. Conjunto indexado: 0 |
| `assets[].variants` | lista | não (padrão `[1]`) | Contém 1; só 1, 1,5, 2, 3; sem repetição; `final` exige as quatro |
| `assets[].sockets` | lista | não | snake_case, sem repetição |
| `assets[].work_package` | texto | não | `TA-nn` ou `TB-nn` |
| `assets[].notes` | texto | não | Livre |

```json
{
  "schema_version": 1,
  "assets": [
    { "id": "chr_lala_idle", "kind": "character", "board_ref": "PR-RIG-LALA", "status": "planned",
      "frames": 8, "fps": 12, "variants": [1, 1.5, 2, 3], "sockets": ["mouth", "wing_r", "wing_l"],
      "work_package": "TA-13" }
  ]
}
```

**Validação:** `ToonAssetManifestValidator.Validate` devolve a lista de violações; o teste
`Repository_ArtManifestIsValid` exige lista vazia e pelo menos um asset `chr_<chave>_…` para cada protagonista.

```powershell
dotnet test tests/AlphaKids.Domain.Tests --filter "FullyQualifiedName~StageTA01"
```

O manifesto inicial tem **79 assets** planejados (elenco, kit de UI, VFX, coletáveis, parallax e tilesets das seis
ilhas), cada um ligado a uma prancha e a um pacote.

## 6. Atlas e orçamento de textura

* Atlas por contexto: `global_ui`, `cast`, `ilhaN`, `lesson_<minijogo>` ([02 §7](02_ARQUITETURA_TOON2D.md#7-assets-memória-e-carregamento)).
* Páginas de até 4096 × 4096; margem de 2 px × escala e extrusão de 1 px nas bordas de cada região.
* Um arquivo de regiões por atlas (posição, tamanho, pivô, sockets por desenho) gerado pelo empacotador (TA-02).
* A soma dos atlas carregados respeita o orçamento do tier (96 / 192 / 384 / 768 MB).

## 7. Animação: flipbooks, conjuntos indexados e sockets

* Personagens autorados **"em dois"** (12 desenhos/s); efeitos a 12 ou 24/s; 6 e 8/s para ciclos lentos (respiração,
  bandeiras).
* **Conjunto indexado** (`fps = 0`, `frames > 1`): expressões, visemas e ícones, escolhidos por estado.
* **Sockets** são marcados em cada desenho (posição e rotação) e exportados junto das regiões do atlas.
* Pivô de personagem na base, entre os pés — achatar/esticar e sombra partem dele.
* Ações que precisem de 24/s em T2+ recebem os intervalos extras como **desenhos opcionais**; sem eles, o runtime
  usa 12/s.

## 8. Estados e revisão

| Estado | Significado | Quem muda |
|--------|-------------|-----------|
| `planned` | Previsto, sem arte | PO/AT |
| `placeholder` | Desenhado pelo kit procedural ou rascunho funcional | AT |
| `in_progress` | Em produção | IL/AN |
| `review` | Exportado, aguardando a DA | IL/AN |
| `final` | Aprovado pela DA, quatro variantes exportadas | DA |

**Checklist de revisão (DA):** silhueta; proporção em blocos; paleta (ΔE ≤ 3); espessura do traço em 1×; timing
conforme o guia de animação; sockets nos lugares; legibilidade em 1×; originalidade (nada copiado de obras
existentes).

## 9. Ferramentas e versionamento

* Qualquer editor raster com camadas e linha do tempo serve, desde que exporte PNG com alfa e as marcações de
  socket; o formato de troca é **PNG + JSON**.
* Masters ficam fora do build. A decisão **DEC-07** foi **Aceita** no
  [ADR-0029](../adr/0029-art-masters-storage-dec-07.md) (Opção B): repositório de arte separado com Git LFS. Este
  repositório guarda o manifesto, os **jobs** de empacotamento (`art/jobs/`), as ferramentas e os **atlas de runtime**
  já empacotados (`src/AlphaKids.Game/Assets/Toon/atlas/`), de modo que build e CI nunca precisam de LFS nem dos masters.
* Exportações (`art/export/`) e pastas de trabalho do empacotador (`art/atlas/`) são **artefatos gerados** e ficam fora
  do Git: o empacotador os recria a partir dos masters, do job e do manifesto.

## 10. Licenças e autoria

* Toda arte é original da equipe ou de terceiros com licença compatível, registrada em
  [`THIRD_PARTY_ASSETS.md`](../../THIRD_PARTY_ASSETS.md).
* O campo `notes` registra autoria quando o asset vier de fora.
* Nada de personagens, cenários, trilhas ou marcas de obras existentes — nem como placeholder.
