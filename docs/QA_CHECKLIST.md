# Alpha Kids — QA & Accessibility Checklist (M6)

## 1. Automated quality gates
- [ ] `dotnet build AlphaKids.sln -c Release` → **0 warnings, 0 errors**
- [ ] `dotnet test AlphaKids.sln -c Release` → **100 % pass** (Domain + Application + Infrastructure)
- [ ] Deterministic seed replay works (`--seed 42`)

## 2. Dyslexia accessibility (mandatory on every screen)
- [ ] Every instruction is spoken in pt-BR and has a visible 🔊 replay button
- [ ] Lexend font renders Portuguese accents cleanly (`Á É Í Ó Ú Ã Õ Â Ê Ô Ç`)
- [ ] Cream background `#FBF5E6`, dark gray text `#2B2B2B`, no pure black/white glare, no italics
- [ ] Uppercase *letra bastão* by default; lowercase toggle in Configurações updates reading targets
- [ ] Syllable colour-coding (blue/red) activates at low difficulty, on hint, or when educator forces it
- [ ] No punitive timers, no "game over", no harsh buzzer sounds
- [ ] Hit targets are large (≥ 96 px for child actions) and click-accessible

## 3. Adaptive assessment & progression (0 → literate)
- [ ] New child starts with placement test ("Aventura de boas-vindas")
- [ ] Placement test classifies a 0-level child to `PreSilabico` and a strong reader to `Ortografico`/`Fluente`
- [ ] Early exit from placement test still computes a sensible level and unlocks worlds
- [ ] BKT updates `PKnown` upward on first-try correct and downward on errors
- [ ] Difficulty steps up when accuracy > 85 % and steps down when < 65 %
- [ ] Leitner spaced-repetition schedules missed items sooner than mastered items
- [ ] Error pattern analyzer detects `Espelhamento` (b/d/p/q) and `SurdaSonora` (p/b, t/d, f/v)
- [ ] Reading level advances from 0 through 5 without ever demoting a child
- [ ] Rewards: 1–3 stars per session, 1 new figurinha per session (+1 on level-up), world unlocks animate

## 4. Minigames (all 9)
- [ ] `Baloes` (`LetterSound`): balloons float smoothly, pop on click, scaffolding works
- [ ] `Pomar` (`SyllableHunt`): fruits hang on cajueiro, fall into basket on correct choice
- [ ] `TremSilabas` (`WordBuild`): Maria-fumaça wagons accept click or drag tiles, train departs on completion
- [ ] `Rimas` (`Rhyme`): lily pads speak on hover/tap, sapo jumps to chosen pad
- [ ] `BoiBumba` (`SyllableCount`): drum animates and counts beats, boi dances, syllables highlight on confirm
- [ ] `LagoaEspelhada` (`MirrorLetters`): shell grid highlights all found target letters until complete
- [ ] `Pescaria` (`WordListen`): fish swim with written words, fishing hook catches chosen fish
- [ ] `LivroMagico` (`WordRead`, `SentenceRead`): open book with syllable-coloured text + picture/answer cards
- [ ] `AreiaMagica` (`LetterTrace`): numbered checkpoint guide on sand, sparkles trace stroke path

## 5. Educator & persistence
- [ ] Parental gate ("Quanto é 7 + 5?") guards Painel do Educador & Configurações
- [ ] Painel do Educador displays level, mastery per skill, flagged error patterns, recommendations
- [ ] HTML report exports cleanly and opens in a browser with pt-BR formatting
- [ ] Closing and reopening preserves profiles, stars, stickers, skills and unlocked worlds
- [ ] Corrupted profile JSON is quarantined safely without crashing the app
