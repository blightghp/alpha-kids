# ADR-0023: Animação 2D de Cartum Clássico como Linguagem Visual do Produto

- **Status:** Aceito (Programa de Repaginação Toon 2D — pacote TA-01)
- **Data:** 2026-12-09
- **Substitui parcialmente:** `ADR-0006` e `ADR-0012` como linguagem visual principal (o pipeline 3D toon fica congelado)
- **Relaciona:** `ADR-0005` (2D retido), `ADR-0015` (grafo de passes), `ADR-0026` (tiers), `ADR-0027` (migração)
- **Conformidade:** nenhuma menção a marcas, jogos ou estúdios de terceiros; estilo descrito por termos genéricos

## Contexto

A `v3.0.0` combina vetores procedurais, terrenos 3D toon, cartas SDF e painéis retidos. O conjunto é acessível e
estável, mas visualmente heterogêneo e simples demais para servir de vitrine comercial. A empresa produziu 45
pranchas de referência (`docs/toons/`) que apontam para uma linguagem única: animação 2D desenhada à mão no estilo
do cartum clássico das décadas de 1930–40 — contorno de tinta orgânico, corpos elásticos, cores chapadas quentes,
papel e grão de película.

## Decisão

1. A **animação 2D de cartum clássico**, conforme a Bíblia de Arte (`docs/toon2d/01_BIBLIA_DE_ARTE_TOON2D.md`), passa
   a ser a linguagem visual de todo o produto: telas, elenco, transições, menus e lições.
2. As **pranchas são a fonte de verdade visual**; divergências viram decisões registradas na carta do programa.
3. As **invariantes de leitura (Zona A)** ficam acima da direção de arte: fundo `#FBF5E6`, texto `#2B2B2B`,
   sílabas `#1E6FD9`/`#C62828`, Lexend, sem pós-processamento nem movimento durante a leitura.
4. As regras mensuráveis do estilo (paleta, curvas de movimento, espessura de traço) vivem em código puro de
   domínio (`AlphaKids.Domain.Toon`) e são testadas.
5. O pipeline 3D toon (`Map3D/`, meshes `.akpak`, FSR/TAA 3D) é **congelado**: só recebe correções até a virada
   (TA-23) e depois sai do caminho padrão.

## Consequências

- **Positivas:** identidade visual única e comercialmente forte; produção de arte paralelizável por prancha;
  menor custo de GPU que o 3D em máquinas de entrada; regras de estilo verificáveis por teste.
- **Negativas:** grande volume de arte e animação a produzir; período de convivência entre dois visuais.
- **Riscos mitigados:** regressão de acessibilidade (Zona A testada); confusão com obras existentes (elenco e
  cenários originais, checklist de originalidade no gate G5).
