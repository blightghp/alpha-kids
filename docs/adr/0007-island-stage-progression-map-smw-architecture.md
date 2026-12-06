# ADR-0007: Sistema de Ilhas com Mapa de Fases Animado Estilo "Super Mario World"

- **Status:** Aceito (Base Bézier LUT na Etapa 1; Implementação completa na Etapa 3 — v1.5.0)
- **Data:** 2026-12-05

## Contexto
Na v1.2, selecionar uma ilha no arquipélago 3D inicia imediatamente uma sessão genérica sem visualização espacial de fases, etapas ou marcos de progresso interno.

## Decisão
1. **Arquitetura em Dois Níveis Espaciais:**
   - **Nível 1 — Arquipélago 3D (`WorldMapScene`):** Visão macro das 5 ilhas temáticas brasileiras.
   - **Nível 2 — Mapa de Fases da Ilha (`IslandMapScene`):** Ao entrar em uma ilha, abre-se um mapa ilustrado animado estilo *Super Mario World* com 6–10 nós (fases regulares, pontes de remediação, nós bônus de estrelas e portão final da ilha).
2. **Caminhos Orgânicos, Cinemática IK/FABRIK, XPBD, *Flow Fields* & Luz 2D (*Onda 2*):**
   - Trilhas modeladas por `CubicBezierPath2D` com tabela LUT de comprimento de arco (Etapa 1), garantindo caminhada e pulos com velocidade constante, inercialização $C^1$, **2-Bone IK / FABRIK** (Lalá apontando dicas e pés ajustados ao terreno), **XPBD 4-substeps** (pontes pênseis, bandeirinhas e barbantes), **Flow Fields $O(1)$** (fauna desviando das áreas de texto) e **Radiance Cascades 2D leve (3 cascatas `320×180`)** para iluminação indireta mágica sem ruído ([ADR-0010](0010-sdf-radiance-cascades-xpbd-ik-and-deterministic-int8-ai.md)).
3. **Integração Adaptativa:**
   - Cada fase vincula-se a um subconjunto curado de `SkillId`, preservando o motor adaptativo BKT + Leitner + Análise de Erros dentro da fase escolhida.

## Consequências
- **Positivas:** Clareza de jornada, motivação intrínseca por micro-metas visíveis e forte engajamento infantil sem adicionar pressão temporal.
