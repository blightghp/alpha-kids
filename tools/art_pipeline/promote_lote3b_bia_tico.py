#!/usr/bin/env python3
"""
Lote 3B — Bia e Tico: preserva os originais das poses fora do Git e promove os masters normalizados.

Mesma regra do Lote 3 (promote_lote3_to_art_library.py, de onde vêm o recorte, o bleed e a proteção dos originais),
aplicada a cada personagem:

  1. Move cada original (1728x2304 ou 2304x1728) de assets/art/characters/<nome>/ para
     assets/art/_inbox_raw/lote3b_bia_tico_krita_review/00_<nome>_poses_originais/ (cópia conferida por SHA-256);
  2. Grava em assets/art/characters/<nome>/ a pose recortada e reduzida por UM fator comum às poses do personagem,
     lado maior <= 1024 px, com bleed Voronoi de 16 px;
  3. Grava art/manifest/lote3b_provenance.json (SHA-256, origem declarada no C2PA, master produzido e a escala
     sugerida para o personagem manter o tamanho nas poses que a arte desenhou maiores ou menores).

Os masters preservam a proporção original entre as poses (nada é ampliado por estimativa): a correção de tamanho fica
registrada em "suggested_scale" para quem montar o atlas. Idempotente. Antes de mover ou gravar qualquer coisa,
confere as 22 poses dos dois personagens. Requer numpy, scipy, opencv-python e Pillow.
"""
from __future__ import annotations

import hashlib
import io
import json
import re
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage

import promote_lote3_to_art_library as lote3

REPO_ROOT = lote3.REPO_ROOT
CHARACTERS_DIR = REPO_ROOT / "assets" / "art" / "characters"
INBOX_DIR = REPO_ROOT / "assets" / "art" / "_inbox_raw" / "lote3b_bia_tico_krita_review"
MANIFEST = REPO_ROOT / "art" / "manifest" / "lote3b_provenance.json"

POSES = {
    "bia": ("falling", "gentle_doubt", "incentive", "jumping", "learn_explain", "map", "moving", "pose_idle",
            "pose_idle_alt", "pose_victory"),
    "tico": ("attack_move", "damage", "diving", "flying_idle", "gentle_doubt", "impulse", "incentive",
             "learn_explain", "map", "moving", "pose_idle", "pose_victory"),
}

# A arte desenhou algumas poses menores: fator para igualar à pose idle (medido no olho, no bico e na cabeça, ±10%).
SUGGESTED_SCALE = {
    "bia": {"moving": 1.15},
    "tico": {"attack_move": 1.4, "damage": 1.35, "diving": 1.45, "flying_idle": 1.3, "impulse": 1.75, "map": 1.65,
             "moving": 1.5},
}

# Partes que não são do personagem: componentes inteiramente dentro do retângulo (px do original) saem do master.
SCENERY = {
    ("tico", "impulse"): ((760, 1040, 1620, 1680), "caixote, barril e lampião desenhados sob o Tico"),
}


def originals_dir(character: str) -> Path:
    return INBOX_DIR / f"00_{character}_poses_originais"


def names(character: str) -> tuple[str, ...]:
    return tuple(f"chr_{character}_{pose}.png" for pose in POSES[character])


def previous_masters() -> dict[str, str]:
    """SHA-256 de cada master gravado na promoção anterior, pelo caminho no repositório."""
    if not MANIFEST.exists():
        return {}
    sources = json.loads(MANIFEST.read_text(encoding="utf-8"))["sources"]
    return {source["produced_by"]: source["output_sha256"] for source in sources}


def remove_scenery(rgba: np.ndarray, rect: tuple[int, int, int, int], label: str) -> np.ndarray:
    x0, y0, x1, y1 = rect
    labels, _ = ndimage.label(rgba[:, :, 3] > 0)
    inside = [index for index, (rows, cols) in enumerate(ndimage.find_objects(labels), start=1)
              if cols.start >= x0 and cols.stop <= x1 and rows.start >= y0 and rows.stop <= y1]
    if not inside:
        raise SystemExit(f"{label}: o cenário previsto para remover não está mais onde estava; confira o original.")
    out = rgba.copy()
    out[np.isin(labels, inside)] = 0
    return out


def load(character: str, pose: str, original: Path) -> tuple[np.ndarray, tuple[int, int], tuple[int, int, int, int]]:
    with Image.open(original) as im:
        size = im.size
        rgba = lote3.clean_alpha(np.array(im.convert("RGBA")))
    if (character, pose) in SCENERY:
        rgba = remove_scenery(rgba, SCENERY[(character, pose)][0], original.name)
    return rgba, size, lote3.bbox_of(rgba[:, :, 3])


def current_original(character: str, pose: str) -> Path:
    """Onde o original está agora: ainda solto na biblioteca ou já preservado no inbox."""
    name = f"chr_{character}_{pose}.png"
    loose = CHARACTERS_DIR / character / name
    if loose.exists() and lote3.image_size(loose) in lote3.ORIGINAL_SIZES:
        return loose
    return originals_dir(character) / name


def provenance(original: Path, master: Path, data: bytes, size: tuple[int, int]) -> dict:
    raw = original.read_bytes()
    generator = lote3.GENERATOR.search(raw)
    return {
        "path": lote3.relative(original),
        "sha256": hashlib.sha256(raw).hexdigest(),
        "width": size[0],
        "height": size[1],
        "c2pa": b"caBX" in raw,
        "c2pa_generator": generator.group(0).decode() if generator else None,
        "c2pa_digital_source_types": [k.decode() for k in lote3.SOURCE_TYPES
                                      if re.search(rb"(?<![A-Za-z])" + k, raw)],
        "produced_by": lote3.relative(master),
        "output_sha256": hashlib.sha256(data).hexdigest(),
    }


def write_manifest(characters: dict, sources: list[dict]) -> None:
    manifest = {
        "schema_version": 1,
        "lote": "3b",
        "notes": (
            "Arte própria do projeto produzida com IA generativa (ver c2pa_digital_source_types). Os originais, que "
            "carregam o manifesto C2PA, ficam fora do git e não são alterados; o master reexportado não leva o "
            "manifesto, por isso a origem fica registrada aqui. Pixel do master = (pixel do original - crop) x "
            "scale_from_source + 4. suggested_scale iguala o tamanho do personagem à pose idle (não é aplicado)."
        ),
        "characters": characters,
        "sources": sources,
    }
    MANIFEST.parent.mkdir(parents=True, exist_ok=True)
    MANIFEST.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")


def main() -> int:
    previous = previous_masters()
    problems = [problem for character in POSES
                for problem in lote3.find_problems(previous, names(character), originals_dir(character),
                                                   CHARACTERS_DIR / character)]
    if problems:
        raise SystemExit("Nada foi alterado. Resolva e rode de novo:\n  " + "\n  ".join(problems))
    for character, pose in SCENERY:    # o cenário também é conferido antes de mover: sem ele a promoção pararia no meio
        load(character, pose, current_original(character, pose))

    characters: dict[str, dict] = {}
    sources: list[dict] = []
    masters: dict[Path, bytes] = {}
    for character, poses in POSES.items():
        master_dir = CHARACTERS_DIR / character
        originals_dir(character).mkdir(parents=True, exist_ok=True)
        loaded = {}
        for pose in poses:
            original = lote3.preserve_original(f"chr_{character}_{pose}.png", originals_dir(character), master_dir)
            loaded[pose] = (original, *load(character, pose, original))

        longest = max(max(b[2] - b[0], b[3] - b[1]) for *_, b in loaded.values())
        factor = (lote3.MAX_SIDE - 2 * lote3.PAD) / longest
        characters[character] = {"poses": len(poses), "scale_from_source": round(factor, 8)}

        for pose, (original, rgba, size, (x0, y0, x1, y1)) in loaded.items():
            small = lote3.scale_premultiplied(rgba[y0:y1, x0:x1], factor)
            small = np.pad(small, ((lote3.PAD, lote3.PAD), (lote3.PAD, lote3.PAD), (0, 0)))
            buffer = io.BytesIO()
            Image.fromarray(lote3.bleed(small), "RGBA").save(buffer, format="PNG", optimize=True)
            master = master_dir / f"chr_{character}_{pose}.png"
            masters[master] = buffer.getvalue()

            source = {"character": character, "pose": pose, **provenance(original, master, masters[master], size)}
            source["crop_on_source"] = [x0, y0, x1, y1]
            source["output_size"] = [small.shape[1], small.shape[0]]
            source["suggested_scale"] = SUGGESTED_SCALE.get(character, {}).get(pose, 1.0)
            if (character, pose) in SCENERY:
                source["removed"] = SCENERY[(character, pose)][1]
            sources.append(source)
            print(f"{master.name}: {size[0]}x{size[1]} -> {small.shape[1]}x{small.shape[0]}  "
                  f"{len(masters[master]) / 1e3:,.0f} kB")

    # conferido de novo, com tudo pronto: a biblioteca pode ter recebido um arquivo enquanto as poses eram lidas
    changed = [master.name for master in masters
               if master.exists() and lote3.sha256(master) != previous.get(lote3.relative(master))]
    if changed:
        raise SystemExit("Nenhum master foi gravado; mudou na biblioteca durante a execução:\n  "
                         + "\n  ".join(changed))
    try:
        for master, data in masters.items():
            master.write_bytes(data)
    finally:    # interrompida no meio, o manifesto ainda tem de reconhecer cada master que ficou na biblioteca
        for source, (master, data) in zip(sources, masters.items()):
            found = master.read_bytes() if master.exists() else None
            if found is not None and data.startswith(found):    # o novo, inteiro ou pela metade
                source["output_sha256"] = hashlib.sha256(found).hexdigest()
            else:
                source["output_sha256"] = previous.get(source["produced_by"], source["output_sha256"])
        write_manifest(characters, sources)

    total = sum(map(len, masters.values()))
    print(f"{len(masters)} masters, {total / 1e6:.2f} MB -> {lote3.relative(MANIFEST)}")
    for character, info in characters.items():
        print(f"  {character}: fator {info['scale_from_source']:.4f}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
