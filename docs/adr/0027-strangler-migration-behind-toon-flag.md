# ADR-0027: Migração Estranguladora Cena a Cena atrás da Flag `--toon`

- **Status:** Aceito (Programa de Repaginação Toon 2D — pacote TA-01: flag e íris; virada na TA-23)
- **Data:** 2026-12-09
- **Relaciona:** `ADR-0013` (fila adiada do `SceneManager`), `ADR-0023` (direção de arte)

## Contexto

Repaginar 16 cenas de produto e 15 minijogos de uma vez exigiria um ramo longo, difícil de revisar e arriscado
para a acessibilidade. A lógica das cenas (`OnUpdate`) já é coberta por testes headless que não desenham; o que
muda na repaginação é o desenho (`OnDraw`).

## Decisão

1. A flag de linha de comando **`--toon`** (`LaunchOptions.ToonPreview`) liga o visual novo onde ele já existe. Na
   TA-01 ela troca a transição escura do `SceneManager` pela **íris cartum** (`IrisTransition.DrawOverlay`).
2. Cada pacote migra um conjunto de cenas criando um arquivo parcial `XxxScene.Toon.cs` com o desenho novo; `OnDraw`
   escolhe entre o desenho Toon e o clássico. **A lógica não é duplicada** e os testes headless continuam valendo.
3. O laboratório `toon_lab` (abas `toon_lab`, `toon_lab_motion`, `toon_lab_palette`, `toon_lab_atlas` no `DevSceneLauncher`) é a
   referência viva do kit, do movimento e dos tiers.
4. **Virada (TA-23):** `--toon` vira o padrão, o desenho clássico fica por uma versão atrás de `--classic` e então é
   removido, junto com o código 3D que não for mais usado.

## Consequências

- **Positivas:** PRs pequenos e auditáveis; produto sempre lançável; comparação antes/depois trivial; rollback
  imediato (basta não passar a flag).
- **Negativas:** convivência temporária de dois desenhos por cena; disciplina para não deixar a convivência se
  arrastar (prazo na TA-23).
- **Riscos mitigados:** regressão de lógica (testes headless inalterados); regressão visual (capturas obrigatórias
  no PR).
