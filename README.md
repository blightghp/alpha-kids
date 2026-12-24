<div align="center">
  <img src="docs/screenshots/app_icon.png" alt="Alpha Kids — Ícone Oficial" width="128" />

  <h1>ALPHA KIDS — As Ilhas de Pindorama Sonora</h1>
  <p><strong>Aprender a ler brincando — Alfabetização gamificada baseada em neurociência para crianças brasileiras com dislexia (do nível 0 ao leitor fluente).</strong></p>

  <p>
    <img src="https://img.shields.io/badge/Est%C3%A1gio-v0.4.0--alpha.2%20(Alpha)-E67E22?style=for-the-badge" alt="Estágio atual: v0.4.0-alpha.2 (Alpha)" />
    <a href="https://github.com/blightghp/alpha-kids/releases/tag/v0.4.0-alpha.2">
      <img src="https://img.shields.io/badge/Baixar%20Alpha-Windows%20x64%20(v0.4.0--alpha.2)-2EC96B?style=for-the-badge&logo=windows" alt="Baixar Alpha Kids v0.4.0-alpha.2 Windows x64" />
    </a>
    <a href="#apoie-o-projeto-sponsor--pix">
      <img src="https://img.shields.io/badge/Apoie%20o%20Projeto-Pix%20%2F%20Sponsor-FF7A29?style=for-the-badge&logo=githubsponsors" alt="Apoie via Sponsor ou Pix" />
    </a>
    <img src="https://img.shields.io/badge/.NET%209-C%23%2013-512BD4?style=for-the-badge&logo=dotnet" alt=".NET 9 / C#" />
    <img src="https://img.shields.io/badge/Testes-2156%20Aprovados-1E6FD9?style=for-the-badge" alt="2156 Testes Automatizados" />
    <a href="LICENSE">
      <img src="https://img.shields.io/badge/Licen%C3%A7a-Uso%20Educacional%20L%C3%A9xikognos-8E6CEF?style=for-the-badge" alt="Licença de Uso Educacional" />
    </a>
  </p>

  <p>
    <a href="#galeria-nova-arte-ilustrada">Galeria</a> •
    <a href="#download-rápido-windows">Baixar Instalador</a> •
    <a href="#sobre-o-alpha-kids">Sobre</a> •
    <a href="#pedagogia-e-neurociência">Pedagogia</a> •
    <a href="#motor-adaptativo-inteligente">Motor Adaptativo</a> •
    <a href="#apoie-o-projeto-sponsor--pix">Apoie (Sponsor & Pix)</a> •
    <a href="#como-compilar-a-partir-do-código-fonte">Compilar / Fork</a>
  </p>
</div>

---

## Sobre o Alpha Kids

O **Alpha Kids** é uma ferramenta gamificada de apoio à alfabetização desenvolvida em **C# / .NET 9** pela **Lexikognos Apoio A Educacao LTDA** (`CNPJ 68.352.391/0001-47`) para apoiar famílias, professores, salas de recursos multifuncionais e profissionais de **AEE / psicopedagogia** no ensino da leitura para crianças brasileiras com **dislexia** ou dificuldades iniciais de leitura.

O projeto está em plena transição para a **arquitetura ilustrada em 2D artesanal (Programa Toon 2D / Fase 0 ISO)** — substituindo visuais vetoriais/procedurais por **cenários parallax ilustrados, molduras e botões em `9-slice`, rigs 2D texturizados com IK/XPBD** e **áudio pré-gravado dirigido por manifesto** (`ManifestAudioEngine`) — preservando 100 % do núcleo pedagógico, sem cronômetros punitivos, sem anúncios e 100 % offline.

---

## Galeria — Nova Arte Ilustrada

> Capturas reais do cliente desktop após a repaginação ilustrada das telas do **Lote 1** (*Mapa das Ilhas*), **Lote 2 & 3B** (*Tela Inicial da Ilha 1 com Lalá e Tico texturizados*) e **Lote 4** (*Configurações e Painel do Educador com o kit `ui_universal` em `9-slice`*).

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/toon2d/lote3b_splash_lala_tico.png" alt="Tela Inicial da Ilha 1 Praia das Vogais ilustrada com Lalá e Tico texturizados nos poleiros (v0.4.0-alpha.2)" />
      <br /><sub><strong>Tela Inicial — Ilha 1: Praia das Vogais (v0.4.0-alpha.2)</strong><br />5 camadas parallax ilustradas, 3 veleiros, caranguejo animado, feixe do farol, notas flutuantes, botões <code>9-slice</code> e rigs texturizados da <strong>Lalá</strong> e do <strong>Tico</strong></sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/toon2d/lote2_splash_low.png" alt="Tela Inicial da Ilha 1 Praia das Vogais ilustrada no perfil Baixo" />
      <br /><sub><strong>Tela Inicial — Ilha 1: Praia das Vogais (Baixo)</strong><br />Mesma fidelidade visual e nitidez da interface de leitura com malhas simplificadas e <code>0 B/quadro</code> de alocação GC para máquinas com 8 GB RAM / GPU integrada</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/toon2d/lote1_worldmap_ultra.png" alt="Mapa das Ilhas 100% ilustrado com 5 ilhas diorama, molduras 9-slice e Lalá no medalhão (perfil Muito Alto)" />
      <br /><sub><strong>Mapa das Ilhas — Arquipélago (Muito Alto)</strong><br />5 ilhas diorama ilustradas, oceano em camadas, veleiro, névoa cinzenta sobre ilhas bloqueadas, placas/botões <code>9-slice</code> de madeira e corda e Lalá no medalhão inferior</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/toon2d/lote1_worldmap_low.png" alt="Mapa das Ilhas 100% ilustrado no perfil Baixo" />
      <br /><sub><strong>Mapa das Ilhas — Arquipélago (Baixo)</strong><br />Variante enxuta com residência única por cena, <code>0 B/quadro</code> de alocação GC e preservação integral da legibilidade na Zona A</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/toon2d/lote4_settings_illustrated.png" alt="Painel de Configurações ilustrado com molduras de bambu e pergaminho em 9-slice" />
      <br /><sub><strong>Painel de Configurações Ilustrado (Lote 4 — <code>ui_universal</code>)</strong><br />Casca 100 % ilustrada em <code>9-slice</code> com abas de madeira e ondas turquesa, controles de leitura anti-dislexia, retratos de voz e <code>0 B/quadro</code> GC</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/toon2d/lote4_educator_illustrated.png" alt="Painel do Educador ilustrado com indicadores de nível psicogenético, padrões de erro e síntese pedagógica" />
      <br /><sub><strong>Painel do Educador Ilustrado (Lote 4 — 3 Abas)</strong><br />Cartões KPI em <code>9-slice</code>, diagnóstico de padrões de erro disléxicos, recomendações HTN/ZPD e exportação de relatório HTML imprimível</sub>
    </td>
  </tr>
</table>

### Estado Atual da Repaginação (Fase 0 ISO — `v0.4.0-alpha.2`)

| Entrega | Status | Escopo |
| :--- | :---: | :--- |
| **Fundação ISO (`WBS 0.1–0.3`)** | ✅ Concluído | Requisitos e arquitetura ISO (`21502/29148/25010/42010/12207`), `NineSliceSprite`, `TexturedMeshRig2D` e `ManifestAudioEngine` (substituindo TTS sintetizado e áudio procedural, com legendas WCAG AAA) |
| **Lote 1 (`WBS 0.4`)** | ✅ Concluído | `WorldMapScene` 100 % ilustrada em 4 perfis (`Baixo` → `Muito Alto`), `0 B/quadro` GC |
| **Lote 2 (`WBS 0.5`)** | ✅ Concluído | `SplashScene` da Ilha 1 (*Praia das Vogais*) ilustrada em 5 camadas parallax + rig texturizado da Lalá (18 ossos, 148 vértices) com comemoração, susto ao toque, piscada e sincronia labial |
| **Lotes 3 & 3B (`WBS 0.5.2`)** | ✅ Concluído (retoque fino pendente) | Rigs texturizados guiados por dados dos 4 protagonistas/anfitriões (**Lalá**, **Lucas**, **Bia** com Caderno-Semente e **Tico** anfitrião tocável na Ilha 1 e na abertura), integrados às lições, nivelamento, chefes e configurações |
| **Lote 4 (`WBS 0.5.1`)** | ✅ Concluído | Atlas `ui_universal` (86 regiões, 47 em `9-slice`) e `IllustratedUiKit`: casca ilustrada em **Configurações**, **Painel do Educador** (3 abas) e **Resultado / Prêmio** com **Baú 2D** animado em 4 estados e `0 B/quadro` GC |
| **Lotes 5 & 6 (`WBS 0.5.3–0.5.6`)** | 🔄 Em andamento | Mapas internos ilustrados das 6 ilhas (`IslandMapScene`), splashes parallax das Ilhas 2–6, repaginação integral dos 15 minijogos brasileiros, atlas globais de VFX 2D e cartões/figurinhas do léxico |

---

## Download Rápido (Windows)

> **Versão mais atual (Estágio Alpha):** **[Releases → v0.4.0-alpha.2 (Alpha)](https://github.com/blightghp/alpha-kids/releases/tag/v0.4.0-alpha.2)** — instalador completo Windows x64 (não exige instalar o .NET separadamente), já empacotado com a nova arte ilustrada dos **Lotes 1, 2, 3, 3B e 4** (*Mapa das Ilhas*, *Tela Inicial da Praia*, rigs texturizados de *Lalá, Lucas, Bia e Tico*, *Configurações*, *Painel do Educador* e *Resultado com Baú 2D*).
>
> *(O jogo está em desenvolvimento ativo no estágio **Alpha** rumo à versão `1.0.0` de lançamento. A linha anterior `v3.0.0` permanece arquivada em [Releases](https://github.com/blightghp/alpha-kids/releases).)*

1. Baixe e execute **`AlphaKids-Setup-v0.4.0-alpha.2-win-x64.exe`**:
   - Instala em **`Arquivos de Programas\Alpha Kids`** com desinstalador oficial integrado;
   - Cria ícone no **Menu Iniciar** e oferece opção para **ícone na Área de Trabalho**;
   - Detecta instalações anteriores (inclusive da linha antiga `v1.x–v3.x`) permitindo **Atualizar**, **Reparar** ou **Instalar novamente** preservando os perfis locais;
   - Na desinstalação, permite escolher entre **manter perfis e progresso** ou **remover tudo** (inclusive `%USERPROFILE%\.alphakids`);
   - Checagem opcional e sem dados pessoais de novas versões Alpha publicadas no GitHub Releases.
2. Confira a integridade usando **`AlphaKids-v0.4.0-alpha.2-SHA256.txt`**.

---

## Ativos Artísticos, Direitos Autorais e Forks

Para proteger os direitos autorais da **Lexikognos Apoio A Educacao LTDA** (Lei nº 9.610/1998):

- Este repositório público contém **código-fonte completo, núcleo pedagógico, camada de aplicação/infraestrutura, motor gráfico e de áudio, ferramentas de pipeline, testes automatizados e documentação técnica**;
- **Documentos artísticos individuais, pranchas de referência, masters, planilhas/gravações de áudio, manifestos de proveniência e atlas ilustrados (`art/`, `assets/`, `docs/toons/` e atlas `world_map`, `splash_ilha*`, `lala_rig`, `lucas_rig`, `bia_rig`, `tico_rig`, `ui_universal` e lotes subsequentes) NÃO são distribuídos neste repositório remoto nem em forks**;
- Qualquer pessoa pode **fazer fork** no próprio perfil do GitHub para estudar, auditar, compilar e executar o software: na ausência do acervo artístico privado local, o jogo compila sem avisos, passa na suíte de testes e executa normalmente usando o renderizador procedural de fallback e o fallback determinístico de legendas sincronizadas.
- **Contribuições:** apenas o mantenedor proprietário (`blightghp`) tem permissão de envio de commits e criação de branches neste repositório oficial.

---

## Pedagogia e Neurociência

Toda a experiência segue evidências científicas ([docs/PEDAGOGY.md](docs/PEDAGOGY.md)):

- **Método Fônico Sistemático e Explícito (PNA / Structured Literacy / Orton-Gillingham)**: progressão cumulativa em **57 habilidades** (consciência fonológica → vogais → 17 consoantes e famílias silábicas → palavras CVCV/CVCVCV → discriminação de espelhamento e surdas/sonoras → dígrafos `CH, LH, NH, RR, SS, QU/GU`, nasais e encontros consonantais → frases e compreensão).
- **Psicogênese da Língua Escrita (Emilia Ferreiro & Ana Teberosky)**: níveis reportados ao educador de `Pré-silábico (0)` a `Leitor fluente (5)`.
- **Design Inclusivo para Dislexia (Zona A protegida)**:
  - Tipografia **Lexend** (OFL) com espaçamento ampliado (+8 %) para leitura e **Fredoka** (OFL) para títulos lúdicos;
  - Papel creme (`#FBF5E6`) com tinta sépia (`#2B2B2B`, contraste > 12:1, WCAG AAA), sem itálico, sem texto justificado e isolado de pós-processamento ou partículas;
  - **Letra bastão (MAIÚSCULA)** por padrão (alternável pelo educador) e **coloração alternada de sílabas** (azul/vermelho);
  - **Legendas sincronizadas WCAG AAA**, *auto-ducking* automático de `-9 dB` na música durante falas, alvos táteis grandes (`≥ 96 px`), **zero cronômetro regressivo** e andaimes em 3 etapas com dica física 2-Bone IK.
- **Telas de Carregamento Educativas (42 Cartões Curados)**: neurociência da leitura, afetividade, história da escrita e dicas práticas para família e escola.

---

## Motor Adaptativo Inteligente

Implementado em domínio puro (`AlphaKids.Domain`, zero dependências externas — [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)):

1. **Triagem Inicial Inteligente (`IntakeTriageEngine`)**: 7 perguntas que calculam 5 indicadores cognitivos e personalizam formato de letra, sílabas coloridas, ritmo, duração de sessão e guia *"Por Onde Começar"*.
2. **Avaliação Lúdica em Escada (`PlacementEngine`)**: calibra em 8–14 desafios o nível inicial (0–5).
3. **Bayesian Knowledge Tracing (`KnowledgeTracer`)**: estima `P(Known)` das 57 habilidades considerando acertos, deslizes e chutes.
4. **Controlador ZPD (`DifficultyController`)**: mantém a criança na Zona de Desenvolvimento Proximal (**70–85 %** de sucesso).
5. **Repetição Espaçada (`LeitnerScheduler`)**: 5 caixas de revisão (`1, 2, 4, 8, 16` sessões).
6. **Analisador de Padrões de Erro Disléxicos (`ErrorPatternAnalyzer`)**: detecta espelhamento (`B/D/P/Q`, `N/U`, `M/W`), trocas surdas/sonoras (`P/B`, `T/D`, `F/V`, `C/G`, `S/Z`, `X/J`), vogais, ordem de sílabas e dígrafos, gerando reforço automático e **Relatório HTML imprimível**.

### Os 15 Minijogos Brasileiros (16 Modelos de Exercícios)

| Minijogo | Habilidade / Mecânica |
| :--- | :--- |
| **Balões da Lalá** | Associação som-letra na praia com cordas elásticas XPBD |
| **Pomar do Cajueiro** | Caça às sílabas em frutas tropicais |
| **Trem das Sílabas** | Montagem de palavras na Maria-fumaça (clique ou arraste) |
| **Sapo da Lagoa** | Consciência fonológica de rimas e som inicial |
| **Tambor do Boi-Bumbá** | Contagem rítmica de sílabas com o Boi-Bumbá |
| **Lagoa Espelhada** | Discriminação visual de letras espelhadas (`b/d/p/q`) |
| **Pescaria Junina** | Leitura auditiva e pares mínimos (`PATO × BATO`, `FACA × VACA`) |
| **Livro Mágico** | Leitura silenciosa de palavras e compreensão de frases |
| **Areia Mágica** | Traçado multissensorial A–Z na areia com Spatial Hashing `O(1)` |
| **Fábrica de Sons da Capivara** | Síntese fonêmica / junção de sons com bolhas clicáveis |
| **Ponte das Sílabas** | Completar sílaba faltante na ponte pênsil sobre o riacho |
| **Memória da Floresta** | Pares palavra ↔ figura com sílabas coloridas e zero timer punitivo |
| **Adivinha do Saci** | Leitura compreensiva de 20 charadas rimadas culturais brasileiras |
| **Trem das Frases** | Ordenação sintática de frases nos vagões da locomotiva |
| **Escada Mágica** | Transformação letra a letra em 20 pares mínimos (`PATO → GATO`) |

---

## Como Compilar a partir do Código-Fonte

### Pré-requisitos
- **Windows 10/11 (x64)**
- **.NET 9 SDK** (`dotnet --version` ≥ 9.0)

```powershell
git clone https://github.com/<seu-usuario>/alpha-kids.git
cd alpha-kids

# Compilar em Release (0 avisos, 0 erros)
dotnet build AlphaKids.sln -c Release

# Executar toda a suíte automatizada (testes que dependem do acervo privado local são ignorados automaticamente em forks)
dotnet test AlphaKids.sln -c Release

# Verificação determinística
dotnet run --project src/AlphaKids.Game -c Release --no-build -- --golden-replay --seed 42

# Executar o jogo (usa fallback procedural caso os atlas privados locais não estejam presentes)
dotnet run --project src/AlphaKids.Game -c Release
```

### Atalhos de Desenvolvimento & QA

```powershell
# Testar qualquer minijogo diretamente (dificuldade 1 a 5)
dotnet run --project src/AlphaKids.Game -- --minigame WordBuild --difficulty 2

# Abrir laboratório Toon 2D (kit de UI, movimento, paleta/tiers, atlas)
dotnet run --project src/AlphaKids.Game -- --scene toon_lab

# Abrir diretamente qualquer cena (splash, map, result, album, educator, settings, etc.)
dotnet run --project src/AlphaKids.Game -- --scene map --dev-services --seed 42
```

---

## Arquitetura e Documentação

```text
src/
  AlphaKids.Domain/          Regras pedagógicas, léxico, 57 habilidades, 16 exercícios, IA determinística INT8/Utility/HTN/Elo, física Q16.16/XPBD/IK e domínio Toon 2D
  AlphaKids.Application/     Casos de uso e serviços (perfis, onboarding/LGPD, avaliação, sessões, relatórios e contratos de expansão)
  AlphaKids.AI/              Camada opcional de IA local (Gemma 3 270M/1B com SHA-256, OWASP LLM01/LLM05 e auto-descarga 90 s)
  AlphaKids.Infrastructure/  Persistência JSON atômica + `.alphakids`, ManifestAudioEngine (audio_manifest.json + envelope lip-sync 60 Hz + auto-ducking -9 dB + fallback dev), update check e exportador HTML5
  AlphaKids.Game/            Cliente desktop Raylib-cs (renderizadores ilustrados + fallback procedural, NineSliceSprite, TexturedMeshRig2D, TexturedCharacterRig, 16 telas e 15 minijogos)
tools/
  AlphaKids.AtlasPacker/     Empacotador e validador profundo de atlas multi-escala (0.5x/1x/1.5x/2x/3x, PMA, Voronoi bleed, BC7)
  AlphaKids.ArtBake/         Gerador procedural de flipbooks e efeitos (splash_fx, toon_lab)
  art_pipeline/              Scripts offline de extração, promoção, build de rigs e validação da biblioteca local
  audio_pipeline/            Scripts offline de masterização EBU R128 e validação de manifesto local
installer/
  AlphaKids.iss              Instalador e desinstalador oficial Windows x64 (Inno Setup 6)
tests/
  AlphaKids.Domain.Tests/          Testes unitários de domínio e pedagogia
  AlphaKids.Application.Tests/     Testes de aplicação
  AlphaKids.Infrastructure.Tests/  Testes de infraestrutura e áudio
  AlphaKids.Game.Tests/            Testes headless SwiftHand, daltonismo/WCAG AAA, conformidade ISO e rigs
  AlphaKids.Tools.Tests/           Testes do AtlasPacker
  AlphaKids.ArtBake.Tests/         Testes do ArtBake
```

- [Documentação Normativa ISO (Fase 0)](docs/00_projeto_ativos_iso/) • [Programa Toon 2D](docs/toon2d/README.md) • [Arquitetura](docs/ARCHITECTURE.md) • [Pedagogia](docs/PEDAGOGY.md) • [ADRs](docs/adr/) • [Benchmark 8 GB / iGPU](docs/PERFORMANCE_BENCHMARK_8GB_IGPU.md) • [Auditoria AppSec](docs/APPSEC_AUDIT_REPORT.md) • [Changelog](CHANGELOG.md)

---

## Apoie o Projeto (Sponsor & Pix)

O **Alpha Kids** é oferecido gratuitamente para famílias, escolas públicas e salas de AEE. Se este projeto faz diferença para você, sua família ou sua escola, considere apoiar o desenvolvimento contínuo:

| Campo | Dados Oficiais |
| :--- | :--- |
| **Titular / Razão Social** | **Lexikognos Apoio A Educacao LTDA** |
| **Chave Pix (CNPJ)** | **`68.352.391/0001-47`** |
| **Contato** | `contato@lexikognos.com.br` |
| **GitHub Sponsors** | **[@blightghp](https://github.com/sponsors/blightghp)** |

---

## Licença e Aparato Legal

- **Titularidade**: **Lexikognos Apoio A Educacao LTDA** — CNPJ **`68.352.391/0001-47`** (Marca **Léxikognos**).
- **Licença de Uso**: Gratuito para uso domiciliar, familiar, escolar e AEE. Consulte [LICENSE](LICENSE) e [THIRD_PARTY_ASSETS.md](THIRD_PARTY_ASSETS.md).
- **Privacidade Infantil (LGPD Art. 14 & ECA)**: Armazenamento 100 % local em `%USERPROFILE%\.alphakids`, zero envio de dados pessoais à internet, checagem opcional somente leitura de versão no GitHub Releases sem PII e portão parental obrigatório. Consulte [SECURITY.md](SECURITY.md).
- **Fontes e Bibliotecas**: Lexend & Fredoka (SIL OFL 1.1), Raylib-cs (Zlib), .NET 9 (MIT).

<div align="center">
  <br />
  <sub><strong>Desenvolvido por Léxikognos</strong> • Lexikognos Apoio A Educacao LTDA • CNPJ 68.352.391/0001-47</sub>
</div>
