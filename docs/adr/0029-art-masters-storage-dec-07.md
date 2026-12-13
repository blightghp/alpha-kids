# ADR-0029: Onde Guardar os *Masters* de Arte (DEC-07)

- **Status:** **Aceito** — confirmado pelo dono do programa em 2026-12-13 (DEC-07 fechada)
- **Data:** 2026-12-09 (Aceito em 2026-12-13)
- **Relaciona:** `ADR-0025` (manifesto), `ADR-0028` (atlas), [carta do programa §9](../toon2d/00_CARTA_DO_PROGRAMA.md#9-decisões-abertas) (DEC-07)

## Contexto

Os *masters* de arte (arquivos de origem em camadas, desenhados em 3× da tela virtual — ver
[pipeline §4](../toon2d/06_PIPELINE_DE_ASSETS.md#4-masters-e-variantes-de-escala)) ficam **fora do build**: o jogo só
consome as variantes exportadas e o atlas empacotado. Ainda não há *masters* versionados. A decisão DEC-07 pergunta se
eles ficam no repositório do jogo com Git LFS ou em um repositório de arte separado, e a TA-02 precisa fechá-la
porque é ela que cria o empacotador e o fluxo `master → export → atlas`.

Fatos do repositório hoje: o CI roda em `windows-latest` sem GPU e não precisa de nenhum *master*; `.gitattributes`
marca `png`/`jpg`/`glb` como binários; o Git LFS está instalado na máquina de desenvolvimento, mas não configurado no
repositório; as pranchas de referência (`docs/toons/`, 76 arquivos JPEG — mantidas apenas localmente via `.gitignore`,
removidas do repositório remoto) já passavam de ~160 MB — *masters* em camadas, em 3×, ultrapassariam isso rapidamente.

## Opções

| Opção | Prós | Contras |
|-------|------|---------|
| A. Git LFS no repositório do jogo | Um só lugar; *commits* atômicos código + arte | Clone e CI mais lentos (ou LFS desligado no CI); cota de LFS do provedor; histórico do jogo cresce com arte |
| B. Repositório de arte separado (com LFS) | O jogo e o CI ficam leves; histórico e permissões de arte independentes; cota de LFS isolada | Dois repositórios para sincronizar; versão do atlas precisa apontar o *commit* de arte |
| C. Fora do Git (pasta de rede/nuvem) | Zero custo de repositório | Sem histórico nem revisão; reprodutibilidade fraca |

## Decisão

**Opção B (Confirmada).** *Masters* em um repositório de arte separado (`alpha-kids-art`, privado, com Git LFS para os formatos de
origem). No repositório do jogo ficam: o manifesto, os *jobs* do empacotador (`art/jobs/`), as ferramentas e os
**atlas empacotados** de runtime (`src/AlphaKids.Game/Assets/Toon/atlas/`) — de modo que build e CI nunca precisam de LFS
nem dos *masters*. Cada atlas versionado registra no *commit* de arte de origem (campo `notes` do manifesto) o *commit*
do repositório de arte do qual foi gerado. `art/masters/` e `docs/toons/` ficam ignorados no `.gitignore` deste repositório.

## Consequências

- Nenhuma mudança de código; o fluxo documentado em `art/README.md` já trata `export/` e `atlas/` como gerados.
- Passos para a equipe: criar o repositório de arte; definir `.gitattributes` de LFS para os formatos de origem;
  registrar no `art/README.md` o endereço e o procedimento de exportação.
- **Gatilho de revisão:** se os atlas empacotados no repositório do jogo passarem de ~50 MB acumulados, migrar os
  atlas para artefatos de *release* e baixá-los no build.
- A amostra do TA-02 (`toon_lab`) continua gerada por código a partir de malhas e GFX procedural já presentes no
  repositório, sem exigir *masters*.
