# 03 — Matriz de Tiers Toon 2D e Protocolo de Benchmark

> **Donos:** Tech Lead (A) e Artista Técnico(a) (R) · **ADR:** [0026](../adr/0026-toon-render-tiers-downshift-and-comfort.md)
> · **Código:** `src/AlphaKids.Domain/Toon/ToonRenderProfile.cs`

## 1. Princípio

**Um único jogo, quatro acabamentos.** O mesmo conteúdo roda de um notebook escolar sem GPU dedicada a uma máquina
de vitrine. O que muda entre os tiers é o **acabamento** (resolução do atlas, camadas de parallax, partículas,
cosméticos de tela) — nunca a jogabilidade, o texto, os alvos de toque ou a pedagogia.

O tier Toon é **derivado 1:1** do tier de hardware já calculado pelo `HardwareTierAdvisor` (ADR-0011). Não há uma
segunda detecção de hardware.

## 2. Matriz

| | **T0 Essencial** | **T1 Padrão** | **T2 Rico** | **T3 Vitrine** |
|---|---|---|---|---|
| Origem (`GraphicsQualityTier`) | `Low` | `Medium` (e `Auto` antes da detecção) | `High` | `Ultra` |
| Escala do atlas | 1× | 1,5× | 2× | 3× |
| `RenderScale` máximo | 1× | 1,5× | 2× | 3× |
| Desenhos/s dos personagens | 12 | 12 | até 24 | até 24 |
| Desenhos/s dos efeitos | 12 | 24 | 24 | 24 |
| Camadas de parallax | 2 | 3 | 5 | 6 |
| Partículas simultâneas | 64 | 200 | 600 | 1 500 |
| Linha fervendo | — | ✔ | ✔ | ✔ |
| Textura de papel | — | ✔ | ✔ | ✔ |
| Grão de película e vinheta | — | — | ✔ | ✔ |
| Luz 2D (RC 2D) | — | — | ✔ | ✔ |
| Movimento secundário (XPBD) | — | ✔ | ✔ | ✔ |
| Tremor de tela | ✔ | ✔ | ✔ | ✔ |
| Orçamento de *draw calls* | 120 | 250 | 500 | 900 |
| Orçamento de textura | 96 MB | 192 MB | 384 MB | 768 MB |

Todos os tiers miram **60 quadros por segundo**. Os desenhos dos personagens são autorados "em dois" (12/s);
T2 e T3 usam intervalos extras (24/s) apenas quando o asset os possui.

Visualização ao vivo: aba **3. Paleta e Tiers** do laboratório (`--scene toon_lab_palette`), com o tier ativo
destacado.

## 3. Classes de hardware-alvo

| Classe | Perfil típico | Resolução-alvo | Tier recomendado |
|--------|---------------|----------------|------------------|
| **H0** | Notebook escolar, 4 GB de RAM, GPU integrada antiga (OpenGL 3.3) | 1280 × 720 | T0 |
| **H1** | 8 GB de RAM, GPU integrada de entrada — **linha de base oficial do projeto** | 1280 × 720 a 1600 × 900 | T1 |
| **H2** | 16 GB de RAM, GPU integrada moderna | 1920 × 1080 | T2 |
| **H3** | GPU dedicada com 4 GB ou mais de VRAM | 1920 × 1080 a 3840 × 2160 | T3 |

Cada máquina de referência usada no benchmark é registrada com CPU, GPU, RAM, versão de driver, sistema
operacional e resolução (ver [§9](#9-modelo-de-relatório)).

## 4. Resolução do perfil em tempo de execução

```text
GraphicsFeatureSet (HardwareTierAdvisor, ADR-0011)
   └─ EffectiveTier ──► ToonRenderProfiles.TierFor ──► perfil base (T0…T3)
   └─ DynamicDownshiftLevel ──► ApplyDownshift (0…4)
preferência de conforto visual ──► ApplyComfort
                                        ═► ToonRenderProfile efetivo
```

Chamada única: `ToonRenderProfiles.FromFeatures(services.EffectiveFeatures, comfortMode)`. O código de apresentação
consulta **apenas** o perfil efetivo (princípio P3 da [arquitetura](02_ARQUITETURA_TOON2D.md#2-princípios)).

## 5. Degradação dinâmica (downshift)

O governador dinâmico de qualidade existente (ADR-0011) decide o nível 0–4 a partir do tempo de quadro. O perfil
Toon traduz cada nível de forma gradual:

| Nível | Efeito no perfil Toon |
|-------|-----------------------|
| 0 | Perfil do tier, sem cortes |
| 1 | Desliga grão/vinheta e linha fervendo (cosméticos de tela) |
| 2 | Também: partículas pela metade (mínimo 32), uma camada de parallax a menos (mínimo 2), sem movimento secundário, sem luz 2D |
| 3 | Desce um tier inteiro (T3 → T2 …; T0 permanece T0) |
| 4 | Força T0 Essencial |

**Calibração proposta para o governador no modo Toon (a confirmar na TA-06):** subir um nível quando o p95 do
tempo de quadro passar de 18 ms numa janela de 2 s; voltar um nível após 10 s com p95 abaixo de 13 ms (histerese).
Mudanças de nível nunca acontecem durante a leitura de um item — o governador espera a próxima transição.

## 6. Modo conforto

Opção de acessibilidade para crianças sensíveis a movimento (preferência persistida a partir da TA-05). Em
qualquer tier:

* sem tremor de tela;
* sem linha fervendo;
* sem grão de película e vinheta (o `RenderPassGraph` também recebe `dyslexiaComfortActive = true`);
* amplitude de movimento limitada a **0,35** (`ToonRenderProfiles.ComfortMotionAmplitude`).

O conforto **não reduz a fidelidade** (atlas, desenhos por segundo e camadas permanecem — teste
`Tiers_ComfortModeRemovesVestibularTriggersWithoutLoweringFidelity`).

## 7. Protocolo de benchmark

### 7.1 Cenas de benchmark (criadas na TA-06)

| Cena | O que estressa |
|------|----------------|
| `toon_bench_ui` | Kit de UI completo, retratos, balões, íris em laço |
| `toon_bench_map` | Mapa de ilha com parallax máximo do tier, anfitrião e props animados |
| `toon_bench_lesson` | Lição típica (minijogo mais pesado do lote) com celebrações em laço |
| `toon_bench_stress` | Pior caso: todas as partículas do tier, todos os personagens em cena |

### 7.2 Procedimento

1. Build `Release`, máquina em energia de tomada, outros programas fechados, resolução nativa da classe.
2. Executar cada cena com `--quality <tier> --seed 7`: **5 s de aquecimento + 60 s de medição**, 3 repetições.
3. Registrar a **mediana** das 3 repetições.
4. Repetir para o tier recomendado da classe e para o tier imediatamente acima (para saber a folga).
5. Anexar o relatório ao PR do pacote e arquivá-lo em `docs/screenshots/toon2d/bench/`.

**O que o `--bench-json` faz hoje** (parcial em relação ao protocolo acima): mede as cenas principais do jogo
(título, mapa, mapa da ilha, lição, álbum e resultado) em vez das cenas `toon_bench_*`, que ainda não existem; um
processo por perfil; 2 s de aquecimento (contados depois da transição de cena) e 10 s de jogo por cena
(`--bench-frames 3600` dá os 60 s); **uma** repetição; sem VSync nem limite de quadros, esperando a GPU a cada
quadro, com a janela oculta (`--bench-visible` inclui a apresentação na tela); mouse, teclado e controle são ignorados.
Informa tempo de quadro médio, p50, p95, p99, pior quadro e *1% low*, CPU de `Update` e `Draw`, alocação por
quadro, coletas de lixo, comandos do `ToonStage`, memória de textura e memória do processo. O FBO de mundo previsto
pelo perfil, que o jogo ainda não cria, aparece à parte (`plannedWorldFboVramMb`) e não entra no veredito. Não mede
trocas de textura, carregamento de ilha nem o nível do governador (desligado na medição). `--bench-headless` confere
só os orçamentos de VRAM e de comandos, sem janela.

### 7.3 Métricas

| Métrica | Fonte |
|---------|-------|
| Tempo de quadro médio, p95 e p99 (ms) | Relógio de alta resolução por quadro |
| *1% low* (qps) | Derivado dos tempos de quadro |
| Tempo de CPU em `Update` e em `Draw` (ms) | Cronômetros por fase |
| *Draw calls* e trocas de textura por quadro | Contadores do `ToonStage` |
| Memória de textura (MB) | Contabilidade do `ToonAtlas` |
| Alocação gerenciada por quadro (bytes) | Contadores do GC (meta: 0 B no caminho quente) |
| Tempo de carregamento de ilha (s) | Da íris fechada à íris aberta |
| Nível médio e máximo do governador | `DynamicDownshiftLevel` |

## 8. Critérios de aceite por tier (metas iniciais)

| Critério | T0 | T1 | T2 | T3 |
|----------|----|----|----|----|
| p95 do tempo de quadro na classe recomendada | ≤ 16,7 ms | ≤ 16,7 ms | ≤ 16,7 ms | ≤ 16,7 ms |
| p99 do tempo de quadro | ≤ 25 ms | ≤ 25 ms | ≤ 22 ms | ≤ 20 ms |
| *Draw calls* por quadro | ≤ 120 | ≤ 250 | ≤ 500 | ≤ 900 |
| Memória de textura | ≤ 96 MB | ≤ 192 MB | ≤ 384 MB | ≤ 768 MB |
| Alocação gerenciada média por quadro | 0 B | 0 B | 0 B | 0 B |
| Carregamento de ilha | ≤ 5 s | ≤ 3 s | ≤ 3 s | ≤ 3 s |
| Nível médio do governador em 60 s | ≤ 1 | ≤ 1 | ≤ 1 | ≤ 1 |

As metas são revisadas uma única vez, ao fim da TA-06, com dados reais das máquinas de referência; a revisão gera
uma emenda ao ADR-0026.

## 9. Modelo de relatório

```markdown
### Benchmark — <pacote> — <data>
Máquina: <classe H0–H3> · CPU <…> · GPU <…> · RAM <…> GB · driver <…> · SO <…> · resolução <…>
Build: <commit> · Release · --seed 7

| Cena | Tier | média ms | p95 ms | p99 ms | 1% low | draw calls | textura MB | aloc/quadro | gov. médio |
|------|------|---------:|-------:|-------:|-------:|-----------:|-----------:|------------:|-----------:|
| toon_bench_ui | T1 | | | | | | | | |

Conclusão: <aprovado / reprovado e por quê>
```
