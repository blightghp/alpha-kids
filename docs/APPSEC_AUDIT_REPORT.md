# Relatório de Auditoria e Revisão AppSec — Alpha Kids v1.3.0 / Programa v2.0

> **Classificação:** Documento de Engenharia de Segurança Aplicada (AppSec & Privacidade Infantil — LGPD Art. 14 / ECA)
> **Controlador / Titular:** Lexikognos Apoio A Educacao LTDA (`CNPJ 68.352.391/0001-47`)
> **Escopo Auditado:** 100% da base de código (`Domain`, `Application`, `Infrastructure`, `Game`), dependências NuGet transitivas, pipeline CI/CD (`.github/workflows/ci.yml`), fronteiras nativas (Win32/WinMM/OpenGL/WinRT) e arquitetura futura das Etapas 2–6 (incluindo IA local Google Gemma 3).
> **Referenciais:** OWASP ASVS v4.0, CWE Top 25, OWASP Top 10 for LLM Applications (2025) e LGPD Art. 14 (Dados de Crianças e Adolescentes).

---

## 1. Resumo Executivo

- **Vulnerabilidades em Dependências (Supply Chain / SCA):** **0 vulnerabilidades conhecidas** confirmadas via `dotnet list AlphaKids.sln package --vulnerable --include-transitive` em todos os 7 projetos.
- **Superfície de Rede:** **ZERO tráfego de rede** (`HttpClient`, `Socket`, `WebClient` inexistentes no código de produção) — isolamento completo contra exfiltração de dados infantis.
- **Código Inseguro (`unsafe`):** **ZERO blocos `unsafe`**; a permissão `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` foi **removida** de `AlphaKids.Game.csproj`.
- **Achados Identificados e Corrigidos nesta Revisão:** **10 achados concretos (`SEC-01` a `SEC-10`)** — sendo **2 Altos**, **5 Médios**, **2 Baixos** e **1 Conjunto de Controles Preventivos (Etapas 5–6)** — **todos 100% remediados** (com testes unitários de regressão AppSec dedicados) ou formalizados como portões obrigatórios de engenharia.

---

## 2. Matriz Detalhada de Achados e Remediações

| ID | Sev. | CWE / OWASP | Componente | Risco Identificado | Remediação Aplicada | Status |
|---|---|---|---|---|---|---|
| **SEC-01** | **ALTA** | CWE-362, CWE-416, CWE-427 | `Infrastructure/Speech/WinMmWavePlayer.cs` | `Stop()` invocava `waveOutReset` fora do lock `_sync` enquanto a thread worker podia executar `waveOutClose` (condição de corrida / *use-after-close* em handle nativo Win32); `DllImport("winmm.dll")` sem pinning de diretório (`System32`). | Serializados `waveOutPrepareHeader`, `waveOutWrite`, `waveOutReset`, `waveOutUnprepareHeader` e `waveOutClose` sob `_sync` com limpeza atômica de `_hWaveOut`; adicionado `[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]` em todos os P/Invokes (`winmm.dll` e `opengl32.dll`). | **CORRIGIDO** |
| **SEC-02** | **ALTA** | CWE-78, CWE-22, CWE-79 | `Game/Scenes/EducatorPanelScene.cs` & `Infrastructure/Reports/HtmlReportExporter.cs` | `Process.Start(UseShellExecute=true)` não validava extensão, existência local ou symlinks/UNC antes de abrir o arquivo; `HtmlReportExporter` não verificava *path containment* estrito, nomes reservados Windows (`CON`, `NUL`, `PRN`, `AUX`, `COM1..9`, `LPT1..9`) nem cabeçalho `Content-Security-Policy` no HTML exportado. | (1) `HtmlReportExporter`: escrita atômica via `.tmp`, verificação estrita de containment dentro de `OutputDirectory`, bloqueio de nomes reservados Windows e `<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; img-src data:; base-uri 'none'; form-action 'none';">` + `referrer: no-referrer`. (2) `EducatorPanelScene.TryOpenInBrowser`: valida que o caminho existe, é local (rejeita `\\` UNC), não é `ReparsePoint`/symlink e termina em `.html`. | **CORRIGIDO** |
| **SEC-03** | **MÉDIA** | CWE-190, CWE-770 | `Infrastructure/Speech/VoiceProsodyDsp.cs` | Aritmética 32-bit `chunkSize + (chunkSize & 1)` podia sofrer *integer overflow* em cabeçalhos WAV corrompidos (`chunkSize == int.MaxValue`) e não havia teto de tamanho para alocação de amostras PCM. | Convertida navegação de chunks para `long` com validação contra retrocesso, teto de arquivo `16 MB`, `MaxSampleCount = 4_000_000`, `sampleRate ∈ [8000, 96000]` e `channels ∈ [1, 8]`. | **CORRIGIDO** |
| **SEC-04** | **MÉDIA** | CWE-91, CWE-770 | `Infrastructure/Speech/SsmlProsodyBuilder.cs` | `SecurityElement.Escape` preserva caracteres de controle XML 1.0 ilegais (`0x00..0x08`, `0x0B`, `0x0C`, `0x0E..0x1F`), podendo quebrar parsers SSML ou provocar síntese de textos gigantes (DoS de memória/áudio). | Adicionado filtro estrito de remoção de caracteres de controle XML ilegais + limite máximo `MaxSpeechLength = 600` caracteres em `PreprocessForSpeech`. | **CORRIGIDO** |
| **SEC-05** | **MÉDIA** | CWE-400, CWE-502, CWE-59 | `Infrastructure/Persistence/JsonProfileRepository.cs` & `JsonLegalConsentRepository.cs` | Desserialização JSON sem `MaxDepth`, sem teto de tamanho em disco, sem proteção contra symlinks (`ReparsePoint`) e sem limite de arquivos em `LoadAll()` (risco de OOM/DoS local, crítico em PCs com 8 GB de RAM). | Configurado `MaxDepth = 16` (perfis) / `12` (consentimento), limites de arquivo (`2 MB` perfil / `256 KB` consentimento com quarentena automática), bloqueio de `FileAttributes.ReparsePoint` e teto `MaxProfilesToLoad = 100`. | **CORRIGIDO** |
| **SEC-06** | **MÉDIA** | CWE-20 | `Game/Core/LaunchOptions.cs` | `Enum.Parse`, `int.Parse`, `float.Parse` e splits de `--click` sem tratamento causavam crash imediato se argumentos CLI fossem malformados; `--screenshot` aceitava qualquer extensão. | Reescrito com `TryParse` defensivo em todas as opções, limites de frame `[0, 36000]`, tamanho máximo de nome de cena e restrição de `--screenshot` apenas para `.png`. | **CORRIGIDO** |
| **SEC-07** | **MÉDIA** | CWE-250 | `AlphaKids.Game.csproj` & `.github/workflows/ci.yml` | `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` ativo sem uso real; workflow de CI sem escopo mínimo de permissões no `GITHUB_TOKEN`. | Removido `AllowUnsafeBlocks` do `.csproj` e definido `permissions: contents: read` no topo de `ci.yml`. | **CORRIGIDO** |
| **SEC-08** | **BAIXA** | CWE-770 | `Infrastructure/Speech/WindowsSpeechService.cs` | Cache LRU em RAM limitado apenas por contagem (64 itens × 256 KB ≈ 16 MB). | Adicionado teto duplo: máximo **48 itens E 6 MB totais** (`MaxCacheBytes = 6 MB`), preservando RAM em máquinas de 8 GB. | **CORRIGIDO** |
| **SEC-09** | **BAIXA (I/O DoS + Perf)** | CWE-400 | `Game/Scenes/WelcomeOnboardingScene.cs` | `DrawRoleSelectionStep()` executava `Services.App.Profiles.ListProfiles()` (leitura de disco + desserialização JSON) **60 vezes por segundo** dentro de `OnDraw()`. | Resultado cacheado uma única vez em `Enter()` (`_hasExistingProfiles`), eliminando 100% do I/O por frame. | **CORRIGIDO** |
| **SEC-10** | **PREVENTIVO (Etapas 5–6)** | OWASP LLM01, LLM05, CWE-494 | `ADR-0008` / `V2_MASTER_PLAN.md` | Riscos futuros ao introduzir modelos locais **Google Gemma 3 (GGUF)** e **Piper (ONNX)**: adulteração de arquivo de modelo, *prompt injection* via nome da criança, alucinações inapropriadas para crianças e exaustão de CPU/RAM. | Formalizados **4 portões obrigatórios de AppSec** para as Etapas 5–6 (detalhados na Seção 3 abaixo). | **GOVERNANÇA ATIVA** |

---

## 3. Controles Obrigatórios de AppSec para as Etapas 2–6 (Security by Design)

1. **Integridade de Shaders & Recursos (Etapas 2 e 4):**
   - Todos os shaders GLSL 330 e coeficientes compactos de materiais são **embutidos como `EmbeddedResource` assinados dentro do assembly** (nunca carregados de pastas externas editáveis sem verificação), impedindo injeção de shader malicioso ou crash por arquivo adulterado.
2. **Privacidade Infantil & Minimização de Dados (LGPD Art. 14 — Todas as Etapas):**
   - Persistência estritamente local em `%LOCALAPPDATA%\AlphaKids`; nenhum CPF, endereço, e-mail ou áudio gravado da criança é coletado ou enviado pela rede.
   - O `ParentalGateOverlay` protege consistentemente Painel do Educador, Configurações e (na Etapa 6) o Gerenciador Opcional de Pacotes Locais.
3. **Blindagem de IA Local — Google Gemma 3 (Etapa 5 — OWASP LLM Top 10):**
   - **Verificação Criptográfica (CWE-494):** Todo arquivo `.gguf` (Gemma 3) ou `.onnx` (Piper) só é carregado após validação de **SHA-256 em manifesto fixado no código**, rejeitando symlinks (`ReparsePoint`) e tamanhos fora da faixa esperada.
   - **Defesa contra Prompt Injection (LLM01):** Campos controlados pelo usuário (ex.: nome da criança) passam por sanitização estrita (`[A-Za-zÀ-ÿ ]`, máx. 18 chars) e são inseridos apenas como dados delimitados, jamais como diretivas de sistema.
   - **Saída Determinística Segura (LLM05 / Child Safety):** 100% do texto gerado pelo Gemma 3 passa por um **Validador C# Determinístico** (bloqueio de vocabulário impróprio, verificação de idioma pt-BR, silabificação válida, aderência à fronteira BKT e limite de tamanho). Qualquer reprovação aciona instantaneamente o fallback determinístico curado.
   - **Isolamento de Recursos:** Inferência confinada a thread `BelowNormal` com timeout rígido (`≤ 2,5 s`), `MaxTokens ≤ 96` e `ContextSize = 512`.

---

## 4. Verificação Automatizada de Segurança

A suíte `tests/AlphaKids.Infrastructure.Tests` e `tests/AlphaKids.Domain.Tests` foi expandida com testes dedicados validando:
- Rejeição segura de WAVs com `chunkSize = int.MaxValue` (CWE-190) e cabeçalhos inválidos;
- Remoção de caracteres de controle XML ilegais e truncamento `MaxSpeechLength` no `SsmlProsodyBuilder` (CWE-91 / CWE-770);
- Presença obrigatória do cabeçalho `Content-Security-Policy` e bloqueio de nomes reservados Windows (`CON`, `NUL`, `../`) no `HtmlReportExporter` (CWE-22 / CWE-79);
- Quarentena automática de JSONs acima de 2 MB e proteção de profundidade máxima no `JsonProfileRepository` (CWE-400);
- Decisão determinística do `HardwareTierAdvisor` para benchmarks de 8 GB RAM / vídeo integrado.
