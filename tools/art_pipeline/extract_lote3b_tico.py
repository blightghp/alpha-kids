#!/usr/bin/env python3
"""
Lote 3B — Tico (tucano): extração assistida das peças do rig 2D modular.

Fonte (somente leitura):
  assets/art/_inbox_raw/lote3b_bia_tico_krita_review/00_tico_poses_originais/chr_tico_*.png
  Pose de referência do rig: chr_tico_pose_idle.png (canvas 1728x2304): em pé, asas fechadas, bico aberto.
  As asas abertas vêm de chr_tico_flying_idle.png (desenhada menor) e são levadas à escala do canvas da idle.

Saídas em assets/art/_inbox_raw/lote3b_bia_tico_krita_review/:
  01_tico_rig_pecas_modulares/chr_tico_<peça>.png            tronco, asas, cauda, pernas e lenço (margem >= 48 px)
  02_tico_cabecas_e_expressoes/chr_tico_<peça>.png           cabeça (com o olho), pálpebra, bico e interior da boca
  03_tico_maos_e_aderecos/chr_tico_<peça>.png                asas em gesto (outras poses em pé) e o galho
  04_recortes_brutos_com_margem/chr_tico_<peça>__raw_crop.png  recorte retangular intacto da pose usada
  00_GUIAS_E_PROJETOS_KRITA/lote3b_tico_pieces.json          offset, pivô, pai e z no canvas da idle
  00_GUIAS_E_PROJETOS_KRITA/tico_rig.ora                     rig em camadas (ordem z), com as alternativas ocultas
  00_GUIAS_E_PROJETOS_KRITA/tico_expressoes.ora              cabeça, pálpebra, bico e interior da boca em camadas
  00_GUIAS_E_PROJETOS_KRITA/folha_de_contato_tico.png        todas as peças com nome, tamanho e situação
  00_GUIAS_E_PROJETOS_KRITA/GUIA_SECAO_TICO.md               o que retocar ou criar e como conferir o encaixe
  05_reserva/<data_hora>/                                    cópia do que era seu antes de ser regravado

Método (determinístico), o mesmo do Lote 3 (extract_lote3_boards.py, de onde vêm os utilitários genéricos):
  1. A pose idle é dividida em regiões fechadas pelo contorno escuro. Sementes dão nome a cada região; onde o
     contorno é aberto (asa próxima, cauda, coxa, canto do bico) o corte segue polígonos desenhados à mão.
  2. Peça = pixels originais visíveis + preenchimento POR BAIXO deles, restrito ao que uma peça de z maior cobre
     em repouso: a montagem em repouso continua igual à pose idle.
  3. Junta: a peça pai continua sob a filha (ponta arredondada com traço) e a filha repete, num meio disco, os
     próprios pixels do pai; ao dobrar, não abre fresta. Sob o antebraço, a asa de cima repete as penas dele.
  4. Traço compartilhado fica com a peça da frente; o antialias é separado em cor limpa (embaixo) e traço
     translúcido (na frente), para nenhuma das duas levar franja da outra.

Uso: python -B tools/art_pipeline/extract_lote3b_tico.py                  gera tudo (recusa apagar retoque)
     python -B tools/art_pipeline/extract_lote3b_tico.py --so-projetos    só .ora e folha, com os PNGs atuais
     python -B tools/art_pipeline/extract_lote3b_tico.py --forcar         recria tudo (o retoque vai para a reserva)
Requer numpy, scipy, opencv-python e Pillow.
"""
from __future__ import annotations

import argparse
import io
import json
import shutil
import sys
import xml.etree.ElementTree as ET
import zipfile
from datetime import datetime
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage

import extract_lote3_boards as base  # mesma pasta deste script

cv2.setNumThreads(1)
cv2.ocl.setUseOpenCL(False)

REPO_ROOT = base.REPO_ROOT
LOTE_DIR = REPO_ROOT / "assets" / "art" / "_inbox_raw" / "lote3b_bia_tico_krita_review"
POSES_DIR = LOTE_DIR / "00_tico_poses_originais"
PARTS_FOLDER = "01_tico_rig_pecas_modulares"
HEADS_FOLDER = "02_tico_cabecas_e_expressoes"
EXTRAS_FOLDER = "03_tico_maos_e_aderecos"
RAW_FOLDER = "04_recortes_brutos_com_margem"
RESERVE_FOLDER = "05_reserva"
PIECE_FOLDERS = (PARTS_FOLDER, HEADS_FOLDER, EXTRAS_FOLDER)
GUIDES_DIR = LOTE_DIR / "00_GUIAS_E_PROJETOS_KRITA"
META_PATH = GUIDES_DIR / "lote3b_tico_pieces.json"
HASHES_PATH = GUIDES_DIR / "lote3b_tico_hashes_gerados.json"

W, H = base.CANVAS_W, base.CANVAS_H  # 1728x2304: o canvas da idle do Tico é o mesmo do Lucas
YY, XX = np.mgrid[0:H, 0:W].astype(np.float32)
MARGIN = base.MARGIN
DARK = 28.0          # luminância do traço (a plumagem preta fica entre 33 e 48)
LINE_W = 15.0        # traço da silhueta nas partes sintéticas, em px nativos
SEAM_W = 11.0        # traço das juntas
FLY_SCALE = 1.32     # a idle é 1,32x maior que a flying_idle (olho: 110x140 contra 83x107)

# ─────────────────────────── Anatomia medida (px do canvas da pose) ───────────────────────────

JOINTS = {  # pose idle
    "root": (770, 1700), "neck": (772, 1118), "beak_base": (790, 690), "jaw": (803, 836), "eye": (698, 721),
    "knot": (955, 1212), "shoulder_near": (615, 1215), "elbow_near": (408, 1415), "shoulder_far": (1012, 1205),
    "elbow_far": (1070, 1318), "tail": (520, 1640), "hip_near": (678, 1668), "ankle_near": (662, 1806),
    "hip_far": (884, 1700), "ankle_far": (872, 1792),
}
FLY_JOINTS = {  # pose flying_idle
    "shoulder_near": (718, 1182), "elbow_near": (452, 995),
    "shoulder_far": (1068, 1190), "elbow_far": (1292, 1120),
}
FLY_ON_IDLE = {  # onde o ombro da asa aberta encaixa na idle
    "near": JOINTS["shoulder_near"], "far": JOINTS["shoulder_far"],
}

# Sementes (um ponto dentro de cada região delimitada por contorno) da pose idle.
SEEDS = {
    "beak": [(1001, 608)],                      # bico superior e mandíbula (ligados pela faixa no canto)
    "jaw_rim": [(1165, 989)],                   # borda de dentro da mandíbula, do outro lado
    "mouth": [(1019, 946)],
    "head": [(673, 912), (670, 716)],
    "band": [(613, 1109), (1035, 1141)],
    "knot": [(969, 1215)],
    "end_back": [(909, 1317)],
    "end_front": [(1047, 1302)],
    "far_wing": [(1109, 1251)],
    "body": [(582, 1322), (266, 1460), (1034, 1217)],     # o terceiro é a fresta de peito à direita do nó
    "far_tuft": [(902, 1766)],
    "far_foot": [(886, 1848)],
    "near_foot": [(675, 1886)],
}
# Quem leva o contorno compartilhado: da frente para o fundo, como desenhado na pose idle.
CLAIM_ORDER = ["knot", "end_back", "end_front", "beak", "jaw_rim", "band", "head", "body", "near_foot",
               "far_wing", "far_tuft", "far_foot", "mouth"]
# Corte entre o bico superior (acima) e a mandíbula (abaixo), a partir do canto da boca.
JAW_POLY = [(690, 838), (808, 836), (862, 856), (1000, 884), (1310, 968), (1320, 1150), (690, 1150)]
# Cortes feitos à mão onde o contorno é aberto. Do lado do tronco os pontos ficam no CENTRO do traço (medido), e
# cada peça depois absorve o traço inteiro; do lado da silhueta o polígono passa por fora (o alfa delimita).
NEAR_WING_POLY = [(494, 1182), (545, 1152), (600, 1150), (652, 1162), (704, 1180), (724, 1202), (731, 1240),
                  (735, 1270), (734, 1300), (730, 1330), (722, 1360), (713, 1390), (699, 1420), (681, 1450),
                  (657, 1480), (640, 1498), (600, 1533), (560, 1559), (520, 1580), (480, 1595), (440, 1607),
                  (400, 1615), (360, 1622), (340, 1630), (320, 1632), (280, 1643), (240, 1647), (170, 1650), (140, 1622),
                  (150, 1570), (205, 1505), (196, 1480), (190, 1450), (215, 1420), (262, 1398), (320, 1380),
                  (352, 1372), (388, 1292), (440, 1228)]
TAIL_POLY = [(338, 1630), (430, 1610), (503, 1608), (512, 1628), (538, 1668), (572, 1704), (596, 1718),
             (576, 1736), (540, 1766), (470, 1828), (390, 1868), (140, 1880), (120, 1720), (160, 1668),
             (260, 1640)]
NEAR_TUFT_POLY = [(578, 1662), (590, 1638), (625, 1630), (680, 1642), (740, 1668), (780, 1700), (782, 1712),
                  (772, 1746), (752, 1770), (724, 1798), (702, 1810), (660, 1810), (634, 1800), (614, 1784),
                  (600, 1754), (588, 1728), (580, 1700)]
# Cortes das asas fechadas: (ponto, ponto, lado da peça "fore").
NEAR_CUT = ((268, 1283), (545, 1548))
FAR_CUT = ((950, 1345), (1170, 1292))

# Sementes e cortes da pose flying_idle (asas abertas).
FLY_SEEDS = {
    "scarf": [(738, 1080), (1076, 1130), (1009, 1196), (948, 1273), (1069, 1273)],
    "beak": [(1077, 742), (1079, 966), (1163, 983)],
    "head": [(873, 1020), (830, 774)],
    "feet": [(912, 1611), (941, 1696), (750, 1716)],
    "body": [(910, 1441)],
    "far": [(1476, 1128), (1168, 1210)],
}
FLY_CLAIM = ["scarf", "beak", "head", "body", "feet", "far"]
NEAR_OPEN_POLY = [(40, 660), (200, 650), (480, 830), (580, 940), (650, 1045), (700, 1085), (722, 1100),
                  (748, 1145), (752, 1205), (730, 1262), (690, 1322), (650, 1356), (606, 1372), (590, 1366),
                  (560, 1345), (500, 1368), (420, 1335), (360, 1290), (270, 1240), (170, 1150), (80, 1010),
                  (40, 900)]
NEAR_OPEN_CUT = ((560, 825), (300, 1300))
FAR_OPEN_CUT = ((1232, 930), (1372, 1430))

# Asas em gesto ("mãos"): peça inteira da asa distante, de outra pose em pé (mesma escala da idle). Entram no canvas
# da idle pelo nó do lenço; quem olha para a esquerda (learn_explain) vai espelhado.
GESTURES = {
    "wing_gesture_incentive": {
        "pose": "incentive", "knot": (992, 1231), "mirror": False, "z": 10,
        "poly": [(1085, 1140), (1190, 1130), (1262, 1080), (1282, 1000), (1322, 925), (1420, 870), (1560, 875),
                 (1660, 940), (1665, 1210), (1560, 1360), (1430, 1480), (1140, 1460), (1118, 1400), (1112, 1300),
                 (1098, 1220), (1078, 1175)]},
    "wing_gesture_doubt": {
        "pose": "gentle_doubt", "knot": (1032, 1177), "mirror": False, "z": 95,
        "poly": [(975, 830), (1100, 780), (1180, 740), (1185, 690), (1262, 662), (1300, 750), (1380, 860),
                 (1530, 1100), (1545, 1330), (1500, 1430), (1420, 1470), (1210, 1455), (1195, 1380), (1180, 1260),
                 (1140, 1180), (1100, 1140), (1095, 1095), (1090, 890), (975, 875)]},
    "wing_gesture_explain": {
        "pose": "learn_explain", "knot": (833, 1133), "mirror": True, "z": 10,
        "poly": [(60, 850), (460, 790), (520, 1000), (620, 1060), (740, 1080), (880, 1080), (900, 1110),
                 (870, 1130), (735, 1200), (720, 1320), (700, 1360), (560, 1380), (450, 1300), (300, 1210),
                 (150, 1110), (60, 1050)]},
}
# Poleiro (galho) da learn_explain: regiões do galho, regiões dos pés que o cobrem e as curvas de cima e de baixo da
# tora onde ela passa sob os pés. `offset` = deslocamento até ficar sob os pés da idle.
BRANCH = {
    "pose": "learn_explain",
    "seeds": [(556, 1772), (926, 1818), (817, 1825), (1173, 1852), (1048, 1858)],
    "feet": [(952, 1758), (1181, 1784), (788, 1815), (838, 1840), (1009, 1855), (1080, 1884)],
    "top": ([760, 860, 1000, 1240], [1740, 1754, 1778, 1797]),
    "bottom": ([760, 860, 1000, 1240], [1826, 1845, 1866, 1918]),
    "perch": (1005, 1779),
    "offset": (-205, 150),
    "z": 5,
}

# Peças da frente que ficam com tocos do contorno das vizinhas, e até onde vai o traço próprio de cada uma (px).
STUB_REACH = {"scarf_knot": 13.0, "scarf_end_back": 14.0, "scarf_end_front": 14.0, "beak_upper": 19.0}

# Ordem de desenho (0 = fundo). As asas abertas ocupam o mesmo z das fechadas (são alternativas).
PIECES = {
    "wing_far_upper__closed": {"z": 10, "parent": "torso", "pivot": "shoulder_far", "folder": PARTS_FOLDER},
    "wing_far_fore__closed": {"z": 12, "parent": "wing_far_upper__closed", "pivot": "elbow_far",
                              "folder": PARTS_FOLDER},
    "foot_far": {"z": 18, "parent": "leg_far", "pivot": "ankle_far", "folder": PARTS_FOLDER},
    "leg_far": {"z": 20, "parent": "torso", "pivot": "hip_far", "folder": PARTS_FOLDER},
    "tail": {"z": 30, "parent": "torso", "pivot": "tail", "folder": PARTS_FOLDER},
    "torso": {"z": 40, "parent": "root", "pivot": "root", "folder": PARTS_FOLDER},
    "foot_near": {"z": 44, "parent": "leg_near", "pivot": "ankle_near", "folder": PARTS_FOLDER},
    "leg_near": {"z": 46, "parent": "torso", "pivot": "hip_near", "folder": PARTS_FOLDER},
    "wing_near_upper__closed": {"z": 50, "parent": "torso", "pivot": "shoulder_near", "folder": PARTS_FOLDER},
    "wing_near_fore__closed": {"z": 52, "parent": "wing_near_upper__closed", "pivot": "elbow_near",
                               "folder": PARTS_FOLDER},
    "head": {"z": 60, "parent": "torso", "pivot": "neck", "folder": HEADS_FOLDER},
    "scarf_band": {"z": 70, "parent": "torso", "pivot": "neck", "folder": PARTS_FOLDER},
    "mouth_inside": {"z": 72, "parent": "beak_lower", "pivot": "jaw", "folder": HEADS_FOLDER},
    "beak_lower": {"z": 80, "parent": "head", "pivot": "jaw", "folder": HEADS_FOLDER},
    "beak_upper": {"z": 90, "parent": "head", "pivot": "beak_base", "folder": HEADS_FOLDER},
    "scarf_end_back": {"z": 100, "parent": "scarf_knot", "pivot": "knot", "folder": PARTS_FOLDER},
    "scarf_end_front": {"z": 102, "parent": "scarf_knot", "pivot": "knot", "folder": PARTS_FOLDER},
    "scarf_knot": {"z": 110, "parent": "scarf_band", "pivot": "knot", "folder": PARTS_FOLDER},
}
OPEN_WINGS = {  # nome -> (lado, segmento)
    "wing_near_upper__open": ("near", "upper"), "wing_near_fore__open": ("near", "fore"),
    "wing_far_upper__open": ("far", "upper"), "wing_far_fore__open": ("far", "fore"),
}

RETOUCH = {
    "torso": "Sob a asa próxima, o pescoço, as pontas do lenço e a coxa o tronco é preenchimento em cor chapada: "
             "pintar a sombra em cel e conferir o contorno das costas. A sombra que as pontas do lenço projetam no "
             "peito continua pintada aqui; apague-a se as pontas forem balançar muito. Limpar os toquinhos de "
             "contorno no lado do peito (aparecem quando a asa distante sai).",
    "head": "A garganta creme sob a mandíbula (aparece quando o bico fecha) e a base do pescoço sob o lenço são "
            "inventadas: conferir o contorno da garganta e pintar a sombra.",
    "eyelid__closed": "Não há olho fechado em nenhuma pose: a pálpebra é um desenho provisório. Desenhar a pálpebra "
                      "com o traço do personagem, cobrindo o olho inteiro.",
    "beak_upper": "",
    "beak_lower": "A raiz no canto da boca (escondida sob o bico superior) é sintética: conferir com o bico "
                  "fechado. Fechada por rotação, a mandíbula fica mais curta que o bico fechado desenhado nas "
                  "poses; alongue a ponta se quiser o mesmo desenho.",
    "mouth_inside": "O preenchimento sob o bico e a mandíbula é chapado: conferir a cor nas bordas com o bico bem "
                    "aberto.",
    "scarf_band": "O trecho sob o nó e sob a mandíbula é preenchimento azul: pintar a dobra, conferir o traço e "
                  "limpar a ponta junto à mandíbula (aparece com o bico fechado).",
    "scarf_knot": "",
    "scarf_end_back": "A raiz escondida dentro do nó é sintética: aparece quando a ponta balança; conferir o traço.",
    "scarf_end_front": "A raiz escondida dentro do nó é sintética: aparece quando a ponta balança; conferir o traço.",
    "tail": "A base da cauda sob a asa e o tronco é preenchimento: pintar as penas e o contorno.",
    "leg_near": "O alto da coxa é o próprio tronco repetido: conferir a emenda quando a perna gira.",
    "leg_far": "A parte de cima da coxa (atrás do tronco) é preenchimento chapado.",
    "foot_near": "O alto do tarso, escondido na coxa, é sintético: conferir o traço quando o pé gira.",
    "foot_far": "O alto do tarso e o dedo coberto pelo pé da frente são sintéticos: conferir o dedo de trás.",
    "wing_near_upper__closed": "O ombro sob o lenço e a ponta arredondada do cotovelo são sintéticos: pintar as "
                               "penas e conferir o contorno quando a asa dobra.",
    "wing_near_fore__closed": "O corte do cotovelo atravessa penas longas: conferir as emendas com a asa dobrada.",
    "wing_far_upper__closed": "Quase toda escondida atrás do tronco: só a faixa visível é original; o resto é "
                              "plumagem chapada. Desenhar as penas se a asa for aparecer.",
    "wing_far_fore__closed": "Quase toda escondida atrás do tronco: pintar as penas da ponta.",
    "wing_near_upper__open": "Tirada da flying_idle e ampliada 1,32x. A raiz do ombro (sob o lenço) e a ponta "
                             "arredondada do cotovelo são sintéticas: pintar as penas.",
    "wing_near_fore__open": "Tirada da flying_idle e ampliada 1,32x. O corte do cotovelo atravessa penas longas: "
                            "conferir as emendas ao dobrar.",
    "wing_far_upper__open": "Tirada da flying_idle e ampliada 1,32x. A raiz escondida atrás do tronco é sintética.",
    "wing_far_fore__open": "Tirada da flying_idle e ampliada 1,32x. Conferir a emenda do cotovelo.",
    "wing_gesture_incentive": "Asa distante em punho (da pose incentive). Fica atrás do tronco: a raiz do ombro é "
                              "preenchimento chapado; conferir se o tamanho combina com o corpo da idle.",
    "wing_gesture_doubt": "Asa no queixo (da gentle_doubt): vai à frente do bico e do peito; usar com o bico "
                          "fechado. Conferir o corte junto ao lenço e a ponta do dedo sob o bico.",
    "wing_gesture_explain": "Asa de quem explica (da learn_explain, espelhada). A raiz atrás do tronco é "
                            "preenchimento chapado; a luz das penas ficou invertida pelo espelho.",
    "prop_branch": "Galho da learn_explain: os trechos que os pés tampavam foram preenchidos a partir da madeira "
                   "vizinha. Pintar os veios, limpar o contorno e conferir o apoio dos pés.",
}
CREATE = {"eyelid__closed"}


# ─────────────────────────── Utilitários ───────────────────────────

def load_pose(pose: str) -> np.ndarray:
    """RGBA nativo da pose, sem o ruído de alfa do recorte (não altera o arquivo)."""
    path = POSES_DIR / f"chr_tico_{pose}.png"
    if not path.exists():
        raise SystemExit(f"Original ausente: {path.relative_to(REPO_ROOT).as_posix()}")
    with Image.open(path) as image:
        rgba = np.array(image.convert("RGBA"))
    alpha = rgba[:, :, 3]
    alpha[alpha < 8] = 0
    labels, count = ndimage.label(alpha > 0)
    if count > 1:
        areas = np.bincount(labels.ravel())
        specks = np.flatnonzero(areas < 400)
        alpha[np.isin(labels, specks[specks > 0])] = 0
    rgba[alpha == 0, :3] = 0
    return rgba


def outline_regions(rgba: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    solid = rgba[:, :, 3] > 127
    dark = solid & (base.luminance(rgba) <= DARK)
    labels, _ = ndimage.label(solid & ~dark)
    return labels, dark


def side_of(line: tuple[tuple[float, float], tuple[float, float]]) -> np.ndarray:
    """Distância com sinal de cada pixel à reta: positiva à esquerda de quem anda de A para B (tela, y para baixo)."""
    (ax, ay), (bx, by) = line
    ux, uy = bx - ax, by - ay
    length = float(np.hypot(ux, uy))
    return ((XX - ax) * uy - (YY - ay) * ux) / length


def poly(points) -> np.ndarray:
    return base.poly(points)


def poly_aa(points) -> np.ndarray:
    return base.poly_aa(points)


def smooth(points, steps: int = 10) -> list[tuple[float, float]]:
    """Contorno fechado suave (Catmull-Rom) pelos pontos dados, para as partes sintéticas não saírem facetadas."""
    out = []
    n = len(points)
    for i in range(n):
        p0, p1, p2, p3 = (np.array(points[(i + k - 1) % n], np.float64) for k in range(4))
        for t in np.linspace(0.0, 1.0, steps, endpoint=False):
            q = 0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t
                       + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3)
            out.append((float(q[0]), float(q[1])))
    return out


def under_forearm(source: np.ndarray, fore: np.ndarray, line: tuple, depth: np.ndarray, line_rgb) -> np.ndarray:
    """Penas que continuam sob o antebraço: cópia dos próprios pixels dele numa faixa ao longo do corte, com a
    borda de dentro em festões. Ao dobrar o cotovelo, aparecem penas no lugar de uma fresta.

    `depth` = distância de cada pixel ao corte, positiva do lado do antebraço.
    """
    (ax, ay), (bx, by) = line
    length = float(np.hypot(bx - ax, by - ay))
    along = ((XX - ax) * (bx - ax) + (YY - ay) * (by - ay)) / length
    reach = 92.0 + 30.0 * np.abs(np.sin(np.pi * along / 96.0))
    band = fore & (depth > -4.0) & (depth <= reach)
    rgb = source.copy()
    edge = np.clip(LINE_W - (reach - depth), 0.0, 1.0)[:, :, None]
    rgb = rgb * (1.0 - edge) + np.asarray(line_rgb, np.float32) * edge
    return base.layer(rgb, band.astype(np.float32))


def flat(color) -> np.ndarray:
    return np.zeros((H, W, 3), np.float32) + np.asarray(color, np.float32)


def claim_partition(rgba: np.ndarray, seeds: dict, order: list[str], grow: int = 20) -> dict[str, np.ndarray]:
    """Máscaras disjuntas por região de contorno; o traço compartilhado fica com quem vem antes em `order`."""
    labels, dark = outline_regions(rgba)
    cores = {name: base.regions_at(labels, pts) for name, pts in seeds.items()}
    claimed = np.zeros((H, W), bool)
    masks = {}
    for name in order:
        core = cores[name] & ~claimed
        grown = base.grow_into(core, dark & ~claimed, grow)
        # a abertura remove "espinhos": pedaços de traço de peças vizinhas arrastados pelo crescimento
        grown = (cv2.morphologyEx(grown.astype(np.uint8), cv2.MORPH_OPEN, base.ellipse(9)) > 0) & grown | core
        masks[name] = grown
        claimed |= grown
    return masks


def assign_rest(masks: dict[str, np.ndarray], rgba: np.ndarray) -> dict[str, np.ndarray]:
    """Miudezas e antialias sem dono vão para a parte que mais as envolve ou a mais próxima."""
    alpha = rgba[:, :, 3]
    _, dark = outline_regions(rgba)
    names = list(masks)
    ids = np.full((H, W), -1, np.int16)
    for i, name in enumerate(names):
        ids[masks[name]] = i
    small, _ = ndimage.label((alpha > 127) & (ids < 0) & ~dark)
    for j, sl in enumerate(ndimage.find_objects(small), start=1):
        if sl is None:
            continue
        y0, y1 = max(sl[0].start - 20, 0), min(sl[0].stop + 20, H)
        x0, x1 = max(sl[1].start - 20, 0), min(sl[1].stop + 20, W)
        blob = small[y0:y1, x0:x1] == j
        ring = base.dilate(blob, 16) & ~blob
        votes = ids[y0:y1, x0:x1][ring]
        votes = votes[votes >= 0]
        if len(votes):
            ids[y0:y1, x0:x1][blob] = np.bincount(votes).argmax()
    rest = (alpha > 0) & (ids < 0)
    _, (iy, ix) = ndimage.distance_transform_edt(ids < 0, return_indices=True)
    ids[rest] = ids[iy[rest], ix[rest]]
    ids[alpha == 0] = -1
    return {name: ids == i for i, name in enumerate(names)}


def drop_fragments(masks: dict[str, np.ndarray], names: list[str], keep: int = 1200) -> None:
    """Lascas soltas que os polígonos deixam passam para a vizinha com mais contato."""
    for name in names:
        labels, count = ndimage.label(masks[name])
        if count < 2:
            continue
        areas = np.bincount(labels.ravel())
        for index in range(1, count + 1):
            if areas[index] >= min(keep, areas[1:].max()):
                continue
            blob = labels == index
            ring = base.dilate(blob, 3) & ~blob
            votes = {other: int((masks[other] & ring).sum()) for other in masks if other != name}
            best = max(votes, key=votes.get)
            if votes[best]:
                masks[name] &= ~blob
                masks[best] |= blob


def trim_stubs(masks: dict[str, np.ndarray], name: str, dark: np.ndarray, reach: float) -> None:
    """Devolve às peças de baixo os tocos de contorno vizinho que sobram além do traço da própria peça.

    Toco = trecho escuro a mais de `reach` px do preenchimento e que continua como traço numa peça de baixo.
    """
    fill = cv2.morphologyEx((masks[name] & ~dark).astype(np.uint8), cv2.MORPH_OPEN, base.ellipse(5)) > 0
    labels, count = ndimage.label(fill)
    if not count:
        return
    areas = np.bincount(labels.ravel())
    areas[0] = 0
    fill = np.isin(labels, np.flatnonzero(areas > 0.04 * areas.max()))
    lower = [other for other in masks if PIECES[other]["z"] < PIECES[name]["z"]]
    ids = np.full((H, W), -1, np.int16)
    for index, other in enumerate(lower):
        ids[masks[other] & dark] = index
    distance, (iy, ix) = ndimage.distance_transform_edt(ids < 0, return_indices=True)
    beyond = masks[name] & dark & (ndimage.distance_transform_edt(~fill) > reach)
    # lascas finas são só o traço desta peça um pouco mais grosso: não saem
    thick = cv2.morphologyEx(beyond.astype(np.uint8), cv2.MORPH_OPEN, base.ellipse(7)) > 0
    stubs, count = ndimage.label(thick)
    if not count:
        return
    touching = np.unique(stubs[(stubs > 0) & (distance <= 5.0)])
    stubs = base.grow_into(np.isin(stubs, touching[touching > 0]), beyond, 9) & beyond
    for index, other in enumerate(lower):
        take = stubs & (ids[iy, ix] == index)
        masks[other] |= take
        masks[name] &= ~take


def partition_idle(idle: np.ndarray) -> dict[str, np.ndarray]:
    """O que se vê de cada peça na pose idle (disjuntas, cobrem todo pixel com alfa)."""
    m = claim_partition(idle, SEEDS, CLAIM_ORDER)
    body = m.pop("body")
    _, dark = outline_regions(idle)
    taken = np.zeros((H, W), bool)
    for name, points in (("near_wing", NEAR_WING_POLY), ("tail", TAIL_POLY), ("near_tuft", NEAR_TUFT_POLY)):
        core = body & ~taken & poly(points)
        m[name] = base.grow_into(core, dark & body & ~taken, 10)
        taken |= m[name]
    near_wing, tail, tuft = m["near_wing"], m["tail"], m["near_tuft"]
    m["torso"] = body & ~near_wing & ~tail & ~tuft
    beak = m.pop("beak")
    jaw = beak & poly(JAW_POLY)
    m["beak_upper"], m["beak_lower"] = beak & ~jaw, jaw | m.pop("jaw_rim")
    m = assign_rest(m, idle)
    drop_fragments(m, ["near_wing", "tail", "near_tuft", "torso", "beak_upper", "beak_lower"])

    near, far = m.pop("near_wing"), m.pop("far_wing")
    near_fore = near & (side_of(NEAR_CUT) < 0)
    far_fore = far & (side_of(FAR_CUT) < 0)
    out = {
        "wing_far_upper__closed": far & ~far_fore, "wing_far_fore__closed": far_fore,
        "foot_far": m["far_foot"], "leg_far": m["far_tuft"], "tail": m["tail"], "torso": m["torso"],
        "foot_near": m["near_foot"], "leg_near": m["near_tuft"],
        "wing_near_upper__closed": near & ~near_fore, "wing_near_fore__closed": near_fore,
        "head": m["head"], "scarf_band": m["band"], "mouth_inside": m["mouth"], "beak_lower": m["beak_lower"],
        "beak_upper": m["beak_upper"], "scarf_end_back": m["end_back"], "scarf_end_front": m["end_front"],
        "scarf_knot": m["knot"],
    }
    assert set(out) == set(PIECES)
    # o traço compartilhado é da peça da frente: as sobras de contorno que ficaram atrás vão junto
    _, dark = outline_regions(idle)
    for front in sorted(PIECES, key=lambda name: -PIECES[name]["z"]):
        reach = base.dilate(out[front], 3) & dark
        for back in PIECES:
            if PIECES[back]["z"] < PIECES[front]["z"]:
                take = out[back] & reach
                out[front] |= take
                out[back] &= ~take
    for name, reach in STUB_REACH.items():
        trim_stubs(out, name, dark, reach)
    return out


# ─────────────────────────── Camadas de cada peça ───────────────────────────

def paint(shape: np.ndarray, colors: np.ndarray, visible: np.ndarray, line_rgb: np.ndarray | None = None,
          line_w: float = LINE_W, shade: tuple | None = None, line_where: np.ndarray | None = None) -> np.ndarray:
    """Forma sintética em cor chapada, com sombra em cel e traço na borda externa de (forma ∪ visível).

    `shade` = (cor, largura): faixa de sombra junto à borda. `line_where` limita onde o traço é desenhado.
    """
    union = (shape > 0.5) | visible
    rgb = colors.astype(np.float32).copy()
    if line_rgb is not None or shade is not None:
        inside = ndimage.distance_transform_edt(union)
        if shade is not None:
            tone, width = shade
            k = np.clip(width + 0.5 - inside, 0.0, 1.0)[:, :, None]
            rgb = rgb * (1.0 - k) + np.asarray(tone, np.float32) * k
        if line_rgb is not None:
            k = np.clip(line_w + 0.5 - inside, 0.0, 1.0)
            if line_where is not None:
                k *= line_where
            rgb = rgb * (1.0 - k[:, :, None]) + line_rgb * k[:, :, None]
    return base.layer(rgb, shape)


class Builder:
    def __init__(self) -> None:
        self.idle = load_pose("pose_idle")
        if self.idle.shape[:2] != (H, W):
            raise SystemExit(f"chr_tico_pose_idle.png tem {self.idle.shape[1]}x{self.idle.shape[0]}; "
                             f"o rig foi medido em {W}x{H}.")
        self.lum = base.luminance(self.idle)
        self.vis = partition_idle(self.idle)
        self.solid = self.idle[:, :, 3] > 250
        rim = (self.lum <= DARK) & (self.idle[:, :, 3] > 200) & base.dilate(self.idle[:, :, 3] == 0, 8)
        self.line = np.median(self.idle[rim][:, :3], axis=0).astype(np.float32)
        self.plumage = self.sample(450, 1330)
        self.shadow = np.array([33.0, 33.0, 45.0], np.float32)
        self.cream = self.sample(880, 1450)
        self.cream_shadow = np.array([222.0, 186.0, 112.0], np.float32)
        self.blue = self.sample(600, 1100)
        self.patch = self.sample(610, 762)
        self.clean_rgb, self.matte, self.matte_owner = self.edge_mattes()

    def edge_mattes(self) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
        """Separa o antialias dos traços: o pixel intermediário que ficou na peça de baixo vira cor limpa (fica
        nela) mais traço translúcido (vai para a peça de cima). Em repouso a soma volta a ser o pixel original,
        e nenhuma das duas leva franja da outra quando se move."""
        source = self.idle[:, :, :3].astype(np.float32)
        clean_rgb = source.copy()
        matte = np.zeros((H, W), np.float32)
        owner = np.full((H, W), -1, np.int16)
        names = list(PIECES)
        ids = np.full((H, W), -1, np.int16)
        for index, name in enumerate(names):
            ids[self.vis[name]] = index
        # a cor limpa vem de um trecho liso (um pixel de antialias não serve de referência)
        smooth = (ndimage.maximum_filter(self.lum, 3) - ndimage.minimum_filter(self.lum, 3)) <= 12.0
        for name in names:
            above = self.cover_above(name)
            mask = self.vis[name]
            near = mask & base.dilate(above, 2) & (self.lum > DARK) & self.solid
            pure = mask & ~base.dilate(above, 3) & (self.lum > DARK) & self.solid & smooth
            if not near.any() or not pure.any():
                continue
            _, (iy, ix) = ndimage.distance_transform_edt(~pure, return_indices=True)
            # halo claro (ou sombra leve) que a ampliação deixa junto do traço: não vai para a peça de cima, só é limpo
            step = np.abs(self.lum - self.lum[iy, ix])
            halo = near & (step > 4) & (step < np.where(self.lum > self.lum[iy, ix], 40.0, 16.5))
            clean_rgb[halo] = source[iy[halo], ix[halo]]
            dirty = near & (self.lum[iy, ix] - self.lum > 16)
            colors = source[iy[dirty], ix[dirty]]
            span = colors - self.line
            alpha = ((colors - source[dirty]) * span).sum(axis=1) / np.maximum((span * span).sum(axis=1), 1.0)
            alpha = np.clip(alpha, 0.0, 1.0)
            # só é antialias se a cor for mesmo a mistura de traço e cor limpa (e não a fresta de outro preenchimento)
            residue = colors - span * alpha[:, None] - source[dirty]
            # fresta de plumagem (azulada) entre o traço e o creme ou o laranja não é mistura com a cor quente
            cold = (colors[:, 0] - colors[:, 2] > 20.0) & (source[dirty][:, 0] - source[dirty][:, 2] < 0.0)
            mixed = (np.abs(residue).max(axis=1) <= 12.0) & ~cold
            ys, xs = np.nonzero(dirty)
            ys, xs = ys[mixed], xs[mixed]
            clean_rgb[ys, xs] = colors[mixed]
            matte[ys, xs] = alpha[mixed]
            _, (jy, jx) = ndimage.distance_transform_edt(~above, return_indices=True)
            owner[ys, xs] = ids[jy[ys, xs], jx[ys, xs]]
        return clean_rgb, matte, owner

    def sample(self, x: int, y: int, r: int = 3) -> np.ndarray:
        return np.median(self.idle[y - r:y + r + 1, x - r:x + r + 1, :3].reshape(-1, 3), axis=0).astype(np.float32)

    def median_of(self, mask: np.ndarray) -> np.ndarray:
        return np.median(self.idle[mask][:, :3], axis=0).astype(np.float32)

    def cover_above(self, name: str) -> np.ndarray:
        """Pixels cobertos em repouso por peças de z maior."""
        z = PIECES[name]["z"]
        out = np.zeros((H, W), bool)
        for other, info in PIECES.items():
            if info["z"] > z:
                out |= self.vis[other]
        return out & self.solid

    def under(self, synth: np.ndarray, name: str) -> np.ndarray:
        """Restringe um preenchimento ao que está coberto em repouso (não muda a montagem)."""
        out = synth.copy()
        out[:, :, 3] *= self.cover_above(name) | self.vis[name]
        return out

    def visible_layer(self, name: str) -> np.ndarray:
        """Arte original da peça, sem franja da vizinha, com o antialias do próprio traço (ver edge_mattes)."""
        mask = self.vis[name]
        alpha = self.idle[:, :, 3].astype(np.float32) / 255.0
        rgb = self.clean_rgb.copy()
        above = self.cover_above(name)
        # 1 px de antialias para fora dos cortes em cor lisa, sobre peças que ficam abaixo (não em traços)
        soft = np.clip((cv2.GaussianBlur(mask.astype(np.float32), (0, 0), 0.9) - 0.08) / 0.42, 0.0, 1.0)
        fringe = (soft > 0) & ~mask & ~above & self.solid & (self.matte_owner < 0)
        _, (iy, ix) = ndimage.distance_transform_edt(~mask, return_indices=True)
        source = self.idle[:, :, :3].astype(np.int16)
        fringe &= np.abs(source[iy, ix] - source).max(axis=2) <= 14
        rgb[fringe] = rgb[iy[fringe], ix[fringe]]
        out_alpha = np.where(mask, alpha, 0.0)
        out_alpha[fringe] = soft[fringe]
        stroke_edge = self.matte_owner == list(PIECES).index(name)
        rgb[stroke_edge] = self.line
        out_alpha[stroke_edge] = self.matte[stroke_edge]
        return base.layer(rgb, out_alpha)

    def repeat(self, parent: str, zone: np.ndarray) -> np.ndarray:
        """Meio disco da peça filha: repete o preenchimento do pai dentro de `zone`, sem tocar nos traços dele
        (idêntico em repouso)."""
        take = self.vis[parent] & (zone > 0.5) & self.solid & ~base.dilate(self.lum <= DARK, 3)
        return base.layer(self.idle[:, :, :3].astype(np.float32), take.astype(np.float32))

    # ── preenchimentos ──

    def fill_torso(self) -> np.ndarray:
        visible = self.vis["torso"]
        covered = self.cover_above("torso") | visible
        # costas sob a asa próxima
        back = poly_aa(smooth([(575, 1146), (522, 1210), (468, 1292), (428, 1385), (408, 1478), (410, 1560),
                               (432, 1624), (478, 1664), (560, 1690), (650, 1640), (780, 1450), (760, 1200),
                               (660, 1136)]))
        out = paint(back * covered, flat(self.plumage), visible, self.line, shade=(self.shadow, 44.0))
        # pescoço e alto do peito sob a cabeça e o lenço: preto nas costas, creme na frente
        neck = poly_aa([(556, 1185), (566, 1120), (606, 1060), (680, 1030), (820, 1030), (975, 1062), (1006, 1125),
                        (1006, 1210), (960, 1250), (750, 1220), (640, 1185)]) * covered
        split = poly_aa([(752, 1215), (722, 1100), (690, 1020), (1020, 1020), (1020, 1260), (760, 1260)])
        colors = flat(self.plumage) + (self.cream - self.plumage) * split[:, :, None]
        open_edge = 1.0 - np.clip(back * covered, 0.0, 1.0)  # sem traço onde as costas continuam por baixo
        out = base.over(out, paint(neck, colors, visible, self.line, line_where=open_edge))
        # peito sob as pontas do lenço e o nó
        belly = poly_aa([(826, 1168), (1000, 1150), (1044, 1215), (1072, 1330), (1040, 1400), (860, 1400)])
        belly *= (self.vis["scarf_end_back"] | self.vis["scarf_end_front"] | self.vis["scarf_knot"]
                  | self.vis["scarf_band"] | visible)
        out = base.over(out, paint(belly, flat(self.cream), visible, self.line,
                                   line_where=1.0 - np.clip(neck, 0.0, 1.0)))  # traço só no lado de fora do peito
        # barriga sob a coxa, com o contorno de baixo do corpo
        tuft = poly_aa([(560, 1610), (690, 1610), (800, 1690), (775, 1765), (712, 1772), (650, 1752), (590, 1715),
                        (560, 1665)]) * (self.vis["leg_near"] | self.vis["foot_near"] | visible)
        out = base.over(out, paint(tuft, flat(self.plumage), visible, self.line, shade=(self.shadow, 34.0),
                                   line_where=open_edge))
        return self.under(out, "torso")

    def fill_head(self) -> np.ndarray:
        visible = self.vis["head"]
        covered = self.cover_above("head") | visible
        # nuca e pescoço que continuam sob o lenço
        neck = poly_aa([(588, 1030), (660, 990), (860, 1010), (975, 1062), (996, 1112), (980, 1168), (930, 1200),
                        (770, 1196), (640, 1150), (590, 1095)]) * covered
        split = poly_aa([(792, 1215), (746, 1108), (700, 1020), (1020, 1020), (1020, 1230)])
        colors = flat(self.plumage) + (self.cream - self.plumage) * split[:, :, None]
        out = paint(neck, colors, visible, self.line)
        # queixo e garganta sob a mandíbula aberta: aparecem quando o bico fecha
        chin = bezier((880, 866), (1052, 930), (1000, 1082))
        throat = poly_aa([(772, 806), (826, 826)] + chin + [(950, 1088), (880, 1050), (812, 978), (778, 902)])
        curve = stroke(chin, LINE_W + 2) * covered
        distance = ndimage.distance_transform_edt(curve < 0.5)
        shade = np.clip(26.0 + 0.5 - distance, 0.0, 1.0)[:, :, None]
        cream = self.median_of(visible & base.dilate(throat > 0.5, 40) & self.solid & (self.lum > 190))
        colors = flat(cream) + (self.cream_shadow - cream) * shade
        out = base.over(out, paint(throat * covered, colors, visible))
        out = base.over(out, base.layer(flat(self.line), curve * ~visible))
        # alto da cabeça continua atrás da base do bico
        crown = poly_aa([(742, 522), (792, 540), (840, 660), (846, 800), (812, 836), (772, 800), (760, 640)])
        out = base.over(out, paint(crown * (self.vis["beak_upper"] | visible), flat(self.plumage), visible))
        return self.under(out, "head")

    def fill_jaw(self) -> np.ndarray:
        visible = self.vis["beak_lower"]
        covered = self.cover_above("beak_lower") | visible
        pivot = JOINTS["jaw"]
        root = base.disc_aa((pivot[0] - 3, pivot[1] + 6), 30.0) * covered
        colors = flat(self.sample(805, 700))
        out = paint(root, colors, visible, self.line, line_w=SEAM_W)
        rim_color = self.median_of(self.vis["beak_lower"] & self.solid & (self.lum > 60) & (XX > 985) & (YY < 900))
        rim = poly_aa([(950, 776), (990, 774), (1018, 836), (986, 846), (962, 812)]) * covered
        out = base.over(out, paint(rim, flat(rim_color), visible, self.line, line_w=SEAM_W))
        return self.under(out, "beak_lower")

    def fill_mouth(self) -> np.ndarray:
        visible = self.vis["mouth_inside"]
        covered = self.cover_above("mouth_inside") | visible
        wedge = poly_aa([(792, 826), (850, 786), (960, 766), (1030, 800), (1120, 880), (1215, 965), (1262, 1008),
                         (1180, 1046), (1010, 1002), (900, 946), (830, 898), (792, 846)])
        dark_red = self.median_of(visible & self.solid & (self.lum > 40) & (self.lum < 75))
        out = paint(wedge * covered, flat(dark_red), visible)
        return self.under(out, "mouth_inside")

    def fill_band(self) -> np.ndarray:
        visible = self.vis["scarf_band"]
        covered = self.cover_above("scarf_band") | visible
        knot = poly_aa([(892, 1164), (946, 1146), (996, 1158), (1016, 1196), (1006, 1232), (962, 1240),
                        (906, 1214)])
        # ponta de cima da faixa, que passa por trás da mandíbula
        tip = poly_aa([(1002, 1092), (1000, 1070), (1003, 1058), (1014, 1054), (1030, 1062), (1042, 1076),
                       (1052, 1096), (1036, 1108)])
        shape = np.maximum(knot, tip * self.vis["beak_lower"]) * covered
        out = paint(shape, flat(self.blue), visible, self.line, line_w=9.0)
        return self.under(out, "scarf_band")

    def fill_scarf_end(self, name: str, tip: tuple[float, float]) -> np.ndarray:
        visible = self.vis[name]
        shape = base.capsule_aa(tip, (JOINTS["knot"][0], JOINTS["knot"][1] + 4), 30.0)
        shape *= self.vis["scarf_knot"] | visible
        out = paint(shape, flat(self.blue), visible, self.line, line_w=SEAM_W)
        return self.under(out, name)

    def fill_near_upper(self) -> np.ndarray:
        visible = self.vis["wing_near_upper__closed"]
        covered = self.cover_above("wing_near_upper__closed") | visible
        shoulder = poly_aa(smooth([(497, 1184), (530, 1128), (588, 1096), (662, 1102), (724, 1150), (736, 1210),
                                   (640, 1196), (550, 1200)]))
        out = paint(shoulder * covered, flat(self.plumage), visible, self.line)
        out = base.over(out, under_forearm(self.idle[:, :, :3].astype(np.float32), self.vis["wing_near_fore__closed"],
                                           NEAR_CUT, -side_of(NEAR_CUT), self.line))
        return self.under(out, "wing_near_upper__closed")

    def fill_near_fore(self) -> np.ndarray:
        d = side_of(NEAR_CUT)
        zone = base.disc_aa(JOINTS["elbow_near"], 120.0) * (d > -2) * (d < 60)
        return self.repeat("wing_near_upper__closed", zone)

    def fill_far(self, name: str) -> np.ndarray:
        visible = self.vis[name]
        covered = self.cover_above(name) | visible
        wing = poly_aa(smooth([(962, 1164), (1012, 1140), (1064, 1150), (1112, 1182), (1148, 1254), (1156, 1340),
                               (1138, 1420), (1096, 1480), (1040, 1510), (1000, 1470), (968, 1386), (948, 1280),
                               (946, 1200)]))
        d = side_of(FAR_CUT)
        if name.endswith("upper__closed"):
            shape = wing * np.clip(d + 60.0, 0.0, 1.0)
        else:
            shape = wing * np.clip(8.0 - d, 0.0, 1.0)
        out = paint(shape * covered, flat(self.plumage), visible, self.line, shade=(self.shadow, 40.0))
        return self.under(out, name)

    def fill_tail(self) -> np.ndarray:
        visible = self.vis["tail"]
        covered = self.cover_above("tail") | visible
        root = poly_aa(smooth([(408, 1630), (436, 1608), (480, 1568), (560, 1545), (650, 1590), (668, 1660),
                               (620, 1716), (560, 1712), (505, 1620)]))
        out = paint(root * covered, flat(self.plumage), visible, self.line, shade=(self.shadow, 34.0))
        return self.under(out, "tail")

    def fill_leg_near(self) -> np.ndarray:
        zone = poly_aa(smooth([(580, 1668), (600, 1618), (680, 1606), (752, 1640), (790, 1694), (782, 1716),
                               (741, 1692), (680, 1668), (625, 1656), (589, 1662)]))
        return self.repeat("torso", zone)

    def fill_tarsus(self, name: str, ankle: tuple[float, float], top: tuple[float, float], radius: float,
                    ) -> np.ndarray:
        visible = self.vis[name]
        color = self.median_of(visible & self.solid & (self.lum > 70) & (YY < ankle[1] + 40))
        covered = self.cover_above(name) | visible
        shape = base.capsule_aa((ankle[0], ankle[1] + 8), top, radius) * covered
        return self.under(paint(shape, flat(color), visible, self.line, line_w=SEAM_W), name)

    def fill_leg_far(self) -> np.ndarray:
        visible = self.vis["leg_far"]
        covered = self.cover_above("leg_far") | visible
        shape = poly_aa(smooth([(826, 1666), (868, 1632), (930, 1640), (954, 1690), (940, 1734), (900, 1752),
                                (846, 1750), (824, 1724)]))
        return self.under(paint(shape * covered, flat(self.plumage), visible, self.line, shade=(self.shadow, 30.0)),
                          "leg_far")

    def fill_foot_far(self) -> np.ndarray:
        out = self.fill_tarsus("foot_far", JOINTS["ankle_far"], (866, 1756), 31.0)
        # dedo de trás, coberto pelo dedo da frente do outro pé
        visible = self.vis["foot_far"]
        toe = base.capsule_aa((842, 1872), (808, 1882), 19.0) * (self.vis["foot_near"] | visible)
        color = self.median_of(visible & self.solid & (self.lum > 70))
        return base.over(out, self.under(paint(toe, flat(color), visible, self.line, line_w=SEAM_W), "foot_far"))

    def completion(self, name: str) -> np.ndarray | None:
        """Camada que vai por BAIXO da arte visível."""
        if name == "torso":
            return self.fill_torso()
        if name == "head":
            return self.fill_head()
        if name == "beak_lower":
            return self.fill_jaw()
        if name == "mouth_inside":
            return self.fill_mouth()
        if name == "scarf_band":
            return self.fill_band()
        if name == "scarf_end_back":
            return self.fill_scarf_end(name, (918, 1262))
        if name == "scarf_end_front":
            return self.fill_scarf_end(name, (998, 1256))
        if name == "wing_near_upper__closed":
            return self.fill_near_upper()
        if name == "wing_near_fore__closed":
            return self.fill_near_fore()
        if name.startswith("wing_far"):
            return self.fill_far(name)
        if name == "tail":
            return self.fill_tail()
        if name == "leg_near":
            return self.fill_leg_near()
        if name == "foot_near":
            return self.fill_tarsus(name, JOINTS["ankle_near"], (668, 1768), 33.0)
        if name == "leg_far":
            return self.fill_leg_far()
        if name == "foot_far":
            return self.fill_foot_far()
        return None

    def build(self, name: str) -> np.ndarray:
        visible = self.visible_layer(name)
        below = self.completion(name)
        if below is not None:
            # no antialias da silhueta externa o preenchimento não pode engrossar a borda da arte
            rim = self.vis[name] & (self.idle[:, :, 3] < 250) & ~self.cover_above(name)
            below[rim, 3] = 0
        piece = visible if below is None else base.over(below, visible)
        return finish(piece)


def finish(piece: np.ndarray, min_island: int = 120) -> np.ndarray:
    piece = np.clip(np.round(piece), 0, 255).astype(np.uint8)
    piece[piece[:, :, 3] < 6] = 0
    labels, count = ndimage.label(piece[:, :, 3] > 0)
    if count > 1:
        areas = np.bincount(labels.ravel())
        specks = np.flatnonzero(areas < min_island)
        piece[np.isin(labels, specks[specks > 0])] = 0
    return piece


# ─────────────────────────── Asas abertas (flying_idle) ───────────────────────────

class Flying:
    """Separa as asas abertas na pose flying_idle e as leva à escala e ao ombro da idle."""

    def __init__(self) -> None:
        self.fly = load_pose("flying_idle")
        self.lum = base.luminance(self.fly)
        self.solid = self.fly[:, :, 3] > 250
        m = assign_rest(claim_partition(self.fly, FLY_SEEDS, FLY_CLAIM), self.fly)
        near = m["body"] & poly(NEAR_OPEN_POLY)
        masks = {"near_wing": near, "rest": m["body"] & ~near}
        drop_fragments(masks, ["near_wing", "rest"], keep=4000)
        near = masks["near_wing"]
        far = m["far"]
        near_fore = near & (side_of(NEAR_OPEN_CUT) < 0)  # o antebraço é o lado da ponta da asa
        far_fore = far & (side_of(FAR_OPEN_CUT) > 0)
        self.vis = {"wing_near_upper__open": near & ~near_fore, "wing_near_fore__open": near_fore,
                    "wing_far_upper__open": far & ~far_fore, "wing_far_fore__open": far_fore}
        self.torso = masks["rest"]
        self.over_near = m["scarf"] | m["head"] | m["beak"]
        self.over_far = self.torso | m["scarf"] | m["head"] | m["beak"] | near
        rim = (self.lum <= DARK) & (self.fly[:, :, 3] > 200) & base.dilate(self.fly[:, :, 3] == 0, 8)
        self.line = np.median(self.fly[rim][:, :3], axis=0).astype(np.float32)
        self.plumage = np.median(self.fly[near & self.solid & (self.lum > 40) & (self.lum < 52)][:, :3],
                                 axis=0).astype(np.float32)
        self.shadow = self.plumage * 0.72

    def cover(self, name: str) -> np.ndarray:
        """O que fica por cima da peça na flying_idle."""
        side, part = OPEN_WINGS[name]
        cover = self.over_near.copy() if side == "near" else self.over_far.copy()
        if part == "upper":
            cover |= self.vis[f"wing_{side}_fore__open"]
        return cover & self.solid

    def visible_layer(self, name: str) -> np.ndarray:
        mask = self.vis[name]
        alpha = self.fly[:, :, 3].astype(np.float32) / 255.0
        rgb = self.fly[:, :, :3].astype(np.float32).copy()
        above = self.cover(name)
        soft = np.clip((cv2.GaussianBlur(mask.astype(np.float32), (0, 0), 0.9) - 0.08) / 0.42, 0.0, 1.0)
        fringe = (soft > 0) & ~mask & ~above & self.solid
        _, (iy, ix) = ndimage.distance_transform_edt(~mask, return_indices=True)
        rgb[fringe] = rgb[iy[fringe], ix[fringe]]
        out_alpha = np.where(mask, alpha, 0.0)
        out_alpha[fringe] = soft[fringe]
        return base.layer(rgb, out_alpha)

    def completion(self, name: str) -> np.ndarray | None:
        side, part = OPEN_WINGS[name]
        visible = self.vis[name]
        cut = NEAR_OPEN_CUT if side == "near" else FAR_OPEN_CUT
        d = side_of(cut) * (-1.0 if side == "near" else 1.0)  # positivo do lado do antebraço
        d = d.astype(np.float32)
        elbow = FLY_JOINTS[f"elbow_{side}"]
        if part == "fore":
            src = self.fly[:, :, :3].astype(np.float32)
            zone = base.disc_aa(elbow, 90.0 if side == "near" else 66.0) * (d > -46) * (d < 2)
            take = self.vis[f"wing_{side}_upper__open"] & (zone > 0.5) & self.solid & ~base.dilate(self.lum <= DARK, 3)
            labels, _ = ndimage.label(take)
            take &= np.bincount(labels.ravel())[labels] >= 900
            return base.layer(src, take.astype(np.float32))
        if side == "near":  # ombro sob o lenço
            shoulder = poly_aa(smooth([(642, 1052), (702, 1058), (754, 1100), (782, 1162), (772, 1224),
                                       (728, 1264), (680, 1250), (652, 1150)])) * (self.over_near | visible)
            out = paint(shoulder, flat(self.plumage), visible, self.line, line_w=SEAM_W)
        else:  # raiz escondida atrás do tronco
            root = poly_aa(smooth([(1116, 1122), (1060, 1140), (1018, 1182), (1000, 1260), (1022, 1342),
                                   (1070, 1394), (1122, 1388), (1140, 1250)])) * (self.over_far | visible)
            out = paint(root, flat(self.plumage), visible, self.line, shade=(self.shadow, 26.0))
            # junta redonda no ombro: fica atrás do tronco e não abre vão quando a asa sobe
            ball = base.disc_aa(FLY_JOINTS["shoulder_far"], 110.0) * (self.over_far | visible)
            out = base.over(paint(ball, flat(self.plumage), visible, self.line, line_w=SEAM_W), out)
        out = base.over(out, under_forearm(self.fly[:, :, :3].astype(np.float32), self.vis[f"wing_{side}_fore__open"],
                                           cut, d, self.line))
        out[:, :, 3] *= self.cover(name) | visible
        return out

    def build(self, name: str) -> np.ndarray:
        """Peça na escala da flying_idle."""
        visible = self.visible_layer(name)
        below = self.completion(name)
        rim = self.vis[name] & (self.fly[:, :, 3] < 250) & ~self.cover(name)
        below[rim, 3] = 0
        return finish(base.over(below, visible))


def to_idle(piece: np.ndarray, side: str) -> tuple[np.ndarray, int, int]:
    """Escala FLY_SCALE em torno do ombro, levado ao ombro da idle. Devolve o recorte e a posição no canvas."""
    ys, xs = np.nonzero(piece[:, :, 3])
    fx, fy = FLY_JOINTS[f"shoulder_{side}"]
    ix, iy = FLY_ON_IDLE[side]
    x0 = int(np.floor((xs.min() - fx) * FLY_SCALE + ix)) - 2
    y0 = int(np.floor((ys.min() - fy) * FLY_SCALE + iy)) - 2
    x1 = int(np.ceil((xs.max() + 1 - fx) * FLY_SCALE + ix)) + 2
    y1 = int(np.ceil((ys.max() + 1 - fy) * FLY_SCALE + iy)) + 2
    premult = piece.astype(np.float32)
    premult[:, :, :3] *= premult[:, :, 3:4] / 255.0
    matrix = np.float32([[FLY_SCALE, 0, ix - FLY_SCALE * fx - x0], [0, FLY_SCALE, iy - FLY_SCALE * fy - y0]])
    turned = cv2.warpAffine(premult, matrix, (x1 - x0, y1 - y0), flags=cv2.INTER_CUBIC)
    alpha = np.clip(turned[:, :, 3], 0, 255)
    rgb = np.clip(turned[:, :, :3] * 255.0 / np.maximum(alpha, 1.0)[:, :, None], 0, 255)
    out = np.round(np.dstack([rgb, alpha])).astype(np.uint8)
    out[out[:, :, 3] < 6] = 0
    return out, x0, y0


def point_to_idle(point: tuple[float, float], side: str) -> list[int]:
    fx, fy = FLY_JOINTS[f"shoulder_{side}"]
    ix, iy = FLY_ON_IDLE[side]
    return [int(round((point[0] - fx) * FLY_SCALE + ix)), int(round((point[1] - fy) * FLY_SCALE + iy))]


# ─────────────────────────── Gestos e poleiro (outras poses) ───────────────────────────

def shift(rgba: np.ndarray, dx: int, dy: int) -> np.ndarray:
    """Desloca a camada no canvas (sem reamostrar)."""
    out = np.zeros_like(rgba)
    ys, xs = np.nonzero(rgba[:, :, 3])
    if len(xs) and (xs.min() + dx < 0 or xs.max() + dx >= W or ys.min() + dy < 0 or ys.max() + dy >= H):
        raise SystemExit("Uma peça deslocada saiu do canvas da idle.")
    out[ys + dy, xs + dx] = rgba[ys, xs]
    return out


def gesture_mask(rgba: np.ndarray, polygon: list) -> np.ndarray:
    """A asa dentro do polígono: pixels de plumagem (sem creme, lenço nem bico) e o contorno deles."""
    lum = base.luminance(rgba)
    r, g, b = (rgba[:, :, i].astype(np.int16) for i in range(3))
    solid = rgba[:, :, 3] > 127
    inside = poly(polygon)
    core = inside & solid & (lum > DARK) & (np.maximum(np.maximum(r, g), b) < 135) & (b - r < 38) & (r - b < 28)
    labels, count = ndimage.label(core)
    if count:
        areas = np.bincount(labels.ravel())
        areas[0] = 0
        core = np.isin(labels, np.flatnonzero(areas > 3000))
    core = ndimage.binary_fill_holes(core)
    mask = base.grow_into(core, solid & (lum <= DARK + 6) & (r - b < 14) & inside, 16)
    return ndimage.binary_fill_holes(mask)


def gesture_point(spec: dict, point: tuple[float, float]) -> list[int]:
    """Do canvas da idle para a pose de origem do gesto (inverso do encaixe pelo nó)."""
    kx, ky = spec["knot"]
    dx = point[0] - JOINTS["knot"][0]
    return [int(round(kx - dx if spec["mirror"] else kx + dx)), int(round(ky + point[1] - JOINTS["knot"][1]))]


def build_gesture(builder: Builder, name: str) -> tuple[np.ndarray, np.ndarray]:
    """Devolve (peça no canvas da idle, peça na pose de origem)."""
    spec = GESTURES[name]
    pose = load_pose(spec["pose"])
    native = np.zeros_like(pose)
    mask = gesture_mask(pose, spec["poly"])
    native[mask] = pose[mask]
    kx, ky = spec["knot"]
    if spec["mirror"]:
        placed = shift(native[:, ::-1], JOINTS["knot"][0] - (W - 1 - kx), JOINTS["knot"][1] - ky)
    else:
        placed = shift(native, JOINTS["knot"][0] - kx, JOINTS["knot"][1] - ky)
    if spec["z"] < PIECES["torso"]["z"]:  # raiz do ombro, escondida atrás do tronco
        root = base.disc_aa(JOINTS["shoulder_far"], 100.0) * (builder.vis["torso"] & builder.solid)
        under = paint(root, flat(builder.plumage), placed[:, :, 3] > 127, builder.line, line_w=SEAM_W,
                      shade=(builder.shadow, 30.0))
        placed = np.clip(np.round(base.over(under, placed.astype(np.float32))), 0, 255)
    return finish(placed, min_island=2500), native


def build_branch() -> tuple[np.ndarray, np.ndarray]:
    """O galho com os trechos sob os pés preenchidos ao longo dos veios. Devolve (no canvas da idle, na pose)."""
    pose = load_pose(BRANCH["pose"])
    labels, dark = outline_regions(pose)
    lum = base.luminance(pose)
    solid = pose[:, :, 3] > 127
    feet = base.grow_into(base.regions_at(labels, BRANCH["feet"]), dark, 16)
    core = base.regions_at(labels, BRANCH["seeds"])
    wood = base.grow_into(core, solid & (lum <= 40) & ~base.dilate(feet, 1), 14) & ~base.dilate(feet, 2)
    (top_x, top_y), (bot_x, bot_y) = BRANCH["top"], BRANCH["bottom"]
    x_first, x_last = top_x[0] + 2, top_x[-1] - 4
    wood &= ~((XX >= x_first) & (XX <= x_last) & (YY < np.interp(XX, top_x, top_y) - 5))
    zone = (XX >= x_first) & (XX <= x_last) & (YY >= np.interp(XX, top_x, top_y)) & (YY <= np.interp(XX, bot_x, bot_y))
    holes = zone & ~wood & base.dilate(feet, 3)
    known = wood & ~base.dilate(feet, 5) & solid

    # cada pixel escondido vem da mesma "altura" da tora, à esquerda e à direita (mistura pela distância)
    ys, xs = np.nonzero(holes)
    height = (ys - np.interp(xs, top_x, top_y)) / np.maximum(np.interp(xs, bot_x, bot_y) - np.interp(xs, top_x, top_y),
                                                            1.0)
    total = np.zeros((len(xs), 3), np.float32)
    weight = np.zeros(len(xs), np.float32)
    for step in (-1, 1):
        pending = np.ones(len(xs), bool)
        for k in range(1, 260):
            index = np.flatnonzero(pending)
            if not len(index):
                break
            x = xs[index] + step * k
            y = np.round(np.interp(x, top_x, top_y)
                         + height[index] * (np.interp(x, bot_x, bot_y) - np.interp(x, top_x, top_y))).astype(int)
            hit = known[np.clip(y, 0, H - 1), np.clip(x, 0, W - 1)]
            found = index[hit]
            total[found] += pose[y[hit], x[hit], :3] / float(k)
            weight[found] += 1.0 / k
            pending[found] = False
    fill = np.zeros((H, W, 3), np.float32)
    fill[ys, xs] = total / np.maximum(weight, 1e-6)[:, None]
    line = np.median(pose[wood & solid & (lum <= 40)][:, :3], axis=0).astype(np.float32)
    contour = np.zeros((H, W), np.float32)
    for curve_x, curve_y in (BRANCH["top"], BRANCH["bottom"]):
        contour = np.maximum(contour, stroke([(float(a), float(b)) for a, b in zip(curve_x, curve_y)], 13.0))
    k = (contour * holes)[:, :, None]
    fill = fill * (1.0 - k) + line * k
    under = base.layer(fill, (holes & (weight_map(ys, xs, weight) > 0)).astype(np.float32))
    visible = base.layer(pose[:, :, :3].astype(np.float32), np.where(wood, pose[:, :, 3] / 255.0, 0.0))
    native = finish(base.over(under, visible))
    return shift(native, *BRANCH["offset"]), native


def weight_map(ys: np.ndarray, xs: np.ndarray, weight: np.ndarray) -> np.ndarray:
    out = np.zeros((H, W), np.float32)
    out[ys, xs] = weight
    return out


# ─────────────────────────── Pálpebra ───────────────────────────

def eye_ring(builder: Builder) -> tuple[tuple[float, float], tuple[float, float], float]:
    """Elipse (centro, eixos, ângulo) que envolve o olho e o traço dele na idle."""
    labels, dark = outline_regions(builder.idle)
    iris = base.regions_at(labels, [(670, 716)])
    ring = base.grow_into(iris, dark, 14) & (base.dilate(iris, 14))
    ring = cv2.morphologyEx(ring.astype(np.uint8), cv2.MORPH_CLOSE, base.ellipse(31))
    contours, _ = cv2.findContours(ring, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_NONE)
    (cx, cy), (a, b), angle = cv2.fitEllipse(max(contours, key=cv2.contourArea))
    return (cx, cy), (a, b), angle


def ellipse_mask(center, axes, angle, grow: float = 0.0, scale: int = 4) -> np.ndarray:
    img = np.zeros((H * scale, W * scale), np.uint8)
    cv2.ellipse(img, (int(round(center[0] * scale)), int(round(center[1] * scale))),
                (int(round((axes[0] / 2 + grow) * scale)), int(round((axes[1] / 2 + grow) * scale))),
                angle, 0, 360, 255, -1)
    return cv2.resize(img, (W, H), interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0


def stroke(points: list[tuple[float, float]], width: float) -> np.ndarray:
    """Traço de pontas redondas por uma curva (lista de pontos)."""
    out = np.zeros((H, W), np.float32)
    for a, b in zip(points, points[1:]):
        out = np.maximum(out, base.capsule_aa(a, b, width / 2))
    return out


def bezier(p0, p1, p2, steps: int = 24) -> list[tuple[float, float]]:
    return [(float((1 - t) ** 2 * p0[0] + 2 * (1 - t) * t * p1[0] + t * t * p2[0]),
             float((1 - t) ** 2 * p0[1] + 2 * (1 - t) * t * p1[1] + t * t * p2[1]))
            for t in np.linspace(0.0, 1.0, steps)]


def build_eyelid(builder: Builder) -> np.ndarray:
    """Pálpebra provisória: pele da mancha do olho cobrindo o olho e uma linha curva de olho fechado."""
    (cx, cy), (a, b), angle = eye_ring(builder)
    lid = ellipse_mask((cx, cy), (a, b), angle, grow=2.5)
    skin = flat(builder.patch)
    shade = np.clip((YY - (cy + b * 0.08)) / 2.0, 0.0, 1.0)[:, :, None] * np.clip(
        (ellipse_mask((cx, cy), (a, b), angle, grow=-9) - 0.5) * 4, 0.0, 1.0)[:, :, None]
    skin = skin + (np.array([226.0, 112.0, 30.0], np.float32) - skin) * shade * 0.55
    out = base.layer(skin, lid)
    half = a * 0.45
    line = stroke(bezier((cx - half, cy - 2), (cx, cy + b * 0.36), (cx + half, cy - 8)), 15.0)
    crease = stroke(bezier((cx - half * 0.86, cy - b * 0.20), (cx, cy - b * 0.42), (cx + half * 0.80, cy - b * 0.24)),
                    7.0)
    out = base.over(out, base.layer(flat((214.0, 104.0, 32.0)), crease * (lid > 0.5)))
    out = base.over(out, base.layer(flat(builder.line), line))
    return finish(out)


# ─────────────────────────── Exportação ───────────────────────────

def piece_file(name: str) -> str:
    return f"chr_tico_{name}.png"


def parent_name(parent: str) -> str:
    return parent if parent == "root" else f"chr_tico_{parent}"


def status_of(name: str) -> str:
    if name in CREATE:
        return "criar"
    return "retocar" if RETOUCH[name] else "ok"


def raw_rect(x0: int, y0: int, w: int, h: int) -> tuple[int, int, int, int]:
    return max(x0 - MARGIN, 0), max(y0 - MARGIN, 0), min(x0 + w + MARGIN, W), min(y0 + h + MARGIN, H)


def add_piece(out: "Output", folder: str, name: str, cropped: np.ndarray) -> None:
    out.add_png(LOTE_DIR / folder / piece_file(name), Image.fromarray(base.bleed(cropped), "RGBA"))


def add_extra(out: "Output", name: str, placed: np.ndarray, native: np.ndarray, pose: str, fields: dict) -> dict:
    """Peça tirada de outra pose: PNG, recorte bruto e registro."""
    ys, xs = np.nonzero(native[:, :, 3])
    box = (int(xs.min()), int(ys.min()), int(xs.max()) + 1 - int(xs.min()), int(ys.max()) + 1 - int(ys.min()))
    source = Image.fromarray(load_pose(pose), "RGBA")
    out.add_png(LOTE_DIR / RAW_FOLDER / f"chr_tico_{name}__raw_crop.png", source.crop(raw_rect(*box)))
    cropped, x0, y0 = base.padded_crop(placed)
    add_piece(out, EXTRAS_FOLDER, name, cropped)
    return {"file": piece_file(name), "folder": EXTRAS_FOLDER, "source_pose": pose, "offset": [x0, y0],
            "offset_pose": [box[0], box[1]], "size": [cropped.shape[1], cropped.shape[0]], **fields,
            "needs_retouch": RETOUCH[name], "status": status_of(name)}


def generate(builder: Builder, out: "Output") -> tuple[list[dict], dict[str, np.ndarray]]:
    """Gera todas as peças; devolve os registros e as camadas em repouso (canvas da idle)."""
    records, rest = [], {}
    idle_image = Image.fromarray(builder.idle, "RGBA")
    for name, info in sorted(PIECES.items(), key=lambda item: item[1]["z"]):
        piece = builder.build(name)
        rest[name] = piece
        cropped, x0, y0 = base.padded_crop(piece)
        add_piece(out, info["folder"], name, cropped)
        h, w = cropped.shape[:2]
        out.add_png(LOTE_DIR / RAW_FOLDER / f"chr_tico_{name}__raw_crop.png", idle_image.crop(raw_rect(x0, y0, w, h)))
        record = {"file": piece_file(name), "folder": info["folder"], "source_pose": "pose_idle", "offset": [x0, y0],
                  "size": [w, h], "pivot": list(JOINTS[info["pivot"]]), "pivot_canvas": list(JOINTS[info["pivot"]]),
                  "parent": parent_name(info["parent"]), "z": info["z"], "needs_retouch": RETOUCH[name],
                  "status": status_of(name)}
        records.append(record)

    lid = build_eyelid(builder)
    cropped, x0, y0 = base.padded_crop(lid)
    add_piece(out, HEADS_FOLDER, "eyelid__closed", cropped)
    records.append({"file": piece_file("eyelid__closed"), "folder": HEADS_FOLDER, "source_pose": "pose_idle",
                    "offset": [x0, y0], "size": [cropped.shape[1], cropped.shape[0]], "pivot": list(JOINTS["eye"]),
                    "pivot_canvas": list(JOINTS["eye"]), "parent": parent_name("head"), "z": 62, "needs_retouch": RETOUCH["eyelid__closed"],
                    "status": status_of("eyelid__closed"), "hidden_at_rest": True})

    flying = Flying()
    fly_image = Image.fromarray(flying.fly, "RGBA")
    for name, (side, part) in OPEN_WINGS.items():
        native = flying.build(name)
        ys, xs = np.nonzero(native[:, :, 3])
        box = (int(xs.min()), int(ys.min()), int(xs.max()) + 1 - int(xs.min()), int(ys.max()) + 1 - int(ys.min()))
        out.add_png(LOTE_DIR / RAW_FOLDER / f"chr_tico_{name}__raw_crop.png", fly_image.crop(raw_rect(*box)))
        turned, tx, ty = to_idle(native, side)
        cropped, x0, y0 = base.padded_crop(turned)
        x0, y0 = x0 + tx, y0 + ty
        add_piece(out, PARTS_FOLDER, name, cropped)
        joint = f"shoulder_{side}" if part == "upper" else f"elbow_{side}"
        closed = f"wing_{side}_{part}__closed"
        parent = "torso" if part == "upper" else f"wing_{side}_upper__open"
        records.append({"file": piece_file(name), "folder": PARTS_FOLDER, "source_pose": "flying_idle",
                        "offset": [x0, y0], "offset_pose": [box[0], box[1]],
                        "size": [cropped.shape[1], cropped.shape[0]], "pivot": list(FLY_JOINTS[joint]),
                        "pivot_canvas": point_to_idle(FLY_JOINTS[joint], side), "source_scale": FLY_SCALE,
                        "parent": parent_name(parent), "z": PIECES[closed]["z"], "needs_retouch": RETOUCH[name],
                        "status": status_of(name), "hidden_at_rest": True,
                        "alternative_of": f"chr_tico_{closed}"})

    for name, spec in GESTURES.items():
        placed, native = build_gesture(builder, name)
        records.append(add_extra(out, name, placed, native, spec["pose"], {
            "pivot": gesture_point(spec, JOINTS["shoulder_far"]), "pivot_canvas": list(JOINTS["shoulder_far"]),
            "source_scale": 1.0, "mirrored": spec["mirror"], "parent": parent_name("torso"), "z": spec["z"],
            "hidden_at_rest": True, "alternative_of": "chr_tico_wing_far_upper__closed"}))
    placed, native = build_branch()
    perch = BRANCH["perch"]
    records.append(add_extra(out, "prop_branch", placed, native, BRANCH["pose"], {
        "pivot": list(perch), "pivot_canvas": [perch[0] + BRANCH["offset"][0], perch[1] + BRANCH["offset"][1]],
        "source_scale": 1.0, "mirrored": False, "parent": "root", "z": BRANCH["z"], "hidden_at_rest": True}))

    for record in records:
        if record["file"] == piece_file("beak_lower"):
            record["closed_rotation_deg"] = JAW_CLOSED_DEG
    return records, rest


JAW_CLOSED_DEG = -42.0   # giro da mandíbula (graus, sentido da tela: negativo = sobe) que fecha o bico


def recompose(layers: dict[str, np.ndarray]) -> np.ndarray:
    canvas = np.zeros((H, W, 4), np.float32)
    for name, _ in sorted(PIECES.items(), key=lambda item: item[1]["z"]):
        canvas = base.over(canvas, layers[name].astype(np.float32))
    return np.clip(np.round(canvas), 0, 255).astype(np.uint8)


def difference(rest: np.ndarray, idle: np.ndarray) -> tuple[float, float, np.ndarray]:
    """% de pixels do personagem (e do canvas) com diferença > 16 níveis em qualquer canal."""
    a, b = rest.astype(np.int16), idle.astype(np.int16)
    a[a[:, :, 3] == 0] = 0
    b[b[:, :, 3] == 0] = 0
    bad = np.abs(a - b).max(axis=2) > 16
    body = (a[:, :, 3] > 0) | (b[:, :, 3] > 0)
    return 100.0 * bad.sum() / body.sum(), 100.0 * bad.sum() / bad.size, bad


# ─────────────────────────── Projetos do Krita ───────────────────────────

STATUS_COLORS = base.STATUS_COLORS


def load_records() -> dict[str, dict]:
    if not META_PATH.exists():
        raise SystemExit(f"{META_PATH.name} não existe: rode o script sem --so-projetos primeiro.")
    records = json.loads(META_PATH.read_text(encoding="utf-8"))["pieces"]
    return {record["file"][:-4]: record for record in records}


def load_images(records: dict) -> tuple[dict[str, Image.Image], dict[str, tuple[int, int]]]:
    """Imagens para os projetos. Peça de outro tamanho volta à tela original só aqui: o PNG não é tocado."""
    images = {}
    for name, record in records.items():
        with Image.open(LOTE_DIR / record["folder"] / record["file"]) as image:
            images[name] = image.convert("RGBA")
    resized = {name: images[name].size for name, record in records.items() if list(images[name].size) != record["size"]}
    if resized:
        print("Peças com tamanho diferente da tela, reenquadradas só nos .ora e na folha (os PNGs não mudam):")
        for name in sorted(resized):
            record = records[name]
            images[name], how = base.reframe(images[name], record["size"], None)
            width, height = resized[name]
            print(f"  {record['file']}: {width}x{height} -> {record['size'][0]}x{record['size'][1]} ({how})")
    return images, resized


def write_ora(path: Path | io.BytesIO, size: tuple[int, int], groups: list) -> None:
    """OpenRaster (.ora), como o write_ora do Lote 3 com canvas variável. Grupos e camadas vão do topo para o
    fundo; cada camada é (nome, png, x, y, visível) e um grupo, (nome, itens), pode ter grupos dentro."""
    image = ET.Element("image", {"version": "0.0.3", "w": str(size[0]), "h": str(size[1])})
    root = ET.SubElement(image, "stack")
    entries, shown = [], []

    def add(parent: ET.Element, items: list) -> None:
        for item in items:
            if len(item) == 2:
                group, inner = item
                add(ET.SubElement(parent, "stack", {"name": group, "opacity": "1.0", "visibility": "visible"}), inner)
                continue
            name, piece, x, y, visible = item
            source = f"data/layer{len(entries):03d}.png"
            entries.append((source, base.png_bytes(piece)))
            ET.SubElement(parent, "layer", {
                "name": name, "src": source, "x": str(x), "y": str(y), "opacity": "1.0",
                "visibility": "visible" if visible else "hidden", "composite-op": "svg:src-over"})
            if visible:
                shown.append((piece, x, y))

    add(root, groups)
    merged = Image.new("RGBA", size, (0, 0, 0, 0))
    for piece, x, y in reversed(shown):
        base.paste_clipped(merged, piece, x, y)
    thumbnail = merged.copy()
    thumbnail.thumbnail((256, 256), Image.LANCZOS)
    xml = b'<?xml version="1.0" encoding="UTF-8"?>\n' + ET.tostring(image, encoding="utf-8")
    with zipfile.ZipFile(path, "w") as archive:
        archive.writestr(base.zip_entry("mimetype", zipfile.ZIP_STORED), b"image/openraster")
        archive.writestr(base.zip_entry("stack.xml", zipfile.ZIP_DEFLATED), xml)
        for name, data in [("mergedimage.png", base.png_bytes(merged)),
                           ("Thumbnails/thumbnail.png", base.png_bytes(thumbnail))] + entries:
            archive.writestr(base.zip_entry(name, zipfile.ZIP_DEFLATED), data)


def canvas_of(records: dict) -> tuple[tuple[int, int], int, int]:
    """Canvas dos .ora: o da idle, ampliado para as asas abertas caberem. Devolve tamanho e deslocamento."""
    x0 = min([0] + [r["offset"][0] for r in records.values()])
    y0 = min([0] + [r["offset"][1] for r in records.values()])
    x1 = max([W] + [r["offset"][0] + r["size"][0] for r in records.values()])
    y1 = max([H] + [r["offset"][1] + r["size"][1] for r in records.values()])
    return (x1 - x0, y1 - y0), -x0, -y0


def layers_of(records: dict, images: dict, names: list[str], dx: int, dy: int, visible=()) -> list:
    return [(name, images[name], records[name]["offset"][0] + dx, records[name]["offset"][1] + dy, name in visible)
            for name in names]


def by_z(records: dict, names) -> list[str]:
    return sorted(names, key=lambda name: (-records[name]["z"], name))


def write_rig_ora(records: dict, images: dict, idle: Image.Image, path: Path | io.BytesIO) -> None:
    """Rig montado. As alternativas vêm escondidas, em grupos postos na altura em que são desenhadas."""
    size, dx, dy = canvas_of(records)
    rig = by_z(records, [f"chr_tico_{name}" for name in PIECES])
    alternatives = [
        ("palpebra (ligar para piscar)", ["eyelid__closed"]),
        ("gesto no queixo (ligar e esconder as duas asas far)", ["wing_gesture_doubt"]),
        ("asa próxima aberta (ligar no lugar das near fechadas)", ["wing_near_fore__open", "wing_near_upper__open"]),
        ("asa distante aberta (ligar no lugar das far fechadas)", ["wing_far_fore__open", "wing_far_upper__open"]),
        ("outros gestos (ligar um e esconder as duas asas far)", ["wing_gesture_incentive", "wing_gesture_explain"]),
        ("poleiro (ligar para pousar)", ["prop_branch"]),
    ]
    stack = [(records[name]["z"], layer) for name, layer in zip(rig, layers_of(records, images, rig, dx, dy, set(rig)))]
    for title, names in alternatives:
        names = by_z(records, [f"chr_tico_{name}" for name in names])
        stack.append((records[names[0]]["z"] + 0.5, (title, layers_of(records, images, names, dx, dy))))
    stack.sort(key=lambda item: -item[0])
    write_ora(path, size, [
        ("REFERENCIA (ligar para comparar)", [("chr_tico_pose_idle", idle, dx, dy, False)]),
        ("rig_pose_idle", [item for _, item in stack]),
    ])


def write_faces_ora(records: dict, images: dict, idle: Image.Image, path: Path | io.BytesIO) -> None:
    size, dx, dy = canvas_of(records)
    heads = by_z(records, [name for name, r in records.items() if r["folder"] == HEADS_FOLDER])
    shown = {f"chr_tico_{name}" for name in ("head", "mouth_inside", "beak_lower", "beak_upper")}
    write_ora(path, size, [
        ("REFERENCIA (ligar para comparar)", [("chr_tico_pose_idle", idle, dx, dy, False)]),
        ("cabeca_e_bico", layers_of(records, images, heads, dx, dy, shown)),
    ])


def write_contact_sheet(records: dict, images: dict, resized: dict, path: Path | io.BytesIO) -> None:
    """Todas as peças em miniatura: nome, tamanho em pixels e situação (ok, retocar, criar)."""
    columns, cell_w, cell_h, header = 6, 380, 360, 90
    names = sorted(records, key=lambda name: (records[name]["folder"], name))
    rows = (len(names) + columns - 1) // columns
    sheet = Image.new("RGB", (columns * cell_w, header + rows * cell_h), (30, 34, 44))
    draw = ImageDraw.Draw(sheet)
    big, small = ImageFont.load_default(size=30), ImageFont.load_default(size=17)
    draw.text((16, 12), "Lote 3B - Tico: folha de contato", font=big, fill=(250, 232, 178))
    for index, (status, color) in enumerate(STATUS_COLORS.items()):
        draw.text((16 + index * 150, 56), status.upper(), font=small, fill=color)
    checker = Image.new("RGB", (cell_w - 16, cell_h - 62), (214, 218, 226))
    brush = ImageDraw.Draw(checker)
    for y in range(0, checker.height, 16):
        for x in range((y // 16 % 2) * 16, checker.width, 32):
            brush.rectangle([x, y, x + 15, y + 15], fill=(180, 186, 196))
    for index, name in enumerate(names):
        record = records[name]
        ox, oy = index % columns * cell_w + 8, header + index // columns * cell_h + 6
        piece = images[name].copy()
        size = "{}x{} px".format(*resized.get(name, piece.size)) + (" (reenquadrada)" if name in resized else "")
        piece.thumbnail((checker.width - 8, checker.height - 8), Image.LANCZOS)
        tile = checker.convert("RGBA")
        tile.alpha_composite(piece, ((tile.width - piece.width) // 2, (tile.height - piece.height) // 2))
        sheet.paste(tile.convert("RGB"), (ox, oy))
        status = record["status"]
        draw.rectangle([ox, oy, ox + checker.width, oy + checker.height], outline=STATUS_COLORS[status], width=3)
        draw.text((ox + 2, oy + checker.height + 6), name.removeprefix("chr_tico_"), font=small,
                  fill=(236, 240, 250))
        draw.text((ox + 2, oy + checker.height + 28), f"{size}  {status.upper()}", font=small,
                  fill=STATUS_COLORS[status])
    sheet.save(path, format="PNG", optimize=True)


def write_krita_projects(out: "Output") -> None:
    records = load_records()
    images, resized = load_images(records)
    idle = Image.fromarray(load_pose("pose_idle"), "RGBA")
    for file_name, writer in (("tico_rig.ora", write_rig_ora), ("tico_expressoes.ora", write_faces_ora)):
        buffer = io.BytesIO()
        writer(records, images, idle, buffer)
        print(f"{file_name}: {base.check_ora(buffer, file_name)} camadas, estrutura conferida")
        out.add(GUIDES_DIR / file_name, buffer.getvalue())
    buffer = io.BytesIO()
    write_contact_sheet(records, images, resized, buffer)
    print(f"folha_de_contato_tico.png: {len(records)} peças")
    out.add(GUIDES_DIR / "folha_de_contato_tico.png", buffer.getvalue())
    out.commit()


# ─────────────────────────── Proteção do trabalho do artista ───────────────────────────

def is_piece(name: str) -> bool:
    return name.split("/")[0] in PIECE_FOLDERS


def load_hashes() -> dict[str, str]:
    """Manifesto: digest do que este script gravou. Sem ele, nada do que já existe é conhecido."""
    if not HASHES_PATH.exists():
        return {}
    try:
        return dict(json.loads(HASHES_PATH.read_text(encoding="utf-8")))
    except (TypeError, ValueError):
        raise SystemExit(f"{HASHES_PATH.name} está ilegível; nada foi alterado. Renomeie-o e rode de novo (todo "
                         "arquivo que já existe passa a contar como seu).")


def targets() -> set[str]:
    names = [(info["folder"], name) for name, info in PIECES.items()]
    names += [(HEADS_FOLDER, "eyelid__closed")] + [(PARTS_FOLDER, name) for name in OPEN_WINGS]
    names += [(EXTRAS_FOLDER, name) for name in [*GESTURES, "prop_branch"]]
    return {f"{folder}/{piece_file(name)}" for folder, name in names}


def hand_edited() -> list[str]:
    """PNGs de peça que a geração não pode sobrescrever: mudaram desde que foram gravados, ou já existem com o nome
    de uma peça e não estão no manifesto."""
    saved = load_hashes()
    return sorted(name for name in targets() | set(filter(is_piece, saved))
                  if (LOTE_DIR / name).exists() and saved.get(name) != base.digest((LOTE_DIR / name).read_bytes()))


def refused() -> bool:
    edited = hand_edited()
    if edited:
        print("Há PNGs retocados à mão (ou fora do manifesto); nada foi alterado:\n  " + "\n  ".join(edited))
        print("Use extract_lote3b_tico.py --so-projetos para remontar os .ora com o retoque, ou --forcar para recriar "
              f"(o que é seu fica guardado em {RESERVE_FOLDER}).")
    return bool(edited)


class Output:
    """Tudo o que o script grava passa por aqui (mesma regra do Output do Lote 3).

    Os arquivos são preparados em memória (`add`) e gravados juntos (`commit`). Um destino que já existe e não está
    no manifesto, ou que mudou desde a gravação, é trabalho do usuário: PNG de peça só é sobrescrito com `forcar`, e
    nada nessas condições é sobrescrito sem antes ir para a reserva.
    """

    def __init__(self, forcar: bool = False) -> None:
        self.forcar = forcar
        self.files: dict[str, bytes] = {}
        self.reserve: Path | None = None

    def add(self, path: Path, data: bytes) -> None:
        self.files[path.relative_to(LOTE_DIR).as_posix()] = data

    def add_png(self, path: Path, image: Image.Image) -> None:
        self.add(path, base.png_bytes(image, optimize=True))

    def add_json(self, path: Path, content: dict) -> None:
        self.add(path, (json.dumps(content, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))

    def keep(self, name: str) -> None:
        if self.reserve is None:
            stamp = datetime.now().strftime("%Y-%m-%d_%H-%M-%S")
            self.reserve, number = LOTE_DIR / RESERVE_FOLDER / stamp, 1
            while self.reserve.exists():
                number += 1
                self.reserve = LOTE_DIR / RESERVE_FOLDER / f"{stamp}_{number}"
        (self.reserve / name).parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(LOTE_DIR / name, self.reserve / name)

    def commit(self) -> list[str]:
        saved = load_hashes()
        skipped, kept = [], []
        try:
            for name, data in self.files.items():
                path = LOTE_DIR / name
                current = path.read_bytes() if path.exists() else None
                if current == data:
                    saved[name] = base.digest(data)
                    continue
                if current is not None and saved.get(name) != base.digest(current):
                    if is_piece(name) and not self.forcar:
                        skipped.append(name)
                        continue
                    self.keep(name)
                    kept.append(name)
                path.parent.mkdir(parents=True, exist_ok=True)
                try:
                    path.write_bytes(data)
                    saved[name] = base.digest(data)
                except BaseException:  # Ctrl+C ou disco cheio: o que ficou, inteiro ou pela metade, é do script
                    written = path.read_bytes() if path.exists() else None
                    if written is not None and data.startswith(written):
                        saved[name] = base.digest(written)
                    raise
        finally:
            HASHES_PATH.parent.mkdir(parents=True, exist_ok=True)
            HASHES_PATH.write_text(json.dumps(dict(sorted(saved.items())), indent=2) + "\n", encoding="utf-8",
                                   newline="\n")
            if kept:
                print(f"AVISO: o que era seu foi guardado em {self.reserve.relative_to(REPO_ROOT).as_posix()} antes de "
                      "regravar:\n  " + "\n  ".join(kept))
            if skipped:
                print("ATENÇÃO: salvos por você durante a execução, ficaram como estão:\n  " + "\n  ".join(skipped))
        self.files.clear()
        return skipped


# ─────────────────────────── Principal ───────────────────────────

def main(argv: list[str] | None = None) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description="Lote 3B: peças do Tico e projetos do Krita.")
    parser.add_argument("--so-projetos", action="store_true",
                        help="só remonta os .ora e a folha de contato com os PNGs atuais (depois do retoque)")
    parser.add_argument("--forcar", action="store_true",
                        help=f"recria tudo mesmo que haja retoque (o que era seu vai antes para {RESERVE_FOLDER})")
    args = parser.parse_args(argv)
    load_hashes()
    out = Output(args.forcar)
    if args.so_projetos:
        write_krita_projects(out)
        return 0
    if not args.forcar and refused():
        return 1
    builder = Builder()
    records, rest = generate(builder, out)
    out.add_json(META_PATH, {"canvas": [W, H], "conventions": CONVENTIONS, "pieces": records})
    for record in records:
        print(f"{record['file']:40s} {record['size'][0]:4d}x{record['size'][1]:<4d} "
              f"offset=({record['offset'][0]},{record['offset'][1]}) z={record['z']} {record['status']}")
    body, whole, _ = difference(recompose(rest), builder.idle)
    print(f"{len(records)} peças. Recomposição x idle: {body:.3f}% dos pixels do personagem com diferença > 16 "
          f"({whole:.3f}% do canvas)")
    out.add(GUIDES_DIR / "GUIA_SECAO_TICO.md", write_guide(records, body).encode("utf-8"))
    if not args.forcar and refused():
        return 1
    skipped = out.commit()
    write_krita_projects(out)
    return 1 if skipped else 0


def write_guide(records: list[dict], body: float) -> str:
    """GUIA_SECAO_TICO.md: o que retocar ou criar, peça por peça, e como conferir o encaixe."""
    count = {status: sum(record["status"] == status for record in records) for status in ("ok", "retocar", "criar")}
    folder_short = {PARTS_FOLDER: "01", HEADS_FOLDER: "02", EXTRAS_FOLDER: "03"}

    def table(status: str) -> list[str]:
        rows = ["| Peça | Pasta | O que fazer |", "| --- | --- | --- |"]
        rows += [f"| `{r['file']}` | {folder_short[r['folder']]} | {r['needs_retouch']} |"
                 for r in records if r["status"] == status]
        return rows

    jaw = JOINTS["jaw"]
    percent = f"{body:.3f}".replace(".", ",")
    lines = [
        "# Guia de retoque no Krita: Lote 3B (Tico)",
        "",
        "Peças do rig do Tico, recortadas da pose `chr_tico_pose_idle` (em pé, asas fechadas, bico aberto). As asas "
        "abertas vêm da `flying_idle`; os gestos das asas e o galho, de outras poses.",
        f"São {len(records)} peças: {count['ok']} não precisam de nada, {count['retocar']} pedem retoque e "
        f"{count['criar']} tem desenho para criar. Onde o desenho estava escondido atrás de outra peça, o "
        "computador preencheu \"no chute\": é aí que o seu retoque entra.",
        "",
        f"Montadas em repouso, as peças repetem a pose idle: {percent}% dos pixels do personagem diferem em mais de "
        "16 níveis (só o antialias de algumas bordas).",
        "",
        "## 1. Onde está cada coisa",
        "",
        "Todas as pastas ficam dentro de `lote3b_bia_tico_krita_review`.",
        "",
        "| Pasta | O que tem | Pode editar? |",
        "| --- | --- | --- |",
        "| `00_GUIAS_E_PROJETOS_KRITA` | este guia, `tico_rig.ora`, `tico_expressoes.ora`, a folha de contato | não "
        "precisa |",
        "| `00_tico_poses_originais` | as poses originais | **não** (só como referência) |",
        f"| `{PARTS_FOLDER}` | tronco, asas, cauda, pernas, pés e lenço (\"01\") | sim |",
        f"| `{HEADS_FOLDER}` | cabeça, pálpebra, bico e interior da boca (\"02\") | sim |",
        f"| `{EXTRAS_FOLDER}` | asas em gesto e o galho (\"03\") | sim |",
        f"| `{RAW_FOLDER}` | recortes sem tratamento, para comparar | não precisa |",
        "",
        "Comece pela `folha_de_contato_tico.png`: moldura verde é \"pronta\", amarela é \"retocar\", vermelha é "
        "\"criar\".",
        "",
        "## 2. Como abrir e salvar",
        "",
        "1. Antes de tudo, copie a pasta `lote3b_bia_tico_krita_review` inteira: ela não é guardada no git.",
        "2. No Krita, abra o PNG da peça e pinte.",
        "3. Salve **por cima, com o mesmo nome**, em PNG, guardando a transparência.",
        "",
        "Não mude o tamanho da imagem nem o nome do arquivo, e deixe o fundo transparente. Para o contorno, pegue a "
        "cor do próprio desenho com o conta-gotas. Se quiser uma versão com camadas, salve um `.kra` fora dessas "
        "pastas.",
        "",
        "## 3. Como conferir o encaixe",
        "",
        "- `tico_rig.ora`: o Tico montado. Ligue a camada do grupo `REFERENCIA` para comparar com a pose original. "
        "Dentro do grupo `rig_pose_idle`, os subgrupos da pálpebra, das asas abertas, dos gestos e do poleiro vêm "
        "escondidos.",
        "- Asas abertas: esconda as quatro `__closed` e ligue as quatro `__open`. Gestos: esconda as duas asas "
        "`far` fechadas e ligue um gesto por vez (o do queixo só com o bico fechado).",
        f"- Bico fechado: em `tico_expressoes.ora`, gire juntas `beak_lower` e `mouth_inside` em "
        f"{abs(JAW_CLOSED_DEG):.0f}° no sentido anti-horário (a ponta sobe), com o centro no canto da boca "
        f"(x={jaw[0]}, y={jaw[1]} da tela da idle). Metade do ângulo serve para a fala. A mandíbula deve cobrir o "
        "interior da boca, e o queixo não pode ficar com buraco.",
        "- Piscar: ligue `eyelid__closed` por cima da cabeça.",
        "",
        "**Pintar dentro do `.ora` não muda os PNGs.** Pinte sempre no PNG. Depois do retoque, para os `.ora` e a "
        "folha de contato mostrarem o desenho novo, rode na pasta do projeto:",
        "",
        "```powershell",
        "python -B tools/art_pipeline/extract_lote3b_tico.py --so-projetos",
        "```",
        "",
        "Sem `--so-projetos`, o comando para e lista os arquivos retocados, sem alterar nada. `--forcar` recria tudo "
        "a partir das poses, depois de guardar a sua versão em `05_reserva`. Não apague o "
        "`lote3b_tico_hashes_gerados.json`: é ele que sabe o que o script escreveu.",
        "",
        "## 4. Parece erro, mas é de propósito",
        "",
        "- **Pontas redondas e penas repetidas nas juntas**: a asa de cima continua por baixo do antebraço (com "
        "penas copiadas dele), e é isso que evita fresta quando o cotovelo dobra. Não apague.",
        "- **Janelinhas transparentes na ponta redonda do antebraço**: é por elas que o traço da asa de cima aparece. "
        "Não tampe.",
        "- O **interior da boca** é filho da mandíbula: gira junto com ela.",
        "- O **nó do lenço** é separado das duas pontas porque elas vão balançar com física.",
        "- A **sombra do lenço** continua pintada no peito (no tronco).",
        "- As asas abertas têm a escala ajustada ao corpo da idle (a `flying_idle` foi desenhada menor).",
        "",
        f"## 5. Criar ({count['criar']})",
        "",
        *table("criar"),
        "",
        f"## 6. Retocar ({count['retocar']})",
        "",
        *table("retocar"),
        "",
        f"## 7. Prontas ({count['ok']})",
        "",
        ", ".join(f"`{r['file']}`" for r in records if r["status"] == "ok") + ".",
        "",
        "## 8. O que a arte não tem",
        "",
        "- **Chapéu de praia**: nenhuma pose do Tico tem chapéu. Ele não foi inventado; se o rig precisar, desenhe um "
        "como peça nova.",
        "- **Olho fechado**: nenhuma pose tem; a pálpebra é um desenho provisório.",
        "- A `learn_explain` olha para a esquerda (o gesto dela entra espelhado) e a `diving` tem um segundo nó de "
        "lenço, que é um deslize do desenho e não foi usado.",
        "",
    ]
    return "\n".join(lines)


CONVENTIONS = {
    "offset": "canto superior esquerdo do PNG no canvas da idle (asas abertas já na escala e no ombro da idle)",
    "offset_pose": "canto superior esquerdo, sem escala, no canvas da pose de origem",
    "pivot": "no canvas da pose de origem",
    "pivot_canvas": "onde o pivô fica no canvas da idle",
    "z": "0 = fundo; as asas abertas usam o z das fechadas que substituem",
    "closed_rotation_deg": "giro da mandíbula que fecha o bico (positivo = horário na tela; negativo = sobe)",
    "parent": "a peça filha acompanha o giro do pai (o interior da boca gira junto com a mandíbula)",
}


if __name__ == "__main__":
    sys.exit(main())
