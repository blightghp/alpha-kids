# ADR-0012: Arquitetura Híbrida de Arte Estilizada (Meshes 3D CC0/MIT Condicionados + Shader Cartoon Ink + `.akpak`)

- **Status:** Aceito (Etapa P-03 — `v2.3.0`)
- **Substitui parcialmente:** `ADR-0003` (que impunha arte 100% procedural em código)
- **Alinhamento:** Plano Mestre `v2.1→v3.0`, Bíblia *As Ilhas de Pindorama Sonora* (`Doc 09`), expansão futura `v4.0/v4.1`

## Contexto

A vistoria humana de uso sobre a `v2.1.0` evidenciou que construir todos os cenários, marcos e objetos apenas por primitivas geométricas geradas em código confere aparência de "recorte de papel". Ao mesmo tempo, importar malhas 3D externas diretamente em runtime sem padronização cria risco de inconsistência estética ("asset flip"), explosão de triângulos em GPUs integradas (`8 GB / Intel UHD`) e riscos de propriedade intelectual.

## Decisão

1. **Política Estrita de Origem & Licenciamento:**
   - Somente pacotes com licença comercialmente irrestrita **CC0 1.0 Universal (Domínio Público)** (ex.: *KayKit* por Kay Lousberg) ou **MIT** (ex.: *KenneyNL*), somados a modelos autorais da Léxikognos, podem ingressar no pipeline.
   - Todo ativo externo é rastreado em `THIRD_PARTY_ASSETS.md` com URL oficial, autor, licença e hash **SHA-256**.
2. **Pipeline Offline Determinístico (`tools/asset-pipeline/condition_meshes.py`):**
   - Ingestão de `.gltf`/`.glb` + saneamento topológico (escala unificada `1 unidade = 1 tile 32×32 px`, pivô ancorado em `y = 0`).
   - Unificação de estilo obrigatória: remapeamento cromático para a **Paleta Gouache Pindorama** (`PindoramaPalette`, auditada sob Protanopia, Deuteranopia, Tritanopia e WCAG AAA), *Vertex Ambient Occlusion* analítico, pintura de canal de vento GPU `(windWeight, windPhase)` e cálculo de **normais suavizadas de contorno** (evitando rachaduras no *Inverted-Hull Ink Outline*).
   - **Decimação QEM (Garland & Heckbert)** gerando 4 níveis de detalhe (`LOD0 Ultra`, `LOD1 High`, `LOD2 Medium`, `LOD3 Low`).
   - Particionamento espacial em **meshlets** (`64–128` triângulos) com esferas delimitadoras para *frustum culling*.
   - Empacotamento no formato binário **`AKPK` (`.akpak`)** utilizando `CompactVertex16` (16 B/vértice), compressão ZLib (`RFC 1950`, zero dependência externa de NuGet) e integridade verificada por **SHA-256** antes da descompressão (proteção CWE-20/400/409).
3. **Shader Unificado *Cartoon Ink-Outline* (`Stylized3DShaderLibrary`):**
   - Sombreamento Gouache-Toon de 3 bandas + SH L2 + sombra colorida por bioma + passo opcional de contorno de tinta quente (`GL_FRONT` culling) usando a paleta da lore (`#2A2238` / `#2E241C`, nunca preto puro).
   - Uniforms opcionais `uGrayDesat`, `uColorWaveOrigin`, `uColorWaveRadius` e `uWaveSoftness` já integrados para a transformação ***Borrão Cinzento → Onda de Cor*** (custo zero quando desativados; prontos para `P-04`, `P-05` e `v4.0`).

## Consequências

- **Positivas:** salto visual imediato mantendo 100% de coerência artística entre mapas 3D (`P-04/P-05`) e fases 2.5D ortográficas (`v4.0`); carregamento `< 5 ms`; zero código `unsafe`; zero vulnerabilidades NuGet adicionais; instalador compacto (`< 45 MB` em `v2.3.0`, meta `≤ 95 MB` em `v3.0.0`).
- **Trade-offs:** manutenção do script offline `tools/asset-pipeline/condition_meshes.py` e do manifesto `THIRD_PARTY_ASSETS.md` a cada novo pacote incorporado.
