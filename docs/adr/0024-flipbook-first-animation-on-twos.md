# ADR-0024: Animação "Flipbook Primeiro" em Dois, com Sockets e Deformação de Cartum em Tempo Real

- **Status:** Aceito (Programa de Repaginação Toon 2D — fundação TA-01; runtime na TA-02)
- **Data:** 2026-12-09
- **Relaciona:** `ADR-0009` (passo fixo determinístico), `ADR-0010` (XPBD), `ADR-0023` (direção de arte)

## Contexto

O estilo escolhido depende de desenhos feitos à mão, com timing de cartum (antecipação, exagero, achatar e
esticar). Há três caminhos técnicos: (a) só flipbooks; (b) rigs esqueléticos com malhas deformáveis; (c) híbrido.
Rigs esqueléticos reduzem o volume de desenhos, mas o resultado tende ao "recorte" e foge das pranchas de
animação (PR-RIG-*). Flipbooks puros são fiéis, porém caros para boca, olhos e acessórios.

## Decisão

1. **Flipbook primeiro:** cada ação de personagem é uma sequência de desenhos autorados **em dois** (12 desenhos
   por segundo). Em T2+ ações rápidas podem receber intervalos extras (24/s) quando o asset os tiver.
2. **Conjuntos indexados** (`fps = 0`) para expressões, visemas e ícones, escolhidos por estado.
3. **Sockets** nomeados por desenho (`mouth`, `hand_r`, `wing_l`, `hat`…) para prender boca (lip-sync existente),
   olhos e acessórios sem multiplicar desenhos.
4. **Deformação de cartum em tempo real** sobre o desenho — achatar/esticar com área preservada, antecipação e
   exagero, mola amortecida, arco de salto, mancha de velocidade — implementada como funções puras em
   `CartoonMotion`.
5. **Movimento secundário** (lenços, penas, caudas, bandeirinhas) com o `XpbdSolver2D` existente, ligado pelo tier.
6. **Determinismo:** o tempo de desenho é quantizado (`DrawingStep`) e a linha fervendo é função pura de (semente,
   desenho, ponto) — replays e capturas são reproduzíveis.

## Consequências

- **Positivas:** fidelidade às pranchas de animação; boca e acessórios reaproveitáveis entre ações; timing de
  cartum garantido por teste; custo de CPU baixo.
- **Negativas:** mais desenhos a produzir do que num rig esquelético; memória de atlas maior (controlada pelos
  orçamentos de tier).
- **Alternativas rejeitadas:** rig esquelético puro (resultado "recortado", distante das pranchas); 3D com sombreamento
  de cartum (já testado na `v2.x`, custo alto em iGPU e estética diferente das pranchas).
