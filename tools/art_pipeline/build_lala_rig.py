#!/usr/bin/env python3
"""
WBS 0.5 — Gerador do rig 2D texturizado da Lalá (Lote 2): masters por região, lala.rig.json, job do atlas e exportações.

Entrada (somente leitura; é a única cópia da arte retocada):
  assets/art/_inbox_raw/lote2_krita_review/03_lala_rig_pecas_modulares/
  assets/art/_inbox_raw/lote2_krita_review/04_lala_expressoes_e_bicos/

Saídas (determinísticas: mesmas entradas => mesmos bytes):
  1. assets/art/characters/lala/rig/<região>.png    masters versionados, 1 px = 1 px do canvas idle (4x o lógico)
  2. assets/art/characters/lala/rig/lala.rig.json   ossos, IK, topete, slots, estados, clipes e malhas UV
  3. art/jobs/lala_rig.job.json                     job do AlphaKids.AtlasPacker (contexto lala_rig)
  4. art/export_lala_rig/<e>x/<id>@<e>x.png         exportações (alfa direto, RGB=0 onde A=0, sem bleed)

Uso (na raiz do repositório):
  python tools/art_pipeline/build_lala_rig.py
  python tools/art_pipeline/build_lala_rig.py --from-masters    (refaz 2 a 4 a partir dos masters, sem _inbox_raw)

Coordenadas:
  canvas  = px do desenho chr_lala_pose_idle.png (695x1024; x para a direita, y para baixo);
  unidade = (canvas - pivô do chão (431, 928)) * 0,25: espaço de "bind" das malhas e ossos (Lalá olhando para a direita).

As transformações peça -> canvas foram medidas uma única vez (registro SIFT + alinhamento das cabeças pelo anel do olho)
e ficam fixas em PIECES. Se uma peça for reexportada com outro tamanho ou enquadramento, o gerador para com erro.

Retoques derivados, só onde a arte sozinha deixa corte ou vão (as constantes abaixo dizem onde): pálpebra fechada, bico
fechado, recortes do pescoço, toco e borda do tronco, retalho de asa sob a cauda, queixo da cabeça de vitória, contorno
nos cortes de borda das cabeças e acabamento do poleiro. Peça retocada de novo => conferir essas constantes.
"""
from __future__ import annotations

import argparse
import json
import math
import re
import sys
from dataclasses import dataclass
from pathlib import Path

import cv2
import numpy as np
from PIL import Image

from promote_lote1_to_art_library import voronoi_bleed

REPO_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_REVIEW = REPO_ROOT / "assets" / "art" / "_inbox_raw" / "lote2_krita_review"
DEFAULT_OUT_ART = REPO_ROOT / "assets" / "art" / "characters" / "lala" / "rig"
DEFAULT_EXPORT = REPO_ROOT / "art" / "export_lala_rig"
DEFAULT_JOB = REPO_ROOT / "art" / "jobs" / "lala_rig.job.json"
DEFAULT_SCALES = "0.5,1,1.5,2"
RIG_FILE_NAME = "lala.rig.json"
ATLAS_CONTEXT = "lala_rig"
RIG_ID = "lala_textured"

# ───────────────────────────── Espaço do canvas e do rig ─────────────────────────────

CANVAS_WIDTH, CANVAS_HEIGHT = 695, 1024
GROUND_PIVOT = (431, 928)
UNITS_PER_PX = 0.25  # 1 unidade lógica = 4 px do canvas
MASTER_PX_PER_UNIT = 4

MAX_RIG_VERTICES = 220  # TexturedMeshRig2D.MaxRigVerticesIsoBudget
TIER_VERTEX_LIMITS = {"LOW": 28, "MEDIUM": 40, "HIGH": 84}
MAX_DRAWING_SIDE = 2048  # ToonAtlasLimits.MaxLogicalDrawingSize

# ───────────────────────────── Peças retocadas (REV) ─────────────────────────────

P3 = "03_lala_rig_pecas_modulares/"
P4 = "04_lala_expressoes_e_bicos/"


@dataclass(frozen=True)
class Piece:
    """Peça retocada e a transformação canvas = (sx*px + tx, sy*py + ty), com px no centro do pixel."""

    rel: str
    size: tuple[int, int]
    sx: float = 0.0
    sy: float = 0.0
    tx: float = 0.0
    ty: float = 0.0


PIECES: dict[str, Piece] = {
    "head_base": Piece(P3 + "chr_lala_head_base.png", (2174, 1920), 0.18486, 0.18486, 293.06, 122.93),
    "head_neutral": Piece(P4 + "chr_lala_head_neutral.png", (1920, 2080), 0.21629, 0.21629, 279.67, 0.16),
    "head_victory": Piece(P4 + "chr_lala_head_victory.png", (2112, 1902), 0.23355, 0.23355, 273.92, -20.76),
    "head_gentle_doubt": Piece(P4 + "chr_lala_head_gentle_doubt.png", (1946, 2048), 0.22097, 0.22097, 284.36, -0.01),
    # espelhada (a arte olha para a esquerda)
    "head_incentive": Piece(P4 + "chr_lala_head_incentive.png", (1914, 2112), -0.21794, 0.21794, 696.09, 0.04),
    "head_startled": Piece(P4 + "chr_lala_head_startled.png", (1952, 2048), 0.23243, 0.23243, 268.54, -13.15),
    "head_courageous": Piece(P4 + "chr_lala_head_courageous.png", (1920, 2072), 0.22218, 0.22218, 280.31, -0.08),
    "crest_tuft": Piece(P3 + "chr_lala_crest_tuft.png", (1980, 2048), 0.12021, 0.12021, 280.02, -0.29),
    "torso_belly": Piece(P3 + "chr_lala_torso_belly.png", (1854, 2240), 0.17414, 0.17414, 318.08, 412.92),
    "tail_fan": Piece(P3 + "chr_lala_tail_fan.png", (2078, 1920), 0.16977, 0.16977, 0.15, 697.81),
    "legs_anklet_compass": Piece(P3 + "chr_lala_legs_anklet_compass.png", (2294, 1792), 0.11723, 0.11723, 292.95, 727.92),
    "wing_front_folded": Piece(P3 + "chr_lala_wing_front_folded.png", (1856, 2148), 0.16050, 0.16050, 164.96, 428.09),
    "wing_front_open": Piece(P3 + "chr_lala_wing_front_open.png", (2152, 1856), 0.35152, 0.35152, -303.39, 41.35),
    "wing_back_open": Piece(P3 + "chr_lala_wing_back_open.png", (2176, 1846), 0.29107, 0.29107, 489.33, 134.63),
    # espelhada: a asa que aponta é a asa de trás
    "wing_far_point": Piece(P3 + "chr_lala_wing_point.png", (2166, 1856), -0.17527, 0.17527, 886.67, 334.58),
    "prop_compass_open": Piece(P3 + "chr_lala_prop_compass_open.png", (1664, 2394), 0.11536, 0.11536, 644.02, 354.29),
    # poleiro: não usa o canvas; é espelhado e escalado para PERCH_LOGICAL
    "perch": Piece(P3 + "chr_lala_perch_wood_sign.png", (1982, 1996)),
}

# ───────────────────────────── Regiões do atlas lala_rig ─────────────────────────────

HEAD_RECT = (268, -20, 500, 500)
PERCH_REGION_ID = "chr_lala_prop_perch_wood_sign"
PERCH_LOGICAL = (230, 232)
PERCH_PIVOT = (154.0, 110.0)  # topo da tábua, em px lógicos da região (já espelhada)


@dataclass(frozen=True)
class Region:
    """Região do atlas = retângulo fixo do canvas (x, y, w, h); o alinhamento fica "assado" e os UVs são frações puras."""

    id: str
    file: str
    rect: tuple[int, int, int, int]
    pivot_canvas: tuple[float, float]

    @property
    def logical_size(self) -> tuple[int, int]:
        return self.rect[2] // MASTER_PX_PER_UNIT, self.rect[3] // MASTER_PX_PER_UNIT

    @property
    def pivot_logical(self) -> tuple[float, float]:
        x, y, _, _ = self.rect
        return (
            round((self.pivot_canvas[0] - x) / MASTER_PX_PER_UNIT, 3),
            round((self.pivot_canvas[1] - y) / MASTER_PX_PER_UNIT, 3),
        )


HEAD_PIVOT = (465.0, 380.0)

REGIONS: tuple[Region, ...] = (
    Region("chr_lala_head_base_open", "chr_lala_head_base__open.png", HEAD_RECT, HEAD_PIVOT),
    Region("chr_lala_head_base_closed", "chr_lala_head_base__closed.png", HEAD_RECT, HEAD_PIVOT),
    Region("chr_lala_head_victory", "chr_lala_head_victory.png", HEAD_RECT, HEAD_PIVOT),
    Region("chr_lala_head_gentle_doubt", "chr_lala_head_gentle_doubt.png", HEAD_RECT, HEAD_PIVOT),
    Region("chr_lala_head_incentive", "chr_lala_head_incentive.png", HEAD_RECT, HEAD_PIVOT),
    Region("chr_lala_head_startled", "chr_lala_head_startled.png", HEAD_RECT, HEAD_PIVOT),
    Region("chr_lala_head_courageous", "chr_lala_head_courageous.png", HEAD_RECT, HEAD_PIVOT),
    Region("chr_lala_eyelid_closed", "chr_lala_eyelid__closed.png", (410, 220, 96, 100), (458.0, 270.0)),
    Region("chr_lala_crest_tuft", "chr_lala_crest_tuft.png", (280, 0, 240, 248), (395.0, 165.0)),
    Region("chr_lala_torso_belly", "chr_lala_torso_belly.png", (316, 396, 328, 408), (455.0, 560.0)),
    Region("chr_lala_tail_fan", "chr_lala_tail_fan.png", (0, 696, 356, 328), (295.0, 745.0)),
    Region("chr_lala_legs_anklet_compass", "chr_lala_legs_anklet_compass.png", (292, 728, 272, 212), (431.0, 928.0)),
    Region("chr_lala_wing_front_folded", "chr_lala_wing_front_folded.png", (164, 428, 300, 348), (385.0, 485.0)),
    Region("chr_lala_wing_far_point", "chr_lala_wing_far_point.png", (504, 334, 384, 328), (545.0, 520.0)),
    Region("chr_lala_wing_front_open", "chr_lala_wing_front_open.png", (-304, 40, 760, 656), (385.0, 485.0)),
    Region("chr_lala_wing_back_open", "chr_lala_wing_back_open.png", (488, 132, 636, 540), (540.0, 500.0)),
    Region("chr_lala_prop_compass_open", "chr_lala_prop_compass_open.png", (644, 352, 192, 280), (740.0, 520.0)),
)
PERCH_FILE = "chr_lala_prop_perch_wood_sign.png"
REGION_BY_ID = {r.id: r for r in REGIONS}

# região "lisa" (só transformação) -> peça
PLAIN_REGIONS = {
    "chr_lala_crest_tuft": "crest_tuft",
    "chr_lala_legs_anklet_compass": "legs_anklet_compass",
    "chr_lala_wing_front_folded": "wing_front_folded",
    "chr_lala_wing_far_point": "wing_far_point",
    "chr_lala_wing_front_open": "wing_front_open",
    "chr_lala_wing_back_open": "wing_back_open",
    "chr_lala_prop_compass_open": "prop_compass_open",
}

# ───────────────────────────── Recortes do pescoço e bico fechado ─────────────────────────────

# Linhas (canvas) abaixo das quais o alfa da cabeça é zerado, para o pescoço "sentar" sobre o tronco.
NECK_BASE = [(200, 430), (353, 434), (393, 443), (447, 461), (500, 477), (545, 491), (571, 478), (589, 447), (800, 447)]
NECK_SOFT = [(200, 418), (345, 419), (420, 427), (470, 433), (590, 433), (610, 424), (800, 424)]
NECK_VICTORY = [(200, 414), (400, 415), (470, 418), (800, 418)]  # a arte acaba em y ≈ 423: esmaece antes

# A mandíbula aberta desce abaixo dessas linhas: dentro destes polígonos (canvas; a borda de baixo acompanha o
# contorno externo do bico) o alfa é preservado, senão o bico sai "cortado reto" quando a cabeça inclina.
BEAK_KEEP = {
    "chr_lala_head_gentle_doubt": [(508, 398), (512.5, 405), (520, 416), (527.5, 425), (536, 432), (545, 436.5),
                                   (552.5, 439), (560, 438.5), (566, 437), (572, 433.5), (579, 429.5), (586, 422),
                                   (592, 412), (590, 398)],
    "chr_lala_head_incentive": [(508, 398), (511, 403), (519, 414), (526, 424), (535, 433), (544, 439), (551, 441),
                                (560, 441.5), (567.5, 440), (574, 437), (579, 433), (586, 425.5), (592.5, 418),
                                (592, 398)],
    "chr_lala_head_startled": [(518, 398), (520, 402.5), (526, 412.5), (532.5, 421), (540, 431), (550, 439),
                               (560, 442), (567.5, 443), (575, 441.5), (579, 439.5), (583, 435.5), (589, 430.5),
                               (595, 422.5), (598, 398)],
    "chr_lala_head_courageous": [(512, 398), (516, 405), (522.5, 415), (530, 424.5), (539, 432), (549, 437.5),
                                 (557.5, 439.5), (567.5, 439), (576, 436.5), (582.5, 432), (590, 425), (597.5, 413),
                                 (598, 398)],
}

# Na "victory" a arte de origem termina (borda da imagem, y ≈ 423) no meio da mandíbula. O arco que falta é
# reconstruído: contorno externo (canvas), preenchimento pela última linha da arte e traço da espessura do bico.
VICTORY_CHIN_ARC = [(517, 418), (522, 427), (530, 433.5), (540, 438), (552, 440), (565, 439.5), (578, 437),
                    (590, 433), (600, 428), (608, 422), (612, 415)]
VICTORY_CHIN_CLOSE = [(606, 408), (530, 408)]
VICTORY_CHIN_INK = (34, 22, 30)
VICTORY_CHIN_STROKE = 8.0  # px do canvas
VICTORY_CHIN_SOURCE_ROW = 421

HEAD_CUTS = {  # região -> (peça, linha, suavização em px do canvas)
    "chr_lala_head_victory": ("head_victory", NECK_VICTORY, 10.0),
    "chr_lala_head_gentle_doubt": ("head_gentle_doubt", NECK_SOFT, 12.0),
    "chr_lala_head_incentive": ("head_incentive", NECK_SOFT, 12.0),
    "chr_lala_head_startled": ("head_startled", NECK_SOFT, 12.0),
    "chr_lala_head_courageous": ("head_courageous", NECK_SOFT, 12.0),
}

# A peça do tronco traz a asa pintada e termina num corte reto à esquerda (x = 318), pensado para ficar sob a asa.
# A borda vira uma rampa transparente (início, largura, em px do canvas), para não haver degrau sobre a cauda nem sobre
# a asa por baixo (vitória). Perto da ponta da asa (y a partir de 665, completo em 695) a rampa recebe os pixels da
# própria asa: quando ela gira e descobre esse canto, não abre um furo.
TORSO_LEFT_FEATHER = (317.5, 20.0)
TORSO_WING_FILL = (665.0, 30.0)
# Toco do pescoço: a peça começa em y = 413 (borda da arte) e passa do contorno da cabeça de bico fechado. O retângulo
# começa 16 px acima; essas linhas repetem a primeira linha inteira da arte, e até y = 440 o contorno direito é puxado
# para dentro do pescoço (y, x). Em repouso fica sob a cabeça; quando ela inclina, não sobra corte reto nem ponta.
TORSO_STUMP_CONTOUR = [(396, 584.0), (440, 583.5)]
TORSO_STUMP_SOURCE_ROW = 415
TORSO_STUMP_WARP = 36.0  # px à esquerda do contorno que absorvem o deslocamento
# Linhas da grade do tronco (y do canvas): a primeira cobre o toco; as demais mantêm as posições do tronco original.
TORSO_GRID_ROWS = (396.0, 412.0 + 392.0 / 3.0, 412.0 + 392.0 * 2.0 / 3.0, 804.0)
# Mesmo canto, à esquerda do tronco: um retalho da asa (x0, y0, x1, y1) fica guardado POR BAIXO, na cauda.
TAIL_WING_PATCH = (298, 697, 328, 724)  # y >= 696: o retângulo da cauda começa ali

# A arte das cabeças "victory" e "startled" encosta na borda da imagem (pontas do topete à esquerda, estrela e gotas
# à direita). Não há o que recuperar; o corte reto só ganha contorno, na cor do contorno vizinho, para parecer desenho.
CUT_EDGE_INK = {
    "head_victory": {"left": (29, 23, 39), "right": (177, 105, 33)},
    "head_startled": {"left": (36, 33, 48), "right": (51, 31, 30)},
}
CUT_EDGE_WIDTH = 26  # px da peça (~6 px do canvas, a espessura do contorno da arte)

# Máscara do bico fechado: dentro dela vale a cabeça "neutral"; fora, a head_base.
# A borda de baixo desce o bastante para cobrir o contorno da mandíbula ABERTA da head_base (senão sobra uma farpa).
BEAK_POLY = [(496, 168), (720, 168), (720, 420), (600, 424), (598, 439), (578, 439), (573, 440), (560, 440),
             (500, 448), (472, 420), (480, 378), (498, 336), (522, 300), (530, 275), (515, 210)]
BEAK_SIGMA = 1.2
# Contornos direitos do pescoço (y, x): à direita deles fica transparente. O colar de verdade é o da peça do tronco;
# sem isso sobram pontas do colar que vem desenhado junto com as duas cabeças.
CLOSED_NECK_CONTOUR = [(418, 585.0), (444, 583.5)]  # bico fechado (cabeça "neutral")
BASE_NECK_CONTOUR = [(444, 583.5), (470, 578.0)]  # head_base, aberta e fechada

# ───────────────────────────── Esqueleto, IK, topete, estados e clipes ─────────────────────────────

# (id, pai, posição no canvas). Índices 0..14 = LalaBoneId; 15..17 = topete.
BONES: tuple[tuple[str, int, tuple[int, int]], ...] = (
    ("root", -1, (431, 928)),
    ("pelvis", 0, (455, 710)),
    ("tail_base", 1, (295, 745)),
    ("tail_tip", 2, (60, 990)),
    ("leg_l", 1, (380, 740)),
    ("leg_r", 1, (500, 750)),
    ("spine_chest", 1, (455, 560)),
    ("wing_l_shoulder", 6, (385, 485)),
    ("wing_l_elbow", 7, (300, 610)),
    ("wing_l_tip", 8, (175, 765)),
    ("wing_r_shoulder", 6, (545, 520)),
    ("wing_r_elbow", 10, (689, 514)),
    ("wing_r_tip", 11, (841, 357)),
    ("neck", 6, (465, 435)),
    ("head", 13, (465, 380)),
    ("crest_root", 14, (395, 165)),
    ("crest_mid", 15, (360, 100)),
    ("crest_tip", 16, (320, 20)),
)

ROOT, PELVIS, TAIL_BASE, TAIL_TIP, SPINE = 0, 1, 2, 3, 6
WING_L_SHOULDER, WING_L_ELBOW, WING_R_SHOULDER, WING_R_ELBOW, WING_R_TIP = 7, 8, 10, 11, 12
HEAD, CREST_ROOT, CREST_MID, CREST_TIP = 14, 15, 16, 17

IK = {
    "farWing": {"upper": WING_R_SHOULDER, "lower": WING_R_ELBOW, "tip": WING_R_TIP, "bendClockwise": True,
                "minAngleDeg": -60, "maxAngleDeg": 15, "minReach": 0.80, "maxReach": 0.95, "halfLifeSeconds": 0.14},
}
CREST = {"root": CREST_ROOT, "mid": CREST_MID, "tip": CREST_TIP, "midLimitDeg": 7, "tipLimitDeg": 10, "liteLimitDeg": 5}

# (slot, ordem, {anexo: (malha, malha "lite" ou None, região)})
SLOTS: tuple[tuple[str, int, dict[str, tuple[str, str | None, str]]], ...] = (
    ("tail", 20, {"default": ("tail", "tail_q", "chr_lala_tail_fan")}),
    ("wing_far", 22, {"point": ("wing_far_point", "wing_far_point_q", "chr_lala_wing_far_point"),
                      "open": ("wing_back_open", None, "chr_lala_wing_back_open")}),
    ("legs", 40, {"default": ("legs", "legs_q", "chr_lala_legs_anklet_compass")}),
    ("wing_near_under", 45, {"folded": ("wing_near", "wing_near_q", "chr_lala_wing_front_folded")}),
    ("torso", 50, {"default": ("torso", "torso_q", "chr_lala_torso_belly")}),
    ("wing_near", 60, {"folded": ("wing_near", "wing_near_q", "chr_lala_wing_front_folded")}),
    ("head", 70, {"base_open": ("head_rigid", None, "chr_lala_head_base_open"),
                  "base_closed": ("head_rigid", None, "chr_lala_head_base_closed"),
                  "victory": ("head_crested", "head_crested_q", "chr_lala_head_victory"),
                  "gentle_doubt": ("head_crested", "head_crested_q", "chr_lala_head_gentle_doubt"),
                  "incentive": ("head_crested", "head_crested_q", "chr_lala_head_incentive"),
                  "startled": ("head_crested", "head_crested_q", "chr_lala_head_startled"),
                  "courageous": ("head_crested", "head_crested_q", "chr_lala_head_courageous")}),
    ("eyelid", 72, {"closed": ("eyelid", None, "chr_lala_eyelid_closed")}),
    ("crest", 74, {"default": ("crest", "crest_q", "chr_lala_crest_tuft")}),
    ("wing_near_open", 80, {"open": ("wing_front_open", None, "chr_lala_wing_front_open")}),
    ("prop", 90, {"compass": ("compass", None, "chr_lala_prop_compass_open")}),
)

# Estado (nome de LalaExpression) -> {slot: anexo}. "head": "base" = base_open ou base_closed (lip-sync).
# A pálpebra não entra nos estados: o runtime a desenha no piscar, só quando a cabeça é "base".
_BASE = {"tail": "default", "legs": "default", "torso": "default", "wing_near": "folded", "head": "base",
         "crest": "default"}
STATES: dict[str, dict[str, str]] = {
    "Neutral": dict(_BASE),
    "Speaking": dict(_BASE),
    "Encouraging": {"tail": "default", "wing_far": "point", "legs": "default", "torso": "default",
                    "wing_near": "folded", "head": "incentive"},
    "Victory": {"tail": "default", "wing_far": "open", "legs": "default", "wing_near_under": "folded",
                "torso": "default", "head": "victory", "wing_near_open": "open"},
    "GentleDoubt": {"tail": "default", "legs": "default", "torso": "default", "wing_near": "folded",
                    "head": "gentle_doubt", "prop": "compass"},
    "ComicStartle": {"tail": "default", "legs": "default", "torso": "default", "wing_near": "folded",
                     "head": "startled"},
}

CLIPS = [
    {"id": "idle", "expression": "Neutral", "loop": True},
    {"id": "greet", "expression": "Speaking", "trigger": "enter", "whileSpeaking": True, "maxSeconds": 6.0},
    {"id": "point_cta", "expression": "Encouraging", "trigger": "timer", "pointTarget": "cta_primary",
     "durationSeconds": 2.4, "firstDelaySeconds": 7.0, "repeatSeconds": 12.0},
    {"id": "cheer", "expression": "Victory", "trigger": "cta_pressed", "durationSeconds": 0.9},
    {"id": "startle", "expression": "ComicStartle", "trigger": "tap", "durationSeconds": 1.0},
    {"id": "doubt", "expression": "GentleDoubt", "trigger": "manual", "durationSeconds": 1.6},
]


class RigBuildError(Exception):
    """Falha que interrompe a geração (mensagem em português, pronta para o terminal)."""


# ───────────────────────────── Imagem: leitura, alfa e reamostragem ─────────────────────────────


def display_path(path: Path) -> str:
    """Caminho relativo ao repositório quando possível (nunca grava caminho absoluto em arquivo)."""
    try:
        return path.resolve().relative_to(REPO_ROOT).as_posix()
    except ValueError:
        return path.as_posix()


def load_piece(review: Path, key: str) -> np.ndarray:
    """Lê uma peça retocada (RGBA direto, uint8), conferindo existência e dimensões."""
    piece = PIECES[key]
    path = review / piece.rel
    if not path.is_file():
        raise RigBuildError(
            f"peça de origem ausente: {display_path(path)} (chave '{key}'). "
            "A arte retocada do Lote 2 é necessária; sem ela use --from-masters.")
    with Image.open(path) as im:
        if im.size != piece.size:
            raise RigBuildError(
                f"peça {display_path(path)} tem {im.size[0]}x{im.size[1]} px; esperado {piece.size[0]}x{piece.size[1]}. "
                "As transformações do rig valem só para o enquadramento medido: refaça o registro e atualize PIECES.")
        return np.array(im.convert("RGBA"), dtype=np.uint8)


def ink_cut_edges(rgba: np.ndarray, inks: dict[str, tuple[int, int, int]], width: int) -> np.ndarray:
    """Contorna o corte reto onde a arte encosta na borda esquerda/direita da imagem (não altera o alfa)."""
    out = rgba.copy()
    for side, ink in inks.items():
        view = out if side == "left" else out[:, ::-1]  # a borda cortada passa a ser a coluna 0
        cut_rows = view[:, 0, 3] > 128
        strip = view[:, :width]
        paint = cut_rows[:, None] & (strip[:, :, 3] > 0)
        strip[:, :, :3][paint] = ink
    return out


def premultiply(rgba: np.ndarray) -> np.ndarray:
    """uint8 RGBA direto -> float32 pré-multiplicado (0..255). Pixels transparentes zeram o RGB residual da arte."""
    out = rgba.astype(np.float32)
    out[:, :, :3] *= out[:, :, 3:4] / 255.0
    return out


def clamp_premultiplied(img: np.ndarray) -> np.ndarray:
    """Corta o ringing do Lanczos: alfa em 0..255 e cor nunca maior que o alfa."""
    np.clip(img[:, :, 3], 0.0, 255.0, out=img[:, :, 3])
    np.clip(img[:, :, :3], 0.0, img[:, :, 3:4], out=img[:, :, :3])
    return img


def lanczos_resize(premul: np.ndarray, size: tuple[int, int], box: tuple[float, float, float, float] | None = None) -> np.ndarray:
    """Reamostragem Lanczos canal a canal em ponto flutuante; 'box' é o recorte da origem (px, arestas)."""
    planes = []
    for c in range(4):
        plane = Image.fromarray(np.ascontiguousarray(premul[:, :, c]))
        planes.append(np.asarray(plane.resize(size, Image.Resampling.LANCZOS, box=box), dtype=np.float32))
    return clamp_premultiplied(np.stack(planes, axis=2))


def render_piece(premul: np.ndarray, piece: Piece, rect: tuple[int, int, int, int]) -> np.ndarray:
    """
    Desenha a peça no retângulo do canvas (1 px de saída = 1 px do canvas) com um único Lanczos sub-pixel.
    canvas_c = s*P_c + t (centros de pixel) => aresta da peça P_e = (X_e - 0.5 - t)/s + 0.5 para a aresta X_e do retângulo.
    """
    x, y, w, h = rect
    xa = (x - 0.5 - piece.tx) / piece.sx + 0.5
    xb = (x + w - 0.5 - piece.tx) / piece.sx + 0.5
    ya = (y - 0.5 - piece.ty) / piece.sy + 0.5
    yb = (y + h - 0.5 - piece.ty) / piece.sy + 0.5
    x0, x1 = min(xa, xb), max(xa, xb)
    y0, y1 = min(ya, yb), max(ya, yb)

    # Margem transparente: a caixa precisa caber na imagem e a borda da peça deve virar transparência suave.
    src_h, src_w = premul.shape[:2]
    support = int(math.ceil(3.0 / min(1.0, abs(piece.sx), abs(piece.sy)))) + 4
    left = max(0, int(math.ceil(-x0))) + support
    top = max(0, int(math.ceil(-y0))) + support
    right = max(0, int(math.ceil(x1 - src_w))) + support
    bottom = max(0, int(math.ceil(y1 - src_h))) + support
    padded = np.pad(premul, ((top, bottom), (left, right), (0, 0)))

    out = lanczos_resize(padded, (w, h), (x0 + left, y0 + top, x1 + left, y1 + top))
    if piece.sx < 0:
        out = out[:, ::-1]
    return np.ascontiguousarray(out)


def neck_mask(rect: tuple[int, int, int, int], line: list[tuple[int, int]], feather: float) -> np.ndarray:
    """1 acima da polilinha do pescoço, 0 abaixo, com transição linear de 'feather' px (coordenadas do canvas)."""
    x, y, w, h = rect
    columns = np.arange(x, x + w, dtype=np.float64)
    y_line = np.interp(columns, [p[0] for p in line], [p[1] for p in line])
    rows = np.arange(y, y + h, dtype=np.float64)[:, None]
    return np.clip((y_line[None, :] - rows) / feather + 0.5, 0.0, 1.0).astype(np.float32)[:, :, None]


def polygon_mask(rect: tuple[int, int, int, int], polygon: list[tuple[int, int]], sigma: float) -> np.ndarray:
    """Polígono (coordenadas do canvas) preenchido e desfocado (gaussiano), em 0..1."""
    x, y, w, h = rect
    mask = np.zeros((h, w), np.uint8)
    cv2.fillPoly(mask, [np.array([(px - x, py - y) for px, py in polygon], np.int32)], 255)
    return cv2.GaussianBlur(mask.astype(np.float32) / 255.0, (0, 0), sigma)[:, :, None]


SUPERSAMPLE = 4


def supersampled_polygon(rect: tuple[int, int, int, int], polygon: list[tuple[float, float]]) -> np.ndarray:
    """Polígono (canvas, coordenadas de centro de pixel) preenchido em SUPERSAMPLE x a resolução do retângulo."""
    x, y, w, h = rect
    mask = np.zeros((h * SUPERSAMPLE, w * SUPERSAMPLE), np.uint8)
    points = [(round((px - x + 0.5) * SUPERSAMPLE - 0.5), round((py - y + 0.5) * SUPERSAMPLE - 0.5))
              for px, py in polygon]
    cv2.fillPoly(mask, [np.array(points, np.int32)], 255)
    return mask


def coverage(mask: np.ndarray) -> np.ndarray:
    """Reduz a máscara superamostrada à cobertura 0..1 por pixel (h, w, 1)."""
    size = (mask.shape[1] // SUPERSAMPLE, mask.shape[0] // SUPERSAMPLE)
    return (cv2.resize(mask, size, interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0)[:, :, None]


def restore_victory_chin(head: np.ndarray, rect: tuple[int, int, int, int]) -> np.ndarray:
    """Reconstrói a parte de baixo da mandíbula da cabeça "victory", cortada pela borda da arte de origem."""
    x, y, w, h = rect
    chin = supersampled_polygon(rect, VICTORY_CHIN_ARC + VICTORY_CHIN_CLOSE)
    rows = (np.arange(h, dtype=np.float64) + y)[:, None, None]

    # preenchimento: a última linha inteira da arte, repetida para baixo, só onde falta pixel
    source_row = min(max(VICTORY_CHIN_SOURCE_ROW - y, 0), h - 1)
    fill = np.broadcast_to(head[source_row:source_row + 1], head.shape)
    weight = coverage(chin) * (rows > VICTORY_CHIN_SOURCE_ROW)
    out = head * (1.0 - weight) + fill * weight

    # traço: faixa interna do polígono, apenas na parte de baixo (nunca no fechamento de cima)
    radius = int(round(VICTORY_CHIN_STROKE * SUPERSAMPLE))
    kernel = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * radius + 1, 2 * radius + 1))
    band = cv2.subtract(chin, cv2.erode(chin, kernel))
    stroke = coverage(band) * np.clip((rows - 415.0) / 4.0, 0.0, 1.0)
    ink = np.array((*VICTORY_CHIN_INK, 255), np.float32)
    return out * (1.0 - stroke) + ink * stroke


def fit_neck_stump(torso: np.ndarray, rect: tuple[int, int, int, int]) -> np.ndarray:
    """Estende o toco do pescoço para cima e encaixa o contorno direito dentro do contorno do pescoço da cabeça."""
    x, y, w, h = rect
    out = torso.copy()
    columns = np.arange(x, x + w, dtype=np.float64)
    top, bottom = TORSO_STUMP_CONTOUR[0][0], TORSO_STUMP_CONTOUR[-1][0]
    for canvas_y in range(max(top, y), min(bottom + 1, y + h)):
        source_row = max(canvas_y, TORSO_STUMP_SOURCE_ROW) - y
        if not 0 <= source_row < h:
            continue
        row = torso[source_row]
        neck = np.nonzero((row[:, 3] > 128.0) & (columns < 600.0))[0]
        if neck.size == 0:
            continue
        contour = float(np.interp(canvas_y, [p[0] for p in TORSO_STUMP_CONTOUR], [p[1] for p in TORSO_STUMP_CONTOUR]))
        shift = max(0.0, columns[neck[-1]] - contour)
        t = np.clip((columns - (contour - TORSO_STUMP_WARP)) / TORSO_STUMP_WARP, 0.0, 1.0)
        source_x = columns + shift * t * t * (3.0 - 2.0 * t)
        warped = np.stack([np.interp(source_x, columns, row[:, c]) for c in range(4)], axis=1)
        warped[columns > contour + 6.0] = 0.0  # nada passa do contorno (nem o colar da linha de origem)
        out[canvas_y - y] = warped
    return out


def left_feather(rect: tuple[int, int, int, int], start: float, width: float) -> np.ndarray:
    """0 à esquerda de 'start', 1 depois de 'start + width', com rampa suave (smoothstep)."""
    x, _, w, h = rect
    t = np.clip((np.arange(x, x + w, dtype=np.float64) - start) / width, 0.0, 1.0)
    return np.broadcast_to((t * t * (3.0 - 2.0 * t)).astype(np.float32)[None, :, None], (h, w, 1))


def lower_ramp(rect: tuple[int, int, int, int], start: float, height: float) -> np.ndarray:
    """0 acima de 'start', 1 abaixo de 'start + height', com rampa suave (smoothstep)."""
    _, y, w, h = rect
    t = np.clip((np.arange(y, y + h, dtype=np.float64) - start) / height, 0.0, 1.0)
    return np.broadcast_to((t * t * (3.0 - 2.0 * t)).astype(np.float32)[:, None, None], (h, w, 1))


def box_mask(rect: tuple[int, int, int, int], box: tuple[int, int, int, int], sigma: float) -> np.ndarray:
    """Retângulo (coordenadas do canvas) preenchido e desfocado, em 0..1."""
    x0, y0, x1, y1 = box
    return polygon_mask(rect, [(x0, y0), (x1, y0), (x1, y1), (x0, y1)], sigma)


def contour_mask(rect: tuple[int, int, int, int], contour: list[tuple[int, float]]) -> np.ndarray:
    """Entre o primeiro e o último y do contorno (y, x), zera o que está à direita dele (borda suave de 1 px)."""
    x, y, w, h = rect
    columns = np.arange(x, x + w, dtype=np.float64)[None, :]
    rows = np.arange(y, y + h, dtype=np.float64)
    edge = np.interp(rows, [p[0] for p in contour], [p[1] for p in contour])[:, None]
    mask = np.clip(edge - columns + 0.5, 0.0, 1.0)
    mask[(rows < contour[0][0]) | (rows > contour[-1][0])] = 1.0
    return mask.astype(np.float32)[:, :, None]


def to_straight_u8(premul: np.ndarray) -> np.ndarray:
    """float32 pré-multiplicado -> uint8 RGBA de alfa direto (RGB=0 onde A=0; alfa 1 do ringing é descartado)."""
    alpha = premul[:, :, 3]
    a8 = np.clip(np.floor(alpha + 0.5), 0, 255).astype(np.uint8)
    a8[a8 <= 1] = 0
    rgb = np.zeros(premul.shape[:2] + (3,), dtype=np.uint8)
    solid = a8 > 0
    rgb[solid] = np.clip(np.floor(premul[:, :, :3][solid] * (255.0 / alpha[solid][:, None]) + 0.5), 0, 255).astype(np.uint8)
    return np.dstack([rgb, a8])


# ───────────────────────────── Pálpebra derivada (não existe arte de olho fechado) ─────────────────────────────


def build_eyelid_patch(head: np.ndarray) -> np.ndarray:
    """
    A partir da head_base (RGBA uint8), localiza o anel amarelo, a esclera e o contorno do olho e devolve, no mesmo
    espaço da peça, a pálpebra fechada: preenchimento na cor do anel + traço de cílio. Saída pré-multiplicada.
    """
    rgb = head[:, :, :3]
    solid = head[:, :, 3] > 200
    hsv = cv2.cvtColor(np.ascontiguousarray(rgb), cv2.COLOR_RGB2HSV)
    hue, sat, val = hsv[:, :, 0].astype(int), hsv[:, :, 1].astype(int), hsv[:, :, 2].astype(int)

    def largest_component(mask: np.ndarray) -> np.ndarray:
        count, labels, stats, _ = cv2.connectedComponentsWithStats(mask)
        if count < 2:
            raise RigBuildError("head_base: não foi possível localizar o olho (anel amarelo/esclera) para a pálpebra.")
        return labels == 1 + int(np.argmax(stats[1:, cv2.CC_STAT_AREA]))

    ring = solid & (hue >= 12) & (hue <= 34) & (sat >= 70) & (val >= 170)
    closed = cv2.morphologyEx((ring * 255).astype(np.uint8), cv2.MORPH_CLOSE, np.ones((25, 25), np.uint8))
    contours = cv2.findContours(largest_component(closed).astype(np.uint8), cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)[0]
    ring_hull = np.zeros(solid.shape, np.uint8)
    cv2.drawContours(ring_hull, [cv2.convexHull(max(contours, key=cv2.contourArea))], -1, 255, -1)

    white = solid & (sat < 60) & (val > 190) & (ring_hull > 0)
    ys, xs = np.nonzero(largest_component((white * 255).astype(np.uint8)))
    eye = np.zeros(solid.shape, np.uint8)
    cv2.drawContours(eye, [cv2.convexHull(np.stack([xs, ys], 1).astype(np.int32))], -1, 255, -1)

    # o olho inteiro = fecho convexo do contorno escuro que envolve a esclera
    dark = (solid & (val < 90) & (ring_hull > 0)).astype(np.uint8) * 255
    dark = cv2.morphologyEx(dark, cv2.MORPH_CLOSE, np.ones((9, 9), np.uint8))
    center = (float(xs.mean()), float(ys.mean()))
    count, labels, _, _ = cv2.connectedComponentsWithStats(dark)
    ring_area = cv2.countNonZero(ring_hull)
    best: tuple[float, np.ndarray] | None = None
    for k in range(1, count):
        points = np.stack(np.nonzero(labels == k)[::-1], 1).astype(np.int32)
        hull = cv2.convexHull(points)
        if cv2.pointPolygonTest(hull, center, False) > 0:
            area = cv2.contourArea(hull)
            if area < ring_area * 0.75 and (best is None or area > best[0]):
                best = (area, hull)
    if best is not None:
        cv2.drawContours(eye, [best[1]], -1, 255, -1)

    ring_pixels = rgb[ring & (ring_hull > 0) & (eye == 0)]
    base_color = np.median(ring_pixels, axis=0)
    eye = cv2.dilate(eye, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (15, 15)))
    x0, y0, width, height = cv2.boundingRect(eye)

    gradient = np.clip((np.arange(solid.shape[0]) - y0) / max(1, height), 0.0, 1.0)[:, None, None]
    lid_color = (base_color[None, None, :] * (0.86 + 0.14 * gradient)).astype(np.float32)
    lid_color = np.broadcast_to(lid_color, rgb.shape)
    lid_alpha = cv2.GaussianBlur(eye.astype(np.float32) / 255.0, (0, 0), 2.0)

    cx, cy = x0 + width / 2.0, y0 + height * 0.56
    curve = np.array([(cx + t * width * 0.40, cy + (1 - t * t) * height * 0.16 - 0.02 * height)
                      for t in np.linspace(-1.0, 1.0, 60)], np.int32)
    thickness = max(4, int(width * 0.075))
    stroke = np.zeros(solid.shape, np.uint8)
    cv2.polylines(stroke, [curve], False, 255, thickness, cv2.LINE_AA)
    tip = curve[-1]
    cv2.line(stroke, (int(tip[0]), int(tip[1])), (int(tip[0] + width * 0.08), int(tip[1] - height * 0.07)), 255,
             max(3, thickness - 3), cv2.LINE_AA)
    stroke_alpha = stroke.astype(np.float32) / 255.0

    ink = np.array((38, 22, 18), np.float32)  # tinta escura do contorno da arte
    out = np.zeros(head.shape, np.float32)
    keep = 1.0 - stroke_alpha
    out[:, :, :3] = ink * stroke_alpha[:, :, None] + lid_color * (lid_alpha * keep)[:, :, None]
    out[:, :, 3] = 255.0 * (stroke_alpha + lid_alpha * keep)
    out[out[:, :, 3] < 0.5] = 0.0
    return out


# ───────────────────────────── Poleiro (placa de madeira) ─────────────────────────────


def build_perch(review: Path) -> np.ndarray:
    """
    Poleiro espelhado (tronco à esquerda) a 4x o lógico. A arte termina em cortes retos na ponta do galho e no topo do
    tronco: esses dois cortes recebem acabamento (ponta arredondada com contorno, sem o toco de folha cortada, e
    contorno no topo do tronco). O lado reto e o pé do tronco ficam nas bordas da tela: são prolongados para fora dela.
    """
    art = load_piece(review, "perch").astype(np.float32)
    ink = np.array((24, 15, 11), np.float32)
    outline = 20.0  # espessura do contorno da própria arte, em px da peça
    ys, xs = np.mgrid[0:art.shape[0], 0:art.shape[1]].astype(np.float32)

    # 1) toco de folha cortada na borda, acima do galho (o topo do contorno do galho fica em y = 1620)
    art[(xs < 72) & (ys >= 1440) & (ys < 1620), 3] = 0.0

    # 2) ponta do galho (borda x = 0 da arte, linhas 1620..1707): meia elipse com contorno
    rx, cy, ry = 46.0, 1663.5, 44.0
    band = (xs < rx) & (ys >= 1600) & (ys < 1740)
    radius = np.sqrt(((rx - xs) / rx) ** 2 + ((ys - cy) / ry) ** 2)
    depth = (1.0 - radius) * min(rx, ry)  # distância aproximada até a borda arredondada (px, positiva dentro)
    art[:, :, 3] = np.where(band, art[:, :, 3] * np.clip(depth + 0.5, 0.0, 1.0), art[:, :, 3])
    paint = np.where(band, np.clip(outline - depth + 0.5, 0.0, 1.0), 0.0)[:, :, None]
    art[:, :, :3] = art[:, :, :3] * (1.0 - paint) + ink * paint

    # 3) topo do tronco: contorno medido só a partir dos pixels vazios ACIMA do corte. Colunas sem nenhum pixel opaco
    #    (à direita do tronco) ficam de fora, para não riscar o lado reto que cai na borda da tela.
    x_lo, x_hi, y_hi = 1600, 1843, 320
    filled = art[:y_hi, :, 3] > 128
    above = (np.cumsum(filled, axis=0) == 0) & filled.any(axis=0)[None, :]
    region = np.ones(filled.shape, np.uint8)
    region[:, x_lo:x_hi][above[:, x_lo:x_hi]] = 0
    distance = cv2.distanceTransform(region, cv2.DIST_L2, 5)
    weight = np.clip(outline - distance + 0.5, 0.0, 1.0)
    weight[:, :x_lo] = 0.0
    weight[:, x_hi:] = 0.0
    weight[art[:y_hi, :, 3] <= 0] = 0.0
    art[:y_hi, :, :3] = art[:y_hi, :, :3] * (1.0 - weight[:, :, None]) + ink * weight[:, :, None]

    edge = int(np.nonzero((art[:, :, 3] > 128).any(axis=0))[0][-1])  # coluna do lado reto do tronco

    # 4) pé do tronco: a arte acaba num corte com o canto arredondado (y = 1946), que com o pivô em y = 600 ficaria
    #    4 px acima do rodapé; o canto e o que falta até o fim da peça repetem, espelhada, a casca logo acima
    corner = art[1791:1947, 1600:edge + 1]
    above = art[1635:1791, 1600:edge + 1][::-1].copy()
    dark = above[:, :, :3].max(axis=2) < 60.0  # traços da casca: repetidos no canto, virariam pontos soltos
    above[dark, :3] = np.median(above[~dark, :3], axis=0)
    hole = corner[:, :, 3] < 255
    corner[hole] = above[hole]
    rest = art.shape[0] - 1945
    art[1945:, 1400:edge + 1] = art[1944 - rest:1944, 1400:edge + 1][::-1].copy()

    # 5) lado reto do tronco: com o pivô em x = 138 ele cairia 0,4 px dentro da tela (fresta do fundo na borda); a
    #    coluna de dentro é repetida para fora, até uns 2 px lógicos além de x = 0
    flat = art[:, edge, 3] > 128
    art[flat, edge - 1:edge + 21] = art[flat, edge - 2][:, None, :]

    mirrored = np.ascontiguousarray(np.clip(np.floor(art + 0.5), 0, 255).astype(np.uint8)[:, ::-1])
    size = (PERCH_LOGICAL[0] * MASTER_PX_PER_UNIT, PERCH_LOGICAL[1] * MASTER_PX_PER_UNIT)
    return to_straight_u8(lanczos_resize(premultiply(mirrored), size))


# ───────────────────────────── Regiões (masters) ─────────────────────────────


class RegionRenderer:
    """Constrói, sob demanda, cada região do canvas a partir das peças retocadas."""

    def __init__(self, review: Path) -> None:
        self.review = review
        self._cache: dict[str, np.ndarray] = {}

    def _premultiplied(self, key: str) -> np.ndarray:
        if key in ("head_base", "head_neutral"):  # usadas por mais de uma região
            if key not in self._cache:
                self._cache[key] = premultiply(load_piece(self.review, key))
            return self._cache[key]
        return premultiply(load_piece(self.review, key))

    def _piece(self, key: str, rect: tuple[int, int, int, int]) -> np.ndarray:
        return render_piece(self._premultiplied(key), PIECES[key], rect)

    def builder(self, region_id: str):
        """Devolve a função retângulo -> imagem pré-multiplicada da região (o retângulo pode vir com margem)."""
        if region_id == "chr_lala_torso_belly":
            def torso(rect):
                body = fit_neck_stump(self._piece("torso_belly", rect), rect)
                wing = self._piece("wing_front_folded", rect)
                keep = left_feather(rect, *TORSO_LEFT_FEATHER)
                fill = lower_ramp(rect, *TORSO_WING_FILL) * (1.0 - keep) * (body[:, :, 3:4] / 255.0)
                return body * keep + wing * fill

            return torso

        if region_id == "chr_lala_tail_fan":
            def tail(rect):
                fan = self._piece("tail_fan", rect)
                wing = self._piece("wing_front_folded", rect) * box_mask(rect, TAIL_WING_PATCH, 0.8)
                return fan + wing * (1.0 - fan[:, :, 3:4] / 255.0)

            return tail

        if region_id in PLAIN_REGIONS:
            key = PLAIN_REGIONS[region_id]
            premul = self._premultiplied(key)
            return lambda rect: render_piece(premul, PIECES[key], rect)

        if region_id == "chr_lala_eyelid_closed":
            patch = build_eyelid_patch(load_piece(self.review, "head_base"))
            return lambda rect: render_piece(patch, PIECES["head_base"], rect)

        def base_neck(rect):
            return neck_mask(rect, NECK_BASE, 3.0) * contour_mask(rect, BASE_NECK_CONTOUR)

        if region_id == "chr_lala_head_base_open":
            return lambda rect: self._piece("head_base", rect) * base_neck(rect)

        if region_id == "chr_lala_head_base_closed":
            def closed(rect):
                base = self._piece("head_base", rect)
                neutral = self._piece("head_neutral", rect)
                beak = polygon_mask(rect, BEAK_POLY, BEAK_SIGMA)
                head = base * (1.0 - beak) + neutral * beak
                return head * base_neck(rect) * contour_mask(rect, CLOSED_NECK_CONTOUR)

            return closed

        key, line, feather = HEAD_CUTS[region_id]
        art = load_piece(self.review, key)
        if key in CUT_EDGE_INK:
            art = ink_cut_edges(art, CUT_EDGE_INK[key], CUT_EDGE_WIDTH)
        premul = premultiply(art)

        def head(rect):
            image = render_piece(premul, PIECES[key], rect)
            mask = neck_mask(rect, line, feather)
            if region_id == "chr_lala_head_victory":
                image = restore_victory_chin(image, rect)
                mask = np.maximum(mask, coverage(supersampled_polygon(rect, VICTORY_CHIN_ARC + VICTORY_CHIN_CLOSE)))
            else:
                mask = np.maximum(mask, coverage(supersampled_polygon(rect, BEAK_KEEP[region_id])))
            return image * mask

        return head


CLIP_MARGIN = 8
CLIP_ALPHA_LIMIT = 16.0


def render_masters(review: Path) -> tuple[dict[str, np.ndarray], list[str]]:
    """Renderiza os masters (uint8, alfa direto) e devolve também os problemas de recorte encontrados."""
    renderer = RegionRenderer(review)
    masters: dict[str, np.ndarray] = {}
    problems: list[str] = []
    for region in REGIONS:
        x, y, w, h = region.rect
        build = renderer.builder(region.id)
        padded = build((x - CLIP_MARGIN, y - CLIP_MARGIN, w + 2 * CLIP_MARGIN, h + 2 * CLIP_MARGIN))
        ring = padded[:, :, 3].copy()
        ring[CLIP_MARGIN:-CLIP_MARGIN, CLIP_MARGIN:-CLIP_MARGIN] = 0.0
        if ring.max() > CLIP_ALPHA_LIMIT:
            problems.append(f"região {region.id}: o retângulo {region.rect} corta a arte (alfa {ring.max():.0f} fora dele).")
        masters[region.id] = voronoi_bleed(to_straight_u8(build(region.rect)))
        print(f"  [master] {region.file:36s} {w}x{h}")

    masters[PERCH_REGION_ID] = voronoi_bleed(build_perch(review))
    print(f"  [master] {PERCH_FILE:36s} {masters[PERCH_REGION_ID].shape[1]}x{masters[PERCH_REGION_ID].shape[0]}")
    return masters, problems


# ───────────────────────────── Job, exportações e masters no disco ─────────────────────────────


@dataclass(frozen=True)
class Drawing:
    id: str
    file: str
    width: int
    height: int
    pivot: tuple[float, float]


def drawings() -> list[Drawing]:
    """Desenhos do job em ordem alfabética de ID (mesma convenção do world_map.job.json)."""
    items = [Drawing(r.id, r.file, *r.logical_size, r.pivot_logical) for r in REGIONS]
    items.append(Drawing(PERCH_REGION_ID, PERCH_FILE, *PERCH_LOGICAL, PERCH_PIVOT))
    return sorted(items, key=lambda d: d.id)


def save_png(rgba: np.ndarray, path: Path, optimize: bool) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(np.ascontiguousarray(rgba)).save(path, format="PNG", optimize=optimize)


def read_masters(out_art: Path) -> dict[str, np.ndarray]:
    masters: dict[str, np.ndarray] = {}
    for d in drawings():
        path = out_art / d.file
        if not path.is_file():
            raise RigBuildError(f"master ausente: {display_path(path)} (rode sem --from-masters para recriá-lo).")
        with Image.open(path) as im:
            expected = (d.width * MASTER_PX_PER_UNIT, d.height * MASTER_PX_PER_UNIT)
            if im.size != expected:
                raise RigBuildError(f"master {display_path(path)} tem {im.size[0]}x{im.size[1]} px; "
                                    f"esperado {expected[0]}x{expected[1]}.")
            masters[d.id] = np.array(im.convert("RGBA"), dtype=np.uint8)
    return masters


def scaled_size(logical: int, scale: float) -> int:
    """Igual a ToonAtlasScalePolicy.ScaledSize (Math.Round com MidpointRounding.AwayFromZero, mínimo 1)."""
    return max(1, int(math.floor(logical * scale + 0.5)))


def scale_text(scale: float) -> str:
    return str(int(scale)) if float(scale).is_integer() else str(scale)


def parse_scales(text: str) -> list[float]:
    try:
        scales = [float(part) for part in text.split(",") if part.strip()]
    except ValueError as exc:
        raise RigBuildError(f"--scales inválido: '{text}'.") from exc
    allowed = (0.5, 1.0, 1.5, 2.0, 3.0)
    if not scales or any(s not in allowed for s in scales) or scales != sorted(set(scales)) or 1.0 not in scales:
        raise RigBuildError("--scales deve ser uma lista crescente de {0.5,1,1.5,2,3} que inclua 1.")
    return scales


def export_drawings(masters: dict[str, np.ndarray], export_dir: Path, scales: list[float]) -> int:
    """Reduz cada master (pré-multiplicado) para o tamanho exato de cada escala; sem bleed (o empacotador faz)."""
    count = 0
    for d in drawings():
        premul = premultiply(masters[d.id])
        for scale in scales:
            size = (scaled_size(d.width, scale), scaled_size(d.height, scale))
            text = scale_text(scale)
            save_png(to_straight_u8(lanczos_resize(premul, size)), export_dir / f"{text}x" / f"{d.id}@{text}x.png",
                     optimize=False)
            count += 1
    return count


def build_job() -> dict:
    return {
        "schema_version": 1,
        "context": ATLAS_CONTEXT,
        "variants": [],
        "drawings": [
            {"id": d.id, "width": d.width, "height": d.height, "pivot_x": float(d.pivot[0]), "pivot_y": float(d.pivot[1]),
             "sockets": [], "rects": []}
            for d in drawings()
        ],
        "clips": [],
    }


# ───────────────────────────── Malhas e lala.rig.json ─────────────────────────────


def number(value: float, digits: int = 3) -> float:
    return round(float(value), digits) + 0.0  # + 0.0 elimina o "-0.0"


def bind_of(canvas: tuple[float, float]) -> tuple[float, float]:
    return (canvas[0] - GROUND_PIVOT[0]) * UNITS_PER_PX, (canvas[1] - GROUND_PIVOT[1]) * UNITS_PER_PX


BIND = [bind_of(c) for _, _, c in BONES]


def influences(*pairs: tuple[int, float]) -> list[list[float]]:
    """[[osso, peso], ...] com pesos arredondados que somam exatamente 1 (o último recebe o resto)."""
    kept = [(bone, weight) for bone, weight in pairs if weight > 0.00005]
    out: list[list[float]] = []
    remaining = 1.0
    for index, (bone, weight) in enumerate(kept):
        value = number(remaining, 4) if index == len(kept) - 1 else number(weight, 4)
        remaining -= value
        out.append([bone, value])
    return out


def grid_mesh(mesh_id: str, region_id: str, us: list[float], vs: list[float], weight_at) -> dict:
    """Grade row-major sobre o retângulo da região; triângulos [i0,i1,i2, i1,i3,i2] (igual a rig_mesh_builder)."""
    x, y, w, h = REGION_BY_ID[region_id].rect
    vertices: list[float] = []
    uvs: list[float] = []
    weights: list[list[list[float]]] = []
    for r, v in enumerate(vs):
        for c, u in enumerate(us):
            position = bind_of((x + u * w, y + v * h))
            vertices += [number(position[0]), number(position[1])]
            uvs += [number(u, 5), number(v, 5)]
            weights.append(weight_at(r, c, position))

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


def region_fractions(region_id: str, canvas_rows: tuple[float, ...]) -> list[float]:
    """Converte linhas em y do canvas para frações v do retângulo da região."""
    _, y, _, h = REGION_BY_ID[region_id].rect
    return [(row - y) / h for row in canvas_rows]


def table(rows: list[list[tuple]]):
    """Pesos tabelados por (linha, coluna)."""
    return lambda r, c, _: influences(*rows[r][c])


def rigid(bone: int):
    return lambda r, c, _: [[bone, 1.0]]


def tail_weight(r: int, c: int, position: tuple[float, float]) -> list[list[float]]:
    base, tip = BIND[TAIL_BASE], BIND[TAIL_TIP]
    dx, dy = tip[0] - base[0], tip[1] - base[1]
    t = min(1.0, max(0.0, ((position[0] - base[0]) * dx + (position[1] - base[1]) * dy) / (dx * dx + dy * dy)))
    s = min(1.0, max(0.0, (t - 0.25) / (0.8 - 0.25)))
    w = s * s * (3.0 - 2.0 * s)
    return influences((TAIL_TIP, w), (TAIL_BASE, 1.0 - w))


def build_meshes() -> list[dict]:
    """12 malhas completas (120 vértices) + 7 quads "lite" (28), na ordem de desenho dos slots."""
    thirds = [0.0, 1.0 / 3.0, 2.0 / 3.0, 1.0]
    halves = [0.0, 0.5, 1.0]
    unit = [0.0, 1.0]
    h, m, t = HEAD, CREST_MID, CREST_TIP

    head_rows = [
        [[(t, 1.0)], [(t, 1.0)], [(m, 0.5), (t, 0.5)], [(h, 1.0)]],
        [[(m, 0.5), (t, 0.5)], [(m, 1.0)], [(h, 0.5), (m, 0.5)], [(h, 1.0)]],
        [[(h, 0.5), (m, 0.5)], [(h, 0.7), (m, 0.3)], [(h, 1.0)], [(h, 1.0)]],
        [[(h, 1.0)], [(h, 1.0)], [(h, 1.0)], [(h, 1.0)]],
    ]
    crest_rows = [
        [[(t, 1.0)], [(t, 1.0)], [(m, 0.4), (t, 0.6)], [(h, 1.0)]],
        [[(m, 1.0)], [(m, 1.0)], [(h, 0.3), (m, 0.7)], [(h, 1.0)]],
        [[(h, 0.65), (m, 0.35)], [(h, 1.0)], [(h, 1.0)], [(h, 1.0)]],
        [[(h, 1.0)], [(h, 1.0)], [(h, 1.0)], [(h, 1.0)]],
    ]
    torso_rows = [[[(SPINE, 1.0)]] * 4, [[(SPINE, 0.65), (PELVIS, 0.35)]] * 4,
                  [[(SPINE, 0.25), (PELVIS, 0.75)]] * 4, [[(PELVIS, 1.0)]] * 4]
    legs_rows = [[[(PELVIS, 1.0)]] * 3, [[(PELVIS, 0.5), (ROOT, 0.5)]] * 3, [[(ROOT, 1.0)]] * 3]
    wing_near_rows = [[[(SPINE, 1.0)]] * 4, [[(WING_L_SHOULDER, 1.0)]] * 4,
                      [[(WING_L_SHOULDER, 0.5), (WING_L_ELBOW, 0.5)]] * 4, [[(WING_L_ELBOW, 1.0)]] * 4]
    # peso do cotovelo (WING_R_ELBOW); o resto é o ombro (WING_R_SHOULDER)
    elbow = [[0.0, 0.0, 1.0, 1.0, 1.0], [0.0, 0.0, 0.77, 1.0, 1.0], [0.0, 0.0, 0.5, 0.5, 0.95]]
    far_rows = [[[(WING_R_ELBOW, v), (WING_R_SHOULDER, 1.0 - v)] for v in row] for row in elbow]

    head_us, head_vs = [0.0, 0.14, 0.30, 1.0], [0.0, 0.16, 0.34, 1.0]
    return [
        grid_mesh("tail", "chr_lala_tail_fan", thirds, halves, tail_weight),
        grid_mesh("tail_q", "chr_lala_tail_fan", unit, unit, rigid(TAIL_BASE)),
        grid_mesh("wing_far_point", "chr_lala_wing_far_point", [0.0, 0.25, 0.5, 0.75, 1.0], halves, table(far_rows)),
        grid_mesh("wing_far_point_q", "chr_lala_wing_far_point", unit, unit, rigid(WING_R_SHOULDER)),
        grid_mesh("wing_back_open", "chr_lala_wing_back_open", unit, unit, rigid(WING_R_SHOULDER)),
        grid_mesh("legs", "chr_lala_legs_anklet_compass", halves, halves, table(legs_rows)),
        # lite: o topo acompanha a pelve e os pés ficam no chão (preso só na raiz, a respiração abria um vão no quadril)
        grid_mesh("legs_q", "chr_lala_legs_anklet_compass", unit, unit,
                  lambda r, c, _: [[PELVIS if r == 0 else ROOT, 1.0]]),
        grid_mesh("wing_near", "chr_lala_wing_front_folded", thirds, thirds, table(wing_near_rows)),
        grid_mesh("wing_near_q", "chr_lala_wing_front_folded", unit, unit, rigid(WING_L_SHOULDER)),
        grid_mesh("torso", "chr_lala_torso_belly", thirds, region_fractions("chr_lala_torso_belly", TORSO_GRID_ROWS),
                  table(torso_rows)),
        grid_mesh("torso_q", "chr_lala_torso_belly", unit, unit, rigid(SPINE)),
        grid_mesh("head_rigid", "chr_lala_head_base_open", unit, unit, rigid(HEAD)),
        grid_mesh("head_crested", "chr_lala_head_victory", head_us, head_vs, table(head_rows)),
        grid_mesh("head_crested_q", "chr_lala_head_victory", unit, unit, rigid(HEAD)),
        grid_mesh("eyelid", "chr_lala_eyelid_closed", unit, unit, rigid(HEAD)),
        grid_mesh("crest", "chr_lala_crest_tuft", thirds, thirds, table(crest_rows)),
        # lite: a borda direita do tufo fica presa na cabeça (senão o contorno dela descola ao balançar)
        grid_mesh("crest_q", "chr_lala_crest_tuft", unit, unit,
                  lambda r, c, _: [[CREST_ROOT if c == 0 else HEAD, 1.0]]),
        grid_mesh("wing_front_open", "chr_lala_wing_front_open", unit, unit, rigid(WING_L_SHOULDER)),
        grid_mesh("compass", "chr_lala_prop_compass_open", unit, unit, rigid(SPINE)),
    ]


def build_rig() -> dict:
    slots = []
    for slot_id, order, attachments in SLOTS:
        entries = {}
        for name, (mesh, lite, region) in attachments.items():
            entry = {"mesh": mesh}
            if lite is not None:
                entry["liteMesh"] = lite
            entry["region"] = region
            entries[name] = entry
        slots.append({"id": slot_id, "order": order, "attachments": entries})

    return {
        "schemaVersion": 1,
        "rigId": RIG_ID,
        "atlasContext": ATLAS_CONTEXT,
        "boneCount": len(BONES),
        "artSpace": {"canvasWidth": CANVAS_WIDTH, "canvasHeight": CANVAS_HEIGHT, "groundPivot": list(GROUND_PIVOT),
                     "unitsPerCanvasPx": UNITS_PER_PX},
        "bones": [{"id": bone_id, "parent": parent, "bind": [number(v) for v in BIND[i]]}
                  for i, (bone_id, parent, _) in enumerate(BONES)],
        "ik": IK,
        "crest": CREST,
        "perch": {"region": PERCH_REGION_ID},
        "slots": slots,
        "states": STATES,
        "clips": CLIPS,
        "meshes": build_meshes(),
    }


def rig_json(value, level: int = 0) -> str:
    """JSON estável e legível: estruturas curtas e listas de números ficam numa linha."""
    pad = "  " * level
    if isinstance(value, dict):
        if not value:
            return "{}"
        items = [f"{json.dumps(k)}: {rig_json(v, level + 1)}" for k, v in value.items()]
        line = "{ " + ", ".join(items) + " }"
        if "\n" not in line and len(pad) + len(line) <= 120:
            return line
        return "{\n" + ",\n".join(f"{pad}  {item}" for item in items) + f"\n{pad}}}"
    if isinstance(value, (list, tuple)):
        items = [rig_json(v, level + 1) for v in value]
        line = "[" + ", ".join(items) + "]"
        if all(not isinstance(v, (dict, list, tuple)) for v in value) or ("\n" not in line and len(pad) + len(line) <= 120):
            return line
        return "[\n" + ",\n".join(f"{pad}  {item}" for item in items) + f"\n{pad}]"
    return json.dumps(value)


# ───────────────────────────── Autoconferência ─────────────────────────────


ID_RE = re.compile(r"[a-z0-9]+(_[a-z0-9]+)*")


def visible_vertices(rig: dict, state: str, tier: str) -> int:
    """Vértices desenhados no pior caso do estado (inclui a pálpebra quando a cabeça é "base")."""
    counts = {m["id"]: len(m["vertices"]) // 2 for m in rig["meshes"]}
    slots = {s["id"]: s["attachments"] for s in rig["slots"]}
    chosen = dict(rig["states"][state])
    if chosen["head"] == "base":
        chosen["head"] = "base_open"
        chosen["eyelid"] = "closed"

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
        if not ID_RE.fullmatch(identifier):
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
        if any(not 0 <= i < count for i in mesh["triangles"]) or len(mesh["triangles"]) % 3:
            problems.append(f"malha {mesh['id']}: índices de triângulo inválidos.")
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

    for slot in rig["slots"]:
        for name, attachment in slot["attachments"].items():
            for key in ("mesh", "liteMesh"):
                if key in attachment and attachment[key] not in mesh_ids:
                    problems.append(f"slot {slot['id']}/{name}: malha inexistente {attachment[key]}.")
            if attachment["region"] not in region_ids:
                problems.append(f"slot {slot['id']}/{name}: região inexistente {attachment['region']}.")

    attachments = {s["id"]: set(s["attachments"]) for s in rig["slots"]}
    attachments["head"] = attachments["head"] | {"base"}
    for state, chosen in rig["states"].items():
        for slot_id, name in chosen.items():
            if name not in attachments.get(slot_id, set()):
                problems.append(f"estado {state}: anexo inexistente {slot_id}={name}.")
    for clip in rig["clips"]:
        if clip["expression"] not in rig["states"]:
            problems.append(f"clipe {clip['id']}: expressão sem estado {clip['expression']}.")

    for d in job["drawings"]:
        if not (1 <= d["width"] <= MAX_DRAWING_SIDE and 1 <= d["height"] <= MAX_DRAWING_SIDE
                and 0 <= d["pivot_x"] <= d["width"] and 0 <= d["pivot_y"] <= d["height"]):
            problems.append(f"desenho {d['id']}: tamanho ou pivô fora dos limites do atlas.")

    if not problems:
        for state in rig["states"]:
            for tier, limit in TIER_VERTEX_LIMITS.items():
                used = visible_vertices(rig, state, tier)
                if used > limit:
                    problems.append(f"estado {state} no tier {tier}: {used} vértices visíveis (limite {limit}).")
    return problems


# ───────────────────────────── CLI ─────────────────────────────


def write_text(path: Path, text: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, encoding="utf-8", newline="\n")


def build(args: argparse.Namespace) -> None:
    scales = parse_scales(args.scales)
    rig = build_rig()
    job = build_job()
    problems = self_check(rig, job)

    if args.from_masters:
        masters = read_masters(args.out_art)
    else:
        print(f"Peças de origem: {display_path(args.review)}")
        masters, clipping = render_masters(args.review)
        problems += clipping

    if problems:
        raise RigBuildError("autoconferência reprovada:\n  * " + "\n  * ".join(problems))

    if not args.from_masters:
        for d in drawings():
            save_png(masters[d.id], args.out_art / d.file, optimize=True)

    exported = export_drawings(masters, args.export, scales)
    write_text(args.job, json.dumps(job, indent=2) + "\n")
    write_text(args.out_art / RIG_FILE_NAME, rig_json(rig) + "\n")

    total = sum(len(m["vertices"]) // 2 for m in rig["meshes"])
    print(f"Rig: {len(rig['bones'])} ossos, {len(rig['meshes'])} malhas, {total} vértices (limite {MAX_RIG_VERTICES}).")
    for state in rig["states"]:
        per_tier = ", ".join(f"{tier} {visible_vertices(rig, state, tier)}" for tier in TIER_VERTEX_LIMITS)
        print(f"  {state:13s} vértices visíveis: {per_tier}")
    print(f"Exportações: {exported} PNG em {display_path(args.export)} (escalas {', '.join(map(scale_text, scales))})")
    print(f"Job: {display_path(args.job)}")
    print(f"Rig: {display_path(args.out_art / RIG_FILE_NAME)}")


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Gera o rig texturizado da Lalá (masters, lala.rig.json, job e exportações).")
    parser.add_argument("--review", type=Path, default=DEFAULT_REVIEW, help="pasta lote2_krita_review (somente leitura)")
    parser.add_argument("--out-art", type=Path, default=DEFAULT_OUT_ART, help="masters e lala.rig.json")
    parser.add_argument("--export", type=Path, default=DEFAULT_EXPORT, help="raiz das exportações do atlas")
    parser.add_argument("--job", type=Path, default=DEFAULT_JOB, help="job do AlphaKids.AtlasPacker")
    parser.add_argument("--scales", default=DEFAULT_SCALES, help="escalas exportadas (padrão: %(default)s)")
    parser.add_argument("--from-masters", action="store_true",
                        help="não lê _inbox_raw: refaz exportações, job e rig a partir dos masters versionados")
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
