# Contributing to Alpha Kids

Thank you for helping build an inclusive literacy tool for Brazilian children!

## 1. Engineering standards
* Follow [docs/ROADMAP.md](docs/ROADMAP.md), [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md),
  [docs/PEDAGOGY.md](docs/PEDAGOGY.md), and [docs/GAME_DESIGN.md](docs/GAME_DESIGN.md).
* `.editorconfig` and `Directory.Build.props` enforce C# nullable reference types, .NET analyzers, and
  **warnings as errors**.
* Never bypass `Domain` contracts or put pedagogical logic inside `Game` scenes/minigames.
* Respect folder ownership during parallel milestone work (see `docs/ROADMAP.md §3`).

## 2. Branching & commits
* `main` is always buildable and green.
* Work on `feature/<area>` branches and merge only after `dotnet build` and `dotnet test` pass cleanly.
* Use Conventional Commits: `feat(brain): ...`, `feat(minigame): ...`, `fix(ui): ...`, `docs: ...`, `test: ...`.

## 3. Accessibility & pedagogy checklist (Definition of Done)
Before marking any task done:
- [ ] `dotnet build AlphaKids.sln` succeeds with **0 warnings, 0 errors**.
- [ ] `dotnet test AlphaKids.sln` passes 100 %.
- [ ] All child-facing copy is in natural **pt-BR** (second person "você", warm and encouraging).
- [ ] Every instruction is spoken via `ISpeechService` and replayable via a speaker button.
- [ ] Text uses `Rendering.Text` (Lexend font, +8 % letter spacing, respects `LetterCase` setting, no italics).
- [ ] Interactive targets are large (≥ 96 px for child actions) with no punitive timers or buzzers.
- [ ] Minigames follow the 3-step scaffolding policy (fade wrong → highlight hint → gentle reveal).

## 4. Toon 2D repaint program (art & UI work)
The visual repaint is planned in [docs/toon2d/](docs/toon2d/README.md) (pt-BR).
* Work is split into small, auditable work packages (`TA-nn` in Phase A, `TB-nn` in Phase B). Open one with the
  **Pacote de Trabalho Toon 2D** issue template; every PR fills the gates G1–G7 of the pull request template
  ([docs/toon2d/08_GATES_DE_QUALIDADE_E_DOD.md](docs/toon2d/08_GATES_DE_QUALIDADE_E_DOD.md)).
* New visuals land scene by scene behind the `--toon` flag (ADR-0027), in partial files `XxxScene.Toon.cs`.
  Never duplicate scene logic: `OnUpdate` stays shared and keeps the headless tests valid.
* Measurable visual rules (palette, tiers, motion curves, cast, boards, manifest) belong in
  `src/AlphaKids.Domain/Toon/` as pure, tested code. Drawing code reads only the effective `ToonRenderProfile`
  — no scattered tier checks.
* Every asset is registered in `art/manifest/toon_assets.json` with its source board (`board_ref`) and work
  package. Reference boards in `docs/toons/` are registered in `ToonBoardRegistry` and are never overwritten.
* Zone A (reading surfaces) is untouchable: cream `#FBF5E6`, text `#2B2B2B`, syllables `#1E6FD9`/`#C62828`,
  Lexend, no post-processing and no motion while the child reads.
* Attach deterministic screenshots (`--screenshot <file> --seed 7 --quality low|ultra`) next to the board crop for
  every visual change.
* Do not name third-party games, studios or apps in docs or code (a compliance test scans the repository);
  describe styles generically.
