# ADR-0006: Física Variacional Desacoplada (Dojo + OrbiSim) e Refinamento 3D Stylized PBR-Toon

- **Status:** Aceito (Núcleo Matemático na Etapa 1; Renderização 3D Avançada na Etapa 4 — v1.6.0)
- **Data:** 2026-12-05
- **Base Científica:** `arXiv:2203.00806v5` (Dojo) e `arXiv:2605.16395v1/v2` (OrbiSim)

## Contexto
Na v1.2, o mapa 3D e o baú utilizam chamadas imediatas `DrawCube`/`DrawSphere`/`DrawCylinder` sem shader de iluminação, sem ondas reais no oceano e com animações senoidais acopladas diretamente ao método `Draw()`.

## Decisão
1. **Arquitetura Desacoplada Dinâmica–Visão (OrbiSim):**
   - Criar `AlphaKids.Game/Engine/Physics` isolando o estado físico (`EntityDynamicsToken`, `VariationalSpring`, `VariationalBody3D`, `DynamicsWorld`) dos renderizadores 2D e 3D.
2. **Integrador Variacional com Parâmetro de Suavidade $\kappa$ (Dojo):**
   - Usar discretização variacional de ponto médio e atualização rotacional por quatérnios unitários, mantendo estabilidade incondicional de 20 a 144 Hz sem sub-stepping caro.
   - Controlar maciez de contato/rebote via $\kappa$ (alto para cartas/balões/baú; baixo para contato firme de solo).
3. **Malhas Orgânicas Agrupadas + Shader 3D Stylized PBR-Toon + Oceano Gerstner Adaptativo (Etapa 4):**
   - Gerar malhas procedurais suaves pré-agrupadas (**1 mesh estático por ilha = 5 draw calls**, teto **≤ 10.000 triângulos em `Eco` / ≤ 24.000 em `High`**), iluminação direcional + hemisférica + Fresnel rim-light + sombras analíticas de contato (**0 passes de shadow map em iGPU**) + névoa de horizonte e ondas Gerstner (**2 oitavas em `Eco` / 4 oitavas em `High`**).

## Consequências
- **Positivas:** Movimento organicamente natural em toda a experiência (2D, Cartas, Mapa SMW e Ilhas 3D), zero instabilidade numérica e visual 3D de animação moderna com baixo custo computacional.
