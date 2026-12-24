#!/usr/bin/env python3
"""
WBS 0.5.2 — Gerador do rig 2D texturizado da Bia (Lote 3B): masters por região, bia.rig.json, job do atlas,
exportações e proveniência. Mesmo contrato do rig do Lucas (build_lucas_rig.py).

Entrada (somente leitura; o retoque é sempre feito nestas peças, nunca nos masters):
  assets/art/_inbox_raw/lote3b_bia_tico_krita_review/01_bia_rig_pecas_modulares/
  assets/art/_inbox_raw/lote3b_bia_tico_krita_review/02_bia_cabecas_e_expressoes/
  assets/art/_inbox_raw/lote3b_bia_tico_krita_review/03_bia_maos_e_aderecos/
  (registros em 00_GUIAS_E_PROJETOS_KRITA/lote3b_bia_pieces.json)

Saídas (determinísticas: mesmas entradas => mesmos bytes):
  1. assets/art/characters/bia/rig/<região>.png   masters versionados localmente, 1 px = 2 px do canvas idle_alt
  2. assets/art/characters/bia/rig/bia.rig.json   ossos, papéis, IK, lip-sync, poses, slots, estados, clipes e malhas
  3. art/jobs/bia_rig.job.json                    job do AlphaKids.AtlasPacker (contexto bia_rig)
  4. art/export_bia_rig/<e>x/<id>@<e>x.png        exportações (alfa direto, RGB=0 onde A=0, sem bleed)
  5. art/manifest/bia_rig_provenance.json         SHA-256 das peças e dos masters, com a origem C2PA das poses

Uso (na raiz do repositório):
  python tools/art_pipeline/build_bia_rig.py
  python tools/art_pipeline/build_bia_rig.py --from-masters    (refaz 2 a 4 a partir dos masters, sem _inbox_raw)

Coordenadas: canvas = px da pose chr_bia_pose_idle_alt (1728x2304, x para a direita, y para baixo); unidade =
(canvas - pivô do chão (856, 2222)) / 8, o espaço de "bind" das malhas e ossos (Bia olhando para a direita).

Retoques derivados feitos aqui, em memória, sem tocar no kit. Os que redesenham uma peça (antebraço esquerdo, braço
esquerdo, caderno, mochila, cabeça de susto, pálpebra, boca em O e franja das mãos) só valem enquanto o PNG ainda é o
que o extrator gravou (lote3b_bia_hashes_gerados.json): peça repintada no Krita entra como o artista deixou.
Os desenhos que o kit não tem (mão apontando, mão direita aberta, caderno na mão direita) são montados a partir das
peças. Peças que ainda pedem pintura manual estão em MANUAL_RETOUCH.

Visual: um coque e sem óculos. chr_bia_glasses fica como camada opcional que nenhum estado mostra (DEC-11 em aberto).
"""
from __future__ import annotations

import argparse
import hashlib
import io
import json
import math
import re
import sys
from dataclasses import dataclass
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw

import extract_lote3_boards as base
import extract_lote3b_bia as kit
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
DEFAULT_OUT_ART = REPO_ROOT / "assets" / "art" / "characters" / "bia" / "rig"
DEFAULT_EXPORT = REPO_ROOT / "art" / "export_bia_rig"
DEFAULT_JOB = REPO_ROOT / "art" / "jobs" / "bia_rig.job.json"
DEFAULT_PROVENANCE = REPO_ROOT / "art" / "manifest" / "bia_rig_provenance.json"
DEFAULT_SCALES = "0.5,1,1.5,2"
RIG_FILE_NAME = "bia.rig.json"
ATLAS_CONTEXT = "bia_rig"
RIG_ID = "bia_textured"

# Limites de leitura do kit (CWE-400)
MAX_JSON_BYTES = 1024 * 1024
MAX_PIECE_BYTES = 8 * 1024 * 1024
MAX_POSE_BYTES = 32 * 1024 * 1024
MAX_PIECE_SIDE = 4096

# ───────────────────────────── Espaço do canvas e do rig ─────────────────────────────

CANVAS_WIDTH, CANVAS_HEIGHT = kit.W, kit.H
GROUND_PIVOT = (856, 2222)
UNITS_PER_PX = 0.125          # 1 unidade lógica = 8 px do canvas
MASTER_PX_PER_UNIT = 4        # master = canvas / 2

MAX_RIG_VERTICES = 220        # TexturedMeshRig2D.MaxRigVerticesIsoBudget
MAX_DRAWING_SIDE = 2048       # ToonAtlasLimits.MaxLogicalDrawingSize
# Vértices visíveis por perfil: LOW = 1 quad por peça; MÉDIO deforma o tronco; ALTO deforma também o coque
TIER_VERTEX_BUDGET = {"LOW": 96, "MEDIUM": 112, "HIGH": 112}

JOINTS = kit.JOINTS

PREFIX = "chr_bia_"


def piece(name: str) -> str:
    return PREFIX + name


def region_id(name: str) -> str:
    """ID da região no atlas (o contrato de atlas não aceita "__"); a peça de origem mantém o nome."""
    return piece(name).replace("__", "_")


# ───────────────────────────── Regiões ─────────────────────────────


@dataclass(frozen=True)
class Region:
    """Região do atlas = retângulo fixo do canvas (x, y, w, h) com a peça já alinhada; UVs são frações puras."""

    id: str
    source: str                              # nome da peça (sem o prefixo)
    rect: tuple[int, int, int, int]
    pivot_canvas: tuple[float, float]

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


# Famílias que dividem um retângulo (e portanto uma malha)
HEAD_RECT = (608, 224, 512, 528)
MOUTH_RECT = (832, 592, 208, 144)
EYES_RECT = (752, 384, 320, 240)
HAND_L_RECT = (992, 1248, 304, 320)
HAND_R_RECT = (496, 1248, 272, 320)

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
    "open_small": "mouth_open_small",
    "open_wide": "mouth_open_wide",
    "laugh": "mouth_laugh",
    "round_o": "mouth_round_o",
    "pursed": "mouth_pursed",
}
EYES = {
    "neutral": "eyes_neutral",
    "speaking": "eyes_speaking",
    "victory": "eyes_victory",
    "gentle_doubt": "eyes_gentle_doubt",
    "encouraging": "eyes_encouraging",
    "startled": "eyes_startled",
}
# "default" são só os dedos que ficam na frente do caderno: nunca aparece sem ele
HANDS_L = {
    "default": "hand_l",
    "point": "hand_point_l",
    "open": "hand_open_l",
    "spread": "hand_spread_l",
    "thumbsup": "hand_thumbsup_l",
    "relaxed": "hand_relaxed_l",
}
HANDS_R = {"default": "hand_r", "fist": "hand_fist_r", "spread": "hand_spread_r"}


def _single(name: str, rect: tuple[int, int, int, int], pivot: tuple[float, float]) -> Region:
    return Region(region_id(name), name, rect, pivot)


def _regions() -> tuple[Region, ...]:
    regions = [
        _single("arm_l_upper", (944, 768, 192, 368), JOINTS["shoulder_l"]),
        _single("arm_l_fore", (1008, 1008, 176, 384), JOINTS["elbow_l"]),
        _single("arm_r_upper", (576, 752, 208, 400), JOINTS["shoulder_r"]),
        _single("arm_r_fore", (576, 1040, 160, 336), JOINTS["elbow_r"]),
        _single("backpack", (496, 720, 304, 544), JOINTS["backpack"]),
        _single("leg_l_shin", (848, 1616, 224, 496), JOINTS["knee_l"]),
        _single("sneaker_l", (864, 1984, 336, 240), JOINTS["ankle_l"]),
        _single("leg_r_shin", (640, 1616, 240, 496), JOINTS["knee_r"]),
        _single("sneaker_r", (640, 2016, 208, 240), JOINTS["ankle_r"]),
        _single("hips_overalls", (640, 1072, 448, 368), JOINTS["root"]),
        _single("leg_l_thigh", (848, 1232, 240, 576), JOINTS["hip_l"]),
        _single("leg_r_thigh", (640, 1216, 272, 592), JOINTS["hip_r"]),
        _single("neck", (752, 576, 192, 304), JOINTS["neck"]),
        _single("torso_overalls", (672, 720, 400, 464), JOINTS["waist"]),
        _single("hair_puff", (400, 80, 480, 624), JOINTS["hair_tie"]),
        _single("pencil", (576, 384, 224, 224), JOINTS["ear"]),
        _single("glasses", (672, 416, 432, 208), JOINTS["eyes"]),
        _single("eyelid__closed", EYES_RECT, JOINTS["eyes"]),
        _single("prop_seed_notebook", (944, 1104, 320, 352), JOINTS["wrist_l"]),
        _single("prop_seed_notebook_r", (448, 1344, 336, 352), JOINTS["wrist_r"]),
    ]
    regions += [_single(p, HEAD_RECT, JOINTS["head"]) for p in HEADS.values()]
    regions += [_single(p, MOUTH_RECT, (933, 645)) for p in MOUTHS.values()]
    regions += [_single(p, EYES_RECT, JOINTS["eyes"]) for p in EYES.values()]
    regions += [_single(p, HAND_L_RECT, JOINTS["wrist_l"]) for p in HANDS_L.values()]
    regions += [_single(p, HAND_R_RECT, JOINTS["wrist_r"]) for p in HANDS_R.values()]
    return tuple(sorted(regions, key=lambda r: r.id))


REGIONS = _regions()
REGION_BY_ID = {r.id: r for r in REGIONS}

# Peças que ainda pedem pintura manual no Krita (o gerador usa o preenchimento atual ou o retoque derivado)
MANUAL_RETOUCH = {
    region_id("arm_l_fore"): "antebraço atrás do caderno redesenhado como tubo em dois tons: repintar no traço da arte",
    region_id("arm_l_upper"): "pele sob a manga redesenhada: conferir sombra e junção com a manga",
    region_id("arm_r_upper"): "pele sob a manga redesenhada: conferir sombra e junção com a manga",
    region_id("arm_r_fore"): "antebraço redesenhado (o recorte tinha contorno falhado): conferir a sombra",
    region_id("prop_seed_notebook"): "capa, lombada, emblema e folhinhas redesenhados: conferir no traço da arte",
    region_id("prop_seed_notebook_r"): "cópia do caderno para a mão direita: desenhar a mão segurando",
    region_id("backpack"): "volume, bolso e zíper acrescentados sobre o preenchimento chapado",
    region_id("hand_point_l"): "mão apontando montada (punho direito espelhado + dedo da mão aberta): desenhar no Krita",
    region_id("hand_spread_r"): "mão esquerda aberta espelhada (a luz fica do lado trocado)",
    region_id("hand_relaxed_l"): "mão direita espelhada (a luz fica do lado trocado)",
    region_id("head_startled"): "boca em O sintetizada: conferir o conjunto",
    region_id("eyelid__closed"): "pálpebra fechada sintetizada: conferir cílios",
    region_id("mouth_round_o"): "boca em O sintetizada: repintar no traço da arte",
    region_id("mouth_pursed"): "boca de dúvida (sorriso torto): redesenhar em biquinho",
    region_id("hair_puff"): "lado do coque escondido pela cabeça é chapado",
    region_id("torso_overalls"): "lateral sob o braço direito é chapada",
}

# ───────────────────────────── Esqueleto ─────────────────────────────

# (id, pai, posição no canvas)
BONES: tuple[tuple[str, int, tuple[float, float]], ...] = (
    ("root", -1, GROUND_PIVOT),
    ("hips", 0, JOINTS["root"]),
    ("torso", 1, JOINTS["waist"]),
    ("neck", 2, JOINTS["neck"]),
    ("head", 3, JOINTS["head"]),
    ("hair_puff", 4, JOINTS["hair_tie"]),
    ("backpack", 2, JOINTS["backpack"]),
    ("arm_l_upper", 2, JOINTS["shoulder_l"]),
    ("arm_l_fore", 7, JOINTS["elbow_l"]),
    ("hand_l", 8, JOINTS["wrist_l"]),
    ("arm_r_upper", 2, JOINTS["shoulder_r"]),
    ("arm_r_fore", 10, JOINTS["elbow_r"]),
    ("hand_r", 11, JOINTS["wrist_r"]),
    ("leg_l_thigh", 1, JOINTS["hip_l"]),
    ("leg_l_shin", 13, JOINTS["knee_l"]),
    ("sneaker_l", 14, JOINTS["ankle_l"]),
    ("leg_r_thigh", 1, JOINTS["hip_r"]),
    ("leg_r_shin", 16, JOINTS["knee_r"]),
    ("sneaker_r", 17, JOINTS["ankle_r"]),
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
    "Speaking": {"l": (58.0, 8.0)},
    "Encouraging": {"l": (52.0, -5.0)},
    "Victory": {"l": (-8.0, -68.0), "r": (188.0, 250.0)},
    "GentleDoubt": {"l": (62.0, -12.0)},
    "ComicStartle": {"l": (22.0, -48.0), "r": (162.0, 236.0)},
}
# Coque: giro (graus) em cada expressão; a troca passa pela mola de inercialização do rig
PUFF_POSES = {"Speaking": 2.0, "Encouraging": -3.0, "Victory": -8.0, "GentleDoubt": 4.0, "ComicStartle": 9.0}


def wrap_degrees(angle: float) -> float:
    return (angle + 180.0) % 360.0 - 180.0


def poses_block() -> dict[str, dict[str, float]]:
    """Rotações locais (graus) que levam os braços aos ângulos de ARM_POSES, mais o balanço do coque."""
    block: dict[str, dict[str, float]] = {}
    for expression, arms in ARM_POSES.items():
        entries: dict[str, float] = {}
        for side, (upper, fore) in arms.items():
            turn_upper = wrap_degrees(upper - BIND_UPPER[side])
            turn_fore = wrap_degrees(fore - BIND_FORE[side] - turn_upper)
            entries[f"arm_{side}_upper"] = number(turn_upper, 2)
            entries[f"arm_{side}_fore"] = number(turn_fore, 2)
        entries["hair_puff"] = PUFF_POSES[expression]
        block[expression] = entries
    return block


# ───────────────────────────── Direção das mãos ─────────────────────────────

POINT_FINGER_DEG = -30.0  # direção do indicador montado, antes de girar para o antebraço
MIRRORED_SPREAD_AXIS = -117.2  # 180 - axis_deg da hand_spread_l
POINT_TIP = (260.0, 40.0)  # ponta do indicador na peça espelhada do punho (px)
FIST_WRIST = (93.0, 197.0)  # punho na peça espelhada do punho (px)
POINT_TIP_LENGTH = round(math.hypot(POINT_TIP[0] - FIST_WRIST[0], POINT_TIP[1] - FIST_WRIST[1]) * UNITS_PER_PX, 1)


# ───────────────────────────── Slots, estados e clipes ─────────────────────────────


def _attachment(mesh: str, region: str, lite: str | None = None) -> dict:
    entry: dict = {"mesh": mesh}
    if lite is not None:
        entry["liteMesh"] = lite
    entry["region"] = region
    return entry


def slots_block() -> list[dict]:
    def quad(slot: str, order: int, region: str, mesh: str) -> dict:
        return {"id": slot, "order": order, "attachments": {"default": _attachment(mesh, region_id(region))}}

    def family(slot: str, order: int, mesh: str, names: dict[str, str]) -> dict:
        return {"id": slot, "order": order,
                "attachments": {name: _attachment(mesh, region_id(source)) for name, source in names.items()}}

    return [
        quad("arm_l_upper", 10, "arm_l_upper", "arm_l_upper"),
        quad("arm_l_fore", 20, "arm_l_fore", "arm_l_fore"),
        {"id": "prop", "order": 29, "attachments": {
            "notebook": _attachment("prop_notebook", region_id("prop_seed_notebook"))}},
        family("hand_l", 30, "hand_l", HANDS_L),
        quad("backpack", 40, "backpack", "backpack"),
        quad("leg_l_shin", 50, "leg_l_shin", "leg_l_shin"),
        quad("sneaker_l", 60, "sneaker_l", "sneaker_l"),
        quad("leg_r_shin", 70, "leg_r_shin", "leg_r_shin"),
        quad("sneaker_r", 80, "sneaker_r", "sneaker_r"),
        quad("leg_l_thigh", 85, "leg_l_thigh", "leg_l_thigh"),
        quad("leg_r_thigh", 88, "leg_r_thigh", "leg_r_thigh"),
        quad("hips", 90, "hips_overalls", "hips"),
        quad("neck", 120, "neck", "neck"),
        {"id": "torso", "order": 130,
         "attachments": {"default": _attachment("torso", region_id("torso_overalls"), lite="torso_q")}},
        # o runtime trata o slot "hat" como adereço da cabeça no enquadramento dos retratos: na Bia é o coque
        {"id": "hat", "order": 195,
         "attachments": {"default": _attachment("hair_puff", region_id("hair_puff"), lite="hair_puff_q")}},
        family("head", 200, "head", HEADS),
        family("mouth", 201, "mouth", MOUTHS),
        family("eyes", 202, "eyes", EYES),
        {"id": "eyelid", "order": 203, "attachments": {"closed": _attachment("eyes", region_id("eyelid__closed"))}},
        quad("pencil", 210, "pencil", "pencil"),
        # camada opcional (DEC-11): nenhum estado a mostra
        {"id": "glasses", "order": 215, "attachments": {"on": _attachment("glasses", region_id("glasses"))}},
        quad("arm_r_upper", 220, "arm_r_upper", "arm_r_upper"),
        quad("arm_r_fore", 230, "arm_r_fore", "arm_r_fore"),
        {"id": "prop_r", "order": 239, "attachments": {
            "notebook": _attachment("prop_notebook_r", region_id("prop_seed_notebook_r"))}},
        family("hand_r", 240, "hand_r", HANDS_R),
    ]


_BODY = {
    slot: "default"
    for slot in ("arm_l_upper", "arm_l_fore", "backpack", "leg_l_shin", "sneaker_l", "leg_r_shin", "sneaker_r",
                 "leg_l_thigh", "leg_r_thigh", "hips", "neck", "torso", "hat", "pencil", "arm_r_upper", "arm_r_fore")
}


def state(head: str, hand_l: str = "default", hand_r: str = "default", **extra: str) -> dict[str, str]:
    return {**_BODY, "head": head, "hand_l": hand_l, "hand_r": hand_r, **extra}


# "lip" = boca pela sincronia labial ("lip:<anexo>" troca o desenho do silêncio).
# Com a mão esquerda livre (falar, incentivar), o Caderno-Semente passa para a direita.
STATES: dict[str, dict[str, str]] = {
    "Neutral": state("neutral", mouth="lip", prop="notebook"),
    "Speaking": state("neutral", hand_l="open", mouth="lip", prop_r="notebook"),
    "Encouraging": state("neutral", hand_l="point", eyes="encouraging", mouth="lip", prop_r="notebook"),
    "Victory": state("victory", hand_r="fist", prop="notebook"),
    "GentleDoubt": state("neutral", eyes="gentle_doubt", mouth="lip:pursed", prop="notebook"),
    "ComicStartle": state("startled", hand_r="spread", prop="notebook"),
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
    # o coque soma a própria respiração à do tronco: com a malha de pesos, as pontas cedem e a amarração fica
    "breath": ["torso", "hair_puff"],
    "breathLite": ["torso"],
    "breathScale": 2.2,
    "hopScale": 5.33,
    "chestLeanGain": 0.6,
    "headTiltGain": 0.7,
    "gesture": {"arm_l_fore": 7.0, "hair_puff": 2.5},
    "gestureFrequency": 7.5,
}
ROLES = {"root": "root", "pelvis": "hips", "chest": "torso", "head": "head"}
HIT_SLOTS = ["torso", "head", "hips", "backpack", "hat", "leg_l_thigh", "leg_r_thigh", "sneaker_l", "sneaker_r"]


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
        "tipLength": POINT_TIP_LENGTH,
    }


# ───────────────────────────── Camadas em memória ─────────────────────────────


@dataclass(frozen=True)
class Layer:
    """Desenho pré-multiplicado (float32, 0..255) colocado no canvas pelo canto superior esquerdo."""

    pixels: np.ndarray
    x: int
    y: int


def over(*layers: Layer) -> Layer:
    """Compõe as camadas do fundo para a frente na caixa que as contém."""
    x0 = min(l.x for l in layers)
    y0 = min(l.y for l in layers)
    x1 = max(l.x + l.pixels.shape[1] for l in layers)
    y1 = max(l.y + l.pixels.shape[0] for l in layers)
    out = np.zeros((y1 - y0, x1 - x0, 4), np.float32)
    for l in layers:
        h, w = l.pixels.shape[:2]
        view = out[l.y - y0:l.y - y0 + h, l.x - x0:l.x - x0 + w]
        view[...] = l.pixels + view * (1.0 - l.pixels[:, :, 3:4] / 255.0)
    return Layer(out, x0, y0)


def transform(layer: Layer, matrix: np.ndarray) -> Layer:
    """Aplica uma matriz 2x3 (canvas -> canvas), numa caixa que comporta o resultado inteiro."""
    h, w = layer.pixels.shape[:2]
    corners = np.array([[layer.x, layer.y], [layer.x + w, layer.y], [layer.x, layer.y + h],
                        [layer.x + w, layer.y + h]], np.float64)
    moved = corners @ matrix[:, :2].T + matrix[:, 2]
    x0, y0 = (int(math.floor(v)) - 2 for v in moved.min(axis=0))
    x1, y1 = (int(math.ceil(v)) + 2 for v in moved.max(axis=0))
    local = matrix.copy()
    local[:, 2] += matrix[:, :2] @ np.array([layer.x, layer.y], np.float64) - np.array([x0, y0], np.float64)
    out = cv2.warpAffine(layer.pixels, local, (x1 - x0, y1 - y0), flags=cv2.INTER_CUBIC,
                         borderMode=cv2.BORDER_CONSTANT)
    np.clip(out[:, :, 3], 0.0, 255.0, out=out[:, :, 3])
    np.clip(out[:, :, :3], 0.0, out[:, :, 3:4], out=out[:, :, :3])
    return Layer(out, x0, y0)


def turn(layer: Layer, center: tuple[float, float], degrees: float) -> Layer:
    """Giro em torno de um ponto do canvas (graus, positivo = horário na tela)."""
    matrix = cv2.getRotationMatrix2D((float(center[0]), float(center[1])), -degrees, 1.0)
    return transform(layer, matrix)


def mirror(layer: Layer, axis_x: float) -> Layer:
    width = layer.pixels.shape[1]
    return Layer(layer.pixels[:, ::-1].copy(), int(round(2 * axis_x - layer.x - width)), layer.y)


class Sheet:
    """Desenho vetorial sobreamostrado numa caixa do canvas; as coordenadas passadas são do canvas."""

    SS = 4

    def __init__(self, box: tuple[int, int, int, int]) -> None:
        self.x0, self.y0 = box[0], box[1]
        self.size = (box[2] - box[0], box[3] - box[1])
        self.image = Image.new("RGBA", (self.size[0] * self.SS, self.size[1] * self.SS), (0, 0, 0, 0))
        self.draw = ImageDraw.Draw(self.image)

    def point(self, p) -> tuple[float, float]:
        return (p[0] - self.x0) * self.SS, (p[1] - self.y0) * self.SS

    def polygon(self, points, fill) -> None:
        self.draw.polygon([self.point(p) for p in points], fill=fill)

    def disc(self, center, radius, fill) -> None:
        cx, cy = self.point(center)
        r = radius * self.SS
        self.draw.ellipse([cx - r, cy - r, cx + r, cy + r], fill=fill)

    def ellipse(self, center, rx, ry, fill) -> None:
        cx, cy = self.point(center)
        self.draw.ellipse([cx - rx * self.SS, cy - ry * self.SS, cx + rx * self.SS, cy + ry * self.SS], fill=fill)

    def stroke(self, points, width, fill, closed: bool = False) -> None:
        path = list(points) + ([points[0]] if closed else [])
        self.draw.line([self.point(p) for p in path], fill=fill, width=int(round(width * self.SS)), joint="curve")
        for p in (path[0], path[-1]):
            self.disc(p, width / 2.0, fill)

    def layer(self) -> Layer:
        small = self.image.resize(self.size, Image.Resampling.LANCZOS)
        return Layer(premultiply(np.array(small, dtype=np.uint8)), self.x0, self.y0)


def bezier(p0, p1, p2, steps: int = 24) -> list[tuple[float, float]]:
    out = []
    for i in range(steps + 1):
        t = i / steps
        out.append(tuple((1 - t) ** 2 * p0[k] + 2 * (1 - t) * t * p1[k] + t * t * p2[k] for k in (0, 1)))
    return out


def straight(layer: Layer) -> np.ndarray:
    return to_straight_u8(layer.pixels).astype(np.float32)


def sample(layer: Layer, predicate) -> tuple[int, int, int]:
    """Cor mediana (RGB direto) dos pixels opacos que satisfazem o predicado sobre (r, g, b)."""
    rgba = straight(layer)
    r, g, b = rgba[:, :, 0], rgba[:, :, 1], rgba[:, :, 2]
    mask = (rgba[:, :, 3] > 250) & predicate(r, g, b)
    if not mask.any():
        raise RigBuildError("não encontrei a cor de referência numa peça (o desenho mudou muito).")
    return tuple(int(v) for v in np.median(rgba[:, :, :3][mask], axis=0))


def scaled_color(color, factor: float, alpha: int = 255) -> tuple[int, int, int, int]:
    return (*(int(min(255, max(0, round(c * factor)))) for c in color), alpha)


# ───────────────────────────── Leitura protegida do kit ─────────────────────────────

FOLDERS = (kit.PARTS_FOLDER, kit.HEADS_FOLDER, kit.EXTRAS_FOLDER)
PIECE_FILE_RE = re.compile(r"chr_bia_[a-z0-9_]+\.png")


def safe_path(root: Path, *parts: str, limit: int) -> Path:
    """Caminho dentro da raiz esperada (CWE-22), arquivo comum e de tamanho limitado (CWE-400)."""
    candidate = root.joinpath(*parts)
    resolved = candidate.resolve()
    if candidate.is_symlink() or not resolved.is_relative_to(root.resolve()):
        raise RigBuildError(f"caminho fora da pasta do kit: {'/'.join(parts)}")
    if not resolved.is_file():
        raise RigBuildError(f"arquivo ausente: {display_path(candidate)}. A arte do Lote 3B é necessária; sem ela use "
                            "--from-masters.")
    if resolved.stat().st_size > limit:
        raise RigBuildError(f"arquivo acima do limite de {limit} bytes: {display_path(candidate)}")
    return resolved


def open_bounded(path: Path, raw: bytes) -> Image.Image:
    """Abre o PNG já lido, conferindo as dimensões antes de decodificar."""
    image = Image.open(io.BytesIO(raw), formats=("PNG",))
    if not (1 <= image.width <= MAX_PIECE_SIDE and 1 <= image.height <= MAX_PIECE_SIDE):
        raise RigBuildError(f"dimensões fora do limite em {display_path(path)}: {image.width}x{image.height}")
    return image


def read_json(path: Path) -> dict:
    checked = safe_path(kit.LOTE_DIR, *path.relative_to(kit.LOTE_DIR).parts, limit=MAX_JSON_BYTES)
    return json.loads(checked.read_text(encoding="utf-8"))


class Kit:
    """Peças do Lote 3B como camadas no canvas, com o registro do que ainda é o desenho gerado pelo extrator."""

    def __init__(self) -> None:
        records = read_json(kit.META_PATH)["pieces"]
        self.records = {record["file"][:-4]: record for record in records}
        generated = read_json(kit.HASHES_PATH) if kit.HASHES_PATH.is_file() else {}
        self.layers: dict[str, Layer] = {}
        self.intact: dict[str, bool] = {}
        self.digests: dict[str, str] = {}
        self.paths: dict[str, Path] = {}
        for name, record in sorted(self.records.items()):
            if record["folder"] not in FOLDERS or not PIECE_FILE_RE.fullmatch(record["file"]):
                raise RigBuildError(f"registro inválido no kit: {record['folder']}/{record['file']}")
            (ox, oy), (width, height) = record["offset"], record["size"]
            if not (-512 <= ox <= CANVAS_WIDTH and -512 <= oy <= CANVAS_HEIGHT
                    and 1 <= width <= MAX_PIECE_SIDE and 1 <= height <= MAX_PIECE_SIDE):
                raise RigBuildError(f"posição ou tamanho fora dos limites em {record['file']}")
            path = safe_path(kit.LOTE_DIR, record["folder"], record["file"], limit=MAX_PIECE_BYTES)
            raw = path.read_bytes()
            image = open_bounded(path, raw).convert("RGBA")
            if list(image.size) != [width, height]:
                image, how = base.reframe(image, record["size"], None)  # só em memória; o PNG não muda
                print(f"aviso: {record['file']} mudou de tamanho; reenquadrada ({how}).")
            self.layers[name] = Layer(premultiply(np.array(image, dtype=np.uint8)), int(ox), int(oy))
            digest = hashlib.sha256(raw).hexdigest()
            self.digests[name] = digest
            self.paths[name] = path
            self.intact[name] = generated.get(f"{record['folder']}/{record['file']}") == digest

    def get(self, name: str) -> Layer:
        key = piece(name)
        if key not in self.layers:
            raise RigBuildError(f"o registro do kit não tem a peça {key}")
        return self.layers[key]

    def is_generated(self, name: str) -> bool:
        return self.intact[piece(name)]


# ───────────────────────────── Retoques derivados ─────────────────────────────


def defringe(layer: Layer, line: tuple[int, int, int]) -> Layer:
    """Franja amarela do macacão que sobrou no contorno das mãos vira traço."""
    rgba = straight(layer)
    r, g, b = rgba[:, :, 0], rgba[:, :, 1], rgba[:, :, 2]
    fringe = (rgba[:, :, 3] > 0) & (r > 40) & (g > 0.61 * r) & (b < 0.45 * r)
    rgba[:, :, :3][fringe] = line
    return Layer(premultiply(rgba.round().clip(0, 255).astype(np.uint8)), layer.x, layer.y)


def tube(box, a, b, ra: float, rb: float, fill, shade, line, line_width: float, outline_from: float) -> Layer:
    """
    Membro em dois tons entre as juntas a e b. O contorno só começa 'outline_from' px depois de a: na junta de cima
    quem desenha o contorno é a peça pai, e o cotovelo não aparece riscado.
    """
    ax, ay = a
    dx, dy = b[0] - ax, b[1] - ay
    length = math.hypot(dx, dy)
    ux, uy = dx / length, dy / length
    nx, ny = uy, -ux  # para o lado direito da tela num membro que desce

    def at(along: float, across: float) -> tuple[float, float]:
        return ax + ux * along + nx * across, ay + uy * along + ny * across

    def radius(along: float) -> float:
        return ra + (rb - ra) * along / length

    sheet = Sheet(box)
    start = max(outline_from, 0.0)
    outer = [at(start, radius(start) + line_width), at(length, rb + line_width),
             at(length, -rb - line_width), at(start, -radius(start) - line_width)]
    sheet.polygon(outer, (*line, 255))
    sheet.disc(b, rb + line_width, (*line, 255))
    sheet.polygon([at(0, ra), at(length, rb), at(length, -rb), at(0, -ra)], (*fill, 255))
    sheet.disc(a, ra, (*fill, 255))
    sheet.disc(b, rb, (*fill, 255))
    # sombra do lado de dentro (virado para o tronco)
    sheet.polygon([at(0, -ra), at(38, -ra * 0.32), at(length, -rb * 0.3), at(length, -rb)], (*shade, 255))
    return sheet.layer()


def limb_colors(pieces: Kit) -> tuple[tuple[int, int, int], tuple[int, int, int], tuple[int, int, int]]:
    source = pieces.get("arm_r_fore")
    skin = sample(source, lambda r, g, b: (r > 110) & (g < 0.62 * r) & (b < 0.5 * r))
    line = sample(source, lambda r, g, b: (r < 45) & (g < 35) & (b < 35))
    shade = scaled_color(skin, 0.8)[:3]
    return skin, shade, line


def redraw_forearm(pieces: Kit, side: str) -> Layer:
    """
    Antebraço novo, do cotovelo ao punho: o esquerdo fica atrás do caderno e não existe em pose nenhuma; o direito saiu
    da pose com o contorno falhado, que aparecia serrilhado com o braço levantado.
    """
    skin, shade, line = limb_colors(pieces)
    elbow, wrist = JOINTS[f"elbow_{side}"], JOINTS[f"wrist_{side}"]
    x, y, w, h = REGION_BY_ID[region_id(f"arm_{side}_fore")].rect
    return tube((x, y, x + w, y + h), elbow, wrist, 41.0, 31.0, skin, shade, line, 11.0, 4.0)


# Barra de cada manga no canvas (x, y): abaixo dela a pele do braço é redesenhada
SLEEVE_HEMS = {
    "l": ((985.0, 996.0, 1040.0, 1085.0), (984.0, 983.0, 984.0, 964.0)),
    "r": ((590.0, 606.0, 672.0, 737.0, 752.0), (957.0, 958.0, 975.0, 1001.0, 1003.0)),
}
UPPER_ARM_SKIN = {"l": ((1050, 950), 33.0, 37.0), "r": ((672, 955), 39.0, 38.0)}  # início, raio inicial e no cotovelo


def redraw_upper_arm(pieces: Kit, side: str) -> Layer:
    """Sob a manga, a pele tinha emenda e contorno falhado: braço novo, com a manga original por cima."""
    skin, shade, line = limb_colors(pieces)
    sleeve = pieces.get(f"arm_{side}_upper")
    h, w = sleeve.pixels.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    hem_x, hem_y = SLEEVE_HEMS[side]
    hem = np.interp(xx + sleeve.x, hem_x, hem_y)
    keep = np.clip(hem - (yy + sleeve.y) + 0.5, 0.0, 1.0)
    cut = Layer(sleeve.pixels * keep[:, :, None], sleeve.x, sleeve.y)

    start, start_radius, elbow_radius = UPPER_ARM_SKIN[side]
    x, y, width, height = REGION_BY_ID[region_id(f"arm_{side}_upper")].rect
    box = (x, y, x + width, y + height)
    arm = tube(box, start, JOINTS[f"elbow_{side}"], start_radius, elbow_radius, skin, shade, line, 11.0, 0.0)
    # sombra que a manga projeta na pele
    band = Sheet(box)
    edge = list(zip(hem_x, hem_y))
    band.polygon(edge + [(px, py + 24.0) for px, py in reversed(edge)], (*scaled_color(skin, 0.74)[:3], 255))
    cast = band.layer()
    lum = straight(arm)[:, :, :3] @ np.array([0.299, 0.587, 0.114], np.float32)
    cover = cast.pixels[:, :, 3:4] / 255.0 * ((arm.pixels[:, :, 3] > 250) & (lum > 55)).astype(np.float32)[:, :, None]
    shaded = Layer(np.dstack([arm.pixels[:, :, :3] * (1.0 - cover) + cast.pixels[:, :, :3] * cover,
                              arm.pixels[:, :, 3]]).astype(np.float32), arm.x, arm.y)
    return over(shaded, cut)


# Capa do caderno (canto superior esquerdo, superior direito, inferior direito, inferior esquerdo) no canvas
COVER = ((958.0, 1173.0), (1165.0, 1118.0), (1215.0, 1363.0), (1003.0, 1436.0))


def cover_point(u: float, v: float) -> tuple[float, float]:
    tl, tr, br, bl = COVER
    top = (tl[0] + (tr[0] - tl[0]) * u, tl[1] + (tr[1] - tl[1]) * u)
    bottom = (bl[0] + (br[0] - bl[0]) * u, bl[1] + (br[1] - bl[1]) * u)
    return top[0] + (bottom[0] - top[0]) * v, top[1] + (bottom[1] - top[1]) * v


def draw_leaf(sheet: Sheet, center, length: float, width: float, angle: float, fill, line) -> None:
    rad = math.radians(angle)
    ux, uy = math.cos(rad), math.sin(rad)
    nx, ny = -uy, ux
    tip_a = (center[0] - ux * length / 2, center[1] - uy * length / 2)
    tip_b = (center[0] + ux * length / 2, center[1] + uy * length / 2)
    side_a = (center[0] + nx * width, center[1] + ny * width)
    side_b = (center[0] - nx * width, center[1] - ny * width)
    shape = bezier(tip_a, side_a, tip_b, 12) + bezier(tip_b, side_b, tip_a, 12)[1:]
    sheet.polygon(shape, fill)
    sheet.stroke(shape, 4.0, line, closed=True)
    sheet.stroke([tip_a, (center[0] + ux * length * 0.2, center[1] + uy * length * 0.2)], 2.5, line)


def redraw_notebook(pieces: Kit) -> Layer:
    """Capa, lombada, emblema e folhinhas inteiros sobre a peça; o miolo e a contracapa originais ficam."""
    source = pieces.get("prop_seed_notebook")
    cover = sample(source, lambda r, g, b: (g > 110) & (g < 150) & (r > 75) & (r < 115) & (g > r))
    bright = sample(source, lambda r, g, b: (g > 190) & (r > 130) & (b < 130))
    line = sample(source, lambda r, g, b: (g < 50) & (r < 45) & (b < 40))
    dark = (*line, 255)
    ink = scaled_color(cover, 0.55)
    sheet = Sheet((936, 1096, 1256, 1456))

    def quad(u0, v0, u1, v1, fill) -> None:
        sheet.polygon([cover_point(u0, v0), cover_point(u1, v0), cover_point(u1, v1), cover_point(u0, v1)], fill)

    quad(0.0, 0.0, 1.0, 1.0, (*cover, 255))
    # luz em dois tons, como no resto da arte
    sheet.polygon([cover_point(0.0, 0.0), cover_point(0.42, 0.0), cover_point(0.3, 1.0), cover_point(0.0, 1.0)],
                  scaled_color(cover, 0.86))
    quad(0.0, 0.0, 0.17, 1.0, scaled_color(cover, 0.66))
    sheet.stroke([cover_point(0.17, 0.0), cover_point(0.17, 1.0)], 6.0, dark)
    sheet.stroke([cover_point(0.055, 0.02), cover_point(0.055, 0.98)], 4.0, ink)
    sheet.stroke([cover_point(0.21, 0.065), cover_point(0.945, 0.065), cover_point(0.945, 0.93),
                  cover_point(0.21, 0.93)], 4.0, ink, closed=True)

    # emblema: a semente brotando
    center = cover_point(0.52, 0.52)
    sheet.disc(center, 56.0, scaled_color(cover, 0.5))
    sheet.disc(center, 50.0, (*bright, 255))
    sheet.disc((center[0] - 9, center[1] - 9), 33.0, scaled_color(bright, 1.08))
    sprout = scaled_color(cover, 0.72)
    sheet.stroke(bezier((center[0] - 2, center[1] + 34), (center[0] - 8, center[1] + 8),
                        (center[0] + 3, center[1] - 10)), 7.0, sprout)
    draw_leaf(sheet, (center[0] - 18, center[1] - 14), 40.0, 17.0, 215.0, sprout, ink)
    draw_leaf(sheet, (center[0] + 21, center[1] - 20), 44.0, 18.0, -35.0, sprout, ink)

    leaf = scaled_color(bright, 0.96)
    for u, v, length, width, angle in (
        (0.83, 0.13, 36.0, 15.0, -55.0),
        (0.63, 0.19, 24.0, 10.0, 35.0),
        (0.33, 0.24, 22.0, 9.0, -50.0),
        (0.80, 0.34, 34.0, 13.0, 25.0),
        (0.86, 0.78, 36.0, 15.0, 8.0),
        (0.66, 0.82, 20.0, 8.0, 62.0),
        (0.34, 0.83, 26.0, 11.0, 145.0),
        (0.54, 0.88, 18.0, 7.0, 0.0),
    ):
        draw_leaf(sheet, cover_point(u, v), length, width, angle, leaf, ink)

    sheet.stroke([cover_point(0, 0), cover_point(1, 0), cover_point(1, 1), cover_point(0, 1)], 11.0, dark, closed=True)
    return over(source, sheet.layer())


def volume_backpack(pieces: Kit) -> Layer:
    """Mochila chapada ganha sombra, aba, bolso e zíper, só por dentro do contorno original."""
    source = pieces.get("backpack")
    fill = sample(source, lambda r, g, b: (r > 100) & (g < 70) & (b > 40))
    h, w = source.pixels.shape[:2]
    box = (source.x, source.y, source.x + w, source.y + h)
    seam = scaled_color(fill, 0.42)
    deep = scaled_color(fill, 0.78)
    light = scaled_color(fill, 1.2)
    zipper = (222, 176, 120, 255)

    sheet = Sheet(box)
    sheet.polygon(bezier((792, 850), (700, 990), (720, 1140)) + [(690, 1250), (800, 1260), (800, 830)], deep)
    sheet.polygon(bezier((540, 1150), (600, 1232), (690, 1214)) + [(690, 1260), (520, 1260)], deep)
    sheet.stroke(bezier((578, 930), (560, 1000), (556, 1072)), 13.0, light)
    # aba de cima
    flap = bezier((566, 904), (628, 862), (742, 868))
    sheet.stroke([(p[0], p[1] + 9) for p in flap], 9.0, deep)
    sheet.stroke(flap, 6.0, seam)
    # bolso da frente, com a tampa e o zíper
    pocket = (bezier((548, 1042), (608, 1012), (672, 1040)) + bezier((672, 1040), (684, 1122), (660, 1172))[1:]
              + bezier((660, 1172), (610, 1196), (560, 1164))[1:] + bezier((560, 1164), (540, 1110), (548, 1042))[1:])
    sheet.polygon(pocket, scaled_color(fill, 0.93))
    sheet.stroke(pocket, 6.0, seam, closed=True)
    zip_line = bezier((558, 1062), (610, 1038), (668, 1062), 12)
    sheet.stroke(zip_line, 9.0, seam)
    for i in range(0, len(zip_line) - 1, 2):
        sheet.stroke(zip_line[i:i + 2], 3.0, zipper)
    sheet.disc((571, 1072), 8.0, zipper)
    detail = sheet.layer()

    rgba = straight(source)
    lum = rgba[:, :, :3] @ np.array([0.299, 0.587, 0.114], np.float32)
    inside = ((rgba[:, :, 3] > 250) & (lum > 40)).astype(np.uint8)
    inside = cv2.erode(inside, np.ones((5, 5), np.uint8)).astype(np.float32)[:, :, None]
    pad_y, pad_x = detail.y - source.y, detail.x - source.x
    masked = detail.pixels[-pad_y:h - pad_y, -pad_x:w - pad_x] * inside
    out = masked + source.pixels * (1.0 - masked[:, :, 3:4] / 255.0)
    # o alfa da peça não muda: a silhueta continua a mesma
    return Layer(out, source.x, source.y)


def round_o(pieces: Kit) -> Layer:
    """Boca em O: retalho de pele do kit com o O antigo apagado e um novo, com lábios, língua e dentes."""
    patch = pieces.get("mouth_round_o")
    rgba = straight(patch)
    h, w = rgba.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    hole = (((xx + patch.x - 933) / 40.0) ** 2 + ((yy + patch.y - 652) / 46.0) ** 2 <= 1.0).astype(np.uint8) * 255
    # o RGB transparente é preto: sem a sangria, o preenchimento puxaria preto da borda do retalho
    bled = voronoi_bleed(rgba.round().astype(np.uint8))
    rgb = cv2.inpaint(np.ascontiguousarray(bled[:, :, :3]), hole, 9, cv2.INPAINT_TELEA)
    clean = Layer(premultiply(np.dstack([rgb, rgba[:, :, 3].round().astype(np.uint8)])), patch.x, patch.y)

    line = sample(pieces.get("head_base__closed"), lambda r, g, b: (r < 40) & (g < 25) & (b < 25))
    sheet = Sheet((880, 596, 988, 708))
    sheet.ellipse((933, 650), 34, 37, (116, 42, 34, 255))           # lábios
    sheet.ellipse((933, 667), 25, 17, (158, 68, 54, 255))           # lábio de baixo
    sheet.ellipse((933, 648), 26, 29, (*line, 255))
    sheet.ellipse((933, 649), 20, 23, (88, 28, 32, 255))
    mouth = sheet.layer()

    inside = Sheet((880, 596, 988, 708))
    inside.ellipse((933, 667), 17, 12, (200, 92, 88, 255))          # língua
    inside.ellipse((933, 628), 19, 11, (246, 236, 228, 255))        # dentes de cima
    clip = Sheet((880, 596, 988, 708))
    clip.ellipse((933, 649), 19.5, 22.5, (255, 255, 255, 255))
    content = inside.layer()
    masked = Layer(content.pixels * (clip.layer().pixels[:, :, 3:4] / 255.0), content.x, content.y)

    shine = Sheet((880, 596, 988, 708))
    shine.stroke(bezier((916, 679), (933, 686), (950, 679)), 4.0, (196, 104, 80, 255))
    return over(clean, mouth, masked, shine.layer())


def closed_eyelid(pieces: Kit) -> Layer:
    """Volume na pálpebra do kit: sombra junto aos cílios e um brilho no alto de cada olho."""
    source = pieces.get("eyelid__closed")
    sheet = Sheet((760, 460, 1060, 590))
    for shade, light in (
        (bezier((806, 524), (845, 552), (886, 526)), bezier((826, 506), (846, 498), (868, 506))),
        (bezier((974, 520), (1000, 542), (1026, 519)), bezier((988, 504), (1000, 499), (1014, 504))),
    ):
        sheet.stroke(shade, 9.0, (112, 44, 36, 110))
        sheet.stroke(light, 7.0, (178, 100, 68, 120))
    detail = sheet.layer()
    h, w = source.pixels.shape[:2]
    canvas = Layer(np.zeros((h, w, 4), np.float32), source.x, source.y)
    placed = over(canvas, detail)
    dy, dx = source.y - placed.y, source.x - placed.x
    crop = placed.pixels[dy:dy + h, dx:dx + w]
    lum = straight(source)[:, :, :3] @ np.array([0.299, 0.587, 0.114], np.float32)
    skin = ((source.pixels[:, :, 3] > 250) & (lum > 55)).astype(np.float32)[:, :, None]  # os cílios ficam por cima
    masked = crop * skin
    return Layer(masked + source.pixels * (1.0 - masked[:, :, 3:4] / 255.0), source.x, source.y)


def point_hand(pieces: Kit) -> Layer:
    """
    Não há mão apontando no kit: punho direito espelhado (vira esquerdo, com os dedos para a direita) e, sobre o dedo
    de cima, o indicador esticado da mão aberta. O conjunto gira para o indicador seguir o antebraço em repouso.
    """
    wrist = JOINTS["wrist_l"]
    fist_record = pieces.records[piece("hand_fist_r")]
    fist = pieces.get("hand_fist_r")
    width = fist.pixels.shape[1]
    local_wrist_x = width - 1 - (fist_record["pivot_canvas"][0] - fist_record["offset"][0])
    local_wrist_y = fist_record["pivot_canvas"][1] - fist_record["offset"][1]
    origin = (int(round(wrist[0] - local_wrist_x)), int(round(wrist[1] - local_wrist_y)))
    mirrored = Layer(fist.pixels[:, ::-1].copy(), *origin)

    spread = pieces.get("hand_spread_l")
    outline = np.array([(147, 56), (163, 58), (169, 74), (162, 106), (155, 140), (152, 156), (124, 154), (126, 134),
                        (132, 106), (137, 74)], np.float64)
    h, w = spread.pixels.shape[:2]
    mask = Sheet((0, 0, w, h))
    mask.polygon([tuple(p) for p in outline], (255, 255, 255, 255))
    finger_pixels = spread.pixels * (mask.layer().pixels[:, :, 3:4] / 255.0)
    # a palma é mais clara que o punho fechado: iguala o tom sem clarear o traço
    finger_rgba = to_straight_u8(finger_pixels).astype(np.float32)
    tone_finger = sample(Layer(finger_pixels, 0, 0), lambda r, g, b: (r > 120) & (g < 0.7 * r))
    tone_fist = sample(fist, lambda r, g, b: (r > 120) & (g < 0.7 * r))
    lum = finger_rgba[:, :, :3] @ np.array([0.299, 0.587, 0.114], np.float32)
    skin = np.clip((lum - 35.0) / 40.0, 0.0, 1.0)[:, :, None]
    ratio = np.array(tone_fist, np.float32) / np.maximum(np.array(tone_finger, np.float32), 1.0)
    finger_rgba[:, :, :3] *= 1.0 + (ratio - 1.0) * skin
    finger = Layer(premultiply(finger_rgba.round().clip(0, 255).astype(np.uint8)), 0, 0)

    # base (138,150) e ponta (156,62) da peça; o dedo sai da junta de cima do punho espelhado
    base_point, tip_point = (139.0, 150.0), (156.0, 61.0)
    direction = math.degrees(math.atan2(tip_point[1] - base_point[1], tip_point[0] - base_point[0]))
    reach = math.hypot(tip_point[0] - base_point[0], tip_point[1] - base_point[1])
    target_tip = (origin[0] + POINT_TIP[0], origin[1] + POINT_TIP[1])
    rad = math.radians(POINT_FINGER_DEG)
    target_base = (target_tip[0] - math.cos(rad) * reach * 1.05, target_tip[1] - math.sin(rad) * reach * 1.05)
    rot = math.radians(POINT_FINGER_DEG - direction)
    # um pouco mais grosso que o dedo aberto, para casar com os dedos do punho
    cos, sin = math.cos(rot), math.sin(rot)
    rotation = np.array([[cos, -sin], [sin, cos]])
    axis = np.array([math.cos(math.radians(direction)), math.sin(math.radians(direction))])
    stretch = 1.22 * np.eye(2) + (1.05 - 1.22) * np.outer(axis, axis)
    matrix = np.zeros((2, 3), np.float64)
    matrix[:, :2] = rotation @ stretch
    matrix[:, 2] = np.array(target_base) - matrix[:, :2] @ np.array(base_point)
    placed = transform(finger, matrix)
    return turn(over(mirrored, placed), wrist, BIND_FORE["l"] - POINT_FINGER_DEG)


def alternative(pieces: Kit, name: str, rotation: float | None = None) -> Layer:
    """Mão alternativa girada em torno do punho para acompanhar o antebraço em repouso (e o IK)."""
    record = pieces.records[piece(name)]
    degrees = record["rotation_to_rest_deg"] if rotation is None else rotation
    return turn(pieces.get(name), tuple(record["pivot_canvas"]), degrees)


def derive(pieces: Kit) -> dict[str, Layer]:
    """Todas as peças do rig (nome sem prefixo) como camadas no canvas, com os retoques derivados."""
    out = {name.removeprefix(PREFIX): layer for name, layer in pieces.layers.items()}
    _, _, line = limb_colors(pieces)

    redraws = {
        "arm_l_fore": lambda kit_pieces: redraw_forearm(kit_pieces, "l"),
        "arm_r_fore": lambda kit_pieces: redraw_forearm(kit_pieces, "r"),
        "arm_l_upper": lambda kit_pieces: redraw_upper_arm(kit_pieces, "l"),
        "arm_r_upper": lambda kit_pieces: redraw_upper_arm(kit_pieces, "r"),
        "prop_seed_notebook": redraw_notebook,
        "backpack": volume_backpack,
        "mouth_round_o": round_o,
        "eyelid__closed": closed_eyelid,
    }
    for name, redraw in redraws.items():
        if pieces.is_generated(name):
            out[name] = redraw(pieces)
    for name in ("hand_r", "hand_relaxed_l"):
        if pieces.is_generated(name):
            out[name] = defringe(pieces.get(name), line)

    if pieces.is_generated("head_startled"):
        out["head_startled"] = over(pieces.get("head_base__closed"), pieces.get("eyes_startled"), out["mouth_round_o"])

    wrist_l, wrist_r = JOINTS["wrist_l"], JOINTS["wrist_r"]
    for name in ("hand_open_l", "hand_spread_l", "hand_thumbsup_l"):
        out[name] = alternative(pieces, name)
    record = pieces.records[piece("hand_relaxed_l")]
    out["hand_relaxed_l"] = turn(out["hand_relaxed_l"], tuple(record["pivot_canvas"]), record["rotation_to_rest_deg"])
    out["hand_point_l"] = point_hand(pieces)
    out["hand_fist_r"] = alternative(pieces, "hand_fist_r")

    # mão direita aberta: a esquerda espelhada em torno do punho e levada ao punho direito
    spread = pieces.get("hand_spread_l")
    pivot = pieces.records[piece("hand_spread_l")]["pivot_canvas"]
    flipped = mirror(spread, pivot[0])
    moved = Layer(flipped.pixels, flipped.x + wrist_r[0] - pivot[0], flipped.y + wrist_r[1] - pivot[1])
    out["hand_spread_r"] = turn(moved, wrist_r, wrap_degrees(BIND_FORE["r"] - MIRRORED_SPREAD_AXIS))

    # o mesmo caderno, pendurado pela borda de cima na mão direita
    book = turn(out["prop_seed_notebook"], wrist_l, 7.0)
    dx, dy = wrist_r[0] - wrist_l[0] - 16, wrist_r[1] - wrist_l[1] + 238
    out["prop_seed_notebook_r"] = Layer(book.pixels, book.x + dx, book.y + dy)
    return out


# ───────────────────────────── Masters, exportações e job ─────────────────────────────


def render_region(region: Region, layers: dict[str, Layer], margin: int = 0) -> np.ndarray:
    """Recorta a camada no retângulo do canvas (pré-multiplicada, float32)."""
    x, y, w, h = region.rect
    x, y, w, h = x - margin, y - margin, w + 2 * margin, h + 2 * margin
    out = np.zeros((h, w, 4), np.float32)
    layer = layers[region.source]
    src = layer.pixels
    sx0, sy0 = max(x - layer.x, 0), max(y - layer.y, 0)
    sx1, sy1 = min(x + w - layer.x, src.shape[1]), min(y + h - layer.y, src.shape[0])
    if sx1 > sx0 and sy1 > sy0:
        out[layer.y + sy0 - y:layer.y + sy1 - y, layer.x + sx0 - x:layer.x + sx1 - x] = src[sy0:sy1, sx0:sx1]
    return out


def master_size(region: Region) -> tuple[int, int]:
    return region.rect[2] // 2, region.rect[3] // 2


def render_masters(layers: dict[str, Layer]) -> tuple[dict[str, np.ndarray], list[str]]:
    masters: dict[str, np.ndarray] = {}
    problems: list[str] = []
    for region in REGIONS:
        # confere com folga que o retângulo não corta a arte
        margin = 96
        padded = render_region(region, layers, margin)
        ring = padded[:, :, 3].copy()
        ring[margin:-margin, margin:-margin] = 0.0
        if ring.max() > 16.0:
            ys, xs = np.nonzero(ring > 16.0)
            x, y = region.rect[0] - margin, region.rect[1] - margin
            problems.append(f"região {region.id}: o retângulo {region.rect} corta a arte "
                            f"(sobra em x {xs.min() + x}..{xs.max() + x}, y {ys.min() + y}..{ys.max() + y}).")
        inner = padded[margin:-margin, margin:-margin]
        if inner[:, :, 3].max() < 16.0:
            problems.append(f"região {region.id}: vazia.")
        small = lanczos_resize(inner, master_size(region))
        masters[region.id] = voronoi_bleed(to_straight_u8(small))
    return masters, problems


def read_masters(out_art: Path) -> dict[str, np.ndarray]:
    masters: dict[str, np.ndarray] = {}
    for region in REGIONS:
        path = out_art / region.file
        if not path.is_file():
            raise RigBuildError(f"master ausente: {display_path(path)} (rode sem --from-masters para recriá-lo).")
        checked = safe_path(out_art, region.file, limit=MAX_PIECE_BYTES)
        with open_bounded(checked, checked.read_bytes()) as im:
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


def grid_mesh(mesh_id: str, region: str, us: list[float], vs: list[float], weight_at) -> dict:
    """Grade row-major sobre o retângulo da região; triângulos [i0,i1,i2, i1,i3,i2]."""
    x, y, w, h = REGION_BY_ID[region].rect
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

    return {"id": mesh_id, "regionId": region, "vertices": vertices, "uvs": uvs, "triangles": triangles,
            "weights": weights}


def quad_mesh(mesh_id: str, region: str, bone: str) -> dict:
    index = BONE_INDEX[bone]
    return grid_mesh(mesh_id, region_id(region), [0.0, 1.0], [0.0, 1.0], lambda r, c: [[index, 1.0]])


# Coque: quanto de cada vértice segue o osso do coque (o resto segue a cabeça). A coluna do meio passa na amarração.
PUFF_WEIGHTS = ((1.0, 0.8, 0.3), (1.0, 0.0, 0.0), (1.0, 0.9, 0.25))


def build_meshes() -> list[dict]:
    torso, hips = BONE_INDEX["torso"], BONE_INDEX["hips"]
    head, puff = BONE_INDEX["head"], BONE_INDEX["hair_puff"]
    thirds = [0.0, 1.0 / 3.0, 2.0 / 3.0, 1.0]
    # a barra do tronco fica no quadril: a respiração estica o macacão em vez de descolá-lo do cós
    torso_rows = [((torso, 1.0),), ((torso, 1.0),), ((torso, 0.5), (hips, 0.5)), ((hips, 1.0),)]
    x, y, w, h = REGION_BY_ID[region_id("hair_puff")].rect
    tie_x, tie_y = JOINTS["hair_tie"]
    return [
        quad_mesh("arm_l_upper", "arm_l_upper", "arm_l_upper"),
        quad_mesh("arm_l_fore", "arm_l_fore", "arm_l_fore"),
        quad_mesh("arm_r_upper", "arm_r_upper", "arm_r_upper"),
        quad_mesh("arm_r_fore", "arm_r_fore", "arm_r_fore"),
        quad_mesh("backpack", "backpack", "backpack"),
        quad_mesh("leg_l_shin", "leg_l_shin", "leg_l_shin"),
        quad_mesh("sneaker_l", "sneaker_l", "sneaker_l"),
        quad_mesh("leg_r_shin", "leg_r_shin", "leg_r_shin"),
        quad_mesh("sneaker_r", "sneaker_r", "sneaker_r"),
        quad_mesh("hips", "hips_overalls", "hips"),
        quad_mesh("leg_l_thigh", "leg_l_thigh", "leg_l_thigh"),
        quad_mesh("leg_r_thigh", "leg_r_thigh", "leg_r_thigh"),
        quad_mesh("neck", "neck", "neck"),
        grid_mesh("torso", region_id("torso_overalls"), thirds, thirds, lambda r, c: influences(*torso_rows[r])),
        quad_mesh("torso_q", "torso_overalls", "torso"),
        grid_mesh("hair_puff", region_id("hair_puff"), [0.0, number((tie_x - x) / w, 5), 1.0],
                  [0.0, number((tie_y - y) / h, 5), 1.0],
                  lambda r, c: influences((puff, PUFF_WEIGHTS[r][c]), (head, 1.0 - PUFF_WEIGHTS[r][c]))),
        quad_mesh("hair_puff_q", "hair_puff", "hair_puff"),
        quad_mesh("head", "head_base__closed", "head"),
        quad_mesh("mouth", "mouth_closed_smile", "head"),
        quad_mesh("eyes", "eyes_neutral", "head"),
        quad_mesh("pencil", "pencil", "head"),
        quad_mesh("glasses", "glasses", "head"),
        quad_mesh("hand_l", "hand_l", "hand_l"),
        quad_mesh("hand_r", "hand_r", "hand_r"),
        quad_mesh("prop_notebook", "prop_seed_notebook", "hand_l"),
        quad_mesh("prop_notebook_r", "prop_seed_notebook_r", "hand_r"),
    ]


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
        if "glasses" in chosen:
            problems.append(f"estado {state_name}: os óculos ficam escondidos enquanto a DEC-11 não for decidida.")
    for clip in rig["clips"]:
        if clip["expression"] not in rig["states"]:
            problems.append(f"clipe {clip['id']}: expressão sem estado {clip['expression']}.")

    for d in job["drawings"]:
        if not (1 <= d["width"] <= MAX_DRAWING_SIDE and 1 <= d["height"] <= MAX_DRAWING_SIDE
                and 0 <= d["pivot_x"] <= d["width"] and 0 <= d["pivot_y"] <= d["height"]):
            problems.append(f"desenho {d['id']}: tamanho ou pivô fora dos limites do atlas.")
    for region in REGIONS:
        if any(value % 16 for value in region.rect[2:]):
            problems.append(f"região {region.id}: lados do retângulo precisam ser múltiplos de 16.")

    if not problems:
        for state_name in rig["states"]:
            for tier, limit in TIER_VERTEX_BUDGET.items():
                used = visible_vertices(rig, state_name, tier)
                if used > limit:
                    problems.append(f"estado {state_name} no tier {tier}: {used} vértices visíveis (limite {limit}).")
    return problems


# ───────────────────────────── Proveniência ─────────────────────────────

# região derivada -> peças do kit que entram nela (as demais vêm da peça de mesmo nome)
DERIVED_FROM = {
    "hand_point_l": ("hand_fist_r", "hand_spread_l"),
    "hand_spread_r": ("hand_spread_l",),
    "prop_seed_notebook_r": ("prop_seed_notebook",),
    "arm_l_fore": ("arm_l_fore", "arm_r_fore"),
    "arm_l_upper": ("arm_l_upper", "arm_r_fore"),
    "arm_r_upper": ("arm_r_upper", "arm_r_fore"),
    "head_startled": ("head_startled", "head_base__closed", "eyes_startled", "mouth_round_o"),
    "mouth_round_o": ("mouth_round_o", "head_base__closed"),
}


def c2pa_info(raw: bytes) -> dict:
    kinds = [k.decode() for k in (b"compositeWithTrainedAlgorithmicMedia", b"trainedAlgorithmicMedia")
             if re.search(rb"(?<![A-Za-z])" + k, raw)]
    generator = re.search(rb"Google Generative AI", raw)
    return {"c2pa": b"caBX" in raw, "c2pa_generator": generator.group(0).decode() if generator else None,
            "c2pa_digital_source_types": kinds}


def build_provenance(pieces: Kit, out_art: Path) -> dict:
    poses: dict[str, dict] = {}
    regions = []
    for region in REGIONS:
        entries = []
        for source in DERIVED_FROM.get(region.source, (region.source,)):
            name = piece(source)
            path = pieces.paths[name]
            entries.append({"path": display_path(path), "sha256": pieces.digests[name],
                            "kit_generated": pieces.intact[name], **c2pa_info(path.read_bytes())})
            pose = pieces.records[name].get("source_pose", "")
            file = f"chr_bia_{pose}.png"
            if PIECE_FILE_RE.fullmatch(file) and pose not in poses and (kit.POSES_DIR / file).is_file():
                checked = safe_path(kit.POSES_DIR, file, limit=MAX_POSE_BYTES)
                raw = checked.read_bytes()
                poses[pose] = {"path": display_path(checked), "sha256": hashlib.sha256(raw).hexdigest(),
                               **c2pa_info(raw)}
        regions.append({
            "region": region.id,
            "sources": entries,
            "produced_by": display_path(out_art / region.file),
            "output_sha256": hashlib.sha256((out_art / region.file).read_bytes()).hexdigest(),
            "output_size": list(master_size(region)),
            **({"manual_retouch": MANUAL_RETOUCH[region.id]} if region.id in MANUAL_RETOUCH else {}),
        })
    return {
        "schema_version": 1,
        "rig": RIG_ID,
        "notes": (
            "Arte própria do projeto produzida com IA generativa e recortada em peças (ver c2pa_digital_source_types "
            "das poses originais). Os masters abaixo são derivados determinísticos das peças."
        ),
        "source_poses": [poses[key] for key in sorted(poses)],
        "regions": regions,
    }


# ───────────────────────────── CLI ─────────────────────────────


def build(args: argparse.Namespace) -> None:
    scales = parse_scales(args.scales)
    rig = build_rig()
    job = build_job()
    problems = self_check(rig, job)

    pieces = None
    if args.from_masters:
        masters = read_masters(args.out_art)
    else:
        pieces = Kit()
        masters, clipping = render_masters(derive(pieces))
        problems += clipping

    if problems:
        raise RigBuildError("autoconferência reprovada:\n  * " + "\n  * ".join(problems))

    if pieces is not None:
        for region in REGIONS:
            save_png(masters[region.id], args.out_art / region.file, optimize=True)

    exported = export_drawings(masters, args.export, scales)
    write_text(args.job, json.dumps(job, indent=2) + "\n")
    write_text(args.out_art / RIG_FILE_NAME, rig_json(rig) + "\n")
    if pieces is not None:
        provenance = build_provenance(pieces, args.out_art)
        write_text(args.provenance, json.dumps(provenance, ensure_ascii=False, indent=2) + "\n")
        retouched = sorted(name for name, intact in pieces.intact.items() if not intact)
        if retouched:
            print(f"Peças repintadas à mão (entram sem retoque derivado): {', '.join(retouched)}")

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
    parser = argparse.ArgumentParser(description="Gera o rig texturizado da Bia (masters, rig, job e exportações).")
    parser.add_argument("--out-art", type=Path, default=DEFAULT_OUT_ART, help="masters e bia.rig.json")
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
