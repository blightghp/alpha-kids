# 05 — Lições Redesenhadas (15 minijogos, 16 tipos de exercício)

> **Donos:** Pedagogia (A) e PO (R), com Direção de Arte · **Pacotes:** TA-16 (moldura) e TA-17…TA-20 (lotes)
> · **Fonte pedagógica:** `ExerciseType` e `IslandStageGraph` (inalterados)

## 1. Princípios do redesenho

1. **Troca-se a encenação, não a pedagogia.** Geração de exercícios, BKT, ZPD, Leitner, análise de padrões de erro
   e o grafo de fases das ilhas continuam exatamente como estão. Cada minijogo mantém o mesmo `ExerciseType`, as
   mesmas opções e a mesma regra de acerto.
2. **Cada minijogo vira uma esquete de cartum** com anfitrião, palco e um objeto de leitura. A estrutura de toda
   rodada é: **entrada** (o anfitrião chega, ≤ 2 s) → **pergunta** (narração; a Zona A congela) → **ação** da
   criança → **reação** (acerto ou erro) → **saída**.
3. **O objeto de leitura é Zona A:** fundo creme, Lexend, sílabas coloridas, parado durante a leitura. O que se
   mexe é o mundo em volta — e só antes ou depois da leitura.
4. **Sem cronômetro, sem vidas, sem perda.** Nada foge, expira ou some sozinho.
5. **Erro com humor gentil, acerto com celebração proporcional.** A reação ao erro nunca dura mais que 600 ms e
   sempre devolve o controle à criança.
6. **Dica em três níveis:** (1) repetir a narração; (2) realçar a área certa com brilho dourado suave; (3) o
   anfitrião demonstra. Os níveis seguem a política de dicas existente.
7. **Toque e arraste são equivalentes:** onde houver arrastar, também existe "tocar a peça e tocar o destino"
   (acessibilidade motora).
8. **Nada de letras espelhadas como enfeite.** Reflexos, sombras e efeitos nunca exibem glifos invertidos.

## 2. Moldura comum da lição

```text
┌──────────────────────────────────────────────────────────────────────────┐
│ [◄ madeira]   título da ilha            [★ 3/5 pílula]   [🔊 azul] [❚❚]  │  barra superior (90 px)
├──────────────────────────────────────────────────────────────────────────┤
│                         PALCO (parallax da ilha)                          │
│                 anfitrião · props animados · efeitos                      │
│            ┌───────────────── ZONA A ─────────────────┐                   │
│            │  objeto de leitura (estático durante a    │                   │
│            │  narração; Lexend; sílabas coloridas)     │                   │
│            └──────────────────────────────────────────┘                   │
│ (retrato do narrador)  [balão narrado]            opções/alvos ≥ 96 px    │
└──────────────────────────────────────────────────────────────────────────┘
```

* **Progresso** em estrelas na pílula da bandeja (`PillCounter`); nunca barra de tempo.
* **Ouvir de novo** (botão azul-petróleo) sempre visível; **pausa** (madeira) abre a placa de pausa.
* **Retrato do narrador** no canto inferior esquerdo, com expressão sincronizada (Falando/Encorajando/Celebrando).
* **Transição entre rodadas:** troca curta de cena dentro do palco (≤ 400 ms); íris só ao entrar e sair da lição.
* **Resultado** (`ResultScene`): baú que salta e abre, estrelas voam para o contador, figurinha ganha, elenco
  celebra.

## 3. Fichas dos minijogos

Cada ficha traz: tipo(s) de exercício · anfitrião proposto · palco · encenação · reações · assets novos · pacote.
Os anfitriões são propostas a validar com Pedagogia e Direção de Arte; em fases de outras ilhas, o anfitrião
padrão pode ser trocado pelo da ilha.

### 3.1 Balões da Lalá — `LetterSound`

* **Anfitriã:** Lalá · **Palco:** céu da Praia das Vogais com nuvens de papel.
* **Encenação:** Lalá entra voando com um cacho de balões; cada balão leva uma letra num disco creme. Os balões
  balançam só durante a entrada e **ancoram** antes da narração. A criança toca o balão do som ouvido.
* **Acerto:** o balão estica (antecipação), estoura em confete e a letra cai como pena dourada na mão da Lalá.
* **Erro:** o balão ganha olhinhos de dúvida e balança duas vezes; Lalá inclina a cabeça.
* **Assets:** `prop_balloon` (idle, estouro), `vfx_burst_confetti`, `chr_lala_fly` · **Pacote:** TA-17.

### 3.2 Pomar do Cajueiro — `SyllableHunt`

* **Anfitrião:** Caju Sapo · **Palco:** pomar com cajueiro e cesto de vime.
* **Encenação:** cajus pendem com plaquinhas de sílaba (Zona A). A criança toca o caju da sílaba ouvida.
* **Acerto:** Caju Sapo apanha o caju no ar com a língua (arco + achatamento) e o guarda no cesto.
* **Erro:** o galho balança, o caju fica no lugar e o sapo coça a cabeça.
* **Assets:** `prop_caju` (pendurado, queda), `prop_basket`, `chr_caju_sapo_tongue` · **Pacote:** TA-18.

### 3.3 Trem das Sílabas — `WordBuild`

* **Anfitrião:** Lucas, maquinista · **Palco:** estação com trilho atravessando a ilha.
* **Encenação:** caixotes com sílabas (Zona A) na plataforma; a criança os coloca nos vagões na ordem da palavra
  ouvida (arrastar ou tocar-e-tocar).
* **Acerto:** a palavra completa aparece num cartão de leitura parado; depois a locomotiva recua (antecipação),
  apita e parte soltando anéis de fumaça.
* **Erro:** o caixote pula de volta para a plataforma com mola.
* **Assets:** `prop_train_engine` (idle, partida), `prop_train_wagon`, `prop_crate`, `vfx_smoke_ring`
  · **Pacote:** TA-19.

### 3.4 Sapo da Lagoa — `Rhyme`

* **Anfitrião:** Caju Sapo · **Palco:** lagoa com vitórias-régias.
* **Encenação:** cada folha traz uma palavra com figura (Zona A). A criança toca a que rima (ou começa com o mesmo
  som).
* **Acerto:** o sapo salta (antecipação, arco, achatamento no pouso) para a folha certa e coaxa a rima.
* **Erro:** a folha afunda um pouco e volta com mola; o sapo faz "hum?".
* **Assets:** `prop_lily_pad` (ondulação), `chr_caju_sapo_jump`, `vfx_splash` · **Pacote:** TA-17.

### 3.5 Tambor do Boi-Bumbá — `SyllableCount`

* **Anfitrião:** Boi Estrela · **Palco:** terreiro com fitas e tambor grande.
* **Encenação:** a criança toca o tambor uma vez por sílaba da palavra ouvida; cada batida acende uma estrela no
  couro e o Boi dá um passo de dança. Confirma no botão verde. **Não há avaliação de ritmo nem de velocidade.**
* **Acerto:** o Boi gira com as fitas soltas (movimento secundário) e solta confete de fitas.
* **Erro:** as estrelas a mais se apagam suavemente; o Boi repete a palavra batendo devagar (dica nível 2).
* **Assets:** `prop_drum` (batida), `chr_boi_estrela_dance`, `vfx_ribbons` · **Pacote:** TA-17.

### 3.6 Lagoa Espelhada — `MirrorLetters`

* **Anfitrião:** Pipoca · **Palco:** margem de rio ao entardecer, com seixos.
* **Encenação:** as letras ficam gravadas em seixos na margem (Zona A, paradas). O reflexo na água é só cor e luz —
  **nunca mostra letras invertidas**. A criança toca todos os seixos com a letra-alvo.
* **Acerto:** cada seixo certo vira pedra brilhante e Pipoca salta da água; ao fim, um arco de gotas.
* **Erro:** o seixo treme levemente e o boto faz "quase!".
* **Assets:** `prop_pebble`, `chr_pipoca_jump`, `vfx_splash` · **Pacote:** TA-18.

### 3.7 Pescaria Junina — `WordListen`

* **Anfitriã:** Dona Capivara · **Palco:** barraca de pescaria do arraial com bandeirinhas ao vento (XPBD).
* **Encenação:** peixinhos de madeira com placas de palavra (Zona A, pares mínimos). A criança toca o peixe da
  palavra ouvida.
* **Acerto:** a vara fisga com antecipação, o peixe sobe esticando e vira prêmio.
* **Erro:** o peixe faz "glub" e mergulha devagar.
* **Assets:** `prop_fish_wood` (idle, fisgado), `prop_fishing_rod`, `vfx_sparkle` · **Pacote:** TA-19.

### 3.8 Livro Mágico — `WordRead` e `SentenceRead`

* **Anfitriã:** Bia · **Palco:** livro gigante pop-up sobre uma mesa de madeira.
* **Encenação:** a página esquerda é Zona A (palavra ou frase, **sem áudio antes da resposta** em `WordRead`); a
  direita mostra as cartas de figura ou de resposta.
* **Acerto:** a figura certa salta do livro em dobradura de papel e ganha vida por um instante (uma bola quica, um
  sapo coaxa).
* **Erro:** a página farfalha e a carta volta ao lugar.
* **Assets:** `prop_popup_book` (abrir, virar página), moldura de carta, ilustrações de palavras repintadas por
  lote (os ícones procedurais atuais ficam como fallback) · **Pacote:** TA-20.

### 3.9 Areia Mágica — `LetterTrace`

* **Anfitrião:** Tico · **Palco:** areia molhada da praia.
* **Encenação:** a letra-guia é um sulco pontilhado com setas numeradas (Zona A, parada); o dedo deixa um rastro
  de areia brilhante.
* **Acerto:** conchas e estrelas-do-mar surgem ao longo da letra; Tico aplaude com as asas.
* **Erro:** o rastro se desfaz como uma onda mansa e a guia ganha realce (≤ 1 Hz). Dica nível 3: Tico traça
  primeiro com o bico, devagar.
* **Assets:** `vfx_sand_trail`, `prop_shell`, `prop_starfish`, `chr_tico_trace` · **Pacote:** TA-17.

### 3.10 Fábrica de Sons da Capivara — `PhonemeBlend`

* **Anfitriã:** Dona Capivara · **Palco:** fábrica cartum de engrenagens de madeira, tubos e esteira.
* **Encenação:** os pedaços de som saem dos tubos como bolhas sonoras e se juntam no funil; a criança escolhe a
  carta da palavra formada (Zona A).
* **Acerto:** a máquina entrega um brinquedo com a figura e solta anéis de vapor.
* **Erro:** a engrenagem dá um soluço cômico e recomeça; a capivara toca a sanfona com o som mais devagar.
* **Assets:** `prop_sound_factory` (idle, sucesso), `vfx_steam_puff` · **Pacote:** TA-17.

### 3.11 Ponte das Sílabas — `SyllableCloze`

* **Anfitrião:** Lucas · **Palco:** ponte de tábuas sobre um rio.
* **Encenação:** a palavra está escrita nas tábuas (Zona A) e falta uma; a criança escolhe a tábua certa entre
  três.
* **Acerto:** a tábua voa e encaixa com "toc" (achatamento); Lucas atravessa correndo.
* **Erro:** a tábua errada "não serve", encolhe e volta.
* **Assets:** `prop_bridge_plank`, `chr_lucas_walk` · **Pacote:** TA-18.

### 3.12 Memória da Floresta — `MemoryMatch`

* **Anfitrião:** Caju Sapo · **Palco:** clareira com cartas de folha.
* **Encenação:** verso = folha grande com veios; frente = palavra ou figura (Zona A). Virar a carta é um achatamento
  horizontal de cartum. **As cartas só desviram quando a criança toca de novo** — não há tempo para memorizar.
* **Acerto:** o par se junta e vira um vaga-lume que voa para o pote.
* **Erro:** as cartas desviram devagar no toque seguinte.
* **Assets:** `prop_leaf_card` (virar), `vfx_fireflies` · **Pacote:** TA-19.

### 3.13 Adivinha do Saci — `RiddleRead`

* **Anfitrião:** Saci · **Palco:** noite no Sítio do Folclore com fogueira.
* **Encenação:** a adivinha aparece num pergaminho de madeira (Zona A, quatro versos legíveis); a criança escolhe a
  resposta entre figuras.
* **Acerto:** o Saci some num redemoinho e reaparece com a resposta no gorro.
* **Erro:** o Saci ri com gentileza ("quase!") e pula num pé só; dica nível 2 relê o verso-chave.
* **Assets:** `chr_saci_whirl`, `vfx_whirlwind`, `prop_riddle_scroll` · **Pacote:** TA-20.

### 3.14 Trem das Frases — `SentenceBuild`

* **Anfitriões:** Lucas (maquinista) e Bia (passageira) · **Palco:** o mesmo trem do 3.3 (assets compartilhados).
* **Encenação:** cada vagão leva uma palavra; a criança ordena os vagões para formar a frase.
* **Acerto:** a frase completa aparece parada num cartão de leitura; depois o trem parte.
* **Erro:** o vagão desengata com mola e volta.
* **Assets:** reaproveita 3.3 · **Pacote:** TA-20.

### 3.15 Escada Mágica — `WordLadder`

* **Anfitriã:** Lalá · **Palco:** escada de cipó subindo até as nuvens.
* **Encenação:** cada degrau mostra uma palavra (Zona A); a letra a trocar fica numa moldura dourada; a criança
  escolhe a ficha da letra nova.
* **Acerto:** Lalá sobe um degrau com antecipação e o degrau floresce.
* **Erro:** a ficha volta com mola.
* **Assets:** `prop_vine_ladder`, `prop_letter_tile` · **Pacote:** TA-20.

## 4. Assets novos e pranchas

Não existem pranchas específicas para os minijogos (decisão **DEC-09** em
[00 §9](00_CARTA_DO_PROGRAMA.md#9-decisões-abertas)). Antes de cada lote, a Direção de Arte entrega uma prancha
derivada dos kits modulares (PR-B1…B6), do kit universal (PR-G1) e do atlas de VFX (PR-G2); só então os IDs
acima entram no manifesto, já com `board_ref` e `work_package`.

## 5. Lotes e critérios de aceite

| Lote | Pacote | Minijogos | Por que nessa ordem |
|------|--------|-----------|---------------------|
| 1 | TA-17 | Balões, Sapo da Lagoa, Tambor do Boi-Bumbá, Fábrica de Sons, Areia Mágica | Cobrem a Ilha 1 inteira (primeira experiência da criança e da demonstração) |
| 2 | TA-18 | Pomar do Cajueiro, Lagoa Espelhada, Ponte das Sílabas | Completam a Ilha 2 |
| 3 | TA-19 | Trem das Sílabas, Pescaria Junina, Memória da Floresta | Construção de palavras |
| 4 | TA-20 | Livro Mágico, Adivinha do Saci, Trem das Frases, Escada Mágica | Leitura de palavras e frases |

**Aceite de cada minijogo** (além dos gates de [08](08_GATES_DE_QUALIDADE_E_DOD.md)):

- [ ] Mesmo `ExerciseType`, mesmas opções e mesma regra de acerto (testes headless existentes continuam verdes)
- [ ] Esquete completa: entrada, pergunta, ação, reação, saída
- [ ] Zona A parada durante a narração; nenhuma letra espelhada como enfeite
- [ ] Dica em três níveis funcionando
- [ ] Alternativa de toque para todo arraste
- [ ] Capturas em T0 e T3 anexadas ao PR, ao lado do recorte da prancha do lote
- [ ] Revisão da Pedagogia registrada no PR
