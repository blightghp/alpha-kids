# Alpha Kids — QA & Accessibility Checklist (M6)

Verified on **2026-12-05** against Release build (`net9.0`, `TreatWarningsAsErrors=true`).

## 1. Automated quality gates
- [x] `dotnet build AlphaKids.sln -c Release` → **0 warnings, 0 errors**
- [x] `dotnet test AlphaKids.sln -c Release` → **120 / 120 pass** (83 Domain + 13 Application + 24 Infrastructure)
- [x] Deterministic seed replay works (`--seed 42`)

## 2. Dyslexia accessibility (mandatory on every screen)
- [x] Every instruction is spoken in pt-BR and has a visible 🔊 replay button
- [x] Lexend font renders Portuguese accents cleanly (`Á É Í Ó Ú Ã Õ Â Ê Ô Ç`) with zero missing glyphs (`?`)
- [x] Cream background `#FBF5E6`, dark gray text `#2B2B2B`, no pure black/white glare, no italics
- [x] Uppercase *letra bastão* by default; lowercase toggle in Configurações updates reading targets
- [x] Syllable colour-coding (blue/red) activates at low difficulty, on hint, or when educator forces it
- [x] No punitive timers, no "game over", no harsh buzzer sounds
- [x] Hit targets are large (≥ 96 px for child actions) and click-accessible

## 3. Adaptive assessment & progression (0 → literate)
- [x] New child starts with placement test ("Aventura de boas-vindas")
- [x] Placement test classifies a 0-level child to `PreSilabico` and a strong reader to `Ortografico`/`Fluente`
- [x] Early exit from placement test still computes a sensible level and unlocks worlds
- [x] BKT updates `PKnown` upward on first-try correct and downward on errors
- [x] Difficulty steps up when accuracy > 85 % and steps down when < 65 %
- [x] Leitner spaced-repetition schedules missed items sooner than mastered items
- [x] Error pattern analyzer detects `Espelhamento` (b/d/p/q), `SurdaSonora` (p/b, t/d, f/v), `Vogais`, `OrdemSilabas`, and `Digrafos`
- [x] Reading level advances from 0 through 5 without ever demoting a child
- [x] Rewards: 1–3 stars per session, 1 new figurinha per session (+1 on level-up), world unlocks animate

## 4. Minigames (all 9 — visually verified via screenshots)
- [x] `Baloes` (`LetterSound`): balloons float smoothly, pop on click, scaffolding works
- [x] `Pomar` (`SyllableHunt`): fruits hang on cajueiro, fall into basket on correct choice
- [x] `TremSilabas` (`WordBuild`): Maria-fumaça wagons accept click or drag tiles, train departs on completion
- [x] `Rimas` (`Rhyme`): lily pads speak on hover/tap, sapo jumps to chosen pad
- [x] `BoiBumba` (`SyllableCount`): drum animates and counts beats, boi dances, syllables highlight on confirm
- [x] `LagoaEspelhada` (`MirrorLetters`): shell grid highlights all found target letters until complete
- [x] `Pescaria` (`WordListen`): fish swim with written words, fishing hook catches chosen fish
- [x] `LivroMagico` (`WordRead`, `SentenceRead`): open book with syllable-coloured text + picture/answer cards
- [x] `AreiaMagica` (`LetterTrace`): numbered checkpoint guide on sand, sparkles trace stroke path

## 5. Educator & persistence
- [x] Parental gate ("Quanto é 7 + 5?") guards Painel do Educador & Configurações
- [x] Painel do Educador displays level, mastery per skill, flagged error patterns, recommendations
- [x] HTML report exports cleanly with pt-BR formatting and HTML escaping
- [x] Closing and reopening preserves profiles, stars, stickers, skills and unlocked worlds
- [x] Corrupted profile JSON is quarantined safely without crashing the app
