# Alpha Kids — Software Architecture

## 1. Architectural style

**Clean Architecture** (Dependency Inversion) paired with **Domain-Driven Design (lite)** and a **Scene-based Game Loop**.

```mermaid
flowchart TB
  Game["AlphaKids.Game<br/>(Raylib-cs, 2D/3D Rendering, Scenes, Minigames, Art, Audio)"]
  Infra["AlphaKids.Infrastructure<br/>(JSON Persistence, WinRT OneCore + DSP Multi-Voice TTS, HTML Reports)"]
  App["AlphaKids.Application<br/>(Use Cases, Session Orchestration, Ports)"]
  Domain["AlphaKids.Domain<br/>(Curriculum, Lexicon, Adaptive Engine, Simulation/Variational Physics — ZERO dependencies)"]

  Game --> App
  Game --> Infra
  Game --> Domain
  Infra --> App
  Infra --> Domain
  App --> Domain
```

### Dependency rule
* `AlphaKids.Domain` has **zero** NuGet dependencies and zero framework references. Every pedagogical rule,
  adaptive algorithm, word list, and exercise generator is pure C# and 100 % unit-testable.
* `AlphaKids.Application` depends only on `Domain`. It defines ports (`IProfileRepository`, `ISpeechService`,
  `IClock`, `IRandomSource`, `IReportExporter`) and application services (`IProfileService`,
  `IPlacementService`, `ILearningSessionService`, `IEducatorReportService`).
* `AlphaKids.Infrastructure` implements the I/O ports (JSON persistence with atomic writes and schema v1→v2 migration,
  multi-backend pt-BR TTS via Windows WinRT OneCore + SSML + VoiceProsodyDsp + LRU cache with SAPI5 fallback and
  3 natural youthful voice personas + narration ON/OFF control, printable HTML report exporter).
* See [V2_MASTER_PLAN.md](V2_MASTER_PLAN.md), [STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md),
  [RESEARCH_SYNTHESIS_GRAPHICS_PHYSICS.md](RESEARCH_SYNTHESIS_GRAPHICS_PHYSICS.md), [MATH_AND_SYSTEMS_SPEC.md](MATH_AND_SYSTEMS_SPEC.md),
  and [PERFORMANCE_BENCHMARK_8GB_IGPU.md](PERFORMANCE_BENCHMARK_8GB_IGPU.md) for the full 6-stage v2.0 cascading architecture engineered for 8 GB unified RAM & integrated GPUs.
* `AlphaKids.Game` is the composition root and presentation layer. It renders at a fixed **1280×720** virtual
  resolution with adaptive internal scaling driven by `HardwareTierAdvisor` (`1.0×` Eco without MSAA 4× on ≤ 8 GB RAM / integrated GPUs, `1.25×` on modern iGPUs, `1.5×` on dedicated GPUs) and switches cleanly
  between 2D UI/minigames and 3D worlds (`VirtualScreen.Draw3D`).

## 2. Adaptive learning pipeline

```mermaid
sequenceDiagram
  participant Scene as SessionScene
  participant Game as IMiniGame
  participant App as ILearningSession
  participant Engine as Domain Adaptive Engine

  Scene->>App: Next()
  App->>Engine: SessionPlanner.PickNext(profile, worldId)
  Engine->>Engine: Check Leitner due cards & error remediation
  Engine->>Engine: ExerciseGenerator.Generate(skill, difficulty, rng)
  App-->>Scene: Exercise
  Scene->>Game: Start(exercise, context)
  Note over Game: Child interacts (scaffolding on errors)
  Game-->>Scene: ExerciseResult
  Scene->>App: Submit(result)
  App->>Engine: KnowledgeTracer.Update(skillState, firstTryCorrect)
  App->>Engine: DifficultyController.Adjust(skillState)
  App->>Engine: LeitnerScheduler.Record(card, firstTryCorrect)
  App->>Engine: ErrorPatternAnalyzer.Record(profile, result)
  Scene->>App: Complete()
  App->>Engine: ReadingLevelEstimator + RewardCalculator
  App-->>Scene: SessionSummary (stars, sticker, level-up, unlocks)
```

## 3. Adaptive algorithms (Domain)

1. **Placement Test (`PlacementTest`)**: Adaptive staircase starting at level 1 (vowels/simple letters),
   stepping up on mastery and down on errors across 6 diagnostic tiers (phonological awareness → vowels →
   consonants/syllables → CVCV words → digraphs/complex → sentences). Converges in 8–15 exercises, seeds
   skill priors (`PKnown`), unlocks corresponding worlds, and handles early exit gracefully.
2. **Bayesian Knowledge Tracing (`KnowledgeTracer`)**: Standard 4-parameter BKT per skill:
   - `P(L0)` = 0.15 (initial prior, higher when seeded by placement)
   - `P(T)` = 0.20 (learning transition probability per opportunity)
   - `P(G)` = 0.25 (guess probability, adjusted by option count when applicable)
   - `P(S)` = 0.10 (slip probability)
   - Mastery threshold: `P(Ln) >= 0.95` (with at least 3 attempts).
3. **Difficulty Controller (`DifficultyController`)**: Tracks rolling accuracy over recent attempts on a skill
   (target ZPD band **70–85 %**). Steps difficulty up (1→5) when rolling accuracy > 85 % over ≥ 3 items,
   down when < 65 % over ≥ 3 items. Difficulty drives option count, distractor similarity (e.g. mirror letters
   or minimal voicing pairs), and whether syllable color-coding is enabled automatically.
4. **Spaced Repetition (`LeitnerScheduler`)**: 5 Leitner boxes with intervals `[1, 2, 4, 8, 16]` sessions.
   Correct promotes box + 1; wrong resets to box 1.
5. **Dyslexia Error Pattern Analyzer (`ErrorPatternAnalyzer`)**: Classifies wrong choices against expected
   targets into 5 clinically meaningful categories (`Espelhamento`, `SurdaSonora`, `Vogais`, `OrdemSilabas`,
   `Digrafos`). Flags a pattern when ≥ 3 confusions occur and represent ≥ 30 % of recent errors, triggering
   remediation exercises in `SessionPlanner` and recommendations in the Educator Report.
6. **Reading Level Estimator (`ReadingLevelEstimator`)**: Derives level `0..5` (`PreSilabico` → `Fluente`)
   from mastery thresholds across curriculum units. Never demotes a child once a level is reached (growth mindset).

## 4. Minigame plugin architecture

Every minigame implements `IMiniGame` (usually extending `MiniGameBase`) and carries `[MiniGame(ExerciseType.X)]`.
`MiniGameRegistry` discovers implementations via reflection at startup. Benefits:
* Squads Play A and Play B add minigames in isolated folders with zero shared-file conflicts.
* Any `ExerciseType` without an implementation yet cleanly falls back to `PlaceholderMiniGame`.
* Any minigame can be launched standalone via `--minigame <ExerciseType> --difficulty <1-5>`.

## 5. Folder layout

```text
src/
  AlphaKids.Domain/          Pure pedagogical & adaptive domain
    Art/                     Canonical ArtKeys
    Common/                  SkillId
    Curriculum/              Curriculum catalog, Lexicon, SentenceBank
    Exercises/               Exercise contracts + ExerciseGenerator
    Adaptive/                BKT, Difficulty, Leitner, Placement, ErrorAnalyzer, Planner, Rewards
    Literacy/                ReadingLevel
    Progress/                ChildProfile, StickerCatalog
    Worlds/                  WorldCatalog
  AlphaKids.Application/     Ports & use-case services
  AlphaKids.Infrastructure/  JSON repository, Windows SAPI TTS, HTML report exporter
  AlphaKids.Game/            Raylib-cs desktop client
    Core/                    VirtualScreen, Input, SceneManager, GameApp, LaunchOptions
    Rendering/               Theme, Fonts, Text (dyslexia-friendly), Shapes
    Animation/               Easing, Timeline, ParticleSystem
    UI/                      Accessible widgets (Button, SpeakerButton, Card, etc.)
    Audio/                   Procedural SFX & pentatonic music
    Art/                     Procedural icons, backgrounds, Lalá mascot, GalleryScene
    Map3D/                   3D Brazilian archipelago map & 3D treasure chest
    Scenes/                  All 10 game screens
    MiniGames/               IMiniGame, MiniGameBase, Registry + 9 minigames
    Debug/                   DevAppServices, MiniGameHarnessScene
tests/
  AlphaKids.Domain.Tests/
  AlphaKids.Application.Tests/
  AlphaKids.Infrastructure.Tests/
```
