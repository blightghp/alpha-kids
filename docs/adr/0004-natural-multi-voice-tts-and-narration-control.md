# ADR-0004: Motor de Voz Natural Multi-Persona (pt-BR) e Controle de Narração

- **Status:** Aceito (Implementado na Etapa 1 — v1.3.0)
- **Data:** 2026-12-05
- **Responsável:** Equipe de Engenharia Sênior — Léxikognos

## Contexto
Na v1.2, `WindowsSpeechService` utilizava exclusivamente `System.Speech.Synthesis` (SAPI5 legado), expondo apenas uma voz adulta (`Microsoft Maria Desktop`) configurada com taxas lentas (`Rate = -3` para Slow e `-1` para Normal), sem prosódia SSML, sem remoção de silêncio inicial/final e sem opção de desligar a narração. O resultado soava "arrastado" e monótono comparado à fala humana natural.

## Decisão
1. **Arquitetura Multi-Backend (`IVoiceSynthesizerBackend`):**
   - **Camada 1 (Padrão Windows 10/11):** `WinRtOneCoreSpeechBackend` via `Windows.Media.SpeechSynthesis` (`net9.0-windows10.0.19041.0` na camada `Infrastructure`), desbloqueando nativamente **todas as vozes OneCore pt-BR** (`Microsoft Maria`, `Microsoft Daniel` e vozes Naturais do Windows 11 como `Francisca`/`Thalita`/`Antonio`), com suporte completo a **SSML 1.1**, `SpeakingRate` contínuo e `AudioPitch`.
   - **Camada 2 (Fallback):** `Sapi5SpeechBackend` com SSML e taxas corrigidas (`0 / +2 / +4`).
   - **Camada 3 (Extensível — Etapa 6):** Slot pronto para `PiperOnnxVoiceBackend` (`sherpa-onnx` com modelos VITS pt-BR locais).
2. **Três Personas Jovens e Fluidas (`VoicePersona`):**
   - `LalaJovem`: Feminina jovem, brilhante e animada ($r_0 = 1.17$, pitch $+13\%$).
   - `LucasJovem`: Masculina jovem, acolhedora e curiosa ($r_0 = 1.15$, pitch $+14\%$, base Daniel).
   - `BiaSuave`: Feminina contadora de histórias, fluida e nítida ($r_0 = 1.10$, pitch $+3\%$).
3. **Escultura Acústica em Tempo Real (`VoiceProsodyDsp`) + Cache LRU:**
   - Remoção de silêncio morto nas pontas (elimina atraso de 250–450 ms do TTS nativo).
   - Cascata de filtros biquad IIR (passa-alta 105 Hz + presença juvenil 2.2–2.9 kHz + de-esser suave) + normalização RMS + limitador `tanh`.
   - Player assíncrono `WinMmWavePlayer` com cancelamento instantâneo e cache LRU de 64 falas.
4. **Opção Explícita de Desligar Narração (`ProfileSettings.NarrationEnabled`):**
   - Persistida por perfil (Schema v2), editável em `SettingsScene` e com botão rápido `Narração: ON/OFF` acessível no Menu, Mapa e Sessões.

## Consequências
- **Positivas:** Fala natural e ágil sem downloads obrigatórios; 100% offline e compatível com LGPD; 3 vozes distintas imediatamente utilizáveis; controle total para silenciar narração mantendo efeitos/música independentes.
- **Trade-offs:** `AlphaKids.Infrastructure` e `AlphaKids.Game` passam a usar TFM `net9.0-windows10.0.19041.0`, mantendo `Domain` e `Application` 100% puros em `net9.0`.
