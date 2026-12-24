#!/usr/bin/env python3
"""
Lote 5 (preparação) — recorte bruto das pranchas de paisagem das Ilhas 2 a 6 e dos mapas internos das Ilhas 1 a 6.

Gera um kit de trabalho local em assets/art/_inbox_raw/lote5_krita_review/:
  00_GUIAS_E_PROJETOS_KRITA/  guia, folhas de contato e registro dos recortes (JSON)
  01_wallpapers_compostos/    a pintura composta de cada ilha, sem a moldura e o texto da prancha
  02_guias_de_camadas/        as quatro miniaturas "Camada 1..4" de cada prancha (só referência de separação)
  03_mapas_internos/          cabeçalho, área do mapa e painel inferior de cada tela de mapa interno

Limite conhecido: as pranchas trazem só a pintura composta em alta resolução. Separar as camadas de parallax (e pintar o
que fica escondido atrás de cada uma) é trabalho de retoque; este script não inventa essas partes.

Uso (na raiz do repositório):
  python tools/art_pipeline/extract_lote5_wallpapers_and_island_maps.py
  python tools/art_pipeline/extract_lote5_wallpapers_and_island_maps.py --forcar   (regrava peças retocadas)

Nada aqui vai para o Git: docs/toons/ e assets/ são locais.
"""
from __future__ import annotations

import argparse
import hashlib
import io
import json
import shutil
import sys
from pathlib import Path

import cv2
import numpy as np
from PIL import Image

REPO_ROOT = Path(__file__).resolve().parents[2]
TOONS_DIR = REPO_ROOT / "docs" / "toons"
KIT_DIR = REPO_ROOT / "assets" / "art" / "_inbox_raw" / "lote5_krita_review"
GUIDE_DIR = KIT_DIR / "00_GUIAS_E_PROJETOS_KRITA"
HASHES_PATH = GUIDE_DIR / "lote5_hashes_gerados.json"

BOARD_SIZE = (2720, 1530)
MAX_BYTES = 40 * 1024 * 1024
MAX_JSON_BYTES = 1024 * 1024
WALLPAPER_ISLANDS = (2, 3, 4, 5, 6)
MAP_ISLANDS = (1, 2, 3, 4, 5, 6)
# Molduras das miniaturas "Camada 1..4", medidas em cada prancha: ilha -> (x esquerdo de cada uma, largura, y0, y1).
# São fixas porque as camadas claras se confundem com o papel e a detecção automática as corta.
LAYER_THUMBS = {
    2: ((303, 842, 1380, 1919), 499, 1156, 1441),
    3: ((102, 743, 1382, 2022), 595, 1119, 1440),
    4: ((330, 855, 1379, 1904), 487, 1164, 1441),
    5: ((102, 742, 1381, 2020), 598, 1160, 1441),
    6: ((339, 860, 1381, 1901), 479, 1179, 1446),
}
# Faixas do modelo de tela "mapa interno" (iguais nas seis pranchas): nome -> (x0, y0, x1, y1)
MAP_BANDS = {
    "cabecalho": (0, 0, 2720, 180),
    "area_do_mapa": (70, 180, 2650, 1190),
    "painel_inferior": (130, 1200, 2590, 1505),
}


class ExtractError(RuntimeError):
    pass


def find_board(prefix: str) -> Path:
    found = sorted(p for p in TOONS_DIR.glob("*.jpeg") if p.name.startswith(prefix))
    if len(found) != 1:
        raise ExtractError(f"esperava exatamente uma prancha começando com '{prefix}' em {TOONS_DIR}, achei {len(found)}")
    path = found[0].resolve()
    if TOONS_DIR.resolve() not in path.parents:
        raise ExtractError(f"prancha fora de docs/toons: {path}")
    return path


def load_board(path: Path) -> tuple[np.ndarray, str]:
    size = path.stat().st_size
    if size > MAX_BYTES:
        raise ExtractError(f"{path.name}: {size} bytes passa do limite de {MAX_BYTES}")
    raw = path.read_bytes()
    with Image.open(io.BytesIO(raw)) as image:
        if image.size != BOARD_SIZE:
            raise ExtractError(f"{path.name}: {image.size}, esperado {BOARD_SIZE}")
        rgb = np.asarray(image.convert("RGB"))
    return rgb, hashlib.sha256(raw).hexdigest()


def painted_boxes(rgb: np.ndarray) -> list[tuple[int, int, int, int]]:
    """Retângulos pintados sobre o papel creme da prancha (pintura principal e miniaturas)."""
    paper = np.median(rgb[4:40, 4:200].reshape(-1, 3), axis=0)
    mask = (np.abs(rgb.astype(np.int16) - paper.astype(np.int16)).max(axis=2) > 24).astype(np.uint8)
    # abre para soltar texto e setas, fecha para unir os claros de dentro das pinturas
    mask = cv2.morphologyEx(mask, cv2.MORPH_OPEN, np.ones((9, 9), np.uint8))
    mask = cv2.morphologyEx(mask, cv2.MORPH_CLOSE, np.ones((25, 25), np.uint8))
    contours, _ = cv2.findContours(mask, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)
    boxes = [cv2.boundingRect(c) for c in contours]
    return [(x, y, x + w, y + h) for x, y, w, h in boxes if w >= 300 and h >= 180]


def main_painting(rgb: np.ndarray, name: str) -> tuple[int, int, int, int]:
    boxes = painted_boxes(rgb)
    main = [b for b in boxes if b[2] - b[0] > 2000 and b[3] - b[1] > 700]
    if len(main) != 1:
        raise ExtractError(f"{name}: detectei {len(main)} pinturas principais (caixas: {boxes})")
    x0, y0, x1, y1 = main[0]
    inset = 8  # traço da moldura
    return (x0 + inset, y0 + inset, x1 - inset, y1 - inset)


def layer_thumbs(island: int) -> list[tuple[int, int, int, int]]:
    xs, width, y0, y1 = LAYER_THUMBS[island]
    return [(x, y0, x + width, y1) for x in xs]


def png_bytes(rgb: np.ndarray) -> bytes:
    buffer = io.BytesIO()
    Image.fromarray(rgb, "RGB").save(buffer, "PNG", optimize=False, compress_level=9)
    return buffer.getvalue()


def plan_outputs() -> tuple[dict[str, bytes], list[dict]]:
    outputs: dict[str, bytes] = {}
    records: list[dict] = []

    def add(relative: str, rgb: np.ndarray, source: Path, digest: str, rect: tuple[int, int, int, int]) -> None:
        x0, y0, x1, y1 = rect
        outputs[relative] = png_bytes(rgb[y0:y1, x0:x1])
        records.append({"file": relative, "board": source.name, "board_sha256": digest, "rect": [x0, y0, x1, y1]})

    for island in WALLPAPER_ISLANDS:
        path = find_board(f"PRANCHA DE PAISAGEM - WALLPAPER ANIMADO (TELA INICIAL) - MODELO ILHA {island}")
        rgb, digest = load_board(path)
        painting = main_painting(rgb, path.name)
        add(f"01_wallpapers_compostos/env_isl{island:02d}_wallpaper_composto.png", rgb, path, digest, painting)
        for layer, rect in enumerate(layer_thumbs(island), start=1):
            add(f"02_guias_de_camadas/env_isl{island:02d}_camada{layer}_guia.png", rgb, path, digest, rect)

    for island in MAP_ISLANDS:
        path = find_board(f"NOVO MODELO REPAGINADO - MAPA INTERNO DA ILHA {island} ")
        rgb, digest = load_board(path)
        for band, rect in MAP_BANDS.items():
            add(f"03_mapas_internos/map_isl{island:02d}_{band}__raw_crop.png", rgb, path, digest, rect)

    return outputs, records


def contact_sheet(outputs: dict[str, bytes], prefix: str, columns: int, cell_width: int) -> bytes:
    tiles = []
    for name in sorted(n for n in outputs if n.startswith(prefix)):
        image = Image.open(io.BytesIO(outputs[name]))
        tiles.append(image.resize((cell_width, round(image.height * cell_width / image.width)), Image.LANCZOS))
    height = max(t.height for t in tiles)
    rows = (len(tiles) + columns - 1) // columns
    sheet = Image.new("RGB", (columns * cell_width + (columns + 1) * 8, rows * height + (rows + 1) * 8), (40, 40, 40))
    for i, tile in enumerate(tiles):
        sheet.paste(tile, (8 + (i % columns) * (cell_width + 8), 8 + (i // columns) * (height + 8)))
    return png_bytes(np.asarray(sheet))


def guide_text() -> str:
    return """# Lote 5: kit bruto de paisagens e mapas internos

Recortes automáticos das pranchas, sem retoque. Servem de ponto de partida no Krita.

| Pasta | O que tem |
| --- | --- |
| `01_wallpapers_compostos` | a pintura de cada ilha (2 a 6) sem a moldura e o texto |
| `02_guias_de_camadas` | as miniaturas Camada 1 a 4 de cada prancha, só para saber o que vai em cada camada |
| `03_mapas_internos` | cabeçalho, área do mapa e painel inferior das seis telas (textos e botões ainda pintados) |

Falta fazer: separar as camadas de parallax a partir da pintura composta, pintar o que fica escondido atrás de cada
camada e tirar textos e botões das telas de mapa. As pranchas não trazem essas partes em alta resolução.
"""


def kit_path(path: Path) -> Path:
    """Só caminhos que continuam dentro do kit depois de resolver links e junções (CWE-22/59)."""
    if path.is_symlink() or not path.resolve().is_relative_to(KIT_DIR.resolve()):
        raise ExtractError(f"link ou caminho fora do kit, nada foi gravado nele: {path}")
    return path


def read_kit(path: Path, limit: int) -> bytes:
    """Lê uma peça do kit sem passar de `limit` bytes (CWE-400)."""
    with kit_path(path).open("rb") as handle:
        data = handle.read(limit + 1)
    if len(data) > limit:
        raise ExtractError(f"{path.name} passa de {limit} bytes")
    return data


def read_hashes() -> dict:
    if not HASHES_PATH.is_file():
        return {}
    try:
        known = json.loads(read_kit(HASHES_PATH, MAX_JSON_BYTES).decode("utf-8"))
    except (ValueError, RecursionError) as error:
        raise ExtractError(f"{HASHES_PATH.name} corrompido: {error}") from error
    if not isinstance(known, dict):
        raise ExtractError(f"{HASHES_PATH.name}: esperado um objeto JSON")
    return known


def write_kit(outputs: dict[str, bytes], records: list[dict], force: bool) -> None:
    # confere todos os destinos antes da primeira gravação
    guides = ("folha_de_contato_wallpapers.png", "folha_de_contato_camadas.png", "folha_de_contato_mapas.png",
              "GUIA_LOTE5.md", "lote5_pieces.json")
    for path in [HASHES_PATH, *(GUIDE_DIR / n for n in guides), *(KIT_DIR / n for n in outputs),
                 *(KIT_DIR / "05_reserva" / n for n in outputs)]:
        kit_path(path)
    known = read_hashes()
    retouched = [
        name for name in outputs
        if (KIT_DIR / name).is_file()
        and hashlib.sha256(read_kit(KIT_DIR / name, MAX_BYTES)).hexdigest() != known.get(name)
    ]
    if retouched and not force:
        raise ExtractError("peças retocadas no kit; nada foi alterado (use --forcar para regravar):\n  "
                           + "\n  ".join(retouched))
    if retouched:
        for name in retouched:
            backup = KIT_DIR / "05_reserva" / name
            backup.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(KIT_DIR / name, backup)
    hashes = {}
    for name, data in outputs.items():
        path = KIT_DIR / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
        hashes[name] = hashlib.sha256(data).hexdigest()
    GUIDE_DIR.mkdir(parents=True, exist_ok=True)
    (GUIDE_DIR / "folha_de_contato_wallpapers.png").write_bytes(contact_sheet(outputs, "01_", 2, 640))
    (GUIDE_DIR / "folha_de_contato_camadas.png").write_bytes(contact_sheet(outputs, "02_", 4, 320))
    (GUIDE_DIR / "folha_de_contato_mapas.png").write_bytes(contact_sheet(outputs, "03_", 3, 480))
    (GUIDE_DIR / "GUIA_LOTE5.md").write_text(guide_text(), encoding="utf-8", newline="\n")
    (GUIDE_DIR / "lote5_pieces.json").write_text(
        json.dumps(records, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
    HASHES_PATH.write_text(json.dumps(hashes, indent=2, sort_keys=True) + "\n", encoding="utf-8", newline="\n")


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--forcar", action="store_true", help="regrava peças retocadas (a versão atual vai para 05_reserva)")
    args = parser.parse_args(argv)
    try:
        outputs, records = plan_outputs()
        write_kit(outputs, records, args.forcar)
    except ExtractError as error:
        print(f"ERRO: {error}", file=sys.stderr)
        return 1
    total = sum(len(data) for data in outputs.values())
    print(f"Lote 5: {len(outputs)} recortes ({total / 1024 / 1024:.1f} MB) em {KIT_DIR.relative_to(REPO_ROOT).as_posix()}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
