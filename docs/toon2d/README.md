# Programa de Repaginação Toon 2D — Alpha Kids

Plano industrial para repaginar o Alpha Kids em **animação 2D de cartum clássico**, fiel às pranchas de
[`docs/toons/`](../toons/), com acabamento escalonável do notebook escolar sem GPU dedicada até máquinas de vitrine
— em **pacotes pequenos e auditáveis** — e, depois, transformá-lo num jogo com história progressiva e mapa de fases.

## Documentos

| # | Documento | Para quê | Dono |
|---|-----------|----------|------|
| 00 | [Carta do programa](00_CARTA_DO_PROGRAMA.md) | Visão, objetivos, escopo, papéis, riscos e decisões abertas | PO |
| 01 | [Bíblia de arte](01_BIBLIA_DE_ARTE_TOON2D.md) | Linha, forma, paleta medida, elenco, animação, Zona A | Direção de Arte |
| 02 | [Arquitetura](02_ARQUITETURA_TOON2D.md) | Estado atual, camadas, pipeline de render, animação, migração | Tech Lead |
| 03 | [Matriz de tiers e benchmark](03_MATRIZ_DE_TIERS_E_BENCHMARK.md) | T0 Essencial → T3 Vitrine, downshift, conforto, protocolo de medição | TL / Artista Técnico |
| 04 | [Especificação de UX/UI](04_UX_UI_ESPECIFICACAO.md) | 16 telas, fluxos, componentes, tempos de resposta, acessibilidade | PO / DA |
| 05 | [Lições redesenhadas](05_LICOES_REDESENHADAS.md) | Os 15 minijogos repensados como esquetes de cartum | Pedagogia / PO |
| 06 | [Pipeline de assets](06_PIPELINE_DE_ASSETS.md) | Pranchas, nomenclatura, masters, manifesto, atlas, revisão | Artista Técnico |
| 07 | [Roadmap e pacotes](07_ROADMAP_E_PACOTES_DE_TRABALHO.md) | Marcos A0–A4 e B0–B3, pacotes TA-00…TA-24 e TB-01…TB-11 | PO / TL |
| 08 | [Gates e DoD](08_GATES_DE_QUALIDADE_E_DOD.md) | Definition of Ready/Done, gates G1–G7, evidências, comandos | QA |
| 09 | [T-GDD Mestre Revisado](09_TGDD_MESTRE_REENGENHARIA_E_CASCATA.md) | Auditoria do legado vs. pranchas, `GraphicsQualityManager` (4 perfis), Rig/Mesh/XPBD da Lalá, grade 32×32 e cascata A–D | DT / Eng.-Chefe |

Decisões arquiteturais: [ADR-0023 a ADR-0029](../adr/README.md).

## Estado

**TA-00, TA-01, TA-02 e TA-04 — entregues.** Higiene das 89 pranchas canônicas concluída (`IsMislabeled == false` em todas; pasta `docs/toons/` mantida apenas localmente em `.gitignore`), ADR-0029 (`DEC-07`) aceito,
fundação Toon testada, kit de UI procedural, Zona A cartum (`ToonZoneA` + legendas do kit), transição de íris,
pipeline de atlas/flipbook/sockets, empacotador CLI, atlas de exemplo `toon_lab` e laboratório com 4 abas.

| Kit de UI (PR-G3) | Movimento |
|---|---|
| ![Kit de UI](../screenshots/toon2d/ta01_kit_ui.png) | ![Movimento](../screenshots/toon2d/ta01_movimento.png) |
| **Paleta e tiers** | **Íris** |
| ![Paleta e tiers](../screenshots/toon2d/ta01_paleta_tiers.png) | ![Íris](../screenshots/toon2d/ta01_iris.png) |

Próximos pacotes: TA-05 (palco em camadas, papel e pós-processo); TA-03 aguarda cortes finais de PR-G3.

## Como ver

Laboratório (teclas `1`–`4` trocam de aba, `C` liga o conforto, `I` testa a íris, `Espaço`/`M`/`R` na aba 4, `Esc` volta):

```powershell
& "src/AlphaKids.Game/bin/Release/net9.0-windows10.0.19041.0/AlphaKids.exe" --scene toon_lab --dev-services --quality ultra
```

Jogo com o visual novo onde ele já existe:

```powershell
& "src/AlphaKids.Game/bin/Release/net9.0-windows10.0.19041.0/AlphaKids.exe" --toon
```

## Onde está no código

| Camada | Pasta |
|--------|-------|
| Regras visuais (C# puro) | `src/AlphaKids.Domain/Toon/` |
| Desenho (Raylib) | `src/AlphaKids.Game/Toon/` |
| Laboratório | `src/AlphaKids.Game/Scenes/ToonStyleLabScene.cs` |
| Manifesto de arte | `art/manifest/toon_assets.json` |
| Testes | `tests/AlphaKids.Domain.Tests/StageTA01ToonFoundationTests.cs`, `tests/AlphaKids.Game.Tests/StageTA01ToonLabTests.cs` |

## Glossário

| Termo | Significado |
|-------|-------------|
| **Zona A** | Toda superfície onde a criança lê: creme, Lexend, sílabas coloridas, sem efeitos, parada |
| **Prancha (`PR-…`)** | Imagem de referência em `docs/toons/`, registrada no `ToonBoardRegistry` |
| **Tier (T0–T3)** | Nível de acabamento visual derivado do hardware: Essencial, Padrão, Rico, Vitrine |
| **Em dois** | Animação a 12 desenhos por segundo (cada desenho dura dois quadros de 24) |
| **Linha fervendo** | Pequena variação do traço a cada desenho, que dá vida ao contorno |
| **Íris** | Transição em que um círculo fecha e abre a cena |
| **Socket** | Ponto nomeado de um desenho onde se prende boca, acessório ou efeito |
| **Pacote (`TA-nn`, `TB-nn`)** | Unidade de trabalho auditável de até duas semanas |
| **Flag `--toon`** | Liga o visual novo enquanto a migração cena a cena não termina |
| **Modo conforto** | Sem tremor, sem linha fervendo, sem grão, movimento reduzido a 35% |
