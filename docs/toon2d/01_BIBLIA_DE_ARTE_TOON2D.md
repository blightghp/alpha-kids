# 01 — Bíblia de Arte Toon 2D

> **Dono:** Direção de Arte · **Fonte de verdade visual:** pranchas locais em `docs/toons/` (registro
> `ToonBoardRegistry`, 89 pranchas canônicas, fora do remoto via `.gitignore`) · **Fonte de verdade em código:** `src/AlphaKids.Domain/Toon/`
>
> Quando este texto e uma prancha divergirem, vale a prancha — e a divergência é registrada como decisão
> em [00 §9](00_CARTA_DO_PROGRAMA.md#9-decisões-abertas). Exceção registrada: no Lucas, cor e figurino seguem as
> poses ilustradas (DEC-10).

## 1. Direção de arte

**Pindorama Sonora em cartum clássico.** A referência é a animação de estúdio desenhada à mão das décadas de
1930–40: corpos elásticos de "mangueira de borracha" (membros que curvam sem cotovelo rígido), olhos grandes e
expressivos, contorno de tinta grosso e orgânico, cores chapadas de guache com luz suave, papel envelhecido,
grão de película e vinheta. Tudo isso **traduzido para o Brasil**: fauna, folclore, festas e paisagens das seis
ilhas (Praia das Vogais, Floresta Amazônica, Arraial Junino, Rio dos Botos, Sítio do Folclore e Torre
Cifra-Cinza).

Palavras-chave: **quente · elástico · tátil · legível · brasileiro · artesanal.**

O elenco, os cenários e as trilhas são **originais**. A época é referência de linguagem (traço, timing, textura),
nunca de personagens, enquadramentos ou músicas de obras existentes.

## 2. Linha e forma

| Regra | Valor | Onde está no código |
|-------|-------|---------------------|
| Cor do contorno | `ui.ink` `#2B1608` (marrom-tinta, **nunca preto puro**) | `ToonPaletteTokens.Ink` |
| Espessura do contorno externo | 6% do tamanho do elemento, limitada a **2,5–6 px** na tela virtual 720p (escala com o `RenderScale`) | `ToonShapes.InkWidth` |
| Linhas internas (dobras, detalhes) | 60% da espessura do contorno externo | — |
| Juntas e pontas | Sempre arredondadas | `ToonShapes.BoilCircleOutline` |
| Linha viva ("fervendo") | O traço muda levemente a cada desenho (12/s), amplitude 0–2,6 px; desligada em T0, no modo conforto e em qualquer superfície de leitura | `CartoonMotion.BoilOffset` |
| Formas-base | Círculos, gotas e retângulos arredondados; raio ≥ 30% da menor dimensão em UI infantil; nada de canto vivo em elemento tocável | `ToonShapes.InkRoundedRect` |
| Volume | 1 tom de sombra (≈ 15% mais escuro e mais quente) + 1 realce elíptico branco (α 35–55%) no quadrante superior esquerdo | `ToonShapes.Highlight` |
| Luz | Fonte principal **superior esquerda** em todos os assets | — |
| Sombra projetada | Elipse `ui.ink` com α 70/255 sob personagens e objetos | `ToonShapes.DropShadow` |
| Silhueta | Reconhecível em preto chapado a 64 px de altura | Revisão G5 |
| Unidade de medida | **1 bloco = 32 px** (720p) | `ToonCastCatalog.BlockSizePx` |

Gradientes complexos não são usados em T0–T1. Em T2+ admite-se gradiente suave **apenas em cenários**.

## 3. Paleta canônica

Valores amostrados das pranchas por mediana 9 × 9 px e registrados em `ToonPaletteTokens` (24 tokens). Os
quatro tokens `read.*` são **invariantes** do produto e têm teste próprio.

### 3.1 Tokens

| Token | Cor | Uso | Origem |
|-------|-----|-----|--------|
| `read.background` | `#FBF5E6` | Fundo de toda superfície de leitura (Zona A) | INVARIANTE |
| `read.text` | `#2B2B2B` | Texto de leitura e rótulos de botão | INVARIANTE |
| `read.syllable_a` | `#1E6FD9` | Sílaba ímpar | INVARIANTE |
| `read.syllable_b` | `#C62828` | Sílaba par | INVARIANTE |
| `ui.ink` | `#2B1608` | Contorno de tinta | PR-G3 |
| `ui.wood_rim` | `#C4935D` | Aro de madeira dos botões | PR-G3 |
| `ui.wood_frame` | `#C7986F` | Moldura de painéis | PR-G3 |
| `ui.wood_light` | `#E4C9A4` | Veio e luz da madeira | PR-G3 |
| `ui.cream_face` | `#FAF3DA` | Face de botões neutros | PR-G3 |
| `ui.cream_panel` | `#F9F1DB` | Interior de painéis e balões sem texto | PR-G3 |
| `ui.icon_brown` | `#935F38` | Ícones sobre creme | PR-G3 |
| `ui.gold_light` | `#F5D270` | Brilho do aro dourado | PR-G3 |
| `ui.gold` | `#EBB54D` | Aro dourado (retratos, seleção) | PR-G3 |
| `ui.action_gold_rim` | `#F3EA7C` | Aro dos botões de ação | PR-G3 |
| `ui.action_green` | `#93C446` | Ação primária (jogar, confirmar) | PR-G3 |
| `ui.action_gold_arrow` | `#D59831` | Seta dourada de avanço | PR-G3 |
| `ui.action_teal` | `#2BACB9` | Ação secundária (ouvir de novo, dica, música) | PR-G3 |
| `ui.star` | `#FCCC32` | Estrelas e recompensas | PR-G3 |
| `ui.lock_face` | `#CEC6B2` | Face de item bloqueado | PR-G3 |
| `ui.lock_body` | `#5C4F3C` | Cadeado | PR-G3 |
| `portrait.lala` | `#A4D6EA` | Fundo do retrato da Lalá | PR-G3 |
| `portrait.lucas` | `#A8D18A` | Fundo do retrato do Lucas | PR-G3 |
| `portrait.bia` | `#D0B1EA` | Fundo do retrato da Bia | PR-G3 |
| `portrait.tico` | `#FE936C` | Fundo do retrato do Tico | PR-G3 |

### 3.2 Regras de uso

* **Semântica de cor dos botões:** verde = ação primária; azul-petróleo = ação secundária; madeira = navegação e
  neutro; dourado = seleção e recompensa; cinza-cadeado = bloqueado. Uma tela tem **no máximo uma** ação verde.
* **Texto sobre botão é sempre `read.text`.** Branco sobre verde é proibido (contraste < 3:1 — teste
  `Palette_WhiteTextOnActionGreenIsForbidden`).
* **Contrastes medidos (WCAG 2.1)** — também verificados em teste:

  | Par | Medido | Mínimo exigido |
  |-----|--------|----------------|
  | Tinta × creme de leitura | 15,8 : 1 | 7,0 (AAA) |
  | Texto × verde de ação | 6,9 : 1 | 4,5 (AA) |
  | Texto grande × azul de ação | 5,2 : 1 | 4,5 (AA) |
  | Ícone × face creme | 4,8 : 1 | 3,0 (não texto, 1.4.11) |

* **Cenários por ilha** usam paletas próprias amostradas de PR-PLX-n e PR-Bn (pacote TA-10), registradas como
  tokens `bg.ilhaN.*`. Elas não podem invadir a Zona A.

### 3.3 Paletas-assinatura dos protagonistas (medidas)

| Personagem | Cores (ordem de área) |
|------------|-----------------------|
| Lalá | `#3578D2` `#F7C979` `#6C697E` `#5F6271` |
| Lucas | `#C27B4D` `#D1A86E` `#5D5939` `#839148` `#F6A371` |
| Bia | `#AB69C5` `#FABD29` `#2B1817` `#9F6A48` `#833F30` |
| Tico | `#252834` `#FE8B14` `#F5EB8B` |

A paleta do Lucas é medida nas poses ilustradas (`assets/art/characters/lucas/`), não nas pranchas: em cor e figurino
valem as poses, e as pranchas seguem como referência de pose e movimento (DEC-10, 23/12/2026, PO).

Os demais personagens estão com paleta `Pending` (decisão DEC-03).

## 4. Elenco

Fonte: `ToonCastCatalog` (22 personagens), validado por teste contra o registro de pranchas e contra o
`BossLoreCatalog`. Altura em blocos e tolerância de pulo (*coyote time*) valem para a Fase B.

| Chave | Nome | Papel | Ilha | Altura | Coyote | Voa | Pranchas |
|-------|------|-------|------|--------|--------|-----|----------|
| `lala` | Lalá — arara-azul exploradora | Protagonista | — | 1,5 | 150 ms | sim | PR-ELENCO, PR-RIG-LALA, PR-SPR-ELENCO, PR-G3 |
| `lucas` | Lucas — explorador de chapéu e mochila | Protagonista | — | 1,5 | 120 ms | não | PR-ELENCO, PR-RIG-LUCAS, PR-SPR-ELENCO, PR-G3 |
| `bia` | Bia — leitora de óculos e macacão | Protagonista | — | 1,4 | 120 ms | não | PR-ELENCO, PR-RIG-BIA, PR-SPR-ELENCO, PR-G3 |
| `tico` | Tico — tucano de lenço | Protagonista e anfitrião da Ilha 1 | — | 1,5 | 120 ms | não | PR-ELENCO, PR-RIG-TICO, PR-SPR-ELENCO, PR-G3 |
| `caju_sapo` | Caju Sapo | Anfitrião | 2 | — | — | — | PR-ANF |
| `dona_capivara` | Dona Capivara — sanfoneira | Anfitriã | 3 | — | — | — | PR-ANF |
| `pipoca` | Pipoca — boto-cor-de-rosa | Anfitrião | 4 | — | — | — | PR-ANF |
| `saci` | Saci — contador de adivinhas | Anfitrião | 5 | — | — | — | PR-ANF |
| `boi_estrela` | Boi Estrela — boi-bumbá | Anfitrião | 5 | — | — | — | PR-ANF |
| `beto_betoneira` | Beto Betoneira | Sub-chefe | 1 | — | — | — | PR-CAP, PR-SPR-CAP, PR-C1-INIMIGOS |
| `ze_faisca` | Zé Faísca | Sub-chefe | 2 | — | — | — | PR-CAP, PR-SPR-CAP, PR-C2-INIMIGOS |
| `tio_tedio` | Tio Tédio — o fiscal do psiu | Sub-chefe | 3 | — | — | — | PR-CAP, PR-SPR-CAP, PR-C3-INIMIGOS |
| `nando_nuvem_suja` | Nando Nuvem-Suja | Sub-chefe | 4 | — | — | — | PR-CAP, PR-SPR-CAP |
| `zuzu_zumbido` | Zuzu Zumbido | Sub-chefe | 5 | — | — | — | PR-CAP, PR-SPR-CAP |
| `robo_cofre` | Robô-Cofre | Sub-chefe | 6 | — | — | — | PR-F6B (falta o guia PR-RIG-SUB6) |
| `murilo_muro_alto` | Murilo Muro-Alto | Chefe | 1 | — | — | — | PR-CHF, PR-SPR-CHF |
| `coronel_bento_bauxita` | Coronel Bento Bauxita | Chefe | 2 | — | — | — | PR-CHF, PR-SPR-CHF |
| `condessa_clotilde` | Condessa Clotilde Sem-Ritmo | Chefe | 3 | — | — | — | PR-CHF, PR-SPR-CHF |
| `capitao_escoria` | Capitão Escória | Chefe | 4 | — | — | — | PR-CHF, PR-SPR-CHF |
| `dr_espelho_torto` | Dr. Espelho-Torto | Chefe | 5 | — | — | — | PR-CHF, PR-SPR-CHF |
| `barao_aurelio` | Barão Aurélio Mudo-Ouro | Chefe final | 6 | — | — | — | PR-CHF-FINAL, PR-SPR-CHF-FINAL |
| `cofre_aranha` | Cofre-Aranha Dourado | Chefe final (máquina do Barão) | 6 | — | — | — | PR-CHF-FINAL, PR-SPR-CHF-FINAL |

**Tom dos vilões:** cômicos, nunca assustadores. Eles representam o silêncio, o tédio e a ganância que "apagam" a
leitura; são derrotados por leitura e saem de cena rindo de si mesmos (vinhetas do `BossLoreCatalog`).

## 5. Expressões, olhos e boca

* **Seis expressões canônicas** (`ToonExpression`, alinhadas a `MascotMood`): Neutra, Falando, Feliz, Pensando,
  Encorajando, Celebrando. Toda personagem com fala entrega as seis.
* **Boca por visemas** (socket `mouth`, 8 desenhos): repouso, A, E, I, O, U, M/B/P, F/V — alimentados pelo
  lip-sync existente.
* **Olhos:** pupilas grandes com brilho; piscada a cada 2–6 s, sorteada de forma determinística por semente.
* **Erro nunca é tristeza:** a reação ao erro é "pensando" ou "encorajando", nunca choro, raiva ou susto.

## 6. Princípios de animação

Parâmetros canônicos — implementados em `CartoonMotion` e demonstrados no laboratório `toon_lab_motion`:

| Princípio | Parâmetro | Valor |
|-----------|-----------|-------|
| Achatar e esticar | Esticamento máx. / achatamento máx. | +0,8 / −0,6, **com área preservada** (`x·y = 1`) |
| Animação "em dois" | Desenhos por segundo dos personagens | 12/s (cada desenho fica 5 quadros a 60 qps) |
| Animação "em um" | Intervalos extras em ações rápidas (T2+) | 24/s, quando o asset tiver os intervalos |
| Antecipação | Recuo antes da ação | 12% do curso, no instante 20% |
| Exagero (*overshoot*) | Passa do ponto antes de assentar | 10%, no instante 70% |
| Assentamento elástico | Mola amortecida | 3,2 Hz, amortecimento 7 |
| Arco | Salto/pulo | parábola `4t(1−t)` |
| Mancha de velocidade (*smear*) | Esticamento na direção do movimento | a partir de 900 px/s, até 0,6 |
| Transição de íris | Raio | curva cúbica de entrada e saída, centro configurável |

**Tempos de referência**

| Ação | Duração |
|------|---------|
| Toque em botão (achata e volta) | 80–120 ms |
| Entrada de painel (salta com exagero) | 350 ms |
| Saída de painel | 200 ms |
| Íris (cada sentido) | 600–800 ms |
| Celebração de acerto | 1,0–1,5 s |
| Respiração em repouso (ciclo) | 2–3 s |

Toda amplitude é multiplicada por `ToonRenderProfile.MotionAmplitude` (1,0 normal; **0,35 no modo conforto**).
Nada se move dentro da Zona A enquanto a criança lê.

## 7. Cenários e parallax

* Camadas **L0 (céu) → L5 (primeiro plano)** conforme as pranchas PR-PLX-1…6. O tier define quantas camadas
  são desenhadas: T0 = 2, T1 = 3, T2 = 5, T3 = 6 (camadas fundidas na exportação para os tiers baixos).
* **Perspectiva atmosférica:** quanto mais distante, mais clara e menos saturada a camada.
* Fatores de deslocamento de parallax entre 0,1 (L0) e 1,0 (L5).
* O primeiro plano **nunca** cobre a Zona A nem alvos de toque.
* Kits modulares PR-B1…B6 (32 px) são a base dos mapas de ilha e, na Fase B, das fases de plataforma.

## 8. Efeitos visuais (VFX)

* Fonte: atlas PR-G2 (estrelas, confete, poeira, brilho, onda de cor).
* 6–8 desenhos por efeito; 24/s em T2+, 12/s em T0–T1 (`ToonRenderProfile.EffectsFps`).
* Quantidade limitada pelo tier (64 a 1 500 partículas).
* **Segurança fotossensível:** nenhum elemento pisca mais de 3 vezes por segundo (WCAG 2.3.1); nada de vermelho
  saturado piscante; flashes de tela inteira são proibidos.
* Nenhum efeito passa por cima de texto em leitura.

## 9. Interface (resumo do kit PR-G3)

Aro de madeira com face creme (navegação), botões de ação com aro dourado e face verde ou azul-petróleo, retratos
circulares com aro dourado, bandeja de coletáveis em madeira, contadores em pílula, balões de fala com cauda e
placas de madeira com pregos. Implementação provisória procedural em `ToonUiKit`; especificação completa em
[04 — UX/UI](04_UX_UI_ESPECIFICACAO.md).

## 10. Zona A — invariantes de leitura

1. Fundo `read.background` (`#FBF5E6`), texto `read.text` (`#2B2B2B`), sílabas alternadas `#1E6FD9` / `#C62828`.
2. Fonte Lexend em escala 1,0× — nunca uma fonte "display" em texto que a criança lê.
3. **Sem pós-processamento** (papel, grão, vinheta, luz 2D), sem linha fervendo, sem tremor de tela, sem
   parallax e sem partículas sobre o texto.
4. O texto fica **parado** enquanto está sendo lido; animações de entrada terminam antes da narração começar.
5. Balões que contêm texto usam fundo de leitura (o creme de painel é só para balões sem texto).
6. Alvos de toque de criança com no mínimo 96 px (`ToonUiKit.MinChildTargetPx`).

Testes: `Palette_ReadingInvariantsAreUntouchedAndTokensTraceable` (domínio) e
`ToonPalette_RaylibColorsMirrorDomainTokensAndReadingInvariants` (jogo).

## 11. Fidelidade às pranchas — como medir

| Aspecto | Método | Tolerância |
|---------|--------|------------|
| Cor | Amostragem por mediana 9 × 9 px na prancha e na captura | ΔE (CIEDE2000) ≤ 3 |
| Proporção | Altura em blocos medida na prancha de rigging × captura em 1× | ± 5% |
| Traço | Espessura medida em 1× | ± 0,5 px |
| Silhueta | Sobreposição em preto chapado prancha × captura | Aprovação da DA |
| Timing | Contagem de desenhos por ação × guia de animação (PR-RIG-*) | Exato |

No Lucas, cor e figurino são comparados com as poses de `assets/art/characters/lucas/`, não com a prancha (DEC-10).

Toda captura de evidência usa `--quality` explícito, semente fixa (`--seed 7`) e é anexada ao PR ao lado do recorte
da prancha correspondente.

## 12. Faça / não faça

| Faça | Não faça |
|------|----------|
| Contorno `ui.ink` com espessura proporcional | Preto puro ou contorno fino e uniforme |
| Antecipação antes de toda ação grande | Movimento linear "de robô" |
| Achatar e esticar preservando volume | Escalar só um eixo e "inflar" o personagem |
| Rótulos em `read.text` sobre botões coloridos | Texto branco sobre verde ou amarelo |
| Reação ao erro com humor gentil | Som estridente, "X" vermelho gigante ou personagem triste |
| Uma ação primária (verde) por tela | Várias ações competindo pela mesma cor |
| Movimento fora da Zona A | Qualquer animação no texto durante a leitura |
| Personagens e cenários originais | Pastiche de personagens, cenários ou músicas existentes |
