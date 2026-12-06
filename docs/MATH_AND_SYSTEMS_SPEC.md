# Especificação Matemática e de Sistemas — Alpha Kids v2.0

> **Documento Técnico Formal — Equações, Estruturas de Dados e Contratos de Sistema (Etapas 1 a 6)**
> Concebido sob a filosofia **"pensar no que implementar e fundamentar o sistema e a matemática necessária"**, integrado aos 5 pilares de baixo nível para **8 GB RAM unificada e vídeo integrado** ([STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md](STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md)).

---

## 1. Etapa 1 — Sistema de Voz Natural, Prosódia SSML e DSP Acústico

### 1.1 Calibração de Cadência Humana (Fim do Áudio Arrastado)
Na v1.2, o SAPI5 utilizava taxas inteiras negativas (`Rate = -3` e `-1`), correspondendo a $\approx 0.65\times$ e $0.88\times$ da fala humana padrão. Na v2.0, modelamos a velocidade efetiva de fala $r_{\text{eff}}$ como função contínua da persona $p \in \{\text{Lalá}, \text{Lucas}, \text{Bia}\}$ e do nível escolhido $s \in \{\text{Slow}, \text{Normal}, \text{Fast}\}$:

$$
r_{\text{eff}}(p, s) = \text{clamp}\!\left(r_0(p) \cdot m(s),\; 0.85,\; 1.48\right)
$$

com multiplicadores calibrados para fluência natural em Português do Brasil:
- $m(\text{Slow}) = 0.85$ (pausado e cristalino, nunca arrastado — resulta em $\approx 0.96\times$–$1.00\times$)
- $m(\text{Normal}) = 1.00$ (ritmo conversacional fluido — resulta em $1.10\times$–$1.18\times$ sobre a base OneCore)
- $m(\text{Fast}) = 1.15$ (dinâmico e ágil — resulta em $1.26\times$–$1.35\times$)

E parâmetros base por persona:
- **Lalá Jovem:** $r_0 = 1.17$, $\text{pitch} = +13\%$ (WinRT `AudioPitch = 1.13`), base feminina OneCore (`Maria` / Natural)
- **Lucas Jovem:** $r_0 = 1.15$, $\text{pitch} = +14\%$ (WinRT `AudioPitch = 1.14`), base masculina OneCore (`Daniel` / Natural)
- **Bia Suave:** $r_0 = 1.10$, $\text{pitch} = +3\%$ (WinRT `AudioPitch = 1.03`), base feminina OneCore (`Maria` / Natural) com cadência de contação de histórias.

### 1.2 Pipeline DSP de Escultura Vocal (`VoiceProsodyDsp`)
Dado o sinal PCM de entrada $x[n] \in [-1, 1]$ à taxa $f_s$ (tipicamente 16 kHz ou 22.05 kHz):

1. **Corte Inteligente de Silêncio (Zero Drag Latency):**
   Calcula-se a energia RMS em janelas de $W = \lfloor 0.008 f_s \rfloor$ amostras (8 ms):
   $$
   E_k = \sqrt{\frac{1}{W} \sum_{i=0}^{W-1} x[kW + i]^2}
   $$
   Encontram-se o primeiro índice $n_{\text{start}}$ e o último índice $n_{\text{end}}$ com $E_k > \tau_{\text{sil}} = 0.012$, preservando margem acústica de 18 ms no início e 35 ms no fim. Isso remove os 250–450 ms de silêncio morto inseridos pelo motor do sistema operacional.

2. **Filtros Biquad IIR em Cascata (Presença Juvenil e Clareza Fonêmica):**
   Cada filtro de segunda ordem segue a forma direta transposta II:
   $$
   H(z) = \frac{b_0 + b_1 z^{-1} + b_2 z^{-2}}{1 + a_1 z^{-1} + a_2 z^{-2}}
   $$
   - **Estágio A — High-Pass (Butterworth, $f_c = 105\text{ Hz}, Q = 0.707$):** elimina ressonância grave opaca ("voz abafada/velha").
   - **Estágio B — Presence/Air High-Shelf ($f_c \in [2.2, 2.9]\text{ kHz}$, ganho $G \in [+1.5, +2.8]\text{ dB}$):** realça formantes superiores ($F_2, F_3$) responsáveis pela nitidez de consoantes surdas/sonoras (`P/B`, `F/V`, `T/D`) e pelo brilho vocal juvenil.
   - **Estágio C — Gentle De-Harsh Low-Pass / De-Esser Shelf ($f_c = 6.2\text{ kHz}$, $G = -1.5\text{ dB}$ na Bia Suave):** suaviza sibilâncias metálicas de TTS.

3. **Normalização RMS + Soft-Knee Limiter + Micro-Envelope Anti-Click:**
   $$
   y[n] = \tanh\!\left(\frac{g_{\text{rms}} \cdot x_{\text{eq}}[n]}{0.92}\right) \cdot 0.92 \cdot w_{\text{env}}[n]
   $$
   onde $g_{\text{rms}} = \min\!\left(\frac{0.22}{\text{RMS}(x_{\text{eq}}) + \epsilon},\; 3.5\right)$ e $w_{\text{env}}[n]$ aplica rampa cosseno de 6 ms nas bordas.

---

## 2. Etapa 1 (Base para Etapas 2–4) — Núcleo Físico Variacional (Dojo) & Dinâmica Desacoplada (OrbiSim)

### 2.1 Integrador Variacional Linear e Rotacional (Dojo, `arXiv:2203.00806v5`, Eqs. 16–18)
Em vez de Euler explícito (que injeta energia espúria e diverge em framerates variáveis), discretizamos o Princípio da Mínima Ação de Hamilton pelo esquema de ponto médio com passo $h$:

$$
m \frac{p_{k+1} - 2p_k + p_{k-1}}{h} - h m g - h f_{\text{ext}}(p_k, v_k) - j_{\text{contact}} = 0
$$

Com velocidade implícita $v_k = \frac{p_k - p_{k-1}}{h}$ e amortecimento exato exponencial para oscilações naturais de UI/3D (molas de cartas, pulos do avatar, balanço de palmeiras), obtemos atualização incondicionalmente estável para qualquer $h \in [1/144, 1/20]\text{ s}$:

$$
\text{Mola Variacional 1D/2D:} \quad p_{k+1} = \frac{(2 - h^2 \omega_0^2)\,p_k - (1 - \zeta \omega_0 h)\,p_{k-1} + h^2 \omega_0^2\,p_{\text{target}}}{1 + \zeta \omega_0 h}
$$

onde $\omega_0 = 2\pi f_0$ é a frequência natural e $\zeta \in (0, 1.5]$ é a razão de amortecimento ($\zeta < 1$: saltitante lúdico; $\zeta = 1$: criticamente amortecido suave).

Para orientação 3D sem *gimbal lock*, atualizamos o quatérnio unitário $q \in \mathbb{H}$ via mapa exponencial de três parâmetros $\psi_+ \in \mathbb{R}^3$ (Dojo Eq. 18):

$$
q_{k+1} = q_k \otimes \begin{bmatrix}\sqrt{1 - \|\psi_+\|_2^2} \\ \psi_+\end{bmatrix}, \qquad \|\psi_+\|_2 < 1
$$

### 2.2 Contato Suave Parametrizado por $\kappa$ (Dojo, Eq. 26)
Para distância assinada ao solo/limite $\phi(p) = p_y - y_{\text{floor}}$, a complementaridade relaxada pelo parâmetro de caminho central $\kappa > 0$:

$$
\gamma \cdot \phi(p) = \kappa, \qquad \gamma \ge 0,\; \phi(p) \ge 0
$$

gera uma força repulsiva analítica $C^\infty$ sem descontinuidades:

$$
\gamma(\phi; \kappa) = \frac{1}{2}\left(k_c \max(0, -\phi) + \sqrt{(k_c \phi)^2 + 4\kappa}\right) - \frac{k_c \phi}{2}
$$

- **$\kappa$ alto ($\kappa \in [0.05, 0.25]$):** toque elástico e macio (cartas quicando, balões flutuando, tampa do baú abrindo com charme).
- **$\kappa$ baixo ($\kappa \to 10^{-4}$):** contato preciso e firme (pés da Lalá aterrissando sobre cada estação do mapa espacial de fases da ilha sem penetrar o solo).

### 2.3 Separação Dinâmica–Visão (OrbiSim, `arXiv:2605.16395v2`, Eqs. 1–3)
Cada objeto animado $i$ possui:
- **Estado físico mutável:** $x_t^{(i)} = (p_t, p_{t-1}, q_t, \omega_t, \text{scale}_t)$
- **Atributos estáticos:** $\bar{x}^{(i)} = (m_i, \omega_{0,i}, \zeta_i, \kappa_i, \text{restitution}_i)$
- **Configuração global do mundo:** $\bar{x}_w = (g, \text{wind}_t, \text{time}_t)$

O passo físico $\hat{x}_t = f_{\text{dyn}}(x_{t-1}, a_{t-1}, \bar{x}, \bar{x}_w)$ executa em sub-passos determinísticos independentes da camada gráfica, que apenas consome poses interpoladas para desenhar.

### 2.4 Curvas Bézier Cúbicas Parametrizadas por Comprimento de Arco (Base da Etapa 3 — Mapa Espacial de Fases)
Uma trilha entre duas fases é uma curva Bézier cúbica:

$$
B(u) = (1-u)^3 P_0 + 3(1-u)^2 u P_1 + 3(1-u) u^2 P_2 + u^3 P_3, \qquad u \in [0, 1]
$$

Como a parametrização ingênua em $u$ varia a velocidade linear, pré-computamos uma **Tabela LUT de Comprimento de Arco** de $M = 64$ amostras:

$$
s_k = \sum_{j=1}^{k} \|B(j/M) - B((j-1)/M)\|_2, \qquad L = s_M
$$

A inversão $s \mapsto u(s)$ é resolvida em $O(\log M)$ via busca binária + interpolação linear, garantindo **velocidade constante** do avatar caminhando nas ilhas e espaçamento perfeitamente uniforme de pedrinhas/pegadas ao longo do caminho!

---

## 3. Etapa 2 — Matemática do Motor Gráfico Smooth & Materiais Shared-Decoder

### 3.1 Decodificação Compacta BCF1 com Deslocamento Sub-Pixel (`2506.06040v1`)
Dado um conjunto de $K=4$ texturas latentes compactas $T_0..T_3$ em resoluções decrescentes $(W, W/2, W/4, W/8)$:

$$
\mathbf{x}(u,v) = \big[\, T_0(u,v),\; T_1(u + \tfrac{0.5}{W_1}, v + \tfrac{0.5}{H_1}),\; T_2(u,v),\; T_3(u + \tfrac{0.5}{W_3}, v + \tfrac{0.5}{H_3}) \,\big] \in \mathbb{R}^{16}
$$

O deslocamento de meio texel nas texturas ímpares quebra o alinhamento de fronteiras de blocos $4\times 4$ e elimina artefatos de quadriculado.

### 3.2 Decoder MLP Compartilhado por Bioma (`2608.27888v1` & `2606.26913v1`) — Calibrado para iGPU (8 GB RAM)
Para o bioma $g \in \{1..5\}$, todos os materiais compartilham o mesmo decoder MLP de 1 camada oculta com ativação **`LeakyReLU(0.1)`** ($\sigma(z) = \max(z, 0.1z)$, zero instruções `exp()`, seguindo `2608.27888v1` §4) e largura $D_h = 16$:

$$
\mathbf{h} = \text{LeakyReLU}_{0.1}\!\left(W_1^{(g)}\,\mathbf{x}(u,v) + \mathbf{b}_1^{(g)}\right) \in \mathbb{R}^{16}, \qquad \hat{\mathbf{f}} = \mathbf{s}_m \odot \left(W_2^{(g)}\,\mathbf{h} + \mathbf{b}_2^{(g)}\right) + \boldsymbol{\mu}_m
$$

onde $\hat{\mathbf{f}} = (\text{Albedo}_{rgb}, \text{Normal}_{xy}, \text{Roughness}, \text{AO})$ e $(\mathbf{s}_m, \boldsymbol{\mu}_m)$ corrigem a média e variância específicas do material $m$ após a decodificação (Seção 4.1 de `2606.26913v1`).

**Regime de Execução por Hardware (`HardwareTierAdvisor`):**
- **Vídeo Integrado / 8 GB RAM (`Eco` & `Equilibrado` — Padrão):** O MLP acima é avaliado **uma única vez durante a tela de carregamento da ilha** sobre o grid do Atlas (`512×512` em `Eco`, `< 8 ms` uma vez), gravando $\hat{\mathbf{f}}$ em `RenderTexture2D` (~2 MB VRAM). Em gameplay a 60 FPS, cada fragmento faz apenas **1 leitura bilinear + shading analítico (~26 ops ALU → ≤ 6,0 ms/frame em Intel UHD 600)**!
- **GPU Dedicada (`High`, ≥ 12 GB RAM):** Avaliação em tempo real por pixel com $\mathcal{D}(X) = 0$ (divergência nula por bioma).

Como toda a ilha usa o mesmo $g$, a métrica de divergência de threads de Matai et al. (`2608.27888v1`, Eq. 1):

$$
\mathcal{D}(X) = \frac{1}{nm}\sum_{i=1}^{n}\sum_{j=1}^{m} |X_{ij} - 1| = 0
$$

é **identicamente zero**! Quando o pipeline offline treinar decodificadores compartilhados, aplica-se a agenda de congelamento gradual por cosseno (`2608.27888v1`, Alg. 1):

$$
\lambda(e) = \frac{1}{2}\!\left(1 + \cos\!\left(\pi \cdot \text{clamp}\!\left(\frac{e - e_{\text{start}}}{T_{\text{freeze}}}, 0, 1\right)\right)\right)
$$

### 3.3 Anti-Aliasing Smooth SDF 2D, *Smooth Minimum* CSG (`smin`) & Cartas com Inclinação 3D
Para um cartão arredondado de meia-largura $\mathbf{b}$ e raio $r$, a função de distância assinada exata é:

$$
d(\mathbf{p}) = \|\max(|\mathbf{p}| - \mathbf{b} + r,\; 0)\|_2 + \min(\max(q_x, q_y), 0) - r, \qquad \alpha = 1 - \text{smoothstep}\!\left(-\tfrac{1}{2}\text{fwidth}(d),\; +\tfrac{1}{2}\text{fwidth}(d),\; d(\mathbf{p})\right)
$$

Para compor formas orgânicas (nuvens, folhas, animais e gotas) sem tesselação pesada, aplica-se o *Smooth Minimum* polinomial (Quilez):

$$
\text{smin}_k(a, b) = \min(a, b) - \frac{\max(k - |a - b|,\; 0)^2}{4k}
$$

A mesma avaliação de $d(\mathbf{p})$ fornece contorno, sombra difusa gaussiana e brilho interno em **1 quad (2 triângulos)**, eliminando MSAA 4× em 2D. A inclinação tátil da carta usa ângulos $(\theta_x, \theta_y)$ governados por `VariationalSpring2D` em resposta ao cursor, projetando brilho especular (foil sheen) proporcional a $\max(0, \mathbf{n}(\theta_x, \theta_y) \cdot \mathbf{h}_{\text{light}})^{12}$.

### 3.4 Arquitetura DOD (*SoA Zero-Alloc*), Inercialização Criticamente Amortecida, Passo Fixo & *Adaptive Frame Pacing*
1. **Layout *Structure of Arrays* (SoA) Alinhado a 64 B (SIMD):**
   Cada campo ativo (`PosX`, `PosY`, `VelX`, `VelY`, `Phase`, `ColorPacked`) reside em vetor contíguo pré-alocado de capacidade fixa ($N \le 2048$, ~128 KB totais) com endereço unitário $\text{addr}(x_i) = \text{base}_x + 4i$ (16 floats por linha de cache L1), atualizado por `Vector<float>` sem alocações GC (0 B/frame).
2. **Inercialização por Mola Criticamente Amortecida (Bollo 2016/2018; Holden 2020):**
   Na transição de estado de animação em $t_0$ com offset inicial $\Delta x_0 = x_{\text{old}} - x_{\text{new}}$ e $\Delta v_0 = v_{\text{old}} - v_{\text{new}}$:
   $$
   \Delta x(t) = e^{-\omega t}\big(\Delta x_0 + (\Delta v_0 + \omega \Delta x_0)\,t\big), \qquad \omega = \frac{2}{\tau_{\text{half}}}
   $$
   garantindo continuidade $C^1$ em $O(1)$ avaliando apenas o novo estado ativo.
3. **Loop de Passo Fixo com Acumulador, Interpolação Visual e Ponto Fixo Q16.16 (Fiedler 2004):**
   $$
   \text{accum} \leftarrow \text{accum} + \min(dt_{\text{frame}}, 0.05\text{ s}), \qquad x_{\text{render}} = \text{lerp}\!\left(x_{\text{prev}},\; x,\; \frac{\text{accum}}{h_{\text{fix}}}\right), \qquad h_{\text{fix}} = \frac{1}{60}\text{ s}
   $$
   Operações determinísticas críticas utilizam `Fixed16` (`int32`, escala $2^{16}$, produto `(int)(((long)a * b) >> 16)`) e ordem estrita por ID de entidade.
4. **Controlador Preditivo de *Frame Pacing* (EWMA + Histerese):**
   $$
   \hat{T}_k = \beta\,T_k + (1 - \beta)\,\hat{T}_{k-1} \quad (\beta = 0.15)
   $$
   Degrada 1 degrau (de 4 degraus não-invasivos) quando $\hat{T}_k > 13.5\text{ ms}$ por 12 frames (antes do limite de $16.67\text{ ms}$!) e recupera apenas quando $\hat{T}_k < 10.5\text{ ms}$ por 180 frames, ajustando `glViewport`/UV sobre o mesmo `RenderTexture2D` sem realocação.

---

## 4. Etapa 3 — Mapa Espacial de Fases em Grafo, Cinemática IK/FABRIK, Física XPBD, *Flow Fields* & *Radiance Cascades 2D*

### 4.1 Mapa Panorâmico Interativo de Fases e Trilhas em Grafo Acíclico Dirigido
Cada ilha $w$ desdobra-se em um **mapa espacial panorâmico interativo** onde o progresso de leitura da criança é visualizado diretamente no terreno ilustrado como um grafo acíclico dirigido $G_w = (V_w, E_w)$ com nós sequenciais, ramificações de remediação e caminhos bônus desbloqueáveis:
- Cada estação/nó $v \in V_w$ define: posição 2D normalizada no terreno, tipo (`Regular` para a trilha principal, `Remediation` para pontes de reforço fonológico, `Bonus` para desvios secretos de estrelas e `BossGate` para o portão integrador da ilha), lista de `SkillId`, `ExerciseType` preferencial, bandeirinha de conclusão animada e critério de estrelas ($1\star \ge 60\%$, $2\star \ge 80\%$, $3\star \ge 95\%$ sem dicas).
- Cada trilha/aresta $e = (u, v) \in E_w$ armazena uma `CubicBezierPath2D` com tabela LUT de comprimento de arco, estilização visual do bioma (pegadas na areia, passarelas de madeira, paralelepípedos, pontes pênseis, trilha luminosa) e estado visual (`Locked`, `Unlocking(t)` com construção animada da ponte/pedras, `Open`).
- O caminhar do avatar de $u$ até $v$ calcula a menor rota em $G_w$ (BFS), avança $s(t) = s_0 + v_{\text{walk}} t$ em velocidade linear constante sobre cada aresta e soma arco de pulo variacional $\Delta y = A_{\text{hop}} |\sin(\pi s / \lambda_{\text{step}})|$, inclinando-se suavemente na tangente da curva.

### 4.2 Cinemática Inversa Analítica (2-Bone IK) e FABRIK Multi-Cadeia (Aristidou & Lasenby, 2011)
- **2-Bone IK Analítico:** para segmentos $(L_1, L_2)$ e distância ao alvo $D = \text{clamp}(\|\mathbf{t} - \mathbf{p}_0\|, |L_1 - L_2| + \epsilon, L_1 + L_2 - \epsilon)$, os ângulos articulares são resolvidos em $O(1)$ pela Lei dos Cossenos:
  $$
  \cos\theta_1 = \frac{L_1^2 + D^2 - L_2^2}{2 L_1 D}, \qquad \cos\theta_2 = \frac{L_1^2 + L_2^2 - D^2}{2 L_1 L_2}
  $$
- **FABRIK (2–4 iterações):** alterna passe para frente (ponta $\to$ raiz) e para trás (raiz $\to$ ponta) preservando comprimentos $d_i$:
  $$
  \mathbf{p}'_i = \mathbf{p}'_{i+1} + d_i\,\frac{\mathbf{p}_i - \mathbf{p}'_{i+1}}{\|\mathbf{p}_i - \mathbf{p}'_{i+1}\|_2}
  $$

### 4.3 Dinâmica Estendida Baseada em Posição (*XPBD* — Macklin & Müller 2016/2020)
Com 4 sub-passos ($h = \Delta t / 4$) e 1 iteração por sub-passo, cada restrição $C_j(\mathbf{x}) = 0$ com compliance física $\tilde{\alpha}_j = \alpha_j / h^2$ aplica:

$$
\Delta \lambda_j = \frac{-C_j(\mathbf{x}) - \tilde{\alpha}_j \lambda_j}{\sum_i w_i \|\nabla_{\mathbf{x}_i} C_j\|^2 + \tilde{\alpha}_j}, \qquad \Delta \mathbf{x}_i = w_i\,\Delta \lambda_j\,\nabla_{\mathbf{x}_i} C_j
$$

### 4.4 *Flow Fields* em $O(1)$ & *Spatial Hashing* (Treuille 2006; Teschner 2003)
Em uma grade fixa $32\times 18$ (576 células, ~4,6 KB), áreas ocupadas por cartas/palavras recebem custo elevado; computa-se o potencial $\Phi(x,y)$ via Dijkstra apenas quando o layout muda e extrai-se $\mathbf{v}(x,y) = -\nabla\Phi / \|\nabla\Phi\|$ em $O(1)$ para toda a fauna decorativa. Consultas espaciais locais (colisão e *Areia Mágica*) usam tabela hash fixa de 512 buckets sem ponteiros:

$$
h(i_x, i_y) = \big((i_x \cdot 73856093) \oplus (i_y \cdot 19349663)\big) \bmod M
$$

### 4.5 Iluminação Global 2D — *Radiance Cascades 2D* (Sannikov 2023–2024)
Sobre buffer reduzido `320×180` dividido em 3 cascatas hierárquicas (~1,2 MB VRAM), mesclando intervalos de fora para dentro:

$$
L_{c}(\mathbf{x}, \theta) = L_{\text{local},c}(\mathbf{x}, \theta) + T_{c}(\mathbf{x}, \theta) \cdot \text{BilinearMerge}\!\left(L_{c+1}(\mathbf{x}, \theta)\right)
$$

gerando luz indireta 2D sem ruído (fogueira, vaga-lumes, brilho mágico) em < 1,2 ms GPU (com desligamento gracioso no Nível 2 do `AdaptiveFramePacer`).

---

## 4B. Etapa 3.5 — Nivelamento Gráfico 5-Perfis (*Performance-First*), Auto-Detecção GPU & Dioramas Retidos (`ADR-0011`)

### 4B.1 Classificação Determinística da GPU Local & Resolução de Perfil
Seja o vetor de telemetria de hardware $\mathbf{h} = (R_{\text{RAM}},\; C_{\text{cores}},\; g_{\text{renderer}},\; g_{\text{vendor}})$. O classificador determinístico $Q_{\text{gpu}}(\mathbf{h}) \in \{0:\text{Low},\; 1:\text{Medium},\; 2:\text{High},\; 3:\text{Ultra}\}$ aplica composição mínima segura (*conservative RAM cap*):

$$
Q_{\text{auto}}(\mathbf{h}) = \min\!\Big(Q_{\text{gpu}}(g_{\text{renderer}}, g_{\text{vendor}}),\; Q_{\text{ram}}(R_{\text{RAM}})\Big), \qquad
Q_{\text{ram}}(R) = \begin{cases}
0\;(\text{Low}), & R < 7.0\text{ GB} \\
1\;(\text{Medium}), & 7.0 \le R < 11.5\text{ GB} \\
2\;(\text{High}), & 11.5 \le R < 15.0\text{ GB} \\
3\;(\text{Ultra}), & R \ge 15.0\text{ GB}
\end{cases}
$$

garantindo que qualquer PC de **8 GB RAM com vídeo integrado básico** inicie exatamente na linha de base **`Medium`**.

### 4B.2 Governador Dinâmico *Performance-First* sobre EWMA + P95
Sobre o vetor de recursos ativos $\mathbf{F}(q) \in \{0,1\}^K \times \mathbb{R}_+$ definido pelo perfil base $q$ e pelo nível de proteção dinâmico $d \in \{0..4\}$:

$$
d_{k+1} = \begin{cases}
\min(4,\; d_k + 1), & \text{se } (\hat{T}_k > 13.8\text{ ms} \lor T_{\text{P95},k} > 16.2\text{ ms}) \text{ por } 18\text{ frames} \\
\max(0,\; d_k - 1), & \text{se } (\hat{T}_k < 10.2\text{ ms} \land T_{\text{P95},k} < 12.5\text{ ms}) \text{ por } 240\text{ frames} \\
d_k, & \text{caso contrário}
\end{cases}
$$

A projeção $\mathbf{F}_{\text{efetivo}} = \mathcal{P}(\mathbf{F}(q), d_k)$ desativa recursos estritamente em ordem crescente de impacto pedagógico (*micro-atmosfera* $\to$ *reflexos* $\to$ *RC 2D* $\to$ *escala 3D*), mantendo a invariante $\text{LexendScale} \equiv 1.0$ para todos os valores de $(q, d_k)$.

### 4B.3 Composição Retida Multi-Camada de Dioramas (`RetainedBackdropCache`)
As $L_{\text{est}}$ camadas estáticas de alta complexidade artística de um bioma $b$ (perspectiva atmosférica $C_{\text{atmo}}(z) = \text{lerp}(C_{\text{local}}, C_{\text{horiz}}, 1 - e^{-\kappa z})$, arquitetura cultural e sombreamento de terreno) são cozidas **uma única vez** em uma textura residente única por bioma:

$$
I_{\text{frame}}(\mathbf{x}, t) = \underbrace{B_b^{\text{retido}}(\mathbf{x})}_{\text{1 draw call (~0,1 ms)}} \oplus \sum_{\ell \in \mathcal{L}_{\text{din}}(q, d_k)} M_{b,\ell}(\mathbf{x} - \mathbf{p}_\ell \cdot \Delta_{\text{cam}},\; t) \oplus L_{\text{RC2D}}(\mathbf{x}, t)
$$

onde o custo de memória de $B_b^{\text{retido}}$ é $4 \cdot W_q H_q$ bytes (`3,68 MB` em `Medium 1280×720`, liberado imediatamente na troca de bioma sob *Single-Biome Residency*), permitindo fundos densos com sombras projetadas e reflexos mantendo **≤ 4,8 ms GPU** em GPUs integradas básicas.

---

## 5. Etapa 4 — Geometria Compacta, SH L2, Vento GPU/DQS, UMA Ring Buffer, TAA 3D & Oceano Gerstner

### 5.1 Vértices Compactos de 16 Bytes (*Octahedral Normals* & *Smallest-Three Quaternions*)
Cada normal unitária $\mathbf{n} \in S^2$ é projetada no octaedro $L_1$ e quantizada em `int8×2` (**2 bytes**, Cigolle et al. 2014):

$$
\mathbf{p} = \frac{(n_x, n_y)}{|n_x| + |n_y| + |n_z|}, \qquad \mathbf{e} = \begin{cases}\mathbf{p}, & n_z \ge 0 \\ (1 - |p_y|)\,\text{sign}(p_x),\; (1 - |p_x|)\,\text{sign}(p_y), & n_z < 0\end{cases}
$$

reduzindo o vértice 3D para **16 bytes alinhados** (`pos_half3` 6 B + `octNormal` 2 B + `uv_unorm16` 4 B + `color_rgba8` 4 B = −66% de tráfego na UMA). Poses de rotação armazenadas usam **Smallest-Three Quaternions** (2 bits de índice + 3×10 bits em $[-1/\sqrt{2}, 1/\sqrt{2}]$ = **4 bytes**).

### 5.2 Shading Estilizado de Ilhas + Harmônicos Esféricos L2 (108 Bytes/Ilha — Ramamoorthi & Hanrahan 2001)
Substituindo o termo hemisférico simples por irradiância completa de céu, sol e rebote da água comprimida em 9 coeficientes RGB (`108 B/ilha`, ~12 FMAs):

$$
E_{\text{SH}}(\mathbf{N}) = \mathbf{c}_0 + \mathbf{c}_1 N_y + \mathbf{c}_2 N_z + \mathbf{c}_3 N_x + \mathbf{c}_4 N_x N_y + \mathbf{c}_5 N_y N_z + \mathbf{c}_6(3N_z^2 - 1) + \mathbf{c}_7 N_x N_z + \mathbf{c}_8(N_x^2 - N_y^2)
$$
$$
I_{\text{diff}} = \text{smoothstep}\!\left(-0.15,\; 0.75,\; \frac{\mathbf{N}\cdot\mathbf{L} + 0.35}{1.35}\right), \qquad I_{\text{rim}} = (1 - \max(\mathbf{N}\cdot\mathbf{V}, 0))^{3.2} \cdot \mathbf{C}_{\text{sun}}
$$
$$
\mathbf{C}_{\text{final}} = \text{lerp}\!\left(\text{Albedo} \cdot (0.52\,E_{\text{SH}}(\mathbf{N}) + 0.68\,I_{\text{diff}}\,\mathbf{C}_{\text{sun}}) + 0.28\,I_{\text{rim}},\; \mathbf{C}_{\text{fog}},\; 1 - e^{-(\text{dist}/\sigma_{\text{fog}})^2}\right)
$$

### 5.3 Vento Botânico 100% em Vertex Shader & *Dual Quaternion Skinning* (DQS)
- **Vento Botânico (0,00 ms CPU — Habel et al. 2007):** atributos codificados em `vertexColor` (`R = rigidez`, `G = fase`, `B = amplitude`):
  $$
  \Delta \mathbf{p} = R^2\,\mathbf{W}_{\text{bend}}(t) + B\,\mathbf{n}_{\text{leaf}}\,\sin\!\left(\omega_{\text{flutter}} t + 2\pi G\right)
  $$
- **Dual Quaternion Skinning (Kavan et al. 2007/2008):** mistura normalizada de quatérnios duais $\hat{q} = q_r + \varepsilon q_d$ (**8 floats/osso** vs. 16 de matriz $4\times 4$), preservando volume orgânico no boto-cor-de-rosa e na Lalá 3D.

### 5.4 Culling Hierárquico, Anel Triplo UMA & *Variance-Clipped TAA* Exclusivo do Passe 3D
- **Instance Ring Buffer UMA:** 3 fatias em anel (`Slice_k = [(k mod 3)·B, ((k mod 3)+1)·B)`, ~768 KB totais) com `GL_ARB_buffer_storage` + `glFenceSync` (fallback *buffer orphaning*).
- **Culling Antecipado:** Frustum SIMD + Cone de Normais ($\mathbf{v}\cdot\mathbf{c}_{\text{cone}} > \sin\alpha$) + mini Hi-Z (`64×36 → 16×9`).
- **TAA *Variance-Clipped* só no passe 3D (Salvi 2016):** jitter sub-pixel Halton(2, 3) + acumulação em espaço **YCoCg** recortada pela elipse $3\times 3$:
  $$
  \mathbf{C}_{\text{min/max}} = \boldsymbol{\mu}_{3\times 3} \pm \gamma \boldsymbol{\sigma}_{3\times 3}, \qquad \mathbf{C}_t = (1 - \alpha)\,\text{Clip}(\mathbf{C}_{t-1}, \mathbf{C}_{\text{min}}, \mathbf{C}_{\text{max}}) + \alpha\,\mathbf{C}_{\text{curr}}
  $$
  com 5-tap CAS leve; **tipografia 2D Lexend e UI são compostas por cima em `1.0×` nativo**, garantindo zero borrão para dislexia!

### 5.5 Ondas Gerstner Econômicas (Adaptativas: 2 Oitavas Eco / 4 Oitavas High)
$$
\mathbf{P}(x,z,t) = \begin{pmatrix}x \\ 0 \\ z\end{pmatrix} + \sum_{k=1}^{K_{\text{tier}}} \begin{pmatrix}Q_k A_k D_{k,x}\cos(\omega_k \mathbf{D}_k\cdot\mathbf{p} + \phi_k t) \\ A_k \sin(\omega_k \mathbf{D}_k\cdot\mathbf{p} + \phi_k t) \\ Q_k A_k D_{k,z}\cos(\omega_k \mathbf{D}_k\cdot\mathbf{p} + \phi_k t)\end{pmatrix}, \qquad K_{\text{tier}} = \begin{cases}2, & \text{Eco (40×28 grid)} \\ 4, & \text{High (72×48 grid)}\end{cases}
$$

---

## 6. Etapa 5 — IA Determinística (Utility/HTN/INT8), Motor Híbrido BKT-Elo/IRT & Google Gemma 3 Local

### 6.1 *Utility AI* (IAUS) & Planejador *HTN* Pedagógico (< 0,03 ms)
Para cada ação candidata $a$ de tutoria da Lalá avaliada por $k$ considerações normalizadas $x_i \in [0, 1]$ (Mark & Lewis, 2015):

$$
P_a = \prod_{i=1}^{k} f_i(x_i), \qquad U(a) = P_a \cdot \left(1 + \left(1 - \frac{1}{k}\right)(1 - P_a)\right) + b_{\text{hyst}}\,\mathbb{1}[a = a_{\text{prev}}]
$$

com bônus de histerese $b_{\text{hyst}} = 0.08$ impedindo oscilação. O planejador **HTN** decompõe objetivos pedagógicos em sub-tarefas concretas validadas por pré-condições de `WorldState`.

### 6.2 Atualização Bayesiana (BKT) + Calibração Contínua Elo/IRT (Pelánek 2016)
Integra o núcleo BKT $(P(L_0), P(T), P(G), P(S))$ à atualização logística $O(1)$ de habilidade da criança $\theta_c$ e dificuldade empírica do item $b_j$:

$$
P(\text{acerto} \mid \theta_c, b_j, a_j) = c_j + \frac{1 - c_j}{1 + e^{-a_j(\theta_c - b_j)}}, \qquad \theta_c \leftarrow \theta_c + \frac{U}{1 + W\,n_c}(r - P), \qquad b_j \leftarrow b_j - K_b(r - P)
$$

selecionando desafios na Zona de Desenvolvimento Proximal $P \in [0.72, 0.85]$.

### 6.3 Inferência Neural Pura em Inteiros INT8 (< 1 KB `sbyte[]`, < 0,005 ms — Jacob et al., CVPR 2018)
Um micro-classificador cognitivo (`16 → 24 → 6`, ~550 pesos quantizados pelo esquema afim $r = S(q - Z)$) executa 100% em aritmética inteira (`int32` acumulador + multiplicador fixo $M_0$ e *bit-shift* $n$, sem ponto flutuante!):

$$
q_{\text{out}} = Z_{\text{out}} + \text{RoundShift}\!\left(M_0 \sum_{j}(q_{w,j} - Z_w)(q_{x,j} - Z_x),\; n\right)
$$

classificando instantaneamente 6 estados (*Fluxo Ideal*, *Fadiga Visual*, *Hesitação Auditiva*, *Chute Impulsivo*, *Pronto para Avançar*, *Precisa de Pausa*) sem nenhum LLM carregado!

### 6.4 Arquitetura de Guardrails & Orçamento 8 GB RAM para Google Gemma 3 (270M Local)
A geração criativa assíncrona via `LLamaSharp` utiliza **Gemma 3 270M-it (Q4_K_M ≈ 175 MB, `ContextSize = 512`, `GpuLayerCount = 0` em iGPU, `Threads ≤ 2` em prioridade `BelowNormal`, auto-descarga após 90 s ocioso → pico ≤ 480 MB RAM total)** e nunca vai diretamente à tela da criança. Toda saída $y_{\text{llm}}$ passa por verificação SHA-256 do modelo na carga e por um pipeline determinístico de verificação em C# puro:

$$
\text{Output} = \begin{cases}
y_{\text{llm}}, & \text{se } V_{\text{safety}}(y) \land V_{\text{ptBR}}(y) \land V_{\text{syllable}}(y, \mathcal{V}_{\text{child}}) \land V_{\text{length}}(y) \\
y_{\text{deterministic}}, & \text{caso contrário (ou se modelo GGUF ausente)}
\end{cases}
$$

garantindo latência zero na thread de renderização (execução assíncrona em fila de pré-aquecimento) e **100% de segurança infantil e rigor fonológico**.
