# Alpha Kids — Game Design Document

## 1. Fantasy & tone
The child travels across a magical **Brazil** with **Lalá, a arara-azul** (hyacinth macaw), helping animals and
folklore friends get back the "letras mágicas" scattered by the wind. Warm, colorful, calm. Never scary,
never competitive. Every voice line in **pt-BR**, simple vocabulary, second person ("você").

## 2. Core loop
```mermaid
flowchart LR
  Map["Mapa 3D: escolher ilha"] --> Session["Sessão: 8 desafios (minigames)"]
  Session --> Reward["Baú 3D: estrelas + figurinha"]
  Reward --> Album["Álbum de figurinhas"]
  Reward --> Map
```
First run: **Criar perfil → Avaliação inicial ("Aventura de boas-vindas", 10–15 items) → Mapa**.

## 3. Worlds (3D map islands)

| # | World | Theme / palette | Skills (PEDAGOGY units) | Unlock |
|---|---|---|---|---|
| 1 | **Praia das Vogais** | Bahia beach, coqueiros, sand & turquoise | Unit 1 + 2 | always |
| 2 | **Floresta Amazônica** | Rainforest, greens, river | Unit 3 | level ≥ 1 |
| 3 | **Arraial Junino** | Festa junina: bandeirinhas, fogueira, pescaria | Unit 4 | level ≥ 3 |
| 4 | **Rio dos Botos** | Amazon river at sunset, pink dolphins | Unit 5 | level ≥ 4 |
| 5 | **Sítio do Folclore** | Saci, Curupira, Iara; night sky, fireflies | Unit 6 | level ≥ 5 |

A world is also unlocked when ≥ 80 % of the previous world's skills are mastered.

## 4. Minigames (one per exercise type; `Game/MiniGames/<Folder>`)

| # | Minigame (folder) | ExerciseType(s) | Mechanic |
|---|---|---|---|
| 1 | **Balões da Lalá** (`Baloes`) | `LetterSound` | Balloons with letters float up over the beach; hear the sound cue, pop the right balloon |
| 2 | **Pomar do Cajueiro** (`Pomar`) | `SyllableHunt` | Fruits (caju, manga, goiaba) hang on a tree with syllables; tap the right one, it falls into a basket |
| 3 | **Trem das Sílabas** (`TremSilabas`) | `WordBuild` | A Maria-fumaça train with empty wagons; drag (or click) syllable crates into wagons in order, train departs |
| 4 | **Sapo da Lagoa** (`Rimas`) | `Rhyme` | A frog on a lily pad; words on other pads (spoken on hover/click); frog jumps to the rhyming one |
| 5 | **Tambor do Boi-Bumbá** (`BoiBumba`) | `SyllableCount` | Tap the drum once per syllable (boi dances), then confirm; syllables light up |
| 6 | **Lagoa Espelhada** (`LagoaEspelhada`) | `MirrorLetters` | Grid of shells/stones with b/d/p/q-type letters; find all target letters (multiple correct) |
| 7 | **Pescaria Junina** (`Pescaria`) | `WordListen` | Festa junina fishing pond; fish carry written words; hear the word, hook the right fish |
| 8 | **Livro Mágico** (`LivroMagico`) | `WordRead`, `SentenceRead` | An open book: left page shows a word/sentence (syllable colors), right page shows picture/answer cards |
| 9 | **Areia Mágica** (`AreiaMagica`) | `LetterTrace` | Trace the letter in beach sand following numbered dots/arrows; multisensory (see–hear–move) |

Common minigame rules (contract `IMiniGame`):
* Starts by speaking `Exercise.Instruction` then `Exercise.PromptSpeech` (if any). A 🔊 button replays both.
* Scaffolding policy (PEDAGOGY §5): after 1 error fade wrong option & replay; after 2 errors highlight correct; after 3 errors reveal & finish.
* Ends with a short celebration (~1.2 s) then reports `MiniGameOutcome`.
* Must look good at 1280×720 virtual resolution, hit targets ≥ 96 px, no time pressure.

## 5. Mascot — Lalá, a arara-azul
Procedurally drawn (ellipses, triangles): cobalt-blue body, yellow eye ring and beak base. Moods: `Idle` (breathing,
blinking), `Talking` (beak opens), `Happy` (jump + wings), `Thinking` (head tilt), `Encouraging` (thumbs-up wing),
`Celebrating` (spin + confetti). Appears in corners of minigames and centre stage in menus.

## 6. Progress & rewards
* **Estrelas**: 1–3 per session (effort-weighted: ≥1 always; 2 if ≥ 60 % first-try; 3 if ≥ 85 %).
* **Figurinhas**: album of 24 Brazilian stickers (fauna, folklore, culture). 1 new per session, +1 on level up.
* **Badge de nível**: shows reading level 0–5 with child-friendly title (PEDAGOGY §2). Level-up = big celebration.
* **Ilhas**: unlock animation on the 3D map (island rises from the sea).
* Never remove rewards; no streak punishment.

### Figurinhas (24)
Arara-azul, Tucano, Onça-pintada, Mico-leão-dourado, Boto-cor-de-rosa, Tatu-bola, Capivara, Jabuti, Peixe-boi,
Tamanduá-bandeira, Lobo-guará, Bicho-preguiça, Saci, Curupira, Iara, Boitatá, Boi-bumbá, Caju, Açaí, Pipa,
Peteca, Fogueira junina, Sanfona, Pão de queijo.

## 7. Screens
Splash → Perfis → Criar perfil → Avaliação inicial → Mapa 3D → Sessão → Resultado → Álbum → Painel do Educador
(parental gate: "Quanto é 7 + 5?") → Configurações (case, speech rate, session length, volume).

## 8. Audio
TTS pt-BR for all speech. Procedural SFX: pop, chime (correct), soft "hmm" (try again — never a buzzer), sparkle,
drum, whoosh, click. Gentle procedural background music (pentatonic, low volume, toggle).
