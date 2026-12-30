# 00 — Carta do Programa de Repaginação Toon 2D

> **Programa:** Repaginação Toon 2D do Alpha Kids (*As Ilhas de Pindorama Sonora*)
> **Base:** `v3.0.0` (Etapa P-06) · **Primeiro pacote entregue:** `TA-01` (fundação)
> **Documento vivo** — alterações de rumo exigem ADR (ver [§7](#7-governança-e-método)).

## 1. Contexto

O Alpha Kids é um jogo educativo offline, em português do Brasil, para crianças com dificuldades de leitura (com
foco em dislexia). A versão `v3.0.0` é pedagogicamente madura — motor adaptativo (BKT + ZPD + Leitner + análise de
padrões de erro), 16 tipos de exercício em 15 minijogos, 5 ilhas jogáveis, painel do educador, voz natural
multi-persona e cobertura de testes headless —, mas a sua **roupagem visual mistura linguagens**: vetores
procedurais simples, terrenos 3D toon, cartas SDF e painéis retidos. O resultado é funcional e acessível, porém
ainda "cru" para servir de vitrine comercial.

A empresa precisa que este produto seja o seu **cartão de visitas**: algo que encante crianças, convença educadores
e famílias e atraia investimento para outros projetos — e, eventualmente, para a expansão deste. Para isso já
existe um conjunto de **89 pranchas de referência canônicas** em JPEG real (incluindo os 13 guias de animação de chefes e sub-chefes, os 6 wallpapers animados de tela inicial, os esquemas das fases 6-A e 6-B e os 11 modelos repaginados de Configurações, Mapa das Ilhas, Mapas Internos das 6 Ilhas, Painel do Educador e Prêmio do Baú), mantidas localmente em `docs/toons/` (fora do repositório remoto via `.gitignore`) (elenco, rigging, sprites, kit
de UI, atlas de VFX, kits modulares, parallax e esquemas de fase) que define a direção desejada: **animação 2D
de cartum clássico** — traço de tinta orgânico, corpos elásticos de "mangueira de borracha", cores chapadas
quentes, papel e grão de película.

## 2. Visão

> *"Abrir o Alpha Kids deve parecer entrar num desenho animado clássico feito à mão no Brasil — e, ainda assim,
> cada palavra que a criança precisa ler continua calma, clara e no mesmo lugar."*

Dois princípios inegociáveis guiam o programa:

1. **Encanto em movimento** — tudo que não é leitura pode (e deve) ter vida: antecipação, exagero, elasticidade,
   linha que "ferve", transições de íris, celebrações.
2. **Leitura em repouso** — tudo que é leitura (a *Zona A*) é estático, creme, Lexend, com sílabas coloridas e
   nenhum pós-processamento. A repaginação **nunca** troca acessibilidade por estética.

## 3. Objetivos e métricas de sucesso

| # | Objetivo | Resultado-chave (medível) | Verificação |
|---|----------|---------------------------|-------------|
| O1 | **Repaginação total** de telas, elenco, transições, menus e lições | 100% das 16 cenas de produto e dos 15 minijogos no kit Toon ao fim do marco A4; ≥ 90% dos assets do manifesto em `final` | Inventário em [04](04_UX_UI_ESPECIFICACAO.md) e manifesto `art/manifest/toon_assets.json` |
| O2 | **Desempenho em qualquer máquina** | p95 do tempo de quadro ≤ 16,7 ms no tier recomendado de cada classe de hardware; T0 em iGPU de entrada a 720p | Protocolo de [03](03_MATRIZ_DE_TIERS_E_BENCHMARK.md) |
| O3 | **Acessibilidade intocável** | 0 regressões nas invariantes da Zona A; contraste medido por teste; alvos ≥ 96 px; 0 cronômetros | Gates G3 de [08](08_GATES_DE_QUALIDADE_E_DOD.md) |
| O4 | **Apelo comercial** | Teste de apelo com crianças (escala de carinhas 1–5) com média ≥ 4,2; modo vitrine (T3) para demonstrações; kit de imprensa com capturas e vídeo gravado do próprio jogo | Relatório de testes com usuários (TA-24) |
| O5 | **Base para a Fase B** | Mapa de fases e plataforma usam os contratos `v4.0` existentes sem reescrever nada da Fase A | Contratos em `src/AlphaKids.Application/Expansion/` |

## 4. Escopo

### 4.1 Fase A — Repaginação (este programa, marcos A0–A4)

* **Fundação:** domínio Toon (elenco, pranchas, paleta, tiers, movimento, manifesto), kit de UI, transições,
  renderizador 2D em camadas, atlas e flipbooks, benchmark de tiers.
* **Casca do jogo:** tela inicial, termos, boas-vindas, perfis, portão parental, carregamento, mapa do
  arquipélago, mapa de fases de cada ilha, resultados, álbum, configurações e painel do educador (variante sóbria).
* **Elenco animado:** protagonistas (Lalá, Lucas, Bia, Tico), anfitriões das ilhas e vinhetas cômicas dos chefes.
* **Lições:** os 15 minijogos **repensados como esquetes de cartum** (ver [05](05_LICOES_REDESENHADAS.md)),
  preservando integralmente o motor pedagógico.
* **Áudio de interface** sincronizado com a animação.

### 4.2 Fora do escopo da Fase A

* Novas mecânicas pedagógicas ou mudanças no motor adaptativo (BKT, ZPD, Leitner, padrões de erro).
* Plataforma 2D, história progressiva e mapa de fases navegável (são a **Fase B**).
* Portes para celular/tablet (a UI é preparada para toque, mas o porte não é entregue).
* Troca de motor gráfico ou de linguagem (permanecem .NET 9 + Raylib-cs).

### 4.3 Fase B — Jogo com história (marcos B0–B3, planejada)

Mapa de fases em vista superior com caminhos e segredos; fases de plataforma 2D (6 ilhas × 4 fases, blocos de
32 px; as três primeiras com 160 × 24 blocos e a quarta, do chefão, com 96 × 24, conforme o
[ADR-0032](../adr/0032-four-phases-per-island-and-difficulty-ruler.md)); capangas e chefes **vencidos por
leitura** (nunca por reflexo cronometrado);
desfecho na Torre Cifra-Cinza. Pacotes `TB-01…TB-11` em [07](07_ROADMAP_E_PACOTES_DE_TRABALHO.md).

## 5. Premissas e restrições

1. **Stack:** .NET 9, C# atual, Raylib-cs 8.1, Clean Architecture (ADR-0001); `TreatWarningsAsErrors` e analisadores
   `latest-recommended` continuam valendo.
2. **Offline e privacidade infantil:** nenhum dado pessoal sai da máquina; nada de telemetria remota.
3. **Invariantes de leitura (Zona A)** — fundo `#FBF5E6`, texto `#2B2B2B`, sílabas `#1E6FD9`/`#C62828`, Lexend,
   sem pós-processamento, sem tremor, sem linha fervendo, estática durante a leitura. Garantidas por teste.
4. **Sem cronômetros** em qualquer atividade de leitura, inclusive na Fase B.
5. **Sem marcas de terceiros no repositório:** um teste de conformidade varre `docs/`, `src/`, `README.md` e
   `CHANGELOG.md`. O estilo é descrito por termos genéricos ("cartum clássico", "mangueira de borracha",
   "mapa de fases em vista superior"). Personagens, cenários e trilhas são **originais** — referência de época,
   nunca cópia.
6. **As pranchas são a fonte de verdade visual.** Toda divergência vira decisão registrada ([§9](#9-decisões-abertas)).
7. **Arte provisória é permitida** (desenho procedural do kit) desde que registrada no manifesto com status
   `placeholder`.
8. **Migração incremental:** o visual novo entra cena a cena atrás da flag `--toon` (ADR-0027) até a virada (TA-23).

## 6. Partes interessadas e papéis

| Papel | Sigla | Responsabilidade principal |
|-------|-------|----------------------------|
| Product Owner | PO | Prioridade, escopo, aceite de marcos, versão |
| Diretor(a) de Arte | DA | Bíblia de arte, fidelidade às pranchas, aprovação de assets `review → final` |
| Tech Lead | TL | Arquitetura, ADRs, gates técnicos, revisão de código |
| Artista Técnico(a) | AT | Pipeline, manifesto, atlas, shaders e orçamentos por tier |
| Ilustrador(a) | IL | Masters de personagens, cenários e UI |
| Animador(a) | AN | Flipbooks, sockets, timing |
| Pedagogia / Fonoaudiologia | PE | Zona A, lições, linguagem, testes com crianças |
| QA & Acessibilidade | QA | Gates G2/G3/G4, testes com usuários, regressão |

**Matriz RACI dos artefatos**

| Artefato | PO | DA | TL | AT | IL/AN | PE | QA |
|----------|----|----|----|----|-------|----|----|
| [00 Carta](00_CARTA_DO_PROGRAMA.md) | **A/R** | C | C | I | I | C | I |
| [01 Bíblia de arte](01_BIBLIA_DE_ARTE_TOON2D.md) | C | **A/R** | I | C | C | C | I |
| [02 Arquitetura](02_ARQUITETURA_TOON2D.md) | I | I | **A/R** | C | I | I | C |
| [03 Tiers e benchmark](03_MATRIZ_DE_TIERS_E_BENCHMARK.md) | I | C | **A** | **R** | I | I | C |
| [04 UX/UI](04_UX_UI_ESPECIFICACAO.md) | **A** | **R** | C | I | C | C | C |
| [05 Lições](05_LICOES_REDESENHADAS.md) | **R** | C | C | I | C | **A** | C |
| [06 Pipeline de assets](06_PIPELINE_DE_ASSETS.md) | I | C | C | **A/R** | C | I | I |
| [07 Roadmap](07_ROADMAP_E_PACOTES_DE_TRABALHO.md) | **A** | C | **R** | C | C | C | C |
| [08 Gates e DoD](08_GATES_DE_QUALIDADE_E_DOD.md) | C | C | C | C | I | C | **A/R** |

## 7. Governança e método

* **Unidade de trabalho = pacote** (`TA-nn` na Fase A, `TB-nn` na Fase B): no máximo duas semanas, um PR principal,
  entregáveis e critérios de aceite fechados antes de começar (*Definition of Ready*), evidências anexadas ao PR
  (*Definition of Done*). Modelo em `.github/ISSUE_TEMPLATE/toon2d_work_package.md`.
* **Gates de qualidade G1–G7** em todo PR ([08](08_GATES_DE_QUALIDADE_E_DOD.md)).
* **Decisões arquiteturais** viram ADR em [`docs/adr/`](../adr/README.md); decisões de produto/arte abertas vivem
  em [§9](#9-decisões-abertas) até serem fechadas.
* **Cadência sugerida:** sprints de duas semanas; revisão de arte semanal com prancha e captura lado a lado;
  demonstração quinzenal jogável; retrospectiva por marco.
* **Rastreabilidade:** prancha (`PR-…`) → asset (`chr_…`, `ui_…`) → pacote (`TA-…`) → PR → captura de evidência.
  O registro de pranchas e o manifesto são validados por teste.
* **Versões:** cada pacote entra em `[Unreleased]` no CHANGELOG; o fim do marco A4 publica a repaginação
  (proposta: `v4.0.0`, ver DEC-04).

## 8. Riscos

| # | Risco | Prob. | Impacto | Mitigação | Dono |
|---|-------|-------|---------|-----------|------|
| R1 | Volume de arte e animação (centenas de quadros) atrasa o programa | Alta | Alto | Placeholders procedurais, priorização por tela, lotes pequenos, manifesto como backlog | PO/DA |
| R2 | Desempenho insuficiente em iGPU de entrada | Média | Alto | Matriz de tiers, orçamentos por tier, downshift dinâmico, benchmark por pacote | TL/AT |
| R3 | Regressão de acessibilidade ao "enfeitar" telas | Média | Crítico | Zona A testada, gate G3 obrigatório, revisão PE em toda lição | QA/PE |
| R4 | Divergências entre pranchas e narrativa | Alta | Médio | Registro de decisões (§9), catálogo de elenco testado contra o lore | DA/PO |
| R5 | Pranchas com formato real diferente da extensão | Resolvido | Baixo | `ToonBoardRegistry` exige `IsMislabeled == false` e `ActualFormat == Jpeg` em todas as 89 pranchas canônicas (TA-00 concluído) | AT |
| R6 | Telas sem prancha (configurações, painel do educador, fases 6-A/6-B) | Resolvido | Baixo | Entregues `PR-UI-CONFIG`, `PR-UI-MAPA-ILHAS`, `PR-UI-ILHA-1…6`, `PR-UI-PREMIO-BAU`, `PR-UI-EDUCADOR-RESUMO`, `PR-UI-EDUCADOR-IA`, `PR-F6A` e `PR-F6B` | DA |
| R7 | Excesso de movimento incomoda crianças sensíveis | Média | Alto | Modo conforto, amplitude reduzida, nada se move na Zona A | PE/QA |
| R8 | Migração estranguladora longa demais (dois visuais em paralelo) | Média | Médio | Data de virada (TA-23) e remoção do caminho antigo logo depois | TL |
| R9 | Dependência de poucas pessoas de arte | Média | Alto | Bíblia, manifesto e pranchas como contrato; revisão cruzada | DA |
| R10 | Estilo "de época" confundido com cópia de obras existentes | Baixa | Alto | Elenco e cenários originais; checklist de originalidade no gate G5 | DA |

## 9. Decisões abertas

| ID | Decisão | Situação atual | Recomendação | Dono | Prazo |
|----|---------|----------------|--------------|------|-------|
| **DEC-01** | Quem é o sub-chefe das fases 4-B e 5-B? | As pranchas de fase citam Capitão Escória e Dr. Espelho-Torto como "sub-chefes"; a prancha de capangas (PR-CAP) e o `BossLoreCatalog` tratam Nando Nuvem-Suja e Zuzu Zumbido como sub-chefes e Escória/Espelho-Torto como chefes das ilhas 4 e 5 | Manter o catálogo (`ToonCastCatalog`), que segue capangas + chefes + lore, e corrigir as pranchas de fase | DA + PO | Antes de TB-01 |
| **DEC-02** | Higiene das pranchas | **Fechada (TA-00)** — todas as 89 pranchas canônicas em `docs/toons/` (mantidas localmente via `.gitignore`, removidas do remoto) são JPEG reais com extensão coerente (`IsMislabeled == false`), sem duplicatas `prancha_B*` nem ponto duplo | Mantido como regra permanente em teste de repositório | AT | Concluída |
| **DEC-03** | Paletas dos personagens não protagonistas | Status `Pending` no catálogo | Medir nas pranchas PR-ANF, PR-CAP, PR-CHF, PR-CHF-FINAL e registrar tokens | AT + DA | TA-15 / TA-22 |
| **DEC-04** | Numeração de versão | O CHANGELOG previa as fases-pilares já na `v4.0.0` | `v4.0.0` = repaginação (fim de A4); fases jogáveis a partir da `v4.1.0` | PO | Fim de A1 |
| **DEC-05** | Fases 6-A e 6-B sem prancha | **Fechada** — pranchas `PR-F6A` (`FASE 6-A BASE DA TORRE CIFRA-CINZA`) e `PR-F6B` (`FASE 6-B O SAGUÃO DAS ENGRENAGENS E O ROBÔ-COFRE`) entregues e registradas em `ToonCastCatalog` (as 18 fases A, B e C cobertas; as fases D estão na DEC-12) | Manter rastreabilidade até TB-11 | DA | Concluída |
| **DEC-06** | ADRs 0016–0022 citados mas ausentes | `ADR-0022` é citado em `RenderPassGraph.cs` (slot de pós-processo do Pass 3.5) | Recuperar os textos ou registrá-los retroativamente; novos ADRs seguem a numeração do [índice](../adr/README.md) | TL | TA-05 |
| **DEC-07** | Onde guardar os masters de arte | **Fechada ([ADR-0029](../adr/0029-art-masters-storage-dec-07.md) — Aceito em 2026-12-13):** repositório de arte separado com Git LFS (opção B); este repositório guarda só manifesto, jobs, ferramentas e atlas empacotados, e build e CI não usam LFS | Seguir Opção B (`art/masters/` e `docs/toons/` no `.gitignore`) | AT + TL | Concluída |
| **DEC-08** | Fonte de títulos | Lexend em todo texto | Lexend em todo texto que a criança lê; fonte "display" cartum só em logotipo e arte de marca | DA + PE | TA-03 |
| **DEC-09** | Pranchas dos minijogos | Não existem pranchas específicas para os 15 minijogos | A DA entrega uma prancha por lote, derivada dos kits modulares, do kit universal e do atlas de VFX, como condição de *Ready* do lote | DA | Antes de TA-17…TA-20 |
| **DEC-10** | Visual do Lucas: o das poses ilustradas ou o das pranchas? | **Fechada (2026-12-23)** — valem as 12 poses de `assets/art/characters/lucas/`: camisa salmão, colete verde-oliva, bermuda oliva, botas marrons com cadarço laranja, chapéu de explorador com faixa e contas, meias listradas e mochila com saco de dormir | Pranchas continuam como referência de pose e movimento, não de cor nem figurino; o Lucas desenhado em código sai quando o rig texturizado entrar | PO + DA | Concluída |
| **DEC-11** | Visual da Bia: o das poses ilustradas ou o das pranchas e do catálogo? | **Aberta** — as 10 poses de `assets/art/characters/bia/` (conferidas em 2026-12-23) mostram **um** puff afro (não dois coques), **sem** óculos, macacão amarelo comprido com barra dobrada, caderno verde `#5F8648` (marrom `#894728` só na vitória, ΔE00 39,8), tênis em dois tons de roxo e sem o lápis nas poses de queda, pulo, mapa e idle alternativo. A Bíblia de Arte, o `ToonCastCatalog` e o inventário ISO 04 descrevem óculos (o inventário, também dois coques) | Seguir o critério da DEC-10 (valem as poses; pranchas como referência de pose e movimento) e ajustar os textos depois da escolha; o inventário ISO só muda com nova versão aprovada | PO + DA | Antes do rig da Bia |
| **DEC-12** | Quatro fases por ilha, com o chefão na quarta | **Fechada (2026-12-30, [ADR-0032](../adr/0032-four-phases-per-island-and-difficulty-ruler.md))** — `ToonCastCatalog` tem 24 fases, e o Robô-Cofre da prancha `PR-F6B` é o sub-chefe da Ilha 6 | Desenhar as pranchas das seis fases D e o guia de animação `PR-RIG-SUB6`; corrigir "5 sub-chefes" no inventário ISO 04 na próxima versão aprovada | DA | Antes de TB-09 |
| **DEC-13** | Trocar de motor ou criar um núcleo de animação próprio? | **Aberta** — [ADR-0033](../adr/0033-in-house-animation-core.md) proposto: ficar no .NET 9 + Raylib-cs, com biblioteca própria e um editor visual só para a arte | Aceitar o ADR e começar por tirar os pulos entre poses com o código atual | PO + TL | Antes da próxima versão com rig novo |

Decisões fechadas migram para um ADR (técnicas) ou para a seção correspondente da Bíblia de Arte (visuais), com
data e responsável.
