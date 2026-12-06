# ADR-0008: Inteligência Artificial Generativa Leve Open-Source Local (Google Gemma 3) e Novos Exercícios

- **Status:** Aceito (Especificado na Etapa 1; Implementação na Etapa 5 — v1.8.0)
- **Data:** 2026-12-05

## Contexto
O projeto precisa expandir a variedade de modelos de exercícios (de 10 para 16) e incorporar uma inteligência artificial generativa leve e de código aberto para potencializar personalização pedagógica, feedback e conteúdo sem violar privacidade infantil (LGPD), sem custos de API e funcionando offline.

## Decisão
1. **Modelo Escolhido — Google Gemma 3 270M-it (Padrão 8 GB RAM) / 1B-it (Apenas ≥ 12 GB RAM) via `LLamaSharp`:**
   - Família open-weights ultraleve desenvolvida pelo Google, executável 100% em CPU local via **LLamaSharp** (`llama.cpp` nativo em .NET 9), zero tráfego de rede e conformidade integral com LGPD.
   - **Blindagem para PCs de 8 GB RAM sem GPU dedicada:** `Gemma 3 270M-it Q4_K_M` (~175 MB em disco, `ContextSize = 512`, `GpuLayerCount = 0`, `Threads ≤ 2` em `ThreadPriority.BelowNormal`, **auto-descarga após 90 s ocioso** → pico máximo ≤ 480 MB RAM total, devolvendo para ≤ 170 MB durante o jogo). `Gemma 3 1B` só é permitido automaticamente se `TotalRamGb >= 11.5` via `HardwareTierAdvisor`.
   - *(Justificativa comparativa: modelos da Anthropic não possuem pesos abertos locais; Gemma 3 270M é a opção open-weights leve viável para execução em escolas com 8 GB de RAM).*
2. **Escopo Cirúrgico ("nos pontos certos") + AppSec & Guardrails Determinísticos:**
   - **Supply Chain (CWE-494):** todo `.gguf` passa por verificação obrigatória **SHA-256** e bloqueio de symlink antes de carregar.
   - **Defesa contra Prompt Injection (OWASP LLM01):** nome da criança sanitizado e jamais inserido em diretivas de sistema; saída limitada a ≤ 96 tokens com timeout ≤ 2,5 s.
   - A IA atua via porta `IGenerativePedagogyService` em thread assíncrona dedicada:
     1. Micro-feedback afetivo personalizado pela Lalá ao erro fonológico específico.
     2. Geração de charadas, frases cloze e micro-histórias inéditas na fronteira BKT da criança.
     3. Resumo pedagógico narrativo no Painel do Educador e relatório HTML.
   - Toda geração passa por **Validador Determinístico C#** (segurança infantil, vocabulário pt-BR, silabificação válida, tamanho máximo) com **fallback determinístico instantâneo** se o pacote GGUF não estiver instalado.
3. **Camada Determinística Sempre-Ativa (< 12 KB RAM) + Expansão para 16 Exercícios:**
   - Antes de acionar qualquer LLM, o jogo executa em **< 0,04 ms CPU e < 12 KB RAM** o núcleo cognitivo determinístico ([ADR-0010](0010-sdf-radiance-cascades-xpbd-ik-and-deterministic-int8-ai.md)): **`UtilityTutorBrain` (IAUS)** + **`PedagogicalHtnPlanner` (HTN)** + **Micro-Classificador Cognitivo INT8 Puro (`16→24→6`, ~550 bytes `sbyte[]`, CVPR 2018)** + **BKT-Elo/IRT (Pelánek 2016)**, reservando o **Gemma 3 270M** exclusivamente para síntese assíncrona de texto criativo em pt-BR.
   - Adicionar `PhonemeBlend`, `SyllableCloze`, `MemoryMatch`, `RiddleRead`, `SentenceBuild` e `WordLadder`, integrados ao motor BKT + Elo/IRT.

## Consequências
- **Positivas:** Experiência verdadeiramente inteligente, adaptativa e inesgotável, com 100% de segurança infantil e operação 100% offline.
- **Trade-offs:** O arquivo `.gguf` permanece como pacote local opcional para manter o executável principal portátil e leve.
