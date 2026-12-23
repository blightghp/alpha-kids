# 04 — INVENTÁRIO DE ATIVOS VISUAIS MODULARES E ESPECIFICAÇÃO TÉCNICA DE ARTE, 9-SLICE E MALHAS 2D

- **Identificador do Documento:** `AK-ISO-VIS-MESH-004`
- **Versão:** `1.0.0`
- **Data de Emissão:** `2026-12-13`
- **Status:** `APROVADO — BASELINE GATE 0 (2026-12-13)`
- **Escopo Unificado:** *Inventário Modular Completo das 76 Pranchetas (`INVENTARIO_ASSETS_VISUAIS`) + Especificação Técnica de Sprites, 9-Slice, Rigging/Meshes 2D e Orçamento de VRAM (`ESPECIFICACAO_TECNICA_ARTE_MESHES`) + Plano de Lotes e Lote 1 (PoC).*

> **REGRA ARQUITETURAL INEGOCIÁVEL (`REQ-ARC-001`):** É estritamente proibido desenhar cenários, ilhas, personagens, botões, ícones ou molduras utilizando formas geométricas primitivas em código. Todo elemento visual listado neste documento **DEVE** existir como ativo ilustrado real (`.png` / `.webp` empacotado em Texture Atlas + metadados `.json` de `9-slice` ou malha 2D).

---

## PARTE I — ARQUITETURA DE DIRETÓRIOS E TAXONOMIA DE NOMENCLATURA

### 1.1 Estrutura Padronizada e Versionada de Diretórios
Os ativos fonte recortados e curados no repositório residem em `/assets/art/` (versionados e auditados), enquanto os arquivos abertos multicamada em `3×` (`.kra` / `.psd`) residem no repositório separado de *Masters* (`DEC-07`), e os pacotes binários compilados para runtime residem em `/src/AlphaKids.Game/Assets/Packs/`:

```text
/assets/
  /art/
    /ui/
      /frames_9slice/          # Pergaminhos, placas de madeira, molduras com corda, balões Zona A
      /buttons_9slice/         # Botões de ação (verde, azul-petróleo, roxo, laranja, madeira) nos 4 estados
      /buttons_round/          # Botões circulares de ícone (voltar, som, música, pausa, seta)
      /portraits/              # Medalhões circulares ilustrados (Lalá, Lucas, Bia, Tico, Chefes, Cadeado)
      /hud_icons/              # Estrelas, moedas musicais, caju, bala, flor de ipê, cadeados, barras
      /panels_special/         # Baú de prêmio (fechado/abrindo/aberto), widgets do Educador e Configurações
    /maps/
      /world_map/              # Oceano em camadas, nuvens, 6 ilhas diorama isoladas, veleiro, névoa, trilhas
      /island_maps/            # 6 mapas internos de pergaminho + nós de fase + barracas de minijogos bônus
    /environments/
      /wallpapers_parallax/    # 6 ilhas × 4 camadas parallax (L1..L4) + props animados (farol, ondas, coqueiros)
      /minigame_stages/        # Palcos ilustrados e props dedicados dos 15 minijogos de alfabetização
    /characters/
      /lala/rig/               # Peças PNG recortadas com sangria + lala.rig.json (esqueleto, IK, malhas UV, XPBD)
      /lucas/rig/              # Peças PNG recortadas + lucas.rig.json
      /bia/rig/                # Peças PNG recortadas + bia.rig.json
      /tico/rig/               # Peças PNG recortadas + tico.rig.json
      /hosts/                  # Caju Sapo, Dona Capivara, Pipoca, Saci, Boi Estrela (rigs modulares)
      /bosses/                 # 6 Chefes das Ilhas + Cofre-Aranha (rigs modulares)
      /npcs_enemies/           # 5 Sub-chefes + NPCs amigos e capangas das Pranchas C1..C6
    /lexicon/
      /word_cards/             # 52 ilustrações oficiais do léxico (abacaxi..zebra) + moldura de carta
      /stickers/               # 24 figurinhas ilustradas do Caderno da Expedição
      /avatars/                # 8 avatares infantis ilustrados de seleção de perfil
    /tilesets/
      /universal/              # Blocos pedagógicos (LEIA, VOZ, FALA, LUZ, ?), caixotes, placas e 6 checkpoints
      /ilha_01_praia/          # Grade modular 32x32 (Prancha B1)
      /ilha_02_floresta/       # Grade modular 32x32 (Prancha B2)
      /ilha_03_arraial/        # Grade modular 32x32 (Prancha B3)
      /ilha_04_rio/            # Grade modular 32x32 (Prancha B4)
      /ilha_05_folclore/       # Grade modular 32x32 (Prancha B5)
      /ilha_06_torre/          # Grade modular 32x32 (Prancha B6)
    /vfx/
      /particles_bursts/       # Poeira, splash, folhas, sopro sonoro, onda de cor, confete, enguiços (Kit_universal_2)
    /shaders/                  # Shaders GLSL 330 leves (water_scroll, lighthouse_beam, fog_dissipate, foliage_wind)
```

### 1.2 Convenção Estrita de Nomenclatura (Regex Auditável)
Todo arquivo em `/assets/art/` deve obedecer à gramática em `snake_case` ASCII minúsculo:
```text
^([a-z0-9]+)_([a-z0-9_]+?)(?:__(idle|hover|pressed|disabled|locked|active|open|closed|f[0-9]{2}))?\.png$
```
- **Prefixos obrigatórios de domínio:**
  - `ui_` (interface, `9-slice`, ícones, HUD)
  - `map_` (mapa-múndi e mapas internos das ilhas)
  - `env_` (camadas parallax e cenários)
  - `mg_` (tabuleiros e peças específicas dos 15 minijogos)
  - `chr_` (peças de rigging/expressão de personagens: `chr_lala_wing_upper_r.png`)
  - `lex_` (52 figuras de palavras, 24 figurinhas e 8 avatares)
  - `til_` (tiles 32×32, props de plataforma e checkpoints)
  - `vfx_` (partículas, brilhos e explosões cômicas)

---

## PARTE II — DESCONSTRUÇÃO COMPLETA DAS 76 PRANCHETAS EM BIBLIOTECA MODULAR

### 2.1 Kit Universal de UI e Componentes 9-Slice
**Pranchetas de origem:** `Kit_universal_3.jpg`, `NOVO MODELO REPAGINADO - TELA DE MAPA DAS ILHAS (MUNDOS).jpeg`, `PAINEL DE CONFIGURAÇÕES.jpeg`, `PAINEL DO EDUCADOR (*.jpeg)`, `TELA DE PRÊMIO DO BAÚ.jpeg`.

| ID do Ativo | Arquivo em `/assets/art/ui/` | Tipo | Especificação Modular / Margens `9-Slice` (`L, T, R, B` em px @1×) |
| :--- | :--- | :---: | :--- |
| `UI-FRM-01` | `frames_9slice/ui_frame_parchment_rope.png` | `9-Slice` | Painel inferior/modal de pergaminho com moldura de madeira e nós de corda nos cantos (`44, 36, 44, 36`) + adornos laterais de folhas separados (`ui_deco_corner_leaves_l/r.png`). |
| `UI-FRM-02` | `frames_9slice/ui_frame_wood_topbar_hud.png` | `9-Slice` | Placa horizontal de perfil/topo em pergaminho rasgado + madeira (`28, 18, 28, 18`). |
| `UI-FRM-03` | `frames_9slice/ui_plaque_island_wood__unlocked.png` | `9-Slice` | Placa rústica de madeira das ilhas com cipós nos cantos (`26, 20, 26, 20`). Variantes: `__active` (moldura dourada + bandeirolas/flores) e `__locked` (madeira acinzentada). |
| `UI-FRM-04` | `frames_9slice/ui_frame_reading_zone_a.png` | `9-Slice` | Moldura de madeira polida com miolo uniforme `#FBF5E6` para instruções e cartas de leitura (`24, 24, 24, 24`). |
| `UI-FRM-05` | `frames_9slice/ui_balloon_speech_body.png` | `9-Slice` | Corpo creme orgânico do balão de fala (`28, 26, 28, 26`) + ponteira modular separada `ui_balloon_speech_tail.png` rotacionável na direção do personagem. |
| `UI-FRM-06` | `frames_9slice/ui_pill_counter_slot.png` | `9-Slice` | Cápsula creme com borda de madeira para contadores de estrelas, notas e figurinhas (`22, 16, 22, 16`). |
| `UI-BTN-01..05` | `buttons_9slice/ui_btn_{green,blue,purple,orange,cream}__{idle,hover,pressed,disabled}.png` | `9-Slice` | 5 famílias cromáticas × 4 estados táteis = **20 texturas `9-slice`** (`26, 20, 26, 24`) com chanfro de madeira/ouro fiel ao topo e rodapé da prancha do Mapa das Ilhas (`Explorar Ilha!`, `Álbum`, `Educador`, `Ajustes`, `Trocar Perfil`). |
| `UI-RND-01..06` | `buttons_round/ui_btn_round_{back,next,up_green,music_teal,pause,speaker}__{idle,hover,pressed}.png` | `Sprite` | 6 botões circulares esculpidos (`Kit_universal_3.jpg` linha inferior) em `96×96 px @1×` (`192×192 px @2×`). |
| `UI-PRT-01..11` | `portraits/ui_portrait_{lala,lucas,bia,tico,caju,capivara,pipoca,saci,chefes,locked}.png` | `Sprite` | Aros circulares dourados/madeira (`144×144 px @1×`) + busto ilustrado interno (com boca articulável nos medalhões falantes de rodapé!). |
| `UI-HUD-01..12` | `hud_icons/ui_icon_{star_gold,star_empty,coin_note,sticker_cards,padlock,arrow_active_down,caju,candy,ipe_flower,progress_track,progress_fill_orange,progress_fill_green}.png` | `Sprite / 9-Slice` | Ícones isolados e trilhas de barra de progresso das placas das ilhas e barra de energia da merenda. |
| `UI-CHS-01..03` | `panels_special/ui_treasure_chest__{closed,cracking,open_glow}.png` | `Sprite + Rig` | Baú de tesouro ilustrado da `TELA DE PRÊMIO DO BAÚ.jpeg` com tampa articulada e raios dourados aditivos. |

### 2.2 Mapa das Ilhas (Mundos) e 6 Mapas Internos de Fases
**Pranchetas de origem:** `NOVO MODELO REPAGINADO - TELA DE MAPA DAS ILHAS (MUNDOS).jpeg` e `NOVO MODELO REPAGINADO - MAPA INTERNO DA ILHA 1..6 COM FASES NO MINIGAME INCLUSAS.jpeg`.

1. **Mapa-Múndi (`world_map/`):**
   - **Fundo Oceânico em 3 Subcamadas:** `map_ocean_sky_horizon.png` (céu azul claro, sol suave à direita e cúmulos pintados), `map_ocean_water_base.png` (mar turquesa com profundidade costeira e reflexos solares animáveis por shader UV), `map_ocean_reef_foreground.png` (corais, algas e pedras submersas nos cantos inferiores).
   - **6 Ilhas Diorama Isoladas com Transparência e Espuma Costeira:**
     - `map_island_01_praia.png` + sub-props animados (`map_isl01_palm_crowns.png`, `map_isl01_parasol.png`, `map_isl01_pier_foam.png`);
     - `map_island_02_floresta.png` + sub-prop animado (`map_isl02_waterfall_strip.png`, vitórias-régias);
     - `map_island_03_arraial.png` + sub-props animados (`map_isl03_bonfire_f01..f04.png`, `map_isl03_bunting_flags.png`, `map_isl03_lanterns.png`);
     - `map_island_04_rio.png` + sub-props animados (`map_isl04_river_cascade.png`, ipês-rosa);
     - `map_island_05_folclore.png` + sub-props animados (`map_isl05_waterwheel_rot.png`, bambuzal, ipê-amarelo);
     - `map_island_06_torre_secreta.png` (revelada após libertar as 5 ilhas).
   - **Elementos Vivos de Navegação:** `map_sailboat_player.png` (veleiro navegando pelas trilhas pontilhadas `map_trail_dash_dot.png`), `map_fish_silhouette_01..03.png`, e `map_fog_bank_cloud_01..03.png` (bancos de névoa cinzenta ilustrados dissipados por shader radial quando a Lalá sobrevoa com o mapa/bússola!).
2. **6 Mapas Internos (`island_maps/ilha_01..06/`):**
   - Pergaminho ilustrado panorâmico de cada ilha (`map_int_ilha01_board.png` .. `map_int_ilha06_board.png`) **limpo de nós e textos** (para que estados, estrelas e textos venham dos componentes dinâmicos sem duplicação!);
   - Medalhões de nós de fase: `map_node_green__{locked,open,completed}.png`, `map_node_gold_bonus.png`, `map_node_boss_gate_ilha01..06.png`, bolinhas de trilha `map_step_pebble.png`;
   - Mini-dioramas clicáveis dos 3 Minijogos Bônus na orla/base do mapa (ex. Ilha 1: `map_bonus_pesca_conchinhas.png`, `map_bonus_catador_cocos.png`, `map_bonus_castelo_areia.png` + placa `MINIJOGOS BÔNUS`).

### 2.3 Wallpapers Animados em 4 Camadas Parallax (6 Ilhas)
**Pranchetas de origem:** `PRANCHA DE PAISAGEM - WALLPAPER ANIMADO (TELA INICIAL) - MODELO ILHA 1..6.jpeg` e `parallax_ilha1..6.jpg`.
Para cada ilha `N ∈ {1..6}`, extração obrigatória com *inpainting* de oclusão em **4 PNGs horizontais independentes** (`1440×810 px @1×` / `2880×1620 px @2×` para permitir deslocamento horizontal de parallax `±80 px` sem revelar borda vazia!):
- `env_isl0N_L1_sky_horizon.png` (céu, pôr-do-sol/lua, horizonte marítimo/florestal);
- `env_isl0N_L2_midfar_landmarks.png` (promontório do farol, barcos distantes / copa das samaúmas / colinas) + sprite separado do feixe `env_isl01_lighthouse_beam_cone.png`;
- `env_isl0N_L3_midground_shore.png` (píer de madeira, arrebentação das ondas com máscara UV `env_isl01_wave_foam_strip.png`, bote na areia);
- `env_isl0N_L4_foreground_frame.png` (troncos e copas de coqueiros articuláveis por *vertex wind* / malha leve, placa de madeira do anfitrião, conchas, caranguejo animado `env_isl01_crab_idle_f01..04.png` e sprites de notas/vogais luminosas `vfx_floating_note_01..04.png`).

### 2.4 Elenco Completo — Deconstrução para Rigging 2D e Malhas Deformáveis
**Pranchetas de origem:** `guia_animacao_lala.jpg`, `guia_animacao_lucas.jpg`, `guia_animacao_bia.jpg`, `guia_animacao_tico.jpg`, `sprites_e_rigging_personagens_jogaveis.jpg`, `anfitrioes_das_ilhas.jpg`, `chefes.jpg`, `capangas.jpg`, `chefe_final.jpg`, `Pranchas C1..C6`.

**Exceção do Lucas (DEC-10, 23/12/2026):** cor e figurino seguem as poses de `assets/art/characters/lucas/`; `guia_animacao_lucas.jpg` vale para pose e movimento.

#### A. Lalá (Arara-Azul — Protagonista e Guia de Tutoria) — `/assets/art/characters/lala/rig/`
1. **Peças Estruturais com Sangria de Junta (`18 PNGs`):**
   - `chr_lala_tail_fan.png` (malha deformável de 18 vértices para compensação de peso no ar);
   - `chr_lala_wing_back_upper.png`, `chr_lala_wing_back_fore.png`, `chr_lala_wing_back_hand_feathers.png`;
   - `chr_lala_leg_r.png`, `chr_lala_foot_claws_r.png`;
   - `chr_lala_torso_belly.png` (malha deformável de 32 vértices para *squash & stretch* respiratório e pouso);
   - `chr_lala_leg_l.png`, `chr_lala_foot_claws_l.png`, **`chr_lala_anklet_compass_closed.png`** (*socket* não-espelhável sempre preso ao tornozelo esquerdo conforme `guia_animacao_lala.jpg`!);
   - `chr_lala_head_base.png` (sem olhos e sem bico);
   - `chr_lala_crest_tuft_01.png`, `02.png`, `03.png` (3 penas independentes controladas por cadeia **XPBD** reativa à velocidade);
   - `chr_lala_wing_front_upper.png`, `chr_lala_wing_front_fore.png`, `chr_lala_wing_front_point_hand.png` (cadeia **2-Bone IK** para apontar sílabas na tutoria e variante de penas abertas de voo!).
2. **Bancos de Expressão Facial e Visemas em Tempo Real (`14 PNGs`):**
   - **6 Pares Olhos + Sobrancelhas:** `chr_lala_eyes__{neutral,blink,victory_stars,gentle_doubt,encouraging,startled}.png`;
   - **8 Estados de Bico / Boca (Lip-Sync):** `chr_lala_beak__{closed,open_slight_e,open_mid_a,open_wide_o,narrow_u,smile_closed,victory_laugh,startled_gasp}.png` (ou bico superior `beak_upper.png` + mandíbula inferior articulada `beak_lower.png` + interior/língua `beak_mouth_inside.png`).
3. **Adereços Narrativos de Socket (`4 PNGs`):**
   - `chr_lala_prop_compass_open_glow.png` (Dúvida Gentil / Mapa), `chr_lala_prop_mini_map_glow.png` (dissipação de névoa no Mapa-Múndi), `chr_lala_perch_wood_sign.png`, `chr_lala_perch_tropical_branch.png`.

#### B. Lucas (Explorador), Bia (Contadora) e Tico Tucano — `/assets/art/characters/{lucas,bia,tico}/rig/`
- **Lucas (`16 peças base + 6 olhos + 6 bocas`):** Chapéu de explorador com faixa e contas coloridas (`hat_straw.png` com leve inércia secundária no pulo!), cabeça, 6 olhos, 6 bocas de lip-sync, mochila com saco de dormir enrolado (`backpack.png`), tronco de camisa salmão e colete verde-oliva, braço/antebraço/mão E e D (2-Bone IK), quadril com bermuda oliva, coxa/canela/bota marrom de cadarço laranja (com meia listrada) E e D, adereço lupa (`prop_magnifying_glass.png`).
- **Bia (`17 peças base + 6 olhos + 6 bocas`):** Dois coques afro fofinhos separados (`hair_puff_l.png`, `hair_puff_r.png` com mola XPBD suave!), lápis amarelo na orelha/cabelo, óculos redondos translúcidos (`glasses.png`), cabeça, 6 olhos, 6 bocas, tronco de macacão amarelo + blusa lilás, braços E/D, pernas E/D, adereço **Caderno-Semente** com brotinho verde (`prop_seed_notebook.png`).
- **Tico Tucano (`14 peças base + 6 olhos`):** Bico superior laranja vibrante (`beak_upper.png`) + mandíbula inferior (`beak_lower.png` articulada pelo envelope `lipSyncEnvelope60Hz`!), cabeça, 6 olhos, chapéu de palha praiano opcional, lenço azul de pescoço com 2 pontas XPBD (`scarf_knot.png`, `scarf_tail_a/b.png`), tronco preto/papo amarelo, asas E/D, cauda e patas.

#### C. Anfitriões das Ilhas, Chefes e Sub-Chefes
- **5 Anfitriões (`anfitrioes_das_ilhas.jpg` — Rigs de Diálogo & Celebração, `8–12 peças` cada):**
  1. `chr_caju_sapo` (Ilha 2 — papo inflável em malha UV, braços expressivos, colar de cipó);
  2. `chr_dona_capivara` (Ilha 3 — chapéu de couro/palha nordestino, lenço chita, **sanfona de 8 baixos em malha deformável horizontal** `accordion_bellows_mesh.png` que abre e fecha no compasso do forró!);
  3. `chr_pipoca_boto` (Ilha 4 — boina de folha de vitória-régia, nadadeiras, cauda em malha S-curve + splash);
  4. `chr_saci` (Ilha 5 — carapuça vermelha com ponta XPBD, tronco, braços, redemoinho translúcido);
  5. `chr_boi_estrela` (Ilha 5 — manto bordado de Parintins com fitas coloridas XPBD, estrela luminosa na testa, cabeça articulada).
- **6 Chefes + 5 Sub-Chefes (`chefes.jpg`, `capangas.jpg`, `chefe_final.jpg`):**
  - Rigs modulares de apresentação/confronto cômico (zero violência): `Murilo Muro-Alto`, `Coronel Bento Bauxita`, `Condessa Clotilde Sem-Ritmo`, `Capitão Escória`, `Dr. Espelho-Torto`, `Barão Aurélio Mudo-Ouro` + `Cofre-Aranha Dourado`, e os 5 sub-chefes (`Beto Betoneira`, `Zé Faísca`, `Tio Tédio`, `Nando Nuvem-Suja`, `Zuzu Zumbido`).

### 2.5 Cartas do Léxico, Figurinhas e Kits dos 15 Minijogos
1. **52 Ilustrações Oficiais de Palavras (`ArtKeys.Words` -> `/assets/art/lexicon/word_cards/`):**
   - `lex_word_abacaxi.png` até `lex_word_zebra.png` (`256×256 px @1×` / `512×512 px @2×` em estilo cartoon limpo idêntico às pranchas, fundo transparente para aplicação sobre medalhões e cartas `9-slice`).
2. **24 Figurinhas Colecionáveis (`StickerCatalog.All` -> `/assets/art/lexicon/stickers/`):**
   - `lex_fig_arara_azul.png` até `lex_fig_pao_de_queijo.png` (`320×380 px @1×` com moldura recortada estilo figurinha de álbum, versão colorida e shader/máscara silhueta bloqueada).
3. **8 Avatares de Perfil (`/assets/art/lexicon/avatars/`):** `lex_avatar_{arara,tucano,onca,boto,mico,tatu,capivara,jabuti}.png`.
4. **Kits Cênicos dos 15 Minijogos (`/assets/art/environments/minigame_stages/`):**
   - Sprites ilustrados substituindo 100% do desenho geométrico dos 15 tabuleiros: livro aberto encantado em madeira/papel (`mg_livro_open_book.png`), ponte pênsil de madeira e tábuas de sílabas (`mg_ponte_*`), bancada de bronze/madeira da oficina de sons (`mg_fabrica_*`), locomotiva e vagões coloridos (`mg_trem_*`), lagoa e peixes ilustrados (`mg_pescaria_*`), cajueiro e frutas (`mg_pomar_*`), balões ilustrados (`mg_baloes_*`), conchas na areia (`mg_lagoa_conchas_*`), bandeja de areia do mar (`mg_areia_*`), zabumba/tambor bordado (`mg_boibumba_*`), escada de madeira (`mg_escada_*`), vitórias-régias do sapo (`mg_rimas_*`) e pergaminho de charadas (`mg_saci_*`).

### 2.6 Kits Modulares 32×32 das Fases de Plataforma e VFX (Preparação Lote 6)
- **Pranchetas `Prancha B1..B6`, `Kit_universal_1.jpg`, `Kit_universal_2.jpg`, `FASE 1-A..6-C`:**
  - *Autotiles* 32×32 (`64×64 px @2×`) de solo, borda de grama/areia/pedra/madeira/engrenagem, rampas 45°/26°, andaimes e plataformas móveis;
  - 6 Checkpoints temáticos animados (`til_chk_01_jangada`, `02_vitoria_regia`, `03_mastro_junino`, `04_boia_sino`, `05_poste_bambu`, `06_vaso_ipe`);
  - Coletáveis e Blocos Pedagógicos (`til_col_{caju,bala,flor_ipe,estrela,moeda_nota,caderno}`, `til_blk_{interrogacao,madeira,caixote,placa,leia,voz,fala,luz}`);
  - 15 *Flipbooks* de VFX (`Kit_universal_2.jpg`: poeira de pouso, splash d'água, folhas, sopro sonoro, halo dourado, onda arco-íris de cor, confete, bolhas, explosão de estrelas/vogais, poça cinza/roxa, balão `SHHH!`, fumaça roxa e mola/engrenagens cômicas).

---

## PARTE III — ESPECIFICAÇÕES TÉCNICAS POR CLASSE DE ATIVO E ORÇAMENTO DE VRAM

### 3.1 Matriz de Resolução, Formato, Sangria, Pivô e Malha 2D

| Classe de Ativo | Resolução de Autoria (`@2×` Ultra) | Resolução Base Nativa (`@1×` Médio/Alto) | Resolução Eco (`@0.5×` Low) | Formato Fonte & Compressão Runtime | Margem de Sangria / Padding | Especificação de Pivô / Malha |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **Camadas Parallax (`L1..L4`)** | `2880 × 1620 px` | `1440 × 810 px` | `720 × 405 px` | Fonte: `PNG RGBA8` (ou `RGB` em `L1`); Runtime: `BC7 DDS` (`MÉDIO+`) / `PNG 0.5×` (`LOW`) | `8 px` extrusão nas bordas do atlas | Pivô `(0.5, 0.5)`; quad simples ou tira subdividida `16×2` para ondas/vento |
| **Ilhas do Mapa e Palcos** | Até `1024 × 1024 px` por ilha | Até `512 × 512 px` por ilha | `256 × 256 px` | Fonte: `PNG RGBA8` transparente; Runtime: Atlas `BC7` / `RGBA8` pré-multiplicado | `4 px` Voronoi bleed + `4 px` extrude padding | Pivô na base visual da ilha `(0.5, 0.78)` |
| **UI 9-Slice e Botões** | Desenhados a `@2×` | Escala `1.0×` nítida | Mantém **`1.0×`** na UI de leitura (nunca borra texto!) | Fonte: `PNG RGBA8`; Runtime: Atlas UI **sem compressão com perdas (`RGBA8` puro)** | `4 px` padding entre slices; **zero** sobreposição de `NPatch` | `NPatchInfo { left, top, right, bottom, NPATCH_NINE_PATCH }` |
| **Peças de Rigging / Personagens** | Escala `@2×` (`~384 px` altura protagonista) | Escala `@1×` (`~192 px` em tutoria / `48–64 px` em fase) | Escala `@0.5×` atlas (`0` deformação de malha = sprites rígidos articulados) | Fonte: `PNG RGBA8`; Runtime: Atlas `RGBA8` pré-multiplicado (zero artefato de bloco em traço fino!) | **Sangria circular obrigatória de `16–24 px` (@2×)** além do corte da junta + `4 px` Voronoi bleed | Pivô exato no centro anatômico de rotação da junta; malha Delaunay `<= 220` vértices no personagem completo |
| **Cartas do Léxico / Figurinhas** | `512 × 512 px` | `256 × 256 px` | `128 × 128 px` | Fonte: `PNG RGBA8`; Runtime: Atlas `BC7` sob demanda por sessão | `4 px` Voronoi bleed | Pivô central `(0.5, 0.5)` |
| **Tilesets 32×32 e VFX** | `64 × 64 px` por tile | `32 × 32 px` por tile | `32 × 32 px` (mantém colisão 1:1!) | Fonte: `PNG RGBA8`; Runtime: Atlas `RGBA8` com extrusão de `2 px` por tile contra *tile-seam bleeding* | `2 px` *edge extrusion* em cada célula de 32×32 | Pivô canto superior esquerdo `(0, 0)` da grade |

### 3.2 Regras Geométricas para Peças de Rigging e Malhas Deformáveis 2D
1. **Regra do Semicírculo de Junta (*Joint Overlap Bleed*):** Ao separar um braço/asa em `upper` e `fore`, a extremidade oculta de cada peça **NÃO DEVE** terminar em corte reto; deve prolongar-se em semicírculo pintado com raio igual à metade da largura do membro (`r = largura / 2`, tipicamente `12..24 px @2×`) centrado exatamente no ponto pivô `(pivotX, pivotY)`. Assim, quando o solver **2-Bone IK** dobrar o cotovelo até `115°`, o contorno externo permanece contínuo sem abrir "dentes" transparentes.
2. **Densidade Escalonada de Malha Deformável (`REQ-PERF-002`):**
   - `MUITO ALTO`: Malha completa (`<= 220` vértices, `<= 340` triângulos para protagonistas; `8` sub-passos XPBD);
   - `ALTO`: Malha média (`<= 120` vértices, `<= 180` triângulos; `6` sub-passos XPBD);
   - `MÉDIO` (Baseline **8 GB RAM / iGPU**): Malha enxuta apenas em tronco/cauda/sanfona (`<= 48` vértices; membros rígidos com sangria semicircular + `4` sub-passos XPBD);
   - `LOW`: `0` deformação de malha por vértice (1 quad texturizado por osso + curva harmônica pré-assada no topete).

### 3.3 Orçamento Estrito de VRAM (Comprovação para GPU Integrada 8 GB RAM)
Regra de **Residência Única de Cena/Bioma** (*Single-Scene Atlas Residency*): nunca carregamos as 6 ilhas simultaneamente na GPU; apenas `Atlas UI Global` + `Atlas Elenco Ativo` + `Atlas da Cena/Ilha Atual`.

| Conjunto Residente Simultâneo na GPU | Páginas Atlas `@1×` (`2048×2048`) | VRAM em `MÉDIO` (`@1×`, UI/Char `RGBA8` + Cenário `BC7 4:1`) | VRAM em `LOW` (`@0.5×` Cenário/Char + UI `@1×`) | VRAM em `MUITO ALTO` (`@2×` `4096×4096` + Anel Preload) |
| :--- | :---: | :---: | :---: | :---: |
| **1. UI Universal & HUD 9-Slice** | `1 × 2048²` | `16,0 MB` (`RGBA8` puro) | `16,0 MB` (UI sempre nítida!) | `64,0 MB` |
| **2. Protagonista(s) Ativo(s) (Lalá + Guia/Chefe)** | `1 × 2048²` | `16,0 MB` (`RGBA8` c/ mipmaps) | `4,0 MB` (`1024²`) | `64,0 MB` |
| **3. Cenário Ativo (Mapa-Múndi OU 1 Ilha Parallax + Palco)** | `3 × 2048²` | `12,0 MB` (`BC7` = `4 MB/pág`) | `12,0 MB` (`RGBA8` `1024²`) | `48,0 MB` (`BC7` `@2×`) |
| **4. Cartas da Sessão + VFX + Fontes SDF/Lexend + Framebuffers** | `2 × 2048²` + RTs | `28,0 MB` | `16,0 MB` | `110,0 MB` (+ Preload Ring `128 MB`) |
| **TOTAL MÁXIMO DE VRAM ATIVA** | — | **`72,0 MB`** *(Teto ISO: `128 MB` — **43% de folga!**)* | **`48,0 MB`** *(Teto ISO: `64 MB`)* | **`414,0 MB`** *(Teto ISO: `512 MB`)* |

---

## PARTE IV — PLANO DE EXECUÇÃO EM LOTES E ESPECIFICAÇÃO DO LOTE 1 (PROVA DE CONCEITO)

### 4.1 Sequência de Lotes Modulares da Macroetapa 1
- **Lote 1 (Prova de Conceito Bloqueante):** *Tela de Mapa das Ilhas (Mundos)* — 100% fiel à prancha `NOVO MODELO REPAGINADO - TELA DE MAPA DAS ILHAS (MUNDOS).jpeg`.
- **Lote 2:** Kit Universal Completo de UI (`9-slice`), Seleção de Perfil, Baú de Prêmio, Configurações e Painel do Educador.
- **Lote 3:** Rigs e Malhas 2D Completos dos 4 Protagonistas (`Lalá`, `Lucas`, `Bia`, `Tico`) + 5 Anfitriões + 6 Chefes.
- **Lote 4:** 6 Wallpapers Animados em 4 Camadas Parallax (`SplashScene`) + 6 Mapas Internos de Fases (`IslandMapScene`).
- **Lote 5:** 52 Cartas do Léxico + 24 Figurinhas + Palcos Ilustrados dos 15 Minijogos de Alfabetização.
- **Lote 6:** Kits Modulares 32×32 das 6 Ilhas (`Pranchas B1..B6` + `C1..C6` + `Kit_universal_1..2`) para as Fases de Plataforma.

### 4.2 Especificação Exata do LOTE 1 — Prova de Conceito Visual (*Tela de Mapa das Ilhas*)
Objetivo do Lote 1: Reconstruir a tela `WorldMapScene` com **zero formas geométricas primitivas em código**, utilizando exatamente o conjunto mínimo fechado de **38 ativos reais** abaixo, atingindo **100% de fidelidade visual à prancha de referência** a **60 FPS cravados**:

#### Grupo L1-A — Cenário Oceânico e 5 Ilhas Diorama (`/assets/art/maps/world_map/` — 14 arquivos)
1. `map_ocean_sky_horizon.png` (`2560×560 @2×` — céu diurno pintado, sol quente à direita e nuvens volumosas suaves)
2. `map_ocean_water_body.png` (`2560×1120 @2×` — mar azul/turquesa com gradação costeira + máscara `map_ocean_caustics_tile.png` `512×512` em loop UV suave)
3. `map_ocean_reef_corners.png` (`2560×420 @2×` — recifes de corais, algas e peixinhos submersos nos cantos inferiores esquerdo e direito)
4. `map_island_01_praia.png` (`680×560 @2×` — ilha de areia dourada, 3 coqueiros, guarda-sol amarelo/laranja, esteiras, conchas e píer de madeira)
5. `map_island_02_floresta.png` (`640×540 @2×` — copa densa de samaúmas, cachoeira central e lagoa com vitórias-régias)
6. `map_island_03_arraial.png` (`680×580 @2×` — casario colonial, mastros com bandeirolas e lanternas, barraca vermelha/branca e fogueira central)
7. `map_isl03_bonfire_flipbook.png` (`4 frames × 128×128 @2×` — chama viva + fagulhas quentes no centro do Arraial)
8. `map_island_04_rio.png` (`640×540 @2×` — palafitas de madeira, duas pontes arqueadas, ipês-rosa floridos e queda-d'água)
9. `map_island_05_folclore.png` (`680×560 @2×` — casinha de fazenda colonial, cercas de madeira, roda-d'água `map_isl05_waterwheel.png` separada para rotação contínua, ipê-amarelo e bambuzal)
10. `map_sailboat_wooden.png` (`192×210 @2×` — veleiro de madeira com vela triangular creme balançando sobre a rota)
11. `map_trail_dash_segment.png` (`48×16 @2×` — traço branco pintado curvo repetido ao longo das rotas marítimas entre ilhas)
12. `map_fish_ambient_sheet.png` (`3 variantes × 64×36 @2×` — silhuetas sutis de peixes nadando sob a água)
13. `map_fog_bank_gray.png` (`720×580 @2×` — banco de névoa cinzenta pictórica cobrindo ilhas bloqueadas, acoplado ao shader `fog_dissipate.fs` quando desbloqueadas)

#### Grupo L1-B — Placas das Ilhas, Molduras HUD 9-Slice e Botões (`/assets/art/ui/` — 19 arquivos)
14. `frames_9slice/ui_frame_wood_topbar_hud.png` (placa de pergaminho superior esquerda do perfil: `"Lucas — Construtor de Sílabas"`)
15. `portraits/ui_portrait_lucas_medallion.png` (`156×156 @2×` — retrato circular em moldura de madeira do perfil ativo + `ui_portrait_bia_medallion.png` + `ui_portrait_lala_hud_ring.png` `260×260 @2×` para o rodapé!)
16. `hud_icons/ui_icon_star_gold.png` (`64×64 @2×`) e `hud_icons/ui_icon_sticker_cards.png` (`68×68 @2×`)
17. `buttons_9slice/ui_btn_orange__idle.png` (+ `__hover`, `__pressed`) + ícone `ui_icon_album_mini.png` (botão `Álbum`)
18. `buttons_9slice/ui_btn_purple__idle.png` (+ `__hover`, `__pressed`) (botão `Educador`)
19. `buttons_9slice/ui_btn_blue__idle.png` (+ `__hover`, `__pressed`) (botões `Ajustes` e pílula `Voz: ON`)
20. `buttons_9slice/ui_btn_cream__idle.png` (+ `__hover`, `__pressed`) (botão `Trocar Perfil` e pílula `0% domínio`)
21. `buttons_9slice/ui_btn_green_cta__idle.png` (+ `__hover`, `__pressed`) (botão principal `Explorar Ilha!`)
22. `buttons_round/ui_btn_round_speaker_orange__idle.png` (+ `__hover`, `__pressed`) (botão circular laranja de áudio sobreposto ao aro da Lalá no rodapé!)
23. `frames_9slice/ui_plaque_island_wood__unlocked.png` (placas `1. Praia das Vogais` e `2. Floresta Amazônica` com cipós)
24. `frames_9slice/ui_plaque_island_wood__active.png` + `hud_icons/ui_arrow_active_gold_down.png` (placa destacada `3. Arraial Junino` com bandeirolas, flores e seta dourada pulsante!)
25. `frames_9slice/ui_plaque_island_wood__locked.png` + `hud_icons/ui_icon_padlock_stone.png` (placas `Rio dos Botos — Abre no Nível 4` e `Sítio do Folclore — Abre no Nível 5`)
26. `hud_icons/ui_progress_bar_track.png` + `ui_progress_fill_orange.png` + `ui_progress_fill_green.png` + `ui_icon_star_silver.png`
27. `frames_9slice/ui_frame_parchment_rope.png` + `ui_deco_corner_leaves_l.png` + `ui_deco_corner_leaves_r.png` (painel grande inferior de pergaminho com cordas e folhagens tropicais laterais!)

#### Grupo L1-C — Rig Texturizado da Lalá no Medalhão e Voo de Mapa + Shaders (`5 ativos compostos`)
28. `characters/lala/rig/` (`lala_portrait_bust.rig.json` + peças PNG recortadas de cabeça, topete XPBD, colar/bússola, asa apontando, olhos expressivos e bico articulado por `lipSyncEnvelope60Hz` dentro do aro de madeira do rodapé + variante `lala_worldmap_flyer.rig.json` sobrevoando com mapa/bússola ao desbloquear ilha!).
29. Shaders GLSL 330 leves (`shaders/water_caustics_uv.fs` e `shaders/fog_dissipate_radial.fs`), ambos com fallback `100%` fiel por textura estática/alpha fade no perfil `LOW`.

### 4.3 Critério de Homologação do Lote 1
A PoC do Lote 1 só será considerada aprovada quando a captura de tela em `1280×720` e `1920×1080` da nova `WorldMapScene`, colocada lado a lado com `NOVO MODELO REPAGINADO - TELA DE MAPA DAS ILHAS (MUNDOS).jpeg`, apresentar **mesma qualidade pictórica de madeira, corda, oceano, ilhas e tipografia**, rodando a **60 FPS cravados (`0 B/frame` GC, `< 65 MB` VRAM)** e reproduzindo as boas-vindas pré-gravadas da Lalá com *lip-sync* sincronizado e cliques reais de madeira!
