# ADR-0003: Procedural Vector Art, Procedural Audio, and Native Windows pt-BR TTS

* **Status**: Accepted
* **Date**: 2026-12-05

## Context
Alpha Kids needs >50 culturally Brazilian illustrations (fauna, fruits, folklore), an animated mascot, 5 themed
worlds, gentle child-friendly SFX/music, and pt-BR voice-over for every instruction and word — without external
copyrighted asset packs or network dependencies.

## Decision
1. **Typography**: Bundle Google's OFL-licensed **Lexend** (Regular & SemiBold), specifically designed for
   reading fluency and visual crowding reduction.
2. **Art**: Build a cohesive procedural 2D vector art library (`IconLibrary`, `MascotRenderer`, `WorldBackgrounds`)
   and procedural 3D meshes (`Map3D`, `TreasureChest3D`) in Raylib-cs.
3. **Audio**: Synthesize warm SFX waves (pop, chime, gentle "hmm", marimba/drum, sparkle, fanfare) and gentle
   pentatonic background music directly in PCM memory at startup (`ProceduralAudio`).
4. **Speech**: Use `System.Speech.Synthesis` selecting an installed `pt-BR` voice (e.g. Microsoft Maria Desktop),
   wrapped behind `ISpeechService` with graceful fallback to `SilentSpeechService`.

## Consequences
* **Pros**: Zero licensing risks, tiny binary size, fully animated vector characters, instant offline playback,
  every new lexicon word with an `ArtKeys` entry is guaranteed drawable.
* **Cons**: Voice quality depends on the Windows SAPI voice installed (documented in README).
