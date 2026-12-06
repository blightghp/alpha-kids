# ADR-0008: Inteligência Artificial Generativa Leve Open-Source Local (Google Gemma 3) e Novos Exercícios

- **Status:** Aceito (Especificado na Etapa 1; Implementação na Etapa 5 — v1.8.0)
- **Data:** 2026-12-05

## Contexto
O projeto precisa expandir a variedade de modelos de exercícios (de 10 para 16) e incorporar uma inteligência artificial generativa leve e de código aberto para potencializar personalização pedagógica, feedback e conteúdo sem violar privacidade infantil (LGPD), sem custos de API e funcionando offline.

## Decisão
1. **Modelo Escolhido — Google Gemma 3 (270M-it / 1B-it GGUF Q4_K_M):**
   - Família open-weights ultraleve desenvolvida pelo Google, executável 100% em CPU local via **LLamaSharp** (`llama.cpp` nativo em .NET 9), consumindo ~180–650 MB em disco e zero tráfego de rede.
   - *(Justificativa comparativa: modelos da Anthropic não possuem pesos abertos locais; Gemma 3 oferece o melhor equilíbrio em português brasileiro sob pesos abertos em escala sub-1B).*
2. **Escopo Cirúrgico ("nos pontos certos") + Guardrails Determinísticos:**
   - A IA atua via porta `IGenerativePedagogyService` em thread assíncrona dedicada:
     1. Micro-feedback afetivo personalizado pela Lalá ao erro fonológico específico.
     2. Geração de charadas, frases cloze e micro-histórias inéditas na fronteira BKT da criança.
     3. Resumo pedagógico narrativo no Painel do Educador e relatório HTML.
   - Toda geração passa por **Validador Determinístico C#** (segurança infantil, vocabulário pt-BR, silabificação válida, tamanho máximo) com **fallback determinístico instantâneo** se o pacote GGUF não estiver instalado.
3. **Expansão para 16 Exercícios:**
   - Adicionar `PhonemeBlend`, `SyllableCloze`, `MemoryMatch`, `RiddleRead`, `SentenceBuild` e `WordLadder`, integrados ao motor BKT + IRT (2PL).

## Consequências
- **Positivas:** Experiência verdadeiramente inteligente, adaptativa e inesgotável, com 100% de segurança infantil e operação 100% offline.
- **Trade-offs:** O arquivo `.gguf` permanece como pacote local opcional para manter o executável principal portátil e leve.
