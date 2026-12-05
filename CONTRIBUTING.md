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
