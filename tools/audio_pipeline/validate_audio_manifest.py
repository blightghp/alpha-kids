#!/usr/bin/env python3
"""
WBS 0.2.3 — Validador Normativo do Manifesto de Áudio (ISO/IEC/IEEE 29148 & ISO/IEC 25010)
Verifica 100% das restrições de /docs/00_projeto_ativos_iso/audio_manifest.schema.json,
segurança de caminhos (CWE-22), separação Letra vs. Fonema Isolado (REQ-AUD-001),
grupos anti-repetição >= 3-5 variações (REQ-AUD-002), integridade SHA-256 dos arquivos masterizados
e prontidão do Lote 1 (Tela de Mapa das Ilhas).
"""
from __future__ import annotations

import argparse
import base64
import hashlib
import json
import re
import sys
from collections import Counter, defaultdict
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_MANIFEST = REPO_ROOT / "assets" / "audio" / "audio_manifest.json"
AUDIO_ROOT = REPO_ROOT / "assets" / "audio"

ID_RE = re.compile(r"^(VOX|SFX|AMB|MUS)-[A-Z0-9]+-[A-Z0-9_-]+$")
REL_PATH_RE = re.compile(r"^[a-z0-9_]+(/[a-z0-9_.-]+)+\.(ogg|wav)$")
SHA256_RE = re.compile(r"^[a-f0-9]{64}$")

VALID_CATEGORIES = {
    "A_CharacterVoice",
    "B_PhoneticsAndLexicon",
    "C_FeedbackVariation",
    "D_SfxAmbienceMusic",
}
VALID_SUBCATEGORIES = {
    "ui_onboarding", "maps_story", "minigame_instruction", "sticker_album",
    "letter_name", "isolated_phoneme", "phonics_cue", "simple_syllable",
    "complex_syllable", "lexicon_word", "sentence", "comprehension_question",
    "riddle", "feedback_variation", "sfx_ui", "sfx_pedagogical",
    "sfx_minigame", "sfx_platformer", "ambience_loop", "music_stem",
}
VALID_BUSES = {"Voice", "Sfx", "Music", "Ambience"}
VALID_CHARS = {"LALA", "LUCAS", "BIA", "TICO", "CAJU", "CAPI", "PIPO", "SACI", "BOI", "CHEF", "NARR", "NONE"}

LOTE1_REQUIRED_AUDIO_IDS = [
    "VOX-MAP-001", "VOX-MAP-002", "VOX-MAP-003",
    "VOX-MAP-004", "VOX-MAP-006", "VOX-MAP-008", "VOX-MAP-010", "VOX-MAP-012",
    "SFX-UI-001", "SFX-UI-002", "SFX-UI-003", "SFX-UI-004", "SFX-UI-005",
    "SFX-PED-012", "AMB-ISL-01", "MUS-MAP-00",
]


def validate_manifest(manifest_path: Path, require_mastered: bool = False) -> int:
    errors: list[str] = []
    if not manifest_path.exists():
        print(f"ERROR: Manifesto ausente: {manifest_path}", file=sys.stderr)
        return 1

    data = json.loads(manifest_path.read_text(encoding="utf-8"))
    for req_key in ("schemaVersion", "baselineTag", "generatedAtUtc", "loudnessStandards", "buses", "characters", "clips"):
        if req_key not in data:
            errors.append(f"Campo raiz obrigatório ausente: '{req_key}'")

    ls = data.get("loudnessStandards", {})
    if ls.get("voiceTargetLufs") != -16.0:
        errors.append("loudnessStandards.voiceTargetLufs DEVE ser -16.0")
    if ls.get("sfxTargetLufs") != -18.0:
        errors.append("loudnessStandards.sfxTargetLufs DEVE ser -18.0")
    if ls.get("musicTargetLufs") != -23.0:
        errors.append("loudnessStandards.musicTargetLufs DEVE ser -23.0")
    if ls.get("maxTruePeakDbtp", 0.0) > -1.0:
        errors.append("loudnessStandards.maxTruePeakDbtp DEVE ser <= -1.0 dBTP")

    seen_ids: set[str] = set()
    seen_paths: set[str] = set()
    variation_groups: dict[str, int] = defaultdict(int)
    status_counts: Counter[str] = Counter()
    cat_counts: Counter[str] = Counter()
    letter_transcripts: dict[str, str] = {}
    phoneme_ipas: list[str] = []

    clips = data.get("clips", [])
    for idx, clip in enumerate(clips):
        cid = clip.get("id", f"<index_{idx}>")
        if not ID_RE.match(cid):
            errors.append(f"[{cid}] ID fora do padrão normativo")
        if cid in seen_ids:
            errors.append(f"[{cid}] ID duplicado no manifesto")
        seen_ids.add(cid)

        cat = clip.get("category")
        sub = clip.get("subcategory")
        bus = clip.get("bus")
        char = clip.get("character")
        rel = clip.get("relativePath", "")

        if cat not in VALID_CATEGORIES:
            errors.append(f"[{cid}] Categoria inválida: {cat}")
        if sub not in VALID_SUBCATEGORIES:
            errors.append(f"[{cid}] Subcategoria inválida: {sub}")
        if bus not in VALID_BUSES:
            errors.append(f"[{cid}] Bus inválido: {bus}")
        if char not in VALID_CHARS:
            errors.append(f"[{cid}] Personagem inválido: {char}")
        if not REL_PATH_RE.match(rel) or ".." in rel or "\\" in rel:
            errors.append(f"[{cid}] Caminho relativo inseguro ou inválido (CWE-22): '{rel}'")
        if rel in seen_paths:
            errors.append(f"[{cid}] Caminho relativo duplicado: '{rel}'")
        seen_paths.add(rel)

        if bus == "Voice" and not clip.get("transcriptPtBr"):
            errors.append(f"[{cid}] Clipe de voz sem transcriptPtBr (REQ-ACC-003)")

        if sub == "letter_name":
            letter_transcripts[cid] = clip.get("transcriptPtBr", "")

        if sub == "isolated_phoneme":
            if clip.get("isIsolatedPhoneme") is not True or not clip.get("phoneticIpa"):
                errors.append(f"[{cid}] Fonema isolado DEVE definir isIsolatedPhoneme=true e phoneticIpa (REQ-AUD-001)")
            else:
                phoneme_ipas.append(clip["phoneticIpa"])

        if "truePeakDbtp" in clip and clip["truePeakDbtp"] > -1.0:
            errors.append(f"[{cid}] truePeakDbtp ({clip['truePeakDbtp']}) viola teto -1.0 dBTP")

        if "variationGroup" in clip:
            variation_groups[clip["variationGroup"]] += 1

        if "lipSyncEnvelope60Hz" in clip:
            try:
                raw_env = base64.b64decode(clip["lipSyncEnvelope60Hz"], validate=True)
                if len(raw_env) == 0:
                    errors.append(f"[{cid}] lipSyncEnvelope60Hz vazio")
            except Exception as exc:
                errors.append(f"[{cid}] lipSyncEnvelope60Hz Base64 inválido: {exc}")

        pstatus = clip.get("productionStatus", "mastered")
        status_counts[pstatus] += 1
        cat_counts[cat] += 1

        full_file = AUDIO_ROOT / rel
        if pstatus == "mastered":
            if not full_file.exists():
                errors.append(f"[{cid}] Status 'mastered', porém arquivo não existe: {rel}")
            elif "sha256" in clip:
                if not SHA256_RE.match(clip["sha256"]):
                    errors.append(f"[{cid}] Hash sha256 malformado")
                else:
                    actual_sha = hashlib.sha256(full_file.read_bytes()).hexdigest()
                    if actual_sha != clip["sha256"]:
                        errors.append(f"[{cid}] Divergência SHA-256 em {rel}")
        elif require_mastered:
            errors.append(f"[{cid}] Clipe pendente de masterização: status={pstatus}")

    # REQ-AUD-001: 26 letras + >= 31 fonemas puros
    if len(letter_transcripts) != 26:
        errors.append(f"Esperados 26 nomes de letras (B.1), encontrados {len(letter_transcripts)}")
    if len(phoneme_ipas) < 31:
        errors.append(f"Esperados >= 31 fonemas isolados puros (B.2), encontrados {len(phoneme_ipas)}")

    # REQ-AUD-002: Grupos de variação com mínimo de 3 itens
    for vgrp, count in variation_groups.items():
        if count < 3:
            errors.append(f"Grupo de variação '{vgrp}' possui apenas {count} itens (mínimo exigido: 3)")

    # Prontidão Lote 1
    lote1_present = sum(1 for lid in LOTE1_REQUIRED_AUDIO_IDS if lid in seen_ids)
    lote1_mastered = sum(
        1 for c in clips if c.get("id") in LOTE1_REQUIRED_AUDIO_IDS and c.get("productionStatus") == "mastered"
    )

    print("=== AUDITORIA ISO DO MANIFESTO DE ÁUDIO ===")
    print(f"Total de clipes catalogados : {len(clips)}")
    for k, v in sorted(cat_counts.items()):
        print(f"  - {k:26s}: {v:4d}")
    print(f"Nomes de letras (B.1)       : {len(letter_transcripts)} | Fonemas isolados puros (B.2): {len(phoneme_ipas)}")
    print(f"Grupos anti-repetição (C/D) : {len(variation_groups)} grupos (>=3 variações cada)")
    print(f"Status de produção          : mastered={status_counts['mastered']}, pending={status_counts['pending_recording']}")
    print(f"Lote 1 (Mapa das Ilhas)     : {lote1_present}/{len(LOTE1_REQUIRED_AUDIO_IDS)} catalogados | {lote1_mastered}/{len(LOTE1_REQUIRED_AUDIO_IDS)} gravados")

    if errors:
        print(f"\nFALHA NA VALIDAÇÃO ({len(errors)} erros):", file=sys.stderr)
        for err in errors[:30]:
            print(f"  * {err}", file=sys.stderr)
        return 1

    print("RESULTADO: SCHEMA E REGRAS ISO 100% APROVADOS.")
    return 0


def main() -> None:
    parser = argparse.ArgumentParser(description="Valida audio_manifest.json contra regras ISO.")
    parser.add_argument("--manifest", type=Path, default=DEFAULT_MANIFEST)
    parser.add_argument("--require-mastered", action="store_true")
    args = parser.parse_args()
    sys.exit(validate_manifest(args.manifest, args.require_mastered))


if __name__ == "__main__":
    main()
