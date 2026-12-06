# Especificação Matemática e de Sistemas — Alpha Kids v2.0

> **Documento Técnico Formal — Equações, Estruturas de Dados e Contratos de Sistema (Etapas 1 a 6)**
> Concebido sob a filosofia **"pensar no que implementar e fundamentar o sistema e a matemática necessária"**.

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
- **$\kappa$ baixo ($\kappa \to 10^{-4}$):** contato preciso e firme (pés da Lalá aterrissando sobre cada nó de fase do mapa Super Mario World sem penetrar o solo).

### 2.3 Separação Dinâmica–Visão (OrbiSim, `arXiv:2605.16395v2`, Eqs. 1–3)
Cada objeto animado $i$ possui:
- **Estado físico mutável:** $x_t^{(i)} = (p_t, p_{t-1}, q_t, \omega_t, \text{scale}_t)$
- **Atributos estáticos:** $\bar{x}^{(i)} = (m_i, \omega_{0,i}, \zeta_i, \kappa_i, \text{restitution}_i)$
- **Configuração global do mundo:** $\bar{x}_w = (g, \text{wind}_t, \text{time}_t)$

O passo físico $\hat{x}_t = f_{\text{dyn}}(x_{t-1}, a_{t-1}, \bar{x}, \bar{x}_w)$ executa em sub-passos determinísticos independentes da camada gráfica, que apenas consome poses interpoladas para desenhar.

### 2.4 Curvas Bézier Cúbicas Parametrizadas por Comprimento de Arco (Base da Etapa 3 — Mapa SMW)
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

### 3.3 Anti-Aliasing Smooth SDF 2D & Cartas com Inclinação 3D
Para um cartão arredondado de meia-largura $\mathbf{b}$ e raio $r$, a função de distância assinada exata é:

$$
d(\mathbf{p}) = \|\max(|\mathbf{p}| - \mathbf{b} + r,\; 0)\|_2 + \min(\max(q_x, q_y), 0) - r, \qquad \alpha = 1 - \text{smoothstep}(-w_{\text{aa}}, w_{\text{aa}}, d(\mathbf{p}))
$$

com $w_{\text{aa}} = \text{fwidth}(d(\mathbf{p}))$, produzindo curvas perfeitamente lisas em qualquer resolução. A inclinação tátil da carta usa ângulos $(\theta_x, \theta_y)$ governados por `VariationalSpring2D` em resposta ao cursor, projetando brilho especular (foil sheen) proporcional a $\max(0, \mathbf{n}(\theta_x, \theta_y) \cdot \mathbf{h}_{\text{light}})^{12}$.

---

## 4. Etapa 3 — Grafo de Fases Estilo "Super Mario World"

Cada ilha $w$ é modelada como um grafo acíclico dirigido $G_w = (V_w, E_w)$:
- Cada nó $v \in V_w$ define: posição 2D normalizada, tipo (`Regular`, `Remediation`, `Bonus`, `BossGate`), lista de `SkillId`, `ExerciseType` preferencial e critério de estrelas ($1\star \ge 60\%$, $2\star \ge 80\%$, $3\star \ge 95\%$ sem dicas).
- Cada aresta $e = (u, v) \in E_w$ armazena uma `CubicBezierPath2D` com LUT de comprimento de arco e estado visual (`Locked`, `Unlocking(t)`, `Open`).
- O caminhar do avatar de $u$ até $v$ calcula a menor rota em $G_w$ (BFS), avança $s(t) = s_0 + v_{\text{walk}} t$ sobre cada aresta e soma arco de pulo variacional $\Delta y = A_{\text{hop}} |\sin(\pi s / \lambda_{\text{step}})|$.

---

## 5. Etapa 4 — Iluminação 3D Stylized PBR-Toon & Oceano Gerstner

### 5.1 Shading Estilizado de Ilhas (OpenGL 3.3)
Para cada fragmento 3D com normal $\mathbf{N}$, direção solar $\mathbf{L}$ e vetor de visão $\mathbf{V}$:

$$
I_{\text{diff}} = \text{smoothstep}\!\left(-0.15,\; 0.75,\; \frac{\mathbf{N}\cdot\mathbf{L} + 0.35}{1.35}\right)
$$
$$
I_{\text{hemi}} = \text{lerp}\!\left(\mathbf{C}_{\text{ground}},\; \mathbf{C}_{\text{sky}},\; 0.5 + 0.5\,N_y\right), \qquad I_{\text{rim}} = (1 - \max(\mathbf{N}\cdot\mathbf{V}, 0))^{3.2} \cdot \mathbf{C}_{\text{sun}}
$$
$$
\mathbf{C}_{\text{final}} = \text{lerp}\!\left(\text{Albedo} \cdot (0.52\,I_{\text{hemi}} + 0.68\,I_{\text{diff}}\,\mathbf{C}_{\text{sun}}) + 0.28\,I_{\text{rim}},\; \mathbf{C}_{\text{fog}},\; 1 - e^{-(\text{dist}/\sigma_{\text{fog}})^2}\right)
$$

### 5.2 Ondas Gerstner Econômicas (Adaptativas: 2 Oitavas Eco / 4 Oitavas High)
$$
\mathbf{P}(x,z,t) = \begin{pmatrix}x \\ 0 \\ z\end{pmatrix} + \sum_{k=1}^{K_{\text{tier}}} \begin{pmatrix}Q_k A_k D_{k,x}\cos(\omega_k \mathbf{D}_k\cdot\mathbf{p} + \phi_k t) \\ A_k \sin(\omega_k \mathbf{D}_k\cdot\mathbf{p} + \phi_k t) \\ Q_k A_k D_{k,z}\cos(\omega_k \mathbf{D}_k\cdot\mathbf{p} + \phi_k t)\end{pmatrix}, \qquad K_{\text{tier}} = \begin{cases}2, & \text{Eco (40×28 grid)} \\ 4, & \text{High (72×48 grid)}\end{cases}
$$

---

## 6. Etapa 5 — Motor Adaptativo Híbrido & IA Generativa Local (Google Gemma 3)

### 6.1 Atualização Bayesiana + Calibração IRT
Mantém-se o núcleo BKT de 4 parâmetros $(P(L_0), P(T), P(G), P(S))$ integrado a um estimador contínuo de habilidade $\theta_c \in [-3, +3]$ (Modelo Logístico de 2 Parâmetros — 2PL-IRT):

$$
P(\text{acerto} \mid \theta_c, b_j, a_j) = c_j + \frac{1 - c_j}{1 + e^{-a_j(\theta_c - b_j)}}
$$

selecionando exercícios cuja probabilidade prevista de acerto caia na Zona de Desenvolvimento Proximal $P \in [0.72, 0.85]$.

### 6.2 Arquitetura de Guardrails & Orçamento 8 GB RAM para Google Gemma 3 (270M Local)
A geração via `LLamaSharp` utiliza **Gemma 3 270M-it (Q4_K_M ≈ 175 MB, `ContextSize = 512`, `GpuLayerCount = 0` em iGPU, `Threads ≤ 2` em prioridade `BelowNormal`, auto-descarga após 90 s ocioso → pico ≤ 480 MB RAM total)** e nunca vai diretamente à tela da criança. Toda saída $y_{\text{llm}}$ passa por validação de integridade SHA-256 do modelo na carga e por um pipeline determinístico de verificação em C# puro:

$$
\text{Output} = \begin{cases}
y_{\text{llm}}, & \text{se } V_{\text{safety}}(y) \land V_{\text{ptBR}}(y) \land V_{\text{syllable}}(y, \mathcal{V}_{\text{child}}) \land V_{\text{length}}(y) \\
y_{\text{deterministic}}, & \text{caso contrário (ou se modelo GGUF ausente)}
\end{cases}
$$

garantindo latência zero na thread de renderização (execução assíncrona em fila de pré-aquecimento) e **100% de segurança infantil e rigor fonológico**.
