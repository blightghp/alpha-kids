# 04 — Especificação de UX/UI Toon 2D

> **Donos:** PO (A) e Direção de Arte (R), com consulta à Pedagogia · **Kit de referência:** PR-G3
> · **Código:** `src/AlphaKids.Game/Toon/ToonUiKit.cs`, laboratório `--scene toon_lab`

## 1. Público e princípios

**Quem usa:** crianças de 5 a 10 anos com dificuldades de leitura (muitas com dislexia), sozinhas ou acompanhadas;
famílias e educadores nas áreas adultas.

| # | Princípio | Como se traduz na tela |
|---|-----------|------------------------|
| U1 | **Navegar sem precisar ler** | Todo botão de criança tem ícone + cor semântica + voz ao tocar; nenhum caminho depende de ler um rótulo |
| U2 | **Uma ação principal por tela** | No máximo um botão verde; o resto é madeira (navegação) ou azul-petróleo (apoio) |
| U3 | **Alvos grandes e espaçados** | ≥ 96 px de área de toque, ≥ 24 px entre alvos |
| U4 | **Sem pressa** | Nenhum cronômetro, nada que "foge" ou expira em atividade de leitura |
| U5 | **Resposta imediata** | Todo toque reage em ≤ 100 ms (som + achatamento do botão) |
| U6 | **Erro gentil** | O erro é tratado com humor e incentivo; nunca com punição, som agressivo ou perda de progresso |
| U7 | **Previsibilidade** | Voltar sempre no canto superior esquerdo; ação principal sempre embaixo à direita ou no centro |
| U8 | **Leitura em repouso** | Zona A estática ([01 §10](01_BIBLIA_DE_ARTE_TOON2D.md#10-zona-a--invariantes-de-leitura)) |
| U9 | **Conforto opcional** | Modo conforto disponível nas configurações e lembrado por perfil |

## 2. Inventário de telas e tratamento Toon

### 2.1 Cenas de produto (16)

| # | Cena | Para quem | Tratamento Toon | Pranchas | Pacote |
|---|------|-----------|-----------------|----------|--------|
| 1 | `SplashScene` — tela inicial | Criança | Palco de madeira com cortina; logotipo pintado; elenco em idle; abertura em íris; botão verde "Jogar" grande; engrenagem (adulto) discreta | PR-ELENCO, PR-G3 | TA-07 |
| 2 | `LegalTermsScene` — termos | Adulto | Placa de madeira sóbria, texto Lexend, sem animação de fundo | PR-G3 | TA-09 |
| 3 | `WelcomeOnboardingScene` — boas-vindas | Criança | Lalá apresenta o arquipélago em 3 cartões; balão narrado; avanço por seta dourada | PR-ELENCO, PR-G3 | TA-09 |
| 4 | `CreateProfileScene` — criar perfil | Criança + adulto | Escolha de companheiro em retratos circulares; nome digitado pelo adulto | PR-G3 | TA-09 |
| 5 | `ProfileSelectScene` — escolher perfil | Criança | Retratos com aro dourado; perfil bloqueado com cadeado; toque = fala o nome | PR-G3 | TA-09 |
| 6 | `ParentalGateOverlay` — portão parental | Adulto | Placa de madeira sobre véu tinta α 60%; desafio adulto; animação mínima | PR-G3 | TA-09 |
| 7 | `IntakeTriageScene` — triagem | Adulto | Formulário sóbrio em painéis creme; sem parallax | PR-G3 | TA-12 |
| 8 | `PlacementScene` — nivelamento | Criança | Moldura de lição (TA-16) com o anfitrião da Ilha 1 | PR-ANF, PR-G3 | TA-16 |
| 9 | `LoadingTransitionScene` — carregamento | Criança | Cartão "enquanto isso…" com personagem animado e dica falada; entra e sai em íris | PR-ELENCO, PR-G2 | TA-08 |
| 10 | `WorldMapScene` — arquipélago | Criança | Mar e ilhas como dioramas 2D com parallax; Lalá voa entre ilhas; ilhas bloqueadas em cinza-cadeado | PR-PLX-1…6 | TA-10 |
| 11 | `IslandMapScene` — mapa de fases da ilha | Criança | Nós de fase sobre o kit modular da ilha; caminho pontilhado; estrelas; portão do chefe | PR-B1…B6, PR-PLX-n | TA-11 |
| 12 | `SessionScene` — moldura da lição | Criança | Palco + Zona A + bandeja HUD + retrato do narrador com balão ([05 §2](05_LICOES_REDESENHADAS.md#2-moldura-comum-da-lição)) | PR-G3, PR-G2 | TA-16 |
| 13 | `ResultScene` — resultado | Criança | Baú que salta e abre; estrelas voam para o contador; figurinha ganha; celebração do elenco | PR-G1, PR-G2 | TA-16 |
| 14 | `StickerAlbumScene` — álbum | Criança | Álbum de papel com figurinhas coladas; páginas viram com achatamento | PR-G3 | TA-12 |
| 15 | `SettingsScene` — configurações | Adulto (atrás do portão) | Placas de madeira; seletor de tier com prévia ao vivo; modo conforto; volumes | PR-G3 | TA-12 |
| 16 | `EducatorPanelScene` — painel do educador | Adulto | Variante sóbria (§10): mesmos tokens, gráficos chapados, amplitude fixa 0,35 | PR-G3 | TA-12 |

### 2.2 Cenas de desenvolvimento

| Cena | Situação |
|------|----------|
| `ToonStyleLabScene` (`toon_lab`, `toon_lab_motion`, `toon_lab_palette`, `toon_lab_atlas`) | ✅ TA-01/TA-02 — referência viva do kit, do movimento, dos tiers e do atlas de exemplo (moeda-estrela + brilho em socket) |
| `StyleGuidePilotScene` (piloto 3D) | Aposentar na TA-23 |
| `GalleryScene` | Manter como ferramenta interna; migrar para o kit quando conveniente |

## 3. Fluxos

### 3.1 Primeiro uso

```mermaid
flowchart LR
    A[Tela inicial] --> B{Termos aceitos?}
    B -- não --> C[Termos - adulto] --> D[Boas-vindas]
    B -- sim --> E[Escolher perfil]
    D --> F[Criar perfil] --> G[Triagem - adulto] --> H[Nivelamento] --> I[Arquipélago]
    E --> I
    I --> J[Mapa de fases da ilha] --> K[Lição] --> L[Resultado] --> J
```

### 3.2 Laço da lição

```mermaid
flowchart LR
    A[Apresentação: anfitrião fala] --> B[Criança age]
    B -->|acerto| C[Celebração proporcional] --> E{Última rodada?}
    B -->|erro| D[Reação gentil + dica em 3 níveis] --> B
    E -- não --> A
    E -- sim --> F[Resultado]
```

Toda transição entre cenas usa a íris (centro no elemento tocado quando houver um, senão no centro da tela).

## 4. Sistema de componentes

| Componente (`ToonUiKit`) | Uso | Variações | Regras |
|--------------------------|-----|-----------|--------|
| `RoundButton` | Ações com ícone | `Wood` (navegação), `ActionGreen` (primária), `ActionTeal` (secundária) | Raio visual ≥ 48 px para criança; área de toque nunca menor que 96 px (`HitRadius`) |
| `LabelButton` | Ações com rótulo (abas, áreas adultas) | Mesmas três | Rótulo Lexend em `read.text`, ≥ 19 px; sempre acompanhado de ícone ou voz em telas de criança |
| `Portrait` | Perfis, narrador, anfitriões | Normal, bloqueado (cadeado) | Fundo `portrait.<chave>`; aro dourado com brilho no arco superior |
| `PillCounter` | Estrelas, figurinhas, progresso | — | Ícone à esquerda; número Lexend; nunca texto longo |
| `HudTray` | Bandeja superior de coletáveis | — | Não cobre a Zona A |
| `SpeechBalloon` | Falas do narrador e anfitriões | Com texto (fundo de leitura) / sem texto | Cauda aponta para quem fala; texto curto; sempre narrado |
| `WoodPanel` | Painéis, placas, cartões | Superfície de leitura ou decorativa | Pregos nos cantos; moldura com veio |
| `IrisTransition` | Transições de cena | Centro configurável | Aro dourado na borda; 600–800 ms cada sentido |

**Estados:** normal; pressionado (achatamento 80–120 ms + mola); desabilitado (cores de cadeado); bloqueado (ícone de
cadeado e voz explicando como liberar); foco de teclado/controle (aro dourado pulsando a 1 Hz; estático no modo
conforto).

**Ícones disponíveis (`ToonIcon`):** setas (esquerda, direita, cima), pausa, alto-falante, música, confirmar,
estrela, cadeado, casa, engrenagem, repetir.

## 5. Grade e layout

* Tela virtual **1280 × 720** (escalada por `RenderScale`); margem de segurança de 32 px.
* **Barra superior** (90 px): voltar à esquerda (madeira), título ao centro-esquerda, ações de apoio à direita.
* **Área de jogo** central; a **Zona A** ocupa o terço médio, centralizada, sem nada por cima.
* **Controles de toque** agrupados na base (alcance do polegar em tablets); ação principal embaixo à direita.
* O retrato do narrador fica no canto inferior esquerdo; o balão nunca cobre a Zona A.

## 6. Tipografia

* **Lexend em todo texto que a criança lê** (decisão DEC-08: fonte "display" só em logotipo e arte de marca).
* Tamanhos mínimos: palavras e sílabas de leitura ≥ 48 px; frases de leitura ≥ 36 px; rótulos de botão ≥ 24 px
  (19 px nas abas internas); textos adultos ≥ 18 px. **Nunca reduzir** os tamanhos atuais da Zona A.
* Espaçamento entre letras levemente aberto e entrelinha ≥ 1,5 nas frases.
* Sílabas alternam `read.syllable_a` / `read.syllable_b`; nada de itálico, sublinhado decorativo ou texto em caixa
  alta para leitura.

## 7. Movimento e feedback

| Evento | Resposta visual | Resposta sonora | Duração |
|--------|-----------------|-----------------|---------|
| Toque em botão | Achata e volta com mola | "pop" | 80–120 ms |
| Painel entra | Salta com exagero | — | 350 ms |
| Acerto | Explosão de estrelas no item + personagem celebra | fanfarra curta | 1,0–1,5 s |
| Erro | Item balança de leve (≤ 6 px, 2 ciclos) e personagem "pensa"; no conforto, só realce dourado | som suave de "hum?" | ≤ 600 ms |
| Dica | Brilho no item certo (nível 2) ou narração completa (nível 3) | voz | — |
| Desbloqueio | Cadeado treme, abre e vira estrela | "plim" | 1,2 s |
| Transição | Íris fecha → carrega → íris abre | "fuuu" | 600–800 ms cada sentido |

Durações e curvas vêm de `CartoonMotion` ([01 §6](01_BIBLIA_DE_ARTE_TOON2D.md#6-princípios-de-animação)) e são
multiplicadas pela amplitude do perfil (0,35 no conforto).

## 8. Áudio de interface

* Cada som é disparado **no desenho de contato** da animação (pacote TA-21), não no início do clique.
* A voz é a referência de loudness (−16 LUFS, ADR-0014); efeitos ficam abaixo dela e nunca a encobrem.
* Nada de som alto súbito; nenhum som negativo para erro.

## 9. Acessibilidade — checklist por tela

- [ ] Navegável sem ler (ícone + cor + voz)
- [ ] Alvos ≥ 96 px e espaçados ≥ 24 px
- [ ] Zona A estática, Lexend, cores invariantes, sem pós-processamento
- [ ] Contraste conforme [01 §3.2](01_BIBLIA_DE_ARTE_TOON2D.md#32-regras-de-uso)
- [ ] Nenhum elemento pisca mais de 3 vezes por segundo
- [ ] Modo conforto testado (sem tremor, sem fervura, amplitude 0,35)
- [ ] Legendas sincronizadas com a narração
- [ ] Sem cronômetro, sem perda de progresso por erro
- [ ] Teclado/controle: foco visível e ordem lógica

## 10. Áreas adultas

Termos, triagem, configurações e painel do educador usam uma **variante sóbria** do kit: mesmos tokens e formas,
amplitude de movimento fixa em 0,35, sem parallax nem partículas, densidade de informação maior (alvos ≥ 44 px) e
acesso sempre pelo portão parental.
