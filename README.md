# Alpha Kids

> **Aprender a ler brincando** — Ferramenta gamificada de apoio à alfabetização para crianças brasileiras com dislexia, do **nível 0 (pré-silábico)** ao **leitor fluente**.

Construído em **C# / .NET 9** com **Clean Architecture**, gráficos e animações **2D e 3D** (Raylib-cs), síntese de voz nativa em **português do Brasil (pt-BR)**, arte vetorial procedural brasileira e um **motor adaptativo inteligente** baseado em evidências pedagógicas.

---

## Principais Recursos

### Pedagogia Baseada em Evidências ([docs/PEDAGOGY.md](docs/PEDAGOGY.md))
- **Método Fônico Sistemático e Explícito (PNA / Structured Literacy / Orton-Gillingham)**: progressão estruturada de consciência fonológica → vogais → consoantes e famílias silábicas → palavras simples → dígrafos e sílabas complexas → frases e compreensão.
- **Psicogênese da Língua Escrita (Ferreiro & Teberosky)**: níveis de leitura exibidos na nomenclatura usada por educadores brasileiros (*Pré-silábico* a *Leitor fluente*).
- **Acessibilidade para Dislexia**:
  - Tipografia **Lexend** (OFL) com espaçamento ampliado (+8 %), suporte completo a acentuação em pt-BR, sem itálico e sem texto justificado.
  - Paleta acolhedora em fundo creme (`#FBF5E6`) com texto cinza-escuro (`#2B2B2B`) para reduzir ofuscamento visual.
  - **Letra bastão (MAIÚSCULA)** por padrão, com opção de alternar para minúscula nas *Configurações*.
  - **Coloração alternada de sílabas** (azul / vermelho) automática em níveis iniciais ou como dica.
  - **100 % narrado em pt-BR** com botão 🔊 em todas as telas, alvos grandes (≥ 96 px), sem cronômetros punitivos e política de andaimes (*scaffolding*) em 3 passos (nunca há *game over*).

### Conformidade Legal, Triagem Inteligente & Neurociência nas Transições (v1.1)
- **Termo Legal & Marca Léxikognos**: No primeiro acesso, exibe o Termo de Autorização de Direitos de Reprodução, Propriedade Intelectual (LDA 9.610/1998 e Lei de Software 9.609/1998) e Privacidade Infantil (LGPD Art. 14 / ECA) vinculado à **Lexikognos Apoio A Educacao LTDA (CNPJ 68.352.391/0001-47)**, com assinatura discreta `"Desenvolvido por Léxikognos"` no rodapé.
- **Triagem de Acesso & Autorização Parental**: Identifica *Professor(a)*, *Responsável* ou *Criança*; quando acessado por criança, solicita data de nascimento/idade e exige autorização de responsável legal maior de 18 anos com data de nascimento e grau de parentesco.
- **Algoritmo de Triagem Inicial (`IntakeTriageEngine`)**: 7 perguntas de múltipla escolha que calculam 5 indicadores cognitivos e customizam automaticamente apresentação visual, ritmo de voz, minijogos priorizados, ilha inicial e orientações *"Por Onde Começar"*.
- **Telas de Carregamento Neurocientíficas (`LoadingTransitionScene`)**: Animações da Lalá voando sobre o Brasil acompanhadas de 42 cartões curados (*Stanislas Dehaene — Os Neurônios da Leitura & Como Aprendemos*, *Paulo Freire*, história da leitura, dislexia e dicas de alfabetização) com narração pt-BR e arquitetura de engajamento positivo.

### Motor Adaptativo Inteligente ([docs/ARCHITECTURE.md](docs/ARCHITECTURE.md))
- **Avaliação Inicial (*Aventura de Boas-Vindas*)**: escada adaptativa em 6 estágios que posiciona a criança entre os níveis 0 e 5 em 8–14 desafios e semeia os estados iniciais das habilidades.
- **Bayesian Knowledge Tracing (BKT)**: estima continuamente a probabilidade de domínio (`P(Known)`) de cada uma das 57 habilidades curriculares.
- **Controlador de Dificuldade (ZPD)**: mantém a taxa de acerto na Zona de Desenvolvimento Proximal (70–85 %), ajustando quantidade e semelhança de distratores.
- **Repetição Espaçada (Leitner)**: 5 caixas de revisão para consolidar letras, sílabas e palavras desafiadoras.
- **Analisador de Padrões de Erro Disléxicos**: detecta automaticamente *Espelhamento* (`B/D/P/Q`, `N/U`, `M/W`), *Surdas/Sonoras* (`P/B`, `T/D`, `F/V`, `C/G`, `S/Z`, `X/J`), *Vogais* (`E/I`, `O/U`), *Ordem de Sílabas* e *Dígrafos*, inserindo atividades de reforço e relatando tudo ao educador.

### Cultura Brasileira, 2D/3D e Gamificação ([docs/GAME_DESIGN.md](docs/GAME_DESIGN.md))
- **Lalá, a arara-azul**: mascote animada com 6 expressões emocionais.
- **Mapa 3D do Brasil**: 5 ilhas temáticas animadas em 3D (*Praia das Vogais*, *Floresta Amazônica*, *Arraial Junino*, *Rio dos Botos* e *Sítio do Folclore*) + **Baú do Tesouro 3D** ao fim das sessões.
- **9 Minijogos Animados**: *Balões da Lalá*, *Pomar do Cajueiro*, *Trem das Sílabas*, *Sapo da Lagoa*, *Tambor do Boi-Bumbá*, *Lagoa Espelhada*, *Pescaria Junina*, *Livro Mágico* e *Areia Mágica* (traçado multissensorial A–Z).
- **Sistema de Progresso**: estrelas por esforço, **Álbum com 24 Figurinhas** da fauna, culinária e folclore brasileiro (com curiosidades narradas), insígnias de nível e desbloqueio de ilhas.
- **Painel do Educador & Relatório HTML**: protegido por verificação para adultos, com gráficos de domínio por habilidade, padrões de erro detectados, recomendações pedagógicas e exportação de relatório HTML imprimível.

---

## Como Executar

### Pré-requisitos
- **Windows 10/11 (x64)**
- **.NET 9 SDK** (`dotnet --version` ≥ 9.0)
- *(Recomendado)* Voz pt-BR instalada no Windows (ex.: *Microsoft Maria Desktop* em Configurações do Windows → Hora e Idioma → Fala). Se não houver voz disponível, o jogo funciona normalmente com recursos visuais.

### Compilar e jogar
```powershell
dotnet build AlphaKids.sln -c Release
dotnet run --project src/AlphaKids.Game -c Release
```

### Rodar todos os testes automatizados (138 testes)
```powershell
dotnet test AlphaKids.sln -c Release
```

### Gerar executável independente (win-x64)
```powershell
dotnet publish src/AlphaKids.Game -c Release -r win-x64 --self-contained true -o publish/win-x64
```

### Opções de linha de comando (Desenvolvimento & QA)
```powershell
# Testar qualquer minijogo diretamente (dificuldade 1 a 5)
dotnet run --project src/AlphaKids.Game -- --minigame WordBuild --difficulty 3

# Abrir a galeria de arte procedural (84 ilustrações, mascote e 5 mundos)
dotnet run --project src/AlphaKids.Game -- --scene gallery

# Ir direto para uma cena específica (splash, legal, welcome, welcome_child, triage, triage_plan, loading, profiles, create, placement, map, session, result, album, educator, settings)
dotnet run --project src/AlphaKids.Game -- --scene map --dev-services --seed 42
```

---

## Arquitetura do Projeto

```text
src/
  AlphaKids.Domain/          Regras pedagógicas, léxico (306 palavras), currículo (57 habilidades) e motor adaptativo (0 dependências)
  AlphaKids.Application/     Casos de uso e portas (perfis, avaliação, sessões, relatórios)
  AlphaKids.Infrastructure/  Persistência JSON atômica, TTS pt-BR (System.Speech) e exportador HTML5
  AlphaKids.Game/            Cliente desktop Raylib-cs (renderização 2D/3D, áudio procedural, arte, 10 telas e 9 minijogos)
tests/
  AlphaKids.Domain.Tests/          Testes do currículo, gerador de exercícios e motor adaptativo
  AlphaKids.Application.Tests/     Testes dos serviços de aplicação
  AlphaKids.Infrastructure.Tests/  Testes de persistência, recuperação de corrupção, HTML e fala
docs/
  ROADMAP.md, ARCHITECTURE.md, PEDAGOGY.md, GAME_DESIGN.md, QA_CHECKLIST.md, adr/
```

Os dados locais ficam salvos com privacidade (apenas primeiro nome, sem envio à internet) em `%LOCALAPPDATA%\AlphaKids\profiles` e os relatórios exportados em `%USERPROFILE%\Documents\AlphaKids\Relatorios`.

---

## Documentação de Engenharia
- [Roadmap de Engenharia](docs/ROADMAP.md)
- [Arquitetura de Software](docs/ARCHITECTURE.md)
- [Fundamentação Pedagógica & Currículo](docs/PEDAGOGY.md)
- [Game Design Document](docs/GAME_DESIGN.md)
- [Checklist de QA & Acessibilidade](docs/QA_CHECKLIST.md)
- [Registros de Decisão Arquitetural (ADRs)](docs/adr/)
- [Guia de Contribuição](CONTRIBUTING.md)
- [Changelog](CHANGELOG.md)
