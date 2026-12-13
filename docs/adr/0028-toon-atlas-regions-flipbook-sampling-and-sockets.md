# ADR-0028: Atlas Toon — Arquivo de Regiões, Escala por Tier, Alfa Direto com *Bleed*, Flipbooks por Amostragem de Tempo e Sockets

- **Status:** Aceito (Programa de Repaginação Toon 2D — pacote TA-02)
- **Data:** 2026-12-09
- **Relaciona:** `ADR-0009` (determinismo), `ADR-0015` (*Hinted GC*), `ADR-0024` (flipbook primeiro), `ADR-0025` (manifesto), `ADR-0026` (tiers e orçamentos)

## Contexto

A TA-01 entregou o kit de UI procedural, os perfis de tier e as primitivas de movimento, mas nenhuma arte real
chegava à tela: faltavam o formato do atlas, o carregamento por tier com orçamento de memória, o tocador de
flipbooks e os sockets. A [arquitetura](../toon2d/02_ARQUITETURA_TOON2D.md#7-assets-memória-e-carregamento) já fixava
as regras de alto nível (atlas por contexto, variante ≥ `RenderScale` limitada por `AtlasScale`, orçamento de
96/192/384/768 MB, fallback procedural). Esta decisão fecha os detalhes que tornam essas regras testáveis e
reproduzíveis.

## Decisão

1. **Um arquivo de regiões por contexto** (`global_ui`, `cast`, `ilhaN`, `lesson_<minijogo>`; amostra de
   desenvolvimento `toon_lab`): `<contexto>.atlas.json`, schema v1, JSON em snake_case (comentários e vírgulas
   finais tolerados na leitura). Contém as **variantes** (1×, 1,5×, 2×, 3× — páginas PNG com largura e altura), os
   **desenhos** (tamanho lógico, pivô, sockets e um retângulo por variante) e os **clipes** (flipbooks). Todas as
   coordenadas lógicas estão em pixels a 1× do espaço virtual 1280×720; o retângulo de cada variante é em pixels
   reais da página e exclui extrusão e margem.
2. **O mesmo schema serve de *job* de entrada do empacotador** (sem `variants` e sem `rects`) e de resultado
   (preenchidos). O `job` é versionado em `art/jobs/`; o resultado, em `src/AlphaKids.Game/Assets/Toon/atlas/`.
3. **Escolha da variante** (`ToonAtlasScalePolicy`): a menor variante disponível ≥ `RenderScale`, limitada por
   `ToonRenderProfile.AtlasScale`; se todas excedem o teto, a menor existente. O orçamento é medido em bytes
   RGBA8 (`largura × altura × 4`, sem *mipmaps*) somados sobre **todos** os atlas residentes; se a variante não cabe,
   o carregador desce para a próxima menor e, se nenhuma cabe, devolve falha — nunca lança exceção por arte ausente.
4. **Alfa direto com *alpha bleed*** (não pré-multiplicado no armazenamento). O "alfa pré-multiplicado" da
   [§4 do pipeline](../toon2d/06_PIPELINE_DE_ASSETS.md#4-masters-e-variantes-de-escala) vale para a **reamostragem**
   (redução 3× → 2×/1,5×/1×), onde evita halo. As páginas guardam alfa direto porque a mistura padrão do Raylib o
   assume e trocar de modo de mistura por sprite quebraria o *batching* (orçamento de *draw calls*). O empacotador
   copia a cor opaca mais próxima para os pixels totalmente transparentes (raio 2 px), replica 1 px de extrusão
   em cada borda e deixa margem de 2 px × escala entre regiões, eliminando halos e vazamento entre vizinhos com
   filtro bilinear.
5. **Empacotamento determinístico** (`ToonAtlasPacker`): MaxRects sem rotação, itens ordenados por (altura,
   largura, índice), páginas de lado potência de dois e até 4096 px, menor página que acomoda tudo; mesma entrada ⇒
   mesma saída.
6. **Flipbooks por amostragem do tempo quantizado.** Cadência efetiva = `min(fps do clipe, teto do perfil)`, com o
   teto sendo `CharacterFps` ou `EffectsFps` conforme a *cadência* do clipe. O desenho é
   `DrawingStep(tempo, efetivo) × fps do clipe ÷ efetivo` (aritmética inteira) e depois aplica o modo de repetição
   (`once`, `loop`, `ping_pong`). Convenção: num clipe de 24 desenhos/s os pares são a base "em dois" e os ímpares
   são intervalos opcionais — a 12/s o jogador mostra só os pares e a duração não muda. Conjuntos indexados
   (`fps = 0`) são escolhidos por estado, não por tempo. O modo conforto **não** pausa flipbooks (são estado do
   desenho, não movimento de câmera).
7. **Sockets** são posições (`x`, `y`) e rotação (graus, sentido horário) por desenho, relativas ao canto superior
   esquerdo — o mesmo referencial do pivô. Posição no mundo = `pivô_mundo + R(rotação) · (escala ⊙ (socket − pivô))`;
   espelhamento horizontal troca o ângulo θ por 180° − θ, vertical por −θ.
8. **Fallback procedural (P6):** desenho ou contexto ausente devolve um *sprite* de placeholder (retângulo de
   contorno, hachura suave e "?"), registrando a falta uma única vez; o jogo nunca para por falta de arte.
9. **Camadas e pastas:** a lógica pura (documento, política de escala, flipbook, sockets, empacotamento) vive no
   `AlphaKids.Domain.Toon` e é testada sem janela; o runtime (`ToonAtlas`, `ToonSprite`, `FlipbookClip`,
   `FlipbookPlayer`, `SocketRig`, `ToonAtlasLibrary`) vive em `AlphaKids.Game.Toon`; a ferramenta
   `tools/AlphaKids.AtlasPacker` (codec PNG próprio, sem pacote novo) empacota e valida. `art/export/` e `art/atlas/`
   são pastas de trabalho **geradas e ignoradas**; o atlas de runtime é entrada do build e por isso versionado.
10. **Rastreabilidade (G6):** testes `Repository_*` exigem que todo atlas versionado seja válido e que cada clipe
    corresponda a um asset do manifesto (mesmos desenhos, cadência, variantes e sockets).

## Consequências

- **Positivas:** regras de arte reais testáveis sem GPU; 0 B por quadro ao tocar flipbooks; carregamento
  previsível por tier com recuo gracioso; o mesmo arquivo serve ao artista (job) e ao jogo (resultado); ferramenta
  sem dependências novas (G7).
- **Negativas:** o atlas empacotado entra no repositório (modesto nesta fase; ver ADR-0029 para os *masters*);
  páginas em alfa direto exigem o *bleed* no empacotador; o codec PNG próprio precisa ser mantido e testado.
- **Alternativas rejeitadas:** guardar alfa pré-multiplicado (obriga outro modo de mistura por sprite); um JSON
  por escala (duplica metadados e permite divergência entre variantes); formato binário próprio (pior para revisão
  por diff); empacotador de terceiros (dependência nova e licença a revisar).
