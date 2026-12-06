# ADR-0007: Sistema de Ilhas com Mapa Espacial Interativo de Fases e Trilhas em Grafo

- **Status:** Aceito (Base Bézier LUT na Etapa 1; Implementação completa na Etapa 3 — v1.5.0)
- **Data:** 2026-12-05
- **Base Científica:** [MATH_AND_SYSTEMS_SPEC.md](../MATH_AND_SYSTEMS_SPEC.md) (§2.4 e §4) e [STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](../STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md) (Onda 2)

## Contexto
Na v1.2, selecionar uma ilha no arquipélago 3D inicia imediatamente uma sessão genérica sem visualização espacial de fases, etapas ou marcos de progresso interno. Para crianças em fase de alfabetização — especialmente crianças com dislexia —, enxergar fisicamente onde estão na jornada, quantas etapas já venceram e qual é a próxima micro-meta fortalece a motivação intrínseca, reduz a ansiedade cognitiva e dá sentido narrativo a cada sessão de treino fonológico.

## Decisão
Adotar uma **Arquitetura de Navegação em Dois Níveis Espaciais** com um **Mapa Espacial Interativo de Fases e Trilhas em Grafo** dentro de cada ilha:

1. **Nível 1 — Arquipélago 3D (`WorldMapScene`):**
   - Visão macro das 5 ilhas temáticas brasileiras (*Praia das Vogais*, *Floresta Amazônica*, *Arraial Junino*, *Rio dos Botos* e *Sítio do Folclore*).
2. **Nível 2 — Mapa Espacial Interativo de Fases da Ilha (`IslandMapScene`):**
   - Ao entrar em uma ilha, abre-se um **mapa panorâmico ilustrado interativo** modelado como um **grafo acíclico dirigido $G_w = (V_w, E_w)$** contendo **6 a 10 estações de fase** conectadas por caminhos visíveis e ramificáveis:
     - **Fases Regulares (`Regular`):** estações principais que avançam progressivamente pelas habilidades fonológicas da ilha, exibindo um medalhão de progresso de 0 a 3 estrelas e hasteando uma **bandeirinha colorida animada** quando concluídas;
     - **Pontes de Remediação (`Remediation`):** desvios acolhedores ativados quando o motor adaptativo identifica padrões recorrentes de confusão (ex.: espelhamento `b/d/p/q` ou surdas/sonoras `p/b`, `f/v`), oferecendo reforço direcionado sem punição;
     - **Fases Bônus Secretas (`Bonus`):** ramificações ocultas com brilho dourado que se revelam quando a criança conquista estrelas extras ou completa marcos da ilha;
     - **Portão Mestre da Ilha (`BossGate`):** estação integradora ao final da trilha que celebra o domínio do currículo daquela ilha e desbloqueia a próxima ilha no arquipélago.
3. **Trilhas Orgânicas, Desbloqueio Vivo & Avatar Caminhando (`Onda 2`):**
   - Cada aresta $e = (u, v) \in E_w$ é uma trilha sinuosa modelada por `CubicBezierPath2D` com tabela LUT de comprimento de arco (Etapa 1), vestida visualmente com a identidade do bioma (pegadas na areia, passarelas de madeira amazônica, paralelepípedos festivos, pontes pênseis sobre o rio, trilha iluminada por vaga-lumes).
   - O **avatar da criança (Lalá / personagem escolhido)** percorre a menor rota (BFS) em velocidade constante, orienta-se pela tangente do caminho, salta com física variacional (Dojo) + inercialização $C^1$ entre os nós, ajusta os pés aos declives via **2-Bone IK / FABRIK** e atravessa pontes pênseis e bandeirinhas simuladas por **XPBD (4 sub-passos)**.
   - Ao vencer uma fase, a conexão para o próximo nó é construída ao vivo na tela (animação de ponte/pedrinhas surgindo com faíscas douradas e luz indireta de **Radiance Cascades 2D**), enquanto a fauna decorativa desvia das placas de texto via **Flow Fields $O(1)$** ([ADR-0010](0010-sdf-radiance-cascades-xpbd-ik-and-deterministic-int8-ai.md)).
4. **Integração Adaptativa:**
   - Cada estação de fase vincula-se a um subconjunto curado de `SkillId` e `ExerciseType` preferencial, preservando integralmente o motor adaptativo BKT + Leitner + Análise de Erros dentro da etapa escolhida.

## Consequências
- **Positivas:** Clareza espacial da jornada de alfabetização, micro-metas tangíveis e celebráveis, descoberta lúdica de desvios/atalhos e forte engajamento infantil sem adicionar pressão temporal.
- **Trade-offs:** Requer persistência de progresso por nó de fase (`StageProgress`, Schema v3 retrocompatível) e validação determinística de conectividade do grafo $G_w$ em testes unitários.
