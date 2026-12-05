# Alpha Kids — Pedagogical Foundation & Curriculum

## 1. Evidence base

| Principle | Source | How Alpha Kids applies it |
|---|---|---|
| **Systematic & explicit phonics** (método fônico) | National Reading Panel (2000); Brazil's *Política Nacional de Alfabetização* (PNA, 2019) | Fixed scope & sequence: grapheme → phoneme, then blending into syllables and words |
| **Structured Literacy / Orton-Gillingham** | International Dyslexia Association | Multisensory (see + hear + trace), cumulative, diagnostic, mastery-based |
| **Phonological awareness first** | PNA "consciência fonológica" | Rhyme, syllable counting (palmas), initial sound before letters |
| **Psychogenesis of written language** | Emilia Ferreiro & Ana Teberosky (1979) — the reference framework of Brazilian teachers | Reading levels are reported using the hypotheses teachers already know (pré-silábico → alfabético) |
| **Syllabic families** (famílias silábicas) | Brazilian literacy tradition | Each consonant is practised as BA-BE-BI-BO-BU; Portuguese is a syllable-timed, transparent orthography |
| **Letra bastão first** | Brazilian school practice | Uppercase is default; lowercase is an educator option |
| **Mastery learning & spaced repetition** | Bloom; Leitner | BKT mastery ≥ 0.95 to advance; Leitner boxes for review |
| **Zone of proximal development** | Vygotsky | Difficulty controller keeps success rate 70–85 % |
| **Errorless-ish learning, growth mindset** | Dweck; dyslexia intervention literature | Scaffolding after errors, praise for effort, never punish |

## 2. Reading levels (0 → literate)

| Level | Code | pt-BR name shown to educator | Child badge | Typical evidence |
|---|---|---|---|---|
| 0 | `PreSilabico` | Pré-silábico | Explorador(a) das Letras | Does not relate letters to sounds |
| 1 | `Silabico` | Silábico | Caçador(a) de Sons | Knows vowels & some letters, one letter per syllable |
| 2 | `SilabicoAlfabetico` | Silábico-alfabético | Construtor(a) de Sílabas | Knows many letter-sounds, reads some CV syllables |
| 3 | `Alfabetico` | Alfabético | Leitor(a) de Palavras | Reads CV syllables and CV-CV words |
| 4 | `Ortografico` | Alfabético-ortográfico | Mestre(a) das Sílabas | Reads digraphs, nasal & complex syllables |
| 5 | `Fluente` | Leitor(a) fluente | Leitor(a) Campeão(ã) | Reads short sentences with comprehension |

## 3. Scope & sequence (skills)

Skills are identified by a `SkillId` string. Each skill has prerequisites and a minimum reading level that it
belongs to. Order below **is** the teaching order.

### Unit 1 — Consciência fonológica (World 1, level 0)
| SkillId | Description | Exercise types |
|---|---|---|
| `PA.RIMA` | Identify words that rhyme (BOLA / COLA) | Rima |
| `PA.SILABAS` | Count syllables of a spoken word (palmas) | ContaSilabas |
| `PA.SOM_INICIAL` | Same initial sound (SAPO / SOFÁ) | Rima (variant: initial sound), SomDaLetra |

### Unit 2 — Vogais (World 1, level 0→1)
`L.A`, `L.E`, `L.I`, `L.O`, `L.U` — letter ↔ sound. Key words: A de ABACAXI, E de ELEFANTE, I de ILHA, O de OVO, U de UVA.
Exercise types: SomDaLetra, TracaLetra, Espelho (visual discrimination).

### Unit 3 — Consoantes & famílias silábicas (World 2, level 1→3)
Teaching order (continuous sounds first, then stops, then context-dependent):
`F, V, M, N, L, S, J, Z, P, B, T, D, C, G, R, X, H`

For each consonant `K`:
* `L.K` — letter ↔ sound (key word: F de FOCA, V de VACA, M de MACACO, N de NAVIO, L de LUA, S de SAPO, J de JACARÉ, Z de ZEBRA, P de PIPA, B de BOLA, T de TATU, D de DADO, C de CAJU, G de GATO, R de RATO, X de XÍCARA, H de HIPOPÓTAMO)
* `S.K` — família silábica (KA KE KI KO KU). Special: `C` → CA CO CU; `G` → GA GO GU; `H` → HA HE HI HO HU (silent H, taught last).

Exercise types: SomDaLetra, CacaSilaba, TracaLetra.

### Unit 4 — Palavras simples (World 3, level 3)
| SkillId | Description | Exercise types |
|---|---|---|
| `W.CVCV` | Two-syllable CV words: BOLA, PIPA, SAPO, CAJU, TATU | MontaPalavra, OucaEscolha, LeiaPalavra |
| `W.CVCVCV` | Three-syllable CV words: MACACO, PETECA, BONECA, BANANA | MontaPalavra, OucaEscolha, LeiaPalavra |
| `D.ESPELHADAS` | Discriminate mirror letters B/D/P/Q, N/U, M/W | Espelho |
| `D.SURDAS_SONORAS` | Voiceless/voiced pairs P/B, T/D, F/V, C/G, S/Z, X/J (BATO × PATO, FACA × VACA) | OucaEscolha (minimal pairs) |

### Unit 5 — Dígrafos e sílabas complexas (World 4, level 4)
| SkillId | Content |
|---|---|
| `G.CH` | CHUVA, CHAVE, CHINELO, BICHO |
| `G.LH` | MILHO, FILHO, FOLHA, ABELHA |
| `G.NH` | NINHO, GALINHA, MINHOCA, SONHO |
| `G.RR` | CARRO, TERRA, CACHORRO, BURRO |
| `G.SS` | PÁSSARO, OSSO, MASSA, PASSEIO |
| `G.QU_GU` | QUEIJO, PEQUENO, AQUI, FOGUETE, GUITARRA |
| `C.NASAL` | Nasals: MANGA, PONTE, SAMBA, MAMÃO, LIMÃO, ONÇA |
| `C.CVC` | Coda R/S/L: SOL, MAR, MEL, PASTEL, CARTA, FESTA |
| `C.CCV` | Blends BR, PR, TR, CR, GR, DR, FR, BL, PL, CL, FL: PRATO, BRUXA, TREM, FLOR, PLACA, CRAVO |

Exercise types: MontaPalavra, OucaEscolha, LeiaPalavra, CacaSilaba (complex syllables).

### Unit 6 — Frases e compreensão (World 5, level 5)
| SkillId | Content |
|---|---|
| `F.FRASE_SIMPLES` | 3–4 word sentences: O SAPO PULA. A BOLA É AZUL. |
| `F.COMPREENSAO` | Sentence + question: "O GATO BEBE LEITE." → "O QUE O GATO BEBE?" |

Exercise type: LeiaFrase.

## 4. Error patterns (dyslexia-specific) tracked by `ErrorPatternAnalyzer`

| Pattern | Confusion pairs | Remediation inserted by planner |
|---|---|---|
| `Espelhamento` (mirror) | B↔D, P↔Q, B↔P, D↔Q, N↔U, M↔W | `D.ESPELHADAS` exercises + tracing of the confused letters |
| `SurdaSonora` (voicing) | P↔B, T↔D, F↔V, C↔G, S↔Z, X↔J, CA↔GA… | `D.SURDAS_SONORAS` minimal-pair listening |
| `Vogais` | E↔I, O↔U | Vowel letter-sound review |
| `OrdemSilabas` (sequencing) | Correct syllables, wrong order in MontaPalavra | More MontaPalavra with fewer tiles |
| `Digrafos` | CH↔X, LH↔LI, NH↔NI, RR↔R, SS↔S | Digraph review |

A pattern is **flagged** when ≥ 3 confusions of the same class occur and they represent ≥ 30 % of errors in the last 30 answers.

## 5. Scaffolding policy (all minigames)

1. 1st error: gentle sound ("hmm"), Lalá says *"Quase! Vamos ouvir de novo?"*, audio replays, wrong option fades out.
2. 2nd error: hint — correct option pulses/glows softly; syllables are color-coded.
3. 3rd error: answer is shown and spoken (*"Esta é a sílaba BA. Vamos juntos: BA!"*); exercise counts as incorrect but the child always finishes with success.
4. Correct: celebration (particles, chime, praise varied: *"Muito bem!"*, *"Isso aí!"*, *"Você conseguiu!"*, *"Que leitura linda!"*).

## 6. Dyslexia-friendly presentation rules
* Syllables of a word drawn in **alternating colors** (blue `#1E6FD9` / red `#D93B3B`) when `Difficulty ≤ 3` or as a hint.
* Font Lexend; letter spacing +8 %; word spacing +30 %; no italics; left-aligned.
* Cream background; avoid visual crowding — max 6 options on screen.
* Mirror letters never placed adjacent in distractors at difficulty ≤ 2.
