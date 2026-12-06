# Política de Segurança e Privacidade Infantil — Alpha Kids

A **Lexikognos Apoio A Educacao LTDA** (CNPJ `68.352.391/0001-47`) trata a segurança e a privacidade de crianças como prioridade absoluta.

## Privacidade por Design (LGPD Art. 14 & ECA) e Controles AppSec
- O Alpha Kids funciona **100 % offline**, sem servidores remotos, sem telemetria, sem anúncios e sem rastreadores de terceiros.
- Todos os perfis, registros de autorização parental e relatórios ficam salvos exclusivamente na máquina local (`%LOCALAPPDATA%\AlphaKids`), com limites estritos de tamanho/profundidade JSON, bloqueio de symlinks (`ReparsePoint`) e quarentena automática de arquivos corrompidos.
- Relatórios HTML exportados incluem cabeçalho restritivo `Content-Security-Policy` (`default-src 'none'`), validação de containment de caminho e verificação de arquivo local `.html` antes de abertura no navegador.
- Nenhum código `unsafe` é compilado no projeto; chamadas Win32 nativas (`winmm.dll`, `opengl32.dll`) utilizam pinning estrito de `System32` e sincronização atômica de handles.
- Auditoria técnica completa disponível em [docs/APPSEC_AUDIT_REPORT.md](docs/APPSEC_AUDIT_REPORT.md).

## Como reportar uma vulnerabilidade ou falha crítica
Caso encontre qualquer vulnerabilidade de segurança, problema de privacidade ou falha crítica:
- Envie um e-mail para **contato@lexikognos.com.br** com o assunto `[SEGURANÇA] Alpha Kids`, ou
- Abra um alerta privado via *Security Advisories* neste repositório GitHub.

Responderemos com prioridade máxima para proteger crianças, famílias e escolas.
