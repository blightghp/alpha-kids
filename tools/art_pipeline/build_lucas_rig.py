#!/usr/bin/env python3
"""
WBS 0.5.2 — Gerador do rig 2D texturizado do Lucas (Lote 3): masters por região, lucas.rig.json, job do atlas,
exportações e proveniência.

Entrada (somente leitura; o retoque é sempre feito nestas peças, nunca nos masters):
  assets/art/_inbox_raw/lote3_krita_review/01_lucas_rig_pecas_modulares/
  assets/art/_inbox_raw/lote3_krita_review/02_lucas_cabecas_e_expressoes/
  assets/art/_inbox_raw/lote3_krita_review/03_lucas_maos_e_aderecos/
  (registros em 00_GUIAS_E_PROJETOS_KRITA/lote3_pieces_body.json e lote3_pieces_faces.json)

Saídas (determinísticas: mesmas entradas => mesmos bytes):
  1. assets/art/characters/lucas/rig/<região>.png   masters versionados localmente, 1 px = 2 px do canvas idle
  2. assets/art/characters/lucas/rig/lucas.rig.json ossos, papéis, IK, lip-sync, poses, slots, estados, clipes e malhas
  3. art/jobs/lucas_rig.job.json                    job do AlphaKids.AtlasPacker (contexto lucas_rig)
  4. art/export_lucas_rig/<e>x/<id>@<e>x.png        exportações (alfa direto, RGB=0 onde A=0, sem bleed)
  5. art/manifest/lucas_rig_provenance.json         SHA-256 das peças e dos masters, com a origem C2PA

Uso (na raiz do repositório):
  python tools/art_pipeline/build_lucas_rig.py
  python tools/art_pipeline/build_lucas_rig.py --from-masters    (refaz 2 a 4 a partir dos masters, sem _inbox_raw)

Coordenadas: canvas = px das poses originais (1728x2304, x para a direita, y para baixo); unidade = (canvas - pivô do
chão (850, 2194)) / 8, o espaço de "bind" das malhas e ossos (Lucas olhando para a direita).

Retoques derivados feitos aqui, em memória, sem tocar nos PNGs. Os que redesenham uma peça (mochila, cava do colete,
pálpebra, bocas em "O" e "U", cabelo sob o chapéu e a frestinha junto à orelha) só valem enquanto o PNG ainda é o que o
extrator gravou (lote3_hashes_gerados.json): peça repintada no Krita entra como o artista deixou. A ponta do cotovelo é a
exceção, porque os antebraços já são pintura do artista: ela só é refeita enquanto houver o arco escuro atravessando o
membro. Cada mão alternativa também é girada para a direção do antebraço em repouso (para acompanhar o IK).
Peças que ainda pedem pintura manual no Krita estão em MANUAL_RETOUCH.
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

import extract_lote3_boards as boards
import extract_lote3_faces as faces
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
DEFAULT_OUT_ART = REPO_ROOT / "assets" / "art" / "characters" / "lucas" / "rig"
DEFAULT_EXPORT = REPO_ROOT / "art" / "export_lucas_rig"
DEFAULT_JOB = REPO_ROOT / "art" / "jobs" / "lucas_rig.job.json"
DEFAULT_PROVENANCE = REPO_ROOT / "art" / "manifest" / "lucas_rig_provenance.json"
DEFAULT_SCALES = "0.5,1,1.5,2"
RIG_FILE_NAME = "lucas.rig.json"
ATLAS_CONTEXT = "lucas_rig"
RIG_ID = "lucas_textured"

# ───────────────────────────── Espaço do canvas e do rig ─────────────────────────────

CANVAS_WIDTH, CANVAS_HEIGHT = boards.CANVAS_W, boards.CANVAS_H
GROUND_PIVOT = (850, 2194)
UNITS_PER_PX = 0.125          # 1 unidade lógica = 8 px do canvas
MASTER_PER_CANVAS = 0.5       # master = canvas / 2 = 4 px por unidade lógica
MASTER_PX_PER_UNIT = 4
RECT_ALIGN = 16               # retângulos múltiplos de 16 => tamanho lógico par (0,5x exato)

MAX_RIG_VERTICES = 220        # TexturedMeshRig2D.MaxRigVerticesIsoBudget
MAX_DRAWING_SIDE = 2048       # ToonAtlasLimits.MaxLogicalDrawingSize
# Vértices visíveis por perfil: LOW = 1 quad por peça; MÉDIO e acima deformam só o tronco (ISO 3.2)
TIER_VERTEX_BUDGET = {"LOW": 96, "MEDIUM": 112, "HIGH": 112}

# ───────────────────────────── Peças e regiões ─────────────────────────────

PREFIX = "chr_lucas_"


def piece(name: str) -> str:
    return PREFIX + name


def region_id(name: str) -> str:
    """ID da região no atlas (o contrato de atlas não aceita "__"); a peça de origem mantém o nome."""
    return piece(name).replace("__", "_")


@dataclass(frozen=True)
class Region:
    """Região do atlas = retângulo fixo do canvas (x, y, w, h) com as peças já alinhadas; UVs são frações puras."""

    id: str
    sources: tuple[str, ...]
    rect: tuple[int, int, int, int]
    pivot_canvas: tuple[float, float]
    rotate: str | None = None   # mão cuja direção é alinhada ao antebraço (ver hand_rotation)

    @property
    def file(self) -> str:
        return self.id + ".png"

    @property
    def logical_size(self) -> tuple[int, int]:
        return self.rect[2] // 8, self.rect[3] // 8

    @property
    def pivot_logical(self) -> tuple[float, float]:
        x, y, w, h = self.rect
        px = min(max((self.pivot_canvas[0] - x) / 8.0, 0.0), w / 8.0)
        py = min(max((self.pivot_canvas[1] - y) / 8.0, 0.0), h / 8.0)
        return round(px, 3), round(py, 3)


JOINTS = boards.JOINTS

# Famílias que dividem um retângulo (e portanto uma malha)
HEAD_RECT = (368, 208, 912, 896)
MOUTH_RECT = (752, 768, 400, 256)
EYES_RECT = (704, 496, 512, 320)
HAND_L_RECT = (1072, 1440, 304, 336)
HAND_R_RECT = (384, 1424, 304, 320)

HEADS = {  # anexo -> peça
    "neutral": "head_base__closed",
    "smile_open": "head_base__open",
    "speaking": "head_speaking",
    "incentive": "head_incentive",
    "gentle_doubt": "head_gentle_doubt",
    "victory": "head_victory",
    "startled": "head_startled",
}
MOUTHS = {
    "closed": "mouth_closed_smile",
    "doubt": "mouth_doubt",
    "open_small": "mouth_open_small",
    "open_wide": "mouth_open_wide",
    "laugh": "mouth_laugh",
    "round_o": "mouth_round_o",
    "pursed": "mouth_pursed",
}
EYES = {
    "neutral": "eyes_neutral",
    "victory": "eyes_victory",
    "gentle_doubt": "eyes_gentle_doubt",
    "encouraging": "eyes_encouraging",
    "startled": "eyes_startled",
}
HANDS_L = {  # anexo -> peça
    "default": "hand_l",
    "point": "hand_point_l",
    "open": "hand_open_l",
    "fist": "hand_fist_l",
    "spread": "hand_spread_l",
    "hold_compass": "hand_hold_compass_l",
    "hold_magnifier": "hand_hold_magnifier_l",
}
HANDS_R = {"default": "hand_r", "fist": "hand_fist_r", "spread": "hand_spread_r"}

# Objetos giram junto com a mão que os segura (mesmo pivô e mesmo ângulo)
PROP_HOLDER = {"prop_compass": "hold_compass_l", "prop_magnifying_glass": "hold_magnifier_l"}


def _single(name: str, rect: tuple[int, int, int, int], pivot: tuple[float, float]) -> Region:
    return Region(region_id(name), (piece(name),), rect, pivot)


def _regions() -> tuple[Region, ...]:
    regions = [
        _single("arm_l_upper", (1008, 1040, 176, 336), JOINTS["shoulder_l"]),
        _single("arm_l_fore", (1040, 1248, 192, 336), JOINTS["elbow_l"]),
        _single("arm_r_upper", (496, 1008, 256, 384), JOINTS["shoulder_r"]),
        _single("arm_r_fore", (480, 1248, 176, 320), JOINTS["elbow_r"]),
        _single("backpack", (336, 896, 480, 672), JOINTS["backpack"]),
        _single("leg_l_shin", (896, 1728, 176, 304), JOINTS["knee_l"]),
        _single("boot_l", (880, 1920, 368, 272), JOINTS["ankle_l"]),
        _single("leg_r_shin", (640, 1728, 192, 304), JOINTS["knee_r"]),
        _single("boot_r", (512, 1920, 304, 288), JOINTS["ankle_r"]),
        _single("hips_shorts", (640, 1424, 464, 320), JOINTS["root"]),
        _single("leg_l_thigh", (864, 1504, 256, 320), JOINTS["hip_l"]),
        _single("leg_r_thigh", (608, 1504, 304, 336), JOINTS["hip_r"]),
        _single("neck", (800, 912, 192, 240), JOINTS["neck"]),
        _single("head_neck_bleed", (800, 1008, 192, 144), JOINTS["neck"]),
        _single("torso_vest", (624, 976, 512, 592), JOINTS["waist"]),
        _single("hat_straw", (288, 128, 1184, 704), JOINTS["hat"]),
        _single("eyelid__closed", EYES_RECT, (955, 700)),
        _single("prop_map", (816, 960, 688, 560), (1150, 1270)),
    ]
    regions += [Region(region_id(p), (piece(p),), HEAD_RECT, JOINTS["neck"]) for p in HEADS.values()]
    regions += [Region(region_id(p), (piece(p),), MOUTH_RECT, (949, 895)) for p in MOUTHS.values()]
    regions += [Region(region_id(p), (piece(p),), EYES_RECT, (955, 690)) for p in EYES.values()]
    for name, source in HANDS_L.items():
        rotate = None if name == "default" else source.removeprefix("hand_")
        regions.append(Region(region_id(source), (piece(source),), HAND_L_RECT, JOINTS["wrist_l"], rotate))
    for name, source in HANDS_R.items():
        rotate = None if name == "default" else source.removeprefix("hand_")
        regions.append(Region(region_id(source), (piece(source),), HAND_R_RECT, JOINTS["wrist_r"], rotate))
    regions.append(Region(region_id("prop_compass"), (piece("prop_compass"),), (1136, 1424, 304, 480),
                          (1205, 1459), PROP_HOLDER["prop_compass"]))
    regions.append(Region(region_id("prop_magnifying_glass"), (piece("prop_magnifying_glass"),), (1072, 1504, 688, 336),
                          (1237, 1430), PROP_HOLDER["prop_magnifying_glass"]))
    return tuple(sorted(regions, key=lambda r: r.id))


REGIONS = _regions()
REGION_BY_ID = {r.id: r for r in REGIONS}

# Peças que o gerador monta a partir de outras (não existem em _inbox_raw): destino -> fontes. A boca da dúvida é o
# desenho de 'mouth_pursed' como está no disco, para o "U" poder ocupar essa peça sem mudar a expressão de dúvida.
DERIVED_PIECES = {piece("mouth_doubt"): (piece("mouth_pursed"),)}

# Peças que ainda pedem pintura manual no Krita (o gerador usa o preenchimento ou o retoque derivado)
MANUAL_RETOUCH = {
    region_id("head_base__closed"): "boca fechada sintetizada: conferir sombra do lábio e a emenda da pele",
    region_id("head_base__open"): "sorriso aberto sintetizado: conferir dentes e língua",
    region_id("eyelid__closed"): "pálpebra fechada sintetizada: conferir cílios",
    region_id("mouth_round_o"): "boca em O sintetizada: repintar no traço da arte",
    region_id("mouth_pursed"): "biquinho sintetizado: repintar no traço da arte",
    region_id("torso_vest"): "gola e ombros sob o queixo completados por preenchimento; cava sombreada pelo gerador",
    region_id("backpack"): "lado escondido pelo braço com textura e costura sintetizadas",
    region_id("hat_straw"): "fundo da aba onde a cabeça cobria",
}

# ───────────────────────────── Esqueleto ─────────────────────────────

# (id, pai, posição no canvas)
BONES: tuple[tuple[str, int, tuple[float, float]], ...] = (
    ("root", -1, GROUND_PIVOT),
    ("hips", 0, JOINTS["root"]),
    ("torso", 1, JOINTS["waist"]),
    ("neck", 2, JOINTS["neck"]),
    ("head", 3, JOINTS["neck"]),
    ("hat", 4, JOINTS["hat"]),
    ("backpack", 2, JOINTS["backpack"]),
    ("arm_l_upper", 2, JOINTS["shoulder_l"]),
    ("arm_l_fore", 7, JOINTS["elbow_l"]),
    ("hand_l", 8, JOINTS["wrist_l"]),
    ("arm_r_upper", 2, JOINTS["shoulder_r"]),
    ("arm_r_fore", 10, JOINTS["elbow_r"]),
    ("hand_r", 11, JOINTS["wrist_r"]),
    ("leg_l_thigh", 1, JOINTS["hip_l"]),
    ("leg_l_shin", 13, JOINTS["knee_l"]),
    ("boot_l", 14, JOINTS["ankle_l"]),
    ("leg_r_thigh", 1, JOINTS["hip_r"]),
    ("leg_r_shin", 16, JOINTS["knee_r"]),
    ("boot_r", 17, JOINTS["ankle_r"]),
)
BONE_INDEX = {name: i for i, (name, _, _) in enumerate(BONES)}


def joint_angle(a: str, b: str) -> float:
    """Ângulo (graus, y para baixo: positivo = horário na tela) do vetor da junta a até a junta b."""
    (ax, ay), (bx, by) = JOINTS[a], JOINTS[b]
    return math.degrees(math.atan2(by - ay, bx - ax))


BIND_UPPER = {s: joint_angle(f"shoulder_{s}", f"elbow_{s}") for s in ("l", "r")}
BIND_FORE = {s: joint_angle(f"elbow_{s}", f"wrist_{s}") for s in ("l", "r")}

# Ângulos absolutos (braço, antebraço) de cada expressão; o resto fica em repouso
ARM_POSES = {
    "Speaking": {"l": (62.0, 5.0)},
    "Encouraging": {"l": (55.0, -5.0)},
    "Victory": {"l": (-25.0, -72.0), "r": (196.0, 250.0)},
    "GentleDoubt": {"l": (40.0, -45.0)},
    "ComicStartle": {"l": (15.0, -60.0), "r": (165.0, 240.0)},
}


def wrap_degrees(angle: float) -> float:
    return (angle + 180.0) % 360.0 - 180.0


def poses_block() -> dict[str, dict[str, float]]:
    """Rotações locais (graus) que levam os braços aos ângulos de ARM_POSES."""
    block: dict[str, dict[str, float]] = {}
    for expression, arms in ARM_POSES.items():
        entries: dict[str, float] = {}
        for side, (upper, fore) in arms.items():
            turn_upper = wrap_degrees(upper - BIND_UPPER[side])
            turn_fore = wrap_degrees(fore - BIND_FORE[side] - turn_upper)
            entries[f"arm_{side}_upper"] = number(turn_upper, 2)
            entries[f"arm_{side}_fore"] = number(turn_fore, 2)
        block[expression] = entries
    return block


# ───────────────────────────── Direção das mãos ─────────────────────────────

POINT_FINGER_DEG = -12.0  # direção do dedo indicador na pose "incentive"


def hand_direction(name: str) -> float:
    """Direção (graus, y para baixo) em que a mão alternativa foi desenhada: do pulso para os dedos."""
    if name == "point_l":
        return POINT_FINGER_DEG
    _, (w1, w2), _, _ = faces.HANDS[name]
    a, b = np.array(w1, float), np.array(w2, float)
    normal = np.array([-(b - a)[1], (b - a)[0]])
    outline = faces.HAND_POLYS.get(name)
    if outline is None:
        outline = faces.MAG_THUMB + faces.MAG_FINGERS if name == "hold_magnifier_l" else faces.COMPASS_PALM
    if np.dot(normal, np.mean(outline, axis=0) - (a + b) / 2) < 0:
        normal = -normal
    return math.degrees(math.atan2(normal[1], normal[0]))


def hand_rotation(name: str) -> float:
    """Giro (graus) que alinha a mão ao antebraço em repouso do seu lado."""
    return wrap_degrees(BIND_FORE[name[-1]] - hand_direction(name))


# ───────────────────────────── Slots, estados e clipes ─────────────────────────────


def _attachment(mesh: str, region: str, lite: str | None = None, adjust: dict | None = None) -> dict:
    entry: dict = {"mesh": mesh}
    if lite is not None:
        entry["liteMesh"] = lite
    entry["region"] = region
    if adjust is not None:
        entry["boneAdjust"] = adjust
    return entry


def hat_adjust(head: str, records: dict[str, dict]) -> dict:
    """Converte a hat_matrix (canvas -> canvas) da cabeça inclinada em giro e deslocamento do osso do chapéu."""
    matrix = records[piece(head)]["hat_matrix"]
    (a, b, tx), (c, d, ty) = matrix
    px, py = JOINTS["hat"]
    moved = (a * px + b * py + tx, c * px + d * py + ty)
    return {
        "bone": "hat",
        "rotationDeg": number(math.degrees(math.atan2(c, a)), 2),
        "offset": [number((moved[0] - px) * UNITS_PER_PX), number((moved[1] - py) * UNITS_PER_PX)],
    }


# cabeças inclinadas -> matriz do chapéu (medida no extrator e conferida contra os registros em build())
HEAD_ADJUSTS = {
    "victory": {"bone": "hat", "rotationDeg": -13.68, "offset": [-12.782, 1.115]},
    "startled": {"bone": "hat", "rotationDeg": -9.43, "offset": [-8.39, 1.219]},
}


def slots_block() -> list[dict]:
    def quad(slot: str, order: int, region: str, mesh: str) -> dict:
        return {"id": slot, "order": order, "attachments": {"default": _attachment(mesh, region_id(region))}}

    head = {name: _attachment("head", region_id(source), adjust=HEAD_ADJUSTS.get(name)) for name, source in HEADS.items()}
    return [
        quad("arm_l_upper", 10, "arm_l_upper", "arm_l_upper"),
        quad("arm_l_fore", 20, "arm_l_fore", "arm_l_fore"),
        {"id": "prop", "order": 29, "attachments": {
            "compass": _attachment("prop_compass", region_id("prop_compass")),
            "magnifier": _attachment("prop_magnifier", region_id("prop_magnifying_glass"))}},
        {"id": "hand_l", "order": 30,
         "attachments": {name: _attachment("hand_l", region_id(source)) for name, source in HANDS_L.items()}},
        quad("backpack", 40, "backpack", "backpack"),
        quad("leg_l_shin", 50, "leg_l_shin", "leg_l_shin"),
        quad("boot_l", 60, "boot_l", "boot_l"),
        quad("leg_r_shin", 70, "leg_r_shin", "leg_r_shin"),
        quad("boot_r", 80, "boot_r", "boot_r"),
        quad("hips", 90, "hips_shorts", "hips"),
        quad("leg_l_thigh", 100, "leg_l_thigh", "leg_l_thigh"),
        quad("leg_r_thigh", 110, "leg_r_thigh", "leg_r_thigh"),
        quad("neck", 120, "neck", "neck"),
        quad("neck_bleed", 125, "head_neck_bleed", "neck_bleed"),
        {"id": "torso", "order": 130,
         "attachments": {"default": _attachment("torso", region_id("torso_vest"), lite="torso_q")}},
        {"id": "head", "order": 200, "attachments": head},
        {"id": "mouth", "order": 201,
         "attachments": {name: _attachment("mouth", region_id(source)) for name, source in MOUTHS.items()}},
        {"id": "eyes", "order": 202,
         "attachments": {name: _attachment("eyes", region_id(source)) for name, source in EYES.items()}},
        {"id": "eyelid", "order": 203, "attachments": {"closed": _attachment("eyes", region_id("eyelid__closed"))}},
        quad("hat", 210, "hat_straw", "hat"),
        quad("arm_r_upper", 220, "arm_r_upper", "arm_r_upper"),
        quad("arm_r_fore", 230, "arm_r_fore", "arm_r_fore"),
        {"id": "prop_r", "order": 239, "attachments": {"map": _attachment("prop_map", region_id("prop_map"))}},
        {"id": "hand_r", "order": 240,
         "attachments": {name: _attachment("hand_r", region_id(source)) for name, source in HANDS_R.items()}},
    ]


_BODY = {
    slot: "default"
    for slot in ("arm_l_upper", "arm_l_fore", "backpack", "leg_l_shin", "boot_l", "leg_r_shin", "boot_r", "hips",
                 "leg_l_thigh", "leg_r_thigh", "neck", "neck_bleed", "torso", "hat", "arm_r_upper", "arm_r_fore")
}


def state(head: str, hand_l: str = "default", hand_r: str = "default", **extra: str) -> dict[str, str]:
    return {**_BODY, "head": head, "hand_l": hand_l, "hand_r": hand_r, **extra}


# "lip" = boca pela sincronia labial ("lip:<anexo>" troca o desenho do silêncio)
STATES: dict[str, dict[str, str]] = {
    "Neutral": state("neutral", mouth="lip"),
    "Speaking": state("neutral", hand_l="open", mouth="lip"),
    "Encouraging": state("neutral", hand_l="point", eyes="encouraging", mouth="lip"),
    "Victory": state("victory", hand_l="fist", hand_r="fist"),
    "GentleDoubt": state("neutral", hand_l="hold_compass", eyes="gentle_doubt", mouth="lip:doubt", prop="compass"),
    "ComicStartle": state("startled", hand_l="spread", hand_r="spread"),
}

CLIPS = [
    {"id": "idle", "expression": "Neutral", "loop": True},
    {"id": "cheer", "expression": "Victory", "trigger": "manual", "durationSeconds": 1.2},
    {"id": "doubt", "expression": "GentleDoubt", "trigger": "manual", "durationSeconds": 1.6},
    {"id": "encourage", "expression": "Encouraging", "trigger": "manual", "durationSeconds": 2.4,
     "pointTarget": "hint"},
    {"id": "startle", "expression": "ComicStartle", "trigger": "tap", "durationSeconds": 1.0},
]

LIP_SYNC = {
    "slot": "mouth",
    "levels": [
        {"attachment": "closed"},
        {"attachment": "open_small", "open": 0.18, "close": 0.10},
        {"attachment": "open_wide", "open": 0.55, "close": 0.42},
    ],
}
BLINK = {"slot": "eyelid", "attachment": "closed", "whenHead": ["neutral"]}
MOTION = {
    "breath": ["torso"],
    "breathLite": ["torso"],
    "breathScale": 2.2,
    "hopScale": 5.33,
    "chestLeanGain": 0.6,
    "headTiltGain": 0.7,
    # as cabeças pintadas de vitória e susto já vêm inclinadas
    "headTiltHeads": ["neutral"],
    "gesture": {"arm_l_fore": 7.0},
    "gestureFrequency": 7.5,
}
ROLES = {"root": "root", "pelvis": "hips", "chest": "torso", "head": "head"}
HIT_SLOTS = ["torso", "head", "hips", "backpack", "hat", "leg_l_thigh", "leg_r_thigh", "boot_l", "boot_r"]


def point_ik() -> dict:
    return {
        "upper": BONE_INDEX["arm_l_upper"],
        "lower": BONE_INDEX["arm_l_fore"],
        "tip": BONE_INDEX["hand_l"],
        "bendClockwise": True,
        "minAngleDeg": -75,
        "maxAngleDeg": 45,
        "minReach": 0.82,
        "maxReach": 0.97,
        "halfLifeSeconds": 0.14,
        "slot": "hand_l",
        "attachment": "point",
        "fallback": "open",
        "aimDeg": number(BIND_FORE["l"], 2),
        "tipLength": 26.0,
    }


# ───────────────────────────── Imagem ─────────────────────────────


def smoothstep(value: np.ndarray) -> np.ndarray:
    value = np.clip(value, 0.0, 1.0)
    return value * value * (3.0 - 2.0 * value)


def limb_profile(rgba: np.ndarray, elbow: np.ndarray, axis: np.ndarray, normal: np.ndarray) -> list[np.ndarray] | None:
    """
    Larguras do antebraço logo abaixo do cotovelo, ajustadas por uma reta ao longo do eixo: preenchimento e contorno de
    cada lado (coeficientes de np.polyfit). None quando a peça não tem o perfil de um membro (pintura diferente).
    """
    across = np.arange(-90.0, 90.5, 0.5, dtype=np.float32)
    samples: list[tuple[float, float, float, float, float]] = []
    for along in range(48, 112, 4):
        points = elbow + axis * along + normal * across[:, None]
        line = cv2.remap(rgba, points[:, 0].astype(np.float32)[None] - 0.5, points[:, 1].astype(np.float32)[None] - 0.5,
                         cv2.INTER_LINEAR, borderMode=cv2.BORDER_CONSTANT)[0].astype(np.float32)
        solid = line[:, 3] > 128
        skin = solid & (line[:, :3] @ np.array([0.299, 0.587, 0.114], np.float32) > 70)
        middle = len(across) // 2
        if not skin[middle]:
            continue
        row = [float(along)]
        for step in (-1, 1):
            index = middle
            while 0 < index + step < len(across) and skin[index + step]:
                index += step
            fill = abs(float(across[index]))
            while 0 < index + step < len(across) and solid[index + step]:
                index += step
            row += [fill, abs(float(across[index])) - fill]
        samples.append(tuple(row))
    if len(samples) < 6:
        return None
    data = np.array(samples)
    fits = [np.polyfit(data[:, 0], data[:, column], 1) for column in (1, 3)]   # preenchimento de cada lado
    widths = np.median(data[:, [2, 4]], axis=0)
    if not all(4.0 <= w <= 24.0 for w in widths):
        return None
    return [fits[0], fits[1], widths]


def close_elbow(rgba: np.ndarray, record: dict, side: str) -> np.ndarray:
    """
    O antebraço é desenhado por cima do braço; o contorno escuro do topo dele riscava o cotovelo. O topo é refeito com as
    medidas do próprio membro: a cor de um corte abaixo do cotovelo sobe reta até uma ponta redonda de borda macia (o
    braço de baixo aparece nela) e o contorno de cada lado nasce afinado, sem arco nem degrau.
    """
    offset = np.array(record["offset"], np.float32)
    elbow = np.array(JOINTS[f"elbow_{side}"], np.float32) - offset
    wrist = np.array(JOINTS[f"wrist_{side}"], np.float32) - offset
    axis = (wrist - elbow) / np.linalg.norm(wrist - elbow)
    normal = np.array([-axis[1], axis[0]], np.float32)
    height, width = rgba.shape[:2]
    yy, xx = np.mgrid[0:height, 0:width].astype(np.float32)
    px, py = xx + 0.5 - elbow[0], yy + 0.5 - elbow[1]
    along = px * axis[0] + py * axis[1]
    across = px * normal[0] + py * normal[1]
    radius = boards.CAP_RADIUS[f"elbow_{side}"]

    luma = rgba[:, :, :3].astype(np.float32) @ np.array([0.299, 0.587, 0.114], np.float32)
    # só quando ainda há traço escuro no eixo do membro junto da junta (peça repintada sem contorno fica intacta)
    line = (along > -radius - 6) & (along < -radius + 14) & (np.abs(across) < 6) & (rgba[:, :, 3] > 128) & (luma < 95)
    if not line.any():
        return rgba
    profile = limb_profile(rgba, elbow, axis, normal)
    if profile is None:
        return rgba
    fit_low, fit_high, widths = profile

    cut = 66.0     # abaixo disto fica a pintura original; aqui também é o corte que sobe
    low, high = np.polyval(fit_low, np.maximum(along, 0.0)), np.polyval(fit_high, np.maximum(along, 0.0))
    center, half = (high - low) / 2.0, np.maximum((high + low) / 2.0, 1.0)
    low_cut, high_cut = np.polyval(fit_low, cut), np.polyval(fit_high, cut)
    center_cut, half_cut = (high_cut - low_cut) / 2.0, (high_cut + low_cut) / 2.0

    mapped = center_cut + np.clip((across - center) / half, -0.93, 0.93) * half_cut
    source = elbow[None, None, :] + axis[None, None, :] * cut + normal[None, None, :] * mapped[:, :, None]
    sample = (source - 0.5).astype(np.float32)
    fill = cv2.remap(rgba[:, :, :3], sample[:, :, 0], sample[:, :, 1], cv2.INTER_LINEAR,
                     borderMode=cv2.BORDER_REPLICATE).astype(np.float32)

    distance = np.where(along < 0.0, np.hypot(along, across - center), np.abs(across - center))
    soft = 1.0 + 15.0 * np.clip(-along / 24.0, 0.0, 1.0)
    covered = np.clip((half - distance) / soft + 0.5, 0.0, 1.0)
    stroke = np.where(across < center, widths[0], widths[1]) * smoothstep((along - 14.0) / 30.0)
    alpha = np.where(stroke > 0.25, np.clip(half + stroke - distance + 0.5, 0.0, 1.0), covered) * 255.0
    ink = np.where((stroke > 0.25) & (along >= 0.0), np.clip(distance - half + 0.5, 0.0, 1.0), 0.0)[:, :, None]
    colour = fill * (1.0 - ink) + np.array(OUTLINE, np.float32) * ink

    blend = smoothstep((cut - along) / 16.0)[:, :, None]
    new = np.dstack([colour, alpha]).astype(np.float32)
    # pré-multiplicado na mistura para a borda não escurecer
    out = premultiply(rgba) * (1.0 - blend)
    new[:, :, :3] *= new[:, :, 3:4] / 255.0
    out += new * blend
    return to_straight_u8(out)


# ───────────────────────────── Retoques derivados ─────────────────────────────

OUTLINE = (38, 20, 13)      # marrom do contorno das poses
MAX_HASHES_BYTES = 1 << 20
MAX_HASHED_PIECE_BYTES = 32 << 20


def intact_pieces(records: dict[str, dict]) -> frozenset[str]:
    """
    Peças cujo PNG ainda é o que o extrator gravou. Manifesto ausente, fora da pasta, grande demais (CWE-22/400) ou
    ilegível => conjunto vazio: nenhum retoque é aplicado e as peças entram como estão no disco.
    """
    root = boards.LOTE_DIR.resolve()

    def read(path: Path, limit: int) -> bytes | None:
        try:
            if path.is_symlink() or not path.resolve().is_relative_to(root) or not path.is_file():
                return None
            if path.stat().st_size > limit:
                return None
            return path.read_bytes()
        except (OSError, ValueError):
            return None

    raw = read(boards.HASHES_PATH, MAX_HASHES_BYTES)
    try:
        saved = json.loads(raw.decode("utf-8")) if raw is not None else {}
    except (UnicodeDecodeError, ValueError, RecursionError):
        saved = {}
    if not isinstance(saved, dict):
        return frozenset()
    found = set()
    for name, record in records.items():
        key = f"{record['folder']}/{record['file']}"
        data = read(boards.LOTE_DIR / record["folder"] / record["file"], MAX_HASHED_PIECE_BYTES)
        if data is not None and saved.get(key) == hashlib.sha256(data).hexdigest():
            found.add(name)
    return frozenset(found)


class Pen:
    """Desenho suavizado sobre uma peça, em coordenadas do canvas (máscaras 0..1 do tamanho da peça)."""

    SUPERSAMPLE = 4

    def __init__(self, record: dict, shape: tuple[int, int]) -> None:
        self.ox, self.oy = record["offset"]
        self.height, self.width = shape

    def _points(self, points) -> np.ndarray:
        local = np.array(points, np.float64) - (self.ox, self.oy)
        return np.round(local * self.SUPERSAMPLE * 16).astype(np.int32)   # 4 bits de fração

    def _empty(self) -> np.ndarray:
        return np.zeros((self.height * self.SUPERSAMPLE, self.width * self.SUPERSAMPLE), np.uint8)

    def _reduce(self, big: np.ndarray) -> np.ndarray:
        return cv2.resize(big, (self.width, self.height), interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0

    def polygon(self, points) -> np.ndarray:
        big = self._empty()
        cv2.fillPoly(big, [self._points(points)], 255, lineType=cv2.LINE_8, shift=4)
        return self._reduce(big)

    def ellipse(self, center, rx: float, ry: float, angle: float = 0.0) -> np.ndarray:
        turn = np.linspace(0.0, 2.0 * math.pi, 96, endpoint=False)
        cos, sin = math.cos(math.radians(angle)), math.sin(math.radians(angle))
        x, y = rx * np.cos(turn), ry * np.sin(turn)
        return self.polygon(np.stack([center[0] + x * cos - y * sin, center[1] + x * sin + y * cos], axis=1))

    def stroke(self, points, width: float, tip: float = 0.35) -> np.ndarray:
        """Pincelada: grossa no meio e afinada nas pontas ('tip' = fração da largura nas pontas)."""
        curve = np.array(points, np.float64)
        big = self._empty()
        profile = tip + (1.0 - tip) * np.sin(np.pi * np.linspace(0.0, 1.0, len(curve)))
        radii = width * profile / 2.0
        for i in range(len(curve) - 1):
            a, b = curve[i], curve[i + 1]
            direction = b - a
            length = math.hypot(direction[0], direction[1])
            if length < 1e-6:
                continue
            n = np.array([-direction[1], direction[0]]) / length
            quad = [a + n * radii[i], b + n * radii[i + 1], b - n * radii[i + 1], a - n * radii[i]]
            cv2.fillConvexPoly(big, self._points(quad), 255, lineType=cv2.LINE_8, shift=4)
        for centre, r in zip(curve, radii):
            cv2.circle(big, tuple(int(v) for v in self._points([centre])[0]),
                       int(round(r * self.SUPERSAMPLE * 16)), 255, -1, lineType=cv2.LINE_8, shift=4)
        return self._reduce(big)


def curve(p0, p1, p2, steps: int = 40) -> np.ndarray:
    """Bézier quadrática (canvas)."""
    t = np.linspace(0.0, 1.0, steps)[:, None]
    p0, p1, p2 = (np.array(p, np.float64) for p in (p0, p1, p2))
    return (1 - t) ** 2 * p0 + 2 * (1 - t) * t * p1 + t ** 2 * p2


def paint(rgb: np.ndarray, mask: np.ndarray, colour, opacity: float = 1.0) -> None:
    """Pinta 'colour' sobre o RGB (float32) com a máscara; o alfa da peça não muda."""
    weight = (mask * opacity)[:, :, None]
    rgb *= 1.0 - weight
    rgb += np.array(colour, np.float32) * weight


def soften(mask: np.ndarray, sigma: float) -> np.ndarray:
    return cv2.GaussianBlur(mask, (0, 0), sigma)


def luminance_of(rgb: np.ndarray) -> np.ndarray:
    return rgb @ np.array([0.299, 0.587, 0.114], np.float32)


def average_of(rgb: np.ndarray, known: np.ndarray, sigma: float) -> np.ndarray:
    """Cor média local só dos pixels conhecidos (convolução normalizada)."""
    weight = known.astype(np.float32)
    total = cv2.GaussianBlur(rgb * weight[:, :, None], (0, 0), sigma)
    return total / np.maximum(cv2.GaussianBlur(weight, (0, 0), sigma), 1e-4)[:, :, None]


def brush_grain(shape: tuple[int, int], seed: int) -> np.ndarray:
    """Pinceladas de semente fixa (determinísticas): manchas largas em poucos tons, como no resto da arte, e um fio."""
    random = np.random.default_rng(seed)
    patches = cv2.GaussianBlur(random.standard_normal(shape).astype(np.float32), (0, 0), sigmaX=7.0, sigmaY=17.0)
    patches /= max(float(patches.std()), 1e-6)
    tones = np.clip((patches - 0.55) * 3.0, 0.0, 1.0) * 7.0 - np.clip((-patches - 0.6) * 3.0, 0.0, 1.0) * 6.0
    streaks = cv2.GaussianBlur(random.standard_normal(shape).astype(np.float32), (0, 0), sigmaX=1.4, sigmaY=8.0)
    return tones + streaks / max(float(streaks.std()), 1e-6) * 1.4


def assemble(rgb: np.ndarray, alpha: np.ndarray) -> np.ndarray:
    return np.dstack([np.clip(rgb, 0, 255), np.clip(alpha, 0, 255)]).round().astype(np.uint8)


def paint_backpack(rgba: np.ndarray, record: dict) -> np.ndarray:
    """
    O lado que o braço e a alça escondiam era cor chapada com manchas do preenchimento: tom suave tirado do entorno,
    textura de pincel, luz e sombra, costura pespontada, vincos, e a borda de baixo alisada.
    """
    pen = Pen(record, rgba.shape[:2])
    rgb = rgba[:, :, :3].astype(np.float32)
    alpha = rgba[:, :, 3].astype(np.float32)
    luma = luminance_of(rgb)

    area = pen.polygon([(628, 1012), (668, 996), (712, 1006), (752, 1040), (750, 1110), (744, 1270), (727, 1400),
                        (694, 1496), (668, 1536), (620, 1530), (568, 1480), (548, 1390), (536, 1250), (552, 1150),
                        (598, 1075)])
    # traços pequenos e soltos são sobra do preenchimento; contorno e linhas compridas ficam
    dark = ((luma < 62) & (alpha > 60)).astype(np.uint8)
    count, labels, stats, _ = cv2.connectedComponentsWithStats(dark, connectivity=8)
    keep = np.zeros(count, bool)
    keep[1:] = stats[1:, cv2.CC_STAT_AREA] >= 900
    ink = keep[labels]
    ink_near = cv2.dilate(ink.astype(np.uint8), cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5))).astype(bool)

    inside = soften(area, 7.0) * (~ink_near) * (alpha > 0)
    flat = average_of(rgb, (alpha > 250) & (luma > 62) & (luma < 135) & ~ink_near, 26.0)
    base = flat.copy()

    height, width = alpha.shape
    yy, xx = np.mgrid[0:height, 0:width].astype(np.float32)
    cx, cy = xx + pen.ox, yy + pen.oy
    # volume: sombra do lado direito (atrás do colete) e embaixo, luz numa faixa à esquerda
    edge = np.interp(cy, [1000, 1100, 1250, 1390, 1500, 1540], [742, 742, 735, 718, 678, 660])
    shade = smoothstep((cx - (edge - 74.0)) / 26.0) * 0.17 + smoothstep((cy - 1455.0) / 60.0) * 0.12
    base *= (1.0 - shade)[:, :, None]
    paint(base, soften(pen.stroke(curve((650, 1085), (612, 1190), (606, 1330)), 40.0, 0.2), 8.0), (158, 112, 66), 0.55)
    paint(base, soften(pen.stroke(curve((622, 1150), (604, 1220), (603, 1300)), 13.0, 0.1), 2.5), (176, 130, 78), 0.55)
    base += brush_grain(alpha.shape, 7)[:, :, None]

    rgb = rgb * (1.0 - inside[:, :, None]) + base * inside[:, :, None]

    body = (alpha > 250).astype(np.float32) * (~ink)
    seam = curve((716, 1048), (726, 1300), (660, 1514), 80)
    paint(rgb, pen.stroke(seam, 7.0, 0.3) * body, (52, 29, 17), 0.95)
    # pesponto claro ao lado da costura
    for start in range(3, 74, 7):
        paint(rgb, pen.stroke(seam[start:start + 4] - (11.0, 1.0), 4.5, 0.7) * body, (176, 134, 86), 0.8)
    for stroke, thickness in (
        (curve((694, 1070), (678, 1110), (668, 1156)), 8.0),
        (curve((676, 1062), (660, 1096), (652, 1124)), 5.0),
        (curve((566, 1318), (596, 1352), (640, 1362)), 6.0),
        (curve((690, 1372), (662, 1412), (622, 1424)), 6.0),
        (curve((604, 1452), (632, 1478), (640, 1510)), 6.0),
    ):
        paint(rgb, pen.stroke(stroke, thickness, 0.12) * body, (58, 32, 18), 0.82)

    # borda de baixo serrilhada: alisa só o alfa dessa faixa
    smooth = smoothstep((soften(alpha / 255.0, 3.0) - 0.5) * 3.0 + 0.5) * 255.0
    band = smoothstep((cy - 1478.0) / 14.0)
    grown = (alpha < 8) & (smooth * band >= 8)
    rgb[grown] = OUTLINE
    alpha = alpha * (1.0 - band) + smooth * band
    return assemble(rgb, alpha)


def paint_armhole(rgb: np.ndarray, rgba: np.ndarray, pen: Pen) -> None:
    """Cava sob a manga direita: o avesso do colete ganha sombra, costura e textura no lugar da cor chapada."""
    hole = pen.polygon([(668, 1052), (688, 1040), (712, 1056), (728, 1096), (736, 1160), (736, 1220), (724, 1262),
                        (706, 1296), (682, 1326), (668, 1318), (660, 1240), (658, 1140)])
    luma = luminance_of(rgb)
    red, green = rgb[:, :, 0], rgb[:, :, 1]
    olive = (green > red * 0.96) & (luma > 45) & (rgba[:, :, 3] > 250)
    # o pontinho salmão e a mancha do preenchimento ficam dentro da cava; o contorno e a alça não são tocados
    smudge = pen.ellipse((718, 1230), 24, 34) > 0.5
    target = (hole > 0.5) & (olive | (smudge & (luma > 62) & (red < 215))) & (rgba[:, :, 3] > 250)
    strap = cv2.dilate(((red > green * 1.12) & (luma > 70) & ~smudge).astype(np.uint8), np.ones((3, 3), np.uint8))
    target &= strap == 0
    mask = soften(target.astype(np.float32), 0.8) * (luma > 40)

    height, width = luma.shape
    yy, xx = np.mgrid[0:height, 0:width].astype(np.float32)
    cx, cy = xx + pen.ox, yy + pen.oy
    base = np.zeros_like(rgb)
    base[:] = (94, 105, 49)
    base *= (1.0 - 0.3 * smoothstep((1150.0 - cy) / 100.0) - 0.16 * smoothstep((cx - 696.0) / 34.0))[:, :, None]
    paint(base, soften(pen.stroke(curve((676, 1120), (668, 1215), (680, 1300)), 24.0, 0.3), 5.0), (122, 138, 66), 0.6)
    paint(base, soften(pen.stroke(curve((708, 1060), (738, 1160), (716, 1262)), 30.0, 0.5), 4.0), (50, 58, 27), 0.7)
    base += brush_grain(luma.shape, 11)[:, :, None] * 0.7

    rgb[:] = rgb * (1.0 - mask[:, :, None]) + base * mask[:, :, None]
    seam = curve((688, 1060), (662, 1170), (680, 1308), 60)
    paint(rgb, pen.stroke(seam, 5.5, 0.3) * mask, (40, 44, 20), 0.95)
    for start in range(4, 54, 7):
        paint(rgb, pen.stroke(seam[start:start + 4] + (10.0, 0.0), 3.5, 0.7) * mask, (146, 160, 86), 0.75)


def on_canvas(rgba: np.ndarray, record: dict, matrix=None) -> np.ndarray:
    """Alfa da peça no canvas inteiro, opcionalmente levado pela hat_matrix (canvas -> canvas)."""
    ox, oy = record["offset"]
    out = cv2.warpAffine(rgba[:, :, 3], np.float32([[1, 0, ox], [0, 1, oy]]), (CANVAS_WIDTH, CANVAS_HEIGHT))
    if matrix is not None:
        out = cv2.warpAffine(out, np.float32(matrix), (CANVAS_WIDTH, CANVAS_HEIGHT))
    return out


def paint_torso(rgba: np.ndarray, record: dict) -> np.ndarray:
    """Só a cava: o ombro e a gola sob o queixo continuam pedindo pintura à mão (o derivado ficava em farrapos)."""
    pen = Pen(record, rgba.shape[:2])
    rgb = rgba[:, :, :3].astype(np.float32)
    paint_armhole(rgb, rgba, pen)
    return assemble(rgb, rgba[:, :, 3].astype(np.float32))


def smooth_hair(records: dict[str, dict], pieces: dict[str, np.ndarray], name: str) -> np.ndarray:
    """
    Cúpula em zigue-zague inventada no alto da cabeça: contorno arredondado, mechas e sem a divisa da aba. Só muda o que
    o chapéu cobre naquela cabeça, então nada do que aparece em repouso é alterado.
    """
    rgba, record = pieces[name], records[name]
    hat = piece("hat_straw")
    cover = on_canvas(pieces[hat], records[hat], record.get("hat_matrix")) > 250
    cover = cv2.erode(cover.astype(np.uint8), np.ones((9, 9), np.uint8))
    ox, oy = record["offset"]
    height, width = rgba.shape[:2]
    cover = cv2.warpAffine(cover, np.float32([[1, 0, -ox], [0, 1, -oy]]), (width, height), flags=cv2.INTER_NEAREST) > 0
    # só o alto da cabeça e o cabelo escuro (a divisa da aba desce pela esquerda): testa, orelha e rosto ficam
    rows = np.arange(height)[:, None] + oy
    tilt = math.tan(math.radians(record.get("rotation_vs_neutral_deg", 0.0)))
    cols = np.arange(width)[None, :] + ox
    level = rows - (cols - 896) * tilt
    dark = luminance_of(rgba[:, :, :3].astype(np.float32)) < 75
    zone = cover & ((level < 520) | (dark & (level < 640)))

    solid = (rgba[:, :, 3] > 128).astype(np.float32)
    padded = cv2.copyMakeBorder(solid, 96, 96, 96, 96, cv2.BORDER_CONSTANT)
    rounded = cv2.GaussianBlur(padded, (0, 0), 30.0)[96:-96, 96:-96]
    shape = smoothstep((rounded - 0.46) * 14.0 + 0.5)
    distance = cv2.distanceTransform((shape > 0.5).astype(np.uint8), cv2.DIST_L2, 5)

    rgb = rgba[:, :, :3].astype(np.float32)
    depth = cv2.distanceTransform((rgba[:, :, 3] > 250).astype(np.uint8), cv2.DIST_L2, 5)
    luma = luminance_of(rgb)
    hair = (depth > 18) & (luma > 18) & (luma < 75)
    if not hair.any() or not zone.any():
        return rgba
    colour = np.median(rgb[hair & zone] if (hair & zone).any() else rgb[hair], axis=0)
    new = np.zeros_like(rgb)
    new[:] = colour
    pen = Pen(record, rgba.shape[:2])
    crown = (896, 560)
    for index, angle in enumerate(range(-158, -14, 12)):
        a, bend = math.radians(angle), math.radians(angle + 9)
        start = (crown[0] + 150 * math.cos(a) + 40, crown[1] + 150 * math.sin(a))
        middle = (crown[0] + 270 * math.cos(bend) + 40, crown[1] + 250 * math.sin(bend))
        end = (crown[0] + 345 * math.cos(a) + 40, crown[1] + 320 * math.sin(a))
        paint(new, pen.stroke(curve(start, middle, end), 15.0 if index % 2 else 10.0, 0.1), (84, 50, 34), 0.85)
    ink = np.clip(13.0 - distance, 0.0, 1.0)[:, :, None]
    new = new * (1.0 - ink) + np.array(OUTLINE, np.float32) * ink

    blend = (soften(zone.astype(np.float32), 3.0) * zone)[:, :, None]
    out = premultiply(rgba) * (1.0 - blend)
    alpha = shape * 255.0
    out += np.dstack([new * alpha[:, :, None] / 255.0, alpha]).astype(np.float32) * blend
    return to_straight_u8(out)


def fill_ear_gap(records: dict[str, dict], pieces: dict[str, np.ndarray], name: str) -> np.ndarray:
    """Com o chapéu girado sobrava uma frestinha de fundo junto à orelha: entra contorno atrás da cabeça."""
    rgba, record = pieces[name], records[name]
    hat = piece("hat_straw")
    union = np.maximum(on_canvas(rgba, record), on_canvas(pieces[hat], records[hat], record["hat_matrix"]))
    x0, y0, x1, y1 = 420, 700, 560, 920
    window = (union[y0 - 40:y1 + 40, x0 - 40:x1 + 40] > 128).astype(np.uint8)
    closed = cv2.morphologyEx(window, cv2.MORPH_CLOSE, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (37, 37)))
    gap = cv2.dilate(((closed > 0) & (window == 0)).astype(np.uint8), np.ones((5, 5), np.uint8))[40:-40, 40:-40]
    behind = np.zeros((CANVAS_HEIGHT, CANVAS_WIDTH, 4), np.float32)
    behind[y0:y1, x0:x1] = soften(gap.astype(np.float32), 0.8)[:, :, None] * np.array((*OUTLINE, 255), np.float32)
    ox, oy = record["offset"]
    height, width = rgba.shape[:2]
    under = cv2.warpAffine(behind, np.float32([[1, 0, -ox], [0, 1, -oy]]), (width, height), flags=cv2.INTER_NEAREST)
    top = premultiply(rgba)
    return to_straight_u8(top + under * (1.0 - top[:, :, 3:4] / 255.0))


def paint_eyelids(rgba: np.ndarray, record: dict) -> np.ndarray:
    """Pálpebra com volume: brilho no alto, sombra junto aos cílios e o traço mais cheio no meio."""
    pen = Pen(record, rgba.shape[:2])
    rgb = rgba[:, :, :3].astype(np.float32)
    skin = ((rgba[:, :, 3] > 0) & (luminance_of(rgb) > 80)).astype(np.float32)
    for light, shade, lash, low in (
        (curve((808, 668), (852, 650), (900, 668)), curve((790, 708), (851, 750), (916, 706)),
         curve((774, 710), (851, 778), (932, 706)), curve((804, 764), (852, 786), (900, 762))),
        (curve((1080, 664), (1108, 647), (1138, 662)), curve((1068, 702), (1110, 728), (1150, 697)),
         curve((1056, 703), (1110, 752), (1163, 696)), curve((1078, 744), (1110, 758), (1140, 740))),
    ):
        paint(rgb, soften(pen.stroke(shade, 20.0, 0.2), 5.0) * skin, (146, 74, 48), 0.55)
        paint(rgb, soften(pen.stroke(light, 13.0, 0.2), 4.0) * skin, (222, 150, 100), 0.6)
        paint(rgb, soften(pen.stroke(low, 7.0, 0.2), 2.0) * skin, (214, 142, 96), 0.45)
        paint(rgb, pen.stroke(lash, 19.0, 0.3) * (rgba[:, :, 3] > 0), OUTLINE)
    return assemble(rgb, rgba[:, :, 3].astype(np.float32))


def bare_skin(rgba: np.ndarray, record: dict, centre, rx: float, ry: float) -> np.ndarray:
    """Retalho da boca sem o desenho antigo: pele refeita dentro da elipse (RGB float32)."""
    pen = Pen(record, rgba.shape[:2])
    hole = (pen.ellipse(centre, rx, ry) > 0.5).astype(np.uint8) * 255
    # o RGB transparente é preto: sem a sangria, o preenchimento puxaria preto da borda do retalho
    bled = voronoi_bleed(rgba.copy())
    return cv2.inpaint(np.ascontiguousarray(bled[:, :, :3]), hole, 9, cv2.INPAINT_TELEA).astype(np.float32)


def paint_o(rgba: np.ndarray, record: dict, centre: tuple[float, float], size: float, teeth: bool) -> np.ndarray:
    """
    Boca redonda no traço da boca aberta (contorno, fundo em dois tons, língua e sombra do lábio) sobre o retalho do
    "O" limpo. 'size' 1 é o "O" cheio; o bico em "U" é o mesmo desenho menor e sem dentes.
    """
    pen = Pen(record, rgba.shape[:2])
    rgb = bare_skin(rgba, record, (950, 914), 76, 88)
    opaque = (rgba[:, :, 3] > 0).astype(np.float32)
    cx, cy = centre

    def oval(dx: float, dy: float, rx: float, ry: float, angle: float = -7.0) -> np.ndarray:
        return pen.ellipse((cx + dx * size, cy + dy * size), rx * size, ry * size, angle)

    def line(p0, p1, p2, width: float) -> np.ndarray:
        return pen.stroke(curve(*[(cx + x * size, cy + y * size) for x, y in (p0, p1, p2)]), width, 0.2)

    paint(rgb, soften(oval(0, 3, 61, 71), 5.0), (150, 74, 50), 0.45)        # volume dos lábios
    ink = 11.0 / size                                                        # o traço não afina no bico
    paint(rgb, oval(0, 0, 41 + ink, 50 + ink), OUTLINE)
    inner = oval(0, 1, 41, 50)
    paint(rgb, inner, (84, 33, 31))
    paint(rgb, soften(oval(7, 7, 27, 34), 4.0) * inner, (112, 45, 40), 0.9)
    paint(rgb, oval(2, 50, 41, 30) * inner, (92, 30, 28))
    tongue = oval(3, 52, 37, 26) * inner
    paint(rgb, tongue, (203, 98, 90))
    paint(rgb, soften(oval(-7, 40, 17, 8, -14.0), 1.5) * tongue, (226, 134, 118))
    paint(rgb, line((3, 34), (6, 42), (5, 52), 4.0) * tongue, (170, 72, 66), 0.8)
    if teeth:
        paint(rgb, oval(-5, -50, 47, 26) * inner, (196, 176, 178))
        paint(rgb, oval(-5, -53, 46, 24) * inner, (248, 241, 230))
    paint(rgb, line((-16, 76), (5, 84), (26, 71), 7.0) * opaque, (146, 72, 48), 0.9)
    paint(rgb, soften(line((-15, 65), (3, 70), (22, 61), 6.0), 2.0) * opaque, (216, 142, 98), 0.7)
    return assemble(rgb, rgba[:, :, 3].astype(np.float32))


def derive(records: dict[str, dict], pieces: dict[str, np.ndarray]) -> None:
    """Aplica os retoques nas peças ainda geradas e monta as peças derivadas (tudo em memória)."""
    intact = intact_pieces(records)
    original, source_records = dict(pieces), dict(records)

    if piece("backpack") in intact:
        pieces[piece("backpack")] = paint_backpack(original[piece("backpack")], records[piece("backpack")])
    if piece("torso_vest") in intact:
        pieces[piece("torso_vest")] = paint_torso(original[piece("torso_vest")], records[piece("torso_vest")])
    if piece("eyelid__closed") in intact:
        lids = piece("eyelid__closed")
        pieces[lids] = paint_eyelids(original[lids], records[lids])

    # o "U" usa a pele do retalho do "O" (o do biquinho traz a boca ondulada): os dois precisam estar como gerados
    round_o, pursed = piece("mouth_round_o"), piece("mouth_pursed")
    if pursed in intact and round_o in intact:
        pieces[pursed] = paint_o(original[round_o], records[round_o], (963, 902), 0.6, teeth=False)
        records[pursed] = dict(records[pursed], offset=records[round_o]["offset"])
    if round_o in intact:
        pieces[round_o] = paint_o(original[round_o], records[round_o], (950, 905), 1.0, teeth=True)

    for name in (piece(p) for p in HEADS.values()):
        if name in intact:
            pieces[name] = smooth_hair(records, original, name)
            if "hat_matrix" in records[name]:
                pieces[name] = fill_ear_gap(records, pieces, name)

    for name, (source,) in DERIVED_PIECES.items():
        pieces[name] = original[source]
        records[name] = dict(source_records[source], file=name + ".png")


def load_pieces() -> tuple[dict[str, dict], dict[str, np.ndarray]]:
    """Registros e peças em RGBA direto; peças redimensionadas pelo artista voltam à tela original só em memória."""
    if not boards.META_PATH.is_file():
        raise RigBuildError(
            f"registros das peças ausentes: {display_path(boards.META_PATH)}. "
            "A arte do Lote 3 é necessária; sem ela use --from-masters.")
    records = boards.load_records()
    images, _ = boards.load_images(records)
    pieces = {name: np.array(image.convert("RGBA"), dtype=np.uint8) for name, image in images.items()}
    for side in ("l", "r"):
        name = piece(f"arm_{side}_fore")
        pieces[name] = close_elbow(pieces[name], records[name], side)
    derive(records, pieces)
    return records, pieces


def render_region(region: Region, records: dict[str, dict], pieces: dict[str, np.ndarray],
                  margin: int = 0) -> np.ndarray:
    """Compõe as peças da região (pré-multiplicadas, float32) no retângulo do canvas, com a rotação das mãos."""
    x, y, w, h = region.rect
    x, y, w, h = x - margin, y - margin, w + 2 * margin, h + 2 * margin
    out = np.zeros((h, w, 4), np.float32)
    for name in region.sources:
        record = records[name]
        src = premultiply(pieces[name])
        ox, oy = record["offset"]
        if region.rotate is None:
            layer = np.zeros_like(out)
            sx0, sy0 = max(x - ox, 0), max(y - oy, 0)
            sx1, sy1 = min(x + w - ox, src.shape[1]), min(y + h - oy, src.shape[0])
            if sx1 > sx0 and sy1 > sy0:
                layer[oy + sy0 - y:oy + sy1 - y, ox + sx0 - x:ox + sx1 - x] = src[sy0:sy1, sx0:sx1]
        else:
            holder = records[piece("hand_" + region.rotate)]
            cx, cy = holder["pivot_canvas"]
            matrix = cv2.getRotationMatrix2D((float(cx - x), float(cy - y)), -hand_rotation(region.rotate), 1.0)
            matrix[:, 2] += matrix[:, :2] @ np.array([ox - x, oy - y], dtype=np.float64)
            layer = cv2.warpAffine(src, matrix, (w, h), flags=cv2.INTER_CUBIC, borderMode=cv2.BORDER_CONSTANT)
            np.clip(layer[:, :, 3], 0.0, 255.0, out=layer[:, :, 3])
            np.clip(layer[:, :, :3], 0.0, layer[:, :, 3:4], out=layer[:, :, :3])
        out = layer + out * (1.0 - layer[:, :, 3:4] / 255.0)
    return out


def master_size(region: Region) -> tuple[int, int]:
    return region.rect[2] // 2, region.rect[3] // 2


def render_masters(records: dict[str, dict], pieces: dict[str, np.ndarray]) -> tuple[dict[str, np.ndarray], list[str]]:
    masters: dict[str, np.ndarray] = {}
    problems: list[str] = []
    for region in REGIONS:
        # confere com folga que o retângulo não corta a arte
        margin = 48
        padded = render_region(region, records, pieces, margin)
        ring = padded[:, :, 3].copy()
        ring[margin:-margin, margin:-margin] = 0.0
        if ring.max() > 16.0:
            problems.append(f"região {region.id}: o retângulo {region.rect} corta a arte (alfa {ring.max():.0f} fora).")
        inner = padded[margin:-margin, margin:-margin]
        small = lanczos_resize(inner, master_size(region))
        masters[region.id] = voronoi_bleed(to_straight_u8(small))
    return masters, problems


def read_masters(out_art: Path) -> dict[str, np.ndarray]:
    masters: dict[str, np.ndarray] = {}
    for region in REGIONS:
        path = out_art / region.file
        if not path.is_file():
            raise RigBuildError(f"master ausente: {display_path(path)} (rode sem --from-masters para recriá-lo).")
        with Image.open(path) as im:
            if im.size != master_size(region):
                raise RigBuildError(f"master {display_path(path)} tem {im.size[0]}x{im.size[1]} px; "
                                    f"esperado {master_size(region)[0]}x{master_size(region)[1]}.")
            masters[region.id] = np.array(im.convert("RGBA"), dtype=np.uint8)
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


# ───────────────────────────── Malhas ─────────────────────────────


def bind_of(canvas: tuple[float, float]) -> tuple[float, float]:
    return (canvas[0] - GROUND_PIVOT[0]) * UNITS_PER_PX, (canvas[1] - GROUND_PIVOT[1]) * UNITS_PER_PX


def grid_mesh(mesh_id: str, region_id: str, us: list[float], vs: list[float], weight_at) -> dict:
    """Grade row-major sobre o retângulo da região; triângulos [i0,i1,i2, i1,i3,i2]."""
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


def quad_mesh(mesh_id: str, region: str, bone: str) -> dict:
    index = BONE_INDEX[bone]
    return grid_mesh(mesh_id, region_id(region), [0.0, 1.0], [0.0, 1.0], lambda r, c: [[index, 1.0]])


def build_meshes() -> list[dict]:
    torso, hips = BONE_INDEX["torso"], BONE_INDEX["hips"]
    thirds = [0.0, 1.0 / 3.0, 2.0 / 3.0, 1.0]
    # a barra do tronco fica no quadril: a respiração estica o colete em vez de descolá-lo da bermuda
    torso_rows = [((torso, 1.0),), ((torso, 1.0),), ((torso, 0.5), (hips, 0.5)), ((hips, 1.0),)]
    meshes = [
        quad_mesh("arm_l_upper", "arm_l_upper", "arm_l_upper"),
        quad_mesh("arm_l_fore", "arm_l_fore", "arm_l_fore"),
        quad_mesh("arm_r_upper", "arm_r_upper", "arm_r_upper"),
        quad_mesh("arm_r_fore", "arm_r_fore", "arm_r_fore"),
        quad_mesh("backpack", "backpack", "backpack"),
        quad_mesh("leg_l_shin", "leg_l_shin", "leg_l_shin"),
        quad_mesh("boot_l", "boot_l", "boot_l"),
        quad_mesh("leg_r_shin", "leg_r_shin", "leg_r_shin"),
        quad_mesh("boot_r", "boot_r", "boot_r"),
        quad_mesh("hips", "hips_shorts", "hips"),
        quad_mesh("leg_l_thigh", "leg_l_thigh", "leg_l_thigh"),
        quad_mesh("leg_r_thigh", "leg_r_thigh", "leg_r_thigh"),
        quad_mesh("neck", "neck", "neck"),
        quad_mesh("neck_bleed", "head_neck_bleed", "torso"),
        grid_mesh("torso", region_id("torso_vest"), thirds, thirds, lambda r, c: influences(*torso_rows[r])),
        quad_mesh("torso_q", "torso_vest", "torso"),
        quad_mesh("head", "head_base__closed", "head"),
        quad_mesh("mouth", "mouth_closed_smile", "head"),
        quad_mesh("eyes", "eyes_neutral", "head"),
        quad_mesh("hat", "hat_straw", "hat"),
        quad_mesh("hand_l", "hand_l", "hand_l"),
        quad_mesh("hand_r", "hand_r", "hand_r"),
        quad_mesh("prop_compass", "prop_compass", "hand_l"),
        quad_mesh("prop_magnifier", "prop_magnifying_glass", "hand_l"),
        quad_mesh("prop_map", "prop_map", "torso"),
    ]
    return meshes


def build_rig() -> dict:
    return {
        "schemaVersion": 1,
        "rigId": RIG_ID,
        "driver": "poses",
        "atlasContext": ATLAS_CONTEXT,
        "boneCount": len(BONES),
        "artSpace": {"canvasWidth": CANVAS_WIDTH, "canvasHeight": CANVAS_HEIGHT, "groundPivot": list(GROUND_PIVOT),
                     "unitsPerCanvasPx": UNITS_PER_PX},
        "bones": [{"id": bone_id, "parent": parent, "bind": [number(v) for v in bind_of(position)]}
                  for bone_id, parent, position in BONES],
        "roles": ROLES,
        "motion": MOTION,
        "ik": {"point": point_ik()},
        "lipSync": LIP_SYNC,
        "blink": BLINK,
        "poses": poses_block(),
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
    if chosen.get("head") in rig["blink"]["whenHead"]:
        chosen[rig["blink"]["slot"]] = rig["blink"]["attachment"]
    lip_slot = rig["lipSync"]["slot"]
    if str(chosen.get(lip_slot, "")).startswith("lip"):
        chosen[lip_slot] = rig["lipSync"]["levels"][-1]["attachment"]

    total = 0
    for slot_id, name in chosen.items():
        attachment = slots[slot_id][name]
        lite = tier == "LOW" or (tier == "MEDIUM" and slot_id != "torso")
        mesh = attachment.get("liteMesh", attachment["mesh"]) if lite else attachment["mesh"]
        total += counts[mesh]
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

    used_regions = set()
    for slot in rig["slots"]:
        for name, attachment in slot["attachments"].items():
            used_regions.add(attachment["region"])
            for key in ("mesh", "liteMesh"):
                if key in attachment and attachment[key] not in mesh_ids:
                    problems.append(f"slot {slot['id']}/{name}: malha inexistente {attachment[key]}.")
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
    sources = []
    for region in REGIONS:
        entries = []
        for name in (source for used in region.sources for source in DERIVED_PIECES.get(used, (used,))):
            path = boards.LOTE_DIR / records[name]["folder"] / records[name]["file"]
            raw = path.read_bytes()
            entries.append({"path": display_path(path), "sha256": hashlib.sha256(raw).hexdigest(), **c2pa_info(raw)})
        sources.append({
            "region": region.id,
            "sources": entries,
            "produced_by": display_path(out_art / region.file),
            "output_sha256": sha256(out_art / region.file),
            "output_size": list(master_size(region)),
            **({"manual_retouch": MANUAL_RETOUCH[region.id]} if region.id in MANUAL_RETOUCH else {}),
        })
    return {
        "schema_version": 1,
        "rig": RIG_ID,
        "notes": (
            "Arte própria do projeto produzida com IA generativa e recortada em peças (ver c2pa_digital_source_types "
            "das poses originais em lote3_provenance.json). Os masters abaixo são derivados determinísticos das peças."
        ),
        "regions": sources,
    }


# ───────────────────────────── CLI ─────────────────────────────


def check_hat_adjusts(records: dict[str, dict]) -> list[str]:
    problems = []
    for name, expected in HEAD_ADJUSTS.items():
        measured = hat_adjust(HEADS[name], records)
        if (abs(measured["rotationDeg"] - expected["rotationDeg"]) > 0.05
                or any(abs(a - b) > 0.05 for a, b in zip(measured["offset"], expected["offset"]))):
            problems.append(f"cabeça {name}: a hat_matrix do extrator mudou ({measured}); atualize HEAD_ADJUSTS.")
    return problems


def build(args: argparse.Namespace) -> None:
    scales = parse_scales(args.scales)
    rig = build_rig()
    job = build_job()
    problems = self_check(rig, job)

    records = None
    if args.from_masters:
        masters = read_masters(args.out_art)
    else:
        records, pieces = load_pieces()
        problems += check_hat_adjusts(records)
        masters, clipping = render_masters(records, pieces)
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
    parser = argparse.ArgumentParser(description="Gera o rig texturizado do Lucas (masters, rig, job e exportações).")
    parser.add_argument("--out-art", type=Path, default=DEFAULT_OUT_ART, help="masters e lucas.rig.json")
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
