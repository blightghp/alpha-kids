# ADR-0006: Física Variacional Desacoplada (Dojo + OrbiSim) e Refinamento 3D Stylized PBR-Toon

- **Status:** Aceito (Núcleo Matemático na Etapa 1; Renderização 3D Avançada na Etapa 4 — v1.6.0)
- **Data:** 2026-12-05
- **Base Científica:** `arXiv:2203.00806v5` (Dojo), `arXiv:2605.16395v1/v2` (OrbiSim) e [STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](../STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md) (complementado por [ADR-0009](0009-dod-soa-uma-deterministic-loop-and-frame-pacing.md) e [ADR-0010](0010-sdf-radiance-cascades-xpbd-ik-and-deterministic-int8-ai.md))

## Contexto
Na v1.2, o mapa 3D e o baú utilizam chamadas imediatas `DrawCube`/`DrawSphere`/`DrawCylinder` sem shader de iluminação, sem ondas reais no oceano e com animações senoidais acopladas diretamente ao método `Draw()`.

## Decisão
1. **Arquitetura Desacoplada Dinâmica–Visão (OrbiSim):**
   - Criar `AlphaKids.Game/Engine/Physics` isolando o estado físico (`EntityDynamicsToken`, `VariationalSpring`, `VariationalBody3D`, `DynamicsWorld`) dos renderizadores 2D e 3D.
2. **Integrador Variacional com Parâmetro de Suavidade $\kappa$ (Dojo):**
   - Usar discretização variacional de ponto médio e atualização rotacional por quatérnios unitários, mantendo estabilidade incondicional de 20 a 144 Hz sem sub-stepping caro.
   - Controlar maciez de contato/rebote via $\kappa$ (alto para cartas/balões/baú; baixo para contato firme de solo).
3. **Malhas Compactas + SH L2 + Vento GPU/DQS + UMA Ring Buffer + TAA 3D + Oceano Gerstner (Etapa 4):**
   - Gerar malhas procedurais suaves pré-agrupadas (**1 mesh estático por ilha = 5 draw calls**, teto **≤ 10.000 triângulos em `Eco` / ≤ 24.000 em `High`**) com **vértices compactos de 16 B (*Octahedral Normals* `int8×2`)** e **Smallest-Three Quaternions (4 B)**.
   - Iluminação direcional + **Harmônicos Esféricos L2 (108 B/ilha, ~12 FMAs)** + Fresnel rim-light + sombras analíticas de contato (**0 passes de shadow map em iGPU**) + névoa de horizonte + ondas Gerstner (**2 oitavas em `Eco` / 4 oitavas em `High`**).
   - **Vento Botânico 100% em Vertex Shader (0,00 ms CPU)**, **Dual Quaternion Skinning (8 floats/osso)** para fauna 3D, **XPBD 4-substeps** nas moedas/estrelas do Baú 3D, culling antecipado (**Frustum + Cone + mini Hi-Z**), **`InstanceRingBuffer` triplo UMA** e **TAA *Variance-Clipped* exclusivo no passe 3D** (compondo tipografia 2D Lexend a `1.0×` nativa por cima — zero borrão nas letras!).

## Consequências
- **Positivas:** Movimento organicamente natural em toda a experiência (2D, Cartas, Mapa Espacial de Fases em Grafo e Ilhas 3D), zero instabilidade numérica e visual 3D de animação moderna com baixo custo computacional.
