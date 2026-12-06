# ADR-0013: Fila de Comandos Adiada no `SceneManager`, *Crash Flight Recorder* Zero-PII e Fonte Única de Versão

- **Status:** Aceito e Implantado (Etapa P-01 — `v2.1.1`)
- **Data:** 2026-12-06
- **Responsável:** Equipe Sênior de Engenharia de Software — Lexikognos Apoio A Educacao LTDA (`CNPJ 68.352.391/0001-47`)

## Contexto
O teste de uso humano na versão `v2.0.0` registrou fechamentos abruptos (`System.InvalidOperationException: Collection was modified; enumeration operation may not execute` em `SceneManager.Draw()`) ao clicar nos botões protegidos por `ParentalGateOverlay` (*Área Educador* na `SplashScene`, *Educador* na `ProfileSelectScene`, *Educador* e *Ajustes* na `WorldMapScene`). Além disso, o processo encerrava sem gravar log local de falhas, mantinha um desvio silencioso por `NotImplementedException` em `GameApp.cs:241` e repetia o número de versão em 5 arquivos.

## Decisão
1. **Atomicidade de Cenas (`SceneManager` v2 + `Input` Isolation):**
   - `SceneManager.Draw()` percorre um array pré-alocado `_drawSnapshot` (`0 B/frame` GC) em vez de enumerar `_stack` diretamente.
   - Qualquer chamada reentrante a `Push()`, `Pop()` ou `Go()` durante `Draw()` suprime cliques remanescentes do quadro e é enfileirada em `_pendingCommands`, sendo aplicada atomicamente em `FlushPendingCommands()` imediatamente após o término da varredura.
   - `Input.InteractionEnabled` permanece ativo exclusivamente para a cena do topo (`i == count - 1`), impedindo hover ou clique indesejado em cenas por baixo de overlays.
2. **Crash Flight Recorder Zero-PII (`CrashFlightRecorder` + `Program.cs`):**
   - Captura global de `AppDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException` e exceções do loop principal.
   - Mantém anel fixo de 64 eventos estruturais sem dados pessoais (LGPD Art. 14), sanitiza caminhos de perfil do SO (`<USER_HOME>` / `<USER>`), valida ausência de symlinks (`CWE-59`), grava atomicamente via `.tmp → Move` em `%USERPROFILE%\.alphakids\logs` e rotaciona para no máximo 10 logs, com visibilidade e acesso seguro na aba *Sistema & IA* do `EducatorPanelScene`.
3. **Eliminação do Modo Demo Silencioso:** removido `catch (NotImplementedException)` em `GameApp.cs`; falhas reais de I/O na pasta de perfis gravam log zero-PII e exibem banner visível de aviso na `SplashScene`.
4. **Fonte Única de Versão (`AppVersionInfo` + `Directory.Build.props`):** `<Version>` em `Directory.Build.props` passa a ser a única origem consumida por `AppVersionInfo.Current`, `build-installer.ps1` e `installer/AlphaKids.iss`.

## Consequências
- **Positivas:** Elimina definitivamente o crash P0 do Portão Parental, inaugura a suíte `tests/AlphaKids.Game.Tests` com 0 B/frame GC validado, entrega rastreabilidade local segura para suporte escolar/familiar e impede divergência de versões entre binário e instalador.
- **Riscos Mitigados:** CWE-59 (symlinks em logs), CWE-400 (rotação 10 logs + teto 32 KB), LGPD Art. 14 (zero PII nos logs).
