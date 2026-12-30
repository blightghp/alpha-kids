# ADR-0033: Núcleo de Animação Próprio (Derailed Motor)

- **Status:** **Proposto** — aguarda o aceite do dono do programa
- **Data:** 2026-12-30
- **Relaciona:** `ADR-0001` (.NET 9 e Raylib-cs), `ADR-0009` (passo fixo), `ADR-0010` (XPBD e IK), `ADR-0024` (flipbook
  primeiro), `ADR-0025` (manifesto), `ADR-0028` (atlas e sockets)
- **Conformidade:** 0 B por quadro; `AlphaKids.Domain` continua puro; nada se move sobre a Zona A durante a leitura

## Contexto

O dono do programa pediu animação fluida, sobretudo nas lições, e perguntou se vale levar parte do jogo para um motor
pronto. A medição de 2026-12-30, na `v0.4.0-alpha.6` e em notebook com GPU integrada e 8 GB, mostrou:

- **Velocidade não é o problema.** Calcular a pose de um personagem leva de 1,8 a 3,4 µs.
- **As trocas de pose pulam.** Entre bater asas e planar, a Lalá salta até 62,6% da própria altura em um só quadro. Onde
  o jogo já usa a mola inercial, o pulo fica abaixo de 3%.
- **O relógio da cena corre até 2,95% mais rápido** quando o tempo dos quadros varia 2 ms.
- **O gargalo é montar personagem.** Os 9 rigs de hoje custaram 8.664 linhas com coordenadas escritas à mão. O plano de
  arte pede mais de cem.

## Opções

| Opção | Prós | Contras |
|-------|------|---------|
| **A. Ficar no motor atual, com núcleo de animação próprio e um editor 2D de código aberto só para a arte** | Mantém testes, pedagogia, instalador e desempenho; a equipe de arte monta e anima sem programar | Escrever e manter o núcleo e o exportador |
| B. Migrar tudo para um motor pronto | Editor completo desde o primeiro dia | Refaz a parte visual inteira; mais memória, que já passa do teto; em alguns casos, licença paga e envio de dados de uso |
| C. Só as fases de plataforma em outro motor | Editor de fases pronto | Dois programas, dois conjuntos de desenhos e duas versões de voz, legenda, acessibilidade e progresso |
| D. Ficar como está | Custo zero agora | Os pulos continuam e cada personagem segue escrito à mão |

O comparativo geral de motores, com nomes, está na
[arquitetura ISO 03](../00_projeto_ativos_iso/03_ARQUITETURA_PIPELINE_GRAFICA_E_AUDIO_ISO42010.md) e já recomendava
manter o motor atual.

## Decisão

**Opção A.**

1. **Biblioteca C# `src/DerailedMotor`** (`net9.0`), sem depender do Raylib nem do jogo. Ela traz curvas, clipes,
   camadas, mistura suave entre poses, eventos no tempo e grafo de estados em arquivo.
2. **O editor visual serve só à equipe de arte.** Ele não entra no jogo nem no instalador. Um exportador próprio gera os
   arquivos `*.dmrig.json`, `*.dmclip.json` e `*.fsm.json`.
3. **C++ não é necessário.** O protótipo em C# custou 15 µs por personagem: cerca de 0,6 ms com 40 na tela.
4. **Desenho à mão continua valendo.** O `ADR-0024` segue em vigor: ação rápida usa desenhos em dois, e o núcleo mistura
   as poses entre eles.
5. **Ordem:** primeiro tirar os pulos com o código atual (etapa E0). Só depois criar a biblioteca. Cada etapa abre
   quando a anterior passa no teste de saída.

**Testes de saída que valem para todas as etapas:**

- o maior passo durante uma troca de pose é até 1,25 vez o maior passo do movimento normal;
- o tempo da cena difere do real em até 0,1% em 1 minuto;
- nenhuma memória nova por quadro.

## Consequências

- Nenhuma linha de código muda com este ADR. A E0 é o primeiro pacote.
- Parte da biblioteca vem de código do mesmo titular, sob licença Apache-2.0. O arquivo `NOTICE` precisa existir antes
  de essas peças entrarem no repositório.
- **Risco principal:** a equipe de arte não se adaptar ao editor. O teste é um artista montar dois rigs, o segundo sem
  ajuda. Se falhar duas vezes, troca-se a ferramenta; o núcleo não muda.
- Os 9 rigs atuais continuam funcionando até serem convertidos, um por vez.
