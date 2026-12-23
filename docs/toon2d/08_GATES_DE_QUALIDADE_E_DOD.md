# 08 — Gates de Qualidade, Definition of Ready e Definition of Done

> **Dono:** QA & Acessibilidade · Vale para **todo** PR do programa (pacotes `TA-nn` e `TB-nn`).
> O modelo de PR em `.github/pull_request_template.md` repete estes itens como checklist.

## 1. Definition of Ready

Um pacote só entra no sprint quando:

- [ ] Tem issue criada com o modelo `toon2d_work_package` (ID, objetivo, entradas, entregáveis, aceite, tamanho)
- [ ] As pranchas de entrada estão registradas no `ToonBoardRegistry` (ou a prancha do lote foi entregue — DEC-09)
- [ ] Os assets previstos estão no manifesto com `board_ref` e `work_package`
- [ ] Dependências entregues ou explicitamente substituídas por placeholder
- [ ] Decisões abertas que bloqueiam o pacote estão fechadas ([00 §9](00_CARTA_DO_PROGRAMA.md#9-decisões-abertas))
- [ ] Tamanho ≤ G (duas semanas); se maior, foi dividido

## 2. Definition of Done

Um pacote está pronto quando **todos** os gates G1–G7 passaram e:

- [ ] Entregáveis da issue concluídos (ou desvios aprovados pelo PO e registrados no PR)
- [ ] Evidências anexadas ao PR ([§4](#4-evidências-por-tipo-de-pacote))
- [ ] Manifesto atualizado (status dos assets tocados)
- [ ] CHANGELOG atualizado em `[Unreleased]`
- [ ] Documentação do programa atualizada quando o pacote muda uma regra (Bíblia, tiers, UX, pipeline)
- [ ] Revisão aprovada por TL (código) e DA (arte); PE quando tocar lição ou Zona A

## 3. Gates

| Gate | Nome | Critério | Como verificar |
|------|------|----------|----------------|
| **G1** | Build | 0 erros e **0 avisos** em `Release` (avisos são erros no projeto) | `dotnet build AlphaKids.sln -c Release` |
| **G2** | Testes | Suíte completa verde; testes novos para cada regra nova (domínio) e cada cena tocada (headless) | `dotnet test AlphaKids.sln -c Release` |
| **G3** | Leitura e acessibilidade | Invariantes da Zona A; contrastes medidos; alvos ≥ 96 px; nenhum cronômetro; modo conforto; nenhum elemento piscando > 3 vezes/s; navegação sem leitura | Testes de invariantes + checklist de [04 §9](04_UX_UI_ESPECIFICACAO.md#9-acessibilidade--checklist-por-tela) |
| **G4** | Desempenho | Metas do tier ([03 §8](03_MATRIZ_DE_TIERS_E_BENCHMARK.md#8-critérios-de-aceite-por-tier-metas-iniciais)) nas cenas tocadas; 0 B alocados por quadro no caminho quente | Relatório de benchmark (a partir da TA-06) |
| **G5** | Fidelidade de arte | Captura lado a lado com a prancha aprovada pela DA; tolerâncias de [01 §11](01_BIBLIA_DE_ARTE_TOON2D.md#11-fidelidade-às-pranchas--como-medir); originalidade | Capturas no PR |
| **G6** | Rastreabilidade | Prancha → asset → pacote → PR; manifesto válido; registro de pranchas igual ao disco | Testes `Repository_*` |
| **G7** | Segurança e privacidade infantil | Nenhum dado pessoal novo; nada sai da máquina; nenhuma dependência nova sem revisão de licença | Revisão TL + `THIRD_PARTY_ASSETS.md` |

## 4. Evidências por tipo de pacote

| Tipo de pacote | Evidências mínimas |
|----------------|--------------------|
| Fundação / runtime | Testes novos, relatório de alocação por quadro, captura do laboratório |
| Tela (casca) | Capturas em **T0 e T3** (`--quality low` e `--quality ultra`), com e sem conforto; captura antes/depois |
| Personagem / anfitrião | Folha de desenhos exportada, captura em cena, recorte da prancha de rigging ao lado |
| Minijogo | Capturas em T0 e T3 das etapas da esquete (pergunta, acerto, erro), revisão da Pedagogia |
| Desempenho | Relatório no modelo de [03 §9](03_MATRIZ_DE_TIERS_E_BENCHMARK.md#9-modelo-de-relatório) |

Capturas ficam em `docs/screenshots/toon2d/` com o nome `<pacote>_<assunto>[_<tier>].png` (ex.:
`ta07_splash_t0.png`).

## 5. Comandos de verificação

```powershell
dotnet build AlphaKids.sln -c Release
```

```powershell
dotnet test AlphaKids.sln -c Release
```

```powershell
dotnet test tests/AlphaKids.Domain.Tests -c Release --filter "FullyQualifiedName~Repository_"
```

Captura determinística de uma cena (exemplo com o laboratório; troque a cena e o tier):

```powershell
& "src/AlphaKids.Game/bin/Release/net9.0-windows10.0.19041.0/AlphaKids.exe" --scene toon_lab --screenshot "docs/screenshots/toon2d/ta01_kit_ui.png" --frames 100 --hidden --dev-services --seed 7 --quality ultra
```

Pré-visualização do visual novo no jogo inteiro:

```powershell
& "src/AlphaKids.Game/bin/Release/net9.0-windows10.0.19041.0/AlphaKids.exe" --toon
```

## 6. Checklist de revisão de arte (DA)

- [ ] Silhueta legível em preto chapado
- [ ] Proporção em blocos conforme a prancha (± 5%)
- [ ] Paleta dentro de ΔE ≤ 3 dos tokens/pranchas (no Lucas, das poses ilustradas: DEC-10)
- [ ] Traço `ui.ink`, espessura proporcional, juntas arredondadas
- [ ] Timing conforme o guia de animação (desenhos em dois)
- [ ] Sockets corretos (boca, mãos, acessórios)
- [ ] Legível em 1× (T0)
- [ ] Original — nada copiado de obras existentes
