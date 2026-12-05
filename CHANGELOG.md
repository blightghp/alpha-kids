# Changelog

All notable changes to **Alpha Kids** follow [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and Semantic Versioning.

## [1.0.0] - 2026-12-05

### Added
- **Clean Architecture (.NET 9 / C#)**: `AlphaKids.Domain`, `AlphaKids.Application`, `AlphaKids.Infrastructure`, `AlphaKids.Game`, plus automated xUnit test suites across Domain, Application, and Infrastructure.
- **Brazilian Portuguese Structured Literacy Curriculum**:
  - 306 syllabified pt-BR words in `Lexicon` covering all 52 illustrated `ArtKeys.Words`, 60 rhyme groups, 25 voiceless/voiced minimal pairs, 22 phonics key-word cues, 17 consonant syllable families, and 30 Brazilian comprehension sentences.
  - 57 ordered curriculum skills across 5 Brazilian cultural worlds (*Praia das Vogais*, *Floresta Amazônica*, *Arraial Junino*, *Rio dos Botos*, *Sítio do Folclore*).
- **Intelligent Adaptive Assessment Engine (0 → Literate)**:
  - Adaptive 6-tier placement staircase (*Aventura de Boas-Vindas*) mapping children from `PreSilabico` (0) through `Fluente` (5).
  - Bayesian Knowledge Tracing (BKT), ZPD Difficulty Controller (70–85 % target success), Leitner 5-box spaced repetition, dyslexia-specific Error Pattern Analyzer (*Espelhamento*, *SurdaSonora*, *Vogais*, *OrdemSilabas*, *Digrafos*), Reading Level Estimator, and Session Planner.
- **Dyslexia-Friendly Presentation & Accessibility**:
  - Bundled OFL **Lexend** typography with full pt-BR glyph coverage, +8 % letter spacing, cream `#FBF5E6` surface, uppercase *letra bastão* default (lowercase educator toggle), alternating blue/red syllable colouring, pt-BR Windows SAPI speech synthesis with 🔊 replay everywhere, zero punitive timers, and 3-step encouraging scaffolding.
- **2D & 3D Animated Game Experience (Raylib-cs)**:
  - Interactive 3D Brazilian archipelago map (`BrazilianMap3D`) and animated 3D treasure chest (`TreasureChest3D`).
  - Animated **Lalá, a arara-azul** macaw mascot (6 expressive moods), 84 procedural vector illustrations (52 words, 8 avatars, 24 Brazilian stickers), and 5 animated world backgrounds.
  - All 9 animated minigames: *Balões da Lalá*, *Pomar do Cajueiro*, *Trem das Sílabas*, *Sapo da Lagoa*, *Tambor do Boi-Bumbá*, *Lagoa Espelhada*, *Pescaria Junina*, *Livro Mágico*, and *Areia Mágica* (with 26 A–Z stroke guides).
  - Procedural PCM audio: 11 gentle SFX + soothing C-major pentatonic background music.
- **Progress, Rewards & Educator Tools**:
  - Atomic JSON local profile persistence with corrupted-file quarantine.
  - Stars, 24-sticker Brazilian album (*Álbum de Figurinhas*) with spoken fun facts, level-up badges, and island unlock animations.
  - Parental-gated *Painel do Educador*, per-child *Configurações*, and self-contained printable HTML5 report exporter.
