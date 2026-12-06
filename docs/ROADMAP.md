# Alpha Kids — Engineering Roadmap (v1.0 → v2.0)

> Gamified literacy support tool for Brazilian children with dyslexia, from **level 0 (pré-silábico)** to **literate (leitor fluente)**.
> Language & culture: **Português do Brasil**. Platform: **C# / .NET 9**, desktop (Windows first).
> **Programa v2.0 em Cascata (Etapas 1–6 / 4 Ondas SOTA para 8 GB RAM + iGPU):** veja [V2_MASTER_PLAN.md](V2_MASTER_PLAN.md), [STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md), [RESEARCH_SYNTHESIS_GRAPHICS_PHYSICS.md](RESEARCH_SYNTHESIS_GRAPHICS_PHYSICS.md), [MATH_AND_SYSTEMS_SPEC.md](MATH_AND_SYSTEMS_SPEC.md) e [PERFORMANCE_BENCHMARK_8GB_IGPU.md](PERFORMANCE_BENCHMARK_8GB_IGPU.md).

This document is the single source of truth for *how* the product is built. Every developer follows it strictly.
Companion documents:

| Document | Purpose |
|---|---|
| [GAME_DESIGN.md](GAME_DESIGN.md) | Game Design Document (worlds, minigames, mascot, rewards) |
| [PEDAGOGY.md](PEDAGOGY.md) | Pedagogical foundation & curriculum (scope & sequence) |
| [ARCHITECTURE.md](ARCHITECTURE.md) | Clean Architecture, modules, contracts, data flow |
| [adr/](adr/) | Architecture Decision Records |
| [../CONTRIBUTING.md](../CONTRIBUTING.md) | Coding standards, branching, Definition of Done |

---

## 1. Product vision

*"Every Brazilian child can learn to read — in their own time, playing."*

Alpha Kids is a **support tool to be used inside the education process** (school, AEE — Atendimento Educacional
Especializado, psicopedagogia, home). It does **not** replace the teacher: it gives the child short, joyful,
multisensory practice sessions and gives the educator an **evidence-based report** of what the child knows and
which error patterns they show.

### 1.1 Goals (v1.0)

| # | Goal | Measurable acceptance |
|---|---|---|
| G1 | Teach reading through a **systematic, explicit, multisensory phonics** progression | Curriculum covers PA → vowels → consonants → syllable families → words → digraphs/complex syllables → sentences |
| G2 | **Adaptive**: personalise to the child's reading level, from 0 to literate | Placement test + Bayesian Knowledge Tracing + difficulty controller; unit-tested |
| G3 | **Engaging** for 5–9 year-olds | Brazilian-themed worlds, animated mascot, 2D & 3D animation, rewards album |
| G4 | **Dyslexia-friendly** by default | Lexend font, cream background, uppercase "letra bastão" first, audio for every instruction, no time pressure, no punitive feedback |
| G5 | **Progress system** | Stars, figurinhas album, world unlocking, reading-level badge, persisted per child |
| G6 | **Educator report** | Painel do Educador with level, mastery per skill, error patterns, recommendations, exportable HTML |

### 1.2 Non-goals (v1.0)

Online multiplayer, cloud sync, speech recognition of the child's voice, mobile build, LMS integration.
(Tracked for v2 in §9.)

### 1.3 Personas

* **Criança (5–9 anos)** with dyslexia or reading difficulty — may not read any instruction ⇒ everything is spoken.
* **Educador / Psicopedagogo / Família** — wants evidence, quick configuration, privacy.

---

## 2. Methodology

* **Agile / Scrum-lite** with short iterations (milestones M0…M6 below), each ending in a runnable, tested build.
* **Clean Architecture + DDD-lite**: pedagogical rules live in a pure, framework-free `Domain`; the game engine is a detail.
* **TDD for the brain** (Domain + Application): adaptive engine and curriculum are covered by unit tests before UI uses them.
* **Contract-first parallel development**: the tech lead publishes interfaces/models (M1); squads implement in parallel
  on feature branches without touching each other's folders.
* **Git flow (simplified)**: `main` always green; work on `feature/<area>`; merge via review; Conventional Commits.
* **CI**: GitHub Actions runs `dotnet build` + `dotnet test` with warnings-as-errors on every push/PR.
* **Definition of Done** (see CONTRIBUTING): compiles with 0 warnings, tests pass, follows accessibility checklist,
  all child-facing text in pt-BR and spoken, reviewed, docs updated.

---

## 3. Team & ownership

| Role | Owns (folders) | Branch |
|---|---|---|
| Tech Lead / Architect | `docs/`, solution, `Domain` contracts, `Game/Core`, `Game/Rendering`, `Game/Animation`, `Game/UI`, integration | `main` |
| Squad **Brain** (Domain/Application) | `Domain/**` implementations, `Application/**`, `tests/AlphaKids.Domain.Tests`, `tests/AlphaKids.Application.Tests` | `feature/brain` |
| Squad **Platform** (Infrastructure) | `Infrastructure/**`, `Game/Audio`, `tests/AlphaKids.Infrastructure.Tests` | `feature/platform` |
| Squad **Art** (procedural art & mascot) | `Game/Art/**` | `feature/art` |
| Squad **Experience** (Scenes) | `Game/Scenes/**`, `Game/Map3D/**` | `feature/scenes` |
| Squad **Play A** (minigames 1–5) | `Game/MiniGames/{Baloes,Pomar,TremSilabas,Rimas,BoiBumba}` | `feature/minigames-a` |
| Squad **Play B** (minigames 6–9) | `Game/MiniGames/{LagoaEspelhada,Pescaria,LivroMagico,AreiaMagica}` | `feature/minigames-b` |
| Pedagogical consultant (review) | `docs/PEDAGOGY.md`, lexicon review | — |

Rule: **a squad never edits files outside its folders**. Need a contract change? Ask the Tech Lead.

---

## 4. Milestones

```mermaid
flowchart LR
  M0["M0 Discovery & Plan"] --> M1["M1 Skeleton & Contracts"]
  M1 --> M2["M2 Brain: curriculum + adaptive engine"]
  M1 --> M3["M3 Platform & Art: persistence, speech, audio, art"]
  M1 --> M4["M4 Experience: scenes, 3D map"]
  M1 --> M5["M5 Play: 9 minigames"]
  M2 --> M6["M6 Integration, QA, Release 1.0"]
  M3 --> M6
  M4 --> M6
  M5 --> M6
```

### M0 — Discovery & Planning ✅
* Research: structured literacy / método fônico (PNA 2019), psicogênese da língua escrita (Ferreiro & Teberosky), dyslexia UX guidelines (BDA Style Guide).
* Deliverables: this roadmap, GDD, pedagogy doc, architecture, ADRs, risk register.

### M1 — Walking skeleton & contracts
* Solution `AlphaKids.sln`, `Directory.Build.props` (nullable, analyzers, warnings-as-errors), `.editorconfig`, CI workflow.
* Projects: `Domain`, `Application`, `Infrastructure`, `Game`, 3 test projects.
* Domain **contracts**: `SkillId`, `ReadingLevel`, `Exercise`, `ExerciseOption`, `ExerciseType`, `ExerciseResult`, `ChildProfile`, `SkillState`.
* Application **ports**: `IProfileRepository`, `ISpeechService`, `IClock`, `IRandomSource`, `IReportExporter`; **service interfaces**: `IProfileService`, `ILearningSessionService`, `IPlacementService`, `IEducatorReportService`.
* Game core: window + virtual resolution 1280×720, scene manager, fonts (Lexend with full pt-BR glyphs), theme, tween/easing, particles, buttons, `IMiniGame` contract + reflection registry.
* Exit: `dotnet build` green, window opens with placeholder scene.

### M2 — Brain (Squad Brain)
* `Lexicon` (≥150 pt-BR words, syllabified, tagged by structure & theme), `Curriculum` (scope & sequence of skills with prerequisites).
* `ExerciseGenerator` for all 9 exercise types with difficulty 1–5 (distractor count & similarity).
* Adaptive engine: `KnowledgeTracer` (BKT), `DifficultyController` (target 70–85 % success, ZPD), `PlacementTest` (adaptive staircase → level 0–5), `LeitnerScheduler` (spaced repetition), `ErrorPatternAnalyzer` (espelhamento, surdas/sonoras, vogais), `ReadingLevelEstimator`, `RewardCalculator`, `SessionPlanner`.
* Application services implementing the M1 interfaces.
* Exit: ≥ 60 unit tests green; deterministic with seeded random.

### M3 — Platform (Squad Platform)
* `JsonProfileRepository` (atomic writes, `%LOCALAPPDATA%/AlphaKids`), schema versioning.
* `WindowsSpeechService` (System.Speech, pt-BR voice selection, async queue, rate control, graceful fallback), `SilentSpeechService`.
* `HtmlReportExporter` (Relatório do Educador).
* `Game/Audio`: procedural SFX (pop, chime, sparkle, soft "hmm", drum, whoosh) + gentle procedural background music.
* (Squad Art) `Game/Art`: procedural vector icon library (`IconLibrary.Draw(key, …)`) for ≥ 30 lexicon pictures, backgrounds per world, animated mascot **Lalá, a arara-azul**.
* Exit: infrastructure tests green; icons/mascot visible in a gallery debug scene.

### M4 — Experience (Squad Experience)
* Scenes: Splash → Seleção de Perfil → Criar Perfil (name + avatar) → Avaliação Inicial (placement) → **Mapa 3D** (5 islands, orbit camera, unlock animation) → Sessão (minigame host + feedback) → Resultado (3D treasure chest, stars, figurinha) → Álbum de Figurinhas → Painel do Educador (parental gate) → Configurações.
* Exit: full navigation loop playable with stub minigames.

### M5 — Play (Squads Play A & B)
Nine minigames, one per `ExerciseType`, each animated, fully voiced, mouse/touch friendly, with scaffolding (hint after 1st error, answer revealed gently after 3rd).

### M6 — Integration, QA & Release
* Merge all branches, end-to-end smoke test, fix integration defects.
* QA checklists: accessibility, pedagogy (consultant review of lexicon), performance (60 fps), persistence robustness.
* `dotnet publish` self-contained win-x64; README with run instructions; CHANGELOG 1.0.0.

---

## 5. Quality strategy

| Layer | Technique |
|---|---|
| Domain | xUnit unit tests, property-style tests over all curriculum skills (generator never produces invalid exercises), seeded randomness |
| Application | Tests with in-memory fakes of ports |
| Infrastructure | Round-trip persistence tests in temp dir; corrupted-file recovery |
| Game | Manual exploratory test script (docs/QA_CHECKLIST.md), debug gallery scene |
| Static | Nullable reference types, .NET analyzers, warnings as errors, `.editorconfig` |

## 6. Accessibility & child-safety checklist (mandatory for every screen)

1. Every instruction is **spoken** (TTS pt-BR) and has a 🔊 replay button.
2. Font: Lexend (fallback Verdana), ≥ 40 px for reading targets, extra letter spacing (+8 %).
3. Background cream `#FBF5E6`, dark-gray text `#2B2B2B` (no pure black/white), no italics, no justified text.
4. **Uppercase letra bastão** by default; lowercase enabled by the educator in Configurações.
5. No timers that punish; no "game over"; errors get gentle, encouraging feedback.
6. Large hit targets (≥ 96 px), single-click interactions, drag optional with click-to-place alternative.
7. Sessions ~8–10 exercises (≈ 10 min); break suggestion afterwards.
8. No ads, no network, no personal data beyond a first name; data stored locally.

## 7. Risk register

| Risk | Impact | Mitigation |
|---|---|---|
| TTS voice pt-BR missing on target PC | High | Voice discovery + fallback; visual cues; documented install of "Microsoft Maria" |
| TTS cannot pronounce isolated phonemes well | Medium | Teach sounds via syllables & key words ("M de MACACO", "MA-ME-MI-MO-MU") |
| No art budget | Medium | Procedural vector art & animation (ADR-0003) — zero external assets, consistent style |
| Parallel squads break each other's build | Medium | Contract-first, folder ownership, feature branches, reflection registry (no shared registration file) |
| Pedagogical inaccuracy | High | Curriculum based on PNA/método fônico; consultant review; educator report transparency |

## 8. Timeline (indicative)

| Week | Milestone |
|---|---|
| 1 | M0, M1 |
| 2–4 | M2, M3, M4, M5 in parallel |
| 5 | M6 integration & QA, release 1.0 |

## 9. Backlog for v2+
Speech recognition for oral reading fluency (words-correct-per-minute), lowercase/cursive track, teacher web portal & class
dashboard, Android/tablet build, more worlds (Sertão, Pantanal), Libras support, multiplayer classroom challenges.
