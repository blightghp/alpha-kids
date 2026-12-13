# ADR-0025: Registro de Pranchas, Paleta Medida e Manifesto de Assets Validado (schema v1)

- **Status:** Aceito (Programa de Repaginação Toon 2D — pacote TA-01)
- **Data:** 2026-12-09
- **Relaciona:** `ADR-0012` (pipeline `.akpak`), `ADR-0023` (direção de arte), `ADR-0024` (animação)

## Contexto

O programa depende de dezenas de pranchas (82 registradas hoje) e de centenas de assets futuros. Sem rastreabilidade, é impossível auditar
fidelidade ("este botão segue qual prancha?") e progresso ("quantos assets estão prontos?"). A inspeção inicial das
pranchas revelou que **25 arquivos eram WebP com extensão `.jpg`/`.jpeg`** (resolvido posteriormente na TA-00 ao
substituir todas as pranchas por JPEG reais).

## Decisão

1. **`ToonBoardRegistry`** registra cada prancha (`PR-…`) com arquivo, título, tipo e **formato real** detectado
   pelos primeiros bytes (`ToonImageSignature`). Um teste de repositório compara o registro com o disco
   (nome normalizado em NFC e formato).
2. **`ToonPaletteTokens`** guarda a paleta amostrada das pranchas (mediana 9 × 9 px) com a prancha de origem de
   cada token; os quatro tokens de leitura são marcados como invariantes.
3. **`ToonAssetManifest`** (JSON snake_case, `schema_version = 1`, em `art/manifest/toon_assets.json`) é o backlog
   e o contrato de produção de arte: ID com prefixo por tipo, prancha de origem, estado, desenhos, cadência,
   variantes de escala, sockets e pacote responsável.
4. **`ToonAssetManifestValidator`** aplica as regras (IDs, prefixos, prancha registrada, cadências permitidas,
   variantes, sockets, pacote) e o teste `Repository_ArtManifestIsValid` exige zero violações.
5. Pranchas nunca são sobrescritas em lote sem registro; revisões ou atualizações entram registradas no mesmo PR,
   exigindo coerência entre extensão e assinatura binária (`IsMislabeled == false` desde a TA-00).

## Consequências

- **Positivas:** cada asset é rastreável até a prancha e ao pacote; progresso mensurável pelo manifesto; erros de
  formato e de nomenclatura são pegos na CI.
- **Negativas:** disciplina extra para a equipe de arte (atualizar o manifesto em todo PR de asset).
- **Riscos mitigados:** reconversão com perda das pranchas; nomes inconsistentes entre arte e código.
