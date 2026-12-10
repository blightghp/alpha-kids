# art/ — Produção de arte do Programa Toon 2D

Esta pasta concentra a produção de arte da repaginação Toon 2D. Regras completas em
[`docs/toon2d/06_PIPELINE_DE_ASSETS.md`](../docs/toon2d/06_PIPELINE_DE_ASSETS.md) e
[`docs/toon2d/01_BIBLIA_DE_ARTE_TOON2D.md`](../docs/toon2d/01_BIBLIA_DE_ARTE_TOON2D.md).

## Estrutura

| Caminho | Conteúdo | Versionado? |
|---------|----------|-------------|
| `manifest/toon_assets.json` | **Fonte de verdade** da produção: todo asset, sua prancha, estado, desenhos, cadência, variantes, sockets e pacote | Sim |
| `masters/` | Arquivos-fonte em 3× (a criar na TA-02) | Conforme DEC-07 (Git LFS ou repositório de arte) |
| `export/<escala>/` | PNGs exportados em 1×, 1,5×, 2× e 3× (`<id>@<escala>x.png`) | Não — gerado |
| `atlas/` | Atlas empacotados e arquivos de regiões | Não — gerado |

## Como adicionar um asset

1. Confirme que a prancha de origem está registrada em `ToonBoardRegistry` (IDs `PR-…`).
2. Acrescente a entrada no manifesto com `id` (prefixo por tipo: `chr_`, `prop_`, `ui_`, `vfx_`, `bg_`, `tile_`),
   `kind`, `board_ref`, `status`, `frames`, `fps`, `variants`, `sockets` e `work_package`.
3. Valide:

   ```powershell
   dotnet test tests/AlphaKids.Domain.Tests -c Release --filter "FullyQualifiedName~StageTA01"
   ```

4. Ao entregar a arte, avance o `status` (`planned` → `placeholder` → `in_progress` → `review` → `final`);
   `final` só com aprovação da Direção de Arte e as quatro variantes exportadas.

## Estado atual

79 assets planejados: 4 protagonistas (idle, expressões, bocas, celebrar, caminhar, pular; voo da Lalá),
5 anfitriões, 12 vilões (vinhetas), 12 componentes de UI (provisórios procedurais em `ToonUiKit`), 5 efeitos,
coletáveis, checkpoint, blocos universais e, para cada uma das seis ilhas, parallax e tileset.
