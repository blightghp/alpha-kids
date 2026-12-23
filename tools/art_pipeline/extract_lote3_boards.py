#!/usr/bin/env python3
"""
WBS 0.5.2 — Lote 3 (Frente 3A): extração assistida das PEÇAS ESTRUTURAIS do rig 2D modular do Lucas.

Fonte (somente leitura):
  assets/art/_inbox_raw/lote3_krita_review/00_lucas_poses_originais/chr_lucas_*.png
  Pose de referência do rig: chr_lucas_pose_idle.png (canvas 1728x2304). Esquerda/direita = do próprio Lucas.

Saídas em assets/art/_inbox_raw/lote3_krita_review/:
  01_lucas_rig_pecas_modulares/chr_lucas_<peça>.png            17 peças em resolução nativa, margem >= 48 px
  04_recortes_brutos_com_margem/chr_lucas_<peça>__raw_crop.png  recorte retangular intacto das poses usadas
  00_GUIAS_E_PROJETOS_KRITA/lote3_pieces_body.json             offset, pivô, pai e z no canvas da pose idle
  00_GUIAS_E_PROJETOS_KRITA/lucas_rig.ora                      corpo em camadas (ordem z) para o Krita
  00_GUIAS_E_PROJETOS_KRITA/lucas_expressoes.ora               cabeças, bocas e olhos alinhados em camadas
  00_GUIAS_E_PROJETOS_KRITA/folha_de_contato.png               todas as peças com nome, tamanho e situação
  05_reserva/<data_hora>/                                      cópia do que era seu antes de ser regravado

Este é o ponto de entrada do Lote 3: depois das peças do corpo ele roda extract_lote3_faces.py (cabeças,
bocas, olhos, mãos e adereços) e monta os projetos do Krita com o resultado dos dois.

Método (determinístico):
  1. A pose idle é dividida em regiões fechadas pelo contorno escuro. Sementes dão nome a cada região e o
     contorno compartilhado fica com a peça que está na frente na arte. Chapéu e pescoço têm limites
     desenhados à mão (polígonos abaixo) onde o contorno se funde com o cabelo ou com o queixo.
  2. Peça = pixels originais visíveis + preenchimento POR BAIXO deles (sangria de junta, clonagem de outra
     pose, inpaint), restrito ao que uma peça de z maior cobre em repouso: a montagem em repouso continua
     igual à pose idle.
  3. Junta: a peça pai recebe o semicírculo inteiro (raio = meia largura do membro) com contorno; a peça
     filha, que fica por cima, mantém os próprios traços laterais desde o pivô e recebe meio disco só de
     preenchimento (CAP_RADIUS), menor que o do pai. Ao dobrar, o contorno continua pelo arco do pai.

Uso: python -B tools/art_pipeline/extract_lote3_boards.py                  gera tudo (recusa apagar retoque)
     python -B tools/art_pipeline/extract_lote3_boards.py --so-projetos    só .ora e folha, com os PNGs atuais
     python -B tools/art_pipeline/extract_lote3_boards.py --forcar         recria tudo (o retoque vai para a reserva)
Requer numpy, scipy, opencv-python e Pillow.
"""
from __future__ import annotations

import argparse
import contextlib
import hashlib
import io
import itertools
import json
import shutil
import sys
import zipfile
import xml.etree.ElementTree as ET
from datetime import datetime
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage

REPO_ROOT = Path(__file__).resolve().parents[2]
LOTE_DIR = REPO_ROOT / "assets" / "art" / "_inbox_raw" / "lote3_krita_review"
POSES_DIR = LOTE_DIR / "00_lucas_poses_originais"
PARTS_FOLDER = "01_lucas_rig_pecas_modulares"
RAW_FOLDER = "04_recortes_brutos_com_margem"
META_PATH = LOTE_DIR / "00_GUIAS_E_PROJETOS_KRITA" / "lote3_pieces_body.json"

CANVAS_W, CANVAS_H = 1728, 2304
MARGIN = 56          # margem transparente de cada PNG (>= 48 px para o artista pintar)
DARK_LUM = 45.0      # luminância até a qual um pixel é traço/contorno
LINE_W = 13.0        # espessura do contorno da arte, em px nativos
BLEED = 16           # alcance do bleed de cor para dentro do transparente

# ─────────────────────────── Anatomia medida na pose idle (px do canvas) ───────────────────────────

JOINTS = {
    "shoulder_r": (652, 1122), "elbow_r": (580, 1312), "wrist_r": (547, 1497),
    "shoulder_l": (1062, 1115), "elbow_l": (1102, 1302), "wrist_l": (1163, 1509),
    "hip_r": (763, 1610), "knee_r": (742, 1800), "ankle_r": (722, 1958),
    "hip_l": (985, 1610), "knee_l": (980, 1800), "ankle_l": (978, 1955),
    "root": (874, 1600), "waist": (872, 1505), "neck": (896, 1060),
    "hat": (862, 480), "backpack": (668, 1045),
}
RADIUS = {
    # cotovelos e punhos: meia largura externa real do membro na junta (o disco não passa da silhueta)
    "elbow_r": 60.0, "wrist_r": 52.0, "elbow_l": 52.0, "wrist_l": 50.5,
    "knee_r": 61, "knee_l": 61, "ankle_r": 60, "ankle_l": 60, "hip_r": 107, "hip_l": 101,
}
# Meio disco sem traço da peça filha: cabe dentro do traço da peça pai (não cobre barra de manga nem contorno).
CAP_RADIUS = {"elbow_r": 44.0, "wrist_r": 41.0, "elbow_l": 30.0, "wrist_l": 40.0}
JOINT_LINE_W = 10.5  # traço do semicírculo das juntas, medido nos braços

# Sementes (um ponto dentro de cada região de cor delimitada por contorno) da pose idle.
SEEDS = {
    "head": [(900, 780), (640, 660), (995, 532), (1150, 511), (821, 574), (520, 530)],
    "backpack": [(660, 963), (545, 1011), (524, 1036), (717, 983), (497, 1200), (468, 1366), (409, 1430),
                 (395, 1279), (632, 1466), (620, 992), (594, 1086)],
    "torso": [(755, 1116), (709, 1319), (751, 1261), (812, 1321), (782, 1430), (1060, 1124), (1040, 1318),
              (949, 1290), (678, 1270), (905, 1448)],
    "arm_r_up": [(650, 1172)],
    "arm_r_lo": [(557, 1487)],
    "arm_l_up": [(1117, 1201)],
    "arm_l_lo": [(1157, 1492), (1162, 1671)],
    "short_r": [(787, 1628), (723, 1546)],
    "short_l": [(993, 1633), (938, 1546), (905, 1675), (1057, 1529), (1053, 1560), (1079, 1629)],
    "cuff_r": [(747, 1762)],
    "cuff_l": [(986, 1756)],
    "shin_r": [(734, 1860), (730, 1945)],
    "shin_l": [(978, 1852), (969, 1941)],
    "boot_r": [(686, 1982), (765, 2006), (657, 2096), (679, 2015), (667, 2033), (649, 2053), (773, 2072),
               (646, 2169), (633, 1973), (702, 2033), (685, 2052)],
    "boot_l": [(1026, 1971), (941, 1996), (1054, 2071), (1035, 2001), (1055, 2018), (1082, 2035), (1107, 2143),
               (1030, 2017), (1056, 2033)],
}
# Quem leva o contorno compartilhado: da frente para o fundo, como desenhado na pose idle.
CLAIM_ORDER = ["arm_r_up", "arm_r_lo", "head", "torso", "neck", "short_r", "short_l", "cuff_r", "cuff_l",
               "boot_r", "boot_l", "shin_r", "shin_l", "backpack", "arm_l_up", "arm_l_lo"]
GROW = {"head": 18}

# Borda inferior do traço da aba (onde o contorno se funde com o cabelo), mecha direita e orelha.
HAT_POLY = [
    (250, 775), (250, 90), (1500, 90), (1500, 560), (1265, 593), (1212, 612), (1216, 598), (1219, 580),
    (1216, 545), (1240, 543), (1248, 540), (1252, 530), (1243, 503), (1230, 475), (1207, 453), (1200, 454),
    (1180, 455), (1140, 457), (1100, 461), (1080, 464), (1040, 469), (1000, 473), (940, 488), (900, 498),
    (850, 511), (820, 522), (780, 536), (740, 548), (700, 562), (680, 570), (640, 588), (600, 604),
    (560, 622), (525, 636), (517, 645), (519, 660), (522, 680), (527, 700), (530, 707), (515, 712),
    (500, 725), (492, 740), (487, 760), (485, 780), (486, 800), (487, 812), (460, 818), (380, 830), (250, 800),
]
# Borda inferior do traço do queixo: o traço inteiro fica com a cabeça (ela está na frente do pescoço).
CHIN_LINE = [(780, 992), (800, 998), (830, 1006), (855, 1015), (870, 1022), (900, 1031), (950, 1034), (977, 1033),
             (995, 1028)]
NECK_POLY = [(826, 996), (856, 1009), (900, 1027), (950, 1030), (992, 1026), (992, 1075), (960, 1100),
             (922, 1108), (878, 1095), (842, 1062), (830, 1032)]
# Fresta do colete entre a manga direita e a alça: o contorno da manga é aberto ali.
VEST_GAP_POLY = [(703, 1234), (697, 1250), (680, 1300), (667, 1308), (667, 1326), (692, 1326), (714, 1286),
                 (722, 1244), (716, 1232)]
# À direita da manga direita só há traço da alça e da mochila: sai do braço e vai para o tronco.
SLEEVE_R_CUT = [(742, 1222), (770, 1222), (770, 1360), (636, 1360), (636, 1340), (642, 1326), (652, 1309),
                (669, 1309), (678, 1305), (684, 1295), (693, 1268), (702, 1248), (712, 1230), (722, 1224)]
# Linha de corte entre o quadril (acima) e as coxas (abaixo); passa por cima da abertura entre as pernas.
THIGH_LINE = [(560, 1596), (720, 1600), (858, 1619), (874, 1616), (890, 1612), (910, 1608), (940, 1602),
              (975, 1598), (1140, 1596)]
# Pele do lado esquerdo do pescoço que o crescimento entregaria ao colete, e ponta do traço do queixo que
# sobraria no topo da alça (vai para a cabeça).
NECK_SLIVER_POLY = [(818, 1004), (840, 1008), (840, 1062), (832, 1062), (824, 1040), (818, 1032)]
JAW_TIP_POLY = [(746, 966), (824, 992), (834, 1006), (824, 1010), (808, 1009), (794, 1006), (778, 1001), (762, 995),
                (746, 986)]
HEM_SKIN_POLY = [(704, 1196), (729, 1196), (726, 1238), (714, 1248), (698, 1258), (692, 1250), (704, 1232)]
STRAP_SPUR_POLY = [(1095, 1086), (1112, 1086), (1112, 1116), (1098, 1116), (1097, 1100)]
EAR_SPUR_POLY = [(620, 900), (650, 900), (650, 919), (645, 916), (636, 917), (620, 917)]
CROTCH_POLY = [(886, 1590), (1140, 1590), (1140, 1668), (886, 1668)]

# Ordem de desenho do rig (0 = fundo). A cabeça (outro extrator) entra em z=200.
PIECES = {
    "arm_l_upper": {"z": 10, "parent": "torso_vest", "pivot": "shoulder_l"},
    "arm_l_fore": {"z": 20, "parent": "arm_l_upper", "pivot": "elbow_l"},
    "hand_l": {"z": 30, "parent": "arm_l_fore", "pivot": "wrist_l"},
    "backpack": {"z": 40, "parent": "torso_vest", "pivot": "backpack"},
    "leg_l_shin": {"z": 50, "parent": "leg_l_thigh", "pivot": "knee_l"},
    "boot_l": {"z": 60, "parent": "leg_l_shin", "pivot": "ankle_l"},
    "leg_r_shin": {"z": 70, "parent": "leg_r_thigh", "pivot": "knee_r"},
    "boot_r": {"z": 80, "parent": "leg_r_shin", "pivot": "ankle_r"},
    "hips_shorts": {"z": 90, "parent": "root", "pivot": "root"},
    "leg_l_thigh": {"z": 100, "parent": "hips_shorts", "pivot": "hip_l"},
    "leg_r_thigh": {"z": 110, "parent": "hips_shorts", "pivot": "hip_r"},
    "neck": {"z": 120, "parent": "torso_vest", "pivot": "neck"},
    "torso_vest": {"z": 130, "parent": "hips_shorts", "pivot": "waist"},
    "hat_straw": {"z": 210, "parent": "head", "pivot": "hat"},
    "arm_r_upper": {"z": 220, "parent": "torso_vest", "pivot": "shoulder_r"},
    "arm_r_fore": {"z": 230, "parent": "arm_r_upper", "pivot": "elbow_r"},
    "hand_r": {"z": 240, "parent": "arm_r_fore", "pivot": "wrist_r"},
}
HEAD_Z = 200

RETOUCH = {
    "hat_straw": "Chapéu inteiro e limpo. Há um recuo na aba onde a mecha de cabelo da direita passa por cima: "
                 "conferir esse canto quando o chapéu balançar.",
    "backpack": "O lado escondido atrás do braço e da alça foi preenchido com cor chapada (o resto veio das "
                "poses map, speaking e learn_explain): pintar textura e costura e conferir o contorno da direita. "
                "A ponta do rolo sob o queixo também é provisória. Há tracinhos escuros soltos no preenchimento e a "
                "borda de baixo está um pouco serrilhada.",
    "torso_vest": "A cava sob a manga direita foi pintada chapada: pintar o sombreado e a costura. Falta uns 20 px "
                  "de ombro e gola por baixo do queixo (pintar, senão aparece fresta quando a cabeça inclina).",
    "hips_shorts": "Só a faixa entre colete e coxas é original; o resto é preenchimento: repintar cós, tecido, "
                   "costuras e o traço do cavalo.",
    "leg_r_thigh": "O topo arredondado (encaixe no quadril) é preenchimento: repintar o tubo do short e suavizar "
                   "o degrau pequeno no alto, do lado de dentro.",
    "leg_l_thigh": "O topo arredondado (encaixe no quadril) é preenchimento: repintar o tubo do short e suavizar "
                   "o degrau pequeno no cavalo.",
    "leg_r_shin": "Joelho (topo arredondado) e parte baixa da meia são sintéticos: conferir o sombreado e a "
                  "emenda fina onde ficava o contorno da bota.",
    "leg_l_shin": "Joelho (topo arredondado) e parte baixa da meia são sintéticos: conferir o sombreado e a "
                  "emenda fina onde ficava o contorno da bota.",
    "boot_r": "",
    "boot_l": "",
    "arm_r_upper": "O disco do cotovelo é sintético (três tons chapados): conferir a emenda do sombreado com o "
                   "braço original.",
    "arm_r_fore": "O meio disco do cotovelo e o disco do punho são sintéticos: conferir o sombreado nas emendas.",
    "hand_r": "",
    "arm_l_upper": "Quase toda escondida atrás do tronco: refeita em cel a partir da manga da pose speaking. "
                   "Pintar as dobras, apagar a emenda vertical entre a manga original e a parte refeita e a "
                   "pontinha de traço no alto.",
    "arm_l_fore": "O lado de dentro é sintético (fica atrás do colete): o trecho original tem borda recortada e "
                  "a sombra do colete; uniformizar o sombreado.",
    "hand_l": "",
    "neck": "Peça quase toda inventada (só a faixa entre queixo e gola é original): conferir o sombreado.",
}
FILL_POSES = {"backpack": ["learn_explain", "speaking", "map"], "arm_l_upper": ["speaking"]}
# Retângulos extras das poses de clonagem, salvos como recorte bruto para o artista.
FILL_RAW_RECTS = {("backpack", "learn_explain"): (330, 900, 830, 1620), ("backpack", "speaking"): (330, 900, 830, 1620),
                  ("backpack", "map"): (330, 900, 830, 1620), ("arm_l_upper", "speaking"): (1000, 1000, 1300, 1400)}

# Poses alinhadas pixel a pixel com a idle (mesmo tronco e mochila), com o braço direito em outra posição:
# revelam a mochila escondida pelo braço. (pose, sementes da mochila, sementes do que está na frente dela)
BACKPACK_SOURCES = [
    ("learn_explain", [(484, 1209), (481, 1350), (562, 1450), (416, 1247)],
     [(611, 1362), (644, 1192), (763, 1161), (731, 1299), (747, 1264), (787, 1326), (807, 1263), (814, 1207),
      (724, 1546)]),
    ("speaking", [(521, 1474), (476, 1214), (486, 1279), (471, 1349), (416, 1247)],
     [(594, 1321), (645, 1146), (753, 1051), (734, 1324), (801, 1324), (797, 1457), (724, 1546), (799, 1568)]),
    ("map", [(488, 1207), (416, 1248)],
     [(659, 1338), (658, 1162), (771, 1188), (724, 1275), (750, 1262), (802, 1400), (812, 1238), (817, 1092),
      (724, 1546), (799, 1568), (700, 1400)]),
]
# Manga esquerda: a pose speaking mostra a mesma manga quase inteira. Transformação ajustada (busca exaustiva)
# para coincidir com o pedaço de manga visível na idle: rotação horária, escala e deslocamento.
SPEAKING_SLEEVE_SEEDS = [(1141, 1182)]
SPEAKING_FRONT_SEEDS = [(1059, 1098), (1022, 1158), (1049, 1250), (1043, 1196), (1077, 1432)]
SPEAKING_SLEEVE_FIT = {"pivot": (1210.0, 1180.0), "angle": -16.0, "scale": 0.93, "shift": (-36.0, 48.0)}
# Silhueta limpa da manga esquerda: borda direita e barra seguem o contorno visível na idle; o resto (ombro e
# lado interno, atrás da alça) é estimado.
SLEEVE_L_SHAPE = [(1096, 1098), (1110, 1122), (1122, 1144), (1135, 1168), (1147, 1188), (1157, 1204), (1162, 1214),
                  (1161, 1223), (1155, 1233), (1147, 1242), (1138, 1250), (1128, 1256), (1118, 1262), (1108, 1267),
                  (1098, 1272), (1080, 1277), (1062, 1276), (1047, 1265), (1034, 1240), (1025, 1205), (1019, 1165),
                  (1019, 1125), (1026, 1095), (1040, 1076), (1056, 1067), (1073, 1068), (1086, 1080)]
# Janelas (x0, y0, x1, y1) de onde saem as três faixas de cor da meia: base, sombra esquerda e direita.
SOCK_WINDOWS = {
    "r": [(735, 1955, 755, 1966), (672, 1944, 684, 1948), (765, 1960, 772, 1975)],
    "l": [(957, 1958, 977, 1970), (930, 1958, 940, 1970), (1027, 1918, 1032, 1923)],
}


# ─────────────────────────── Utilitários ───────────────────────────

YY, XX = np.mgrid[0:CANVAS_H, 0:CANVAS_W].astype(np.float32)


def load_pose(pose: str) -> np.ndarray:
    """RGBA nativo da pose, sem o ruído de alfa do recorte (não altera o arquivo)."""
    path = POSES_DIR / f"chr_lucas_{pose}.png"
    if not path.exists():
        raise SystemExit(f"Original ausente: {path.relative_to(REPO_ROOT).as_posix()}")
    rgba = np.array(Image.open(path).convert("RGBA"))
    alpha = rgba[:, :, 3]
    alpha[alpha < 8] = 0
    labels, count = ndimage.label(alpha > 0)
    if count > 1:
        areas = np.bincount(labels.ravel())
        specks = np.flatnonzero(areas < 400)
        alpha[np.isin(labels, specks[specks > 0])] = 0
    rgba[alpha == 0, :3] = 0
    return rgba


def luminance(rgb: np.ndarray) -> np.ndarray:
    return rgb[..., :3].astype(np.float32) @ np.array([0.299, 0.587, 0.114], np.float32)


def outline_regions(rgba: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    solid = rgba[:, :, 3] > 127
    dark = solid & (luminance(rgba) <= DARK_LUM)
    labels, _ = ndimage.label(solid & ~dark)
    return labels, dark


def regions_at(labels: np.ndarray, seeds: list[tuple[int, int]]) -> np.ndarray:
    ids = set()
    for x, y in seeds:
        rid = int(labels[y, x])
        if rid == 0:
            raise SystemExit(f"Semente ({x},{y}) caiu no contorno ou no fundo.")
        ids.add(rid)
    return np.isin(labels, list(ids))


def ellipse(size: int) -> np.ndarray:
    return cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (size, size))


def dilate(mask: np.ndarray, px: int) -> np.ndarray:
    return cv2.dilate(mask.astype(np.uint8), ellipse(2 * px + 1)) > 0


def erode(mask: np.ndarray, px: int) -> np.ndarray:
    return cv2.erode(mask.astype(np.uint8), ellipse(2 * px + 1)) > 0


def grow_into(mask: np.ndarray, allowed: np.ndarray, px: int) -> np.ndarray:
    """Dilatação geodésica: cresce só por cima de pixels permitidos (o traço)."""
    cur = mask.astype(np.uint8)
    lim = (allowed | mask).astype(np.uint8)
    for _ in range(px):
        cur = cv2.dilate(cur, ellipse(3)) & lim
    return cur > 0


def poly(points: list[tuple[float, float]]) -> np.ndarray:
    img = Image.new("L", (CANVAS_W, CANVAS_H), 0)
    ImageDraw.Draw(img).polygon([(float(x), float(y)) for x, y in points], fill=255)
    return np.array(img) > 127


def poly_aa(points: list[tuple[float, float]]) -> np.ndarray:
    """Cobertura 0..1 com antialias (4x supersampling)."""
    img = Image.new("L", (CANVAS_W * 4, CANVAS_H * 4), 0)
    ImageDraw.Draw(img).polygon([(x * 4.0, y * 4.0) for x, y in points], fill=255)
    return cv2.resize(np.array(img), (CANVAS_W, CANVAS_H), interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0


def disc_aa(center: tuple[float, float], radius: float) -> np.ndarray:
    return np.clip(radius + 0.5 - np.hypot(XX - center[0], YY - center[1]), 0.0, 1.0)


def capsule_aa(a: tuple[float, float], b: tuple[float, float], radius: float) -> np.ndarray:
    ux, uy = b[0] - a[0], b[1] - a[1]
    t = np.clip(((XX - a[0]) * ux + (YY - a[1]) * uy) / max(ux * ux + uy * uy, 1.0), 0.0, 1.0)
    return np.clip(radius + 0.5 - np.hypot(XX - a[0] - ux * t, YY - a[1] - uy * t), 0.0, 1.0)


def spread_tones(rgb: np.ndarray, known: np.ndarray, sigma: float) -> np.ndarray:
    """Cor lisa que continua os tons de `known` para fora dele (média ponderada com desfoque largo)."""
    source = rgb[..., :3].astype(np.float32)
    weight = cv2.GaussianBlur(known.astype(np.float32), (0, 0), sigma)
    colors = cv2.GaussianBlur(source * known[:, :, None], (0, 0), sigma) / np.maximum(weight, 1e-6)[:, :, None]
    colors[weight < 1e-3] = np.median(source[known], axis=0)
    return colors


def pose_region(pose_rgba: np.ndarray, seeds: list[tuple[int, int]], front_seeds: list[tuple[int, int]],
                clearance: int = 3) -> np.ndarray:
    """Máscara de uma parte em outra pose: o que está na frente leva primeiro o contorno compartilhado."""
    labels, dark = outline_regions(pose_rgba)
    front = grow_into(regions_at(labels, front_seeds), dark, 15)
    core = regions_at(labels, seeds) & ~front
    grown = grow_into(core, dark & ~front, 15)
    part = (cv2.morphologyEx(grown.astype(np.uint8), cv2.MORPH_OPEN, ellipse(15)) > 0) | core
    part &= ~dilate(front, clearance)  # sem a franja antialias do que está na frente
    # antialias da silhueta externa (alfa parcial)
    edge = dilate(part, 2) & ~front & (pose_rgba[:, :, 3] > 0) & (pose_rgba[:, :, 3] <= 127)
    return part | edge


def beyond(point: tuple[float, float], toward: tuple[float, float]) -> np.ndarray:
    """Semiplano a partir de `point` no sentido de `toward`."""
    dx, dy = toward[0] - point[0], toward[1] - point[1]
    return (XX - point[0]) * dx + (YY - point[1]) * dy >= 0


def over(bottom: np.ndarray, top: np.ndarray) -> np.ndarray:
    """Composição alfa (RGBA float 0..255, alfa reto)."""
    ta = top[:, :, 3:4] / 255.0
    ba = bottom[:, :, 3:4] / 255.0
    oa = ta + ba * (1.0 - ta)
    rgb = (top[:, :, :3] * ta + bottom[:, :, :3] * ba * (1.0 - ta)) / np.maximum(oa, 1e-6)
    return np.concatenate([rgb, oa * 255.0], axis=2)


def layer(rgb: np.ndarray, alpha01: np.ndarray) -> np.ndarray:
    out = np.zeros((CANVAS_H, CANVAS_W, 4), np.float32)
    on = alpha01 > 0
    out[on, :3] = rgb[on]
    out[:, :, 3] = alpha01 * 255.0
    return out


def inpaint_from(rgb: np.ndarray, known: np.ndarray, target: np.ndarray, smooth: float = 2.0) -> np.ndarray:
    """Cores para `target` propagadas a partir de `known` (preenchimento liso, sem traço)."""
    out = rgb[..., :3].astype(np.uint8).copy()
    ys, xs = np.nonzero(target | known)
    if len(xs) == 0 or not target.any():
        return out
    x0, x1 = max(int(xs.min()) - 8, 0), min(int(xs.max()) + 9, CANVAS_W)
    y0, y1 = max(int(ys.min()) - 8, 0), min(int(ys.max()) + 9, CANVAS_H)
    crop = out[y0:y1, x0:x1]
    unknown = (~known[y0:y1, x0:x1]).astype(np.uint8)
    filled = cv2.inpaint(cv2.cvtColor(crop, cv2.COLOR_RGB2BGR), unknown, 7, cv2.INPAINT_TELEA)
    filled = cv2.cvtColor(filled, cv2.COLOR_BGR2RGB)
    if smooth > 0:
        filled = cv2.GaussianBlur(filled, (0, 0), smooth)
    sel = target[y0:y1, x0:x1] & ~known[y0:y1, x0:x1]
    crop[sel] = filled[sel]
    out[y0:y1, x0:x1] = crop
    return out


def paint_shape(src: np.ndarray, shape: np.ndarray, fill_known: np.ndarray, visible: np.ndarray,
                line_rgb: np.ndarray, line_w: float = LINE_W) -> np.ndarray:
    """Forma sintética: preenchimento por inpaint + contorno na borda externa de (forma ∪ visível)."""
    hard = shape > 0.5
    union = hard | visible
    rgb = inpaint_from(src, fill_known, shape > 0).astype(np.float32)
    inside = ndimage.distance_transform_edt(union)
    k = np.clip(line_w + 0.5 - inside, 0.0, 1.0)[:, :, None]
    rgb = rgb * (1.0 - k) + line_rgb * k
    return layer(rgb, shape)


def cel_limb(a: tuple[float, float], b: tuple[float, float], ra: float, rb: float,
             tones: tuple[np.ndarray, np.ndarray, np.ndarray], line_rgb: np.ndarray,
             outline: bool = True, line_w: float = 10.5) -> np.ndarray:
    """Membro limpo a→b (pontas redondas) em três faixas de cel: sombra, base e brilho.

    A luz vem da direita da tela, como na arte: a sombra fica no lado esquerdo do membro e o brilho no
    direito. Sem textura nem costura de clonagem: é a base que o artista repinta.
    """
    shadow, base, light = tones
    ax, ay = a
    ux, uy = b[0] - ax, b[1] - ay
    length = float(np.hypot(ux, uy))
    ux, uy = (ux / length, uy / length) if length > 0.5 else (0.29, 0.957)
    t = np.clip(((XX - ax) * ux + (YY - ay) * uy) / max(length, 1.0), 0.0, 1.0)
    radius = ra + (rb - ra) * t
    sd = np.hypot(XX - ax - ux * length * t, YY - ay - uy * length * t) - radius
    lateral = ((XX - ax) * uy - (YY - ay) * ux) / radius          # -1 = borda esquerda, +1 = borda direita
    rgb = np.zeros((CANVAS_H, CANVAS_W, 3), np.float32) + base
    for color, weight in ((shadow, np.clip((-0.28 - lateral) * radius / 2.0 + 0.5, 0.0, 1.0)),
                          (light, np.clip((lateral - 0.60) * radius / 2.0 + 0.5, 0.0, 1.0))):
        rgb += (color - rgb) * weight[:, :, None]
    if outline:
        k = np.clip(sd + line_w + 0.5, 0.0, 1.0)[:, :, None]
        rgb = rgb * (1.0 - k) + line_rgb * k
    return layer(rgb, np.clip(0.5 - sd, 0.0, 1.0))


def limb_capsule(src: np.ndarray, a: tuple[float, float], b: tuple[float, float], ra: float, rb: float,
                 sample_from: tuple[float, float], sample_r: float, line_rgb: np.ndarray,
                 outline: bool = True) -> np.ndarray:
    """Cápsula a→b (semicírculos nas duas pontas) pintada com a seção transversal real do membro.

    A seção é amostrada em `sample_from` (ponto do eixo onde os dois lados são pele/tecido limpos) e
    "girada" em torno das pontas, o que mantém o sombreado cel no semicírculo.
    """
    ax, ay = a
    ux, uy = b[0] - ax, b[1] - ay
    length = float(np.hypot(ux, uy)) or 1.0
    ux, uy = ux / length, uy / length
    vx, vy = -uy, ux
    t = np.clip(((XX - ax) * ux + (YY - ay) * uy) / length, 0.0, 1.0)
    cx, cy = ax + ux * length * t, ay + uy * length * t
    radius = ra + (rb - ra) * t
    dist = np.hypot(XX - cx, YY - cy)
    sd = dist - radius
    side = (XX - cx) * vx + (YY - cy) * vy
    frac = np.clip(dist / radius, 0.0, 1.0)
    inner = max(sample_r - LINE_W - 2.0, 4.0)
    rgb_src = src[:, :, :3].astype(np.float32)

    def profile(sign: float) -> np.ndarray:
        off = np.clip(frac * sample_r, 0.0, inner) * sign
        mx = (sample_from[0] + vx * off).astype(np.float32)
        my = (sample_from[1] + vy * off).astype(np.float32)
        return cv2.remap(rgb_src, mx, my, cv2.INTER_LINEAR)

    w = (0.5 + 0.5 * np.tanh(side / 9.0))[:, :, None]
    rgb = profile(1.0) * w + profile(-1.0) * (1.0 - w)
    if outline:
        k = np.clip(sd + LINE_W + 0.5, 0.0, 1.0)[:, :, None]
        rgb = rgb * (1.0 - k) + line_rgb * k
    return layer(rgb, np.clip(0.5 - sd, 0.0, 1.0))


# ─────────────────────────── Partição da pose idle ───────────────────────────

def partition_idle(idle: np.ndarray) -> dict[str, np.ndarray]:
    """Máscaras disjuntas do que se vê de cada parte na pose idle (cobrem todo pixel com alfa)."""
    labels, dark = outline_regions(idle)
    alpha = idle[:, :, 3]
    seeds = {name: regions_at(labels, pts) for name, pts in SEEDS.items()}
    face = seeds["head"]
    below_chin = poly(CHIN_LINE + [(CHIN_LINE[-1][0], 1150), (CHIN_LINE[0][0], 1150)])
    seeds["neck"] = face & below_chin
    seeds["head"] = face & ~below_chin

    masks = {"hat": poly(HAT_POLY) & (alpha > 0)}
    claimed = masks["hat"].copy()
    for name in CLAIM_ORDER:
        core = seeds[name] & ~claimed
        grown = grow_into(core, dark & ~claimed, GROW.get(name, 15))
        # a abertura remove "espinhos": pedaços de traço de peças vizinhas arrastados pelo crescimento
        grown = (cv2.morphologyEx(grown.astype(np.uint8), cv2.MORPH_OPEN, ellipse(15)) > 0) | core
        masks[name] = grown
        claimed |= grown
    # Traços laterais do pescoço (abaixo do contorno do queixo) pertencem ao pescoço, não à cabeça.
    side = masks["head"] & below_chin
    masks["head"] &= ~side
    masks["neck"] |= side
    stray = masks["neck"] & ~poly(NECK_POLY)
    masks["neck"] &= ~stray
    masks["torso"] |= stray
    gap = masks["arm_r_up"] & poly(VEST_GAP_POLY) & (luminance(idle) > DARK_LUM)
    masks["arm_r_up"] &= ~gap
    masks["torso"] |= gap
    # traço do contorno da fresta que ficou solto da manga passa para o colete
    sleeve_core = regions_at(labels, SEEDS["arm_r_up"]) & ~poly(VEST_GAP_POLY)
    loose = masks["arm_r_up"] & ~dilate(sleeve_core, 16)
    masks["arm_r_up"] &= ~loose
    masks["torso"] |= loose
    # restos salmão da barra da manga na fresta do colete voltam para a manga (o verde fica no colete)
    reddish = idle[:, :, 0].astype(np.int16) - idle[:, :, 1] > 18
    hem = masks["torso"] & poly(HEM_SKIN_POLY) & reddish & (luminance(idle) > DARK_LUM)
    masks["torso"] &= ~hem
    masks["arm_r_up"] |= hem
    # bifurcação do traço da manga esquerda com o da alça: a ponta que sobra é da manga
    spur = masks["torso"] & poly(STRAP_SPUR_POLY)
    masks["torso"] &= ~spur
    masks["arm_l_up"] |= spur
    sliver = masks["torso"] & poly(NECK_SLIVER_POLY) & (luminance(idle) > 75)
    masks["torso"] &= ~sliver
    masks["neck"] |= sliver
    # ponta do traço do queixo que sobra no topo da alça
    tip = masks["torso"] & poly(JAW_TIP_POLY)
    masks["torso"] &= ~tip
    masks["head"] |= tip
    # ponta do traço da orelha que sobra acima do rolo do cobertor (a cabeça a cobre em repouso)
    ear = masks["backpack"] & poly(EAR_SPUR_POLY)
    masks["backpack"] &= ~ear
    masks["head"] |= ear

    names = list(masks)
    ids = np.full((CANVAS_H, CANVAS_W), -1, np.int16)
    for i, name in enumerate(names):
        ids[masks[name]] = i
    # Miudezas sem semente (botões, zíper, brilhos): vão para a parte que mais as envolve.
    small, count = ndimage.label((alpha > 127) & (ids < 0) & ~dark)
    for j, sl in enumerate(ndimage.find_objects(small), start=1):
        if sl is None:
            continue
        y0, y1 = max(sl[0].start - 20, 0), min(sl[0].stop + 20, CANVAS_H)
        x0, x1 = max(sl[1].start - 20, 0), min(sl[1].stop + 20, CANVAS_W)
        blob = small[y0:y1, x0:x1] == j
        ring = dilate(blob, 16) & ~blob
        votes = ids[y0:y1, x0:x1][ring]
        votes = votes[votes >= 0]
        if len(votes):
            ids[y0:y1, x0:x1][blob] = np.bincount(votes).argmax()
    rest = (alpha > 0) & (ids < 0)
    _, (iy, ix) = ndimage.distance_transform_edt(ids < 0, return_indices=True)
    ids[rest] = ids[iy[rest], ix[rest]]
    # o cabelo é escuro como o traço: sem isto a mecha sob a aba iria para o chapéu por proximidade
    ids[(ids == names.index("hat")) & ~poly(HAT_POLY)] = names.index("head")
    return {name: ids == i for i, name in enumerate(names)}


def split_into_pieces(m: dict[str, np.ndarray]) -> dict[str, np.ndarray]:
    """Cortes retos nas juntas (punho, cotovelo, quadril) sobre a partição."""
    j = JOINTS
    pieces: dict[str, np.ndarray] = {"hat_straw": m["hat"], "backpack": m["backpack"], "torso_vest": m["torso"],
                                     "neck": m["neck"], "boot_r": m["boot_r"], "boot_l": m["boot_l"],
                                     "leg_r_shin": m["shin_r"], "leg_l_shin": m["shin_l"]}
    for s in ("r", "l"):
        lower = m[f"arm_{s}_lo"]
        past_elbow = beyond(j[f"elbow_{s}"], j[f"wrist_{s}"])
        # o corte do punho é perpendicular ao eixo do antebraço
        ex, ey = j[f"elbow_{s}"]
        wx, wy = j[f"wrist_{s}"]
        past_wrist = beyond((wx, wy), (2 * wx - ex, 2 * wy - ey))
        pieces[f"arm_{s}_upper"] = m[f"arm_{s}_up"] | (lower & ~past_elbow)
        pieces[f"arm_{s}_fore"] = lower & past_elbow & ~past_wrist
        pieces[f"hand_{s}"] = lower & past_wrist
    cut = poly(SLEEVE_R_CUT)
    for name in ("arm_r_upper", "arm_r_fore"):
        pieces["torso_vest"] = pieces["torso_vest"] | (pieces[name] & cut)
        pieces[name] = pieces[name] & ~cut
    right = m["short_r"] | m["cuff_r"]
    left = m["short_l"] | m["cuff_l"]
    # o traço do cavalo segue para a direita: todo ele pertence à coxa esquerda
    crotch = poly(CROTCH_POLY) & right
    right, left = right & ~crotch, left | crotch
    below = poly(THIGH_LINE + [(THIGH_LINE[-1][0], 2000), (THIGH_LINE[0][0], 2000)])
    pieces["leg_r_thigh"] = right & below
    pieces["leg_l_thigh"] = left & below
    pieces["hips_shorts"] = (right | left) & ~below
    return pieces


# ─────────────────────────── Camadas de cada peça ───────────────────────────

class Builder:
    def __init__(self) -> None:
        self.idle = load_pose("pose_idle")
        self.parts = partition_idle(self.idle)
        self.vis = split_into_pieces(self.parts)
        self.head = self.parts["head"]
        self.lum = luminance(self.idle)
        rim = (self.lum <= DARK_LUM) & (self.idle[:, :, 3] > 200) & dilate(self.idle[:, :, 3] == 0, 8)
        self.line_rgb = np.median(self.idle[rim][:, :3], axis=0).astype(np.float32)

    # ── juntas do braço: semicírculo com traço na peça pai, meio disco só de preenchimento na filha ──

    def joint_frame(self, joint: str) -> tuple[tuple[float, float], tuple[float, float], np.ndarray]:
        """Pivô, direção unitária para a ponta do membro e distância de cada pixel ao longo dela."""
        side = joint[-1]
        (ex, ey), (wx, wy) = JOINTS[f"elbow_{side}"], JOINTS[f"wrist_{side}"]
        length = float(np.hypot(wx - ex, wy - ey))
        ux, uy = (wx - ex) / length, (wy - ey) / length
        px, py = JOINTS[joint]
        return (px, py), (ux, uy), (XX - px) * ux + (YY - py) * uy

    def arm_tones(self, side: str, t: float, radius: float) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
        """Sombra, base e brilho da pele, tirados do antebraço visível na altura `t` (cotovelo 0, punho 1)."""
        (ex, ey), (wx, wy) = JOINTS[f"elbow_{side}"], JOINTS[f"wrist_{side}"]
        length = float(np.hypot(wx - ex, wy - ey))
        cx, cy = self.along(f"elbow_{side}", f"wrist_{side}", t)
        tones = []
        for offset in (-0.52 * radius, 0.24 * radius, 0.80 * radius - 5.0):  # deslocamento para a direita
            x = int(round(cx + offset * (wy - ey) / length))
            y = int(round(cy - offset * (wx - ex) / length))
            tones.append(np.median(self.idle[y - 2:y + 3, x - 2:x + 3, :3].reshape(-1, 3), axis=0).astype(np.float32))
        return tones[0], tones[1], tones[2]

    def joint_cel(self, joint: str, radius: float, outline: bool) -> np.ndarray:
        """Disco em três faixas de cel, com a sombra e o brilho orientados pelo eixo do antebraço."""
        p, (ux, uy), _ = self.joint_frame(joint)
        if joint.endswith("_l"):  # o lado interno do antebraço esquerdo só aparece perto do punho
            tones = self.arm_tones("l", 0.93, RADIUS["wrist_l"])
        else:
            tones = self.arm_tones("r", 0.20 if joint.startswith("elbow") else 0.85, RADIUS[joint])
        return cel_limb(p, (p[0] + ux * 0.6, p[1] + uy * 0.6), radius, radius, tones, self.line_rgb, outline=outline)

    def joint_disc(self, parent: str, joint: str) -> np.ndarray:
        """Semicírculo inteiro com contorno na ponta da peça pai: a peça filha gira dentro dele."""
        _, _, along = self.joint_frame(joint)
        disc = self.joint_cel(joint, RADIUS[joint], outline=True)
        disc[:, :, 3] *= (along >= -3.0) | self.vis[parent]
        return disc

    def joint_cap(self, parent: str, joint: str) -> np.ndarray:
        """Meio disco sem traço (lado do pai) da peça filha, com a própria pele da idle por cima."""
        _, _, along = self.joint_frame(joint)
        cap = self.joint_cel(joint, CAP_RADIUS[joint], outline=False)
        # onde a pele do pai aparece, o meio disco repete os próprios pixels: a montagem em repouso não muda
        skin = self.vis[parent] & (self.lum > 75) & (self.idle[:, :, 3] > 250)
        cap[skin, :3] = self.idle[skin, :3]
        cap[:, :, 3] *= along <= 2.0
        return cap

    # z efetivo de cada dono de pixel em repouso (cabeça = z do extrator de cabeças)
    def cover_above(self, name: str) -> np.ndarray:
        z = PIECES[name]["z"]
        out = np.zeros((CANVAS_H, CANVAS_W), bool)
        for other, info in PIECES.items():
            if info["z"] > z:
                out |= self.vis[other]
        if HEAD_Z > z:
            out |= self.head
        return out & (self.idle[:, :, 3] > 250)

    def fill_of(self, name: str, lum_min: float = 60.0) -> np.ndarray:
        """Pixels de preenchimento (sem traço nem antialias) da própria peça."""
        return erode(self.vis[name] & (self.lum > lum_min) & (self.idle[:, :, 3] > 250), 2)

    def visible_layer(self, name: str) -> np.ndarray:
        """Arte original da peça, com antialias nos cortes internos e sem sobra escura da peça vizinha."""
        mask = self.vis[name]
        alpha = self.idle[:, :, 3].astype(np.float32) / 255.0
        rgb = self.idle[:, :, :3].astype(np.float32).copy()
        above = self.cover_above(name)
        near_above = mask & dilate(above, 3) & (self.lum > DARK_LUM)
        clean = mask & ~dilate(above, 4) & (self.lum > DARK_LUM)
        if near_above.any() and clean.any():
            _, (iy, ix) = ndimage.distance_transform_edt(~clean, return_indices=True)
            dirty = near_above & ((self.lum < 100) | (self.lum[iy, ix] - self.lum > 30))
            rgb[dirty] = rgb[iy[dirty], ix[dirty]]
        # 1 px de antialias para fora do corte, sobre peças que ficam abaixo, com a cor da própria borda
        soft = np.clip((cv2.GaussianBlur(mask.astype(np.float32), (0, 0), 0.9) - 0.08) / 0.42, 0.0, 1.0)
        fringe = (soft > 0) & ~mask & ~above & (self.idle[:, :, 3] > 250)
        _, (iy, ix) = ndimage.distance_transform_edt(~mask, return_indices=True)
        rgb[fringe] = rgb[iy[fringe], ix[fringe]]
        out_alpha = np.where(mask, alpha, 0.0)
        out_alpha[fringe] = soft[fringe]
        return layer(rgb, out_alpha)

    def thigh_cap(self, name: str, pivot: str, toward: str, radius: float, lum_min: float) -> np.ndarray:
        """Topo redondo da coxa (lado do quadril), com os pixels do short que já estão ali."""
        p, q = JOINTS[pivot], JOINTS[toward]
        length = float(np.hypot(q[0] - p[0], q[1] - p[1]))
        ux, uy = (q[0] - p[0]) / length, (q[1] - p[1]) / length
        side = ~beyond((p[0] + ux * 8, p[1] + uy * 8), (p[0] + ux * 9, p[1] + uy * 9))  # 8 px de sobreposição
        disc = disc_aa(p, radius) * side
        parent = self.vis["hips_shorts"]
        solid = self.idle[:, :, 3] > 250
        # traços internos entram; só a borda da silhueta fica de fora
        parent_art = parent & solid & ~dilate(self.idle[:, :, 3] < 128, 10)
        hidden = self.cover_above(name)
        known = erode(parent & (self.lum > lum_min), 2)
        rgb = inpaint_from(self.idle[:, :, :3].copy(), known, (disc > 0) & hidden).astype(np.float32)
        cover = parent_art | self.vis[name] | hidden
        closed = (cv2.morphologyEx(cover.astype(np.uint8), cv2.MORPH_CLOSE, ellipse(11)) > 0) & solid
        cover |= closed & (self.lum > 0.0)
        return layer(rgb, disc * cover)

    def under(self, synth: np.ndarray, name: str, round_end: str | None = None) -> np.ndarray:
        """Restringe um preenchimento ao que está coberto em repouso (não muda a montagem).

        `round_end`: junta cujo semicírculo fica inteiro e antialiasado (cabe dentro da peça filha).
        """
        allow = self.cover_above(name) | self.vis[name]
        if round_end:
            _, _, along = self.joint_frame(round_end)
            px, py = JOINTS[round_end]
            allow |= (along >= -3.0) & (np.hypot(XX - px, YY - py) <= RADIUS[round_end] + 1.0)
        out = synth.copy()
        out[:, :, 3] *= allow
        return out

    def capsule(self, a: str, b: str, ra: float, rb: float, sample: tuple[float, float], sample_r: float) -> np.ndarray:
        return limb_capsule(self.idle, JOINTS[a], JOINTS[b], ra, rb, sample, sample_r, self.line_rgb)

    def along(self, a: str, b: str, t: float) -> tuple[float, float]:
        (ax, ay), (bx, by) = JOINTS[a], JOINTS[b]
        return (ax + (bx - ax) * t, ay + (by - ay) * t)

    # ── preenchimentos específicos ──

    def fill_backpack(self) -> np.ndarray:
        visible = self.vis["backpack"]
        cloned = np.zeros((CANVAS_H, CANVAS_W, 4), np.float32)
        for pose, seeds, front_seeds in BACKPACK_SOURCES:  # a última da lista fica por cima
            image = load_pose(pose)
            part = pose_region(image, seeds, front_seeds)
            cloned = over(cloned, layer(image[:, :, :3].astype(np.float32), (image[:, :, 3] / 255.0) * part))
        have = cloned[:, :, 3] > 127
        solid = cv2.morphologyEx(have.astype(np.uint8), cv2.MORPH_OPEN, ellipse(9)) > 0
        closed = cv2.morphologyEx(solid.astype(np.uint8), cv2.MORPH_CLOSE, ellipse(27)) > 0
        cloned[have & ~solid, 3] = 0
        slits = closed & ~solid & ~visible  # frestas estreitas entre recortes
        if slits.any():
            rgb = inpaint_from(np.clip(cloned[:, :, :3], 0, 255).astype(np.uint8), solid, slits, smooth=1.0)
            cloned[slits, :3] = rgb[slits]
            cloned[slits, 3] = 255
        have = solid | slits
        # o que nenhuma pose mostra (atrás da manga e da alça): silhueta estimada, pintada chapada em cel
        body = poly_aa([(600, 938), (660, 932), (708, 942), (748, 964), (774, 992), (776, 1022), (760, 1054),
                        (746, 1092), (744, 1140), (740, 1262), (726, 1380), (702, 1470), (676, 1534), (668, 1550),
                        (645, 1552), (615, 1550), (575, 1546), (540, 1540), (510, 1530), (488, 1518), (478, 1500),
                        (478, 1400), (490, 1240), (530, 1070), (562, 966)])
        # os recortes não passam da silhueta, e restos do traço do braço junto ao corte saem
        cloned[:, :, 3] *= dilate(body > 0.5, 3) | visible
        gap = erode(body > 0.5, 18) & ~have & ~visible
        near_gap = ndimage.distance_transform_edt(~gap) < 14.0
        cloned[near_gap & ~visible & (luminance(cloned) < 72), 3] = 0
        have = cloned[:, :, 3] > 127
        # continua os tons médios dos recortes para dentro do buraco
        source = self.idle[:, :, :3].astype(np.float32)
        source[have & ~visible] = cloned[have & ~visible, :3]
        tone = (have | visible) & (luminance(source) > 75) & (luminance(source) < 150) & (YY > 1100)
        colors = spread_tones(source, tone, 45.0)
        shade = np.clip((XX - (712 - 0.04 * (YY - 1100))) / 28.0 + 0.5, 0.0, 1.0)[:, :, None]  # sombra à direita
        colors += (colors * 0.82 - colors) * shade
        synth = paint_shape(colors.astype(np.uint8), body * ~visible, np.ones_like(visible), visible | have,
                            self.line_rgb)
        # a borda dos recortes clonados se dissolve no fundo chapado
        soft = np.clip((ndimage.distance_transform_edt(have | visible) - 1.0) / 14.0, 0.0, 1.0)
        inside = (synth[:, :, 3] >= 254) & (luminance(synth) > 60)
        cloned[inside, 3] *= soft[inside]
        # ponta do rolo de cobertor que continua por baixo do queixo (só aparece se a cabeça inclinar)
        roll = poly_aa([(648, 924), (672, 926), (702, 936), (738, 954), (770, 978), (788, 1000), (796, 1020),
                        (790, 1038), (772, 1048), (744, 1048), (712, 1036), (692, 1012), (670, 970)])
        cloth = np.median(self.idle[978:990, 712:728, :3].reshape(-1, 3), axis=0).astype(np.float32)
        flat = np.zeros((CANVAS_H, CANVAS_W, 3), np.float32) + cloth
        flat += (flat * 0.84 - flat) * np.clip((YY - 1008.0) / 2.0 + 0.5, 0.0, 1.0)[:, :, None]
        end = paint_shape(flat.astype(np.uint8), roll, np.ones_like(visible), np.zeros_like(visible),
                          self.line_rgb, line_w=12.0)
        out = over(over(synth, end), cloned)
        # contorno de baixo do rolo, que o recorte das poses deixa fino e serrilhado
        edge = np.maximum(capsule_aa((600, 1091), (624, 1067), 4.5), capsule_aa((624, 1067), (646, 1042), 4.5))
        out = over(out, layer(np.zeros((CANVAS_H, CANVAS_W, 3), np.float32) + self.line_rgb, edge * ~visible))
        return self.under(out, "backpack")

    def fill_torso(self) -> np.ndarray:
        visible = self.vis["torso_vest"]
        # sob a manga direita aparece a cava do colete: forma limpa até a alça, na cor da fresta visível
        side = poly_aa([(702, 1030), (682, 1048), (668, 1090), (660, 1150), (658, 1220), (659, 1290), (662, 1318),
                        (676, 1332), (692, 1338), (714, 1288), (742, 1220), (748, 1130), (728, 1055)])
        side *= (self.vis["arm_r_upper"] | self.vis["arm_r_fore"] | visible)
        gap = erode(visible & poly(VEST_GAP_POLY) & (self.lum > 60), 2)
        colors = spread_tones(self.idle[:, :, :3], gap, 18.0)
        synth = paint_shape(colors.astype(np.uint8), side, np.ones_like(visible), visible, self.line_rgb)
        # o traço entre a cava e a alça era o contorno da manga: acompanha a borda da alça até em cima
        strap = visible & (self.lum > 60) & poly([(692, 1036), (762, 1036), (762, 1232), (732, 1232)])
        edge = np.clip(11.5 - ndimage.distance_transform_edt(~strap), 0.0, 1.0) * (side > 0.5) * ~visible
        synth = over(synth, layer(np.zeros((CANVAS_H, CANVAS_W, 3), np.float32) + self.line_rgb, edge))
        return self.under(synth, "torso_vest")

    def fill_hips(self) -> np.ndarray:
        visible = self.vis["hips_shorts"]
        waist = poly_aa([(674, 1462), (740, 1442), (820, 1446), (900, 1452), (990, 1444), (1054, 1448),
                         (1072, 1500), (1080, 1612), (1000, 1640), (915, 1668), (888, 1640), (866, 1668),
                         (800, 1645), (668, 1612), (668, 1550), (672, 1505)])
        discs = np.maximum(disc_aa(JOINTS["hip_r"], RADIUS["hip_r"]), disc_aa(JOINTS["hip_l"], RADIUS["hip_l"]))
        shape = np.maximum(waist, discs) * (self.cover_above("hips_shorts") | visible)
        known = erode((self.vis["hips_shorts"] | self.vis["leg_r_thigh"] | self.vis["leg_l_thigh"])
                      & (self.lum > 60) & (YY < 1700), 3)
        known &= ~poly([(630, 1590), (750, 1590), (750, 1720), (630, 1720)])  # bolso cargo não é quadril
        synth = paint_shape(self.idle, shape, known, visible, self.line_rgb)
        return self.under(synth, "hips_shorts")

    def fill_neck(self) -> np.ndarray:
        visible = self.vis["neck"]
        shape = capsule_aa((899, 1012), (899, 1048), 77) * (self.cover_above("neck") | visible)
        # três faixas que acompanham a curva da gola: sombra do queixo, meio-tom e luz junto à gola
        skin = visible & (self.lum > 75) & (self.idle[:, :, 3] > 250)
        columns = np.flatnonzero(skin.any(axis=0))
        bottom = CANVAS_H - 1 - np.argmax(skin[::-1, columns], axis=0)
        curve = ndimage.uniform_filter1d(np.interp(np.arange(CANVAS_W), columns, bottom).astype(np.float32), 15)
        tone = [np.median(self.idle[y - 2:y + 3, x - 2:x + 3, :3].reshape(-1, 3), axis=0).astype(np.float32)
                for x, y in ((890, 1040), (890, 1069), (890, 1080))]
        colors = np.zeros((CANVAS_H, CANVAS_W, 3), np.float32) + tone[0]
        for color, above in ((tone[1], 24.0), (tone[2], 13.0)):
            colors += (color - colors) * np.clip(YY - (curve[None, :] - above), 0.0, 1.0)[:, :, None]
        synth = paint_shape(colors.astype(np.uint8), shape, np.ones_like(visible), visible, self.line_rgb, line_w=12.0)
        return self.under(synth, "neck")

    def fill_arm_l_upper(self) -> np.ndarray:
        speaking = load_pose("speaking")
        sleeve = pose_region(speaking, SPEAKING_SLEEVE_SEEDS, SPEAKING_FRONT_SEEDS, clearance=8)
        fit = SPEAKING_SLEEVE_FIT
        matrix = cv2.getRotationMatrix2D(fit["pivot"], fit["angle"], fit["scale"])
        matrix[:, 2] += fit["shift"]
        premult = speaking.astype(np.float32)
        premult[:, :, 3] *= sleeve
        premult[:, :, :3] *= premult[:, :, 3:4] / 255.0
        turned = cv2.warpAffine(premult, matrix, (CANVAS_W, CANVAS_H), flags=cv2.INTER_CUBIC)
        a = np.clip(turned[:, :, 3], 0, 255)
        rgb = np.clip(turned[:, :, :3] * 255.0 / np.maximum(a, 1.0)[:, :, None], 0, 255)
        smooth = cv2.GaussianBlur(poly_aa(SLEEVE_L_SHAPE), (0, 0), 4.0)
        silhouette = np.clip((smooth - 0.5) * 10.0 + 0.5, 0.0, 1.0)
        inward = (XX - 1096) * -0.869 + (YY - 1098) * 0.494  # distância da borda externa, para dentro
        # da manga clonada fica só a parte iluminada (borda externa e barra); o lado interno é cel liso
        edge = ndimage.distance_transform_edt(silhouette > 0.5) < 13.0
        keep = np.maximum(np.clip((62.0 - inward) / 14.0, 0.0, 1.0), edge)
        have = (a > 127) & (silhouette > 0.5)
        source = np.where(have[:, :, None], rgb, self.idle[:, :, :3].astype(np.float32))
        lit = (have & (inward < 48.0)) | (self.vis["arm_l_upper"] & (inward < 74.0) & (YY < 1245))
        colors = spread_tones(source, erode(lit & (luminance(source) > 110), 3), 14.0)
        colors += (colors * 0.87 - colors) * np.clip((inward - 74.0) / 3.0, 0.0, 1.0)[:, :, None]
        synth = paint_shape(colors.astype(np.uint8), silhouette, np.ones_like(have), np.zeros_like(have),
                            self.line_rgb, line_w=11.0)
        sleeve_layer = layer(rgb, (a / 255.0) * (silhouette > 0.02) * keep)
        inner = (synth[:, :, 3] >= 254) & (luminance(synth) > 70) & ~edge
        soft = np.clip(ndimage.distance_transform_edt(have) / 8.0, 0.0, 1.0)
        sleeve_layer[inner, 3] *= soft[inner]
        elbow = JOINTS["elbow_l"]
        skin = cel_limb((1081.0, 1232.0), elbow, 49.0, RADIUS["elbow_l"],
                        self.arm_tones("l", 0.93, RADIUS["wrist_l"]), self.line_rgb, line_w=JOINT_LINE_W)
        # sombra projetada pela barra da manga, no tom da que aparece na idle
        cast = np.median(self.idle[1275:1282, 1109:1116, :3].reshape(-1, 3), axis=0).astype(np.float32)
        below_hem = np.clip((30.0 - ndimage.distance_transform_edt(silhouette <= 0.5)) / 2.0 + 0.5, 0.0, 1.0)
        skin[:, :, :3] += (cast - skin[:, :, :3]) * (below_hem * (luminance(skin) > 60))[:, :, None]
        # o traço da barra fica por cima dos pixels clonados, que ali o interrompiam
        hem = np.clip(11.5 - ndimage.distance_transform_edt(silhouette > 0.5), 0.0, 1.0)
        hem *= silhouette * np.clip((YY - 1246.0) / 8.0, 0.0, 1.0)
        sleeve_layer = over(sleeve_layer, layer(np.zeros((CANVAS_H, CANVAS_W, 3), np.float32) + self.line_rgb, hem))
        return self.under(over(over(skin, synth), sleeve_layer), "arm_l_upper", round_end="elbow_l")

    def fill_arm_l_fore(self) -> np.ndarray:
        tube = cel_limb(JOINTS["elbow_l"], JOINTS["wrist_l"], RADIUS["elbow_l"], RADIUS["wrist_l"],
                        self.arm_tones("l", 0.93, RADIUS["wrist_l"]), self.line_rgb, line_w=JOINT_LINE_W)
        tube[:, :, 3] *= beyond(JOINTS["elbow_l"], JOINTS["wrist_l"])
        cap = self.joint_cap("arm_l_upper", "elbow_l")
        return over(cap, self.under(tube, "arm_l_fore", round_end="wrist_l"))

    def sock(self, s: str) -> np.ndarray:
        """Meia abaixo da boca da bota (só aparece quando o tornozelo dobra): três faixas de cor da arte."""
        ankle = JOINTS[f"ankle_{s}"]
        top = self.along(f"knee_{s}", f"ankle_{s}", 0.80)
        radius = RADIUS[f"ankle_{s}"]
        shape = capsule_aa(top, ankle, radius)
        base, left, right = (np.median(self.idle[y0:y1, x0:x1, :3].reshape(-1, 3), axis=0).astype(np.float32)
                             for x0, y0, x1, y1 in SOCK_WINDOWS[s])
        axis_x = top[0] + (ankle[0] - top[0]) * np.clip((YY - top[1]) / (ankle[1] - top[1]), 0.0, 1.5)
        lateral = XX - axis_x
        rgb = np.zeros((CANVAS_H, CANVAS_W, 3), np.float32) + base
        for color, weight in ((left, np.clip((-0.45 * radius - lateral) / 3.0, 0.0, 1.0)),
                              (right, np.clip((lateral - 0.70 * radius) / 3.0, 0.0, 1.0))):
            rgb += (color - rgb) * weight[:, :, None]
        # continua os tons creme visíveis para baixo (sem as listras), para a emenda não aparecer ao dobrar
        chroma = self.idle[:, :, :3].max(axis=2).astype(np.int16) - self.idle[:, :, :3].min(axis=2)
        cream = erode(self.vis[f"leg_{s}_shin"] & (self.lum > 130) & (chroma < 90) & (self.idle[:, :, 3] > 250)
                      & (YY >= 1915), 2)
        fill = (shape > 0) & (YY >= 1915)
        rgb = np.where(fill[:, :, None], inpaint_from(self.idle[:, :, :3], cream, fill, smooth=1.2), rgb)
        inside = ndimage.distance_transform_edt(shape > 0.5)
        k = np.clip(LINE_W + 0.5 - inside, 0.0, 1.0)[:, :, None]
        rgb = rgb * (1.0 - k) + self.line_rgb * k
        out = layer(rgb, shape)
        out[:, :, 3] *= YY >= 1915
        return out

    def completion(self, name: str) -> np.ndarray | None:
        """Camada que vai por BAIXO da arte visível."""
        r = RADIUS
        if name == "backpack":
            return self.fill_backpack()
        if name == "torso_vest":
            return self.fill_torso()
        if name == "hips_shorts":
            return self.fill_hips()
        if name == "neck":
            return self.fill_neck()
        if name == "arm_l_upper":
            return self.fill_arm_l_upper()
        if name == "arm_r_upper":
            return self.joint_disc(name, "elbow_r")
        if name == "arm_r_fore":
            return over(self.joint_disc(name, "wrist_r"), self.joint_cap("arm_r_upper", "elbow_r"))
        if name == "arm_l_fore":
            return self.fill_arm_l_fore()
        if name in ("hand_r", "hand_l"):
            s = name[-1]
            return self.joint_cap(f"arm_{s}_fore", f"wrist_{s}")
        if name in ("leg_r_thigh", "leg_l_thigh"):
            s = name[4]
            return self.thigh_cap(name, f"hip_{s}", f"knee_{s}", r[f"hip_{s}"] - LINE_W - 1, 52.0)
        if name in ("leg_r_shin", "leg_l_shin"):
            s = name[4]
            knee, ankle = f"knee_{s}", f"ankle_{s}"
            # a cor vem da faixa sombreada logo abaixo da barra do short: o joelho dobrado continua a sombra
            skin = self.capsule(knee, ankle, r[knee], r[knee], self.along(knee, ankle, 0.10), r[knee])
            skin[:, :, 3] *= YY < 1925
            return self.under(over(skin, self.sock(s)), name)
        return None

    def build(self, name: str) -> np.ndarray:
        visible = self.visible_layer(name)
        below = self.completion(name)
        if name in ("arm_l_upper", "arm_l_fore"):  # pontinhas de traço soltas sobre o cel limpo
            ticks, count = ndimage.label((visible[:, :, 3] > 0) & (below[:, :, 3] >= 254) & (luminance(visible) < 90))
            if count:
                specks = np.flatnonzero(np.bincount(ticks.ravel()) < 40)
                visible[np.isin(ticks, specks[specks > 0]), 3] = 0
        if name == "arm_l_upper":  # o corte junto à alça não é contorno da manga: tira os restos de traço
            seam = self.vis[name] & dilate(self.cover_above(name), 3) & (below[:, :, 3] >= 254)
            seam &= (luminance(below) > 70) & (luminance(visible) < 80) & ~poly(STRAP_SPUR_POLY)
            visible[seam, 3] = 0
        if name in ("leg_r_shin", "leg_l_shin"):  # sobras do traço da bota sobre a meia
            seam = self.vis[name] & dilate(self.cover_above(name), 3) & (below[:, :, 3] >= 254) & (YY >= 1915)
            seam &= (luminance(below) > 120) & (luminance(visible) < 80)
            visible[seam, 3] = 0
        if below is not None:
            # no antialias da silhueta externa o preenchimento não pode engrossar a borda da arte
            rim = self.vis[name] & (self.idle[:, :, 3] < 250) & ~self.cover_above(name)
            below[rim, 3] = 0
        piece = visible if below is None else over(below, visible)
        piece = np.clip(np.round(piece), 0, 255).astype(np.uint8)
        piece[piece[:, :, 3] < 6] = 0
        # descarta ilhas soltas minúsculas
        labels, count = ndimage.label(piece[:, :, 3] > 0)
        if count > 1:
            areas = np.bincount(labels.ravel())
            specks = np.flatnonzero(areas < 120)
            piece[np.isin(labels, specks[specks > 0])] = 0
        return piece


# ─────────────────────────── Exportação ───────────────────────────

def bleed(rgba: np.ndarray) -> np.ndarray:
    out = rgba.copy()
    opaque = out[:, :, 3] > 0
    distance, (iy, ix) = ndimage.distance_transform_edt(~opaque, return_indices=True)
    near = (~opaque) & (distance <= BLEED)
    out[near, :3] = out[iy[near], ix[near], :3]
    return out


def padded_crop(rgba: np.ndarray) -> tuple[np.ndarray, int, int]:
    ys, xs = np.nonzero(rgba[:, :, 3])
    x0, x1 = int(xs.min()) - MARGIN, int(xs.max()) + 1 + MARGIN
    y0, y1 = int(ys.min()) - MARGIN, int(ys.max()) + 1 + MARGIN
    out = np.zeros((y1 - y0, x1 - x0, 4), np.uint8)
    sx0, sy0 = max(x0, 0), max(y0, 0)
    sx1, sy1 = min(x1, rgba.shape[1]), min(y1, rgba.shape[0])
    out[sy0 - y0:sy1 - y0, sx0 - x0:sx1 - x0] = rgba[sy0:sy1, sx0:sx1]
    return out, x0, y0


def recompose(layers: dict[str, np.ndarray], idle: np.ndarray, head: np.ndarray) -> np.ndarray:
    """Monta as peças em repouso (a cabeça entra com os pixels da própria idle)."""
    canvas = np.zeros((CANVAS_H, CANVAS_W, 4), np.float32)
    stack = [(info["z"], name) for name, info in PIECES.items()] + [(HEAD_Z, None)]
    for _, name in sorted(stack, key=lambda item: item[0]):
        top = layer(idle[:, :, :3].astype(np.float32), head * (idle[:, :, 3] / 255.0)) if name is None \
            else layers[name].astype(np.float32)
        canvas = over(canvas, top)
    return np.clip(np.round(canvas), 0, 255).astype(np.uint8)


# ─────────────────────────── Projetos do Krita ───────────────────────────

HANDS_FOLDER = "03_lucas_maos_e_aderecos"
STATUS_COLORS = {"ok": (110, 220, 130), "retocar": (245, 205, 90), "criar": (250, 120, 110)}


def load_records() -> dict[str, dict]:
    """Registros dos dois extratores (nome da peça -> offset, z, pasta, situação)."""
    records = {}
    for meta in (META_PATH, META_PATH.with_name("lote3_pieces_faces.json")):
        for record in json.loads(meta.read_text(encoding="utf-8"))["pieces"]:
            records[record["file"][:-4]] = record
    return records


def read_piece(record: dict) -> Image.Image:
    return Image.open(LOTE_DIR / record["folder"] / record["file"]).convert("RGBA")


def paste_clipped(canvas: Image.Image, piece: Image.Image, x: int, y: int) -> None:
    left, top = max(-x, 0), max(-y, 0)
    right, bottom = min(piece.width, canvas.width - x), min(piece.height, canvas.height - y)
    if right > left and bottom > top:
        canvas.alpha_composite(piece.crop((left, top, right, bottom)), (x + left, y + top))


def png_bytes(image: Image.Image, **options) -> bytes:
    buffer = io.BytesIO()
    image.save(buffer, format="PNG", **options)
    return buffer.getvalue()


def zip_entry(name: str, method: int) -> zipfile.ZipInfo:
    """Entrada com data e permissões fixas: o .ora sai idêntico a cada execução."""
    info = zipfile.ZipInfo(name, date_time=(1980, 1, 1, 0, 0, 0))
    info.compress_type, info.create_system, info.external_attr = method, 3, 0o644 << 16
    return info


def write_ora(path: Path, groups: list[tuple[str, list[tuple[str, Image.Image, int, int, bool]]]]) -> None:
    """OpenRaster (.ora). Grupos e camadas vão do topo para o fundo; cada camada é (nome, png, x, y, visível)."""
    image = ET.Element("image", {"version": "0.0.3", "w": str(CANVAS_W), "h": str(CANVAS_H)})
    root = ET.SubElement(image, "stack")
    entries, shown = [], []
    for group, layers in groups:
        node = ET.SubElement(root, "stack", {"name": group, "opacity": "1.0", "visibility": "visible"})
        for name, piece, x, y, visible in layers:
            source = f"data/layer{len(entries):03d}.png"
            entries.append((source, png_bytes(piece)))
            ET.SubElement(node, "layer", {
                "name": name, "src": source, "x": str(x), "y": str(y), "opacity": "1.0",
                "visibility": "visible" if visible else "hidden", "composite-op": "svg:src-over"})
            if visible:
                shown.append((piece, x, y))
    merged = Image.new("RGBA", (CANVAS_W, CANVAS_H), (0, 0, 0, 0))
    for piece, x, y in reversed(shown):
        paste_clipped(merged, piece, x, y)
    thumbnail = merged.copy()
    thumbnail.thumbnail((256, 256), Image.LANCZOS)
    xml = b'<?xml version="1.0" encoding="UTF-8"?>\n' + ET.tostring(image, encoding="utf-8")
    with zipfile.ZipFile(path, "w") as archive:
        archive.writestr(zip_entry("mimetype", zipfile.ZIP_STORED), b"image/openraster")
        archive.writestr(zip_entry("stack.xml", zipfile.ZIP_DEFLATED), xml)
        for name, data in [("mergedimage.png", png_bytes(merged)),
                           ("Thumbnails/thumbnail.png", png_bytes(thumbnail))] + entries:
            archive.writestr(zip_entry(name, zipfile.ZIP_DEFLATED), data)


def check_ora(source: Path | io.BytesIO, label: str) -> int:
    """Confere o que o Krita exige do .ora; devolve o número de camadas."""
    with zipfile.ZipFile(source) as archive:
        first = archive.infolist()[0]
        names = set(archive.namelist())
        sources = [layer.get("src") for layer in ET.fromstring(archive.read("stack.xml")).iter("layer")]
        valid = (archive.testzip() is None and first.filename == "mimetype"
                 and first.compress_type == zipfile.ZIP_STORED and archive.read(first) == b"image/openraster"
                 and {"stack.xml", "mergedimage.png", "Thumbnails/thumbnail.png", *sources} <= names)
    if not valid:
        raise SystemExit(f"{label}: .ora inválido")
    return len(sources)


# ─────────────────────────── Peças que mudaram de tamanho ───────────────────────────

def generated_shapes(records: dict, names: list[str]) -> dict[str, np.ndarray]:
    """Silhueta das peças como os extratores as geram (refeitas em memória; nada é gravado)."""
    print(f"{len(names)} peça(s) mudaram de tamanho; refazendo as originais em memória para comparar a silhueta...",
          flush=True)
    body = [name for name in names if records[name]["folder"] == PARTS_FOLDER]
    shapes = {}
    if body:
        builder = Builder()
        for name in body:
            shapes[name] = padded_crop(builder.build(name.removeprefix("chr_lucas_")))[0][:, :, 3] > 127
    if len(body) < len(names):
        import extract_lote3_faces
        scratch = Output()  # só recebe os arquivos; nunca é gravado
        with contextlib.redirect_stdout(io.StringIO()):
            extract_lote3_faces.main([], scratch)
        for name in set(names) - set(body):
            data = scratch.files[f"{records[name]['folder']}/{records[name]['file']}"]
            shapes[name] = np.array(Image.open(io.BytesIO(data)))[:, :, 3] > 127
    return shapes


def alpha_box(mask: np.ndarray) -> tuple[int, int, int, int]:
    ys, xs = np.nonzero(mask)
    return int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1


def reframe(piece: Image.Image, size: list[int], shape: np.ndarray | None) -> tuple[Image.Image, str]:
    """Traz a imagem para a tela original, com escala uniforme e posição ajustadas pela silhueta da peça gerada ou,
    se ela não servir, pela caixa do que não é transparente (a tela tem MARGIN px de folga em volta da peça)."""
    width, height = size
    rgba = np.array(piece).astype(np.float32)
    rgba[:, :, :3] *= rgba[:, :, 3:4] / 255.0
    solid = rgba[:, :, 3] > 127
    if not solid.any():
        return Image.new("RGBA", (width, height)), "vazia"
    labels, _ = ndimage.label(solid)
    areas = np.bincount(labels.ravel())
    areas[0] = 0
    solid = areas[labels] >= 0.005 * areas.max()     # pontinhos soltos distorceriam a caixa

    exact = shape is not None and shape.shape == (height, width) and bool(shape.any())
    box = alpha_box(shape) if exact else (MARGIN, MARGIN, width - MARGIN, height - MARGIN)
    x0, y0, x1, y1 = alpha_box(solid)
    # só a arte, com 4 px de borda suave, é reescalada: ampliar a imagem inteira de uma quase vazia estoura a memória
    left, top = max(x0 - 4, 0), max(y0 - 4, 0)
    rgba, solid = rgba[top:y1 + 4, left:x1 + 4], solid[top:y1 + 4, left:x1 + 4]
    x0, y0, x1, y1 = x0 - left, y0 - top, x1 - left, y1 - top
    base = min((box[2] - box[0]) / (x1 - x0), (box[3] - box[1]) / (y1 - y0))
    base = max(base, 1 / min(solid.shape))     # nenhum lado pode sumir na redução
    method = cv2.INTER_AREA if base < 1 else cv2.INTER_CUBIC
    small = cv2.resize(rgba, None, fx=base, fy=base, interpolation=method)
    mask = cv2.resize(solid.astype(np.float32), None, fx=base, fy=base, interpolation=method)
    half_w, half_h = (x1 - x0) * base / 2, (y1 - y0) * base / 2
    cx, cy = x0 * base + half_w, y0 * base + half_h     # centro da arte, já reduzida

    def place(image: np.ndarray, k: float, x: float, y: float) -> np.ndarray:
        """Escala k em torno do centro da arte, que vai para (x, y) na tela."""
        matrix = np.float32([[k, 0, x - k * cx], [0, k, y - k * cy]])
        return cv2.warpAffine(image, matrix, (width, height), flags=cv2.INTER_LINEAR)

    best = [1.0, (box[0] + box[2]) / 2, (box[1] + box[3]) / 2]
    if exact:  # busca local pela maior sobreposição (interseção / união) com a silhueta gerada
        target = shape.astype(np.float32)

        def overlap(params: list[float]) -> float:
            placed = place(mask, *params)
            return float(np.minimum(placed, target).sum() / np.maximum(placed, target).sum())

        score, steps = overlap(best), [0.08, 16.0, 16.0]
        while steps[1] >= 0.25:
            for index, sign in itertools.product(range(3), (1, -1)):
                trial = list(best)
                trial[index] += sign * steps[index]
                value = overlap(trial)
                if value > score + 1e-6:
                    best, score = trial, value
                    break
            else:
                steps = [step / 2 for step in steps]

    k, x, y = best
    k = min(k, width / (2 * half_w), height / (2 * half_h))       # a arte inteira tem de caber na tela
    x = min(max(x, k * half_w), width - k * half_w)
    y = min(max(y, k * half_h), height - k * half_h)
    placed = place(small, k, x, y)
    alpha = np.clip(placed[:, :, 3], 0, 255)
    rgb = np.clip(placed[:, :, :3] * 255.0 / np.maximum(alpha, 1.0)[:, :, None], 0, 255)
    out = np.round(np.dstack([rgb, alpha])).astype(np.uint8)
    return Image.fromarray(out, "RGBA"), f"escala {base * k:.3f}, pela {'silhueta' if exact else 'caixa'}"


def load_images(records: dict) -> tuple[dict[str, Image.Image], dict[str, tuple[int, int]]]:
    """Imagens para os projetos. Peça de outro tamanho volta à tela original só aqui: o PNG não é tocado."""
    images = {name: read_piece(record) for name, record in records.items()}
    resized = {name: images[name].size for name, record in records.items() if list(images[name].size) != record["size"]}
    if resized:
        shapes = generated_shapes(records, sorted(resized))
        print("Peças com tamanho diferente da tela, reenquadradas só nos .ora e na folha (os PNGs não mudam):")
        for name in sorted(resized):
            record = records[name]
            images[name], how = reframe(images[name], record["size"], shapes.get(name))
            width, height = resized[name]
            print(f"  {record['file']}: {width}x{height} -> {record['size'][0]}x{record['size'][1]} ({how})")
    return images, resized


# ─────────────────────────── Arquivos dos projetos ───────────────────────────

def layers_of(records: dict, images: dict, names: list[str], visible: set[str] = frozenset()) -> list:
    return [(name, images[name], *records[name]["offset"], name in visible) for name in names]


def tilted_hats(records: dict, images: dict) -> list:
    """O chapéu já girado para cada cabeça inclinada (camadas ocultas), com a hat_matrix da cabeça."""
    from extract_lote3_faces import warp
    flat = Image.new("RGBA", (CANVAS_W, CANVAS_H))
    paste_clipped(flat, images["chr_lucas_hat_straw"], *records["chr_lucas_hat_straw"]["offset"])
    worn = np.array(flat).astype(np.float32)
    layers = []
    for name, record in records.items():
        if "hat_matrix" in record:
            turned = np.clip(np.round(warp(worn, record["hat_matrix"], inverse=False)), 0, 255).astype(np.uint8)
            turned[turned[:, :, 3] < 6] = 0
            hat = Image.fromarray(turned, "RGBA")
            box = hat.getbbox() or (0, 0, 1, 1)
            label = f"chr_lucas_hat_straw__{name.removeprefix('chr_lucas_head_')}"
            layers.append((label, hat.crop(box), box[0], box[1], False))
    return layers


def write_rig_ora(records: dict, images: dict, idle: Image.Image, path: Path | io.BytesIO) -> None:
    body = [f"chr_lucas_{name}" for name in PIECES]
    head = "chr_lucas_head_base__closed"
    rig = sorted(body + [head], key=lambda name: -records[name]["z"])
    extras = sorted((name for name in records if records[name]["folder"] == HANDS_FOLDER),
                    key=lambda name: -records[name]["z"])
    write_ora(path, [
        ("REFERENCIA (ligar para comparar)", [("chr_lucas_pose_idle", idle, 0, 0, False)]),
        ("maos_e_aderecos_alternativos", layers_of(records, images, extras)),
        ("rig_pose_idle", layers_of(records, images, rig, set(rig))),
    ])


def write_faces_ora(records: dict, images: dict, idle: Image.Image, path: Path | io.BytesIO) -> None:
    def named(prefix: str) -> list[str]:
        return [name for name in records if name.startswith(prefix)]

    neutral = "chr_lucas_head_base__closed"
    heads = [neutral] + [name for name in named("chr_lucas_head_")
                         if name not in (neutral, "chr_lucas_head_neck_bleed")]
    write_ora(path, [
        ("REFERENCIA (ligar para comparar)", [("chr_lucas_pose_idle", idle, 0, 0, False)]),
        ("chapeu", layers_of(records, images, ["chr_lucas_hat_straw"]) + tilted_hats(records, images)),
        ("olhos", layers_of(records, images, named("chr_lucas_eyelid") + named("chr_lucas_eyes_"))),
        ("bocas", layers_of(records, images, named("chr_lucas_mouth_"))),
        ("cabecas", layers_of(records, images, heads, {neutral})),
        ("pescoco", layers_of(records, images, ["chr_lucas_neck"], {"chr_lucas_neck"})),
    ])


def write_contact_sheet(records: dict, images: dict, resized: dict, path: Path | io.BytesIO) -> None:
    """Todas as peças em miniatura: nome, tamanho em pixels e situação (ok, retocar, criar)."""
    columns, cell_w, cell_h, header = 6, 380, 360, 90
    names = sorted(records, key=lambda name: (records[name]["folder"], name))
    rows = (len(names) + columns - 1) // columns
    sheet = Image.new("RGB", (columns * cell_w, header + rows * cell_h), (30, 34, 44))
    draw = ImageDraw.Draw(sheet)
    big, small = ImageFont.load_default(size=30), ImageFont.load_default(size=17)
    draw.text((16, 12), "Lote 3 - Lucas: folha de contato", font=big, fill=(250, 232, 178))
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
        draw.text((ox + 2, oy + checker.height + 6), name.removeprefix("chr_lucas_"), font=small,
                  fill=(236, 240, 250))
        draw.text((ox + 2, oy + checker.height + 28), f"{size}  {status.upper()}", font=small,
                  fill=STATUS_COLORS[status])
    sheet.save(path, format="PNG", optimize=True)


def write_krita_projects(out: Output | None = None) -> None:
    out = out or Output()
    guides = META_PATH.parent
    records = load_records()
    images, resized = load_images(records)
    idle = Image.fromarray(load_pose("pose_idle"), "RGBA")
    for name, writer in (("lucas_rig.ora", write_rig_ora), ("lucas_expressoes.ora", write_faces_ora)):
        buffer = io.BytesIO()
        writer(records, images, idle, buffer)
        print(f"{name}: {check_ora(buffer, name)} camadas, estrutura conferida")
        out.add(guides / name, buffer.getvalue())
    buffer = io.BytesIO()
    write_contact_sheet(records, images, resized, buffer)
    print(f"folha_de_contato.png: {len(records)} peças")
    out.add(guides / "folha_de_contato.png", buffer.getvalue())
    out.commit()


# ─────────────────────────── Proteção do trabalho do usuário ───────────────────────────

HASHES_PATH = META_PATH.with_name("lote3_hashes_gerados.json")
PIECE_FOLDERS = (PARTS_FOLDER, "02_lucas_cabecas_e_expressoes", HANDS_FOLDER)
RESERVE_FOLDER = "05_reserva"


def digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def is_piece(name: str) -> bool:
    return name.split("/")[0] in PIECE_FOLDERS


def load_hashes() -> dict[str, str]:
    """Manifesto: digest do que os extratores gravaram. Sem ele, nada do que já existe é conhecido."""
    if not HASHES_PATH.exists():
        return {}
    try:
        return dict(json.loads(HASHES_PATH.read_text(encoding="utf-8")))
    except (TypeError, ValueError):
        raise SystemExit(f"{HASHES_PATH.name} está ilegível; nada foi alterado. Renomeie-o e rode de novo (todo "
                         "arquivo que já existe passa a contar como seu).")


def hand_edited() -> list[str]:
    """PNGs de 01/02/03 que a geração não pode sobrescrever: mudaram desde que foram gravados, ou já existem com o
    nome de uma peça e não estão no manifesto."""
    import extract_lote3_faces
    saved = load_hashes()
    targets = {f"{PARTS_FOLDER}/chr_lucas_{name}.png" for name in PIECES} | set(extract_lote3_faces.targets())
    return sorted(name for name in targets | set(filter(is_piece, saved))
                  if (LOTE_DIR / name).exists() and saved.get(name) != digest((LOTE_DIR / name).read_bytes()))


def refused() -> bool:
    """Lista o que a geração apagaria; True quando é para parar sem alterar nada."""
    edited = hand_edited()
    if edited:
        print("Há PNGs retocados à mão (ou fora do manifesto); nada foi alterado:\n  " + "\n  ".join(edited))
        print("Use extract_lote3_boards.py --so-projetos para remontar os .ora com o retoque, ou --forcar para "
              f"recriar (o que é seu fica guardado em {RESERVE_FOLDER}).")
    return bool(edited)


class Output:
    """Tudo o que os dois extratores gravam passa por aqui.

    Os arquivos são preparados em memória (`add`) e gravados juntos (`commit`). Um destino que já existe e não está
    no manifesto, ou que mudou desde a gravação, é trabalho do usuário: PNG de peça só é sobrescrito com `forcar`, e
    nada nessas condições é sobrescrito sem antes ir para a reserva. O manifesto só recebe o que foi gravado aqui.
    """

    def __init__(self, forcar: bool = False) -> None:
        self.forcar = forcar
        self.files: dict[str, bytes] = {}     # caminho relativo a LOTE_DIR -> conteúdo
        self.reserve: Path | None = None

    def add(self, path: Path, data: bytes) -> None:
        self.files[path.relative_to(LOTE_DIR).as_posix()] = data

    def add_png(self, path: Path, image: Image.Image) -> None:
        self.add(path, png_bytes(image, optimize=True))

    def add_json(self, path: Path, content: dict) -> None:
        self.add(path, (json.dumps(content, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))

    def keep(self, name: str) -> None:
        """Copia o arquivo do usuário para a reserva desta execução."""
        if self.reserve is None:
            stamp = datetime.now().strftime("%Y-%m-%d_%H-%M-%S")
            self.reserve, number = LOTE_DIR / RESERVE_FOLDER / stamp, 1
            while self.reserve.exists():
                number += 1
                self.reserve = LOTE_DIR / RESERVE_FOLDER / f"{stamp}_{number}"
        (self.reserve / name).parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(LOTE_DIR / name, self.reserve / name)

    def commit(self) -> list[str]:
        """Grava o que foi preparado; devolve os PNGs de peça deixados como estavam por terem sido salvos pelo
        usuário depois da conferência."""
        saved = load_hashes()
        skipped, kept = [], []
        try:
            for name, data in self.files.items():
                path = LOTE_DIR / name
                current = path.read_bytes() if path.exists() else None    # conferido de novo a cada gravação
                if current == data:
                    saved[name] = digest(data)
                    continue
                if current is not None and saved.get(name) != digest(current):
                    if is_piece(name) and not self.forcar:
                        skipped.append(name)
                        continue
                    self.keep(name)
                    kept.append(name)
                path.parent.mkdir(parents=True, exist_ok=True)
                try:
                    path.write_bytes(data)
                    saved[name] = digest(data)
                except BaseException:  # Ctrl+C ou disco cheio: o que ficou, inteiro ou pela metade, é do script
                    written = path.read_bytes() if path.exists() else None
                    if written is not None and data.startswith(written):
                        saved[name] = digest(written)
                    raise
        finally:  # mesmo interrompido, o manifesto registra o que já foi gravado e o aviso diz onde está o que é seu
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


def main(argv: list[str] | None = None) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description="Lote 3: peças do Lucas e projetos do Krita.")
    parser.add_argument("--so-projetos", action="store_true",
                        help="só remonta os .ora e a folha de contato com os PNGs atuais (depois do retoque)")
    parser.add_argument("--forcar", action="store_true",
                        help=f"recria tudo mesmo que haja retoque (o que era seu vai antes para {RESERVE_FOLDER})")
    args = parser.parse_args(argv)
    load_hashes()  # manifesto ilegível: parar já, antes de gerar
    out = Output(args.forcar)
    if args.so_projetos:
        write_krita_projects(out)
        return 0
    if not args.forcar and refused():
        return 1
    parts_dir = LOTE_DIR / PARTS_FOLDER
    raw_dir = LOTE_DIR / RAW_FOLDER

    builder = Builder()
    ordered = sorted(PIECES.items(), key=lambda item: item[1]["z"])
    layers = {name: builder.build(name) for name, _ in ordered}
    records = []
    for name, info in ordered:
        piece = layers[name]
        cropped, x0, y0 = padded_crop(piece)
        file_name = f"chr_lucas_{name}.png"
        out.add_png(parts_dir / file_name, Image.fromarray(bleed(cropped), "RGBA"))

        h, w = cropped.shape[:2]
        rect = (max(x0 - MARGIN, 0), max(y0 - MARGIN, 0),
                min(x0 + w + MARGIN, CANVAS_W), min(y0 + h + MARGIN, CANVAS_H))
        out.add_png(raw_dir / f"chr_lucas_{name}__raw_crop.png", Image.fromarray(builder.idle, "RGBA").crop(rect))

        record = {
            "file": file_name,
            "folder": PARTS_FOLDER,
            "source_pose": "pose_idle",
            "offset": [x0, y0],
            "size": [w, h],
            "pivot": list(JOINTS[info["pivot"]]),
            "parent": info["parent"] if info["parent"] in ("root", "head") else f"chr_lucas_{info['parent']}",
            "z": info["z"],
            "needs_retouch": RETOUCH[name],
            "status": "retocar" if RETOUCH[name] else "ok",
        }
        if name in FILL_POSES:
            record["fill_poses"] = FILL_POSES[name]
        records.append(record)
        print(f"{file_name:32s} {w:4d}x{h:<4d} offset=({x0},{y0}) z={info['z']}")

    for (name, pose), rect in FILL_RAW_RECTS.items():
        out.add_png(raw_dir / f"chr_lucas_{name}__raw_crop_{pose}.png",
                    Image.fromarray(load_pose(pose), "RGBA").crop(rect))

    out.add_json(META_PATH, {"canvas": [CANVAS_W, CANVAS_H], "pieces": records})

    rest = recompose(layers, builder.idle, builder.head)
    diff = np.abs(rest.astype(np.int16) - builder.idle.astype(np.int16)).max(axis=2)
    diff[(rest[:, :, 3] == 0) & (builder.idle[:, :, 3] == 0)] = 0
    body = builder.idle[:, :, 3] > 0
    print(f"{len(records)} peças. Recomposição x idle: média {diff[body].mean():.3f}, "
          f"pixels com diferença > 24: {int((diff > 24).sum())} -> {META_PATH.relative_to(REPO_ROOT).as_posix()}")

    import extract_lote3_faces  # mesma pasta deste script

    status = extract_lote3_faces.main([], out)
    if status:
        return status
    if not args.forcar and refused():  # algo pode ter sido salvo durante os minutos da geração
        return 1
    skipped = out.commit()
    write_krita_projects(out)
    return 1 if skipped else 0


if __name__ == "__main__":
    sys.exit(main())
