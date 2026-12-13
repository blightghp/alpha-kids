# art/ — Produção de arte do Programa Toon 2D

Esta pasta concentra a produção de arte da repaginação Toon 2D. Regras completas em
[`docs/toon2d/06_PIPELINE_DE_ASSETS.md`](../docs/toon2d/06_PIPELINE_DE_ASSETS.md) e
[`docs/toon2d/01_BIBLIA_DE_ARTE_TOON2D.md`](../docs/toon2d/01_BIBLIA_DE_ARTE_TOON2D.md).

## Estrutura

| Caminho | Conteúdo | Versionado? |
|---------|----------|-------------|
| `manifest/toon_assets.json` | **Fonte de verdade** da produção: todo asset, sua prancha, estado, desenhos, cadência, variantes, sockets e pacote | Sim |
| `jobs/<contexto>.job.json` | **Job de empacotamento**: desenhos, pivôs, sockets e clipes de um contexto (mesmo schema do `.atlas.json`, sem variantes nem rects) | Sim |
| `masters/` | Arquivos-fonte abertos em 3× (ADR-0029 / DEC-07 **Aceito** — Opção B) | Não — repositório de arte separado com Git LFS |
| `export/<escala>/` | PNGs exportados em 1×, 1,5×, 2× e 3× (`<id>@<escala>x.png`) | Não — gerado |
| `atlas/` | Pasta de trabalho do empacotador | Não — gerado |
| `src/AlphaKids.Game/Assets/Toon/atlas/` | Atlas de runtime (`<contexto>@<escala>x_<n>.png` + `<contexto>.atlas.json`) | Sim — o build e o CI não precisam de masters |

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

## Empacotar um atlas

```powershell
# Atlas de exemplo (moeda-estrela + brilho): bake em CPU, empacotamento e validação profunda
./scripts/build-toon-lab-atlas.ps1

# Só empacotar/validar um contexto qualquer
dotnet run --project tools/AlphaKids.AtlasPacker -c Release -- pack --job art/jobs/<contexto>.job.json --exports art/export --out src/AlphaKids.Game/Assets/Toon/atlas
dotnet run --project tools/AlphaKids.AtlasPacker -c Release -- validate --atlas src/AlphaKids.Game/Assets/Toon/atlas/<contexto>.atlas.json --deep
```

`tools/AlphaKids.ArtBake` gera arte procedural de amostra (`spin`: giro de uma malha do `.akpak`; `glint`: brilho). Cada
asset é gravado em `art/export/<escala>x/<id>@<escala>x.png` e mesclado, por ID, no job. O resultado é determinístico:
rodar de novo produz os mesmos bytes. Veja a aba **4. Atlas** do laboratório (`--scene toon_lab_atlas`).

> A arte de exemplo parte só da malha `plat_moeda_estrela` (Kenney, MIT, atribuída em `THIRD_PARTY_ASSETS.md`) e de
> desenho procedural; ela **não substitui** `prop_collectibles` nem `vfx_sparkle` do manifesto (TA-08).