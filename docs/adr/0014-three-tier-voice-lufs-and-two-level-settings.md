# ADR-0014: Configurações em Dois Níveis (Schema v6), Normalização Vocal `-16 LUFS` e Arquitetura Vocal em 3 Camadas

- **Status:** Aceito e Implantado (Etapa P-02 — `v2.2.0`)
- **Data:** 2026-12-06
- **Responsável:** Equipe Sênior de Engenharia de Software — Lexikognos Apoio A Educacao LTDA (`CNPJ 68.352.391/0001-47`)

## Contexto
O teste de uso humano revelou quatro lacunas interligadas na experiência de configurações e voz:
1. A tela de configurações não era acessível pela Tela Principal nem pelo Mapa da Ilha, exigia perfil ativo e não oferecia controle de volume independente da narração.
2. Escolher a 2ª voz na tela inicial era sobrescrito silenciosamente por `SelectProfile()`, e sistemas com apenas 2 vozes Windows (Maria/Daniel) ou 1 voz SAPI5 (Maria) expunham 3 personas clonadas ou mascaravam a voz masculina com voz feminina.
3. Sílabas isoladas (`BA`, `LHA`, `NHA`, `CHA`) eram lidas como siglas pelo TTS do Windows, o ritmo padrão excedia `1,00×`, e o volume variava entre frases.

## Decisão
1. **Configurações em 2 Níveis (`DevicePreferencesStore` + `ProfileSettings` Schema v6):**
   - Preferências de dispositivo não-PII são persistidas atomicamente em `%USERPROFILE%\.alphakids\device_settings.json` (e espelhadas no Registro HKCU), permitindo abrir `SettingsScene` diretamente da Tela Principal (`SplashScene`) e do Mapa da Ilha (`IslandMapScene`) sob `ParentalGateOverlay`.
   - Separação clara: criança controla **Volume Geral (`MasterVolume`)**, **Narração ON/OFF** e **Música ON/OFF**; adulto (via Portão Parental) controla **Vozes, Ritmo, Volume da Narração (`NarrationVolume`, com prévia automática ao ajustar), Gráficos/GPU e Tipo de Letra**.
2. **Normalização Perceptual EBU R128 (`-16,0 LUFS`) + Ritmo `1,00×` + Ducking `-10 dB`:**
   - `VoiceProsodyDsp` aplica ponderação K da norma **ITU-R BS.1770-4** normalizando toda voz para `-16,0 LUFS` com teto true-peak `-1,5 dBTP` (`0,8414`) e `0%` distorção harmônica.
   - `VoicePersonaCatalog` fixa velocidade `1,00×` exato no ritmo Normal (`0,88×` Suave, `1,12×` Rápida) e pitch `0%`.
   - `ProceduralAudio` atenua música para `-10 dB` (`0,316×`) com `80 ms` attack, `180 ms` hold e `450 ms` release, dando prioridade absoluta à fala.
   - `SsmlProsodyBuilder` converte sílabas isoladas canônicas (`BA`, `LHA`, `NHA`, `CHA`, `QUE`, `RRA`, `SSA`...) para pronúncia fônica aberta natural.
3. **Arquitetura Vocal Híbrida em 3 Camadas (`LayeredVoiceBackend`):**
   - **Camada 1 (`ClosedAudioBankStore` / `.akvox`):** lookup O(1) para banco fechado de letras, sílabas, palavras e frases + manifesto canônico + script `scripts/build-voice-bank.ps1`.
   - **Camada 2 (`PiperOnnxVoiceBackend`):** síntese neural pt-BR 100% offline em `%USERPROFILE%\.alphakids\models\voices\` com verificação SHA-256 e anti-symlink (`CWE-59`/`CWE-494`).
   - **Camada 3 (Windows OneCore / SAPI5 blindado):** expõe exclusivamente vozes genuinamente distintas (`HasDistinctVoiceFor`), nunca clonando Maria nem mascarando gênero em silêncio.

## Consequências
- **Positivas:** Configurações acessíveis em 1 clique protegido já na abertura, volume da narração calibrável ao vivo, fim definitivo da perda da 2ª voz, sílabas fônicas claras e infraestrutura completa pronta para receber gravações humanas ou modelos neurais Piper ONNX sem alterar o binário principal.
