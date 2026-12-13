# Inbox de Áudio Bruto (_inbox_raw)

Solte aqui os arquivos brutos gravados/gerados (WAV, MP3 ou OGG) nomeados pelo **ID Único** (ex.: `VOX-UI-001.mp3`, `VOX-FON-010.wav`, `SFX-UI-001.wav`) ou pelo nome final do arquivo.

Em seguida execute:
```powershell
python tools/audio_pipeline/master_audio.py
```
O script aplica corte de silêncio, normalização EBU R128 (-16/-18/-23/-28 LUFS), calcula o envelope `lipSyncEnvelope60Hz` e atualiza `/assets/audio/audio_manifest.json` automaticamente.
