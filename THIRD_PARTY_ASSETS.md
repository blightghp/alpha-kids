# Third-Party Assets & Legal Attribution Ledger (`THIRD_PARTY_ASSETS.md`)

> **Politica Zero-Risco de Propriedade Intelectual (ADR-0012):** Somente ativos de fontes oficiais sob licenca **CC0 1.0 Universal (Dominio Publico)** ou **MIT / SIL OFL 1.1** ingressam no Alpha Kids. Todos os arquivos de entrada sao verificados por hash SHA-256 e condicionados pelo pipeline offline `tools/asset-pipeline/condition_meshes.py`.

## 1. Tipografia (Fontes Embutidas)

| Pacote | Autor / Origem | Licenca | Arquivo de Licenca |
|---|---|---|---|
| **Lexend** (Regular, SemiBold) | Thomas Jockin / Google Fonts | SIL Open Font License 1.1 | `src/AlphaKids.Game/Assets/Fonts/OFL.txt` |
| **Fredoka** (SemiBold, Bold) | Milena Brandao / Google Fonts | SIL Open Font License 1.1 | `src/AlphaKids.Game/Assets/Fonts/Fredoka-OFL.txt` |

## 2. Pacote Condicionado de Meshes 3D (`pindorama_meshes.akpak`)

- **Arquivo gerado:** `src/AlphaKids.Game/Assets/Packs/pindorama_meshes.akpak`
- **SHA-256 do .akpak:** `e91814014a184e30b36a3bbeaf2da7481953d57281726f4c684ec3cece4770e7`
- **Tamanho comprimido / descomprimido:** 300.9 KB / 612.1 KB (16 ativos, 4 LODs QEM cada)

| ID no Alpha Kids | Pacote Oficial | Autor | Licenca | Origem | LOD0 -> LOD2 (Med) -> LOD3 (Low) | SHA-256 Fonte |
|---|---|---|---|---|---|---|
| `praia_farol_torre` | KayKit Medieval Hexagon Pack 1.0 | Kay Lousberg | **CC0-1.0** | https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0 | 2138t -> 1018t -> 633t | `9275233fb07f3906...` |
| `praia_barraquinha` | KayKit Medieval Hexagon Pack 1.0 | Kay Lousberg | **CC0-1.0** | https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0 | 3125t -> 1510t -> 934t | `d58ea12f4f1bdd05...` |
| `praia_ponte` | KayKit Medieval Hexagon Pack 1.0 | Kay Lousberg | **CC0-1.0** | https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0 | 604t -> 286t -> 179t | `7f3a7e8b3e72a66d...` |
| `praia_rocha_a` | KayKit Medieval Hexagon Pack 1.0 | Kay Lousberg | **CC0-1.0** | https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0 | 18t -> 18t -> 18t | `ddf307987fb18aa8...` |
| `praia_rocha_b` | KayKit Medieval Hexagon Pack 1.0 | Kay Lousberg | **CC0-1.0** | https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0 | 26t -> 26t -> 26t | `2014965b7131e6f9...` |
| `tropical_arvore` | KayKit Medieval Hexagon Pack 1.0 | Kay Lousberg | **CC0-1.0** | https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0 | 50t -> 36t -> 36t | `ac913af6eaed6f15...` |
| `floresta_vitoria_regia` | KayKit Medieval Hexagon Pack 1.0 | Kay Lousberg | **CC0-1.0** | https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0 | 68t -> 66t -> 66t | `037a145b2e75f8dc...` |
| `arraial_casinha` | KayKit Medieval Hexagon Pack 1.0 | Kay Lousberg | **CC0-1.0** | https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0 | 1011t -> 495t -> 278t | `da777a7f28a34491...` |
| `folclore_moinho` | KayKit Medieval Hexagon Pack 1.0 | Kay Lousberg | **CC0-1.0** | https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0 | 1921t -> 903t -> 571t | `281a21d9965f3c09...` |
| `mundo_nuvem` | KayKit Medieval Hexagon Pack 1.0 | Kay Lousberg | **CC0-1.0** | https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0 | 672t -> 326t -> 258t | `de414aab3585db0e...` |
| `plat_bloco_base` | Kenney Starter Kit 3D Platformer | Kenney | **MIT** | https://github.com/KenneyNL/Starter-Kit-3D-Platformer | 143t -> 69t -> 34t | `78c5ed4da30c5a97...` |
| `plat_bloco_largo` | Kenney Starter Kit 3D Platformer | Kenney | **MIT** | https://github.com/KenneyNL/Starter-Kit-3D-Platformer | 253t -> 119t -> 78t | `d01f4eae24c895df...` |
| `plat_ilha_redonda` | Kenney Starter Kit 3D Platformer | Kenney | **MIT** | https://github.com/KenneyNL/Starter-Kit-3D-Platformer | 124t -> 77t -> 77t | `73c2b66eca6a36df...` |
| `plat_bandeira` | Kenney Starter Kit 3D Platformer | Kenney | **MIT** | https://github.com/KenneyNL/Starter-Kit-3D-Platformer | 132t -> 74t -> 74t | `0ba84ff43f0fea0a...` |
| `plat_grama` | Kenney Starter Kit 3D Platformer | Kenney | **MIT** | https://github.com/KenneyNL/Starter-Kit-3D-Platformer | 72t -> 64t -> 64t | `acb29df8a75b08e9...` |
| `plat_moeda_estrela` | Kenney Starter Kit 3D Platformer | Kenney | **MIT** | https://github.com/KenneyNL/Starter-Kit-3D-Platformer | 252t -> 178t -> 178t | `a3fb8f779a6af1cd...` |

## 3. Registro de Commits Upstream

- **KenneyNL/Starter-Kit-3D-Platformer**: commit `3fa8a04b1c01ab23db43123d4ce814a34c3fc7f0` (MIT License - https://opensource.org/licenses/MIT)
- **KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0**: commit `84fa4e91af6a88989be7c99e0891cede11f2ca38` (CC0 1.0 Universal - https://creativecommons.org/publicdomain/zero/1.0/)


## 4. Obras Derivadas (arte 2D produzida a partir dos ativos acima)

As imagens desta secao sao **obras derivadas** de ativos da secao 2 e mantem a atribuicao e a licenca da origem. Sao rascunhos funcionais do pacote TA-02 (atlas, flipbook e sockets) do Programa Toon 2D, a serem substituidos pela arte final.

| ID no Alpha Kids | Derivado de | Autor original | Licenca da origem | Processo | Saida versionada |
|---|---|---|---|---|---|
| `prop_star_coin` | `plat_moeda_estrela` (Kenney Starter Kit 3D Platformer) | Kenney | **MIT** | Bake offline por rasterizacao em CPU (`tools/AlphaKids.ArtBake`, verbo `spin`): 8 quadros de giro com contorno de tinta e bandas chapadas em 1x, 1.5x, 2x e 3x | `art/jobs/toon_lab.job.json`, `src/AlphaKids.Game/Assets/Toon/atlas/toon_lab.atlas.json` e paginas `toon_lab@<escala>x_<n>.png` |
| `vfx_star_glint` | (nenhum) | Alpha Kids | - | GFX procedural autoral (`tools/AlphaKids.ArtBake`, verbo `glint`), sem material de terceiros | idem |
