#!/usr/bin/env python3
"""
WBS 0.5.2 — Gerador do rig 2D texturizado da Bia (Lote 3B): masters por região, bia.rig.json, job do atlas,
exportações e proveniência. Mesmo contrato do rig do Lucas (build_lucas_rig.py).

Entrada (somente leitura; o retoque é sempre feito nestas peças, nunca nos masters):
  assets/art/_inbox_raw/lote3b_bia_tico_krita_review/01_bia_rig_pecas_modulares/
  assets/art/_inbox_raw/lote3b_bia_tico_krita_review/02_bia_cabecas_e_expressoes/
  assets/art/_inbox_raw/lote3b_bia_tico_krita_review/03_bia_maos_e_aderecos/
  (registros em 00_GUIAS_E_PROJETOS_KRITA/lote3b_bia_pieces.json)
  assets/art/_inbox_raw/lote6_acervo_minijogos_vfx_rigs/01_rigs_esqueleto_cutout/   prancha L6-RIG-BIA (BOARD_FILE)

Saídas (determinísticas: mesmas entradas => mesmos bytes):
  1. assets/art/characters/bia/rig/<região>.png   masters versionados localmente, 1 px = 2 px do canvas idle_alt
  2. assets/art/characters/bia/rig/bia.rig.json   ossos, papéis, IK, lip-sync, poses, looks, slots, estados, clipes e
                                                  malhas
  3. art/jobs/bia_rig.job.json                    job do AlphaKids.AtlasPacker (contexto bia_rig)
  4. art/export_bia_rig/<e>x/<id>@<e>x.png        exportações (alfa direto, RGB=0 onde A=0, sem bleed)
  5. art/manifest/bia_rig_provenance.json         SHA-256 das peças, da prancha e dos masters, com a origem C2PA

Uso (na raiz do repositório):
  python tools/art_pipeline/build_bia_rig.py
  python tools/art_pipeline/build_bia_rig.py --from-masters    (refaz 2 a 4 a partir dos masters, sem _inbox_raw)

Coordenadas: canvas = px da pose chr_bia_pose_idle_alt (1728x2304, x para a direita, y para baixo); unidade =
(canvas - pivô do chão (856, 2222)) / 8, o espaço de "bind" das malhas e ossos (Bia olhando para a direita).

Visual (DEC-11): marias-chiquinhas e óculos redondos lilás em todos os estados; o look "sem_oculos" volta ao coque
único sem óculos do Lote 3B.

Da prancha L6-RIG-BIA saem os braços, antebraços e mãos (recoloridos para a camiseta roxa e a pele do jogo), as
marias-chiquinhas, os óculos (deformados para o rosto de 3/4) e as bocas. Uma peça do kit que ela substitui só é
trocada enquanto o PNG ainda é o que o extrator gravou (lote3b_bia_hashes_gerados.json): peça repintada no Krita entra
como o artista deixou. O mesmo vale para os retoques derivados do caderno, da mochila, da pálpebra, da franja das
mãos, da borda do cabelo das cabeças (restos das fitas do coque) e do contorno da lateral do macacão. Peças que ainda
pedem pintura manual estão em MANUAL_RETOUCH.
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
from scipy import ndimage

import extract_lote3_boards as base
import extract_lote3b_bia as kit
from build_lala_rig import (
    RigBuildError,
    clamp_premultiplied,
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
from validate_art_library import read_confined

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
# Vértices visíveis por perfil: LOW = 1 quad por peça (marias-chiquinhas com 6); MÉDIO deforma o tronco; ALTO deforma
# também as marias-chiquinhas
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
HEAD_RECT = (576, 224, 544, 528)          # inclui o lápis atrás da orelha, composto nas cabeças
MOUTH_RECT = (832, 592, 208, 144)
EYES_RECT = (752, 384, 320, 240)
HAND_L_RECT = (992, 1248, 320, 320)
HAND_R_RECT = (496, 1248, 272, 320)
PUFFS_RECT = (408, 64, 784, 416)          # marias-chiquinhas (o coque do look "sem_oculos" tem o próprio retângulo)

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
    "teeth_grin": "mouth_teeth_grin",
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
        _single("arm_l_upper", (944, 768, 208, 368), JOINTS["shoulder_l"]),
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
        _single("hair_puffs", PUFFS_RECT, JOINTS["hair_tie"]),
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
    region_id("arm_l_fore"): "antebraço da prancha endireitado e recolorido: conferir traço e sombra",
    region_id("arm_r_fore"): "antebraço da prancha endireitado e recolorido: conferir traço e sombra",
    region_id("prop_seed_notebook"): "capa, lombada, emblema e folhinhas redesenhados: conferir no traço da arte",
    region_id("prop_seed_notebook_r"): "cópia do caderno para a mão direita: desenhar a mão segurando",
    region_id("backpack"): "volume, bolso e zíper acrescentados sobre o preenchimento chapado",
    region_id("hand_spread_r"): "mão aberta espelhada da prancha (sombra suavizada)",
    region_id("hand_relaxed_l"): "mão direita espelhada (a luz fica do lado trocado)",
    region_id("eyelid__closed"): "pálpebra fechada sintetizada: conferir cílios",
    region_id("hair_puff"): "lado do coque escondido pela cabeça é chapado",
    region_id("hair_puffs"): "marias-chiquinhas recortadas da prancha: conferir o lado escondido pela cabeça",
    region_id("torso_overalls"): "lateral sob o braço direito é chapada",
    region_id("hips_overalls"): "contorno da lateral esquerda completado (o braço escondia a falha)",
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


# ───────────────────────────── Prancha L6-RIG-BIA ─────────────────────────────

BOARD_FILE = ("lote6_acervo_minijogos_vfx_rigs", "01_rigs_esqueleto_cutout",
              "rig_cutout_bia_pecas_oculos_maos_bocas_olhos__4a82a2179d33ad58.jpeg")
BOARD_SOURCE = "@prancha"          # marca, na proveniência, o que foi recortado dela
BOARD_SIZE = (2688, 1512)          # as caixas abaixo só valem para esta prancha
MAX_BOARD_BYTES = 32 * 1024 * 1024
BOARD_UPSCALE = 4
BOARD_PAD = 4
# caixas (x, y, largura, altura) em px da prancha; os demais pontos desta seção são px do recorte com folga BOARD_PAD,
# ampliado BOARD_UPSCALE vezes
BOARD_BOXES = {
    "puffs": (795, 173, 330, 201),
    "glasses": (1172, 243, 235, 83),
    "arm_upper": (337, 510, 137, 185),
    "arm_bent": (1179, 515, 243, 151),
    "hand_spread": (526, 510, 172, 191),
    "hand_point": (752, 513, 152, 138),
    "hand_open": (1473, 514, 208, 129),
    "hand_thumbsup": (2001, 527, 155, 132),
    "mouth_laugh": (148, 1314, 89, 104),
    "mouth_open_wide": (336, 1325, 123, 86),
    "mouth_open_small": (747, 1328, 80, 77),
    "mouth_pursed": (930, 1347, 125, 35),
    "mouth_round_o": (1158, 1313, 75, 106),
    "mouth_teeth_grin": (1771, 1334, 141, 71),
}

# braço com a manga: ombro, cotovelo e largura (px do canvas por px do recorte, atravessado ao braço)
UPPER_ARM = {"shoulder": (170.0, 150.0), "elbow": (440.0, 630.0), "across": 0.45}
# antebraço do braço dobrado: cotovelo, punho e o trecho amostrado a partir do cotovelo (pula a dobra)
FOREARM = {"elbow": (490.0, 495.0), "wrist": (915.0, 215.0), "sample": (130.0, 489.0)}
# mãos: caixa, punho, direção do antebraço no recorte (graus), escala e espelhada
BOARD_HANDS = {
    "hand_point_l": ("hand_point", (215.0, 390.0), -31.3, 0.47, False),
    "hand_open_l": ("hand_open", (400.0, 272.0), 26.8, 0.48, False),
    "hand_spread_l": ("hand_spread", (315.0, 440.0), -47.5, 0.47, False),
    "hand_spread_r": ("hand_spread", (315.0, 440.0), -47.5, 0.47, True),
    "hand_thumbsup_l": ("hand_thumbsup", (350.0, 395.0), 180.0, 0.47, True),
}
POINT_TIP = (600.0, 40.0)          # ponta do indicador no recorte do apontar


def _point_geometry() -> tuple[float, float]:
    """Comprimento punho-ponta (unidades) e direção do indicador no repouso (graus) da mão que aponta."""
    _, (wx, wy), axis, scale, _ = BOARD_HANDS["hand_point_l"]
    dx, dy = POINT_TIP[0] - wx, POINT_TIP[1] - wy
    return (round(math.hypot(dx, dy) * scale * UNITS_PER_PX, 1),
            round(math.degrees(math.atan2(dy, dx)) - axis + BIND_FORE["l"], 2))


POINT_TIP_LENGTH, POINT_AIM_DEG = _point_geometry()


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
        # o runtime trata o slot "hat" como adereço da cabeça no enquadramento dos retratos: na Bia é o cabelo preso
        {"id": "hat", "order": 195, "attachments": {
            "puffs": _attachment("hair_puffs", region_id("hair_puffs"), lite="hair_puffs_q"),
            "coque": _attachment("hair_puff", region_id("hair_puff"), lite="hair_puff_q")}},
        family("head", 200, "head", HEADS),
        family("mouth", 201, "mouth", MOUTHS),
        family("eyes", 202, "eyes", EYES),
        {"id": "eyelid", "order": 203, "attachments": {"closed": _attachment("eyes", region_id("eyelid__closed"))}},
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
                 "leg_l_thigh", "leg_r_thigh", "hips", "neck", "torso", "arm_r_upper", "arm_r_fore")
} | {"hat": "puffs", "glasses": "on"}  # DEC-11: marias-chiquinhas e óculos em todos os estados

# Visual alternativo (desligado por padrão): o coque único sem óculos do Lote 3B
LOOKS = {"sem_oculos": {"hat": "coque", "glasses": None}}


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
        {"attachment": "open_small", "open": 0.15, "close": 0.09},
        {"attachment": "teeth_grin", "open": 0.34, "close": 0.26},
        {"attachment": "open_wide", "open": 0.55, "close": 0.44},
        {"attachment": "laugh", "open": 0.82, "close": 0.70},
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
        "aimDeg": number(POINT_AIM_DEG, 2),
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


# ───────────────────────────── Leitura protegida da prancha ─────────────────────────────

INBOX_RAW = REPO_ROOT / "assets" / "art" / "_inbox_raw"


def read_inbox(parts: tuple[str, ...], limit: int) -> tuple[Path, bytes]:
    """
    Arquivo de assets/art/_inbox_raw: recusa caminho que saia da pasta, link simbólico ou junção no trajeto (CWE-22/59)
    e arquivo acima do limite (CWE-400).
    """
    path = INBOX_RAW
    for part in parts:
        if part in ("", ".", "..") or "/" in part or "\\" in part or ":" in part:
            raise RigBuildError(f"caminho recusado na pasta de entrada: {'/'.join(parts)}")
        path = path / part
        if path.is_symlink() or path.is_junction():
            raise RigBuildError(f"link ou junção recusado na pasta de entrada: {display_path(path)}")
    if not path.is_file():
        raise RigBuildError(f"arquivo ausente: {display_path(path)}. A prancha L6-RIG-BIA é necessária; sem ela use "
                            "--from-masters.")
    try:
        return path, read_confined(path, INBOX_RAW, limit)
    except (OSError, ValueError) as exc:
        raise RigBuildError(f"arquivo recusado ({display_path(path)}): {exc}") from exc


class Board:
    """Prancha de recortes L6-RIG-BIA (fundo branco): braços, mãos, marias-chiquinhas, óculos e bocas."""

    def __init__(self) -> None:
        self.path, raw = read_inbox(BOARD_FILE, MAX_BOARD_BYTES)
        try:
            with Image.open(io.BytesIO(raw), formats=("JPEG",)) as image:
                if image.size != BOARD_SIZE:
                    raise RigBuildError(f"{display_path(self.path)} mede {image.size[0]}x{image.size[1]}; as caixas "
                                        f"de recorte valem para {BOARD_SIZE[0]}x{BOARD_SIZE[1]}.")
                self.pixels = np.array(image.convert("RGB"), dtype=np.uint8)
        except OSError as exc:
            raise RigBuildError(f"não consegui abrir {display_path(self.path)}: {exc}") from exc
        self.sha256 = hashlib.sha256(raw).hexdigest()
        self.c2pa = c2pa_info(raw)["c2pa"]

    def cut(self, name: str, *, holes: bool = False, every_part: bool = False) -> np.ndarray:
        return matte(self.pixels, BOARD_BOXES[name], holes=holes, every_part=every_part)


# ───────────────────────────── Retoques derivados ─────────────────────────────


def defringe(layer: Layer, line: tuple[int, int, int]) -> Layer:
    """Franja amarela do macacão que sobrou no contorno das mãos vira traço."""
    rgba = straight(layer)
    r, g, b = rgba[:, :, 0], rgba[:, :, 1], rgba[:, :, 2]
    fringe = (rgba[:, :, 3] > 0) & (r > 40) & (g > 0.61 * r) & (b < 0.45 * r)
    rgba[:, :, :3][fringe] = line
    return Layer(premultiply(rgba.round().clip(0, 255).astype(np.uint8)), layer.x, layer.y)


# canto do cabelo (canvas) onde as fitas do coque deixaram restos coloridos na borda das cabeças do kit
HAIR_EDGE_LIMIT = (800, 520)


def clean_hair_edge(layer: Layer) -> Layer:
    """Restos coloridos das fitas na borda do cabelo viram traço (com as marias-chiquinhas elas não os cobrem)."""
    rgba = straight(layer).round().clip(0, 255).astype(np.uint8)
    rgb = rgba[:, :, :3].astype(np.int16)
    r, g, b = rgb[:, :, 0], rgb[:, :, 1], rgb[:, :, 2]
    yy, xx = np.mgrid[0:rgba.shape[0], 0:rgba.shape[1]]
    corner = (xx + layer.x < HAIR_EDGE_LIMIT[0]) & (yy + layer.y < HAIR_EDGE_LIMIT[1])
    edge = ndimage.distance_transform_edt(np.pad(rgba[:, :, 3] > 60, 1))[1:-1, 1:-1] < 6.0
    # o cabelo é castanho escuro (R > G > B, pouco croma); tudo o mais na borda é fita
    ribbon = (rgb.max(axis=2) - rgb.min(axis=2) > 40) | (b > r + 4) | (g > r + 4)
    fringe = corner & edge & ribbon & (rgba[:, :, 3] > 0)
    rgba[:, :, :3][fringe] = LINE
    return Layer(premultiply(rgba), layer.x, layer.y)


# lateral esquerda do macacão sem contorno (aparece quando o braço direito sobe): (linha do canvas, largura do traço),
# afinando até encontrar o traço da coxa
HIP_EDGE = ((1150.0, 8.0), (1285.0, 8.0), (1352.0, 3.0))


def outline_left_edge(layer: Layer, profile: tuple[tuple[float, float], ...]) -> Layer:
    """Traço por fora só na borda esquerda da peça, com a largura dada por linha do canvas (perfil linear)."""
    pad = int(math.ceil(max(width for _, width in profile))) + 2
    alpha = np.pad(layer.pixels[:, :, 3], pad)
    solid = alpha > 127
    h, w = solid.shape
    first = np.where(solid.any(axis=1), solid.argmax(axis=1), 0)
    rows = np.arange(h, dtype=np.float32) + layer.y - pad
    lines, widths = zip(*profile)
    width = np.interp(rows, lines, widths, left=0.0, right=0.0).astype(np.float32)[:, None]
    distance = cv2.distanceTransform((~solid).astype(np.uint8), cv2.DIST_L2, cv2.DIST_MASK_PRECISE)
    ring = np.clip(width + 0.5 - distance, 0.0, 1.0) * (width > 0.0) * (np.arange(w)[None, :] <= first[:, None] + 2)
    under = np.dstack([ring[:, :, None] * np.array(LINE, np.float32), ring * 255.0]).astype(np.float32)
    return over(Layer(under, layer.x - pad, layer.y - pad), layer)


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


def alternative(pieces: Kit, name: str, rotation: float | None = None) -> Layer:
    """Mão alternativa girada em torno do punho para acompanhar o antebraço em repouso (e o IK)."""
    record = pieces.records[piece(name)]
    degrees = record["rotation_to_rest_deg"] if rotation is None else rotation
    return turn(pieces.get(name), tuple(record["pivot_canvas"]), degrees)


# ───────────────────────────── Recortes da prancha: alfa, cor e geometria ─────────────────────────────

LUMA = np.array([0.299, 0.587, 0.114], np.float32)
LINE = (12, 3, 3)                                    # traço da arte do jogo
SKIN = (150, 73, 47)                                 # pele da Bia
BOARD_SKIN = (188, 120, 83)
BOARD_SLEEVE, SLEEVE = (231, 181, 88), (159, 86, 169)  # manga: mostarda da prancha -> roxo da camiseta
BOARD_CUFF, CUFF = (233, 203, 146), (134, 68, 146)     # barra da manga
# cabelo: luminância na prancha -> cor do cabelo do jogo (traço, base e brilho)
HAIR_LUMA = (0.0, 35.0, 60.0, 90.0, 140.0)
HAIR_TONES = ((6, 2, 1), (11, 4, 3), (32, 17, 15), (58, 30, 25), (82, 46, 38))


def matte(board: np.ndarray, box: tuple[int, int, int, int], *, holes: bool, every_part: bool) -> np.ndarray:
    """
    Recorte da prancha ampliado e com alfa, sem halo branco: o fundo branco (ligado à borda; com "holes", também o
    fechado) vira transparência e, na borda, a cor é a do desenho vizinho com o alfa que explica a mistura com o branco.
    """
    x, y, w, h = box
    pad = BOARD_PAD
    crop = board[y - pad:y + h + pad, x - pad:x + w + pad]
    up = cv2.resize(crop, None, fx=BOARD_UPSCALE, fy=BOARD_UPSCALE, interpolation=cv2.INTER_LANCZOS4)
    up = cv2.bilateralFilter(up, 7, 24, 4)  # tira o ruído do JPEG sem borrar o traço
    low, high = up.min(axis=2).astype(np.int16), up.max(axis=2).astype(np.int16)
    background = (low > 232) & (high - low < 18)
    if not holes:
        labels, _ = ndimage.label(background)
        border = np.unique(np.concatenate([labels[0], labels[-1], labels[:, 0], labels[:, -1]]))
        background = np.isin(labels, border[border > 0])
    inside = ~background
    if not every_part:
        labels, count = ndimage.label(inside)
        if count > 1:
            sizes = ndimage.sum_labels(inside, labels, np.arange(1, count + 1))
            inside = labels == int(np.argmax(sizes)) + 1
    mask = inside.astype(np.uint8)
    core = cv2.erode(mask, np.ones((7, 7), np.uint8)).astype(bool)
    rows, cols = ndimage.distance_transform_edt(~core, return_distances=False, return_indices=True)
    front = up[rows, cols].astype(np.float32)
    colour = up.astype(np.float32)
    toward = 255.0 - front
    mixed = np.clip(((255.0 - colour) * toward).sum(axis=2) / np.maximum((toward * toward).sum(axis=2), 1.0), 0.0, 1.0)
    edge = cv2.dilate(mask, np.ones((5, 5), np.uint8)).astype(bool) & ~core
    alpha = np.where(core, 1.0, 0.0).astype(np.float32)
    alpha[edge] = mixed[edge]
    rgb = np.where(edge[:, :, None], front, colour)
    return np.dstack([rgb, alpha * 255.0]).round().clip(0, 255).astype(np.uint8)


def line_weight(lum: np.ndarray) -> np.ndarray:
    return np.clip((95.0 - lum) / 60.0, 0.0, 1.0)


def fill_materials(rgba: np.ndarray, classify) -> np.ndarray:
    """Material de cada região fechada pelo traço (matiz e saturação medianas); o resto herda o vizinho mais próximo."""
    rgb = rgba[:, :, :3]
    lum = rgb.astype(np.float32) @ LUMA
    solid = ((rgba[:, :, 3] > 200) & (line_weight(lum) <= 0.02)).astype(np.uint8)
    solid = cv2.erode(solid, np.ones((3, 3), np.uint8))
    labels, count = ndimage.label(solid)
    if count == 0:
        raise RigBuildError("recorte da prancha sem área preenchida: confira as caixas BOARD_BOXES.")
    hsv = cv2.cvtColor(rgb, cv2.COLOR_RGB2HSV).astype(np.float32)
    index = np.arange(1, count + 1)
    sizes = ndimage.sum_labels(solid, labels, index)
    hues = ndimage.median(hsv[:, :, 0], labels, index)
    saturations = ndimage.median(hsv[:, :, 1], labels, index)
    materials = np.zeros(count + 1, np.uint8)
    for i, (size, hue, sat) in enumerate(zip(sizes, hues, saturations), start=1):
        if size >= 60:
            materials[i] = classify(hue, sat)
    out = materials[labels]
    rows, cols = ndimage.distance_transform_edt(out == 0, return_distances=False, return_indices=True)
    return out[rows, cols]


def recolour_limb(rgba: np.ndarray, sleeve: bool = False) -> np.ndarray:
    """Pele (e, com "sleeve", manga e barra) da prancha na paleta do jogo; o traço vira o traço do jogo."""
    rgb = rgba[:, :, :3].astype(np.float32)
    lum = rgb @ LUMA
    skin = np.array(SKIN, np.float32) * np.clip(rgb / np.array(BOARD_SKIN, np.float32), 0.0, 1.6)
    out = skin
    if sleeve:
        material = fill_materials(rgba, lambda hue, sat: 1 if hue < 15 else (2 if sat >= 125 else 3))
        for label, source, target in ((2, BOARD_SLEEVE, SLEEVE), (3, BOARD_CUFF, CUFF)):
            shade = np.clip(lum / float(np.array(source, np.float32) @ LUMA), 0.0, 1.25)
            out = np.where((material == label)[:, :, None], np.array(target, np.float32) * shade[:, :, None], out)
    weight = line_weight(lum)[:, :, None]
    out = out * (1.0 - weight) + np.array(LINE, np.float32) * weight
    return np.dstack([out.round().clip(0, 255), rgba[:, :, 3]]).astype(np.uint8)


def soften_shade(rgba: np.ndarray, amount: float) -> np.ndarray:
    """Aproxima a pele (não o traço) do tom médio."""
    rgb = rgba[:, :, :3].astype(np.float32)
    mix = (amount * (1.0 - line_weight(rgb @ LUMA)))[:, :, None]
    out = rgb * (1.0 - mix) + np.array(SKIN, np.float32) * mix
    return np.dstack([out.round().clip(0, 255), rgba[:, :, 3]]).astype(np.uint8)


def recolour_hair(rgb: np.ndarray, keep: np.ndarray) -> np.ndarray:
    """Fios da prancha no castanho escuro do jogo (pela luminância); em "keep" (contas) a cor original fica."""
    lum = rgb.astype(np.float32) @ LUMA
    tones = np.stack([np.interp(lum, HAIR_LUMA, [tone[k] for tone in HAIR_TONES]) for k in range(3)], axis=2)
    return np.where(keep[:, :, None], rgb.astype(np.float32), tones).round().clip(0, 255).astype(np.uint8)


def axis_matrix(a_src, angle_src: float, a_dst, angle_dst: float, along: float, across: float) -> np.ndarray:
    """
    Afim que leva o ponto a_src (eixo na direção angle_src, graus) ao ponto a_dst (direção angle_dst), escalando ao
    longo do eixo e atravessado a ele.
    """
    def basis(angle: float) -> np.ndarray:
        rad = math.radians(angle)
        return np.array([[math.cos(rad), -math.sin(rad)], [math.sin(rad), math.cos(rad)]])

    linear = basis(angle_dst) @ np.diag([along, across]) @ basis(angle_src).T
    offset = np.array(a_dst, np.float64) - linear @ np.array(a_src, np.float64)
    return np.column_stack([linear, offset])


def direction(a, b) -> float:
    return math.degrees(math.atan2(b[1] - a[1], b[0] - a[0]))


def segment(rgba: np.ndarray, a_src, b_src, a_dst, b_dst, across: float) -> Layer:
    """Recorte esticado para o segmento a_src->b_src cair em a_dst->b_dst, com a largura na escala "across"."""
    along = math.dist(a_dst, b_dst) / math.dist(a_src, b_src)
    matrix = axis_matrix(a_src, direction(a_src, b_src), a_dst, direction(a_dst, b_dst), along, across)
    return transform(Layer(premultiply(rgba), 0, 0), matrix)


def along_axis(layer: Layer, origin, angle: float) -> np.ndarray:
    """Posição (px do canvas) de cada pixel da camada ao longo do eixo que sai de "origin" na direção "angle"."""
    h, w = layer.pixels.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    rad = math.radians(angle)
    return (xx + layer.x - origin[0]) * math.cos(rad) + (yy + layer.y - origin[1]) * math.sin(rad)


def scale_alpha(layer: Layer, factor: np.ndarray) -> Layer:
    return Layer((layer.pixels * factor[:, :, None]).astype(np.float32), layer.x, layer.y)


def thicken(layer: Layer, width: float, keep: np.ndarray | None = None) -> Layer:
    """
    Engrossa o contorno por fora: a prancha desenha o traço com metade da espessura da arte do jogo. "keep" (0..1,
    mesmo tamanho da camada) tira o reforço de onde a peça emenda em outra.
    """
    pad = int(math.ceil(width)) + 2
    alpha = np.pad(layer.pixels[:, :, 3], pad)
    big = cv2.resize(alpha, None, fx=2, fy=2, interpolation=cv2.INTER_LINEAR) > 127.0
    distance = cv2.distanceTransform((~big).astype(np.uint8), cv2.DIST_L2, cv2.DIST_MASK_PRECISE) / 2.0
    ring = cv2.resize(np.clip(width + 0.5 - distance, 0.0, 1.0).astype(np.float32), alpha.shape[::-1],
                      interpolation=cv2.INTER_AREA)
    if keep is not None:
        ring *= np.pad(keep, pad, mode="edge")
    under = np.dstack([ring[:, :, None] * np.array(LINE, np.float32), ring * 255.0]).astype(np.float32)
    return over(Layer(under, layer.x - pad, layer.y - pad), layer)


def disc_layer(center, radius: float, color) -> Layer:
    box = (int(center[0] - radius) - 4, int(center[1] - radius) - 4,
           int(center[0] + radius) + 5, int(center[1] + radius) + 5)
    sheet = Sheet(box)
    sheet.disc(center, radius, (*color, 255))
    return sheet.layer()


# ───────────────────────────── Braços e mãos ─────────────────────────────

ELBOW_FILL, ELBOW_OUTER = 39.0, 50.0       # raio do cotovelo sem e com o contorno
WRIST_FILL, WRIST_OUTER = 31.0, 40.0
ARM_LINE = 4.5                            # reforço do contorno dos braços e das mãos
HAND_OVERLAP = 40.0                       # quanto a mão passa do punho para cobrir a emenda
WRIST_FIT = (-6.0, 18.0)                  # ao longo do punho: até o 1º a largura é a do antebraço; no 2º, a da mão


def board_upper_arm(board: Board, side: str) -> Layer:
    """
    Manga e braço da prancha, espelhados para a luz vir da direita como no resto da arte, sobre um disco com contorno
    no cotovelo (aparece quando o braço dobra).
    """
    source = recolour_limb(board.cut("arm_upper"), sleeve=True)[:, ::-1]
    width = source.shape[1]
    (sx, sy), (ex, ey) = UPPER_ARM["shoulder"], UPPER_ARM["elbow"]
    shoulder_src, elbow_src = (width - 1 - sx, sy), (width - 1 - ex, ey)
    shoulder, elbow = JOINTS[f"shoulder_{side}"], JOINTS[f"elbow_{side}"]
    art = segment(source, shoulder_src, elbow_src, shoulder, elbow, UPPER_ARM["across"])

    angle = direction(shoulder, elbow)
    beyond = along_axis(art, elbow, angle)
    h, w = art.pixels.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    radius = np.hypot(xx + art.x - elbow[0], yy + art.y - elbow[1])
    # além do cotovelo só o que cabe no disco: o antebraço cobre o resto
    art = scale_alpha(art, np.where(beyond > 0, np.clip(ELBOW_FILL + 0.5 - radius, 0.0, 1.0), 1.0))
    art = thicken(art, ARM_LINE, keep=np.clip((-along_axis(art, elbow, angle)) / 6.0, 0.0, 1.0))
    return over(disc_layer(elbow, ELBOW_OUTER, LINE), disc_layer(elbow, ELBOW_FILL, SKIN), art)


def board_forearm(board: Board, side: str) -> Layer:
    """
    Antebraço do braço dobrado da prancha, "endireitado" entre o cotovelo e o punho: cada seção é amostrada na
    perpendicular ao eixo e reescalada para a largura do rig. Cotovelo sem contorno (vem do braço) e punho coberto
    pela mão.
    """
    source = premultiply(recolour_limb(board.cut("arm_bent")))
    start, stop = np.array(FOREARM["elbow"]), np.array(FOREARM["wrist"])
    unit = (stop - start) / np.linalg.norm(stop - start)
    normal = np.array([-unit[1], unit[0]])
    first, last = FOREARM["sample"]

    ts = np.arange(first, last + 1.0, dtype=np.float32)
    qs = np.arange(-170.0, 171.0, dtype=np.float32)
    probe = start + ts[:, None, None] * unit + qs[None, :, None] * normal
    inside = cv2.remap(source[:, :, 3], probe[:, :, 0].astype(np.float32), probe[:, :, 1].astype(np.float32),
                       cv2.INTER_LINEAR) > 127.0
    middle = len(qs) // 2
    centres, halves = np.zeros(len(ts)), np.zeros(len(ts))
    for i, row in enumerate(inside):
        if not row[middle]:
            raise RigBuildError("antebraço da prancha fora da caixa esperada (confira FOREARM).")
        low = middle - int(np.argmin(row[middle::-1])) + 1
        high = middle + int(np.argmin(row[middle:])) - 1
        centres[i], halves[i] = (qs[low] + qs[high]) / 2.0, (qs[high] - qs[low]) / 2.0
    centres = ndimage.uniform_filter1d(centres, 31, mode="nearest")
    halves = ndimage.uniform_filter1d(halves, 31, mode="nearest")

    elbow, wrist = np.array(JOINTS[f"elbow_{side}"], np.float64), np.array(JOINTS[f"wrist_{side}"], np.float64)
    length = float(np.linalg.norm(wrist - elbow))
    forward = (wrist - elbow) / length
    lateral = np.array([-forward[1], forward[0]])
    x, y, w, h = REGION_BY_ID[region_id(f"arm_{side}_fore")].rect
    yy, xx = np.mgrid[y:y + h, x:x + w].astype(np.float32)
    t = (xx - elbow[0]) * forward[0] + (yy - elbow[1]) * forward[1]
    q = (xx - elbow[0]) * lateral[0] + (yy - elbow[1]) * lateral[1]

    share = np.clip(t / length, 0.0, 1.0)
    outer = ELBOW_OUTER + (WRIST_OUTER - ELBOW_OUTER) * share - ARM_LINE      # largura vinda da prancha
    source_t = first + share * (last - first)
    source_q = np.interp(source_t, ts, centres) + q * np.interp(source_t, ts, halves) / outer
    map_x = (start[0] + source_t * unit[0] + source_q * normal[0]).astype(np.float32)
    map_y = (start[1] + source_t * unit[1] + source_q * normal[1]).astype(np.float32)
    art = cv2.remap(source, map_x, map_y, cv2.INTER_CUBIC, borderMode=cv2.BORDER_CONSTANT)
    art = clamp_premultiplied(art)

    caps = np.ones_like(t)
    caps = np.where(t < 0, np.clip(ELBOW_FILL + 0.5 - np.hypot(t, q), 0.0, 1.0), caps)
    caps = np.where(t > length, np.clip(WRIST_FILL + 0.5 - np.hypot(t - length, q), 0.0, 1.0), caps)
    caps *= np.clip(outer + 0.5 - np.abs(q), 0.0, 1.0)
    layer = scale_alpha(Layer(art.astype(np.float32), x, y), caps)
    keep = np.clip(t / 8.0, 0.0, 1.0) * np.clip((length - t) / 8.0, 0.0, 1.0)
    return thicken(layer, ARM_LINE, keep=keep)


def fit_wrist(layer: Layer, wrist, angle: float, half: float) -> Layer:
    """
    Antes do punho, o trecho de braço da mão é afinado para a largura do antebraço (a emenda fica sem degrau); entre
    WRIST_FIT as seções voltam aos poucos à forma da mão. Cada seção é reamostrada na perpendicular ao eixo.
    """
    h, w = layer.pixels.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    ux, uy = math.cos(math.radians(angle)), math.sin(math.radians(angle))
    dx, dy = xx + layer.x - wrist[0], yy + layer.y - wrist[1]
    t, q = dx * ux + dy * uy, dy * ux - dx * uy
    start, end = WRIST_FIT
    first = -HAND_OVERLAP - 8.0
    solid = (layer.pixels[:, :, 3] > 127) & (t >= first) & (t <= end + 1.0)
    bins = np.round(t[solid] - first).astype(np.int64)
    count = int(round(end + 1.0 - first)) + 1
    low, high = np.full(count, np.inf), np.full(count, -np.inf)
    np.minimum.at(low, bins, q[solid])
    np.maximum.at(high, bins, q[solid])
    valid = np.isfinite(low) & np.isfinite(high)
    if not valid.any():
        raise RigBuildError("mão da prancha sem o trecho do punho (confira BOARD_HANDS).")
    at = np.arange(count, dtype=np.float32)
    low = ndimage.uniform_filter1d(np.interp(at, at[valid], low[valid]), 7, mode="nearest")
    high = ndimage.uniform_filter1d(np.interp(at, at[valid], high[valid]), 7, mode="nearest")

    share = np.clip((t - start) / (end - start), 0.0, 1.0)
    share = share * share * (3.0 - 2.0 * share)
    lo, hi = np.interp(t - first, at, low), np.interp(t - first, at, high)
    target_lo, target_hi = -half * (1.0 - share) + lo * share, half * (1.0 - share) + hi * share
    source_q = lo + (q - target_lo) * (hi - lo) / np.maximum(target_hi - target_lo, 1.0)
    fit = (t >= first) & (t <= end)
    source_q = np.where(fit, source_q, q)
    map_x = (wrist[0] + t * ux - source_q * uy - layer.x).astype(np.float32)
    map_y = (wrist[1] + t * uy + source_q * ux - layer.y).astype(np.float32)
    pixels = cv2.remap(layer.pixels, map_x, map_y, cv2.INTER_LINEAR, borderMode=cv2.BORDER_CONSTANT)
    return Layer(pixels, layer.x, layer.y)


def board_hand(board: Board, name: str) -> Layer:
    """Mão da prancha com o punho no punho do rig, o antebraço dela alinhado ao repouso e a emenda sem contorno."""
    box, (wx, wy), axis, scale, mirrored = BOARD_HANDS[name]
    source = recolour_limb(board.cut(box))
    if name == "hand_spread_r":  # espelhada, a sombra cairia do lado da luz: fica mais suave
        source = soften_shade(source, 0.55)
    if mirrored:
        source = source[:, ::-1]
        wx, axis = source.shape[1] - 1 - wx, 180.0 - axis
    side = "r" if name.endswith("_r") else "l"
    wrist, rest = JOINTS[f"wrist_{side}"], BIND_FORE[side]
    art = transform(Layer(premultiply(source), 0, 0), axis_matrix((wx, wy), axis, wrist, rest, scale, scale))
    art = fit_wrist(art, wrist, rest, WRIST_OUTER - ARM_LINE)
    art = scale_alpha(art, np.clip((along_axis(art, wrist, rest) + HAND_OVERLAP) / 6.0, 0.0, 1.0))
    return thicken(art, ARM_LINE, keep=np.clip((along_axis(art, wrist, rest) + 16.0) / 10.0, 0.0, 1.0))


# ───────────────────────────── Marias-chiquinhas ─────────────────────────────

# polígonos no recorte: cada bola com as contas e o começo da trança (que some atrás da cabeça e fecha a fresta entre
# a bola e o couro cabeludo), sem o fio solto que desce pela frente; os centros das contas, que mantêm a cor
PUFF_BALLS = {
    "left": ((0, 0), (560, 0), (560, 235), (520, 330), (470, 398), (400, 420), (330, 442), (290, 465), (258, 478),
             (215, 490), (196, 515), (188, 540), (0, 540)),
    "right": ((795, 0), (1352, 0), (1352, 600), (1060, 600), (1040, 560), (1000, 560), (955, 540), (890, 485),
              (838, 420), (802, 335), (792, 242)),
}
PUFF_BEADS = ((262, 358), (295, 316), (343, 276), (397, 253),
              (836, 284), (890, 309), (940, 350), (980, 404), (1010, 455), (1022, 496))
BEAD_LINE_LUM = 55.0      # o traço que contorna cada conta
BEAD_MAX_AREA = 7000      # px do recorte: maior que isso, o preenchimento vazou para o cabelo
# (centro da bola no recorte, centro no canvas, escala, giro em graus, reforço do contorno)
PUFF_PLACEMENT = {
    "right": ((1070.0, 303.0), (1030.0, 232.0), 0.53, 4.0, 7.0),
    "left": ((272.0, 268.0), (590.0, 290.0), 0.68, -4.0, 6.0),
}


def polygon_mask(shape, points) -> np.ndarray:
    mask = np.zeros(shape, np.uint8)
    cv2.fillPoly(mask, [np.array(points, np.int32)], 255, lineType=cv2.LINE_AA)
    return mask.astype(np.float32) / 255.0


def bead_mask(rgb: np.ndarray) -> np.ndarray:
    """Cada conta é a mancha clara fechada pelo traço que contém o seu centro (a azul tem pouco croma)."""
    labels, _ = ndimage.label((rgb.astype(np.float32) @ LUMA) > BEAD_LINE_LUM)
    mask = np.zeros(rgb.shape[:2], bool)
    for x, y in PUFF_BEADS:
        blob = labels == labels[y, x]
        if labels[y, x] == 0 or int(blob.sum()) > BEAD_MAX_AREA:
            raise RigBuildError(f"conta das marias-chiquinhas fora do lugar no recorte: ({x}, {y})")
        mask |= ndimage.binary_fill_holes(blob)
    return cv2.dilate(mask.astype(np.uint8), np.ones((3, 3), np.uint8)).astype(bool)


def board_puffs(board: Board) -> Layer:
    """As duas marias-chiquinhas (bola e contas) da prancha, atrás da cabeça, no castanho do jogo."""
    source = board.cut("puffs")
    rgb = source[:, :, :3].copy()
    shape = rgb.shape[:2]
    keep = bead_mask(rgb)
    chroma = rgb.max(axis=2).astype(np.int16) - rgb.min(axis=2).astype(np.int16)
    # os ganchos brancos desenhados na borda das bolas saem (preenchidos com o cabelo em volta)
    hooks = ((rgb.min(axis=2) > 150) & (chroma < 50) & (source[:, :, 3] > 40) & ~keep).astype(np.uint8)
    hooks = cv2.dilate(hooks, np.ones((5, 5), np.uint8))
    rgb = cv2.inpaint(np.ascontiguousarray(rgb), hooks, 9, cv2.INPAINT_TELEA)
    hair = recolour_hair(rgb, keep)

    layers = []
    for name, (centre, target, scale, turn_deg, line) in PUFF_PLACEMENT.items():
        alpha = source[:, :, 3].astype(np.float32) * polygon_mask(shape, PUFF_BALLS[name])
        ball = np.dstack([hair, alpha.round().astype(np.uint8)])
        matrix = axis_matrix(centre, 0.0, target, turn_deg, scale, scale)
        layers.append(thicken(transform(Layer(premultiply(ball), 0, 0), matrix), line))
    return over(*layers)


# ───────────────────────────── Óculos ─────────────────────────────

# Recorte espelhado (a haste longa vai para a orelha visível): aro de perto e de longe como (centro, raios, espessura)
GLASSES_RINGS = {
    "near": (((412.5, 182.5), (153.5, 162.5), 24.0), ((850.0, 531.0), (66.0, 64.0), 15.0)),
    "far": (((788.5, 178.5), (142.5, 156.5), 24.0), ((1002.0, 531.0), (50.0, 60.0), 13.0)),
}
GLASSES_GLINTS = (((850.0, 531.0), 47.0, 46.0), ((1002.0, 531.0), 34.0, 43.0))  # (centro, raios do brilho)


def ring_layer(premul: np.ndarray, source, target) -> Layer:
    """Aro redondo redesenhado como aro elíptico (perspectiva de 3/4), com a espessura escolhida."""
    (sx, sy), (srx, sry), source_width = source
    (cx, cy), (rx, ry), width = target
    x0, y0 = int(math.floor(cx - rx)) - 4, int(math.floor(cy - ry)) - 4
    x1, y1 = int(math.ceil(cx + rx)) + 5, int(math.ceil(cy + ry)) + 5
    yy, xx = np.mgrid[y0:y1, x0:x1].astype(np.float32)
    dx, dy = (xx - cx) / rx, (yy - cy) / ry
    rho, theta = np.hypot(dx, dy), np.arctan2(dy, dx)
    depth = (1.0 - rho) * (rx + ry) / 2.0                        # distância para dentro da borda de fora
    source_rho = 1.0 - depth * (source_width / width) / ((srx + sry) / 2.0)
    map_x = (sx + source_rho * srx * np.cos(theta)).astype(np.float32)
    map_y = (sy + source_rho * sry * np.sin(theta)).astype(np.float32)
    art = clamp_premultiplied(cv2.remap(premul, map_x, map_y, cv2.INTER_CUBIC, borderMode=cv2.BORDER_CONSTANT))
    keep = np.clip(depth + 2.0, 0.0, 1.0) * np.clip(width + 1.0 - depth, 0.0, 1.0)     # só o aro
    return scale_alpha(Layer(art.astype(np.float32), x0, y0), keep)


def board_glasses(board: Board) -> Layer:
    """Óculos redondos lilás da prancha no rosto de 3/4: haste até a orelha, ponte, aros e um brilho em cada lente."""
    source = board.cut("glasses", holes=True)[:, ::-1]
    premul = premultiply(source)
    h, w = source.shape[:2]
    xs = np.arange(w)[None, :]
    temple = source * (xs < 262)[:, :, None].astype(np.uint8)
    bridge = source * ((xs >= 560) & (xs <= 650))[:, :, None].astype(np.uint8)
    nub = source * (xs >= 922)[:, :, None].astype(np.uint8)
    near, far = GLASSES_RINGS["near"], GLASSES_RINGS["far"]
    layers = [
        segment(temple, (256.0, 165.0), (66.0, 137.0), (792.0, 521.0), (716.0, 522.0), 0.55),
        segment(nub, (930.0, 165.0), (952.0, 165.0), (1050.0, 521.0), (1058.0, 522.0), 0.45),
        ring_layer(premul, *far),
        segment(bridge, (562.0, 170.0), (648.0, 170.0), (913.0, 519.0), (956.0, 519.0), 0.55),
        ring_layer(premul, *near),
    ]
    glint = Sheet((780, 460, 1060, 600))
    for (cx, cy), rx, ry in GLASSES_GLINTS:
        arc = [(cx + rx * math.cos(a), cy + ry * math.sin(a)) for a in np.linspace(-1.02, -0.52, 9)]
        glint.stroke(arc, 5.0, (255, 255, 255, 190))
        glint.disc((cx + rx * math.cos(-0.24), cy + ry * math.sin(-0.24)), 3.0, (255, 255, 255, 190))
    return over(*layers, glint.layer())


# ───────────────────────────── Bocas ─────────────────────────────

# boca pintada na cabeça neutra (sorriso fechado), apagada com pele antes de cada boca aberta
MOUTH_PATCH = ((862, 628), (880, 616), (932, 612), (975, 618), (1000, 628), (985, 652), (970, 668), (955, 682),
               (915, 684), (890, 667), (875, 650))
# anexo: (caixa, largura, altura, giro em graus, topo dos lábios no canvas)
BOARD_MOUTHS = {
    "mouth_open_small": ("mouth_open_small", 74.0, 60.0, 0.0, 616.0),
    "mouth_teeth_grin": ("mouth_teeth_grin", 112.0, 54.0, 0.0, 618.0),
    "mouth_open_wide": ("mouth_open_wide", 112.0, 74.0, 0.0, 616.0),
    "mouth_laugh": ("mouth_laugh", 102.0, 88.0, -3.0, 614.0),
    "mouth_round_o": ("mouth_round_o", 58.0, 76.0, 0.0, 616.0),
    "mouth_pursed": ("mouth_pursed", 76.0, 26.0, -5.0, 624.0),
}
MOUTH_CENTRE_X = 931.0
# cores das bocas do kit: lábios (o de cima mais escuro), céu da boca, língua, dentes e traço
INTERIOR, TONGUE, TEETH, MOUTH_LINE = (92, 31, 35), (182, 79, 75), (244, 237, 230), (10, 3, 3)
UPPER_LIP, LOWER_LIP = (104, 40, 32), (137, 56, 42)
LIPS_MATERIAL, INTERIOR_MATERIAL, TONGUE_MATERIAL, TEETH_MATERIAL = 1, 2, 3, 4
MOUTH_LINE_LUM = 52.0     # abaixo disto é traço na prancha (o céu da boca fica em ~67)
MOUTH_MIN_REGION = 120    # px do recorte: manchas menores (brilhos, ruído do JPEG) herdam a vizinha


def mouth_material(colour: np.ndarray) -> int:
    """Material de uma região da boca da prancha pela cor mediana."""
    r, g, b = colour
    lum = float(np.array([r, g, b], np.float32) @ LUMA)
    if lum > 185.0 and r - b < 60.0:
        return TEETH_MATERIAL
    if lum < 100.0:
        return INTERIOR_MATERIAL
    # a língua é rosada (verde perto do azul); o lábio é pêssego
    return TONGUE_MATERIAL if g - b < 22.0 else LIPS_MATERIAL


def recolour_mouth(rgba: np.ndarray) -> np.ndarray:
    """
    Cada região fechada pelo traço vira um material do kit inteiro (sem manchas), com o sombreado suavizado da prancha;
    o traço e os risquinhos dos dentes viram o traço do kit.
    """
    rgb = rgba[:, :, :3].astype(np.float32)
    lum = rgb @ LUMA
    opaque = rgba[:, :, 3] > 127
    light = cv2.erode((opaque & (lum > MOUTH_LINE_LUM)).astype(np.uint8), np.ones((3, 3), np.uint8))
    labels, count = ndimage.label(light)
    if count == 0:
        raise RigBuildError("boca da prancha sem área preenchida: confira as caixas BOARD_BOXES.")
    index = np.arange(1, count + 1)
    sizes = ndimage.sum_labels(light, labels, index)
    colours = np.stack([ndimage.median(rgb[:, :, k], labels, index) for k in range(3)], axis=1)
    materials = np.zeros(count + 1, np.uint8)
    references = np.zeros(count + 1, np.float32)
    for i, (size, colour) in enumerate(zip(sizes, colours), start=1):
        if size >= MOUTH_MIN_REGION:
            materials[i] = mouth_material(colour)
            references[i] = float(colour.astype(np.float32) @ LUMA)
    rows, cols = ndimage.distance_transform_edt(materials[labels] == 0, return_distances=False, return_indices=True)
    nearest = labels[rows, cols]
    material, ref_lum = materials[nearest], references[nearest]

    line_lum = 40.0
    weight = np.clip((ref_lum * 0.86 - lum) / np.maximum(ref_lum * 0.86 - line_lum, 1.0), 0.0, 1.0)
    # sombreado: média do brilho relativo só nos pixels de preenchimento (o traço não escurece a borda)
    fill_mask = (weight < 0.2).astype(np.float32)
    ratio = np.where(fill_mask > 0, lum / np.maximum(ref_lum, 1.0), 0.0).astype(np.float32)
    blurred = cv2.GaussianBlur(ratio, (0, 0), 2.0)
    support = cv2.GaussianBlur(fill_mask, (0, 0), 2.0)
    shade = np.clip(np.where(support > 0.05, blurred / np.maximum(support, 0.05), 1.0), 0.9, 1.1)

    # o traço de contorno da boca (a maior parte; o risquinho sob o lábio não conta para decidir o lábio de cima)
    labels, count = ndimage.label(opaque)
    sizes = ndimage.sum_labels(opaque, labels, np.arange(1, count + 1))
    main = labels == int(np.argmax(sizes)) + 1
    opening = main & (((material != LIPS_MATERIAL) & (weight < 0.5)) | (weight > 0.8))
    rows, _ = ndimage.distance_transform_edt(~opening, return_distances=False, return_indices=True)
    upper = np.clip((rows - np.arange(rgb.shape[0])[:, None]) / 6.0 + 0.5, 0.0, 1.0)[:, :, None]
    lips = np.array(LOWER_LIP, np.float32) * (1.0 - upper) + np.array(UPPER_LIP, np.float32) * upper

    targets = np.stack([lips, np.full_like(rgb, INTERIOR), np.full_like(rgb, TONGUE), np.full_like(rgb, TEETH)])
    fill = np.take_along_axis(targets, (material.astype(np.int64) - 1)[None, :, :, None].repeat(3, axis=3), axis=0)[0]
    out = fill * shade[:, :, None] * (1.0 - weight[:, :, None]) + np.array(MOUTH_LINE, np.float32) * weight[:, :, None]
    return np.dstack([out.round().clip(0, 255), rgba[:, :, 3]]).astype(np.uint8)


def mouth_skin(head: Layer) -> Layer:
    """Retalho de pele da cabeça neutra sem a boca pintada: um plano de cor ajustado à pele em volta."""
    x, y, w, h = MOUTH_RECT
    crop = to_straight_u8(render_region(Region("skin", "head", MOUTH_RECT, (0.0, 0.0)), {"head": head}))
    points = np.array(MOUTH_PATCH, np.int32) - (x, y)
    hole = np.zeros((h, w), np.uint8)
    cv2.fillPoly(hole, [points], 255, lineType=cv2.LINE_AA)
    mask = hole > 127
    lum = crop[:, :, :3].astype(np.float32) @ LUMA
    around = cv2.dilate(hole, np.ones((27, 27), np.uint8)) > 127
    around &= ~(cv2.dilate(hole, np.ones((5, 5), np.uint8)) > 127)
    around &= (crop[:, :, 3] > 250) & (lum > 60)
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float64)
    xx, yy = xx / w - 0.5, yy / h - 0.5
    basis = np.stack([np.ones_like(xx), xx, yy, xx * xx, xx * yy, yy * yy], axis=2)
    skin = crop[:, :, :3].astype(np.float64)
    weights = np.ones(int(around.sum()))
    for _ in range(3):  # reponderado: sombras e traços vizinhos quase não puxam o ajuste
        coefficients, *_ = np.linalg.lstsq(basis[around] * weights[:, None], skin[around] * weights[:, None],
                                           rcond=None)
        error = np.linalg.norm(skin[around] - basis[around] @ coefficients, axis=1)
        weights = 1.0 / (1.0 + (error / 6.0) ** 2)
    painted = skin.copy()
    painted[mask] = (basis[mask] @ coefficients).clip(0, 255)
    soft = cv2.GaussianBlur(cv2.dilate(hole, np.ones((11, 11), np.uint8)).astype(np.float32), (0, 0), 2.0)
    alpha = np.minimum(soft, crop[:, :, 3].astype(np.float32))
    patch = np.dstack([painted.round(), alpha.round()]).clip(0, 255).astype(np.uint8)
    return Layer(premultiply(patch), x, y)


def board_mouth(board: Board, name: str) -> Layer:
    """Boca da prancha recolorida, na largura e altura do rosto, com o topo dos lábios na altura da boca fechada."""
    box, width, height, turn_deg, top = BOARD_MOUTHS[name]
    art = recolour_mouth(board.cut(box, every_part=True))
    solid = art[:, :, 3] > 127
    labels, count = ndimage.label(solid)
    sizes = ndimage.sum_labels(solid, labels, np.arange(1, count + 1))
    rows, cols = np.nonzero(labels == int(np.argmax(sizes)) + 1)
    source_top = (float(cols.min() + cols.max()) / 2.0, float(rows.min()))
    sx = width / float(cols.max() - cols.min() + 1)
    sy = height / float(rows.max() - rows.min() + 1)
    matrix = axis_matrix(source_top, 0.0, (MOUTH_CENTRE_X, top), turn_deg, sx, sy)
    return transform(Layer(premultiply(art), 0, 0), matrix)


# ───────────────────────────── Peças do rig ─────────────────────────────

MIRRORED_SPREAD_AXIS = -117.2     # 180 - axis_deg da hand_spread_l do kit (mão direita aberta sem a prancha)
FIST_SKIN = (156, 82, 54)         # pele da mão fechada do kit, um pouco mais clara que a da Bia


def tone(layer: Layer, source: tuple[int, int, int], target: tuple[int, int, int]) -> Layer:
    """Iguala o tom de pele sem mexer no traço."""
    rgba = straight(layer)
    lum = rgba[:, :, :3] @ LUMA
    skin = np.clip((lum - 35.0) / 40.0, 0.0, 1.0)[:, :, None]
    ratio = np.array(target, np.float32) / np.array(source, np.float32)
    rgba[:, :, :3] *= 1.0 + (ratio - 1.0) * skin
    return Layer(premultiply(rgba.round().clip(0, 255).astype(np.uint8)), layer.x, layer.y)


def derive(pieces: Kit, board: Board) -> tuple[dict[str, Layer], dict[str, tuple[str, ...]]]:
    """
    Todas as peças do rig (nome sem prefixo) como camadas no canvas e de onde cada desenho saiu (peças do kit ou
    BOARD_SOURCE). Peça repintada à mão entra como o artista deixou: a prancha e os retoques só substituem peça intacta.
    """
    out = {name.removeprefix(PREFIX): layer for name, layer in pieces.layers.items()}
    used: dict[str, tuple[str, ...]] = {name: (name,) for name in out}

    def replaceable(name: str) -> bool:
        return piece(name) not in pieces.intact or pieces.is_generated(name)

    def put(name: str, layer: Layer, *sources: str) -> None:
        out[name] = layer
        used[name] = tuple(dict.fromkeys(sources))

    for name, redraw in (("prop_seed_notebook", redraw_notebook), ("backpack", volume_backpack),
                         ("eyelid__closed", closed_eyelid)):
        if pieces.is_generated(name):
            put(name, redraw(pieces), name)
    for name in ("hand_r", "hand_relaxed_l"):
        if pieces.is_generated(name):
            put(name, defringe(pieces.get(name), LINE), name)
    for name in HEADS.values():
        if piece(name) in pieces.intact and pieces.is_generated(name):
            put(name, clean_hair_edge(pieces.get(name)), name)
    if pieces.is_generated("hips_overalls"):
        put("hips_overalls", outline_left_edge(pieces.get("hips_overalls"), HIP_EDGE), "hips_overalls")

    for side in ("l", "r"):
        if replaceable(f"arm_{side}_upper"):
            put(f"arm_{side}_upper", board_upper_arm(board, side), BOARD_SOURCE)
        if replaceable(f"arm_{side}_fore"):
            put(f"arm_{side}_fore", board_forearm(board, side), BOARD_SOURCE)

    put("hand_point_l", board_hand(board, "hand_point_l"), BOARD_SOURCE)
    for name in ("hand_open_l", "hand_spread_l", "hand_thumbsup_l"):
        if replaceable(name):
            put(name, board_hand(board, name), BOARD_SOURCE)
        else:
            put(name, alternative(pieces, name), name)
    record = pieces.records[piece("hand_relaxed_l")]
    out["hand_relaxed_l"] = turn(out["hand_relaxed_l"], tuple(record["pivot_canvas"]), record["rotation_to_rest_deg"])
    fist = alternative(pieces, "hand_fist_r")
    put("hand_fist_r", tone(fist, FIST_SKIN, SKIN) if pieces.is_generated("hand_fist_r") else fist, "hand_fist_r")

    wrist_l, wrist_r = JOINTS["wrist_l"], JOINTS["wrist_r"]
    if replaceable("hand_spread_l"):
        put("hand_spread_r", board_hand(board, "hand_spread_r"), BOARD_SOURCE)
    else:  # a mão esquerda repintada vale também para a direita: espelhada em torno do punho e levada ao punho direito
        pivot = pieces.records[piece("hand_spread_l")]["pivot_canvas"]
        flipped = mirror(pieces.get("hand_spread_l"), pivot[0])
        moved = Layer(flipped.pixels, flipped.x + wrist_r[0] - pivot[0], flipped.y + wrist_r[1] - pivot[1])
        put("hand_spread_r", turn(moved, wrist_r, wrap_degrees(BIND_FORE["r"] - MIRRORED_SPREAD_AXIS)),
            "hand_spread_l")

    skin = mouth_skin(pieces.get("head_base__closed"))
    for name in BOARD_MOUTHS:
        if replaceable(name):
            put(name, over(skin, board_mouth(board, name)), "head_base__closed", BOARD_SOURCE)
    if replaceable("head_startled"):
        put("head_startled", over(out["head_base__closed"], pieces.get("eyes_startled"), out["mouth_round_o"]),
            "head_base__closed", "eyes_startled", *used["mouth_round_o"])
    # o lápis atrás da orelha entra em todas as cabeças (nenhum olho nem boca passa por cima dele)
    for name in HEADS.values():
        put(name, over(out[name], pieces.get("pencil")), *used[name], "pencil")

    put("hair_puffs", board_puffs(board), BOARD_SOURCE)
    if replaceable("glasses"):
        put("glasses", board_glasses(board), BOARD_SOURCE)

    # o mesmo caderno, pendurado pela borda de cima na mão direita
    book = turn(out["prop_seed_notebook"], wrist_l, 7.0)
    dx, dy = wrist_r[0] - wrist_l[0] - 16, wrist_r[1] - wrist_l[1] + 238
    put("prop_seed_notebook_r", Layer(book.pixels, book.x + dx, book.y + dy), "prop_seed_notebook")
    return out, used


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
# Marias-chiquinhas, colunas: borda esquerda, amarra esquerda, atrás da cabeça e borda direita (a de longe quase só
# segue a cabeça, com um balanço leve)
PUFFS_WEIGHTS = ((1.0, 0.8, 0.0, 0.12), (1.0, 0.0, 0.0, 0.08), (1.0, 0.9, 0.0, 0.05))
PUFFS_SPLIT_X = 850  # canvas: entre as duas, escondido pela cabeça


def build_meshes() -> list[dict]:
    torso, hips = BONE_INDEX["torso"], BONE_INDEX["hips"]
    head, puff = BONE_INDEX["head"], BONE_INDEX["hair_puff"]
    thirds = [0.0, 1.0 / 3.0, 2.0 / 3.0, 1.0]
    # a barra do tronco fica no quadril: a respiração estica o macacão em vez de descolá-lo do cós
    torso_rows = [((torso, 1.0),), ((torso, 1.0),), ((torso, 0.5), (hips, 0.5)), ((hips, 1.0),)]
    x, y, w, h = REGION_BY_ID[region_id("hair_puff")].rect
    px, py, pw, ph = REGION_BY_ID[region_id("hair_puffs")].rect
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
        grid_mesh("hair_puffs", region_id("hair_puffs"),
                  [0.0, number((tie_x - px) / pw, 5), number((PUFFS_SPLIT_X - px) / pw, 5), 1.0],
                  [0.0, number((tie_y - py) / ph, 5), 1.0],
                  lambda r, c: influences((puff, PUFFS_WEIGHTS[r][c]), (head, 1.0 - PUFFS_WEIGHTS[r][c]))),
        # leve: só a maria-chiquinha de perto balança; a amarra e o resto ficam presos à cabeça
        grid_mesh("hair_puffs_q", region_id("hair_puffs"), [0.0, number((tie_x - px) / pw, 5), 1.0], [0.0, 1.0],
                  lambda r, c: influences((puff, 1.0 if c == 0 else 0.0), (head, 0.0 if c == 0 else 1.0))),
        quad_mesh("head", "head_base__closed", "head"),
        quad_mesh("mouth", "mouth_closed_smile", "head"),
        quad_mesh("eyes", "eyes_neutral", "head"),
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
        "looks": LOOKS,
        "clips": CLIPS,
        "meshes": build_meshes(),
    }


# ───────────────────────────── Autoconferência ─────────────────────────────


ID_RE = re.compile(r"[a-z0-9]+(_[a-z0-9]+)*")   # ToonAtlasNaming.IsValidId
MAX_ID_LENGTH = 96


def visible_vertices(rig: dict, state_name: str, tier: str, look: str | None = None) -> int:
    """Vértices desenhados no pior caso do estado (inclui a pálpebra quando a cabeça pisca), com o look dado."""
    counts = {m["id"]: len(m["vertices"]) // 2 for m in rig["meshes"]}
    slots = {s["id"]: s["attachments"] for s in rig["slots"]}
    chosen = dict(rig["states"][state_name])
    chosen.update(rig.get("looks", {}).get(look, {}))
    chosen = {slot: name for slot, name in chosen.items() if name is not None}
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
    for look, overrides in rig.get("looks", {}).items():
        for slot_id, name in overrides.items():
            if slot_id not in attachments or (name is not None and name not in attachments[slot_id]):
                problems.append(f"look {look}: anexo inexistente {slot_id}={name}.")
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
            for look in (None, *rig.get("looks", {})):
                for tier, limit in TIER_VERTEX_BUDGET.items():
                    used = visible_vertices(rig, state_name, tier, look)
                    if used > limit:
                        problems.append(f"estado {state_name} ({look or 'padrão'}) no tier {tier}: {used} vértices "
                                        f"visíveis (limite {limit}).")
    return problems


# ───────────────────────────── Proveniência ─────────────────────────────

def c2pa_info(raw: bytes) -> dict:
    kinds = [k.decode() for k in (b"compositeWithTrainedAlgorithmicMedia", b"trainedAlgorithmicMedia")
             if re.search(rb"(?<![A-Za-z])" + k, raw)]
    generator = re.search(rb"Google Generative AI", raw)
    manifest = b"caBX" in raw or (raw.startswith(b"\xff\xd8") and b"c2pa" in raw)  # PNG (caBX) ou JPEG (JUMBF)
    return {"c2pa": manifest, "c2pa_generator": generator.group(0).decode() if generator else None,
            "c2pa_digital_source_types": kinds}


def build_provenance(pieces: Kit, board: Board, used: dict[str, tuple[str, ...]], out_art: Path) -> dict:
    poses: dict[str, dict] = {}
    regions = []
    for region in REGIONS:
        entries = []
        for source in used[region.source]:
            if source == BOARD_SOURCE:
                entries.append({"path": display_path(board.path), "sha256": board.sha256, "c2pa": board.c2pa})
                continue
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
            "das poses originais). Os masters abaixo são derivados determinísticos das peças e da prancha de recortes "
            "L6-RIG-BIA (braços, mãos, marias-chiquinhas, óculos e bocas)."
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

    pieces = board = used = None
    if args.from_masters:
        masters = read_masters(args.out_art)
    else:
        pieces, board = Kit(), Board()
        layers, used = derive(pieces, board)
        masters, clipping = render_masters(layers)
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
        provenance = build_provenance(pieces, board, used, args.out_art)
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
