# ADR-0026: Tiers de Renderização Toon (T0–T3) Derivados do Hardware, com Downshift Gradual e Modo Conforto

- **Status:** Aceito (Programa de Repaginação Toon 2D — pacote TA-01; calibração na TA-06)
- **Data:** 2026-12-09
- **Estende:** `ADR-0011` (matriz de perfis gráficos e governador dinâmico), `ADR-0015` (grafo de passes)
- **Relaciona:** `ADR-0022` (slot de pós-processamento do Pass 3.5 — texto a registrar, ver DEC-06)

## Contexto

O produto precisa rodar de notebooks escolares com GPU integrada antiga até máquinas de demonstração com GPU
dedicada. O projeto já detecta hardware (`HardwareTierAdvisor`) e possui um governador dinâmico de qualidade com
níveis 0–4. Uma segunda detecção, ou condicionais de tier espalhadas pelo código de desenho, gerariam
inconsistência. Crianças sensíveis a movimento precisam de uma opção que retire gatilhos vestibulares sem
empobrecer a arte.

## Decisão

1. **Quatro tiers Toon** — T0 Essencial, T1 Padrão, T2 Rico, T3 Vitrine — mapeados 1:1 de `GraphicsQualityTier`
   (`Low`, `Medium`, `High`, `Ultra`; `Auto` resolve como `Medium` até a detecção).
2. Cada tier é um **`ToonRenderProfile` imutável** com escala de atlas, desenhos por segundo, camadas de parallax,
   partículas, cosméticos (linha fervendo, papel, grão e vinheta, luz 2D), movimento secundário e orçamentos de
   *draw calls* e de textura. O código de desenho consulta só o perfil efetivo.
3. **Downshift gradual** a partir do nível do governador: 1 corta cosméticos de tela; 2 corta partículas, uma camada
   de parallax, movimento secundário e luz; 3 desce um tier; 4 força T0.
4. **Modo conforto** em qualquer tier: sem tremor, sem linha fervendo, sem grão e vinheta, amplitude de movimento
   ≤ 0,35 — sem reduzir atlas, desenhos ou camadas. O mesmo sinal alimenta o `dyslexiaComfortActive` do
   `RenderPassGraph`.
5. Papel entra como textura no Pass 1 (T1+); grão e vinheta usam o gancho opcional do Pass 3.5 (T2+), sempre antes
   da Zona A (Pass 4).

## Consequências

- **Positivas:** uma única fonte de decisão de hardware; comportamento previsível e testado
  (`Tiers_*` em `StageTA01ToonFoundationTests`); demonstrações em T3 sem comprometer T0.
- **Negativas:** assets precisam de quatro variantes de escala; orçamentos exigem disciplina de produção.
- **Calibração:** as metas de desempenho são revisadas uma vez, com dados reais, ao fim da TA-06 (emenda a este ADR).
