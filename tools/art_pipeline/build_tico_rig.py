#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Rig texturizado do Tico (tucano anfitrião, clicável): masters, tico.rig.json, job do AlphaKids.AtlasPacker e
exportações do atlas, a partir das peças modulares do Lote 3B.

As peças do kit são só lidas. Todo retoque derivado é feito em memória, aqui:
  * rebarbas de recorte e frestas sob o bico são limpas;
  * o bico inferior (mandíbula) ganha cinco aberturas prontas (fechado a espirro) para a sincronia labial, todas com
    o mesmo comprimento; o fechado perde a borda interna e é preenchido até o contorno do bico superior;
  * as pálpebras (piscada, olhos de festa e de espirro) são redesenhadas sobre a cabeça;
  * braço e antebraço de cada asa viram um desenho só (a junta do cotovelo não abre).

Driver "domainSkeleton": os 15 primeiros ossos espelham o esqueleto da Lalá (respiração, inclinações, cauda, batida
das asas). As pontas do lenço são a cadeia "crest" (XPBD), a única mola do formato.

Uso:  python -B tools/art_pipeline/build_tico_rig.py [--from-masters]
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import re
import sys
from dataclasses import dataclass
from pathlib import Path

import cv2
import numpy as np
from PIL import Image
from scipy import ndimage

from build_lala_rig import (
    RigBuildError,
    display_path,
    influences,
    lanczos_resize,
    number,
    parse_scales,
    premultiply,
    rig_json,
    save_png,
    scale_text,
    scaled_size,
    to_straight_u8,
    write_text,
)
from promote_lote1_to_art_library import voronoi_bleed

REPO_ROOT = Path(__file__).resolve().parents[2]
KIT_DIR = REPO_ROOT / "assets" / "art" / "_inbox_raw" / "lote3b_bia_tico_krita_review"
KIT_PIECES = KIT_DIR / "00_GUIAS_E_PROJETOS_KRITA" / "lote3b_tico_pieces.json"
DEFAULT_OUT_ART = REPO_ROOT / "assets" / "art" / "characters" / "tico" / "rig"
DEFAULT_EXPORT = REPO_ROOT / "art" / "export_tico_rig"
DEFAULT_JOB = REPO_ROOT / "art" / "jobs" / "tico_rig.job.json"
DEFAULT_PROVENANCE = REPO_ROOT / "art" / "manifest" / "tico_rig_provenance.json"
DEFAULT_SCALES = "0.5,1,1.5,2"
RIG_FILE_NAME = "tico.rig.json"
RIG_ID = "tico"
ATLAS_CONTEXT = "tico_rig"

# Limites de leitura (CWE-400): o kit é entrada externa
MAX_JSON_BYTES = 512 * 1024
MAX_PNG_BYTES = 8 * 1024 * 1024
MAX_PNG_SIDE = 4096
MAX_RIG_VERTICES = 220
MAX_DRAWING_SIDE = 2048
TIER_VERTEX_BUDGET = {"LOW": 96, "MEDIUM": 112, "HIGH": 112, "VeryHigh": 220}

CANVAS_WIDTH, CANVAS_HEIGHT = 1728, 2304
PAD = 320                       # as asas abertas passam das bordas do canvas do kit
GROUND_PIVOT = (800, 1929)      # onde os pés agarram o galho
UNITS_PER_PX = 0.125            # 8 px do canvas por unidade do rig
MASTER_DIVISOR = 2              # master = canvas/2 (4 px por unidade, escala 2 do atlas)
RECT_ALIGN = 16                 # mantém a exportação 0,5x exata

# Dobradiça e eixo do bico inferior (arte aberta, em px do canvas)
HINGE = (803.0, 836.0)
JAW_TIP = (1283.0, 1086.0)
JAW_STRETCH_FROM = 200.0        # o alongamento começa depois da dobradiça
JAW_STRETCH = 1.30
# Graus de fechamento de cada abertura, a partir da arte (bico escancarado)
JAW_LEVELS = {"small": 30.0, "mid": 17.0, "wide": 0.0, "sneeze": -7.0}
JAW_CLOSED_DEG = 42.0
# Borda interna do bico inferior (só faz sentido de boca aberta)
JAW_INNER_RIM = [(900, 740), (1010, 750), (1300, 985), (1285, 1003), (1180, 985), (1080, 925), (990, 850),
                 (955, 815), (900, 800)]
# Lasca solta na ponta direita da faixa do lenço e rebarba sob o bico superior
SCARF_BAND_SLIVER = [(995, 1030), (1066, 1030), (1066, 1080), (1040, 1077), (1018, 1075), (995, 1072)]
BEAK_UPPER_NUB = [(884, 840), (896, 840), (911, 835), (916, 852), (884, 852)]
# Perfil novo do peito à direita (o recorte do kit veio dentado) e até onde vale o remendo
CHEST_EDGE = [(948, 1022), (982, 1074), (1009, 1136), (1026, 1186), (1053, 1228), (1071, 1266), (1083, 1308), (1090, 1348), (1094, 1392)]
CHEST_LEFT, CHEST_RIGHT = 890, 1150
NECK_CUT_FROM = (640, 1090)     # o contorno de recorte da cabeça fica abaixo e à direita disto

EYE_CENTER = (698, 721)
EYE_RADII = (72, 90)
LINE_RGB = (13, 13, 17)

# ───────────────────────────── Regiões ─────────────────────────────


@dataclass(frozen=True)
class Region:
    """Desenho do atlas: retângulo no canvas do kit, pivô (canvas) e peças de origem."""

    id: str
    rect: tuple[int, int, int, int]
    pivot: tuple[float, float]
    sources: tuple[str, ...]

    @property
    def file(self) -> str:
        return f"{self.id}.png"

    @property
    def logical_size(self) -> tuple[int, int]:
        return self.rect[2] // 8, self.rect[3] // 8

    @property
    def pivot_logical(self) -> tuple[float, float]:
        x, y, w, h = self.rect
        px = min(max(self.pivot[0] - x, 0.0), float(w))
        py = min(max(self.pivot[1] - y, 0.0), float(h))
        return number(px / 8.0), number(py / 8.0)

    @property
    def master_size(self) -> tuple[int, int]:
        return self.rect[2] // MASTER_DIVISOR, self.rect[3] // MASTER_DIVISOR


def _region(name: str, rect, pivot, *sources: str) -> Region:
    return Region(f"chr_tico_{name}", rect, pivot, sources)


SHOULDER_NEAR, SHOULDER_FAR = (615, 1215), (1012, 1205)
SCARF_KNOT = (955, 1212)
EYE_RECT = (608, 608, 176, 224)
JAW_RECT = (752, 560, 768, 704)
_JAW_SOURCES = ("beak_lower", "mouth_inside")

REGIONS: list[Region] = [
    _region("tail", (144, 1536, 544, 336), (520, 1640), "tail"),
    _region("wing_near_closed", (160, 1072, 608, 608), SHOULDER_NEAR,
            "wing_near_upper__closed", "wing_near_fore__closed"),
    _region("wing_near_open", (-240, 576, 944, 912), SHOULDER_NEAR,
            "wing_near_upper__open", "wing_near_fore__open"),
    _region("wing_far_closed", (928, 1120, 256, 416), SHOULDER_FAR,
            "wing_far_upper__closed", "wing_far_fore__closed"),
    _region("wing_far_open", (848, 864, 944, 656), SHOULDER_FAR,
            "wing_far_upper__open", "wing_far_fore__open"),
    _region("wing_far_point", (1008, 864, 720, 576), SHOULDER_FAR, "wing_gesture_explain"),
    _region("wing_far_incentive", (1008, 864, 592, 576), SHOULDER_FAR, "wing_gesture_incentive"),
    _region("wing_front_doubt", (880, 720, 544, 768), SHOULDER_FAR, "wing_gesture_doubt"),
    _region("torso", (400, 992, 720, 800), (790, 1420), "torso", "head"),
    _region("leg_near", (560, 1584, 256, 256), (678, 1668), "leg_near"),
    _region("leg_far", (800, 1616, 176, 208), (884, 1700), "leg_far"),
    _region("foot_near", (528, 1712, 368, 304), (662, 1806), "foot_near"),
    _region("foot_far", (768, 1712, 336, 256), (872, 1792), "foot_far"),
    _region("head", (480, 496, 560, 720), (775, 1080), "head", "torso"),
    _region("eyelid_closed", EYE_RECT, EYE_CENTER, "head"),
    _region("eye_happy", EYE_RECT, EYE_CENTER, "head"),
    _region("eye_sneeze", EYE_RECT, EYE_CENTER, "head"),
    _region("scarf_band", (480, 1008, 608, 256), SCARF_KNOT, "scarf_band"),
    _region("scarf_end_back", (864, 1168, 144, 224), SCARF_KNOT, "scarf_end_back"),
    _region("scarf_end_front", (912, 1168, 192, 208), SCARF_KNOT, "scarf_end_front"),
    _region("scarf_knot", (912, 1136, 128, 144), SCARF_KNOT, "scarf_knot"),
    _region("beak_upper", (736, 336, 928, 528), HINGE, "beak_upper"),
    _region("jaw_closed", JAW_RECT, HINGE, "beak_lower", "beak_upper"),
    _region("jaw_small", JAW_RECT, HINGE, *_JAW_SOURCES),
    _region("jaw_mid", JAW_RECT, HINGE, *_JAW_SOURCES),
    _region("jaw_wide", JAW_RECT, HINGE, *_JAW_SOURCES),
    _region("jaw_sneeze", JAW_RECT, HINGE, *_JAW_SOURCES),
    _region("perch_branch", (256, 1712, 912, 384), GROUND_PIVOT, "prop_branch"),
]
REGION_BY_ID = {r.id: r for r in REGIONS}
PERCH_REGION = "chr_tico_perch_branch"

# ───────────────────────────── Leitura do kit ─────────────────────────────


def _inside(root: Path, *parts: str) -> Path:
    """Resolve o caminho e recusa o que sair da raiz esperada (CWE-22)."""
    base = root.resolve()
    path = base.joinpath(*parts).resolve()
    if not path.is_relative_to(base):
        raise RigBuildError(f"caminho fora de {display_path(root)}: {'/'.join(parts)}")
    return path


def _checked_bytes_path(path: Path, limit: int) -> Path:
    if not path.is_file():
        raise RigBuildError(f"arquivo de origem ausente: {display_path(path)}")
    size = path.stat().st_size
    if size > limit:
        raise RigBuildError(f"{display_path(path)} tem {size} bytes (limite {limit}).")
    return path


def load_records() -> dict[str, dict]:
    """Registros das peças do Tico, por nome curto (sem "chr_tico_" e sem ".png")."""
    path = _checked_bytes_path(_inside(KIT_DIR, "00_GUIAS_E_PROJETOS_KRITA", KIT_PIECES.name), MAX_JSON_BYTES)
    data = json.loads(path.read_text(encoding="utf-8"))
    records: dict[str, dict] = {}
    for record in data.get("pieces", []):
        name = str(record.get("file", ""))
        if re.fullmatch(r"chr_tico_[a-z0-9_]+\.png", name):
            records[name[len("chr_tico_"):-len(".png")]] = record
    return records


def piece_path(record: dict) -> Path:
    return _checked_bytes_path(_inside(KIT_DIR, str(record["folder"]), str(record["file"])), MAX_PNG_BYTES)


def load_layer(records: dict[str, dict], name: str) -> np.ndarray:
    """Peça colada no canvas de trabalho (com margem lateral), RGBA de alfa direto."""
    if name not in records:
        raise RigBuildError(f"peça ausente em {KIT_PIECES.name}: {name}")
    record = records[name]
    path = piece_path(record)
    with Image.open(path) as image:
        width, height = image.size  # só o cabeçalho; decodifica depois de conferir
        if not (0 < width <= MAX_PNG_SIDE and 0 < height <= MAX_PNG_SIDE):
            raise RigBuildError(f"{display_path(path)}: dimensões {width}x{height} fora do limite.")
        if [width, height] != list(record["size"]):
            raise RigBuildError(f"{display_path(path)}: {width}x{height} difere do registrado {record['size']}.")
        pixels = np.asarray(image.convert("RGBA"), dtype=np.uint8)

    x, y = (int(v) for v in record["offset"])
    layer = np.zeros((CANVAS_HEIGHT, CANVAS_WIDTH + 2 * PAD, 4), np.uint8)
    x += PAD
    if x < 0 or y < 0 or x + width > layer.shape[1] or y + height > layer.shape[0]:
        raise RigBuildError(f"{display_path(path)}: deslocamento {record['offset']} fora do canvas.")
    layer[y:y + height, x:x + width] = pixels
    return layer


# ───────────────────────────── Retoques em memória ─────────────────────────────


def ellipse_kernel(radius: int) -> np.ndarray:
    return cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * radius + 1, 2 * radius + 1))


def over(bottom: np.ndarray, top: np.ndarray) -> np.ndarray:
    """Composição "over" de duas camadas de alfa direto."""
    b = premultiply(bottom)
    t = premultiply(top)
    out = t + b * (1.0 - t[:, :, 3:4] / 255.0)
    return to_straight_u8(out)


def clean_spurs(layer: np.ndarray, radius: int) -> np.ndarray:
    """Tira rebarbas do recorte mais finas que o contorno (abertura morfológica) e ilhas soltas."""
    mask = (layer[:, :, 3] > 16).astype(np.uint8)
    opened = cv2.morphologyEx(mask, cv2.MORPH_OPEN, ellipse_kernel(radius))
    count, labels, stats, _ = cv2.connectedComponentsWithStats(opened)
    if count > 1:
        largest = int(stats[1:, cv2.CC_STAT_AREA].max())
        keep = [i for i in range(1, count) if stats[i, cv2.CC_STAT_AREA] >= largest * 0.02]
        opened = np.isin(labels, keep).astype(np.uint8)
    keep_mask = cv2.dilate(opened, ellipse_kernel(2)) > 0
    out = layer.copy()
    out[~keep_mask] = 0
    return out


def fill_gaps(layer: np.ndarray, radius: int) -> np.ndarray:
    """Fecha frestas e cortes estreitos com a cor opaca mais próxima (vazava o fundo sob o bico)."""
    solid = layer[:, :, 3] > 128
    padded = np.pad(solid.astype(np.uint8), radius * 2)
    closed = cv2.morphologyEx(padded, cv2.MORPH_CLOSE, ellipse_kernel(radius))[radius * 2:-radius * 2,
                                                                               radius * 2:-radius * 2] > 0
    new = closed & ~solid
    if not new.any():
        return layer
    _, index = ndimage.distance_transform_edt(~solid, return_indices=True)
    out = layer.copy()
    out[new, :3] = layer[index[0][new], index[1][new], :3]
    out[new, 3] = 255
    return out


def erase_polygon(layer: np.ndarray, points: list[tuple[int, int]]) -> np.ndarray:
    mask = np.zeros(layer.shape[:2], np.uint8)
    cv2.fillPoly(mask, [np.array([(x + PAD, y) for x, y in points], np.int32)], 255)
    out = layer.copy()
    out[mask > 0] = 0
    return out


def _dark(layer: np.ndarray, limit: int) -> np.ndarray:
    return (layer[:, :, 3] > 0) & (layer[:, :, :3].max(axis=2) < limit)


def _outline(layer: np.ndarray) -> np.ndarray:
    """Contorno preto (e o antisserrilhado dele)."""
    core = cv2.dilate(_dark(layer, 30).astype(np.uint8), ellipse_kernel(3)) > 0
    return core & _dark(layer, 36) | core & (layer[:, :, 3] > 0) & (layer[:, :, :3].max(axis=2) >= 60) \
        & (cv2.erode(layer[:, :, 3], ellipse_kernel(1)) < 250)


def _nearest_colour(layer: np.ndarray, where: np.ndarray, source: np.ndarray) -> np.ndarray:
    """Pinta 'where' com a cor do pixel de 'source' mais próximo, mantendo o alfa."""
    if not where.any() or not source.any():
        return layer
    _, index = ndimage.distance_transform_edt(~source, return_indices=True)
    out = layer.copy()
    out[where, :3] = layer[index[0][where], index[1][where], :3]
    return out


def despeckle(layer: np.ndarray, max_area: int = 60) -> np.ndarray:
    """Some com os pontinhos escuros soltos no meio de uma área pintada."""
    dark = _dark(layer, 110).astype(np.uint8)
    count, labels, stats, _ = cv2.connectedComponentsWithStats(dark)
    small = [i for i in range(1, count) if stats[i, cv2.CC_STAT_AREA] <= max_area]
    where = np.isin(labels, small) & (cv2.erode(layer[:, :, 3], ellipse_kernel(3)) > 250)
    return _nearest_colour(layer, where, (layer[:, :, 3] > 250) & (dark == 0))


def repair_chest(torso: np.ndarray) -> np.ndarray:
    """Refaz o perfil direito do peito: preenche os dentes, corta as sobras e traça o contorno de novo."""
    edge = np.array([(x + PAD, y) for x, y in CHEST_EDGE], np.float64)
    top, bottom = CHEST_EDGE[0][1], CHEST_EDGE[-1][1]
    zone = np.zeros(torso.shape[:2], np.uint8)
    inner = [*edge.astype(int).tolist(), (CHEST_LEFT + PAD, bottom), (CHEST_LEFT + PAD, top)]
    cv2.fillPoly(zone, [np.array(inner, np.int32)], 255)
    inside = zone > 0

    cream = (torso[:, :, 3] == 255) & (torso[:, :, 0] > 220) & (torso[:, :, 1] > 200) & (torso[:, :, 2] < 170)
    colour = np.median(torso[cream & (cv2.dilate(zone, ellipse_kernel(40)) > 0)][:, :3], axis=0)
    out = torso.copy()
    hole = inside & ((torso[:, :, 3] < 250) | _dark(torso, 130))
    out[hole, :3] = colour
    out[hole, 3] = 255
    band = np.zeros(torso.shape[:2], bool)
    band[top:bottom, CHEST_LEFT + PAD:CHEST_RIGHT + PAD] = True
    out[band & ~inside] = 0
    return _stroke(out, edge, 19, LINE_RGB)


def neck_seam(head: np.ndarray, torso: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """
    Tira os contornos de recorte que só existem porque o kit separou cabeça e tronco: eles apareciam como um risco
    no peito quando a cabeça inclina.
    """
    covered = (head[:, :, 3] > 250) & _outline(torso)
    torso = _nearest_colour(torso, covered, (torso[:, :, 3] > 250) & ~_outline(torso))

    cut = _outline(head) & (torso[:, :, 3] > 250) & ~_outline(torso)
    cut[:NECK_CUT_FROM[1]] = False
    cut[:, :NECK_CUT_FROM[0] + PAD] = False
    head = head.copy()
    head[cut] = 0
    return head, torso


def jaw_pose(premul: np.ndarray, closing_deg: float) -> np.ndarray:
    """
    Alonga o bico inferior ao longo do próprio eixo e gira em torno da dobradiça, numa única reamostragem.
    Recebe e devolve float32 pré-multiplicado no canvas de trabalho.
    """
    hinge = np.array([HINGE[0] + PAD, HINGE[1]])
    axis = np.array([JAW_TIP[0] - HINGE[0], JAW_TIP[1] - HINGE[1]])
    axis /= np.linalg.norm(axis)
    normal = np.array([-axis[1], axis[0]])

    ys, xs = np.mgrid[0:premul.shape[0], 0:premul.shape[1]].astype(np.float64)
    dx, dy = xs - hinge[0], ys - hinge[1]
    # destino -> origem: desfaz o giro (positivo = fecha, anti-horário na tela)...
    a = math.radians(closing_deg)
    rx = dx * math.cos(a) - dy * math.sin(a)
    ry = dx * math.sin(a) + dy * math.cos(a)
    # ...e depois o alongamento
    s = rx * axis[0] + ry * axis[1]
    t = rx * normal[0] + ry * normal[1]
    s = np.where(s > JAW_STRETCH_FROM, JAW_STRETCH_FROM + (s - JAW_STRETCH_FROM) / JAW_STRETCH, s)
    map_x = (hinge[0] + s * axis[0] + t * normal[0]).astype(np.float32)
    map_y = (hinge[1] + s * axis[1] + t * normal[1]).astype(np.float32)
    out = cv2.remap(premul, map_x, map_y, cv2.INTER_CUBIC, borderMode=cv2.BORDER_CONSTANT, borderValue=0)
    np.clip(out[:, :, 3], 0.0, 255.0, out=out[:, :, 3])
    np.clip(out[:, :, :3], 0.0, out[:, :, 3:4], out=out[:, :, :3])
    return out


def _running_median(values: list[int], window: int) -> np.ndarray:
    padded = np.pad(np.asarray(values, float), window // 2, mode="edge")
    return np.median(np.lib.stride_tricks.sliding_window_view(padded, window), axis=1)


def jaw_closed(lower: np.ndarray, upper: np.ndarray) -> np.ndarray:
    """Bico fechado: sem a borda interna, girado e preenchido até o contorno do bico superior."""
    premul = jaw_pose(premultiply(erase_polygon(lower, JAW_INNER_RIM)), JAW_CLOSED_DEG)
    solid = premul[:, :, 3] > 40
    count, labels, stats, _ = cv2.connectedComponentsWithStats(solid.astype(np.uint8))
    if count < 2:
        raise RigBuildError("bico inferior vazio depois de fechado.")
    main = 1 + int(np.argmax(stats[1:, cv2.CC_STAT_AREA]))

    columns, bottoms, tops, uppers = [], [], [], []
    for x in range(PAD + 830, PAD + 1600):
        column = np.nonzero(labels[:, x] == main)[0]
        above = np.nonzero(upper[:, x, 3] > 128)[0]
        if len(column) == 0 or len(above) == 0:
            continue
        bottom = int(column.max())
        top = bottom
        while top > 0 and solid[top - 1, x]:
            top -= 1
        columns.append(x)
        bottoms.append(bottom)
        tops.append(top)
        uppers.append(int(above.max()))

    orange_pixels = lower[(lower[:, :, 3] == 255) & (lower[:, :, 0] > 220) & (lower[:, :, 1] > 90)
                          & (lower[:, :, 1] < 150)][:, :3]
    orange = np.median(orange_pixels, axis=0)
    fill = np.zeros(premul.shape[:2], np.float32)
    out = premul.copy()
    for x, bottom, top, above in zip(columns, _running_median(bottoms, 41), _running_median(tops, 41), uppers):
        start = above - 12                    # 12 px sob o contorno do bico superior
        out[:max(start, 0), x] = 0
        end = int(round(max(bottom - 44, min(top + 24, bottom - 22))))
        if end > start:
            fill[start:end, x] = 1.0
    fill = cv2.GaussianBlur(fill, (0, 0), 0.7)[:, :, None]
    colour = np.array([orange[0], orange[1], orange[2], 255.0], np.float32)
    out = out * (1.0 - fill) + colour * fill
    return clean_spurs(to_straight_u8(out), 3)


def jaw_open(lower: np.ndarray, mouth: np.ndarray, closing_deg: float) -> np.ndarray:
    """Bico aberto: interior da boca e bico inferior girados juntos (o excesso fica sob o bico superior)."""
    composite = over(fill_gaps(mouth, 5), lower)
    return clean_spurs(to_straight_u8(jaw_pose(premultiply(composite), closing_deg)), 3)


def _stroke(layer: np.ndarray, points: np.ndarray, width: float, rgb: tuple[int, int, int]) -> np.ndarray:
    """Traço arredondado com antisserrilhado por superamostragem 4x."""
    ss = 4
    h, w = layer.shape[:2]
    origin = np.floor(points.min(axis=0) - width).astype(int)
    size = np.ceil(points.max(axis=0) + width).astype(int) - origin
    big = np.zeros((size[1] * ss, size[0] * ss), np.uint8)
    scaled = np.round((points - origin) * ss).astype(np.int32)
    cv2.polylines(big, [scaled], False, 255, int(round(width * ss)), cv2.LINE_8)
    for end in (scaled[0], scaled[-1]):
        cv2.circle(big, (int(end[0]), int(end[1])), int(round(width * ss / 2)), 255, -1)
    small = cv2.resize(big, (int(size[0]), int(size[1])), interpolation=cv2.INTER_AREA)
    ink = np.zeros((h, w, 4), np.uint8)
    ink[origin[1]:origin[1] + size[1], origin[0]:origin[0] + size[0], :3] = rgb
    ink[origin[1]:origin[1] + size[1], origin[0]:origin[0] + size[0], 3] = small
    return over(layer, ink)


def _arc(cx: float, cy: float, half: float, drop: float) -> np.ndarray:
    t = np.linspace(-1.0, 1.0, 25)
    return np.stack([cx + t * half, cy + drop * (1.0 - t * t)], axis=1)


def eye_patches(head: np.ndarray) -> dict[str, np.ndarray]:
    """Pálpebra sobre o olho da cabeça: apaga o olho com a cor do anel laranja e desenha o traço de cada humor."""
    cx, cy = EYE_CENTER[0] + PAD, EYE_CENTER[1]
    rx, ry = EYE_RADII
    zone = np.zeros(head.shape[:2], np.uint8)
    cv2.ellipse(zone, (cx, cy), (rx, ry), 0, 0, 360, 255, -1)

    rgb = head[:, :, :3].astype(np.int32)
    annulus = (cv2.dilate(zone, ellipse_kernel(18)) > 0) & (zone == 0)
    ring_pixels = head[annulus & (rgb[:, :, 0] > 200) & (rgb[:, :, 1] > 100) & (rgb[:, :, 1] < 175)
                       & (rgb[:, :, 2] < 90)][:, :3]
    if len(ring_pixels) < 200:
        raise RigBuildError("anel laranja do olho não encontrado na cabeça.")
    ring = np.median(ring_pixels, axis=0).astype(np.int32)

    eye = ((zone > 0) & (np.abs(rgb - ring).sum(axis=2) > 70)).astype(np.uint8)
    eye = cv2.morphologyEx(eye, cv2.MORPH_OPEN, ellipse_kernel(2))
    ys, xs = np.nonzero(eye)
    if len(xs) == 0:
        raise RigBuildError("olho não encontrado na cabeça.")
    hull = cv2.convexHull(np.stack([xs, ys], axis=1).astype(np.int32))
    lid = np.zeros(head.shape[:2], np.uint8)
    cv2.fillConvexPoly(lid, hull, 255, cv2.LINE_8)
    lid = cv2.dilate(lid, ellipse_kernel(7))

    x0, x1, y0, y1 = int(xs.min()), int(xs.max()), int(ys.min()), int(ys.max())
    ex, ey = (x0 + x1) / 2.0, (y0 + y1) / 2.0
    half = (x1 - x0) / 2.0

    # Preenche com a cor do anel continuando o sombreado em volta
    inpainted = cv2.inpaint(head[:, :, :3], cv2.dilate(lid, ellipse_kernel(2)), 9, cv2.INPAINT_TELEA)
    base = np.zeros_like(head)
    base[:, :, :3] = inpainted
    base[:, :, 3] = cv2.GaussianBlur(lid, (0, 0), 1.0)
    base[base[:, :, 3] == 0] = 0

    shade = tuple(int(v) for v in np.clip(ring * np.array([0.84, 0.72, 0.80]), 0, 255))

    closed = _stroke(base, _arc(ex, ey - half * 0.78, half * 0.66, -half * 0.18), 7, shade)
    closed = _stroke(closed, _arc(ex, ey + half * 0.02, half * 0.92, half * 0.42), 15, LINE_RGB)

    happy = _stroke(base, _arc(ex, ey + half * 0.28, half * 0.86, -half * 0.66), 17, LINE_RGB)

    chevron = np.array([(ex - half * 0.70, ey - half * 0.52), (ex + half * 0.58, ey),
                        (ex - half * 0.70, ey + half * 0.52)])
    sneeze = _stroke(base, chevron, 17, LINE_RGB)
    return {"eyelid_closed": closed, "eye_happy": happy, "eye_sneeze": sneeze}


def build_layers(records: dict[str, dict]) -> dict[str, np.ndarray]:
    """Uma camada no canvas de trabalho por região do atlas."""
    cache: dict[str, np.ndarray] = {}

    def piece(name: str) -> np.ndarray:
        if name not in cache:
            cache[name] = load_layer(records, name)
        return cache[name]

    def stack(*names: str) -> np.ndarray:
        result = piece(names[0])
        for name in names[1:]:
            result = over(result, piece(name))
        return result

    head = despeckle(fill_gaps(piece("head"), 9))
    head, torso = neck_seam(head, clean_spurs(fill_gaps(piece("torso"), 9), 6))
    torso = repair_chest(torso)     # por último: o contorno novo não pode ser apagado como risco de recorte
    upper = erase_polygon(clean_spurs(piece("beak_upper"), 4), BEAK_UPPER_NUB)
    lower = clean_spurs(piece("beak_lower"), 4)
    mouth = piece("mouth_inside")

    layers = {
        "tail": clean_spurs(fill_gaps(piece("tail"), 7), 4),
        "wing_near_closed": clean_spurs(stack("wing_near_upper__closed", "wing_near_fore__closed"), 4),
        "wing_near_open": clean_spurs(stack("wing_near_upper__open", "wing_near_fore__open"), 4),
        "wing_far_closed": clean_spurs(stack("wing_far_upper__closed", "wing_far_fore__closed"), 4),
        "wing_far_open": clean_spurs(stack("wing_far_upper__open", "wing_far_fore__open"), 4),
        "wing_far_point": clean_spurs(piece("wing_gesture_explain"), 4),
        "wing_far_incentive": clean_spurs(piece("wing_gesture_incentive"), 4),
        "wing_front_doubt": clean_spurs(piece("wing_gesture_doubt"), 4),
        "torso": torso,
        "leg_near": clean_spurs(piece("leg_near"), 4),
        "leg_far": clean_spurs(piece("leg_far"), 4),
        "foot_near": clean_spurs(piece("foot_near"), 4),
        "foot_far": clean_spurs(piece("foot_far"), 4),
        "head": head,
        "scarf_band": clean_spurs(erase_polygon(piece("scarf_band"), SCARF_BAND_SLIVER), 4),
        "scarf_end_back": clean_spurs(piece("scarf_end_back"), 4),
        "scarf_end_front": clean_spurs(piece("scarf_end_front"), 4),
        "scarf_knot": clean_spurs(piece("scarf_knot"), 4),
        "beak_upper": upper,
        "jaw_closed": jaw_closed(lower, upper),
        **{f"jaw_{name}": jaw_open(lower, mouth, deg) for name, deg in JAW_LEVELS.items()},
        "perch_branch": piece("prop_branch"),
        **eye_patches(head),
    }
    return {f"chr_tico_{name}": layer for name, layer in layers.items()}


# ───────────────────────────── Masters e exportações ─────────────────────────────


def render_masters(layers: dict[str, np.ndarray]) -> tuple[dict[str, np.ndarray], list[str]]:
    """Recorta cada região, reduz ao tamanho do master e sangra a cor sob o alfa zero."""
    masters: dict[str, np.ndarray] = {}
    problems: list[str] = []
    for region in REGIONS:
        layer = layers[region.id]
        x, y, w, h = region.rect
        left = x + PAD
        ys, xs = np.nonzero(layer[:, :, 3] > 16)
        if len(xs) == 0:
            problems.append(f"região {region.id}: vazia.")
            continue
        if xs.min() < left or xs.max() >= left + w or ys.min() < y or ys.max() >= y + h:
            problems.append(f"região {region.id}: arte em x {xs.min() - PAD}..{xs.max() - PAD}, y {ys.min()}..{ys.max()} "
                            f"passa do retângulo {region.rect}.")
            continue
        crop = np.zeros((h, w, 4), np.uint8)
        src = layer[max(y, 0):y + h, max(left, 0):left + w]
        crop[:src.shape[0], :src.shape[1]] = src
        small = to_straight_u8(lanczos_resize(premultiply(crop), region.master_size))
        masters[region.id] = voronoi_bleed(small)
    return masters, problems


def read_masters(out_art: Path) -> dict[str, np.ndarray]:
    masters: dict[str, np.ndarray] = {}
    for region in REGIONS:
        path = _checked_bytes_path(_inside(out_art, region.file), MAX_PNG_BYTES)
        with Image.open(path) as image:
            if image.size != region.master_size:
                raise RigBuildError(f"master {display_path(path)} tem {image.size}; esperado {region.master_size} "
                                    "(rode sem --from-masters para recriá-lo).")
            masters[region.id] = np.asarray(image.convert("RGBA"), dtype=np.uint8)
    return masters


def export_drawings(masters: dict[str, np.ndarray], export_dir: Path, scales: list[float]) -> int:
    count = 0
    for region in REGIONS:
        premul = premultiply(masters[region.id])
        width, height = region.logical_size
        for scale in scales:
            size = (scaled_size(width, scale), scaled_size(height, scale))
            text = scale_text(scale)
            save_png(to_straight_u8(lanczos_resize(premul, size)), export_dir / f"{text}x" / f"{region.id}@{text}x.png",
                     optimize=False)
            count += 1
    return count


def build_job() -> dict:
    return {
        "schema_version": 1,
        "context": ATLAS_CONTEXT,
        "variants": [],
        "drawings": [
            {"id": r.id, "width": r.logical_size[0], "height": r.logical_size[1],
             "pivot_x": float(r.pivot_logical[0]), "pivot_y": float(r.pivot_logical[1]), "sockets": [], "rects": []}
            for r in REGIONS
        ],
        "clips": [],
    }


# ───────────────────────────── Ossos e malhas ─────────────────────────────

# Os 15 primeiros espelham o esqueleto da Lalá (asa "l" = a de cá, à esquerda; "r" = a de lá)
BONES: list[tuple[str, int, tuple[int, int]]] = [
    ("root", -1, GROUND_PIVOT),
    ("pelvis", 0, (790, 1640)),
    ("tail_base", 1, (560, 1610)),
    ("tail_tip", 2, (320, 1750)),
    ("leg_l", 1, (678, 1668)),
    ("leg_r", 1, (884, 1700)),
    ("spine_chest", 1, (790, 1420)),
    ("wing_l_shoulder", 6, SHOULDER_NEAR),
    ("wing_l_elbow", 7, (408, 1415)),
    ("wing_l_tip", 8, (250, 1580)),
    ("wing_r_shoulder", 6, SHOULDER_FAR),
    ("wing_r_elbow", 10, (1242, 1192)),
    ("wing_r_tip", 11, (1450, 1112)),
    ("neck", 6, (772, 1118)),
    ("head", 13, (775, 1080)),
    ("jaw", 14, (803, 836)),
    ("scarf_root", 6, SCARF_KNOT),
    ("scarf_mid", 16, (955, 1262)),
    ("scarf_tip", 17, (955, 1312)),
]
BONE_INDEX = {bone_id: i for i, (bone_id, _, _) in enumerate(BONES)}


def bind_of(canvas: tuple[float, float]) -> tuple[float, float]:
    return (canvas[0] - GROUND_PIVOT[0]) * UNITS_PER_PX, (canvas[1] - GROUND_PIVOT[1]) * UNITS_PER_PX


def grid_mesh(mesh_id: str, region: str, us: list[float], vs: list[float], weight_at) -> dict:
    """Grade row-major sobre o retângulo da região; triângulos [i0,i1,i2, i1,i3,i2]."""
    region_id = f"chr_tico_{region}"
    x, y, w, h = REGION_BY_ID[region_id].rect
    vertices: list[float] = []
    uvs: list[float] = []
    weights: list[list[list[float]]] = []
    for r, v in enumerate(vs):
        for c, u in enumerate(us):
            position = bind_of((x + u * w, y + v * h))
            vertices += [number(position[0]), number(position[1])]
            uvs += [number(u, 5), number(v, 5)]
            weights.append(weight_at(r, c))

    triangles: list[int] = []
    stride = len(us)
    for r in range(len(vs) - 1):
        for c in range(stride - 1):
            i0 = r * stride + c
            i1, i2 = i0 + 1, i0 + stride
            i3 = i2 + 1
            triangles += [i0, i1, i2, i1, i3, i2]

    return {"id": mesh_id, "regionId": region_id, "vertices": vertices, "uvs": uvs, "triangles": triangles,
            "weights": weights}


def _w(*pairs: tuple[str, float]) -> list[list[float]]:
    return influences(*((BONE_INDEX[bone], weight) for bone, weight in pairs))


def _by_row(mesh_id: str, region: str, us: list[float], vs: list[float], rows: list) -> dict:
    return grid_mesh(mesh_id, region, us, vs, lambda r, c: _w(*rows[r]))


def _by_column(mesh_id: str, region: str, us: list[float], vs: list[float], columns: list) -> dict:
    return grid_mesh(mesh_id, region, us, vs, lambda r, c: _w(*columns[c]))


def quad(mesh_id: str, region: str, bone: str) -> dict:
    return grid_mesh(mesh_id, region, [0.0, 1.0], [0.0, 1.0], lambda r, c: _w((bone, 1.0)))


def build_meshes() -> list[dict]:
    half = [0.0, 0.5, 1.0]
    full = [0.0, 1.0]
    thirds = [0.0, 1.0 / 3.0, 2.0 / 3.0, 1.0]
    chest = (("spine_chest", 1.0),)
    pelvis = (("pelvis", 1.0),)
    head = (("head", 1.0),)

    def point_u(canvas_x: float) -> float:
        x, _, w, _ = REGION_BY_ID["chr_tico_wing_far_point"].rect
        return (canvas_x - x) / w

    def scarf(mesh_id: str, region: str) -> dict:
        def row_weights(canvas_y: float) -> list[tuple[str, float]]:
            if canvas_y <= 1225:
                return [("scarf_root", 1.0)]
            if canvas_y <= 1275:
                return [("scarf_root", 0.35), ("scarf_mid", 0.65)]
            if canvas_y <= 1325:
                return [("scarf_mid", 0.45), ("scarf_tip", 0.55)]
            return [("scarf_tip", 1.0)]

        _, y, _, h = REGION_BY_ID[f"chr_tico_{region}"].rect
        return grid_mesh(mesh_id, region, full, thirds, lambda r, c: _w(*row_weights(y + thirds[r] * h)))

    return [
        _by_column("tail", "tail", half, full,
                   [(("tail_tip", 1.0),), (("tail_base", 0.5), ("tail_tip", 0.5)), (("tail_base", 1.0),)]),
        quad("wing_far_closed", "wing_far_closed", "spine_chest"),
        quad("wing_far_open", "wing_far_open", "wing_r_shoulder"),
        grid_mesh("wing_far_point", "wing_far_point",
                  [0.0, point_u(1150), point_u(1300), point_u(1450), 1.0], full,
                  lambda r, c: _w(*[(("wing_r_shoulder", 1.0),),
                                    (("wing_r_shoulder", 0.8), ("wing_r_elbow", 0.2)),
                                    (("wing_r_elbow", 1.0),),
                                    (("wing_r_tip", 1.0),),
                                    (("wing_r_tip", 1.0),)][c])),
        quad("wing_far_incentive", "wing_far_incentive", "wing_r_shoulder"),
        quad("leg_far", "leg_far", "leg_r"),
        quad("foot_far", "foot_far", "root"),
        _by_row("torso", "torso", half, half, [chest, (("spine_chest", 0.8), ("pelvis", 0.2)), pelvis]),
        _by_row("torso_q", "torso", full, full, [chest, pelvis]),
        quad("leg_near", "leg_near", "leg_l"),
        quad("foot_near", "foot_near", "root"),
        _by_row("wing_near_closed", "wing_near_closed", full, half,
                [chest, (("spine_chest", 0.3), ("wing_l_shoulder", 0.7)), (("wing_l_shoulder", 1.0),)]),
        _by_column("wing_near_open", "wing_near_open", full, full,
                   [(("wing_l_shoulder", 1.0),), (("spine_chest", 0.35), ("wing_l_shoulder", 0.65))]),
        _by_row("head", "head", half, half, [head, head, (("head", 0.5), ("neck", 0.5))]),
        quad("head_q", "head", "head"),
        quad("eyes", "eyelid_closed", "head"),
        _by_row("scarf_band", "scarf_band", half, full, [chest, chest]),
        quad("jaw", "jaw_closed", "jaw"),
        quad("beak_upper", "beak_upper", "head"),
        quad("wing_front_doubt", "wing_front_doubt", "spine_chest"),
        scarf("scarf_end_back", "scarf_end_back"),
        scarf("scarf_end_front", "scarf_end_front"),
        quad("scarf_end_back_q", "scarf_end_back", "scarf_root"),
        quad("scarf_end_front_q", "scarf_end_front", "scarf_root"),
        quad("scarf_knot", "scarf_knot", "spine_chest"),
    ]


# ───────────────────────────── Slots, estados e clipes ─────────────────────────────


def _attachment(mesh: str, region: str, lite: str | None = None) -> dict:
    entry = {"mesh": mesh}
    if lite:
        entry["liteMesh"] = lite
    entry["region"] = f"chr_tico_{region}"
    return entry


def _slot(slot_id: str, order: int, **attachments: dict) -> dict:
    return {"id": slot_id, "order": order, "attachments": attachments}


def slots_block() -> list[dict]:
    return [
        _slot("wing_far", 10,
              closed=_attachment("wing_far_closed", "wing_far_closed"),
              open=_attachment("wing_far_open", "wing_far_open"),
              point=_attachment("wing_far_point", "wing_far_point"),
              explain=_attachment("wing_far_point", "wing_far_point"),
              incentive=_attachment("wing_far_incentive", "wing_far_incentive")),
        _slot("foot_far", 18, default=_attachment("foot_far", "foot_far")),
        _slot("leg_far", 20, default=_attachment("leg_far", "leg_far")),
        _slot("tail", 30, default=_attachment("tail", "tail")),
        _slot("torso", 40, default=_attachment("torso", "torso", lite="torso_q")),
        _slot("foot_near", 44, default=_attachment("foot_near", "foot_near")),
        _slot("leg_near", 46, default=_attachment("leg_near", "leg_near")),
        _slot("wing_near", 50,
              closed=_attachment("wing_near_closed", "wing_near_closed"),
              open=_attachment("wing_near_open", "wing_near_open")),
        _slot("head", 60, default=_attachment("head", "head", lite="head_q")),
        _slot("eyelid", 62, closed=_attachment("eyes", "eyelid_closed")),
        _slot("eye_mood", 63, happy=_attachment("eyes", "eye_happy"), sneeze=_attachment("eyes", "eye_sneeze")),
        _slot("scarf_band", 70, default=_attachment("scarf_band", "scarf_band")),
        _slot("jaw", 80, **{name: _attachment("jaw", f"jaw_{name}") for name in ("closed", *JAW_LEVELS)}),
        _slot("beak_upper", 90, default=_attachment("beak_upper", "beak_upper")),
        _slot("wing_front", 95, doubt=_attachment("wing_front_doubt", "wing_front_doubt")),
        _slot("scarf_end_back", 100,
              default=_attachment("scarf_end_back", "scarf_end_back", lite="scarf_end_back_q")),
        _slot("scarf_end_front", 102,
              default=_attachment("scarf_end_front", "scarf_end_front", lite="scarf_end_front_q")),
        _slot("scarf_knot", 110, default=_attachment("scarf_knot", "scarf_knot")),
    ]


_BODY = {slot: "default" for slot in ("foot_far", "leg_far", "tail", "torso", "foot_near", "leg_near", "head",
                                      "scarf_band", "beak_upper", "scarf_end_back", "scarf_end_front", "scarf_knot")}


def state(wing_far: str | None, wing_near: str, jaw: str, **extra: str) -> dict[str, str]:
    chosen = {**_BODY, "wing_near": wing_near, "jaw": jaw, **extra}
    if wing_far:
        chosen["wing_far"] = wing_far
    return chosen


# "lip" = bico pela sincronia labial ("lip:<anexo>" troca o desenho do silêncio)
STATES: dict[str, dict[str, str]] = {
    "Neutral": state("closed", "closed", "lip"),
    "Speaking": state("explain", "closed", "lip"),
    "Encouraging": state("point", "closed", "lip:small"),
    "Victory": state("open", "open", "lip:wide", eye_mood="happy"),
    "GentleDoubt": state(None, "closed", "lip", wing_front="doubt"),
    "ComicStartle": state("open", "open", "sneeze", eye_mood="sneeze"),
}

CLIPS = [
    {"id": "idle", "expression": "Neutral", "loop": True},
    {"id": "greet", "expression": "Speaking", "trigger": "enter", "whileSpeaking": True, "maxSeconds": 6.0},
    {"id": "speak", "expression": "Speaking", "trigger": "manual", "whileSpeaking": True, "maxSeconds": 30.0},
    {"id": "point_cta", "expression": "Encouraging", "trigger": "manual", "pointTarget": "cta_primary",
     "durationSeconds": 3.5},
    {"id": "celebrate", "expression": "Victory", "trigger": "manual", "durationSeconds": 1.6},
    {"id": "cheer", "expression": "Victory", "trigger": "cta_pressed", "durationSeconds": 0.9},
    {"id": "sneeze", "expression": "ComicStartle", "trigger": "manual", "durationSeconds": 0.9},
    {"id": "startle", "expression": "ComicStartle", "trigger": "tap", "durationSeconds": 1.0},
    {"id": "doubt", "expression": "GentleDoubt", "trigger": "manual", "durationSeconds": 1.6},
]

LIP_SYNC = {
    "slot": "jaw",
    "holdSeconds": 0.06,
    "levels": [
        {"attachment": "closed"},
        {"attachment": "small", "open": 0.12, "close": 0.07},
        {"attachment": "mid", "open": 0.34, "close": 0.25},
        {"attachment": "wide", "open": 0.62, "close": 0.48},
    ],
}
BLINK = {"slot": "eyelid", "attachment": "closed", "whenHead": ["default"]}
CREST = {"root": BONE_INDEX["scarf_root"], "mid": BONE_INDEX["scarf_mid"], "tip": BONE_INDEX["scarf_tip"],
         "midLimitDeg": 11, "tipLimitDeg": 15, "liteLimitDeg": 8}
HIT_SLOTS = ["torso", "head", "beak_upper", "jaw", "tail", "wing_near", "foot_near", "foot_far"]
POINT_IK = {
    "upper": BONE_INDEX["wing_r_shoulder"],
    "lower": BONE_INDEX["wing_r_elbow"],
    "tip": BONE_INDEX["wing_r_tip"],
    "bendClockwise": True,
    # acima disso a asa some atrás do bico
    "minAngleDeg": -32,
    "maxAngleDeg": 50,
    "minReach": 0.86,
    "maxReach": 0.98,
    "halfLifeSeconds": 0.14,
    "slot": "wing_far",
    "attachment": "point",
    "fallback": "incentive",
    "aimDeg": -7,
    "tipLength": 31,
}


def build_rig() -> dict:
    return {
        "schemaVersion": 1,
        "rigId": RIG_ID,
        "driver": "domainSkeleton",
        "atlasContext": ATLAS_CONTEXT,
        "boneCount": len(BONES),
        "artSpace": {"canvasWidth": CANVAS_WIDTH, "canvasHeight": CANVAS_HEIGHT, "groundPivot": list(GROUND_PIVOT),
                     "unitsPerCanvasPx": UNITS_PER_PX},
        "bones": [{"id": bone_id, "parent": parent, "bind": [number(v) for v in bind_of(position)]}
                  for bone_id, parent, position in BONES],
        "ik": {"point": POINT_IK},
        "crest": CREST,
        "perch": {"region": PERCH_REGION},
        "lipSync": LIP_SYNC,
        "blink": BLINK,
        "hitSlots": HIT_SLOTS,
        "tierVertexBudget": TIER_VERTEX_BUDGET,
        "slots": slots_block(),
        "states": STATES,
        "clips": CLIPS,
        "meshes": build_meshes(),
    }


# ───────────────────────────── Autoconferência ─────────────────────────────


ID_RE = re.compile(r"[a-z0-9]+(_[a-z0-9]+)*")   # ToonAtlasNaming.IsValidId
MAX_ID_LENGTH = 96


def visible_vertices(rig: dict, state_name: str, tier: str) -> int:
    """Vértices desenhados no pior caso do estado (inclui a pálpebra quando a cabeça pisca)."""
    counts = {m["id"]: len(m["vertices"]) // 2 for m in rig["meshes"]}
    slots = {s["id"]: s["attachments"] for s in rig["slots"]}
    chosen = dict(rig["states"][state_name])
    if state_name not in ("Victory", "ComicStartle"):
        chosen[rig["blink"]["slot"]] = rig["blink"]["attachment"]
    total = 0
    for slot_id, name in chosen.items():
        if name == "lip":
            name = rig["lipSync"]["levels"][-1]["attachment"]
        elif name.startswith("lip:"):
            name = name.partition(":")[2]
        attachment = slots[slot_id][name]
        lite = tier == "LOW" or (tier == "MEDIUM" and slot_id != "torso")
        total += counts[attachment.get("liteMesh", attachment["mesh"]) if lite else attachment["mesh"]]
    return total


def self_check(rig: dict, job: dict) -> list[str]:
    problems: list[str] = []
    region_ids = {d["id"] for d in job["drawings"]}
    mesh_ids = [m["id"] for m in rig["meshes"]]
    slot_ids = [s["id"] for s in rig["slots"]]
    for identifier in [*region_ids, *mesh_ids, *slot_ids, *(c["id"] for c in rig["clips"]), rig["atlasContext"]]:
        if not ID_RE.fullmatch(identifier) or len(identifier) > MAX_ID_LENGTH:
            problems.append(f"ID fora do padrão snake_case: '{identifier}'.")
    if len(set(mesh_ids)) != len(mesh_ids) or len(set(slot_ids)) != len(slot_ids):
        problems.append("há IDs de malha ou de slot repetidos.")

    total = 0
    for mesh in rig["meshes"]:
        count = len(mesh["vertices"]) // 2
        total += count
        if len(mesh["uvs"]) != len(mesh["vertices"]) or len(mesh["weights"]) != count:
            problems.append(f"malha {mesh['id']}: vértices, UVs e pesos com tamanhos diferentes.")
        if any(not 0.0 <= v <= 1.0 for v in mesh["uvs"]):
            problems.append(f"malha {mesh['id']}: UV fora de 0..1.")
        for pairs in mesh["weights"]:
            if not 1 <= len(pairs) <= 4 or abs(sum(w for _, w in pairs) - 1.0) > 1e-6 \
                    or any(not 0 <= b < rig["boneCount"] or w < 0 for b, w in pairs):
                problems.append(f"malha {mesh['id']}: pesos inválidos {pairs}.")
                break
        if mesh["regionId"] not in region_ids:
            problems.append(f"malha {mesh['id']}: região desconhecida {mesh['regionId']}.")
    if total > MAX_RIG_VERTICES:
        problems.append(f"{total} vértices excedem o orçamento de {MAX_RIG_VERTICES}.")

    for bone_index, bone in enumerate(rig["bones"]):
        if not -1 <= bone["parent"] < bone_index:
            problems.append(f"osso {bone['id']}: o pai deve vir antes do filho.")

    used_regions = {rig["perch"]["region"]}
    meshes_by_id = {m["id"]: m for m in rig["meshes"]}
    for slot in rig["slots"]:
        for name, attachment in slot["attachments"].items():
            used_regions.add(attachment["region"])
            for key in ("mesh", "liteMesh"):
                if key not in attachment:
                    continue
                if attachment[key] not in meshes_by_id:
                    problems.append(f"slot {slot['id']}/{name}: malha inexistente {attachment[key]}.")
                    continue
                # Uma malha só serve a várias regiões quando o retângulo é o mesmo
                base = REGION_BY_ID[meshes_by_id[attachment[key]]["regionId"]].rect
                if REGION_BY_ID[attachment["region"]].rect != base:
                    problems.append(f"slot {slot['id']}/{name}: retângulo diferente do da malha.")
            if attachment["region"] not in region_ids:
                problems.append(f"slot {slot['id']}/{name}: região inexistente {attachment['region']}.")
    if used_regions != region_ids:
        problems.append(f"regiões sem slot: {sorted(region_ids - used_regions)}.")

    attachments = {s["id"]: set(s["attachments"]) for s in rig["slots"]}
    for state_name, chosen in rig["states"].items():
        for slot_id, name in chosen.items():
            plain = name.partition(":")[2] if name.startswith("lip:") else name
            if name == "lip" and slot_id == rig["lipSync"]["slot"]:
                continue
            if plain not in attachments.get(slot_id, set()):
                problems.append(f"estado {state_name}: anexo inexistente {slot_id}={name}.")
    for clip in rig["clips"]:
        if clip["expression"] not in rig["states"]:
            problems.append(f"clipe {clip['id']}: expressão sem estado {clip['expression']}.")

    for d in job["drawings"]:
        if not (1 <= d["width"] <= MAX_DRAWING_SIDE and 1 <= d["height"] <= MAX_DRAWING_SIDE
                and 0 <= d["pivot_x"] <= d["width"] and 0 <= d["pivot_y"] <= d["height"]):
            problems.append(f"desenho {d['id']}: tamanho ou pivô fora dos limites do atlas.")
    for region in REGIONS:
        if region.rect[2] % RECT_ALIGN or region.rect[3] % RECT_ALIGN:
            problems.append(f"região {region.id}: retângulo fora do múltiplo de {RECT_ALIGN}.")

    if not problems:
        for state_name in rig["states"]:
            for tier, limit in TIER_VERTEX_BUDGET.items():
                used = visible_vertices(rig, state_name, tier)
                if used > limit:
                    problems.append(f"estado {state_name} no tier {tier}: {used} vértices visíveis (limite {limit}).")
    return problems


# ───────────────────────────── Proveniência ─────────────────────────────


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def c2pa_info(raw: bytes) -> dict:
    kinds = [k.decode() for k in (b"compositeWithTrainedAlgorithmicMedia", b"trainedAlgorithmicMedia")
             if re.search(rb"(?<![A-Za-z])" + k, raw)]
    generator = re.search(rb"Google Generative AI", raw)
    return {"c2pa": b"caBX" in raw, "c2pa_generator": generator.group(0).decode() if generator else None,
            "c2pa_digital_source_types": kinds}


def build_provenance(records: dict[str, dict], out_art: Path) -> dict:
    regions = []
    for region in REGIONS:
        entries = []
        for name in region.sources:
            path = piece_path(records[name])
            raw = path.read_bytes()
            entries.append({"path": display_path(path), "sha256": hashlib.sha256(raw).hexdigest(), **c2pa_info(raw)})
        regions.append({
            "region": region.id,
            "sources": entries,
            "produced_by": display_path(out_art / region.file),
            "output_sha256": sha256(out_art / region.file),
            "output_size": list(region.master_size),
        })
    return {
        "schema_version": 1,
        "rig": RIG_ID,
        "tool": "tools/art_pipeline/build_tico_rig.py",
        "notes": (
            "Arte própria do projeto produzida com IA generativa e recortada em peças (kit Lote 3B). Os masters abaixo "
            "são derivados determinísticos das peças; o bico inferior em cinco aberturas e os olhos fechados são "
            "montados pelo script, sem arte nova de terceiros."
        ),
        "regions": regions,
    }


# ───────────────────────────── CLI ─────────────────────────────


def build(args: argparse.Namespace) -> None:
    scales = parse_scales(args.scales)
    rig = build_rig()
    job = build_job()
    problems = self_check(rig, job)

    records = None
    if args.from_masters:
        masters = read_masters(args.out_art)
    else:
        records = load_records()
        masters, clipping = render_masters(build_layers(records))
        problems += clipping

    if problems:
        raise RigBuildError("autoconferência reprovada:\n  * " + "\n  * ".join(problems))

    if not args.from_masters:
        for region in REGIONS:
            save_png(masters[region.id], args.out_art / region.file, optimize=True)

    exported = export_drawings(masters, args.export, scales)
    write_text(args.job, json.dumps(job, indent=2) + "\n")
    write_text(args.out_art / RIG_FILE_NAME, rig_json(rig) + "\n")
    if records is not None:
        provenance = build_provenance(records, args.out_art)
        write_text(args.provenance, json.dumps(provenance, ensure_ascii=False, indent=2) + "\n")

    total = sum(len(m["vertices"]) // 2 for m in rig["meshes"])
    print(f"Rig: {len(rig['bones'])} ossos, {len(rig['meshes'])} malhas, {total} vértices (limite {MAX_RIG_VERTICES}).")
    for state_name in rig["states"]:
        per_tier = ", ".join(f"{tier} {visible_vertices(rig, state_name, tier)}" for tier in TIER_VERTEX_BUDGET)
        print(f"  {state_name:13s} vértices visíveis: {per_tier}")
    print(f"Regiões: {len(REGIONS)}; exportações: {exported} PNG em {display_path(args.export)} "
          f"(escalas {', '.join(map(scale_text, scales))})")
    print(f"Job: {display_path(args.job)}")
    print(f"Rig: {display_path(args.out_art / RIG_FILE_NAME)}")


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Gera o rig texturizado do Tico (masters, rig, job e exportações).")
    parser.add_argument("--out-art", type=Path, default=DEFAULT_OUT_ART, help="masters e tico.rig.json")
    parser.add_argument("--export", type=Path, default=DEFAULT_EXPORT, help="raiz das exportações do atlas")
    parser.add_argument("--job", type=Path, default=DEFAULT_JOB, help="job do AlphaKids.AtlasPacker")
    parser.add_argument("--provenance", type=Path, default=DEFAULT_PROVENANCE, help="manifesto de proveniência")
    parser.add_argument("--scales", default=DEFAULT_SCALES, help="escalas exportadas (padrão: %(default)s)")
    parser.add_argument("--from-masters", action="store_true",
                        help="não lê _inbox_raw: refaz exportações, job e rig a partir dos masters")
    args = parser.parse_args(argv)

    cv2.setNumThreads(1)  # mesma entrada => mesmos bytes
    cv2.ocl.setUseOpenCL(False)
    try:
        build(args)
    except RigBuildError as exc:
        print(f"ERRO: {exc}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
