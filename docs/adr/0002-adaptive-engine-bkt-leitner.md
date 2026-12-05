# ADR-0002: Adaptive Engine Using BKT, ZPD Difficulty, Leitner, and Dyslexia Error Analysis

* **Status**: Accepted
* **Date**: 2026-12-05

## Context
Children with dyslexia present uneven literacy profiles (e.g., strong oral phonological awareness yet severe
mirror-letter confusion or voicing confusions). A static level progression either bores or frustrates them.

## Decision
Combine four complementary, transparent, interpretable algorithms in `AlphaKids.Domain`:
1. **Staircase Placement Test** (`0..5`) to avoid forcing a child who already knows letters through level 0.
2. **Bayesian Knowledge Tracing (BKT)** per `SkillId` to estimate true mastery probability `P(Known)` despite
   lucky guesses and careless slips.
3. **Zone of Proximal Development (ZPD) Difficulty Controller** targeting 70–85 % success by adjusting
   distractor count, distractor phonetic/visual similarity, and automatic syllable color-coding.
4. **Leitner Spaced Repetition** + **Dyslexia Error Pattern Analyzer** (`Espelhamento`, `SurdaSonora`,
   `Vogais`, `OrdemSilabas`, `Digrafos`) that feeds targeted remediation into `SessionPlanner` and produces
   actionable reports for educators.

## Consequences
* **Pros**: Explainable to teachers and psicopedagogos (no opaque black-box ML); deterministic with seeded
  randomness; works offline from the very first exercise with zero training data required.
* **Cons**: BKT parameters are fixed heuristics in v1 (can be empirically calibrated in v2).
