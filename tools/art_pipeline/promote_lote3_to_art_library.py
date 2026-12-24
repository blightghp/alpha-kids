#!/usr/bin/env python3
"""
WBS 0.5.2 — Lote 3: preserva os originais das poses do Lucas fora do Git e promove os masters normalizados.

  1. Move cada original (1728x2304 ou 2304x1728) de assets/art/characters/lucas/ para
     assets/art/_inbox_raw/lote3_krita_review/00_lucas_poses_originais/ (cópia conferida por SHA-256);
  2. Grava em assets/art/characters/lucas/ a pose recortada e reduzida por UM fator comum às 12 poses (o
     personagem mantém o tamanho ao trocar de pose), lado maior <= 1024 px, com bleed Voronoi de 16 px;
  3. Grava art/manifest/lote3_provenance.json (SHA-256, origem declarada no C2PA e o master produzido).

Idempotente: rodar de novo relê os originais do inbox. Antes de mover ou gravar, confere as 12 poses e para sem
alterar nada se faltar um original, houver dois diferentes ou a biblioteca tiver um arquivo que não é o master do
manifesto anterior. Requer numpy, scipy, opencv-python e Pillow.
"""
from __future__ import annotations

import hashlib
import io
import json
import re
import shutil
import sys
from pathlib import Path

import cv2
import numpy as np
from PIL import Image
from scipy import ndimage

REPO_ROOT = Path(__file__).resolve().parents[2]
MASTER_DIR = REPO_ROOT / "assets" / "art" / "characters" / "lucas"
ORIGINALS_DIR = REPO_ROOT / "assets" / "art" / "_inbox_raw" / "lote3_krita_review" / "00_lucas_poses_originais"
MANIFEST = REPO_ROOT / "art" / "manifest" / "lote3_provenance.json"

POSES = (
    "compass", "damage", "falling", "gentle_doubt", "incentive", "jumping",
    "learn_explain", "map", "moving", "pose_idle", "pose_victory", "speaking",
)
ORIGINAL_SIZES = {(1728, 2304), (2304, 1728)}
MAX_SIDE = 1024
PAD = 4             # margem transparente em volta do recorte, em px do master
BLEED = 16          # alcance do bleed de cor para dentro do transparente, em px do master
NOISE_ALPHA = 8     # alfa abaixo disto é ruído do recorte, não antialias
SPECK_AREA = 64     # ilhas soltas menores que isto (px do original) são descartadas
SOURCE_TYPES = (b"compositeWithTrainedAlgorithmicMedia", b"trainedAlgorithmicMedia")
GENERATOR = re.compile(rb"Google Generative AI")
NAMES = tuple(f"chr_lucas_{pose}.png" for pose in POSES)


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def relative(path: Path) -> str:
    return path.relative_to(REPO_ROOT).as_posix()


def image_size(path: Path) -> tuple[int, int] | None:
    """Tamanho da imagem, lida por inteiro; None se não abre (gravação pela metade, arquivo que não é imagem)."""
    try:
        with Image.open(path) as im:
            im.load()
            return im.size
    except OSError:
        return None


def previous_masters() -> dict[str, str]:
    """SHA-256 de cada master gravado na promoção anterior, pelo caminho no repositório."""
    if not MANIFEST.exists():
        return {}
    sources = json.loads(MANIFEST.read_text(encoding="utf-8"))["sources"]
    return {source["produced_by"]: source["output_sha256"] for source in sources}


def find_problems(previous: dict[str, str], names: tuple[str, ...] = NAMES, originals_dir: Path = ORIGINALS_DIR,
                  master_dir: Path = MASTER_DIR) -> list[str]:
    """Confere todas as poses antes de mover ou gravar qualquer coisa."""
    problems = []
    for name in names:
        kept, loose = originals_dir / name, master_dir / name
        source = kept
        if loose.exists():
            if image_size(loose) in ORIGINAL_SIZES:
                source = loose
                if kept.exists() and sha256(kept) != sha256(loose):
                    problems.append(f"{name}: há um original diferente no inbox.")
            elif sha256(loose) != previous.get(relative(loose)):
                problems.append(f"{name}: o arquivo na biblioteca não é um original nem o master do manifesto anterior "
                                "(retocado ou regerado em outra resolução?); guarde-o em outro lugar.")
        if not source.exists():
            problems.append(f"{name}: original não encontrado em {relative(originals_dir)}.")
        elif image_size(source) not in ORIGINAL_SIZES:
            problems.append(f"{name}: {relative(source)} não é um original legível de 1728x2304 ou 2304x1728.")
    return problems


def preserve_original(name: str, originals_dir: Path = ORIGINALS_DIR, master_dir: Path = MASTER_DIR) -> Path:
    """Garante o original no inbox; só apaga a cópia da biblioteca depois de conferir o hash."""
    kept = originals_dir / name
    loose = master_dir / name
    if loose.exists():
        if image_size(loose) in ORIGINAL_SIZES:    # um master cortado pela metade não abre: não é original
            if kept.exists() and sha256(kept) != sha256(loose):
                raise SystemExit(f"{name}: há um original diferente no inbox; parei, resolva à mão.")
            if not kept.exists():   # copia à parte e só então renomeia: interrompida, não sobra original pela metade
                partial = kept.with_name(name + ".parcial")
                try:
                    shutil.copy2(loose, partial)
                    if sha256(partial) == sha256(loose):
                        partial.rename(kept)    # no Windows, falha em vez de passar por cima de um que tenha surgido
                finally:
                    partial.unlink(missing_ok=True)
            if not kept.exists() or sha256(kept) != sha256(loose):
                raise SystemExit(f"{name}: a cópia no inbox não confere com o original.")
            loose.unlink()
    if not kept.exists():
        raise SystemExit(f"{name}: original não encontrado em {relative(originals_dir)}.")
    return kept


def clean_alpha(rgba: np.ndarray) -> np.ndarray:
    out = rgba.copy()
    alpha = out[:, :, 3]
    alpha[alpha < NOISE_ALPHA] = 0
    labels, count = ndimage.label(alpha > 0)
    if count > 1:
        areas = np.bincount(labels.ravel())
        specks = np.flatnonzero(areas < SPECK_AREA)
        alpha[np.isin(labels, specks[specks > 0])] = 0
    out[alpha == 0, :3] = 0
    return out


def bbox_of(alpha: np.ndarray) -> tuple[int, int, int, int]:
    ys, xs = np.nonzero(alpha)
    return int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1


def scale_premultiplied(rgba: np.ndarray, factor: float) -> np.ndarray:
    height, width = rgba.shape[:2]
    size = (max(1, round(width * factor)), max(1, round(height * factor)))
    data = rgba.astype(np.float32)
    data[:, :, :3] *= data[:, :, 3:4] / 255.0
    data = cv2.resize(data, size, interpolation=cv2.INTER_AREA)
    alpha = np.clip(data[:, :, 3], 0, 255)
    safe = np.maximum(alpha, 1e-3)[:, :, None]
    rgb = np.where(alpha[:, :, None] > 0, data[:, :, :3] * 255.0 / safe, 0)
    return np.dstack([np.clip(rgb, 0, 255), alpha]).round().astype(np.uint8)


def bleed(rgba: np.ndarray) -> np.ndarray:
    out = rgba.copy()
    opaque = out[:, :, 3] > 0
    distance, (iy, ix) = ndimage.distance_transform_edt(~opaque, return_indices=True)
    near = (~opaque) & (distance <= BLEED)
    out[near, :3] = out[iy[near], ix[near], :3]
    out[(~opaque) & ~near, :3] = 0
    return out


def main() -> int:
    previous = previous_masters()
    problems = find_problems(previous)
    if problems:
        raise SystemExit("Nada foi alterado. Resolva e rode de novo:\n  " + "\n  ".join(problems))
    ORIGINALS_DIR.mkdir(parents=True, exist_ok=True)
    MASTER_DIR.mkdir(parents=True, exist_ok=True)

    loaded = {}
    for pose in POSES:
        name = f"chr_lucas_{pose}.png"
        original = preserve_original(name)
        with Image.open(original) as im:
            size = im.size
            rgba = clean_alpha(np.array(im.convert("RGBA")))
        loaded[pose] = (original, size, rgba, bbox_of(rgba[:, :, 3]))

    longest = max(max(b[2] - b[0], b[3] - b[1]) for *_, b in loaded.values())
    factor = (MAX_SIDE - 2 * PAD) / longest

    sources = []
    masters: dict[Path, bytes] = {}
    for pose, (original, size, rgba, (x0, y0, x1, y1)) in loaded.items():
        name = f"chr_lucas_{pose}.png"
        small = scale_premultiplied(rgba[y0:y1, x0:x1], factor)
        small = np.pad(small, ((PAD, PAD), (PAD, PAD), (0, 0)))
        master = MASTER_DIR / name
        buffer = io.BytesIO()
        Image.fromarray(bleed(small), "RGBA").save(buffer, format="PNG", optimize=True)
        masters[master] = buffer.getvalue()
        raw = original.read_bytes()
        kinds = [k.decode() for k in SOURCE_TYPES if re.search(rb"(?<![A-Za-z])" + k, raw)]
        generator = GENERATOR.search(raw)
        sources.append({
            "path": relative(original),
            "sha256": hashlib.sha256(raw).hexdigest(),
            "width": size[0],
            "height": size[1],
            "c2pa": b"caBX" in raw,
            "c2pa_generator": generator.group(0).decode() if generator else None,
            "c2pa_digital_source_types": kinds,
            "produced_by": relative(master),
            "crop_on_source": [x0, y0, x1, y1],
            "output_sha256": hashlib.sha256(masters[master]).hexdigest(),
            "output_size": [small.shape[1], small.shape[0]],
        })
        kilobytes = len(masters[master]) / 1e3
        print(f"{name}: {size[0]}x{size[1]} -> {small.shape[1]}x{small.shape[0]}  {kilobytes:,.0f} kB")

    # conferido de novo, com tudo pronto: a biblioteca pode ter recebido um arquivo enquanto as poses eram lidas
    changed = [master.name for master in masters
               if master.exists() and sha256(master) != previous.get(relative(master))]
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
        write_manifest(factor, sources)
    total = sum(map(len, masters.values()))
    print(f"12 masters, {total / 1e6:.2f} MB, fator {factor:.4f} -> {relative(MANIFEST)}")
    return 0


def write_manifest(factor: float, sources: list[dict]) -> None:
    manifest = {
        "schema_version": 1,
        "lote": 3,
        "notes": (
            "Arte própria do projeto produzida com IA generativa (ver c2pa_digital_source_types). Os originais, que "
            "carregam o manifesto C2PA, ficam fora do git e não são alterados; o master reexportado não leva o "
            "manifesto, por isso a origem fica registrada aqui. Pixel do master = (pixel do original - crop) x "
            "scale_from_source + 4."
        ),
        "scale_from_source": round(factor, 8),
        "sources": sources,
    }
    MANIFEST.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    sys.exit(main())
