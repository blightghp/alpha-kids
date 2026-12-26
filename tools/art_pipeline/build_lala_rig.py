#!/usr/bin/env python3
"""
WBS 0.5 — Gerador do rig 2D texturizado da Lalá (Lote 2): masters por região, lala.rig.json, job do atlas e exportações.

Entrada (somente leitura; é a única cópia da arte retocada):
  assets/art/_inbox_raw/lote2_krita_review/03_lala_rig_pecas_modulares/
  assets/art/_inbox_raw/lote2_krita_review/04_lala_expressoes_e_bicos/
  assets/art/_inbox_raw/lote6_acervo_minijogos_vfx_rigs/01_rigs_esqueleto_cutout/  (prancha com os 7 bicos isolados)

Saídas (determinísticas: mesmas entradas => mesmos bytes):
  1. assets/art/characters/lala/rig/<região>.png    masters versionados, 1 px = 1 px do canvas idle (4x o lógico)
  2. assets/art/characters/lala/rig/lala.rig.json   ossos, IK, topete, slots, estados, clipes, boca e malhas UV
  3. art/jobs/lala_rig.job.json                     job do AlphaKids.AtlasPacker (contexto lala_rig)
  4. art/export_lala_rig/<e>x/<id>@<e>x.png         exportações (alfa direto, RGB=0 onde A=0, sem bleed)
  5. art/manifest/lala_rig_provenance.json          SHA-256 das fontes (prancha e peças) e dos masters

Uso (na raiz do repositório):
  python tools/art_pipeline/build_lala_rig.py
  python tools/art_pipeline/build_lala_rig.py --from-masters    (refaz 2 a 4 a partir dos masters, sem _inbox_raw)

Coordenadas:
  canvas  = px do desenho chr_lala_pose_idle.png (695x1024; x para a direita, y para baixo);
  unidade = (canvas - pivô do chão (431, 928)) * 0,25: espaço de "bind" das malhas e ossos (Lalá olhando para a direita);
  cabeça  = px do retângulo HEAD_RECT do canvas (os bicos, a cabeça sem bico e a íris são medidos nele).

As transformações peça -> canvas foram medidas uma única vez (registro SIFT + alinhamento das cabeças pelo anel do olho)
e ficam fixas em PIECES. Se uma peça for reexportada com outro tamanho ou enquadramento, o gerador para com erro.

Cabeça de repouso/fala: sem bico (o rosto escondido pelo bico é reconstruído e o topete vem assado nela) mais o slot
"beak" com os 7 bicos da prancha, escolhidos pela sincronia labial. A mandíbula superior é sempre a da própria cabeça;
da prancha (espelhada e repintada nos cinzas do bico) vêm a mandíbula de baixo, a boca e a língua (do bico em "O",
desenhado mais de frente, só a parte de baixo com a abertura redonda). As cabeças de expressão mantêm o bico pintado,
com a íris âmbar da cabeça neutra.

Retoques derivados, só onde a arte sozinha deixa corte ou vão (as constantes abaixo dizem onde): pálpebra fechada, bico
fechado, recortes do pescoço, toco e borda do tronco, retalho de asa sob a cauda, queixo da cabeça de vitória, contorno
nos cortes de borda das cabeças e acabamento do poleiro. Peça retocada de novo => conferir essas constantes.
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
from PIL import Image
from scipy import ndimage
from scipy.interpolate import RBFInterpolator

from promote_lote1_to_art_library import voronoi_bleed
from validate_art_library import read_confined

REPO_ROOT = Path(__file__).resolve().parents[2]
INBOX_RAW = REPO_ROOT / "assets" / "art" / "_inbox_raw"
DEFAULT_REVIEW = INBOX_RAW / "lote2_krita_review"
DEFAULT_OUT_ART = REPO_ROOT / "assets" / "art" / "characters" / "lala" / "rig"
DEFAULT_EXPORT = REPO_ROOT / "art" / "export_lala_rig"
DEFAULT_JOB = REPO_ROOT / "art" / "jobs" / "lala_rig.job.json"
DEFAULT_PROVENANCE = REPO_ROOT / "art" / "manifest" / "lala_rig_provenance.json"
DEFAULT_SCALES = "0.5,1,1.5,2"
MAX_SOURCE_BYTES = 32 << 20  # teto de cada arquivo lido de _inbox_raw

# Prancha de recortes da Lalá (fundo branco, olhando para a esquerda): as caixas de BEAK_BOXES valem só para este arquivo.
BOARD_PARTS = ("lote6_acervo_minijogos_vfx_rigs", "01_rigs_esqueleto_cutout",
               "rig_cutout_lala_pecas_bicos_olhos__485a7fdf68e330a0.jpeg")
BOARD_SIZE = (2688, 1512)
BOARD_SHA256 = "2a56bb0ee16a9f6f0c71ebb9a7a2f1e76b4c700a087875cf33b69188ce41f857"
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
# Retângulo comum dos 7 bicos (canvas): cobre o maior bico aberto, que desce abaixo do queixo.
BEAK_RECT = (480, 172, 220, 320)
BEAK_PIVOT = (500.0, 320.0)  # canto da boca
BEAK_NAMES = ("closed", "soft", "round_o", "open_small", "open_mid", "open_wide", "open_max")  # por abertura

REGIONS: tuple[Region, ...] = (
    Region("chr_lala_head_beakless", "chr_lala_head_beakless.png", HEAD_RECT, HEAD_PIVOT),
    Region("chr_lala_head_victory", "chr_lala_head_victory.png", HEAD_RECT, HEAD_PIVOT),
    Region("chr_lala_head_gentle_doubt", "chr_lala_head_gentle_doubt.png", HEAD_RECT, HEAD_PIVOT),
    Region("chr_lala_head_incentive", "chr_lala_head_incentive.png", HEAD_RECT, HEAD_PIVOT),
    Region("chr_lala_head_startled", "chr_lala_head_startled.png", HEAD_RECT, HEAD_PIVOT),
    Region("chr_lala_head_courageous", "chr_lala_head_courageous.png", HEAD_RECT, HEAD_PIVOT),
    *(Region(f"chr_lala_beak_{name}", f"chr_lala_beak_{name}.png", BEAK_RECT, BEAK_PIVOT) for name in BEAK_NAMES),
    Region("chr_lala_eyelid_closed", "chr_lala_eyelid__closed.png", (410, 220, 96, 100), (458.0, 270.0)),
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

# ───────────────────────────── Cabeça sem bico (px da cabeça) ─────────────────────────────

# Silhueta do bico fechado (contorno externo): tudo dentro dela vira rosto reconstruído.
CLOSED_BEAK = [(230, 335), (236, 329), (243, 325), (246, 317), (250, 300), (253, 285), (256, 270), (260, 254), (266, 240),
               (275, 224), (285, 212), (296, 203), (306, 199), (320, 200), (340, 203), (360, 209), (376, 216), (389, 228),
               (401, 241), (411, 258), (417, 275), (421, 295), (422, 315), (422, 335), (419, 353), (415, 369),
               (409, 383), (403, 395), (396, 405), (391, 406), (387, 397), (382, 386), (376, 376), (370, 369),
               (368, 372), (361, 386), (351, 399), (339, 409), (326, 418), (310, 425), (295, 427), (279, 422),
               (267, 414), (257, 403), (249, 391), (242, 379), (237, 366), (232, 355), (230, 345)]
# Contorno do rosto por baixo do bico, do fim do contorno da testa até o pescoço.
FACE_CONTOUR = [(313, 192), (322, 201), (334, 220), (342, 245), (345, 281), (343, 311), (337, 335), (326, 353),
                (316, 370), (311, 390), (311, 408), (314, 420), (316.5, 431), (316.5, 443), (316, 455), (315, 465),
                (314, 471)]
FACE_STROKE = 8.0
SMILE_CREASE = [(220, 322), (237, 322), (239, 332), (232, 340), (230, 346), (220, 346)]  # encosta no canto do bico
EYE_RING = (184.0, 292.0, 76.0, 81.0)  # centro e semieixos do anel amarelo do olho
CREST_RECT = (280, 0, 240, 248)  # canvas: o tufo de topete é assado sobre a cabeça sem bico

# ───────────────────────────── Bicos da prancha (sincronia labial) ─────────────────────────────

# Caixas (x, y, w, h) dos 7 bicos isolados da prancha (caixas 35, 32, 31, 30, 33, 34 e 29 da segmentação).
BEAK_BOXES = {"closed": (1339, 1288, 122, 125), "soft": (733, 1287, 111, 121), "round_o": (546, 1284, 94, 142),
              "open_small": (338, 1280, 120, 146), "open_mid": (928, 1279, 116, 151), "open_wide": (1129, 1281, 122, 156),
              "open_max": (140, 1272, 117, 162)}
BEAK_MARGIN = 8  # px da prancha em volta da caixa; as medidas abaixo são no recorte (com a margem) já espelhado
BEAK_UP = 8      # ampliação do recorte antes de separar tinta, boca e queratina
# Narina, topo, extremo direito, ponta do gancho e dois pontos da boca de cada bico.
BEAK_ANCHORS = {"closed": [(73, 32), (82, 9.5), (128, 73), (104, 126), (46, 92), (76, 97)],
                "soft": [(62.5, 33), (73, 9.5), (117.5, 73), (95, 126), (40, 93), (66, 94)],
                "round_o": [(46, 33)],  # só a narina: a parte de baixo usa ROUND_O_PAIRS
                "open_small": [(70, 34), (80, 10), (126.5, 77), (105, 125), (50, 96), (79, 93)],
                "open_mid": [(66, 33), (76, 10), (121, 76), (101, 124), (48, 94.5), (76, 93)],
                "open_wide": [(72.5, 32), (83, 9.5), (129, 74), (108.5, 122), (50, 93.5), (79, 92)],
                "open_max": [(66, 32), (77, 9.5), (123, 77), (102, 122), (46, 94), (75, 91)]}
# Linha da boca (borda de baixo da mandíbula superior), do canto ao gancho. No "O" o desenho não separa as
# mandíbulas à esquerda: a linha marca onde começa a parte de baixo, que fica sob a mandíbula superior nativa.
BEAK_MOUTH_LINES = {
    "closed": [(16, 78), (22, 73), (30, 80), (40, 89), (50, 94), (60, 97), (70, 97), (80, 97), (88, 100), (94, 107),
               (98, 115), (102, 125)],
    "soft": [(14, 84), (20, 80), (30, 89), (40, 94), (50, 96), (62, 94), (70, 95), (78, 99), (84, 107), (90, 118),
             (94, 125)],
    "open_small": [(16, 86), (24, 80), (32, 88), (44, 94), (56, 97), (68, 95), (78, 93), (86, 97), (94, 104),
                   (100, 114), (105, 124)],
    "open_mid": [(14, 84), (22, 78), (30, 86), (42, 93), (54, 96), (66, 94), (76, 93), (84, 97), (92, 104),
                 (96, 113), (101, 123)],
    "open_wide": [(15, 82), (24, 77), (32, 86), (44, 92), (56, 95), (68, 93), (80, 92), (90, 98), (96, 105),
                  (102, 113), (108, 121)],
    "open_max": [(14, 90), (22, 84), (30, 88), (40, 93), (52, 95), (66, 94), (78, 91), (86, 95), (92, 101),
                 (97, 111), (102, 121)],
    "round_o": [(12, 84), (26, 80), (40, 82), (52, 84), (61, 88), (70, 82), (78, 83), (84, 88), (90, 96)]}
# Bico em "O": recorte -> cabeça da parte de baixo (linha da boca, contorno da mandíbula e a abertura redonda).
ROUND_O_PAIRS = [((12, 84), (232, 340)), ((26, 80), (251, 352)), ((40, 82), (272, 362)), ((52, 84), (295, 362)),
                 ((61, 88), (318, 359)), ((70, 82), (342, 356)), ((78, 83), (355, 361)), ((84, 88), (364, 371)),
                 ((90, 96), (374, 386)), ((10, 95), (233, 368)), ((13, 110), (241, 398)), ((22, 127), (258, 424)),
                 ((35, 138), (277, 441)), ((52, 146), (302, 452)), ((68, 144), (324, 448)), ((80, 134), (343, 434)),
                 ((87, 120), (362, 415)), ((83, 106), (360, 391)), ((55, 105), (314, 390)), ((68, 122), (332, 417)),
                 ((80, 105), (353, 388))]
# Correspondências recorte do bico fechado -> cabeça: (boca, sobre a linha da boca) e (resto do contorno).
BEAK_MOUTH_PAIRS = [((104, 126), (393, 405)), ((101, 122), (385, 392)), ((98, 117), (375, 381)), ((96, 112), (369, 371)),
                    ((88, 101), (361, 360)), ((80, 97), (350, 353)), ((70, 97), (325, 355)), ((60, 97), (305, 362)),
                    ((50, 94), (290, 364)), ((40, 89), (272, 362)), ((30, 80), (255, 352)), ((22, 73), (240, 341)),
                    ((16, 75), (232, 338))]
BEAK_OUTLINE_PAIRS = [((82, 9.5), (322, 198)), ((100, 15), (361, 209)), ((115, 30), (392, 232)), ((125, 50), (413, 265)),
                      ((128, 73), (421, 316)), ((124, 95), (414, 362)), ((115, 112), (405, 387)), ((65, 18), (291, 209)),
                      ((60, 22), (279, 221)), ((50, 38), (263, 248)), ((41, 54), (254, 276)), ((33, 63), (248, 305)),
                      ((24, 70), (241, 325)), ((73, 32), (293, 254)), ((17, 90), (234, 356)), ((24, 104), (243, 377)),
                      ((33, 117), (255, 398)), ((45, 125), (272, 415)), ((58, 130), (292, 426)), ((72, 129), (315, 423)),
                      ((84, 124), (338, 409)), ((93, 116), (356, 390))]
# Cabeça (px): contorno externo da mandíbula superior nativa, do gancho à base, e a borda de baixo do traço da boca.
BEAK_NATIVE_EDGE = [(386, 401), (389, 404.5), (393.5, 406.5), (397.2, 403.6), (400.9, 398), (407.4, 386), (414.3, 368),
                    (418.7, 350), (421.3, 332), (421.9, 314), (420.5, 296), (416.4, 278), (410, 262), (404, 251),
                    (398, 242.2), (392, 234.7), (386, 228.1), (380, 222.5), (374, 217.4), (368, 213.1), (362, 209.8),
                    (356, 207.5), (350, 205.6), (344, 204.1), (338, 202.8), (332, 201.8), (326, 201.1), (320, 199.6),
                    (313, 198.8), (306, 199.3), (296, 203.8), (285, 212.5), (275, 224.5), (266, 240), (260, 254),
                    (256, 270), (253, 285), (250, 300), (246, 317), (243.5, 324), (239.5, 328), (235, 332), (231.5, 338),
                    (228.5, 346)]
BEAK_MOUTH_EDGE = [(231, 350), (237, 346.4), (250.6, 355.7), (265, 363), (279, 367), (290.6, 368.6), (302, 367.6),
                   (313.4, 365), (325, 362.4), (336, 360.4), (345, 359.3), (353.4, 360.4), (362, 363), (368.4, 366.7),
                   (375, 371.4), (379, 378), (383.4, 386.4), (387, 395), (389.1, 402.1)]
# Mandíbula superior (preenchimento) e narina nativas: a "pintura" do bico fechado sai daqui.
BEAK_UPPER_NATIVE = [(306, 201), (320, 201), (350, 207), (375, 216), (390, 229), (402, 243), (412, 261), (418, 283),
                     (421, 310), (420, 335), (416, 358), (408, 380), (398, 399), (392, 405), (386, 395), (378, 379),
                     (368, 370), (355, 357), (345, 353), (325, 355), (305, 362), (290, 364), (270, 361), (250, 350),
                     (232, 340), (236, 330), (246, 318), (250, 300), (256, 270), (266, 240), (285, 213)]
BEAK_NOSTRIL = (292.5, 255.0)
BEAK_CANVAS = (500, 540)           # (largura, altura) em px da cabeça onde cada bico é desenhado
BEAK_RENDER_RECT = (180, 150, 300, 390)  # área com bico (x, y, w, h), em px da cabeça
BEAK_CORNER = (232.0, 345.0)       # canto da boca, eixo da mandíbula de baixo
BEAK_SOFT_OPEN_DEG = 5.0           # o bico "soft" é o fechado da prancha com a mandíbula levemente aberta

# Cores da queratina (cinzas do bico do jogo) e da boca, por luminância da prancha.
BEAK_INK = np.array((32, 20, 21), np.float32)
BEAK_GREY_RAMP = [(0, (30, 19, 20)), (80, (33, 22, 23)), (112, (46, 36, 42)), (146, (60, 54, 64)), (158, (67, 62, 74)),
                  (180, (80, 74, 86)), (188, (89, 84, 94)), (196, (103, 98, 105)), (205, (121, 115, 118)),
                  (212, (150, 138, 126)), (225, (178, 161, 139)), (240, (200, 185, 163)), (255, (214, 200, 180))]
BEAK_MOUTH_RAMP = [(0, (32, 20, 21)), (45, (48, 22, 24)), (78, (81, 34, 37)), (128, (153, 65, 58)),
                   (160, (214, 105, 86)), (200, (234, 135, 112)), (255, (245, 170, 150))]
LUMA = np.array([0.299, 0.587, 0.114], np.float32)

# Níveis da sincronia labial (abertura 0..1 que abre cada bico e a que volta ao anterior).
LIP_SYNC = {
    "slot": "beak",
    "holdSeconds": 0.07,
    "levels": [{"attachment": "closed"},
               {"attachment": "soft", "open": 0.32, "close": 0.28},
               {"attachment": "round_o", "open": 0.39, "close": 0.34},
               {"attachment": "open_small", "open": 0.45, "close": 0.4},
               {"attachment": "open_mid", "open": 0.53, "close": 0.47},
               {"attachment": "open_wide", "open": 0.62, "close": 0.56},
               {"attachment": "open_max", "open": 0.78, "close": 0.68}],
}
# Só a cabeça sem bico pisca (as cabeças de expressão têm os olhos pintados).
BLINK = {"slot": "eyelid", "attachment": "closed", "whenHead": ["beakless"]}

# ───────────────────────────── Íris âmbar (px da cabeça) ─────────────────────────────

# Elipse externa (cx, cy, semieixo x, semieixo y) da íris da cabeça neutra e das cabeças que vieram com íris escura.
IRIS_NEUTRAL = (208.75, 296.25, 24.75, 31.25)
IRIS_UNIFY = {"chr_lala_head_gentle_doubt": (206.5, 300.4, 24.45, 29.4),
              "chr_lala_head_incentive": (207.9, 297.5, 22.5, 30.4),
              "chr_lala_head_victory": (206.75, 299.0, 23.75, 32.0)}
IRIS_INSET = 2.2  # o anel escuro em volta da íris continua sendo o da própria expressão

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
    ("head", 70, {"beakless": ("head_crested", "head_crested_q", "chr_lala_head_beakless"),
                  "victory": ("head_crested", "head_crested_q", "chr_lala_head_victory"),
                  "gentle_doubt": ("head_crested", "head_crested_q", "chr_lala_head_gentle_doubt"),
                  "incentive": ("head_crested", "head_crested_q", "chr_lala_head_incentive"),
                  "startled": ("head_crested", "head_crested_q", "chr_lala_head_startled"),
                  "courageous": ("head_crested", "head_crested_q", "chr_lala_head_courageous")}),
    ("beak", 71, {name: ("beak", None, f"chr_lala_beak_{name}") for name in BEAK_NAMES}),
    ("eyelid", 72, {"closed": ("eyelid", None, "chr_lala_eyelid_closed")}),
    ("wing_near_open", 80, {"open": ("wing_front_open", None, "chr_lala_wing_front_open")}),
    ("prop", 90, {"compass": ("compass", None, "chr_lala_prop_compass_open")}),
)

# Estado (nome de LalaExpression) -> {slot: anexo}. "beak": "lip" = o bico escolhido pela sincronia labial (LIP_SYNC).
# A pálpebra não entra nos estados: o runtime a desenha no piscar, só quando a cabeça é "beakless" (BLINK).
_BASE = {"tail": "default", "legs": "default", "torso": "default", "wing_near": "folded", "head": "beakless",
         "beak": "lip"}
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


def read_inbox(path: Path, limit: int = MAX_SOURCE_BYTES) -> bytes:
    """
    Lê um arquivo de assets/art/_inbox_raw: recusa caminho que saia da pasta, link simbólico ou junção no trajeto
    (CWE-22/59) e arquivo acima do limite (CWE-400).
    """
    try:
        parts = path.absolute().relative_to(INBOX_RAW.absolute()).parts
    except ValueError:
        raise RigBuildError(f"caminho fora de assets/art/_inbox_raw: {display_path(path)}") from None
    current = INBOX_RAW
    for part in parts:
        if part in ("", ".", ".."):
            raise RigBuildError(f"caminho recusado na pasta de entrada: {display_path(path)}")
        current = current / part
        if current.is_symlink() or current.is_junction():
            raise RigBuildError(f"link ou junção recusado na pasta de entrada: {display_path(current)}")
    if not current.is_file():
        raise RigBuildError(f"arquivo de origem ausente: {display_path(path)}. A arte é necessária; sem ela use "
                            "--from-masters.")
    try:
        return read_confined(current, INBOX_RAW, limit)
    except (OSError, ValueError) as exc:
        raise RigBuildError(f"arquivo recusado ({display_path(path)}): {exc}") from exc


def load_piece(review: Path, key: str) -> np.ndarray:
    """Lê uma peça retocada (RGBA direto, uint8), conferindo existência e dimensões."""
    piece = PIECES[key]
    path = review / piece.rel
    with Image.open(io.BytesIO(read_inbox(path)), formats=("PNG",)) as im:
        if im.size != piece.size:
            raise RigBuildError(
                f"peça {display_path(path)} tem {im.size[0]}x{im.size[1]} px; esperado {piece.size[0]}x{piece.size[1]}. "
                "As transformações do rig valem só para o enquadramento medido: refaça o registro e atualize PIECES.")
        return np.array(im.convert("RGBA"), dtype=np.uint8)


def board_path() -> Path:
    return INBOX_RAW.joinpath(*BOARD_PARTS)


def load_board() -> np.ndarray:
    """Prancha dos bicos (RGB uint8): o arquivo precisa ser exatamente o medido em BEAK_BOXES."""
    path = board_path()
    raw = read_inbox(path)
    if hashlib.sha256(raw).hexdigest() != BOARD_SHA256:
        raise RigBuildError(f"{display_path(path)} mudou (SHA-256 diferente): as caixas e os pontos dos bicos valem só "
                            "para a prancha medida.")
    with Image.open(io.BytesIO(raw), formats=("JPEG",)) as im:
        if im.size != BOARD_SIZE:
            raise RigBuildError(f"{display_path(path)} mede {im.size[0]}x{im.size[1]} px; esperado "
                                f"{BOARD_SIZE[0]}x{BOARD_SIZE[1]}.")
        return np.array(im.convert("RGB"), dtype=np.uint8)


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


# ───────────────────────────── Geometria (px da cabeça) ─────────────────────────────


def polygon_coverage(size: tuple[int, int], points) -> np.ndarray:
    """Cobertura 0..1 de um polígono (centros de pixel) numa imagem de tamanho (largura, altura)."""
    return coverage(supersampled_polygon((0, 0, *size), points))[:, :, 0]


def disk(radius: int) -> np.ndarray:
    return cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * radius + 1, 2 * radius + 1))


def colour_ramp(values: np.ndarray, ramp) -> np.ndarray:
    """Cor RGB por luminância, interpolada na tabela [(luminância, cor)]."""
    stops = [p for p, _ in ramp]
    return np.stack([np.interp(values, stops, [c[k] for _, c in ramp]) for k in range(3)], axis=-1).astype(np.float32)


def similarity(source, target) -> np.ndarray:
    """Matriz 3x3 da semelhança (escala, rotação e translação) que melhor leva 'source' em 'target'."""
    rows: list[list[float]] = []
    values: list[float] = []
    for (x, y), (u, v) in zip(source, target, strict=True):
        rows.append([x, -y, 1.0, 0.0])
        values.append(u)
        rows.append([y, x, 0.0, 1.0])
        values.append(v)
    a, b, tx, ty = np.linalg.lstsq(np.array(rows, np.float64), np.array(values, np.float64), rcond=None)[0]
    return np.array([[a, -b, tx], [b, a, ty], [0.0, 0.0, 1.0]])


def _arc_lengths(line) -> tuple[np.ndarray, np.ndarray]:
    points = np.array(line, np.float64)
    lengths = np.concatenate([[0.0], np.cumsum(np.hypot(*np.diff(points, axis=0).T))])
    return points, lengths


def fraction_along(line, point) -> float:
    """Fração do comprimento da polilinha no ponto dela mais próximo de 'point'."""
    points, lengths = _arc_lengths(line)
    best: tuple[float, float] | None = None
    for k in range(len(points) - 1):
        a, ab = points[k], points[k + 1] - points[k]
        t = float(np.clip((np.array(point, np.float64) - a) @ ab / max(float(ab @ ab), 1e-9), 0.0, 1.0))
        distance = float(np.hypot(*(np.array(point) - (a + t * ab))))
        if best is None or distance < best[0]:
            best = (distance, float((lengths[k] + t * np.hypot(*ab)) / lengths[-1]))
    return best[1]


def point_along(line, fraction: float) -> tuple[float, float]:
    points, lengths = _arc_lengths(line)
    return (float(np.interp(fraction, lengths / lengths[-1], points[:, 0])),
            float(np.interp(fraction, lengths / lengths[-1], points[:, 1])))


def canvas_window(image: np.ndarray, origin: tuple[int, int], rect: tuple[int, int, int, int]) -> np.ndarray:
    """Recorte 'rect' (canvas) de uma imagem cujo canto superior esquerdo está em 'origin'; fora dela, transparente."""
    x, y, w, h = rect
    left, top = x - origin[0], y - origin[1]
    out = np.zeros((h, w, image.shape[2]), image.dtype)
    x0, y0 = max(left, 0), max(top, 0)
    x1, y1 = min(left + w, image.shape[1]), min(top + h, image.shape[0])
    if x0 < x1 and y0 < y1:
        out[y0 - top:y1 - top, x0 - left:x1 - left] = image[y0:y1, x0:x1]
    return out


def over(top: np.ndarray, bottom: np.ndarray) -> np.ndarray:
    """Composição "top sobre bottom" em pré-multiplicado (alfa em 0..255)."""
    return top + bottom * (1.0 - top[:, :, 3:4] / 255.0)


# ───────────────────────────── Cabeça sem bico ─────────────────────────────


def remove_closed_beak(art: np.ndarray, margin: int) -> np.ndarray:
    """
    Tira o bico fechado da cabeça (RGBA direto em HEAD_RECT com 'margin' px de folga) e reconstrói o rosto escondido:
    azul e penas vizinhos, o anel amarelo do olho espelhado e o contorno do rosto. Devolve RGBA direto.
    """
    def moved(points):
        return [(px + margin, py + margin) for px, py in points]

    rgb = art[:, :, :3].astype(np.float32)
    alpha = art[:, :, 3].astype(np.float32) / 255.0
    height, width = alpha.shape
    size = (width, height)
    columns, rows = np.meshgrid(np.arange(width), np.arange(height))
    hx, hy = columns - margin, rows - margin  # px da cabeça

    core = polygon_coverage(size, moved(CLOSED_BEAK))
    removal = cv2.dilate(core, disk(2))
    # o traço do contorno do bico passa um pouco do polígono: entra junto
    ink = ((rgb @ LUMA) < 110) & (alpha > 0.3) & (cv2.dilate(core, disk(7)) > 0.5)
    removal = np.maximum(removal, cv2.dilate(ink.astype(np.float32), disk(2)) * (cv2.dilate(core, disk(8)) > 0.5))
    removal = np.where((hx < 318) & (hy < 197), 0.0, removal)  # o contorno da testa fica (o bico começa abaixo)
    removal = removal * (1.0 - polygon_coverage(size, moved(SMILE_CREASE)))  # o risco do sorriso é do rosto
    face = polygon_coverage(size, moved(FACE_CONTOUR + [(150, 470), (150, 192)]))

    hsv = cv2.cvtColor(np.ascontiguousarray(art[:, :, :3]), cv2.COLOR_RGB2HSV).astype(int)
    blue = (hsv[:, :, 0] >= 90) & (hsv[:, :, 0] <= 125) & (hsv[:, :, 2] > 110) & (alpha > 0.98) & (removal < 0.01)
    blue = cv2.erode(blue.astype(np.uint8), np.ones((5, 5), np.uint8)) > 0
    _, (iy, ix) = ndimage.distance_transform_edt(~blue, return_indices=True)
    low = cv2.GaussianBlur(rgb[iy, ix], (0, 0), 14.0)
    # textura de penas: o detalhe de um trecho limpo do pescoço, deslocado sobre a área preenchida
    detail = rgb - cv2.GaussianBlur(rgb, (0, 0), 5.0)
    donor_x = np.clip(columns - 128, 0, width - 1)
    donor_y = np.clip(rows + 40, 0, height - 1)
    donor_blue = cv2.GaussianBlur(blue[donor_y, donor_x].astype(np.float32), (0, 0), 3.0)[:, :, None]
    fill = low + detail[donor_y, donor_x] * 0.8 * donor_blue

    # anel amarelo: espelhado do lado esquerdo do anel, que está limpo
    cx, cy, ax, ay = EYE_RING
    rho = np.sqrt(((hx - cx) / ax) ** 2 + ((hy - cy) / ay) ** 2)
    ring = np.clip((1.0 - rho) * min(ax, ay) + 0.5, 0.0, 1.0)[:, :, None]
    mirror_x = np.clip(np.round(2 * (cx + margin) - columns).astype(int), 0, width - 1)
    ring_rgb = rgb[rows, mirror_x]
    fill = fill * (1.0 - ring) + ring_rgb * ring
    # o filete azul que sobrava entre o anel e o bico vira anel (senão fica um risco azul no meio do amarelo)
    strip = (ring[:, :, 0] > 0.0) & (hsv[:, :, 0] >= 90) & (hsv[:, :, 0] <= 125) & (alpha > 0.9)
    strip &= (hx > 244) & (hy > 230) & (hy < 340)
    strip_weight = cv2.GaussianBlur(cv2.dilate(strip.astype(np.float32), disk(1)), (0, 0), 0.8) * ring[:, :, 0]
    removal = np.maximum(removal, strip_weight)

    # junto da arte preservada a cor continua a vizinha (sem faixa clara nem costura)
    valid = (alpha > 0.98) & (removal < 0.01) & ((rgb @ LUMA) > 80)
    valid = cv2.erode(valid.astype(np.uint8), np.ones((3, 3), np.uint8)) > 0
    near_distance, (jy, jx) = ndimage.distance_transform_edt(~valid, return_indices=True)
    near = cv2.GaussianBlur(rgb[jy, jx], (0, 0), 2.0)
    near_weight = np.clip((14.0 - near_distance) / 10.0, 0.0, 1.0)[:, :, None]
    fill = fill * (1.0 - near_weight) + near * near_weight
    fill = np.where(strip_weight[:, :, None] > 0.02, ring_rgb, fill)

    # traço do contorno do rosto (faixa interna de FACE_STROKE px)
    line = np.full((height * SUPERSAMPLE, width * SUPERSAMPLE), 255, np.uint8)
    points = np.round((np.array(moved(FACE_CONTOUR), np.float64) + 0.5) * SUPERSAMPLE - 0.5).astype(np.int32)
    cv2.polylines(line, [points], False, 0, 1)
    distance = cv2.resize(cv2.distanceTransform(line, cv2.DIST_L2, 5), size, interpolation=cv2.INTER_AREA) / SUPERSAMPLE
    stroke = np.clip(FACE_STROKE - distance + 0.5, 0.0, 1.0) * face * np.clip((hy - 191.0) / 4.0, 0.0, 1.0)
    fill = fill * (1.0 - stroke[:, :, None]) + BEAK_INK * stroke[:, :, None]

    # composição pré-multiplicada: fora do bico vale a arte; dentro dele, o rosto até o contorno
    inside = removal[:, :, None]
    premul = rgb * alpha[:, :, None] * (1.0 - inside) + fill * face[:, :, None] * inside
    out_alpha = alpha[:, :, None] * (1.0 - inside) + face[:, :, None] * inside
    out_rgb = np.where(out_alpha > 1e-3, premul / np.maximum(out_alpha, 1e-3), 0.0)
    return np.dstack([np.clip(out_rgb, 0, 255), np.clip(out_alpha * 255.0, 0, 255)]).round().astype(np.uint8)


# ───────────────────────────── Íris âmbar ─────────────────────────────


def unify_iris(image: np.ndarray, rect: tuple[int, int, int, int], ellipse: tuple[float, float, float, float],
               donor: np.ndarray) -> np.ndarray:
    """Copia a íris âmbar da cabeça neutra ('donor', HEAD_RECT) para o olho da expressão (pré-multiplicado)."""
    cx, cy, a, b = ellipse
    sx, sy, sa, sb = IRIS_NEUTRAL
    x, y, w, h = rect
    left, top = x - HEAD_RECT[0], y - HEAD_RECT[1]
    columns, rows = np.meshgrid(np.arange(w, dtype=np.float32), np.arange(h, dtype=np.float32))
    map_x = (sx + (columns + left - cx) / a * sa).astype(np.float32)
    map_y = (sy + (rows + top - cy) / b * sb).astype(np.float32)
    moved = clamp_premultiplied(cv2.remap(donor, map_x, map_y, cv2.INTER_CUBIC))
    mask = np.zeros((h * SUPERSAMPLE, w * SUPERSAMPLE), np.uint8)
    center = (round(((cx - left + 0.5) * SUPERSAMPLE - 0.5) * 16), round(((cy - top + 0.5) * SUPERSAMPLE - 0.5) * 16))
    axes = (round((a - IRIS_INSET) * SUPERSAMPLE * 16), round((b - IRIS_INSET) * SUPERSAMPLE * 16))
    cv2.ellipse(mask, center, axes, 0, 0, 360, 255, -1, cv2.LINE_AA, shift=4)
    weight = coverage(mask)
    return image * (1.0 - weight) + moved * weight


# ───────────────────────────── Bicos da prancha ─────────────────────────────


class BeakPainter:
    """
    Desenha cada bico da prancha em coordenadas da cabeça (BEAK_CANVAS), pré-multiplicado. A mandíbula superior é a da
    própria cabeça (igual em todos, não "pula" na fala); da prancha espelhada vêm a mandíbula de baixo, a boca e a
    língua, repintadas nos cinzas do bico. Do bico em "O" (desenhado mais de frente) vem só a parte de baixo, com a
    abertura redonda.
    """

    def __init__(self, board: np.ndarray, head: np.ndarray) -> None:
        width, height = BEAK_CANVAS
        self.board = board
        self.head = np.zeros((height, width, 4), np.float32)
        self.head[:head.shape[0], :head.shape[1]] = head
        self.paint = self._native_paint(to_straight_u8(head)[:, :, :3])
        silhouette = [p for p in BEAK_NATIVE_EDGE if not (p[0] < 228 and p[1] > 346)] + BEAK_MOUTH_EDGE
        self.upper = self.head * polygon_coverage(BEAK_CANVAS, silhouette)[:, :, None]
        # no canto da boca o recorte leva um pouco da face amarela, que ficaria por cima da mandíbula dos bicos abertos
        corner = polygon_coverage(BEAK_CANVAS, [(222, 334), (236, 334), (236, 356), (222, 356)]) > 0.5
        self.upper[corner & (self.upper[:, :, 0] - self.upper[:, :, 2] > 0.1 * self.upper[:, :, 3])] = 0.0
        self._cache: dict[str, np.ndarray] = {}

    @staticmethod
    def _native_paint(rgb: np.ndarray) -> np.ndarray:
        """Pintura da mandíbula superior nativa sem os traços (menos a narina), estendida para fora dela."""
        rgb = rgb.astype(np.float32)
        height, width = rgb.shape[:2]
        region = polygon_coverage((width, height), BEAK_UPPER_NATIVE) > 0.5
        inner = cv2.erode(region.astype(np.uint8), disk(9)) > 0
        columns, rows = np.meshgrid(np.arange(width), np.arange(height))
        nostril = (columns - BEAK_NOSTRIL[0]) ** 2 + (rows - BEAK_NOSTRIL[1]) ** 2 < 13.0 ** 2
        valid = (inner & ((rgb @ LUMA) >= 52)) | nostril
        _, (iy, ix) = ndimage.distance_transform_edt(~valid, return_indices=True)
        filled = rgb[iy, ix]
        soft = cv2.GaussianBlur(filled, (0, 0), 3.0)
        weight = cv2.GaussianBlur((~valid).astype(np.float32), (0, 0), 1.2)[:, :, None]
        return filled * (1.0 - weight) + soft * weight

    def _layers(self, name: str) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
        """
        Recorte espelhado e ampliado: (alfa, tinta, peso da boca, peso da mandíbula superior), cor da boca e queratina
        repintada.
        """
        x, y, w, h = BEAK_BOXES[name]
        up = BEAK_UP
        crop = self.board[y - BEAK_MARGIN:y + h + BEAK_MARGIN, x - BEAK_MARGIN:x + w + BEAK_MARGIN][:, ::-1]
        big = cv2.resize(np.ascontiguousarray(crop), None, fx=up, fy=up, interpolation=cv2.INTER_CUBIC)
        big = np.clip(cv2.GaussianBlur(big.astype(np.float32), (0, 0), 0.45 * up), 0, 255)
        lum = big @ LUMA
        red, green, blue = big[:, :, 0], big[:, :, 1], big[:, :, 2]

        solid = (big.min(axis=2) < 200).astype(np.uint8)
        _, labels, stats, _ = cv2.connectedComponentsWithStats(solid)
        solid = (labels == 1 + np.argmax(stats[1:, cv2.CC_STAT_AREA])).astype(np.uint8)
        contours, _ = cv2.findContours(solid, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_NONE)
        filled = np.zeros_like(solid)
        cv2.drawContours(filled, contours, -1, 1, -1)
        # silhueta lisa (sem os degraus do JPEG)
        smooth = cv2.GaussianBlur(filled.astype(np.float32), (0, 0), 0.6 * up)
        alpha = np.clip((smooth - 0.5) * 2.2 * up * 0.6 + 0.5, 0, 1)
        inside = cv2.erode((alpha > 0.5).astype(np.uint8), disk(int(0.8 * up))) > 0

        # boca: avermelhada ou rosada, sem o laranja da queratina (verde-azul alto) nem a tinta
        mouth = ((green - blue < 36) & (red - green > 26) & (red > 88) & (lum > 55) & (filled > 0)).astype(np.uint8)
        mouth = cv2.morphologyEx(mouth, cv2.MORPH_OPEN, disk(int(0.6 * up)))
        count, labels, stats, _ = cv2.connectedComponentsWithStats(mouth)
        keep = [j for j in range(1, count) if stats[j, cv2.CC_STAT_AREA] >= 50 * up * up]
        mouth = np.isin(labels, keep).astype(np.uint8)
        mouth_weight = cv2.dilate(mouth, disk(int(0.6 * up))).astype(np.float32)
        mouth_weight = cv2.GaussianBlur(mouth_weight, (0, 0), 0.35 * up) * np.clip((lum - 48) / 14.0, 0, 1)

        # tinta: o escuro (dentro da boca o limiar é mais baixo, para o interior não virar traço); a borda é toda tinta
        high = np.where(mouth_weight > 0.3, 72.0, 118.0)
        low = np.where(mouth_weight > 0.3, 48.0, 62.0)
        ink = np.where(~inside, 1.0, np.clip((high - lum) / (high - low), 0, 1))
        nx, ny = BEAK_ANCHORS[name][0]
        rows, columns = np.mgrid[0:lum.shape[0], 0:lum.shape[1]].astype(np.float32)
        ink = np.where(((columns / up - nx) / 7.0) ** 2 + ((rows / up - ny) / 9.0) ** 2 < 1.0, 0.0, ink)  # narina

        line = BEAK_MOUTH_LINES[name]
        hook_x, hook_y = line[-1]
        upper = [(-20, -20), (200, -20), (200, hook_y + 7), (hook_x + 2, hook_y + 7), *line[::-1], (-20, line[0][1])]
        upper_weight = np.zeros(lum.shape, np.uint8)
        points = np.round(np.array(upper, np.float64) * up * 16).astype(np.int32)
        cv2.fillPoly(upper_weight, [points], 255, lineType=cv2.LINE_AA, shift=4)
        upper_weight = cv2.GaussianBlur(upper_weight.astype(np.float32) / 255.0, (0, 0), 0.5 * up)

        masks = np.stack([alpha, ink, mouth_weight, upper_weight], axis=-1).astype(np.float32)
        return masks, colour_ramp(lum, BEAK_MOUTH_RAMP), colour_ramp(lum, BEAK_GREY_RAMP)

    def _sources(self, name: str, points: np.ndarray) -> np.ndarray:
        """Para cada ponto da cabeça, o ponto do recorte do bico que cai ali."""
        if name == "round_o":
            sources, targets = [p for p, _ in ROUND_O_PAIRS], [q for _, q in ROUND_O_PAIRS]
        else:
            anchors = BEAK_ANCHORS[name]
            from_closed = (np.eye(3) if name == "closed"
                           else np.linalg.inv(similarity(anchors, BEAK_ANCHORS["closed"][:len(anchors)])))

            def moved(point):
                return tuple((from_closed @ (point[0], point[1], 1.0))[:2])

            # a linha da boca de cada bico vai exatamente sobre a linha da boca da cabeça (mesma fração do comprimento)
            line = BEAK_MOUTH_LINES[name]
            sources = [point_along(line, fraction_along(BEAK_MOUTH_LINES["closed"], p)) for p, _ in BEAK_MOUTH_PAIRS]
            sources += [moved(p) for p, _ in BEAK_OUTLINE_PAIRS]
            targets = [q for _, q in BEAK_MOUTH_PAIRS + BEAK_OUTLINE_PAIRS]
        spline = RBFInterpolator(np.array(targets, np.float64), np.array(sources, np.float64),
                                 kernel="thin_plate_spline", smoothing=4.0)
        return spline(points)

    def _board_layer(self, name: str) -> np.ndarray:
        """O bico da prancha deformado sobre a cabeça (pré-multiplicado, 3x superamostrado e reduzido)."""
        x0, y0, w, h = BEAK_RENDER_RECT
        ss = 3
        rows, columns = np.mgrid[0:h * ss, 0:w * ss].astype(np.float64)
        points = np.c_[x0 + (columns.ravel() + 0.5) / ss - 0.5, y0 + (rows.ravel() + 0.5) / ss - 0.5]
        source = self._sources(name, points)
        map_x = ((source[:, 0] + 0.5) * BEAK_UP - 0.5).reshape(h * ss, w * ss).astype(np.float32)
        map_y = ((source[:, 1] + 0.5) * BEAK_UP - 0.5).reshape(h * ss, w * ss).astype(np.float32)
        masks, mouth_rgb, grey = self._layers(name)
        masks = cv2.remap(masks, map_x, map_y, cv2.INTER_LINEAR, borderMode=cv2.BORDER_CONSTANT,
                          borderValue=(0, 0, 0, 0))
        mouth_rgb = cv2.remap(mouth_rgb, map_x, map_y, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
        grey = cv2.remap(grey, map_x, map_y, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
        alpha, ink, mouth_weight, upper = (masks[:, :, k] for k in range(4))

        head_x = np.clip(np.round(points[:, 0]).astype(int), 0, self.paint.shape[1] - 1).reshape(h * ss, w * ss)
        head_y = np.clip(np.round(points[:, 1]).astype(int), 0, self.paint.shape[0] - 1).reshape(h * ss, w * ss)
        fill = grey * (1.0 - upper[:, :, None]) + self.paint[head_y, head_x] * upper[:, :, None]
        fill = fill * (1.0 - mouth_weight[:, :, None]) + mouth_rgb * mouth_weight[:, :, None]
        colour = fill * (1.0 - ink[:, :, None]) + BEAK_INK * ink[:, :, None]

        # nada da prancha passa do contorno externo do bico da cabeça
        edge = [((x - x0 + 0.5) * ss - 0.5, (y - y0 + 0.5) * ss - 0.5) for x, y in BEAK_NATIVE_EDGE]
        far = [((x - x0) * ss, (y - y0) * ss) for x, y in ((130, 362), (130, 150), (470, 150), (470, 418),
                                                          (BEAK_NATIVE_EDGE[0][0], 418))]
        outside = np.zeros((h * ss, w * ss), np.uint8)
        cv2.fillPoly(outside, [np.round(np.array(edge + far, np.float64) * 16).astype(np.int32)], 255,
                     lineType=cv2.LINE_8, shift=4)
        alpha = np.where(outside > 0, 0.0, alpha)

        layer = np.dstack([colour * alpha[:, :, None], alpha * 255.0]).astype(np.float32)
        layer = cv2.resize(layer, (w, h), interpolation=cv2.INTER_AREA)
        return canvas_window(layer, (x0, y0), (0, 0, *BEAK_CANVAS))

    @staticmethod
    def _trim_hook_slivers(layer: np.ndarray) -> np.ndarray:
        """A ponta do gancho da prancha sobra como lascas finas sob o gancho nativo: a abertura morfológica remove."""
        alpha = layer[:, :, 3]
        big = cv2.resize(alpha, None, fx=4, fy=4, interpolation=cv2.INTER_CUBIC)
        opened = cv2.morphologyEx(big, cv2.MORPH_OPEN, disk(20))
        opened = cv2.resize(opened, (alpha.shape[1], alpha.shape[0]), interpolation=cv2.INTER_AREA)
        keep = np.where(alpha > 0.5, np.clip(opened / np.maximum(alpha, 0.5), 0.0, 1.0), 1.0)
        region = polygon_coverage(BEAK_CANVAS, [(357, 356), (430, 356), (430, 415), (380, 415), (364, 398), (357, 376)])
        keep = 1.0 - cv2.GaussianBlur(region, (0, 0), 1.5) * (1.0 - keep)
        return layer * keep[:, :, None].astype(np.float32)

    @staticmethod
    def _close_corner(layer: np.ndarray) -> np.ndarray:
        """Nos bicos abertos a mandíbula de baixo passa à esquerda do canto da boca: em vez da beirada reta, uma curva
        com traço liga o canto ao contorno dela."""
        cx, cy = BEAK_CORNER
        columns = np.flatnonzero(layer[int(cy) + 15, :int(cx) + 20, 3] > 128)
        if not columns.size or columns[0] > cx - 3:
            return layer
        left = float(columns[0]) + 2.0
        t = np.linspace(0.0, 1.0, 32)[:, None]
        start, bend, end = np.array((cx + 5, cy - 1)), np.array((left, cy - 3)), np.array((left, cy + 15))
        curve = (1.0 - t) ** 2 * start + 2.0 * (1.0 - t) * t * bend + t ** 2 * end
        outside = polygon_coverage(BEAK_CANVAS, [(left - 12, cy + 15), (left - 12, cy - 30), (cx + 5, cy - 30),
                                                 *(tuple(point) for point in curve)])
        layer = layer * (1.0 - outside)[:, :, None].astype(np.float32)
        ss, (width, height) = 4, BEAK_CANVAS
        stroke = np.zeros((height * ss, width * ss), np.uint8)
        cv2.polylines(stroke, [np.round(curve * ss).astype(np.int32)], False, 255, 6 * ss, cv2.LINE_AA)
        stroke = cv2.resize(stroke, (width, height), interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0
        stroke *= cv2.dilate((layer[:, :, 3] > 128).astype(np.uint8), disk(5))  # só junto da mandíbula
        ink = np.array((*BEAK_INK, 255.0), np.float32)
        return over(ink * stroke[:, :, None], layer).astype(np.float32)

    def _drop_jaw(self, lower: np.ndarray, degrees: float) -> np.ndarray:
        """Abre um pouco a mandíbula de baixo (gira no canto da boca) e escurece o vão até a mandíbula de cima."""
        matrix = cv2.getRotationMatrix2D(BEAK_CORNER, -degrees, 1.0)
        turned = cv2.warpAffine(lower, matrix, BEAK_CANVAS, flags=cv2.INTER_LINEAR)
        edge = BEAK_MOUTH_EDGE[1:14]  # do canto à junção sob o gancho
        top = [(x, y - 3.0) for x, y in edge]
        bottom = [tuple(matrix @ (x, y, 1.0)) for x, y in edge]
        gap = polygon_coverage(BEAK_CANVAS, top + bottom[::-1])[:, :, None]
        mouth = np.array((*colour_ramp(np.float32(45.0), BEAK_MOUTH_RAMP), 255.0), np.float32)
        # o canto direito do vão é fechado pelo traço do bico (sem ele sobraria uma beirada reta, sem contorno)
        ss, (width, height) = 4, BEAK_CANVAS
        stroke = np.zeros((height * ss, width * ss), np.uint8)
        start, end = top[-1], (bottom[-1][0] - 2.5, bottom[-1][1] + 4.0)
        cv2.line(stroke, *(tuple(int(round(v * ss)) for v in p) for p in (start, end)), 255, 6 * ss, cv2.LINE_AA)
        stroke = cv2.resize(stroke, (width, height), interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0
        ink = np.array((*BEAK_INK, 255.0), np.float32)
        return over(ink * stroke[:, :, None], over(turned, mouth * gap))

    def render(self, name: str) -> np.ndarray:
        """Bico completo em BEAK_CANVAS (pré-multiplicado)."""
        if name not in self._cache:
            layer = self._board_layer(name)
            above_mouth = [(x, y - 3.5) for x, y in BEAK_MOUTH_EDGE]
            above_mouth = polygon_coverage(BEAK_CANVAS, [(200, 150), (470, 150), (470, 420), (396, 412),
                                                         *above_mouth[::-1], (200, 330)])
            under_hook = polygon_coverage(BEAK_CANVAS, [(366, 358), (470, 358), (470, 430), (398, 422), (390, 413),
                                                        (381, 404), (371, 391), (366.5, 383), (368, 372)])
            layer = (layer * ((1.0 - above_mouth) * (1.0 - under_hook))[:, :, None]).astype(np.float32)
            if name != "round_o":  # no "O" a borda da abertura é fina e a abertura morfológica a comeria
                layer = self._trim_hook_slivers(layer)
            layer = self._close_corner(layer)
            if name == "soft":
                layer = self._drop_jaw(layer, BEAK_SOFT_OPEN_DEG)
            layer = over(self.upper, layer)
            self._cache[name] = clamp_premultiplied(layer.astype(np.float32))
        return self._cache[name]


# ───────────────────────────── Regiões (masters) ─────────────────────────────


class RegionRenderer:
    """Constrói, sob demanda, cada região do canvas a partir das peças retocadas."""

    def __init__(self, review: Path) -> None:
        self.review = review
        self._cache: dict[str, np.ndarray] = {}
        self._beaks: BeakPainter | None = None
        self._neutral: np.ndarray | None = None

    def closed_head(self, rect: tuple[int, int, int, int]) -> np.ndarray:
        """Cabeça neutra de bico fechado (head_base com o bico da "neutral"), pré-multiplicada."""
        base = self._piece("head_base", rect)
        neutral = self._piece("head_neutral", rect)
        beak = polygon_mask(rect, BEAK_POLY, BEAK_SIGMA)
        head = base * (1.0 - beak) + neutral * beak
        return head * neck_mask(rect, NECK_BASE, 3.0) * contour_mask(rect, BASE_NECK_CONTOUR) \
            * contour_mask(rect, CLOSED_NECK_CONTOUR)

    def neutral_head(self) -> np.ndarray:
        """closed_head em HEAD_RECT (mandíbula superior dos bicos e íris das expressões)."""
        if self._neutral is None:
            self._neutral = self.closed_head(HEAD_RECT)
        return self._neutral

    def beaks(self) -> BeakPainter:
        if self._beaks is None:
            self._beaks = BeakPainter(load_board(), self.neutral_head())
        return self._beaks

    def beakless_head(self) -> tuple[np.ndarray, tuple[int, int]]:
        """Cabeça sem bico com o topete assado por cima, com a folga de conferência do recorte; devolve (imagem, origem)."""
        margin = CLIP_MARGIN
        x, y, w, h = HEAD_RECT
        rect = (x - margin, y - margin, w + 2 * margin, h + 2 * margin)
        closed = voronoi_bleed(to_straight_u8(self.closed_head(rect)))
        face = premultiply(remove_closed_beak(closed, margin))
        crest = self._piece("crest_tuft", rect) * canvas_window(np.ones((CREST_RECT[3], CREST_RECT[2], 1), np.float32),
                                                                 CREST_RECT[:2], rect)
        return over(crest, face), rect[:2]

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

        if region_id == "chr_lala_head_beakless":
            image, origin = self.beakless_head()
            return lambda rect: canvas_window(image, origin, rect)

        if region_id.startswith("chr_lala_beak_"):
            beak = self.beaks().render(region_id.removeprefix("chr_lala_beak_"))
            return lambda rect: canvas_window(beak, HEAD_RECT[:2], rect)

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
            image = image * mask
            if region_id in IRIS_UNIFY:
                image = unify_iris(image, rect, IRIS_UNIFY[region_id], self.neutral_head())
            return image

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
    """11 malhas completas (104 vértices) + 6 quads "lite" (24), na ordem de desenho dos slots."""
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
        grid_mesh("head_crested", "chr_lala_head_victory", head_us, head_vs, table(head_rows)),
        grid_mesh("head_crested_q", "chr_lala_head_victory", unit, unit, rigid(HEAD)),
        grid_mesh("beak", "chr_lala_beak_closed", unit, unit, rigid(HEAD)),
        grid_mesh("eyelid", "chr_lala_eyelid_closed", unit, unit, rigid(HEAD)),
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
        "lipSync": LIP_SYNC,
        "blink": BLINK,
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
    """Vértices desenhados no pior caso do estado (com o bico da sincronia labial e a pálpebra do piscar)."""
    counts = {m["id"]: len(m["vertices"]) // 2 for m in rig["meshes"]}
    slots = {s["id"]: s["attachments"] for s in rig["slots"]}
    chosen = dict(rig["states"][state])
    lip = rig["lipSync"]
    if chosen.get(lip["slot"], "").startswith("lip"):
        chosen[lip["slot"]] = lip["levels"][-1]["attachment"]
    blink = rig["blink"]
    if chosen["head"] in blink["whenHead"]:
        chosen[blink["slot"]] = blink["attachment"]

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
    lip, blink = rig["lipSync"], rig["blink"]
    if lip["slot"] not in attachments or not 2 <= len(lip["levels"]) <= 8:
        problems.append("lipSync: slot inexistente ou fora de 2..8 níveis.")
    previous = 0.0
    for index, level in enumerate(lip["levels"]):
        if level["attachment"] not in attachments.get(lip["slot"], set()):
            problems.append(f"lipSync: anexo inexistente {level['attachment']}.")
        if index > 0 and not (0.0 < level["close"] <= level["open"] <= 1.0 and level["open"] > previous):
            problems.append(f"lipSync: limiares fora de ordem em {level['attachment']}.")
        previous = level.get("open", 0.0)
    if blink["attachment"] not in attachments.get(blink["slot"], set()) \
            or not set(blink["whenHead"]) <= attachments["head"]:
        problems.append("blink: anexo ou cabeça inexistente.")
    for state, chosen in rig["states"].items():
        for slot_id, name in chosen.items():
            if name.startswith("lip"):
                if slot_id != lip["slot"] or (name != "lip" and name.removeprefix("lip:") not in attachments[slot_id]):
                    problems.append(f"estado {state}: sincronia labial inválida {slot_id}={name}.")
            elif name not in attachments.get(slot_id, set()):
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


def region_sources() -> dict[str, tuple[str, ...]]:
    """Chaves de PIECES (ou "board", a prancha dos bicos) usadas por cada desenho do job."""
    sources = {region: (key,) for region, key in PLAIN_REGIONS.items()}
    sources |= {region: (cut[0], "head_base") if region in IRIS_UNIFY else (cut[0],)
                for region, cut in HEAD_CUTS.items()}
    sources |= {f"chr_lala_beak_{name}": ("board", "head_base", "head_neutral") for name in BEAK_NAMES}
    sources |= {
        "chr_lala_head_beakless": ("head_base", "head_neutral", "crest_tuft"),
        "chr_lala_eyelid_closed": ("head_base",),
        "chr_lala_torso_belly": ("torso_belly", "wing_front_folded"),
        "chr_lala_tail_fan": ("tail_fan", "wing_front_folded"),
        PERCH_REGION_ID: ("perch",),
    }
    return sources


def build_provenance(review: Path, out_art: Path) -> dict:
    """SHA-256 da prancha, das peças usadas e de cada master gerado (os bicos, a cabeça sem bico e os demais)."""
    entries: dict[str, dict] = {}

    def source_entry(key: str) -> dict:
        if key not in entries:
            path = board_path() if key == "board" else review / PIECES[key].rel
            raw = read_inbox(path)
            # manifesto de procedência embutido no arquivo (bloco caBX no PNG ou JUMBF no JPEG)
            manifest = b"caBX" in raw or (raw.startswith(b"\xff\xd8") and b"c2pa" in raw)
            entries[key] = {"path": display_path(path), "sha256": hashlib.sha256(raw).hexdigest(), "c2pa": manifest}
        return entries[key]

    sources = region_sources()
    regions = []
    for d in drawings():
        master = out_art / d.file
        regions.append({
            "region": d.id,
            "sources": [source_entry(key) for key in sources[d.id]],
            "produced_by": display_path(master),
            "output_sha256": hashlib.sha256(master.read_bytes()).hexdigest(),
            "output_size": [d.width * MASTER_PX_PER_UNIT, d.height * MASTER_PX_PER_UNIT],
        })
    return {
        "schema_version": 1,
        "rig": RIG_ID,
        "notes": ("Masters derivados de forma determinística das peças retocadas do Lote 2 e dos bicos isolados da "
                  "prancha de recortes da Lalá, por tools/art_pipeline/build_lala_rig.py."),
        "board": {**source_entry("board"), "size": list(BOARD_SIZE),
                  "beaks": {f"chr_lala_beak_{name}": list(BEAK_BOXES[name]) for name in BEAK_NAMES}},
        "regions": regions,
    }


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
    if not args.from_masters:
        provenance = build_provenance(args.review, args.out_art)
        write_text(args.provenance, json.dumps(provenance, ensure_ascii=False, indent=2) + "\n")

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
    parser.add_argument("--provenance", type=Path, default=DEFAULT_PROVENANCE, help="manifesto de proveniência")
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
