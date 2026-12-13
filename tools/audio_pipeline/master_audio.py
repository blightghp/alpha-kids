#!/usr/bin/env python3
"""
WBS 0.2.3 — Pipeline Plug-and-Play de Masterização de Áudio e Lip-Sync 60 Hz
Varre /assets/audio/_inbox_raw/, casa arquivos pelo ID (ex.: VOX-UI-001.wav / .mp3 / .ogg)
ou pelo nome final do arquivo, executa:
  1. Corte preciso de silêncio inicial/final + micro-fade anti-clique (5-15 ms);
  2. Normalização de loudness EBU R128 (-16 LUFS Voz / -18 LUFS SFX / -23 LUFS Música / -28 LUFS Ambiência,
     teto <= -1.0 dBTP) via FFmpeg (se instalado) ou DSP WAV PCM puro em Python;
  3. Extração offline do envelope RMS 60 Hz (lipSyncEnvelope60Hz em Base64 uint8) a custo 0% de CPU em runtime;
  4. Cálculo de SHA-256, duração exata em ms e atualização atômica de /assets/audio/audio_manifest.json.
"""
from __future__ import annotations

import base64
import hashlib
import json
import math
import shutil
import struct
import subprocess
import tempfile
import wave
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
AUDIO_ROOT = REPO_ROOT / "assets" / "audio"
INBOX_DIR = AUDIO_ROOT / "_inbox_raw"
MANIFEST_PATH = AUDIO_ROOT / "audio_manifest.json"


def compute_lipsync_envelope_60hz_from_pcm16(samples: list[int], sample_rate: int, channels: int) -> str:
    if not samples or sample_rate <= 0:
        return base64.b64encode(bytes([0])).decode("ascii")

    step_frames = max(1, int(round(sample_rate / 60.0)))
    total_frames = len(samples) // max(1, channels)
    out = bytearray()

    for start in range(0, total_frames, step_frames):
        end = min(total_frames, start + step_frames)
        acc = 0.0
        count = max(1, end - start)
        for f in range(start, end):
            s = samples[f * channels] / 32768.0
            acc += s * s
        rms = math.sqrt(acc / count)
        # Curva perceptual suave para abertura natural de bico/boca (noise gate em -42 dBFS)
        if rms < 0.008:
            norm = 0
        else:
            mapped = min(1.0, (rms / 0.24) ** 0.65)
            norm = int(round(mapped * 255.0))
        out.append(max(0, min(255, norm)))

    return base64.b64encode(bytes(out) or bytes([0])).decode("ascii")


def read_wav_pcm16_samples(wav_path: Path) -> tuple[list[int], int, int]:
    with wave.open(str(wav_path), "rb") as wf:
        channels = wf.getnchannels()
        sr = wf.getframerate()
        sampwidth = wf.getsampwidth()
        nframes = wf.getnframes()
        raw = wf.readframes(nframes)

    samples: list[int] = []
    if sampwidth == 2:
        count = len(raw) // 2
        samples = list(struct.unpack(f"<{count}h", raw[: count * 2]))
    elif sampwidth == 3:
        for i in range(0, len(raw) - 2, 3):
            val = raw[i] | (raw[i + 1] << 8) | (raw[i + 2] << 16)
            if val & 0x800000:
                val -= 0x1000000
            samples.append(val >> 8)
    return samples, sr, channels


def master_pure_python_wav(src_wav: Path, dst_wav: Path, target_lufs: float, trim_silence: bool) -> tuple[int, str]:
    samples, sr, ch = read_wav_pcm16_samples(src_wav)
    if ch > 1:
        mono = [samples[i * ch] for i in range(len(samples) // ch)]
    else:
        mono = samples

    if trim_silence and mono:
        thresh = int(32767 * (10.0 ** (-48.0 / 20.0)))
        lead_pad = int(sr * 0.012)
        tail_pad = int(sr * 0.045)
        first = next((i for i, v in enumerate(mono) if abs(v) > thresh), 0)
        last = next((len(mono) - 1 - i for i, v in enumerate(reversed(mono)) if abs(v) > thresh), len(mono) - 1)
        if first < last:
            mono = mono[max(0, first - lead_pad): min(len(mono), last + tail_pad)]

    # Ganho aproximado RMS -> alvo LUFS com limitador soft-knee em -1.0 dBTP (0.891 FS)
    if mono:
        rms = math.sqrt(sum((s / 32768.0) ** 2 for s in mono) / len(mono))
        cur_db = 20.0 * math.log10(max(rms, 1e-5)) - 0.691
        gain = min(12.0, 10.0 ** ((target_lufs - cur_db) / 20.0))
        ceiling = 0.891
        fade = min(len(mono) // 4, int(sr * 0.006))
        out_pcm: list[int] = []
        for idx, s in enumerate(mono):
            x = (s / 32768.0) * gain
            if abs(x) > 0.75:
                sign = 1.0 if x >= 0 else -1.0
                x = sign * (0.75 + (ceiling - 0.75) * math.tanh((abs(x) - 0.75) / (ceiling - 0.75)))
            if idx < fade and fade > 0:
                x *= idx / fade
            elif idx >= len(mono) - fade and fade > 0:
                x *= (len(mono) - 1 - idx) / fade
            out_pcm.append(max(-32767, min(32767, int(round(x * 32767.0)))))
        mono = out_pcm

    dst_wav.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(dst_wav), "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(sr)
        wf.writeframes(struct.pack(f"<{len(mono)}h", *mono))

    duration_ms = max(15, int(round(len(mono) * 1000.0 / max(1, sr))))
    env = compute_lipsync_envelope_60hz_from_pcm16(mono, sr, 1)
    return duration_ms, env


def master_with_ffmpeg(ffmpeg_bin: str, src: Path, dst: Path, clip: dict) -> tuple[int, str]:
    target_lufs = float(clip.get("integratedLufs", -16.0))
    channels = int(clip.get("channels", 1))
    is_loop = clip.get("subcategory") in ("ambience_loop", "music_stem")
    fmt = clip.get("format", "ogg_vorbis")

    af_chain = ["highpass=f=80"] if clip.get("bus") == "Voice" else []
    if not is_loop:
        af_chain.append("silenceremove=start_periods=1:start_silence=0.015:start_threshold=-48dB")
    af_chain.append(f"loudnorm=I={target_lufs}:TP=-1.2:LRA=7")
    af_filter = ",".join(af_chain)

    dst.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        analysis_wav = Path(tmp) / "norm.wav"
        cmd_wav = [
            ffmpeg_bin, "-y", "-hide_banner", "-loglevel", "error",
            "-i", str(src),
            "-af", af_filter,
            "-ar", "44100", "-ac", str(channels), "-c:a", "pcm_s16le",
            str(analysis_wav),
        ]
        subprocess.run(cmd_wav, check=True)
        samples, sr, ch = read_wav_pcm16_samples(analysis_wav)
        duration_ms = max(15, int(round((len(samples) // max(1, ch)) * 1000.0 / max(1, sr))))
        env = compute_lipsync_envelope_60hz_from_pcm16(samples, sr, ch) if clip.get("bus") == "Voice" else ""

        if fmt == "wav_pcm16":
            shutil.copy2(analysis_wav, dst)
        else:
            q = "6" if is_loop else "5"
            cmd_ogg = [
                ffmpeg_bin, "-y", "-hide_banner", "-loglevel", "error",
                "-i", str(analysis_wav),
                "-c:a", "libvorbis", "-q:a", q,
                str(dst),
            ]
            subprocess.run(cmd_ogg, check=True)

    return duration_ms, env


def resolve_ffmpeg_binary() -> str | None:
    found = shutil.which("ffmpeg")
    if found:
        return found
    import os
    local_app = os.environ.get("LOCALAPPDATA", "")
    if local_app:
        winget_link = Path(local_app) / "Microsoft" / "WinGet" / "Links" / "ffmpeg.exe"
        if winget_link.exists():
            return str(winget_link)
    return None


def main() -> None:
    if not MANIFEST_PATH.exists():
        raise SystemExit(f"Manifesto não encontrado: {MANIFEST_PATH}")

    manifest = json.loads(MANIFEST_PATH.read_text(encoding="utf-8"))
    ffmpeg_bin = resolve_ffmpeg_binary()
    by_id = {c["id"].lower(): c for c in manifest["clips"]}
    by_stem = {Path(c["relativePath"]).stem.lower(): c for c in manifest["clips"]}

    candidates = [p for p in INBOX_DIR.glob("*") if p.is_file() and p.suffix.lower() in (".wav", ".mp3", ".ogg", ".flac")]
    if not candidates:
        print(f"Nenhum arquivo bruto pendente em {INBOX_DIR}. (ffmpeg={'OK' if ffmpeg_bin else 'AUSENTE'})")
        return

    processed = 0
    for src in candidates:
        key = src.stem.lower()
        clip = by_id.get(key) or by_stem.get(key)
        if clip is None:
            print(f"AVISO: Arquivo '{src.name}' não corresponde a nenhum ID ou nome do manifesto — ignorado.")
            continue

        dst = AUDIO_ROOT / clip["relativePath"]
        if ffmpeg_bin:
            dur_ms, env = master_with_ffmpeg(ffmpeg_bin, src, dst, clip)
        elif src.suffix.lower() == ".wav" and clip["format"] == "wav_pcm16":
            dur_ms, env = master_pure_python_wav(
                src, dst, float(clip.get("integratedLufs", -16.0)),
                trim_silence=clip.get("subcategory") not in ("ambience_loop", "music_stem"),
            )
        else:
            print(f"BLOQUEADO ({src.name}): instale FFmpeg ('winget install Gyan.FFmpeg') para converter para OGG Vorbis.")
            continue

        clip["durationMs"] = dur_ms
        clip["sha256"] = hashlib.sha256(dst.read_bytes()).hexdigest()
        clip["productionStatus"] = "mastered"
        if clip.get("bus") == "Voice" and env:
            clip["lipSyncEnvelope60Hz"] = env
        processed += 1
        print(f"MASTERIZADO: [{clip['id']}] -> {clip['relativePath']} ({dur_ms} ms)")

    if processed > 0:
        MANIFEST_PATH.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"Manifesto atualizado com {processed} novos clipes masterizados.")


if __name__ == "__main__":
    main()
