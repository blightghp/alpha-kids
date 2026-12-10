## Pacote

- **ID:** <!-- ex.: TA-07 (ou "fora do programa Toon 2D") -->
- **Issue:** <!-- link da issue do pacote -->
- **Pranchas de referência:** <!-- ex.: PR-G3, PR-ELENCO -->

## O que muda

<!-- Resumo objetivo: telas, componentes, assets e regras afetadas. -->

## Evidências

<!-- Capturas em T0 e T3 (--quality low / --quality ultra, --seed 7), antes/depois e recorte da prancha ao lado.
     Relatório de benchmark quando o pacote tocar desempenho. Ver docs/toon2d/08_GATES_DE_QUALIDADE_E_DOD.md §4. -->

| Antes | Depois (T0) | Depois (T3) | Prancha |
|-------|-------------|-------------|---------|
|       |             |             |         |

## Gates

- [ ] **G1 Build:** `dotnet build AlphaKids.sln -c Release` com 0 erros e 0 avisos
- [ ] **G2 Testes:** `dotnet test AlphaKids.sln -c Release` verde; testes novos para regras e cenas tocadas
- [ ] **G3 Leitura e acessibilidade:** Zona A intacta (cores, Lexend, sem efeitos, parada na leitura), alvos ≥ 96 px, sem cronômetro, modo conforto verificado, nada pisca > 3 vezes/s
- [ ] **G4 Desempenho:** metas do tier atendidas nas cenas tocadas (ou não se aplica)
- [ ] **G5 Fidelidade de arte:** aprovado pela Direção de Arte lado a lado com a prancha; arte original
- [ ] **G6 Rastreabilidade:** manifesto `art/manifest/toon_assets.json` atualizado e válido; pranchas novas registradas
- [ ] **G7 Privacidade e licenças:** nenhum dado pessoal novo; dependências/arte de terceiros registradas em `THIRD_PARTY_ASSETS.md`

## Documentação

- [ ] CHANGELOG atualizado em `[Unreleased]`
- [ ] Documentos do programa (`docs/toon2d/`) e ADRs atualizados se alguma regra mudou

## Riscos e reversão

<!-- O que pode quebrar e como reverter (ex.: rodar sem --toon mantém o visual clássico). -->
