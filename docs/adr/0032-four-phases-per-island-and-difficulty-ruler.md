# ADR-0032: Quatro Fases por Ilha e Régua de Dificuldade

- **Status:** **Aceito** — as quatro fases por ilha foram pedidas pelo dono do programa em 2026-12-30; os números da
  régua valem até o primeiro teste com crianças
- **Data:** 2026-12-30
- **Relaciona:** `ADR-0007` (mapa de fases), `ADR-0009` (passo fixo), `ADR-0023` (direção de arte), `ADR-0025`
  (registro de pranchas), [carta do programa §9](../toon2d/00_CARTA_DO_PROGRAMA.md#9-decisões-abertas) (DEC-05 e DEC-12)
- **Conformidade:** a leitura nunca tem relógio; não há fim de jogo; nada pisca acima de 3 vezes por segundo

## Contexto

A Fase B previa três fases por ilha, todas com 160 × 24 blocos. A revisão de 2026-12-30 achou quatro lacunas:

- **O chefão não tinha fase.** As pranchas `PR-CHF` desenham os chefes, mas só a 6-C reservava lugar para um confronto.
- **A Ilha 6 não tinha sub-chefe no catálogo**, embora a prancha `PR-F6B` desenhe o Robô-Cofre.
- **"Fácil" e "difícil" eram só rótulos.** `ChallengeLevel` ia de 0 a 2 sem dizer o que muda de um nível para o outro.
- **O mapa não mostrava a entrada das fases de plataforma.** A trilha de baixo é dos minijogos bônus.

## Opções

| Opção | Prós | Contras |
|-------|------|---------|
| A. Três fases, com o chefão no fim da C | Nenhuma fase nova para desenhar | A C fica longa demais; quem erra no chefão já chega cansado |
| **B. Quarta fase, curta, só para o chefão** | Cada fase tem um papel claro; a luta começa com a criança descansada | Seis cenários e seis arenas a mais |
| C. Quarta fase com o tamanho das outras | Mais conteúdo | O dobro de percurso antes da luta; mais arte e mais cansaço |

## Decisão

**Opção B.** Cada ilha tem quatro fases:

| Fase | Nível | Tamanho em blocos | O que tem |
|------|-------|-------------------|-----------|
| A | Fácil | 160 × 24 | Uma mecânica por vez |
| B | Fácil-média | 160 × 24 | Duas mecânicas juntas e o sub-chefe no quarto setor, em três ciclos |
| C | Médio-difícil | 160 × 24 | Mais desafios, pouso mais estreito e capanga forte |
| D | Difícil e curta | 96 × 24 | 56 colunas de percurso e 40 de arena do chefão, em três atos |

1. **Arena do chefão:** 40 blocos, ou seja, 1280 px: uma tela, com a câmera parada. Cada ato termina em uma leitura
   sem relógio. Quem erra volta ao começo do ato, não da fase.
2. **Ilha 6:** o Robô-Cofre é o sub-chefe da 6-B, a 6-C é a subida da torre e o confronto final passa para a 6-D.
3. **Capangas:** doze por ilha, dez menores e dois fortes. Cada fase apresenta poucos de cada vez, e cada capanga ensina
   algo que o caminho usa. Um capanga por fase não bastaria: a fase ficaria repetida e não haveria o que combinar.
4. **Dificuldade é a chance de errar de primeira, mais o que o erro custa.** O custo é sempre baixo: a personagem volta
   ao último piso firme e não perde nada. Metas de acerto na primeira tentativa, de 8 a 10 anos: 90%, 80%, 70% e 65%
   nas fases A, B, C e D.
5. **A dificuldade tem dez notas:** vão, pouso, subida, perigo do chão, capangas, ritmo, mistura de mecânicas, leitura
   do cenário, fôlego e chefe. A soma cresce de A para D em toda ilha, de 6 pontos na 1-A a 34 na 6-D.
6. **Aviso mínimo antes de um golpe conhecido que se escapa pulando:** 1.000 ms nas Ilhas 1 e 2, 900 ms nas Ilhas 3 e 4
   e 800 ms nas Ilhas 5 e 6. Golpe visto pela primeira vez avisa 1.800, 1.650 e 1.500 ms antes.
7. **O caminho obrigatório nunca pede planar**, porque só a Lalá plana.
8. **Mapa:** as fases de plataforma ganham quatro medalhões próprios no mapa interno. A trilha dos minijogos bônus
   continua separada e opcional.

## Consequências

- `ToonCastCatalog` passa a ter 24 fases e 22 personagens. `ToonPhaseSpec` ganha `WidthTiles`, `IsBossPhase` e
  `BossArenaStartTile`.
- O leitor de fases (TB-04) aceita número variável de setores: cinco nas fases A, B e C e três na D.
- **Falta desenhar:** as pranchas das seis fases D e o guia de animação do Robô-Cofre (`PR-RIG-SUB6`). O teste do elenco
  aponta essa lacuna pelo nome.
- A 6-C passa a se chamar "A Subida da Torre" no catálogo. A prancha `PR-F6C` mantém o título original.
- O inventário ISO 04 ainda fala em cinco sub-chefes. Ele só muda na próxima versão aprovada.
- A Fase B pede mais arte: 22 capangas novos, seis cenários e seis arenas de chefão. As lições não dependem dela.
- **Revisão:** se o teste com crianças discordar da régua, vale o teste, e os números mudam por emenda.
