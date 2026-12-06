# Guia de Estilo Validável — *As Ilhas de Pindorama Sonora* (Etapa P-03 / `v2.3.0`)

> **Documento Oficial de Direção de Arte e Validação Humana (Gate P-03 — `ADR-0012` / `ADR-0015`)**
> **Como abrir no aplicativo:** Painel do Educador → Aba *Sistema & IA* → botão **Guia de Estilo (Piloto P-03)**, ou via linha de comando:
> `AlphaKids.exe --scene style_pilot` (Aba 1: Piloto 3D), `--scene style_pilot_cast` (Aba 2: Personagens) ou `--scene style_pilot_palette` (Aba 3: Paleta & Daltonismo).

---

## 1. Pilares da Linguagem Visual (*Gouache Tropical + Contorno de Tinta*)

1. **Fim do "Recorte de Papel":** Todos os cenários e marcos 3D usam malhas condicionadas (pacotes **CC0 1.0** e **MIT** auditados em `THIRD_PARTY_ASSETS.md` + heróis autorais da Léxikognos) renderizadas pelo mesmo shader **`toon_ink_pbr`** (3 bandas pintadas + SH L2 + sombra colorida por bioma + contorno quente *Inverted-Hull* `#2A2238`).
2. **Zoneamento Inviolável para Dislexia (BDA / WCAG AAA):**
   - **Zona A (Foco de Leitura):** fundo papel creme `#FBF5E6`, tinta `#1E2436` (contraste `> 13,5:1` em visão normal e nos 3 tipos de daltonismo), tipografia **Lexend `1,0×` nativa estritamente fora do FSR 1.0 e do TAA 3D**.
   - **Zona B (Moldura Interativa):** contornos quentes, sombras suaves de contato e feedback elástico.
   - **Zona C (Mundo Vivo Periférico):** terreno esculpido, oceano Gerstner, árvores com vento GPU e efeito ***Borrão Cinzento → Onda de Cor*** (suave e sem flashes fotossensíveis).
3. **Coerência 3D ↔ 2.5D (Preparação para `v4.0`):**
   - Convenção espacial congelada no pipeline offline: **`1,0 unidade lógica = 1 tile (32 × 32 px)`**.
   - A cena piloto permite alternar ao vivo entre **Perspectiva 3D (Mapas das Ilhas)** e **Ortográfica 2.5D (Prévia v4.0)** usando os mesmos ativos de `pindorama_meshes.akpak`.

---

## 2. Orçamento de Desempenho por Tier Gráfico (Verificado na `v2.3.0`)

| Tier Gráfico | LOD `.akpak` | Passe 3D / Upscaling | Contorno Ink | Texto Zona A | Meta Hardware |
|---|---|---|---|---|---|
| **`Low`** | `LOD3` (~30% tris) | `FSR 1.0 EASU` (`854×480` = `0,67×`) | 1-pass Rim-Ink (0 DC extra) | `1280×720` (`1,0×` nativo) | PCs antigos / iGPU legada |
| **`Medium` (Base Oficial)** | **`LOD2` (~48% tris)** | **`FSR 1.0 EASU+RCAS` (`960×540` = `0,75×`)** | **Inverted-Hull limpo** | **`1280×720` (`1,0×` nativo)** | **8 GB RAM + Intel UHD / Vega (`60 FPS`, `≤ 28 MB VRAM`)** |
| **`High`** | `LOD1` (~72% tris) | `TAA 3D + 5-tap CAS` (`1280×720`) | Inverted-Hull limpo | `1280×720` (`1,0×` nativo) | Iris Xe / GTX 1650+ |
| **`Ultra`** | `LOD0` (100% tris) | `TAA 3D + 5-tap CAS` (`1280×720`) | Inverted-Hull completo | `1280×720` (`1,0×` nativo) | GPUs dedicadas modernas |

---

## 3. Protocolo de Validação com 3 a 5 Crianças (Antes de Escalar para P-04/P-05)

Antes de construir em massa todas as 5 ilhas em terreno 3D, conduzir sessões rápidas de 5 minutos com 3 a 5 crianças (6 a 10 anos) usando `--scene style_pilot`:

1. **Reconhecimento de Silhueta (Aba 2 — Personagens):** cobrir os nomes e perguntar quem é cada personagem na caixa *Teste de Silhueta* (meta: reconhecimento imediato de Lalá, Lucas, Bia e Tico Tucano).
2. **Conforto de Leitura (Aba 1 — Zona A):** pedir à criança para ler o cartão **"FAROL DO A-E-I-O-U"** enquanto o cenário 3D gira ao fundo e a *Onda de Cor* expande — confirmar que o fundo não cansa nem disputa a atenção do texto.
3. **Encantamento & Claro/Escuro (Aba 1 — Onda de Cor):** acionar o botão *Ativar Borrão Cinzento* → *Disparar Onda de Cor!* e observar a reação emocional (a criança compreende intuitivamente que vencer traz as cores de volta sem ficar assustada?).
4. **Acessibilidade Cromática (Aba 3 — Daltonismo):** validar visualmente com um adulto/educador a alternância entre *Normal / Protanopia / Deuteranopia / Tritanopia* e os selos de contraste WCAG AAA.
