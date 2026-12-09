<div align="center">
  <img src="docs/screenshots/app_icon.png" alt="Alpha Kids — Ícone Oficial (Lalá, a Arara-Azul)" width="140" />

  <h1>ALPHA KIDS</h1>
  <p><strong>Aprender a ler brincando — Alfabetização gamificada baseada em neurociência para crianças brasileiras com dislexia (do nível 0 ao leitor fluente).</strong></p>

  <p>
    <a href="https://github.com/blightghp/alpha-kids/releases/latest">
      <img src="https://img.shields.io/badge/Baixar%20Instalador-Windows%20x64%20(Setup%20v3.0.0)-2EC96B?style=for-the-badge&logo=windows" alt="Baixar Instalador Oficial Windows x64" />
    </a>
    <a href="#apoie-o-projeto-sponsor--pix">
      <img src="https://img.shields.io/badge/Apoie%20o%20Projeto-Pix%20%2F%20Sponsor-FF7A29?style=for-the-badge&logo=githubsponsors" alt="Apoie via Sponsor ou Pix" />
    </a>
    <img src="https://img.shields.io/badge/.NET%209-C%23%2013-512BD4?style=for-the-badge&logo=dotnet" alt=".NET 9 / C#" />
    <img src="https://img.shields.io/badge/Testes-321%20Aprovados-1E6FD9?style=for-the-badge" alt="321 Testes Automatizados" />
    <a href="LICENSE">
      <img src="https://img.shields.io/badge/Licen%C3%A7a-Uso%20Educacional%20L%C3%A9xikognos-8E6CEF?style=for-the-badge" alt="Licença de Uso Educacional" />
    </a>
  </p>

  <p>
    <a href="#download-rápido-windows">Baixar Instalador</a> •
    <a href="#galeria-do-jogo">Galeria</a> •
    <a href="#pedagogia-e-neurociência">Pedagogia & Neurociência</a> •
    <a href="#motor-adaptativo-inteligente">Motor Adaptativo</a> •
    <a href="#apoie-o-projeto-sponsor--pix">Apoie (Sponsor & Pix)</a> •
    <a href="#licença-e-aparato-legal">Licença & LGPD</a>
  </p>
</div>

---

## Sobre o Alpha Kids

O **Alpha Kids** é uma ferramenta gamificada de apoio à alfabetização desenvolvida em **C# / .NET 9** pela **Lexikognos Apoio A Educacao LTDA** (`CNPJ 68.352.391/0001-47`) para apoiar famílias, professores, salas de recursos multifuncionais e profissionais de **AEE / psicopedagogia** no ensino da leitura para crianças brasileiras com **dislexia** ou dificuldades iniciais de leitura.

Combinando gráficos e animações **2D e 3D** (Raylib-cs), narração nativa em **português do Brasil**, cultura brasileira viva e um **motor adaptativo inteligente**, o jogo acompanha a criança desde o **nível 0 (pré-silábico)** até o **nível 5 (leitor fluente)** — sem cronômetros punitivos, sem anúncios e 100 % offline.

---

## Programa Toon 2D (em andamento)

O Alpha Kids está sendo repaginado para **animação 2D de cartum clássico**, fiel às pranchas de [`docs/toons/`](docs/toons/), com acabamento escalonável do notebook escolar sem GPU dedicada até máquinas de vitrine. O plano completo — carta do programa, bíblia de arte, arquitetura, matriz de tiers, UX/UI, lições redesenhadas, pipeline de assets, roadmap em pacotes auditáveis e gates de qualidade — está em **[docs/toon2d](docs/toon2d/README.md)**. Primeiro pacote entregue: **TA-01 (fundação)**, visível no laboratório `--scene toon_lab` e, no jogo, com a flag `--toon`.

<p align="center">
  <img src="docs/screenshots/toon2d/ta01_kit_ui.png" alt="Laboratório Toon 2D — kit de UI fiel à prancha PR-G3 (pacote TA-01)" width="720" />
</p>

---

## Download Rápido (Windows)

> **Instalador Oficial v3.0.0 — Pronto para instalar!** Baixe diretamente na barra lateral direita em **[Releases → v3.0.0 (Maturidade Industrial, Cobertura Headless SwiftHand 16 Cenas / 16 Minijogos, Refatoração Modular, CI Completo & Contratos v4.0)](https://github.com/blightghp/alpha-kids/releases/latest)** (não precisa instalar .NET separadamente):

1. **Instalador Oficial do Windows (Recomendado):** baixe e execute **`AlphaKids-Setup-v3.0.0-win-x64.exe`** (~38,5 MB):
   - Instala automaticamente em **`Arquivos de Programas\Alpha Kids`** com desinstalador nativo integrado;
   - Cria ícone no **Menu Iniciar** e pergunta ao final (caixa de checagem) se deseja criar **ícone na Área de Trabalho**;
   - Detecta versões já instaladas permitindo **Reparar**, **Instalar novamente** ou **Atualizar e substituir** mantendo todos os perfis salvos;
   - Na desinstalação, permite escolher entre **remover apenas o software** (mantendo progresso) ou **desinstalar tudo** (incluindo pasta oculta de perfis, registros e temporários);
   - Avisa discretamente quando houver conexão com a internet e uma nova versão disponível para baixar (zero coleta de dados pessoais!).
2. **Verificação de integridade:** confira o checksum oficial em **`AlphaKids-v3.0.0-SHA256.txt`**.

*(Novidades **v3.0.0 — Etapa P-06: Maturidade Industrial & Plataforma Pronta para a Expansão `v4.0`**: cobertura headless `SwiftHand` em todas as **16 cenas**, **16 minijogos reais** e fluxos do `ParentalGateOverlay`, refatoração modular de `ExerciseGenerator`, `BrazilianMap3D` e `IslandMapScene` (`< 570` linhas), **50+ analisadores .NET reativados** com `0` avisos, contratos plug-and-play `v4.0` (`IStoryUnlockPolicy`, `IPlatformerStageCatalog`, `IPlatformerLauncher`), slot `Pass 3.5` isolado da Zona A BDA em `RenderPassGraph`, persistência forward-compatible `Schema v6 → v7`, CI completo no GitHub Actions com auditoria CVE/unsafe/Golden Replay/Inno Setup e **321 / 321 testes aprovados** — `125 FPS`, `6,3 MB VRAM` em Intel UHD Médio!)*

---

## Galeria do Jogo

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/v25_arraial_3d_terrain.png" alt="Ilha 3 Arraial Junino em Terreno 3D Toon com Dona Capivara Sanfoneira, Fogueira 3D e Bandeirinhas XPBD (v2.5.0)" />
      <br /><sub><strong>Ilha 3 — Arraial Junino em 3D Toon (v2.5.0)</strong> — Dona Capivara Sanfoneira, Grande Fogueira facetada, casinhas coloniais, bandeirinhas XPBD e Lalá voando</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/v25_folclore_3d_terrain.png" alt="Ilha 5 Sítio do Folclore em Terreno 3D Toon Noturno com Saci, Boi Estrela, Moinho e Vaga-lumes (v2.5.0)" />
      <br /><sub><strong>Ilha 5 — Sítio do Folclore em 3D Toon (v2.5.0)</strong> — Saci &amp; Boi Estrela, Moinho do Folclore, trilhas de lanternas douradas e vaga-lumes sob céu estrelado</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/v24_praia_3d_terrain.png" alt="Terreno 3D Toon da Ilha 1 Praia das Vogais com Lalá voando, Tico Tucano e Farol das 5 Vogais (v2.4.0)" />
      <br /><sub><strong>Ilha 1 em Terreno 3D Toon &amp; Lalá Voando (v2.4.0)</strong> — Praia das Vogais sem painel flutuante, Farol com 5 lentes coloridas A-E-I-O-U, Tico Tucano, Jangada e Lalá em voo</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/v24_splash_pindorama.png" alt="Tela Principal As Ilhas de Pindorama Sonora com Bia, Lalá, Caju, Lucas e Tico Tucano (v2.4.0)" />
      <br /><sub><strong>Tela Principal Pindorama Sonora (v2.4.0)</strong> — Elenco completo clicável no mirante (Bia, Lalá, Caju, Lucas Explorador e Tico Tucano) + legendas WCAG AAA</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/v23_style_pilot_3d.png" alt="Piloto 3D Toon-Ink Pindorama Sonora com Meshes CC0 e Zona A BDA (v2.3.0)" />
      <br /><sub><strong>Piloto 3D Toon-Ink &amp; Meshes CC0 (v2.3.0)</strong> — Farol do A-E-I-O-U, shader Gouache 3-bandas + Contorno Ink, Onda de Cor e Zona A Lexend 1,0×</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/v23_style_pilot_cast.png" alt="Folhas de Personagem Pindorama Sonora: Lalá, Lucas, Bia e Tico Tucano (v2.3.0)" />
      <br /><sub><strong>Guia de Estilo &amp; Folhas de Personagem (v2.3.0)</strong> — Lalá, Lucas, Bia e Tico Tucano com teste de silhueta e 5 expressões canônicas</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/v21_splash_subtitles.png" alt="Tela Principal Cinematográfica Alpha Kids v2.1.0 com Legendas WCAG AAA" />
      <br /><sub><strong>Tela Principal Diorama &amp; Legendas WCAG AAA (v2.1.0)</strong> — Farol, reflexos solares, mirante em madeira, trilha Bossa Nova/MPB e legenda sincronizada</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/v21_settings_subtitles.png" alt="Configurações de Vozes Naturais, Legendas e Trilha Brasileira (v2.1.0)" />
      <br /><sub><strong>Vozes Naturais, Legendas &amp; Música Brasileira (v2.1.0)</strong> — 3 personas recalibradas com DSP limpo, legenda global ON/OFF e controle de trilha</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/v21_worldmap_subtitles.png" alt="Mapa 3D do Arquipélago Brasileiro com 5 Trilhas Temáticas e Legendas (v2.1.0)" />
      <br /><sub><strong>Mapa 3D Estilizado &amp; 5 Trilhas ao Vivo (v2.1.0)</strong> — Crossfade entre Bossa Nova, Choro, Baião, Samba-Canção e Rock Nacional ao explorar as ilhas</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/v21_adivinha_saci_4lines.png" alt="Adivinha do Saci com 4 versos legíveis e legenda sincronizada (v2.1.0)" />
      <br /><sub><strong>Adivinha do Saci — 4 Versos &amp; Dica 2-Bone IK (v2.1.0)</strong> — Pergaminho folclórico revisado, vaga-lumes RC 2D, voz natural e legenda sincronizada</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/settings_graphics.png" alt="Painel de Nivelamento Gráfico 5-Perfis e GPU Local" />
      <br /><sub><strong>Nivelamento Gráfico &amp; GPU Local</strong> — Leitura automática da GPU, perfis Baixo/Médio/Alto/Ultra, chaves finas e Proteção 60 FPS</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/v21_educator_panel.png" alt="Painel do Educador com Síntese Pedagógica Inteligente e Botão Ouvir (v2.1.0)" />
      <br /><sub><strong>Painel do Educador &amp; Síntese Narrada (v2.1.0)</strong> — Perfil cognitivo INT8, calibração Elo/IRT, micro-arco HTN, botão Ouvir e relatório HTML</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/menu_arraial.png" alt="Tela Principal no Bioma Arraial Junino" />
      <br /><sub><strong>Diorama Arraial Junino (v1.5.5)</strong> — Casinhas coloniais, igrejinha, balões de São João e bandeirinhas XPBD com sombra</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/menu_folclore.png" alt="Tela Principal no Bioma Sítio do Folclore" />
      <br /><sub><strong>Diorama Sítio do Folclore (v1.5.5)</strong> — Lua detalhada, casarão iluminado, araucárias, vaga-lumes e Radiance Cascades 2D</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/island_praia.png" alt="Mapa Panorâmico de Fases — Praia das Vogais" />
      <br /><sub><strong>Mapa de Fases — Praia das Vogais (v1.5.0)</strong> — Grafo de estações, trilhas Bézier, ponte pênsil XPBD e avatar com 2-Bone IK</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/island_arraial.png" alt="Mapa Panorâmico de Fases — Arraial Junino" />
      <br /><sub><strong>Mapa de Fases — Arraial Junino (v1.5.0)</strong> — Bandeirinhas XPBD, fogueira Radiance Cascades 2D e pontes de reforço disléxico</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/island_folclore.png" alt="Mapa Panorâmico de Fases — Sítio do Folclore" />
      <br /><sub><strong>Mapa de Fases — Sítio do Folclore (v1.5.0)</strong> — Vaga-lumes em Flow Field O(1) com luz global 2D e trilha de lanternas</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/map3d.png" alt="Mapa 3D Estilizado do Arquipélago Brasileiro (v1.6.0)" />
      <br /><sub><strong>Mapa 3D Estilizado (v1.6.0)</strong> — 5 ilhas esculpidas (SH L2 + vento GPU), Oceano Gerstner, Boto DQS+FABRIK, jangada e TAA 3D</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/result.png" alt="Baú do Tesouro 3D com Física XPBD e Tampa Variacional (v1.6.0)" />
      <br /><sub><strong>Baú do Tesouro 3D (v1.6.0)</strong> — Carvalho e ouro em SH L2, tampa variacional Dojo, raios aditivos e 18 moedas/gemas XPBD 3D</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/triage_plan.png" alt="Triagem Inteligente e Plano Por Onde Começar" />
      <br /><sub><strong>Triagem Inteligente (5 Eixos)</strong> — Customização automática e guia "Por Onde Começar"</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/loading_neuro.png" alt="Tela de Carregamento Neurocientífica" />
      <br /><sub><strong>Carregamento Neurocientífico</strong> — Curiosidades de Neurociência da Leitura, Afetividade e Dislexia</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/minigame_livro.png" alt="Minijogo Livro Mágico com Cartas Táteis 3D SDF" />
      <br /><sub><strong>Livro Mágico (v1.4.0)</strong> — Cartas táteis 3D SDF com medalhões em cache GPU e sílabas coloridas</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/sticker_album.png" alt="Álbum de Figurinhas Colecionáveis Foil" />
      <br /><sub><strong>Álbum de Figurinhas (v1.4.0)</strong> — Cartas colecionáveis com brilho foil, molduras SDF e 24 curiosidades</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/settings_voices.png" alt="Configurações de Vozes Naturais e Acessibilidade" />
      <br /><sub><strong>3 Vozes Naturais Jovens + Narração ON/OFF</strong> — Lalá, Lucas e Bia com DSP acústico e modo silencioso</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/minigame_fabrica_sons.png" alt="Fábrica de Sons da Capivara (PhonemeBlend)" />
      <br /><sub><strong>Fábrica de Sons da Capivara (v1.8.0)</strong> — Síntese fonêmica com bolhas clicáveis, capivara engenheira e cartas 3D SDF</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/minigame_ponte_silabas.png" alt="Ponte das Sílabas (SyllableCloze)" />
      <br /><sub><strong>Ponte das Sílabas (v1.8.0)</strong> — Sílaba faltante brilhante (RC 2D), sapinho atravessando o riacho e tábuas táteis</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/minigame_memoria.png" alt="Memória da Floresta (MemoryMatch)" />
      <br /><sub><strong>Memória da Floresta (v1.8.0)</strong> — Pares palavra ↔ figura com sílabas coloridas, giro 3D suave e zero timer punitivo</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/minigame_adivinha.png" alt="Adivinha do Saci (RiddleRead)" />
      <br /><sub><strong>Adivinha do Saci (v1.8.0)</strong> — 20 charadas rimadas brasileiras, pergaminho com vaga-lumes RC 2D e dicas via IA</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/minigame_trem_frases.png" alt="Trem das Frases (SentenceBuild)" />
      <br /><sub><strong>Trem das Frases (v1.8.0)</strong> — Locomotiva Maria-Fumaça para ordenação sintática de frases culturais brasileiras</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/minigame_escada.png" alt="Escada Mágica (WordLadder)" />
      <br /><sub><strong>Escada Mágica (v1.8.0)</strong> — 20 pares mínimos letra a letra (PATO → GATO) contra confusão visual/auditiva</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/educator_system.png" alt="Painel do Educador — Aba Sistema & IA (Gerenciador Local SHA-256 e Golden Frame)" />
      <br /><sub><strong>Gerenciador Local, Atualizações &amp; Golden Frame (v2.0.0)</strong> — Pacotes Gemma 3 / ONNX (SHA-256), pasta oculta, Registro Windows e teste Q16.16</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/menu.png" alt="Tela Principal Diorama Praia das Vogais" />
      <br /><sub><strong>Diorama Praia das Vogais</strong> — Seletor ao vivo dos 5 biomas coerente com a preferência do usuário</sub>
    </td>
  </tr>
</table>

---

## Programa de Evolução v2.0 (Engenharia em Cascata)

O Alpha Kids está evoluindo em **etapas grandes e em cascata (`1 → 2 → 3 → 3.5 → 4 → 5 → 6`)**, documentadas com rigor de engenharia sênior:
- **[Plano Diretor v2.0 (Etapas em Cascata / Ondas SOTA)](docs/V2_MASTER_PLAN.md)** — Roadmap executivo, dependências e portões de auditoria revisados com linha de base **`Médio` (8 GB RAM / vídeo integrado)** e escalonamento até `Ultra`.
- **[ADR-0011 — Nivelamento Gráfico 5-Perfis & Dioramas Multi-Camada](docs/adr/0011-adaptive-graphics-tier-matrix-and-diorama-backdrops.md)** — Especificação da Etapa 3.5: auto-detecção da GPU local, governador dinâmico *performance-first* (`Baixo / Médio / Alto / Ultra`), repaginação artística dos 5 biomas em 6 camadas e nova Tela Principal cinematográfica coerente com a preferência do usuário.
- **[Investigação Científica de Baixo Nível — 5 Pilares (8 GB / iGPU)](docs/STATE_OF_THE_ART_LOW_SPEC_RESEARCH.md)** — Monografia com 16 técnicas de vanguarda (DOD SoA zero-alloc, UMA zero-copy, SDF `smin`, SH L2 + Radiance Cascades 2D, TAA 3D-only, Inercialização, 2-Bone IK/FABRIK, XPBD, DQS/Vento GPU, Utility/HTN, Flow Fields, Micro-MLP INT8 < 1 KB, Passo Fixo Q16.16 e Frame Pacer EWMA) e Plano de Experimentação em 4 Ondas.
- **[Síntese Científica Gráfica e Física](docs/RESEARCH_SYNTHESIS_GRAPHICS_PHYSICS.md)** — Tradução aplicada dos artigos de compressão neural com decoder compartilhado (BCF1 / AMD / Hypernetworks) e física variacional desacoplada (Dojo / OrbiSim).
- **[Especificação Matemática e de Sistemas](docs/MATH_AND_SYSTEMS_SPEC.md)** — Equações formais de DSP vocal, integradores variacionais, curvas Bézier LUT, SDF, SH L2, RC 2D, XPBD, IK, IA INT8 e Gemma 3 270M local.
- **[Benchmark & Orçamento 8 GB RAM / Vídeo Integrado](docs/PERFORMANCE_BENCHMARK_8GB_IGPU.md)** — Análise matemática e empírica de FLOPs, VRAM e RAM garantindo **60 FPS constantes em 8 GB RAM sem GPU dedicada** (Intel UHD / AMD Vega).
- **[Relatório de Auditoria AppSec & LGPD](docs/APPSEC_AUDIT_REPORT.md)** — Revisão completa OWASP / CWE / OWASP LLM / LGPD Art. 14 com **36 remediações aplicadas e testadas** (v1.3 a v2.1).
- **[Architecture Decision Records (ADRs 0001–0011)](docs/adr/)** — Decisões arquiteturais registradas.

---

## Pedagogia e Neurociência

Toda a experiência segue rigorosamente evidências científicas ([docs/PEDAGOGY.md](docs/PEDAGOGY.md)):

- **Método Fônico Sistemático e Explícito (PNA / Structured Literacy / Orton-Gillingham)**: progressão cumulativa em **57 habilidades** (consciência fonológica → vogais → 17 consoantes e famílias silábicas → palavras CVCV/CVCVCV → discriminação de espelhamento e surdas/sonoras → dígrafos `CH, LH, NH, RR, SS, QU/GU`, nasais e encontros consonantais → frases e compreensão).
- **Psicogênese da Língua Escrita (Emilia Ferreiro & Ana Teberosky)**: níveis reportados ao educador de `Pré-silábico (0)` a `Leitor fluente (5)`.
- **Design Inclusivo para Dislexia**:
  - Tipografia **Lexend** (OFL) com espaçamento ampliado (+8 %) para leitura + **Fredoka** (OFL) para títulos lúdicos.
  - Paleta acolhedora em creme (`#FBF5E6`) com alto contraste suave (`#2B2B2B`), sem itálico e sem texto justificado.
  - **Letra bastão (MAIÚSCULA)** por padrão (alternável para minúscula pelo educador) e **coloração alternada de sílabas** (azul/vermelho).
  - **100 % narrado em pt-BR com Legendas Globais WCAG AAA**, 5 trilhas musicais atmosféricas brasileiras com *voice ducking* automático, alvos táteis 3D grandes (≥ 96 px), sem cronômetro regressivo e política de andaimes (*scaffolding*) em 3 etapas com dica física 2-Bone IK em 16/16 minijogos.
- **Telas de Carregamento Educativas (42 Cartões Curados)**: animações temáticas acompanhadas de insights sobre neurociência do cérebro leitor, ciência da aprendizagem, afetividade e autonomia na alfabetização, história da escrita na humanidade, neurodiversidade na dislexia e dicas práticas para família e escola.

---

## Motor Adaptativo Inteligente

Implementado em domínio puro (`AlphaKids.Domain`, zero dependências externas — [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)):

1. **Triagem Inicial Inteligente (`IntakeTriageEngine`)**: 7 perguntas de múltipla escolha que calculam 5 indicadores cognitivos e customizam automaticamente formato de letra, sílabas coloridas, ritmo de voz, tamanho da sessão, minijogos priorizados e orientações *"Por Onde Começar"*.
2. **Avaliação Lúdica em Escada (`PlacementEngine`)**: calibra em 8–14 desafios o nível de leitura inicial (0–5) e semeia os estados iniciais.
3. **Bayesian Knowledge Tracing (`KnowledgeTracer`)**: estima `P(Known)` de cada uma das 57 habilidades considerando acertos, deslizes e chutes.
4. **Controlador ZPD (`DifficultyController`)**: ajusta distratores para manter a criança na Zona de Desenvolvimento Proximal (**70–85 %** de sucesso).
5. **Repetição Espaçada (`LeitnerScheduler`)**: 5 caixas de revisão (`1, 2, 4, 8, 16` sessões).
6. **Analisador de Padrões de Erro Disléxicos (`ErrorPatternAnalyzer`)**: detecta *Espelhamento* (`B/D/P/Q`, `N/U`, `M/W`), *Surdas/Sonoras* (`P/B`, `T/D`, `F/V`, `C/G`, `S/Z`, `X/J`), *Vogais*, *Ordem de Sílabas* e *Dígrafos*, inserindo atividades de reforço e relatando evidências no **Painel do Educador** e no **Relatório HTML imprimível**.

### Os 15 Minijogos Brasileiros (16 Modelos de Exercícios)
| Minijogo | Habilidade / Mecânica |
|---|---|
| **Balões da Lalá** | Associação som-letra na praia com cordas elásticas XPBD |
| **Pomar do Cajueiro** | Caça às sílabas em frutas tropicais |
| **Trem das Sílabas** | Montagem de palavras na Maria-fumaça (clique ou arraste) |
| **Sapo da Lagoa** | Consciência fonológica de rimas e som inicial |
| **Tambor do Boi-Bumbá** | Contagem rítmica de sílabas com o Boi-Bumbá |
| **Lagoa Espelhada** | Discriminação visual de letras espelhadas (`b/d/p/q`) |
| **Pescaria Junina** | Leitura auditiva e pares mínimos (`PATO × BATO`, `FACA × VACA`) |
| **Livro Mágico** | Leitura silenciosa de palavras (ilustradas) e compreensão de frases |
| **Areia Mágica** | Traçado multissensorial A–Z na areia da praia com Spatial Hashing $O(1)$ |
| **Fábrica de Sons da Capivara** | Síntese fonêmica / junção de sons com bolhas clicáveis |
| **Ponte das Sílabas** | Completar sílaba faltante na ponte pênsil sobre o riacho |
| **Memória da Floresta** | Pares palavra ↔ figura com sílabas coloridas e zero timer punitivo |
| **Adivinha do Saci** | Leitura compreensiva de 20 charadas rimadas culturais brasileiras |
| **Trem das Frases** | Ordenação sintática de frases nos vagões da locomotiva |
| **Escada Mágica** | Transformação letra a letra em 20 pares mínimos (`PATO → GATO`) |

---

## Apoie o Projeto (Sponsor & Pix)

O **Alpha Kids** é oferecido gratuitamente para famílias, escolas públicas e salas de AEE com o sonho de garantir que **toda criança brasileira com dislexia aprenda a ler com alegria e dignidade**.

Se este projeto faz diferença para você, sua família ou sua escola, considere apoiar o desenvolvimento contínuo de novas ilhas, reconhecimento de voz infantil, versões para tablet/Android e recursos de acessibilidade:

### Doação via Pix (Brasil)
| Campo | Dados Oficiais |
|---|---|
| **Titular / Razão Social** | **Lexikognos Apoio A Educacao LTDA** |
| **Chave Pix (CNPJ)** | **`68.352.391/0001-47`** |
| **Contato** | `contato@lexikognos.com.br` |

### GitHub Sponsors
Você também pode patrocinar o projeto diretamente pelo botão **Sponsor** no topo deste repositório:
- **[Patrocinar via GitHub Sponsors (@blightghp)](https://github.com/sponsors/blightghp)**

*(Dentro do próprio jogo, na tela inicial em **Sobre e Apoiar**, também há um botão com cópia rápida da Chave Pix CNPJ.)*

---

## Como Compilar e Executar a partir do Código-Fonte

### Pré-requisitos
- **Windows 10/11 (x64)**
- **.NET 9 SDK** (`dotnet --version` ≥ 9.0)

```powershell
git clone https://github.com/blightghp/alpha-kids.git
cd alpha-kids

# Compilar em Release (0 avisos, 0 erros)
dotnet build AlphaKids.sln -c Release

# Rodar todos os 261 testes automatizados
dotnet test AlphaKids.sln -c Release

# Executar o jogo
dotnet run --project src/AlphaKids.Game -c Release

# Gerar o Instalador Oficial Windows x64 (Inno Setup 6)
powershell -ExecutionPolicy Bypass -File scripts/build-installer.ps1
```

### Atalhos de Desenvolvimento & QA
```powershell
# Testar qualquer minijogo diretamente (dificuldade 1 a 5)
dotnet run --project src/AlphaKids.Game -- --minigame WordBuild --difficulty 2

# Abrir galeria de arte procedural (84 ilustrações + Lalá + 5 mundos)
dotnet run --project src/AlphaKids.Game -- --scene gallery

# Abrir diretamente qualquer cena (splash, legal, welcome, welcome_child, triage, triage_plan, loading, profiles, map, result, album, educator, settings)
dotnet run --project src/AlphaKids.Game -- --scene map --dev-services --seed 42
```

---

## Arquitetura & Documentação

```text
src/
  AlphaKids.Domain/          Regras pedagógicas, 306 palavras, 57 habilidades, 16 exercícios, IA determinística INT8/Utility/HTN/Elo, física Q16.16/XPBD/IK e 42 cartões neurocientíficos
  AlphaKids.Application/     Casos de uso e serviços (perfis, onboarding/LGPD, avaliação, sessões, relatórios)
  AlphaKids.AI/              Camada opcional de IA local (Google Gemma 3 270M/1B com SHA-256, OWASP LLM01/LLM05 e auto-descarga 90 s)
  AlphaKids.Infrastructure/  Persistência JSON atômica + pasta oculta `.alphakids` + Registro Windows, TTS pt-BR natural (OneCore/SAPI5 + DSP), compositor de 5 trilhas brasileiras, update check privado e exportador HTML5
  AlphaKids.Game/            Cliente desktop Raylib-cs (dioramas 2D SDF/RC2D, 3D estilizado SH-L2/Gerstner/TAA, legendas WCAG AAA, 16 telas e 15 minijogos)
installer/
  AlphaKids.iss              Instalador e desinstalador oficial Windows x64 (Inno Setup 6)
tests/
  AlphaKids.Domain.Tests/          175 testes unitários
  AlphaKids.Application.Tests/     15 testes de aplicação
  AlphaKids.Infrastructure.Tests/  53 testes de infraestrutura
```

- [Roadmap de Engenharia](docs/ROADMAP.md) • [Arquitetura](docs/ARCHITECTURE.md) • [Pedagogia](docs/PEDAGOGY.md) • [Game Design](docs/GAME_DESIGN.md) • [ADRs](docs/adr/) • [Checklist QA](docs/QA_CHECKLIST.md) • [Changelog](CHANGELOG.md) • [Contribuir](CONTRIBUTING.md)

---

## Licença e Aparato Legal

- **Titularidade**: **Lexikognos Apoio A Educacao LTDA** — CNPJ **`68.352.391/0001-47`** (Marca **Léxikognos**).
- **Licença de Uso**: Gratuito para uso domiciliar, familiar, escolar e AEE. Consulte os termos completos de direitos autorais, autorização de reprodução e restrições comerciais em [LICENSE](LICENSE) e na tela de primeiro acesso do jogo.
- **Privacidade Infantil (LGPD Art. 14 & ECA)**: Armazenamento 100 % local na pasta oculta `%USERPROFILE%\.alphakids` (com preferências não-PII em `HKCU\Software\Lexikognos\AlphaKids` e temporários em `%TEMP%\AlphaKids`), zero envio de dados pessoais à internet, checagem opcional somente leitura de versão no GitHub Releases sem PII, verificação de data de nascimento e autorização obrigatória de responsável legal maior de 18 anos no acesso infantil. Consulte [SECURITY.md](SECURITY.md).
- **Fontes e Bibliotecas**: Lexend & Fredoka (SIL OFL 1.1), Raylib-cs (Zlib), .NET 9 (MIT).

<div align="center">
  <br />
  <sub><strong>Desenvolvido por Léxikognos</strong> • Lexikognos Apoio A Educacao LTDA • CNPJ 68.352.391/0001-47</sub>
</div>
