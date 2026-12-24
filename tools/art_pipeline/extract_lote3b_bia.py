#!/usr/bin/env python3
"""
Lote 3B — Bia: extração assistida das peças do rig 2D modular (corpo, coque, cabeças e expressões, bocas, olhos,
mãos e adereços), com os projetos do Krita.

Fonte (somente leitura):
  assets/art/_inbox_raw/lote3b_bia_tico_krita_review/00_bia_poses_originais/chr_bia_*.png
  Pose de referência do rig: chr_bia_pose_idle_alt.png (canvas 1728x2304): braços abaixados, Caderno-Semente na mão.
  A chr_bia_pose_idle.png é o mesmo desenho com os braços erguidos: dela vêm o que o braço direito esconde
  (macacão e fundo da mochila) e o lápis. Expressões e mãos alternativas vêm das outras poses.

Visual: um coque com fitas e sem óculos, como nas poses. A prancha e o medalhão mostram dois coques e óculos:
decisão criativa em aberto (DEC-11). Os óculos só existem como camada opcional, escondida, tirada do medalhão.

Saídas em assets/art/_inbox_raw/lote3b_bia_tico_krita_review/:
  01_bia_rig_pecas_modulares/     coque, mochila, pescoço, tronco, quadril, pernas, tênis, braços e mãos
  02_bia_cabecas_e_expressoes/    cabeças, pálpebra, bocas e olhos
  03_bia_maos_e_aderecos/         mãos alternativas, Caderno-Semente, lápis e óculos (opcional)
  04_recortes_brutos_com_margem/  chr_bia_*__raw_crop.png (recorte retangular intacto da pose usada)
  00_GUIAS_E_PROJETOS_KRITA/      lote3b_bia_pieces.json, bia_rig.ora, bia_expressoes.ora, folha_de_contato_bia.png,
                                  GUIA_SECAO_BIA.md, ui_portrait_bia_medallion__candidato_dec11.png
  05_reserva/<data_hora>/         cópia do que era seu antes de ser regravado

Método (determinístico), o mesmo do Lote 3 (extract_lote3_boards.py, de onde vêm os utilitários genéricos):
  1. A pose de referência é dividida em regiões fechadas pelo contorno escuro. Sementes dão nome a cada região;
     cintura, quadril, joelhos, cotovelos e punhos são cortes medidos sobre essas regiões.
  2. Peça = pixels originais visíveis + preenchimento POR BAIXO deles, restrito ao que uma peça de z maior cobre
     em repouso: a montagem em repouso continua igual à pose.
  3. Junta: a peça pai continua sob a filha (ponta arredondada) e a filha repete, num meio disco, os próprios
     pixels do pai; ao dobrar, não abre fresta.

Uso: python -B tools/art_pipeline/extract_lote3b_bia.py                  gera tudo (recusa apagar retoque)
     python -B tools/art_pipeline/extract_lote3b_bia.py --so-projetos    só .ora e folha, com os PNGs atuais
     python -B tools/art_pipeline/extract_lote3b_bia.py --forcar         recria tudo (o retoque vai para a reserva)
Requer numpy, scipy, opencv-python e Pillow.
"""
from __future__ import annotations

import argparse
import io
import json
import math
import shutil
import sys
from datetime import datetime
from functools import lru_cache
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
POSES_DIR = LOTE_DIR / "00_bia_poses_originais"
MEDALLION_SOURCE = (REPO_ROOT / "assets" / "art" / "_inbox_raw" / "lote1_krita_review"
                    / "01_kit_universal_3_transparentes" / "ui_portrait_bia_medallion.png")
PARTS_FOLDER = "01_bia_rig_pecas_modulares"
HEADS_FOLDER = "02_bia_cabecas_e_expressoes"
EXTRAS_FOLDER = "03_bia_maos_e_aderecos"
RAW_FOLDER = "04_recortes_brutos_com_margem"
RESERVE_FOLDER = "05_reserva"
PIECE_FOLDERS = (PARTS_FOLDER, HEADS_FOLDER, EXTRAS_FOLDER)
GUIDES_DIR = LOTE_DIR / "00_GUIAS_E_PROJETOS_KRITA"
META_PATH = GUIDES_DIR / "lote3b_bia_pieces.json"
HASHES_PATH = GUIDES_DIR / "lote3b_bia_hashes_gerados.json"
GUIDE_PATH = GUIDES_DIR / "GUIA_SECAO_BIA.md"
SHEET_NAME = "folha_de_contato_bia.png"
MEDALLION_NAME = "ui_portrait_bia_medallion__candidato_dec11.png"

REF_POSE = "pose_idle_alt"
W, H = base.CANVAS_W, base.CANVAS_H  # 1728x2304: o canvas da Bia é o mesmo do Lucas
YY, XX = base.YY, base.XX
MARGIN = base.MARGIN
DARK = base.DARK_LUM  # traço do corpo
HAIR_DARK = 15.0      # o cabelo da Bia (lum ~20) é quase tão escuro quanto o traço (lum < 10)

# ─────────────────────────── Anatomia medida (px do canvas da pose idle_alt) ───────────────────────────
# "r" e "l" são sempre os lados da própria Bia: o braço direito dela aparece no lado esquerdo da tela.

JOINTS = {
    "root": (875, 1340), "waist": (885, 1165), "head": (855, 722), "neck": (858, 790), "hair_tie": (695, 326),
    "backpack": (706, 830), "shoulder_r": (698, 850), "elbow_r": (650, 1086), "wrist_r": (642, 1312),
    "shoulder_l": (1038, 848), "elbow_l": (1071, 1070), "wrist_l": (1110, 1322),
    "hip_r": (785, 1362), "knee_r": (758, 1722), "ankle_r": (756, 2040),
    "hip_l": (966, 1356), "knee_l": (963, 1722), "ankle_l": (951, 2040),
    "ear": (690, 545), "eyes": (924, 527), "book": (1112, 1325),
}
RADIUS = {
    "elbow_r": 45.0, "wrist_r": 34.0, "elbow_l": 39.0, "wrist_l": 33.0,
    "hip_r": 84.0, "hip_l": 64.0, "knee_r": 86.0, "knee_l": 81.0, "ankle_r": 47.0, "ankle_l": 47.0,
}

# Sementes (um ponto dentro de cada região delimitada por contorno).
SEEDS = {
    "hand_l": [(1122, 1397), (1149, 1394), (1102, 1403), (1084, 1404)],
    "arm_r": [(690, 904), (621, 960), (649, 1124)],
    "head": [(811, 612), (858, 448), (1001, 447), (715, 618), (1034, 378), (855, 526)],
    "hair_puff": [(565, 257), (712, 286), (664, 318), (598, 433), (565, 593), (635, 652)],
    "torso": [(920, 848), (986, 877), (750, 807), (1000, 813), (718, 1057), (704, 1152), (730, 1020)],
    "pants": [(868, 1223)],
    "sneaker_r": [(764, 2063), (751, 2090), (750, 2114), (798, 2138), (742, 2171), (682, 2202)],
    "sneaker_l": [(959, 2110), (1002, 2088), (1034, 2101), (1107, 2135), (984, 2165)],
    "sock_r": [(742, 2002), (785, 2028)],
    "sock_l": [(951, 1994), (937, 2036)],
    "neck": [(862, 772)],
    "notebook": [(1121, 1272), (1188, 1147)],
    "arm_l": [(1063, 934), (1079, 1105)],
    "backpack": [(670, 777), (582, 1058), (542, 1059)],
}
FINE_PARTS = ("head", "hair_puff")  # divididos com o limiar do cabelo
# Quem leva o contorno compartilhado: da frente para o fundo, como desenhado.
CLAIM_ORDER = ["hand_l", "arm_r", "head", "hair_puff", "torso", "pants", "sneaker_r", "sneaker_l", "sock_r",
               "sock_l", "neck", "notebook", "arm_l", "backpack"]
WAIST_LINE = [(500, 1139), (700, 1139), (735, 1145), (800, 1158), (880, 1165), (940, 1158), (1000, 1145),
              (1045, 1133), (1300, 1120)]
# A linha do quadril desce no gancho: o traço do cavalo fica com o quadril.
HIP_LINE = [(500, 1362), (785, 1362), (880, 1386), (897, 1408), (912, 1399), (932, 1388), (952, 1378),
            (968, 1368), (977, 1357), (1300, 1356)]
LEG_SPLIT = [(1300, 884), (1405, 892), (1460, 887), (1500, 881), (1545, 874), (1590, 868), (1722, 867),
             (2304, 868)]  # (y, x): à esquerda desta linha é a perna direita dela
KNEE_Y = 1722
# Traço do queixo (mais grosso que os outros): fica inteiro com a cabeça, sem sobrar um risco no pescoço.
CHIN_LINE = [(800, 682), (842, 702), (870, 714), (900, 720), (916, 720), (916, 738), (896, 741), (874, 737),
             (848, 726), (822, 712), (800, 698)]
# Canto entre o contorno da coxa e os dedos: o verde é do caderno e o traço é dos dedos, não da coxa.
NOTEBOOK_NOTCH = [(1069, 1384), (1082, 1384), (1082, 1422), (1069, 1422)]
# Traço escuro de uma peça encostado numa peça da frente: passa para a da frente (senão vira "asa" na peça solta).
BEHIND_LINES = (
    ("neck", "head_base__closed", 14), ("neck", "torso_overalls", 9),
    ("leg_r_shin", "sneaker_r", 4), ("leg_l_shin", "sneaker_l", 4),
    ("arm_l_upper", "torso_overalls", 9), ("arm_l_fore", "torso_overalls", 9), ("arm_l_fore", "hips_overalls", 9),
    ("backpack", "torso_overalls", 8),
)

# ─────────────────────────── Preenchimentos (polígonos no canvas) ───────────────────────────

HIPS_UP = [(718, 1152), (722, 1116), (736, 1094), (800, 1102), (880, 1106), (960, 1102), (1030, 1092),
           (1044, 1130), (1048, 1172), (880, 1182)]
# Topo de cada coxa, escondido sob o quadril (a perna gira por trás do macacão).
THIGH_TOP = {
    "r": [(672, 1392), (677, 1312), (692, 1272), (724, 1248), (772, 1238), (828, 1242), (866, 1264), (886, 1302),
          (893, 1406), (870, 1430), (700, 1430)],
    "l": [(900, 1424), (889, 1392), (893, 1312), (912, 1272), (946, 1248), (990, 1246), (1022, 1264),
          (1040, 1302), (1044, 1380), (1000, 1424)],
}
# Onde a pose idle (braços erguidos) mostra o que a idle_alt esconde sob o braço direito.
HIP_CLONE = [(716, 1164), (706, 1185), (694, 1222), (672, 1285), (657, 1370), (649, 1460), (648, 1565),
             (745, 1565), (762, 1300), (762, 1168)]
BACKPACK_CLONE = [(556, 1132), (600, 1138), (622, 1152), (646, 1164), (668, 1166), (706, 1158), (694, 1220),
                  (674, 1246), (640, 1242), (600, 1226), (568, 1198), (552, 1170)]
BACKPACK_BEHIND = [(596, 806), (650, 782), (712, 764), (756, 778), (774, 838), (772, 950), (764, 1050),
                   (748, 1128), (720, 1180), (696, 1220), (674, 1244), (640, 1240), (600, 1224), (582, 1150),
                   (580, 920)]
TORSO_SIDE = [(712, 774), (694, 832), (686, 902), (690, 990), (700, 1066), (710, 1124), (721, 1150), (780, 1150),
              (788, 802), (752, 766)]
SIDE_SPLIT = [(600, 1064), (700, 1076), (800, 1090)]  # camiseta acima, macacão abaixo
STRAP_BEHIND = [(718, 772), (742, 794), (740, 882), (736, 986), (724, 1076), (714, 1138), (726, 1146),
                (762, 1100), (772, 950), (766, 800), (740, 766)]
# Manga esquerda completa (o lado direito passa por fora da arte visível; o excesso é cortado pelo recorte).
SLEEVE_L_BEHIND = [(1010, 788), (1034, 800), (1064, 846), (1108, 934), (1098, 955), (1074, 966), (1040, 977),
                   (1004, 990), (982, 978), (972, 932), (970, 872), (978, 828), (994, 800)]
SLEEVE_L_HEM = ((990, 981), (1042, 975))
# Coque: centro da bola de cabelo (a metade esquerda, espelhada, completa o lado escondido pela cabeça).
PUFF_CENTER, PUFF_RADIUS = (636, 315), 184.0
NOTEBOOK_OUTLINE = [(958, 1172), (1040, 1150), (1166, 1117), (1176, 1121), (1204, 1113), (1213, 1119),
                    (1249, 1365), (1242, 1377), (1102, 1412), (1003, 1437), (994, 1427)]
EMBLEM = ((1080, 1269), 52.0)
PENCIL_POLY = [(768, 398), (775, 410), (760, 437), (748, 457), (724, 489), (704, 509), (690, 515), (672, 521),
               (660, 533), (648, 547), (640, 563), (630, 579), (614, 591), (599, 587), (595, 570), (604, 553),
               (624, 535), (662, 497), (700, 455), (724, 427), (738, 411), (752, 401)]

# ─────────────────────────── Peças do rig ───────────────────────────
# z: 0 = fundo. parent "root" e "head" são os nós lógicos; os demais são peças.

PIECES = {
    "arm_l_upper": {"z": 10, "parent": "torso_overalls", "pivot": "shoulder_l"},
    "arm_l_fore": {"z": 20, "parent": "arm_l_upper", "pivot": "elbow_l"},
    "prop_seed_notebook": {"z": 25, "parent": "hand_l", "pivot": "book", "folder": EXTRAS_FOLDER},
    "hand_l": {"z": 30, "parent": "arm_l_fore", "pivot": "wrist_l"},
    "backpack": {"z": 40, "parent": "torso_overalls", "pivot": "backpack"},
    "leg_l_shin": {"z": 50, "parent": "leg_l_thigh", "pivot": "knee_l"},
    "sneaker_l": {"z": 60, "parent": "leg_l_shin", "pivot": "ankle_l"},
    "leg_r_shin": {"z": 70, "parent": "leg_r_thigh", "pivot": "knee_r"},
    "sneaker_r": {"z": 80, "parent": "leg_r_shin", "pivot": "ankle_r"},
    "hips_overalls": {"z": 90, "parent": "root", "pivot": "root"},  # na frente das coxas
    "leg_l_thigh": {"z": 85, "parent": "hips_overalls", "pivot": "hip_l"},
    "leg_r_thigh": {"z": 88, "parent": "hips_overalls", "pivot": "hip_r"},
    "neck": {"z": 120, "parent": "torso_overalls", "pivot": "neck"},
    "torso_overalls": {"z": 130, "parent": "hips_overalls", "pivot": "waist"},
    "hair_puff": {"z": 195, "parent": "head", "pivot": "hair_tie"},
    "head_base__closed": {"z": 200, "parent": "torso_overalls", "pivot": "head", "folder": HEADS_FOLDER},
    "pencil": {"z": 210, "parent": "head", "pivot": "ear", "folder": EXTRAS_FOLDER},
    "arm_r_upper": {"z": 220, "parent": "torso_overalls", "pivot": "shoulder_r"},
    "arm_r_fore": {"z": 230, "parent": "arm_r_upper", "pivot": "elbow_r"},
    "hand_r": {"z": 240, "parent": "arm_r_fore", "pivot": "wrist_r"},
}

# ─────────────────────────── Rosto ───────────────────────────
# Traços da pose de referência (apagados sob as expressões).

NEUTRAL = {
    "brow_r": [(786, 482), (800, 460), (830, 441), (862, 432), (892, 435), (902, 448), (899, 464), (862, 466),
               (822, 476), (794, 488)],
    "eye_r": [(784, 500), (812, 492), (830, 482), (860, 481), (886, 495), (898, 520), (894, 548), (872, 566),
              (830, 566), (808, 553), (798, 534), (784, 522)],
    "brow_l": [(968, 440), (996, 430), (1022, 439), (1040, 458), (1040, 476), (1022, 468), (996, 463), (975, 466),
               (964, 452)],
    "eye_l": [(964, 512), (973, 490), (995, 479), (1020, 482), (1036, 500), (1040, 520), (1032, 546), (1012, 564),
              (984, 564), (966, 546), (961, 528)],
    "mouth": [(860, 622), (880, 610), (930, 612), (978, 608), (1002, 622), (1000, 642), (978, 662), (968, 678),
              (950, 688), (915, 688), (893, 674), (876, 656), (858, 640)],
}

# Cada expressão: pose de origem, escala e giro da cabeça até a referência, e os traços traçados na própria pose.
# Cada traço é (âncora na pose, onde a âncora cai na referência, polígonos). "matrix" substitui escala/giro/âncora.
EXPRESSIONS = {
    "speaking": {
        "pose": "learn_explain",
        "matrix": [[1.0052, 0.0033, 18.2829], [-0.0033, 1.0052, -3.8228]],  # alinhamento por pontos (73 pares)
        "eye_r": (None, None, [
            [(762, 478), (780, 458), (810, 442), (845, 435), (869, 444), (875, 458), (869, 469), (840, 467),
             (800, 475), (772, 489)],
            [(763, 516), (786, 500), (808, 487), (838, 485), (861, 494), (873, 512), (875, 534), (867, 558),
             (845, 571), (815, 571), (789, 562), (773, 540), (761, 524)]]),
        "eye_l": (None, None, [
            [(943, 453), (949, 440), (975, 433), (1001, 437), (1013, 452), (1013, 471), (1000, 475), (975, 466),
             (950, 469)],
            [(939, 520), (949, 497), (972, 483), (993, 485), (1009, 498), (1014, 512), (1011, 540), (999, 561),
             (975, 569), (951, 562), (941, 545)]]),
        "mouth": (None, None, [
            [(829, 628), (851, 615), (890, 613), (935, 617), (969, 621), (973, 636), (956, 661), (941, 691),
             (925, 707), (890, 711), (869, 701), (851, 671), (837, 648), (827, 640)]]),
    },
    "encouraging": {
        "pose": "incentive", "scale": 0.92, "turn": 0.0,
        "eye_r": ((801.8, 589.3), (850, 528), [
            [(731, 527), (744, 504), (769, 484), (800, 472), (831, 475), (847, 488), (851, 501), (840, 504),
             (810, 501), (775, 511), (745, 533)],
            [(727, 575), (747, 560), (769, 541), (800, 537), (826, 544), (844, 565), (851, 590), (846, 615),
             (831, 631), (790, 635), (769, 626), (751, 606), (739, 593), (727, 585)]]),
        "eye_l": ((969.3, 585.7), (999, 524), [
            [(939, 488), (949, 477), (975, 469), (996, 475), (1011, 494), (1017, 515), (1004, 513), (988, 501),
             (965, 498), (944, 499)],
            [(933, 575), (941, 554), (961, 539), (985, 534), (1003, 544), (1013, 560), (1013, 585), (1007, 611),
             (988, 626), (960, 629), (943, 613), (935, 595)]]),
        "mouth": ((885, 702), (931, 634), [
            [(797, 694), (820, 681), (850, 689), (890, 683), (935, 687), (967, 691), (971, 700), (951, 721),
             (936, 751), (916, 776), (885, 786), (854, 776), (829, 751), (811, 726), (797, 706)]]),
    },
    "gentle_doubt": {
        "pose": "gentle_doubt", "scale": 0.89, "turn": 6.5,
        "eye_r": ((845.7, 636), (850, 530), [
            [(771, 591), (789, 569), (820, 559), (855, 544), (880, 527), (893, 534), (906, 520), (905, 560),
             (877, 564), (845, 579), (805, 586), (777, 593)],
            [(771, 625), (789, 614), (804, 594), (830, 587), (861, 589), (883, 599), (894, 630), (893, 656),
             (876, 673), (840, 679), (814, 671), (795, 653), (785, 635)]]),
        "eye_l": ((1016, 612), (999, 524), [
            [(967, 510), (974, 491), (995, 479), (1025, 479), (1051, 495), (1061, 523), (1052, 528), (1030, 516),
             (1000, 506), (975, 523)],
            [(975, 590), (984, 569), (999, 555), (1025, 552), (1046, 565), (1057, 582), (1056, 611), (1046, 636),
             (1020, 649), (994, 651), (979, 636), (975, 610)]]),
        "mouth": ((945, 757), (933, 645), [
            [(864, 741), (885, 734), (920, 739), (960, 735), (1000, 727), (1019, 733), (1013, 753), (991, 766),
             (976, 786), (945, 796), (919, 791), (899, 776), (881, 761), (865, 753)]]),
    },
    "victory": {
        "pose": "pose_victory", "scale": 0.86, "turn": 7.0,
        "eye_r": ((763, 689), (850, 530), [
            [(691, 645), (704, 617), (729, 594), (764, 575), (795, 574), (809, 586), (811, 603), (795, 607),
             (765, 605), (730, 621), (699, 649)],
            [(697, 690), (712, 683), (728, 689), (745, 669), (775, 661), (801, 668), (816, 690), (821, 706),
             (808, 713), (790, 699), (765, 691), (742, 697), (722, 716), (705, 704)]]),
        "eye_l": ((943.8, 677.7), (999, 526), [
            [(889, 586), (894, 569), (915, 561), (946, 565), (966, 585), (981, 613), (975, 621), (954, 601),
             (925, 591), (893, 598)],
            [(901, 695), (914, 674), (930, 659), (950, 654), (969, 664), (986, 668), (983, 681), (968, 691),
             (950, 679), (935, 677), (915, 691), (907, 703)]]),
        "mouth": ((862, 786), (931, 634), [
            [(760, 797), (771, 777), (800, 769), (860, 761), (920, 755), (950, 761), (958, 776), (946, 791),
             (931, 841), (906, 871), (891, 891), (860, 896), (829, 886), (804, 861), (784, 831), (769, 806)]]),
    },
    "startled": {
        "pose": "falling", "scale": 0.92, "turn": 8.8,
        "eye_r": ((795.4, 594.6), (850, 528), [
            [(715, 547), (724, 520), (749, 491), (780, 474), (810, 469), (831, 479), (836, 492), (822, 499),
             (790, 497), (755, 513), (725, 549)],
            [(723, 590), (745, 584), (759, 560), (779, 544), (800, 534), (826, 544), (841, 569), (846, 600),
             (836, 626), (810, 639), (785, 637), (759, 623), (744, 602)]]),
        "eye_l": ((953.5, 566), (999, 524), [
            [(911, 470), (914, 457), (935, 449), (961, 452), (976, 464), (989, 491), (975, 489), (960, 479),
             (940, 476), (917, 483)],
            [(919, 560), (924, 539), (940, 521), (961, 514), (979, 524), (993, 545), (997, 570), (991, 591),
             (975, 606), (955, 611), (934, 599), (921, 578)]]),
        "mouth": ((888, 695), (931, 636), [
            [(825, 716), (833, 699), (850, 691), (880, 687), (920, 677), (951, 677), (957, 690), (946, 701),
             (949, 715), (936, 751), (921, 771), (896, 780), (874, 777), (851, 761), (831, 741)]]),
    },
}
MOUTHS = {"closed_smile": None, "open_small": "speaking", "open_wide": "encouraging", "laugh": "victory",
          "round_o": "round_o", "pursed": "gentle_doubt"}
EYES = {"neutral": None, "speaking": "speaking", "victory": "victory", "gentle_doubt": "gentle_doubt",
        "encouraging": "encouraging", "startled": "startled"}
HEADS = {  # cabeça de expressão: (olhos, boca)
    "speaking": ("speaking", "open_small"), "incentive": ("encouraging", "open_wide"),
    "gentle_doubt": ("gentle_doubt", "pursed"), "victory": ("victory", "laugh"),
    "startled": ("startled", "round_o"),
}
HEAD_POSE = {"speaking": "learn_explain", "incentive": "incentive", "gentle_doubt": "gentle_doubt",
             "victory": "pose_victory", "startled": "falling"}
FACE_CROPS = {  # recorte bruto do rosto de cada pose usada
    "learn_explain": (640, 280, 1080, 740), "incentive": (640, 280, 1100, 820),
    "gentle_doubt": (600, 340, 1100, 830), "pose_victory": (600, 480, 1060, 930), "falling": (560, 360, 1040, 820),
}

# ─────────────────────────── Mãos alternativas ───────────────────────────
# "wrist": as duas bordas do punho na pose; "scale": tamanho da pose em relação à referência.

HANDS = {
    "hand_thumbsup_l": {
        "pose": "incentive", "side": "l", "scale": 0.92, "wrist": ((1298, 746), (1330, 830)),
        "poly": [(1298, 746), (1283, 718), (1298, 688), (1322, 652), (1328, 598), (1358, 592), (1391, 606),
                 (1391, 668), (1453, 688), (1469, 742), (1463, 803), (1433, 843), (1380, 853), (1330, 830)]},
    "hand_open_l": {
        "pose": "learn_explain", "side": "l", "scale": 0.99, "wrist": ((1303, 848), (1341, 908)),
        "poly": [(1303, 848), (1302, 818), (1321, 787), (1368, 761), (1388, 735), (1425, 741), (1429, 782),
                 (1403, 799), (1500, 797), (1546, 826), (1549, 862), (1523, 885), (1470, 905), (1430, 919),
                 (1380, 923), (1341, 908)]},
    "hand_spread_l": {
        "pose": "jumping", "side": "l", "scale": 0.94, "wrist": ((1322, 461), (1392, 497)),
        "poly": [(1322, 461), (1305, 420), (1297, 380), (1283, 346), (1289, 321), (1323, 315), (1353, 340),
                 (1366, 362), (1377, 300), (1388, 251), (1421, 245), (1425, 298), (1440, 298), (1455, 261),
                 (1487, 261), (1481, 306), (1482, 316), (1508, 303), (1525, 330), (1499, 370), (1470, 396),
                 (1529, 371), (1541, 395), (1515, 423), (1473, 443), (1445, 483), (1405, 506), (1392, 497)]},
    "hand_fist_r": {
        "pose": "pose_victory", "side": "r", "scale": 0.87, "wrist": ((288, 653), (237, 720)),
        "poly": [(288, 653), (291, 600), (273, 556), (247, 539), (226, 541), (208, 527), (180, 515), (151, 521),
                 (143, 547), (121, 553), (111, 584), (95, 600), (95, 630), (89, 656), (101, 695), (126, 718),
                 (176, 737), (214, 743), (237, 720)]},
}

# ─────────────────────────── O que retocar ou criar ───────────────────────────

RETOUCH = {
    "arm_l_upper": "O lado de dentro do braço, sob o tronco, é sintético: conferir manga, sombra e cotovelo.",
    "arm_l_fore": "O antebraço atrás do caderno não aparece em pose nenhuma: é um tubo pintado em três tons; "
                  "conferir o sombreado e a junção com o cotovelo.",
    "prop_seed_notebook": "A metade esquerda, sob o macacão, e a borda sob os dedos são reconstruídas: redesenhar "
                          "a lombada, o emblema e as folhinhas.",
    "hand_l": "Só os dedos que ficam na frente do caderno: usar sempre com o caderno por baixo; sem ele, trocar "
              "por hand_relaxed_l.",
    "backpack": "O lado escondido pelo braço e pela alça é chapado (o fundo vem da pose idle): pintar volume, "
                "costuras e zíper.",
    "leg_l_shin": "Joelho arredondado e meia sob o tênis são preenchimento: conferir a borda do joelho.",
    "sneaker_l": "",
    "leg_r_shin": "Joelho arredondado e meia sob o tênis são preenchimento: conferir a borda do joelho.",
    "sneaker_r": "",
    "hips_overalls": "Sob o braço direito veio da pose idle e a faixa sob o tronco é chapada: conferir cós, "
                     "costuras e a borda de baixo sobre as coxas.",
    "leg_l_thigh": "O topo arredondado repete o quadril: conferir a emenda no gancho ao girar a perna.",
    "leg_r_thigh": "O topo arredondado repete o quadril: conferir o bolso e o gancho ao girar a perna.",
    "neck": "A parte sob o queixo é sintética (aparece quando a cabeça inclina): conferir a sombra.",
    "torso_overalls": "A lateral sob o braço direito (camiseta, macacão e alça) é chapada: pintar sombra, costura "
                      "e a fivela.",
    "hair_puff": "A parte do coque escondida pela cabeça é chapada: conferir o contorno fofo ao balançar.",
    "head_base__closed": "",
    "pencil": "Recortado da pose idle (só a parte visível, a orelha cobre o meio): conferir a borda sobre o "
              "cabelo.",
    "arm_r_upper": "Ponta do cotovelo sintética: conferir o traço quando o braço dobrar.",
    "arm_r_fore": "Pontas do cotovelo e do punho sintéticas: conferir o traço quando o braço dobrar.",
    "hand_r": "",
    "head_base__open": "Cabeça base com a boca pequena da pose learn_explain: conferir a emenda em volta da boca.",
    "head_speaking": "Rosto da pose learn_explain montado sobre a cabeça base: conferir olhos, sobrancelhas e "
                     "boca.",
    "head_incentive": "Rosto da pose incentive (girado e reduzido) sobre a cabeça base: conferir a emenda da pele.",
    "head_gentle_doubt": "Rosto da pose gentle_doubt sobre a cabeça base: conferir sobrancelha erguida e emenda.",
    "head_victory": "Rosto da pose victory (girado e reduzido) sobre a cabeça base: conferir olhos fechados e boca.",
    "head_startled": "Olhos da pose falling com a boca em O sintética: conferir o conjunto.",
    "eyelid__closed": "Nenhuma pose pisca de olho neutro: pálpebras e cílios desenhados pelo script.",
    "mouth_closed_smile": "",
    "mouth_open_small": "Conferir a emenda da pele (boca da pose learn_explain).",
    "mouth_open_wide": "Conferir a emenda da pele (boca da pose incentive, reduzida).",
    "mouth_laugh": "Conferir a emenda da pele (boca da pose victory, girada e reduzida).",
    "mouth_round_o": "Nenhuma pose tem boca em O: desenho provisório no estilo do traço.",
    "mouth_pursed": "Boca de dúvida da pose gentle_doubt (sorriso torto): redesenhar em biquinho se quiser U.",
    "eyes_neutral": "",
    "eyes_speaking": "Conferir a emenda da pele em volta dos olhos.",
    "eyes_victory": "Olhos fechados de alegria (girados e reduzidos): conferir a nitidez e as sobrancelhas.",
    "eyes_gentle_doubt": "Conferir a sobrancelha erguida e a emenda da pele.",
    "eyes_encouraging": "Conferir a emenda da pele em volta dos olhos.",
    "eyes_startled": "Olhos da pose falling (girados): conferir a nitidez e as sobrancelhas.",
    "hand_thumbsup_l": "Conferir o meio disco do punho.",
    "hand_open_l": "Conferir o meio disco do punho.",
    "hand_spread_l": "Conferir o meio disco do punho.",
    "hand_fist_r": "Conferir o meio disco do punho.",
    "hand_relaxed_l": "Mão direita espelhada (a sombra fica do lado trocado): repintar a luz e o polegar.",
    "glasses": "Opcional (DEC-11): aro tirado do medalhão e haste desenhada pelo script. Só usar se a decisão "
               "for Bia de óculos.",
}
CREATE = {"eyelid__closed", "mouth_round_o", "head_startled"}


def piece_file(name: str) -> str:
    return f"chr_bia_{name}.png"


def parent_name(parent: str) -> str:
    return parent if parent in ("root", "head") else f"chr_bia_{parent}"


def status_of(name: str) -> str:
    if name in CREATE:
        return "criar"
    return "retocar" if RETOUCH[name] else "ok"


def piece_names() -> list[tuple[str, str]]:
    """(pasta, nome) de todas as peças que o script grava."""
    names = [(info.get("folder", PARTS_FOLDER), name) for name, info in PIECES.items()]
    heads = ["head_base__open"] + [f"head_{name}" for name in HEADS] + ["eyelid__closed"]
    heads += [f"mouth_{name}" for name in MOUTHS] + [f"eyes_{name}" for name in EYES]
    names += [(HEADS_FOLDER, name) for name in heads]
    names += [(EXTRAS_FOLDER, name) for name in list(HANDS) + ["hand_relaxed_l", "glasses"]]
    return names


# ─────────────────────────── Imagem ───────────────────────────

@lru_cache(maxsize=None)
def load_pose(pose: str) -> np.ndarray:
    """RGBA nativo da pose, sem o ruído de alfa do recorte (não altera o arquivo)."""
    path = POSES_DIR / f"chr_bia_{pose}.png"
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
    rgba.setflags(write=False)
    return rgba


def regions_thr(rgba: np.ndarray, threshold: float) -> tuple[np.ndarray, np.ndarray]:
    solid = rgba[:, :, 3] > 127
    dark = solid & (base.luminance(rgba) <= threshold)
    labels, _ = ndimage.label(solid & ~dark)
    return labels, dark


def line_y(points: list[tuple[float, float]]) -> np.ndarray:
    xs, ys = zip(*points)
    return np.interp(XX, xs, ys)


def unit(a: tuple[float, float], b: tuple[float, float]) -> tuple[float, float]:
    length = math.hypot(b[0] - a[0], b[1] - a[1])
    return (b[0] - a[0]) / length, (b[1] - a[1]) / length


def along(point: tuple[float, float], direction: tuple[float, float]) -> np.ndarray:
    return (XX - point[0]) * direction[0] + (YY - point[1]) * direction[1]


def ellipse_aa(center, axes, scale: int = 4, size: tuple[int, int] = (W, H)) -> np.ndarray:
    """Cobertura 0..1 de uma elipse alinhada aos eixos."""
    image = Image.new("L", (size[0] * scale, size[1] * scale), 0)
    box = [(center[0] - axes[0]) * scale, (center[1] - axes[1]) * scale,
           (center[0] + axes[0]) * scale, (center[1] + axes[1]) * scale]
    ImageDraw.Draw(image).ellipse(box, fill=255)
    return cv2.resize(np.array(image), size, interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0


def premultiplied_warp(rgba: np.ndarray, matrix, size: tuple[int, int] = (W, H),
                       flags: int = cv2.INTER_CUBIC) -> np.ndarray:
    pre = rgba.astype(np.float32).copy()
    pre[:, :, :3] *= pre[:, :, 3:4] / 255.0
    out = cv2.warpAffine(pre, np.float32(matrix), size, flags=flags, borderValue=(0, 0, 0, 0))
    alpha = np.clip(out[:, :, 3], 0, 255)
    rgb = np.clip(out[:, :, :3] * 255.0 / np.maximum(alpha, 1.0)[:, :, None], 0, 255)
    return np.dstack([rgb, alpha]).astype(np.float32)


def similarity(scale: float, turn: float, source: tuple[float, float], target: tuple[float, float]) -> np.ndarray:
    """Matriz 2x3 que escala e gira (graus, sentido horário na tela) levando `source` a `target`."""
    a, b = scale * math.cos(math.radians(turn)), scale * math.sin(math.radians(turn))
    return np.array([[a, -b, target[0] - (a * source[0] - b * source[1])],
                     [b, a, target[1] - (b * source[0] + a * source[1])]], np.float64)


def apply(matrix: np.ndarray, points: list[tuple[float, float]]) -> list[tuple[float, float]]:
    return [(float(matrix[0, 0] * x + matrix[0, 1] * y + matrix[0, 2]),
             float(matrix[1, 0] * x + matrix[1, 1] * y + matrix[1, 2])) for x, y in points]


def feather_in(region: np.ndarray, width: float) -> np.ndarray:
    """Alfa 0 na borda da região e 1 a `width` px para dentro."""
    distance = cv2.distanceTransform((region > 0.5).astype(np.uint8), cv2.DIST_L2, 5)
    return np.clip(distance / width, 0, 1).astype(np.float32)


def largest_part(mask: np.ndarray) -> np.ndarray:
    labels, count = ndimage.label(mask)
    if count <= 1:
        return mask
    areas = np.bincount(labels.ravel())
    areas[0] = 0
    return labels == areas.argmax()


def finish(piece: np.ndarray, min_island: int = 200) -> np.ndarray:
    out = np.clip(np.round(piece), 0, 255).astype(np.uint8)
    out[out[:, :, 3] < 6] = 0
    labels, count = ndimage.label(out[:, :, 3] > 0)
    if count > 1:
        areas = np.bincount(labels.ravel())
        specks = np.flatnonzero(areas < min_island)
        out[np.isin(labels, specks[specks > 0])] = 0
    return out


# ─────────────────────────── Partição da pose de referência ───────────────────────────

def partition(idle: np.ndarray) -> dict[str, np.ndarray]:
    """Máscaras disjuntas do que se vê de cada parte (cobrem todo pixel com alfa)."""
    coarse, fine = regions_thr(idle, DARK), regions_thr(idle, HAIR_DARK)
    alpha = idle[:, :, 3]
    masks: dict[str, np.ndarray] = {}
    claimed = np.zeros((H, W), bool)
    for name in CLAIM_ORDER:
        labels, dark = fine if name in FINE_PARTS else coarse
        core = base.regions_at(labels, SEEDS[name]) & ~claimed
        grown = base.grow_into(core, dark & ~claimed, 15)
        grown = (cv2.morphologyEx(grown.astype(np.uint8), cv2.MORPH_OPEN, base.ellipse(15)) > 0) | core
        masks[name] = grown & ~claimed
        claimed |= masks[name]

    names = list(masks)
    ids = np.full((H, W), -1, np.int16)
    for index, name in enumerate(names):
        ids[masks[name]] = index
    # Miudezas sem semente (botões, brilhos, sardas): vão para a parte que mais as envolve.
    small, _ = ndimage.label((alpha > 127) & (ids < 0) & ~coarse[1])
    for number, window in enumerate(ndimage.find_objects(small), start=1):
        if window is None:
            continue
        y0, y1 = max(window[0].start - 20, 0), min(window[0].stop + 20, H)
        x0, x1 = max(window[1].start - 20, 0), min(window[1].stop + 20, W)
        blob = small[y0:y1, x0:x1] == number
        votes = ids[y0:y1, x0:x1][base.dilate(blob, 16) & ~blob]
        votes = votes[votes >= 0]
        if len(votes):
            ids[y0:y1, x0:x1][blob] = np.bincount(votes).argmax()
    rest = (alpha > 0) & (ids < 0)
    _, (iy, ix) = ndimage.distance_transform_edt(ids < 0, return_indices=True)
    ids[rest] = ids[iy[rest], ix[rest]]
    return {name: ids == index for index, name in enumerate(names)}


def split_into_pieces(parts: dict[str, np.ndarray]) -> dict[str, np.ndarray]:
    """Cortes medidos (cintura, quadril, gancho, joelhos, cotovelos e punhos) sobre a partição."""
    waist = YY < line_y(WAIST_LINE)
    torso = parts["torso"] | (parts["pants"] & waist)
    lower = parts["pants"] & ~waist
    above_hip = YY < line_y(HIP_LINE)
    ys, xs = zip(*LEG_SPLIT)
    right_side = XX < np.interp(YY, ys, xs)  # perna direita dela (esquerda da tela)
    below_knee = YY >= KNEE_Y
    legs = lower & ~above_hip
    pieces = {
        "torso_overalls": torso,
        "hips_overalls": lower & above_hip,
        "leg_r_thigh": legs & right_side & ~below_knee,
        "leg_r_shin": (legs & right_side & below_knee) | parts["sock_r"],
        "leg_l_thigh": legs & ~right_side & ~below_knee,
        "leg_l_shin": (legs & ~right_side & below_knee) | parts["sock_l"],
        "sneaker_r": parts["sneaker_r"], "sneaker_l": parts["sneaker_l"], "neck": parts["neck"],
        "backpack": parts["backpack"], "hair_puff": parts["hair_puff"], "head_base__closed": parts["head"],
        "prop_seed_notebook": parts["notebook"], "hand_l": parts["hand_l"],
    }
    elbow, wrist = JOINTS["elbow_r"], JOINTS["wrist_r"]
    past_elbow = base.beyond(elbow, wrist)
    past_wrist = base.beyond(wrist, (2 * wrist[0] - elbow[0], 2 * wrist[1] - elbow[1]))
    pieces["arm_r_upper"] = parts["arm_r"] & ~past_elbow
    pieces["arm_r_fore"] = parts["arm_r"] & past_elbow & ~past_wrist
    pieces["hand_r"] = parts["arm_r"] & past_wrist
    past_elbow = base.beyond(JOINTS["elbow_l"], JOINTS["wrist_l"])
    pieces["arm_l_upper"] = parts["arm_l"] & ~past_elbow
    pieces["arm_l_fore"] = parts["arm_l"] & past_elbow
    return pieces


def tidy(pieces: dict[str, np.ndarray], lum: np.ndarray, rgba: np.ndarray) -> dict[str, np.ndarray]:
    """Limpa os recortes trocando pixels de dono (a montagem em repouso não muda): rabichos de traço que sobraram
    da vizinha, traço encostado numa peça da frente e ilhas soltas."""
    names = list(pieces)
    ids = np.full(lum.shape, -1, np.int16)
    for index, name in enumerate(names):
        ids[pieces[name]] = index

    def hand_over(mask: np.ndarray, index: int, reach: float) -> None:
        """Passa `mask` (da peça `index`) para a vizinha mais próxima, se houver uma a até `reach` px."""
        if not mask.any():
            return
        distance, (iy, ix) = ndimage.distance_transform_edt((ids < 0) | (ids == index), return_indices=True)
        move = mask & (distance <= reach)
        ids[move] = ids[iy[move], ix[move]]

    # O braço direito fica na frente do tronco: leva o próprio traço inteiro, mesmo onde encosta em outros, e a
    # borda é alisada (sem o serrilhado da divisão).
    for name in ("arm_r_upper", "arm_r_fore"):
        index = names.index(name)
        inner = (ids == index) & (lum > DARK)
        behind = (ids == names.index("torso_overalls")) | (ids == names.index("backpack"))
        ids[base.dilate(inner, 11) & behind & (lum <= DARK)] = index
        smooth = cv2.GaussianBlur((ids == index).astype(np.float32), (0, 0), 2.5) > 0.5
        behind = (ids == names.index("torso_overalls")) | (ids == names.index("backpack"))
        ids[smooth & behind & (lum <= DARK)] = index
        hand_over((ids == index) & ~smooth & (lum <= DARK), index, 3.0)
    # Sobra de antialias do traço da peça da frente (riscos pontilhados na de trás): volta para a da frente.
    order = sorted(names, key=lambda item: PIECES[item]["z"])
    for position, name in enumerate(order):
        higher = np.isin(ids, [names.index(other) for other in order[position + 1:]])
        own = ids == names.index(name)
        clean = own & (lum > DARK) & ~base.dilate(higher, 4)
        blend = np.zeros_like(own)
        if clean.any():
            _, (iy, ix) = ndimage.distance_transform_edt(~clean, return_indices=True)
            blend = own & (lum[iy, ix] - lum > 20.0) & base.dilate(higher, 2)
        rim = blend | (own & (lum <= DARK) & base.dilate(higher, 3))
        if rim.any():
            _, (iy, ix) = ndimage.distance_transform_edt(~higher, return_indices=True)
            ids[rim] = ids[iy[rim], ix[rim]]
    for lower, front, reach in BEHIND_LINES:
        near = base.dilate(ids == names.index(front), reach)
        ids[(ids == names.index(lower)) & (lum <= DARK) & near] = names.index(front)
    for index, name in enumerate(names):
        threshold = HAIR_DARK if name in ("head_base__closed", "hair_puff") else DARK
        if name == "head_base__closed":
            threshold = np.where(YY < 640, HAIR_DARK, DARK)  # do queixo para baixo não há cabelo
        inner = (ids == index) & (lum > threshold)
        if inner.any():
            far = cv2.distanceTransform((~inner).astype(np.uint8), cv2.DIST_L2, 5)
            width = 12.0 if name.startswith("arm_") else 13.0  # espessura do traço da própria peça
            hand_over((ids == index) & ~inner & (far > width), index, 9.0)
    ids[(ids == names.index("neck")) & (lum <= DARK) & base.poly(CHIN_LINE)] = names.index("head_base__closed")
    # Verde no quadril ou na coxa só pode ser o caderno aparecendo pela borda.
    notebook = names.index("prop_seed_notebook")
    front = (ids == names.index("hips_overalls")) | (ids == names.index("leg_l_thigh"))
    colour = rgba.astype(np.int16)
    greenish = (colour[:, :, 1] > colour[:, :, 0] + 8) & (colour[:, :, 1] >= colour[:, :, 2])
    ids[front & greenish & base.dilate(ids == notebook, 6)] = notebook
    notch = base.poly(NOTEBOOK_NOTCH) & (front | (ids == notebook))
    ids[notch & (lum <= DARK)] = names.index("hand_l")
    ids[notch & (lum > DARK)] = notebook
    for index, name in enumerate(names):
        labels, count = ndimage.label(ids == index)
        if count > 1:
            areas = np.bincount(labels.ravel())
            areas[0] = 0
            small = np.flatnonzero((areas > 0) & (areas < 500))
            small = small[small != areas.argmax()]
            hand_over(np.isin(labels, small), index, 6.0)
    return {name: ids == index for index, name in enumerate(names)}


# ─────────────────────────── Camadas do corpo ───────────────────────────

class Body:
    def __init__(self) -> None:
        self.idle = load_pose(REF_POSE)
        self.lum = base.luminance(self.idle)
        self.alpha = self.idle[:, :, 3]
        self.vis = tidy(split_into_pieces(partition(self.idle)), self.lum, self.idle)
        line = (self.lum <= 12) & (self.alpha > 250)
        self.line_rgb = np.median(self.idle[:, :, :3][line], axis=0).astype(np.float32)

    def cover_above(self, name: str) -> np.ndarray:
        """Pixels que, em repouso, ficam escondidos por uma peça de z maior (o lápis não conta: não está na pose)."""
        z = PIECES[name]["z"]
        out = np.zeros((H, W), bool)
        for other, mask in self.vis.items():
            if PIECES[other]["z"] > z:
                out |= mask
        return out & (self.alpha > 250)

    def visible_layer(self, name: str) -> np.ndarray:
        """Arte original da peça, com antialias nos cortes internos e sem sobra escura da peça vizinha."""
        mask = self.vis[name]
        rgb = self.idle[:, :, :3].astype(np.float32).copy()
        above = self.cover_above(name)
        near_above = mask & base.dilate(above, 3) & (self.lum > DARK)
        clean = mask & ~base.dilate(above, 4) & (self.lum > DARK)
        if near_above.any() and clean.any():
            _, (iy, ix) = ndimage.distance_transform_edt(~clean, return_indices=True)
            dirty = near_above & ((self.lum < 100) & (self.lum[iy, ix] - self.lum > 30))
            rgb[dirty] = rgb[iy[dirty], ix[dirty]]
        soft = np.clip((cv2.GaussianBlur(mask.astype(np.float32), (0, 0), 0.9) - 0.08) / 0.42, 0.0, 1.0)
        fringe = (soft > 0) & ~mask & ~above & (self.alpha > 250)
        _, (iy, ix) = ndimage.distance_transform_edt(~mask, return_indices=True)
        rgb[fringe] = rgb[iy[fringe], ix[fringe]]
        out_alpha = np.where(mask, self.alpha.astype(np.float32) / 255.0, 0.0)
        out_alpha[fringe] = soft[fringe]
        return base.layer(rgb, out_alpha)

    def under(self, synth: np.ndarray, name: str, extra: np.ndarray | None = None) -> np.ndarray:
        """Restringe um preenchimento ao que está coberto em repouso (não muda a montagem)."""
        allow = self.cover_above(name) | self.vis[name]
        if extra is not None:
            allow |= extra
        out = synth.copy()
        out[:, :, 3] *= allow
        return out

    def clone(self, polygon) -> np.ndarray:
        """Pixels da pose idle (mesmo desenho, braços erguidos) dentro do polígono."""
        out = load_pose("pose_idle").astype(np.float32).copy()
        out[:, :, 3] *= base.poly_aa(polygon)
        return out

    def paint(self, shape: np.ndarray, colors: np.ndarray, name: str) -> np.ndarray:
        """Forma sintética: cores lisas `colors` e contorno na borda externa de (forma ∪ visível)."""
        visible = self.vis[name]
        return base.paint_shape(np.clip(colors, 0, 255).astype(np.uint8), shape, np.ones_like(visible), visible,
                                self.line_rgb)

    def tones(self, known: np.ndarray, sigma: float) -> np.ndarray:
        return base.spread_tones(self.idle, base.erode(known, 2), sigma)

    # ── juntas do braço ──

    def joint_disc(self, parent: str, joint: str, toward: tuple[float, float], sample: tuple[float, float],
                   sample_r: float) -> np.ndarray:
        """Semicírculo com contorno na ponta da peça pai: a peça filha gira dentro dele."""
        p, u = JOINTS[joint], unit(JOINTS[joint], toward)
        radius = RADIUS[joint]
        disc = base.limb_capsule(self.idle, p, (p[0] + u[0] * 0.6, p[1] + u[1] * 0.6), radius, radius, sample,
                                 sample_r, self.line_rgb)
        disc[:, :, 3] *= (along(p, u) >= -3.0) | self.vis[parent]
        round_end = (along(p, u) >= -3.0) & (np.hypot(XX - p[0], YY - p[1]) <= radius + 1.0)
        return self.under(disc, parent, round_end)

    def joint_cap(self, parent: str, child: str, joint: str, toward: tuple[float, float],
                  sample: tuple[float, float], sample_r: float) -> np.ndarray:
        """Meio disco sem traço da peça filha, para o lado do pai, com a própria pele da pose."""
        p, u = JOINTS[joint], unit(JOINTS[joint], toward)
        radius = RADIUS[joint] - 9.0
        cap = base.limb_capsule(self.idle, p, (p[0] + u[0] * 0.6, p[1] + u[1] * 0.6), radius, radius, sample,
                                sample_r, self.line_rgb, outline=False)
        skin = self.vis[parent] & (self.lum > 60) & (self.alpha > 250)
        cap[skin, :3] = self.idle[skin, :3]
        cap[:, :, 3] *= (along(p, u) <= 2.0) & (skin | self.cover_above(child))
        return cap

    # ── preenchimentos ──

    def fill_backpack(self) -> np.ndarray:
        visible = self.vis["backpack"]
        colors = self.tones(visible & (self.lum > 45) & (self.lum < 110) & (self.alpha > 250), 30.0)
        synth = self.paint(base.poly_aa(BACKPACK_BEHIND), colors, "backpack")
        behind = self.clone(BACKPACK_CLONE)
        rgb = behind[:, :, :3]
        overalls = (rgb[:, :, 0] > 150) & (rgb[:, :, 1] > 95) & (rgb[:, :, 2] < 110)
        behind[:, :, 3] *= ~base.dilate(overalls, 2)
        return self.under(base.over(synth, behind), "backpack")

    def fill_torso(self) -> np.ndarray:
        visible = self.vis["torso_overalls"]
        rgb = self.idle[:, :, :3].astype(np.int16)
        solid = visible & (self.alpha > 250)
        shirt = solid & (rgb[:, :, 2] - rgb[:, :, 1] > 40) & (rgb[:, :, 0] - rgb[:, :, 1] > 25) & (self.lum > 60)
        cloth = solid & (self.lum > 150)
        maroon = solid & (rgb[:, :, 0] - rgb[:, :, 1] > 60) & (self.lum > 45) & (self.lum < 100) & (XX < 830)
        split = line_y(SIDE_SPLIT)
        below = np.clip(YY - split + 0.5, 0.0, 1.0)[:, :, None]
        colors = self.tones(shirt, 25.0) * (1.0 - below) + self.tones(cloth, 25.0) * below
        side = base.poly_aa(TORSO_SIDE)
        synth = self.paint(side, colors, "torso_overalls")
        hem = np.clip(7.5 - np.abs(YY - split), 0.0, 1.0) * (side > 0.5)
        synth = base.over(synth, base.layer(np.zeros((H, W, 3), np.float32) + self.line_rgb, hem))
        strap = base.paint_shape(np.clip(self.tones(maroon, 20.0), 0, 255).astype(np.uint8),
                                 base.poly_aa(STRAP_BEHIND), np.ones_like(visible), visible, self.line_rgb)
        return self.under(base.over(synth, strap), "torso_overalls")

    def fill_hips(self) -> np.ndarray:
        visible = self.vis["hips_overalls"]
        colors = self.tones(visible & (self.lum > 150) & (self.alpha > 250), 24.0)
        synth = self.paint(base.poly_aa(HIPS_UP), colors, "hips_overalls")
        side = self.clone(HIP_CLONE)  # sob o braço vale a pose idle
        side[:, :, 3] *= YY < line_y(HIP_LINE) + 4.0
        return self.under(base.over(synth, side), "hips_overalls")

    def knee_cap(self, side: str) -> np.ndarray:
        """Sobra redonda da coxa abaixo do joelho: os próprios pixels da canela (em repouso nada muda)."""
        p, u = JOINTS[f"knee_{side}"], unit(JOINTS[f"knee_{side}"], JOINTS[f"ankle_{side}"])
        disc = base.disc_aa(p, RADIUS[f"knee_{side}"] - 18.0) * (along(p, u) >= -6.0)
        art = self.vis[f"leg_{side}_shin"] & (self.alpha > 250)
        return base.layer(self.idle[:, :, :3].astype(np.float32), disc * art)

    def fill_thigh(self, side: str) -> np.ndarray:
        name = f"leg_{side}_thigh"
        visible = self.vis[name]
        cloth = visible & (self.lum > 110) & (self.alpha > 250) & (YY < 1520)
        shape = base.poly_aa(THIGH_TOP[side])
        colors = base.inpaint_from(self.idle[:, :, :3], base.erode(cloth, 3), shape > 0, smooth=3.0)
        top = self.under(base.paint_shape(colors, shape, np.ones_like(visible), visible, self.line_rgb), name)
        if side == "r":
            below = self.clone(HIP_CLONE)  # o que a mão direita cobre vem da pose idle
            below[:, :, 3] *= (YY >= line_y(HIP_LINE) - 8.0) & (self.cover_above(name) | visible)
            top = base.over(top, below)
        return base.over(top, self.knee_cap(side))

    def sock(self, side: str) -> np.ndarray:
        """Meia abaixo da boca do tênis (só aparece quando o tornozelo dobra)."""
        ankle, u = JOINTS[f"ankle_{side}"], unit(JOINTS[f"knee_{side}"], JOINTS[f"ankle_{side}"])
        top = (ankle[0] - u[0] * 40.0, ankle[1] - u[1] * 40.0)
        end = (ankle[0] + u[0] * 6.0, ankle[1] + u[1] * 6.0)
        sample = (ankle[0] - u[0] * 14.0, ankle[1] - u[1] * 14.0)
        radius = RADIUS[f"ankle_{side}"]
        return base.limb_capsule(self.idle, top, end, radius, radius, sample, radius, self.line_rgb)

    def fill_shin(self, side: str) -> np.ndarray:
        name = f"leg_{side}_shin"
        knee, u = JOINTS[f"knee_{side}"], unit(JOINTS[f"knee_{side}"], JOINTS[f"ankle_{side}"])
        visible = self.vis[name]
        colors = self.tones(visible & (self.lum > 150) & (self.alpha > 250) & (YY < KNEE_Y + 160), 20.0)
        radius = RADIUS[f"knee_{side}"]
        shape = base.capsule_aa(knee, (knee[0] + u[0] * 34.0, knee[1] + u[1] * 34.0), radius)
        knee_end = self.paint(shape * (along(knee, u) <= 40.0), colors, name)
        return self.under(base.over(self.sock(side), knee_end), name)

    def fill_neck(self) -> np.ndarray:
        capsule = base.limb_capsule(self.idle, (851, 652), (858, 798), 58.0, 58.0, (850, 778), 64.0, self.line_rgb)
        return self.under(capsule, "neck")

    def fill_hair(self) -> np.ndarray:
        """Bola de cabelo completa sob a cabeça: a metade esquerda do coque, espelhada, sobre um miolo liso."""
        visible = self.vis["hair_puff"]
        rgb = self.idle[:, :, :3].astype(np.int16)
        plain = (rgb.max(axis=2) - rgb.min(axis=2)) < 45  # sem as fitas
        tone = np.median(self.idle[:, :, :3][visible & plain & (self.lum > 17) & (self.alpha > 250)], axis=0)
        core = base.layer(np.zeros((H, W, 3), np.float32) + tone, base.disc_aa(PUFF_CENTER, PUFF_RADIUS))
        columns = 2 * PUFF_CENTER[0] - np.arange(W)
        inside = (columns >= 0) & (columns < W)
        ribbons = base.dilate(visible & ~plain, 16)
        half = self.idle.astype(np.float32).copy()
        half[:, :, 3] *= visible & plain & ~ribbons & (XX < PUFF_CENTER[0]) & (YY < PUFF_CENTER[1] + PUFF_RADIUS + 36)
        mirrored = np.zeros_like(half)
        mirrored[:, inside] = half[:, columns[inside]]
        return self.under(base.over(core, mirrored), "hair_puff")

    def fill_arm_l_upper(self) -> np.ndarray:
        elbow = JOINTS["elbow_l"]
        radius = RADIUS["elbow_l"]
        arm = base.limb_capsule(self.idle, (1036, 950), elbow, radius, radius, (1080, 1114), 40.0, self.line_rgb)
        rgb = self.idle[:, :, :3].astype(np.int16)
        purple = (self.vis["arm_l_upper"] & (rgb[:, :, 2] - rgb[:, :, 1] > 40) & (self.lum > 60)
                  & (self.alpha > 250))
        sleeve = self.paint(base.poly_aa(SLEEVE_L_BEHIND), self.tones(purple, 25.0), "arm_l_upper")
        hem = base.capsule_aa(*SLEEVE_L_HEM, 5.5) * base.poly_aa(SLEEVE_L_BEHIND)
        sleeve = base.over(sleeve, base.layer(np.zeros((H, W, 3), np.float32) + self.line_rgb, hem))
        return self.under(base.over(arm, sleeve), "arm_l_upper")

    def fill_arm_l_fore(self) -> np.ndarray:
        elbow, wrist = JOINTS["elbow_l"], JOINTS["wrist_l"]
        tube = base.limb_capsule(self.idle, elbow, wrist, RADIUS["elbow_l"], RADIUS["wrist_l"] + 2.0,
                                 (1080, 1112), 40.0, self.line_rgb)
        tube[:, :, 3] *= along(elbow, unit(elbow, wrist)) >= -1.0  # acima do cotovelo vale o meio disco
        cap = self.joint_cap("arm_l_upper", "arm_l_fore", "elbow_l", wrist, (1076, 1108), 41.0)
        return base.over(self.under(tube, "arm_l_fore"), cap)

    def fill_notebook(self) -> np.ndarray:
        name = "prop_seed_notebook"
        visible = self.vis[name]
        rgb = self.idle[:, :, :3].astype(np.int16)
        solid = visible & (self.alpha > 250)
        cover = solid & (rgb[:, :, 1] - rgb[:, :, 0] > 15) & (self.lum > 90) & (self.lum < 130)
        light = solid & (rgb[:, :, 1] > 180) & (rgb[:, :, 0] > 120) & (rgb[:, :, 2] < 130)
        line = solid & (rgb[:, :, 1] >= rgb[:, :, 0]) & (self.lum < 60)
        line_rgb = np.median(self.idle[:, :, :3][line], axis=0).astype(np.float32)
        colors = self.tones(cover, 40.0)
        # A capa escondida continua a sombra do corpo que já aparece na borda visível.
        shade = np.clip((1062.0 + (YY - 1180.0) * 0.1875 - XX) / 2.0 + 0.5, 0.0, 1.0)[:, :, None]
        colors += (colors * 0.74 - colors) * shade
        shape = base.poly_aa(NOTEBOOK_OUTLINE)
        fingers = base.dilate(self.vis["hand_l"], 6) & (shape > 0)  # sob os dedos, a cor vizinha da capa
        near = base.inpaint_from(self.idle[:, :, :3], base.erode(cover, 2), fingers, smooth=3.0)
        colors[fingers] = near[fingers]
        synth = base.paint_shape(np.clip(colors, 0, 255).astype(np.uint8), shape, np.ones_like(visible), visible,
                                 line_rgb, line_w=12.0)
        center, radius = EMBLEM
        ring = base.disc_aa(center, radius) * (shape > 0.99)
        synth = base.over(synth, base.layer(np.zeros((H, W, 3), np.float32) + line_rgb, ring))
        fill = base.disc_aa(center, radius - 6.0) * (shape > 0.99)
        tone = np.median(self.idle[:, :, :3][light], axis=0).astype(np.float32)
        synth = base.over(synth, base.layer(tone * (1.0 - 0.26 * shade), fill))
        spine = base.capsule_aa((988, 1176), (1024, 1420), 3.5) * (shape > 0.99)
        synth = base.over(synth, base.layer(np.zeros((H, W, 3), np.float32) + line_rgb, spine))
        return self.under(synth, name)

    def completion(self, name: str) -> np.ndarray | None:
        """Camada que vai por BAIXO da arte visível."""
        elbow_r, wrist_r = JOINTS["elbow_r"], JOINTS["wrist_r"]
        fore_sample = (elbow_r[0] + (wrist_r[0] - elbow_r[0]) * 0.4, elbow_r[1] + (wrist_r[1] - elbow_r[1]) * 0.4)
        wrist_sample = (648.0, 1270.0)
        builders = {
            "backpack": self.fill_backpack,
            "torso_overalls": self.fill_torso,
            "hips_overalls": self.fill_hips,
            "neck": self.fill_neck,
            "hair_puff": self.fill_hair,
            "leg_r_thigh": lambda: self.fill_thigh("r"),
            "leg_l_thigh": lambda: self.fill_thigh("l"),
            "leg_r_shin": lambda: self.fill_shin("r"),
            "leg_l_shin": lambda: self.fill_shin("l"),
            "arm_l_upper": self.fill_arm_l_upper,
            "arm_l_fore": self.fill_arm_l_fore,
            "prop_seed_notebook": self.fill_notebook,
            "arm_r_upper": lambda: self.joint_disc("arm_r_upper", "elbow_r", wrist_r, fore_sample, 43.0),
            "arm_r_fore": lambda: base.over(
                self.joint_disc("arm_r_fore", "wrist_r", (642, 1400), wrist_sample, 36.0),
                self.joint_cap("arm_r_upper", "arm_r_fore", "elbow_r", wrist_r, fore_sample, 43.0)),
            "hand_r": lambda: self.joint_cap("arm_r_fore", "hand_r", "wrist_r", (642, 1400), wrist_sample, 36.0),
        }
        return builders[name]() if name in builders else None

    def build(self, name: str) -> np.ndarray:
        visible = self.visible_layer(name)
        below = self.completion(name)
        if below is not None:
            # no antialias da silhueta externa o preenchimento não pode engrossar a borda da arte
            rim = self.vis[name] & (self.alpha < 250) & ~self.cover_above(name)
            below[rim, 3] = 0
        return finish(visible if below is None else base.over(below, visible))


# ─────────────────────────── Rosto ───────────────────────────

class Face:
    def __init__(self, body: Body, head: np.ndarray) -> None:
        self.body = body
        self.idle = body.idle.astype(np.float32)
        self.head = head.astype(np.float32)  # cabeça base (canvas inteiro)
        filled = ndimage.binary_fill_holes(body.vis["head_base__closed"])
        inner = base.erode(filled, 11) & (body.alpha > 250)
        self.inner = cv2.GaussianBlur(inner.astype(np.float32), (0, 0), 1.2)

    def color_match(self, src: np.ndarray, region: np.ndarray) -> np.ndarray:
        """Ajusta a pele de `src` à da referência pela diferença medida num anel em volta da região."""
        ring = base.dilate(region, 14) & ~region
        diff = self.idle[:, :, :3] - src[:, :, :3]
        lum_ref, lum_src = base.luminance(self.idle), base.luminance(src)
        ok = (ring & (lum_ref > 70) & (lum_src > 70) & (np.abs(diff).max(axis=2) < 50)
              & (self.idle[:, :, 3] > 250) & (src[:, :, 3] > 250))
        if not ok.any():
            return src[:, :, :3]
        field = base.spread_tones(diff, ok, 22.0)
        weight = np.clip((lum_src - 55.0) / 40.0, 0.0, 1.0) * np.clip((215.0 - lum_src) / 30.0, 0.0, 1.0)
        return np.clip(src[:, :, :3] + field * weight[:, :, None], 0, 255)

    def clean(self, polygons, grow: int = 6) -> np.ndarray:
        """Retalho de pele lisa que apaga os traços neutros sob uma expressão."""
        mask = np.zeros((H, W), bool)
        for points in polygons:
            mask |= base.poly_aa(points) > 0.5
        erase = base.dilate(mask, grow)
        rgb = self.idle[:, :, :3].astype(np.int16)
        lum = base.luminance(self.idle)
        skin = (base.dilate(erase, 26) & ~base.dilate(erase, 3) & (lum > 70) & (lum < 150)
                & (rgb[:, :, 0] - rgb[:, :, 2] > 40) & (self.idle[:, :, 3] > 250))
        fill = base.spread_tones(self.idle, skin, 14.0)
        soft = cv2.GaussianBlur(base.dilate(erase, 2).astype(np.float32), (0, 0), 1.6)
        return base.layer(fill, soft * self.inner)

    def matrix(self, expression: str, feature: str) -> np.ndarray:
        spec = EXPRESSIONS[expression]
        if "matrix" in spec:
            return np.array(spec["matrix"], np.float64)
        source, target, _ = spec[feature]
        return similarity(spec["scale"], spec["turn"], source, target)

    def feature(self, expression: str, feature: str) -> np.ndarray:
        """Traço da expressão trazido da pose para o lugar do traço neutro."""
        spec = EXPRESSIONS[expression]
        matrix = self.matrix(expression, feature)
        src = premultiplied_warp(load_pose(spec["pose"]), matrix)
        region = np.zeros((H, W), np.float32)
        for points in spec[feature][2]:
            region = np.maximum(region, base.poly_aa(apply(matrix, points)))
        rgb = self.color_match(src, region > 0.5)
        alpha = feather_in(region, 5.0) * self.inner * (src[:, :, 3] / 255.0)
        return base.layer(rgb, alpha)

    def neutral(self, names) -> np.ndarray:
        region = np.zeros((H, W), np.float32)
        for name in names:
            mask = base.dilate(base.poly_aa(NEUTRAL[name]) > 0.5, 7)
            region = np.maximum(region, mask.astype(np.float32))
        return base.layer(self.idle[:, :, :3], feather_in(region, 6.0) * self.inner)

    def eyes(self, name: str) -> np.ndarray:
        expression = EYES[name]
        if expression is None:
            return self.neutral(("brow_r", "eye_r", "brow_l", "eye_l"))
        out = self.clean([NEUTRAL[key] for key in ("brow_r", "eye_r", "brow_l", "eye_l")])
        for feature in ("eye_r", "eye_l"):
            out = base.over(out, self.feature(expression, feature))
        return out

    def mouth(self, name: str) -> np.ndarray:
        expression = MOUTHS[name]
        if expression is None:
            return self.neutral(("mouth",))
        clean = self.clean([NEUTRAL["mouth"]], grow=4)
        if expression == "round_o":
            return base.over(clean, self.round_o())
        return base.over(clean, self.feature(expression, "mouth"))

    def round_o(self) -> np.ndarray:
        """Boca em O: nenhuma pose tem essa forma; desenho provisório no estilo do traço."""
        ss, ox, oy = 4, 860, 590
        image = Image.new("RGBA", (150 * ss, 130 * ss), (0, 0, 0, 0))

        def box(cx, cy, rx, ry):
            return [(cx - rx - ox) * ss, (cy - ry - oy) * ss, (cx + rx - ox) * ss, (cy + ry - oy) * ss]

        line = tuple(int(v) for v in self.body.line_rgb) + (255,)
        ImageDraw.Draw(image).ellipse(box(933, 650, 27, 31), fill=line)
        inner = Image.new("RGBA", image.size, (0, 0, 0, 0))
        draw = ImageDraw.Draw(inner)
        draw.ellipse(box(933, 650, 19, 23), fill=(92, 32, 34, 255))
        draw.ellipse(box(933, 668, 16, 10), fill=(196, 94, 88, 255))
        clip = Image.new("L", image.size, 0)
        ImageDraw.Draw(clip).ellipse(box(933, 650, 19, 23), fill=255)
        image.paste(inner, (0, 0), clip)
        ImageDraw.Draw(image).arc(box(933, 672, 21, 17), 40, 140, fill=(112, 44, 36, 255), width=6 * ss)
        small = np.array(image.resize((150, 130), Image.LANCZOS)).astype(np.float32)
        out = np.zeros((H, W, 4), np.float32)
        out[oy:oy + 130, ox:ox + 150] = small
        return out

    def eyelid(self) -> np.ndarray:
        """Pálpebras fechadas (piscar): pele sobre os olhos neutros e cílios desenhados."""
        clean = self.clean([NEUTRAL["eye_r"], NEUTRAL["eye_l"]], grow=5)
        ss, ox, oy = 4, 760, 470
        image = Image.new("RGBA", (300 * ss, 130 * ss), (0, 0, 0, 0))
        draw = ImageDraw.Draw(image)

        def stroke(p0, p1, p2, width, color, steps=40):
            t = np.linspace(0.0, 1.0, steps)[:, None]
            curve = ((1 - t) ** 2 * np.array(p0, float) + 2 * (1 - t) * t * np.array(p1, float)
                     + t ** 2 * np.array(p2, float))
            for i in range(len(curve) - 1):
                w = width * (0.4 + 0.6 * math.sin(math.pi * (i + 0.5) / len(curve)))
                a, b = tuple((curve[i] - (ox, oy)) * ss), tuple((curve[i + 1] - (ox, oy)) * ss)
                draw.line([a, b], fill=color, width=int(round(w * ss)))
                r = w * ss / 2
                draw.ellipse([b[0] - r, b[1] - r, b[0] + r, b[1] + r], fill=color)

        dark = tuple(int(v) for v in self.body.line_rgb) + (255,)
        shade = (112, 44, 36, 255)
        stroke((800, 530), (843, 566), (890, 532), 13, dark)
        stroke((970, 526), (1000, 556), (1029, 524), 11, dark)
        stroke((808, 534), (798, 540), (788, 543), 7, dark, 16)
        stroke((816, 543), (808, 553), (800, 557), 6, dark, 16)
        stroke((1024, 530), (1031, 535), (1036, 538), 6, dark, 16)
        stroke((808, 504), (842, 490), (878, 502), 5, shade)
        stroke((978, 500), (1000, 490), (1022, 499), 4, shade)
        small = np.array(image.resize((300, 130), Image.LANCZOS)).astype(np.float32)
        lines = np.zeros((H, W, 4), np.float32)
        lines[oy:oy + 130, ox:ox + 300] = small
        return base.over(clean, lines)

    def head_with(self, eyes: np.ndarray | None, mouth: np.ndarray | None) -> np.ndarray:
        out = self.head
        for patch in (eyes, mouth):
            if patch is not None:
                out = base.over(out, patch)
        return out


# ─────────────────────────── Mãos e adereços ───────────────────────────

def cut_hand(spec: dict) -> tuple[np.ndarray, tuple[float, float], tuple[float, float]]:
    """Mão da pose com um meio disco do antebraço real além do punho (junta). Devolve a camada no canvas da pose,
    o centro do punho e a direção do punho para a mão."""
    src = load_pose(spec["pose"]).astype(np.float32)
    (x1, y1), (x2, y2) = spec["wrist"]
    center = ((x1 + x2) / 2.0, (y1 + y2) / 2.0)
    radius = math.hypot(x2 - x1, y2 - y1) / 2.0
    normal = (-(y2 - y1) / (2.0 * radius), (x2 - x1) / (2.0 * radius))
    centroid = np.mean(np.array(spec["poly"], np.float64), axis=0)
    if (centroid[0] - center[0]) * normal[0] + (centroid[1] - center[1]) * normal[1] < 0:
        normal = (-normal[0], -normal[1])
    hand = base.poly_aa(spec["poly"]) * (along(center, normal) >= -2.0)
    cap = base.disc_aa(center, radius + 1.0) * (along(center, normal) <= 2.0)
    out = src.copy()
    out[:, :, 3] *= np.maximum(hand, cap)
    out[:, :, 3] *= largest_part(out[:, :, 3] > 0)
    return out, center, normal


def scaled_crop(piece: np.ndarray, scale: float) -> tuple[np.ndarray, int, int]:
    """Recorte justo da peça, reescalado para o tamanho da pose de referência, com a margem padrão."""
    ys, xs = np.nonzero(piece[:, :, 3] > 0.5)
    x0, y0, x1, y1 = int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1
    crop = piece[y0:y1, x0:x1].copy()
    crop[:, :, :3] *= crop[:, :, 3:4] / 255.0
    if abs(scale - 1.0) > 1e-3:
        method = cv2.INTER_AREA if scale < 1 else cv2.INTER_CUBIC
        crop = cv2.resize(crop, None, fx=scale, fy=scale, interpolation=method)
    alpha = np.clip(crop[:, :, 3], 0, 255)
    crop[:, :, :3] = np.clip(crop[:, :, :3] * 255.0 / np.maximum(alpha, 1.0)[:, :, None], 0, 255)
    crop[:, :, 3] = alpha
    out = np.zeros((crop.shape[0] + 2 * MARGIN, crop.shape[1] + 2 * MARGIN, 4), np.float32)
    out[MARGIN:-MARGIN, MARGIN:-MARGIN] = crop
    return finish(out), x0, y0


def build_pencil(body: Body) -> np.ndarray:
    """Lápis na orelha: o que a pose idle tem a mais que a idle_alt (mesmo desenho)."""
    src = load_pose("pose_idle")
    diff = np.abs(src.astype(np.int16) - body.idle.astype(np.int16)).max(axis=2) > 30
    area = base.poly(PENCIL_POLY)
    core = diff & area
    mask = core | (base.dilate(core, 5) & area & (base.luminance(src) < 60))
    mask = largest_part(ndimage.binary_fill_holes(mask))
    alpha = cv2.GaussianBlur(mask.astype(np.float32), (0, 0), 0.7) * (src[:, :, 3] / 255.0)
    return finish(base.layer(src[:, :, :3].astype(np.float32), alpha))


def load_medallion_source() -> np.ndarray:
    if not MEDALLION_SOURCE.exists():
        raise SystemExit(f"Original ausente: {MEDALLION_SOURCE.relative_to(REPO_ROOT).as_posix()}")
    return np.array(Image.open(MEDALLION_SOURCE).convert("RGBA")).astype(np.float32)


# Óculos no medalhão 2048x2048: centro e semi-eixos das bordas externa e interna de cada aro, e a ponte.
GLASSES_RINGS = (((1021, 1054), (184, 197), (1024, 1056), (162, 175)),
                 ((1414, 1003), (162, 177), (1414, 1003), (141, 160)))
GLASSES_BRIDGE = [(1184, 1030), (1228, 1018), (1272, 1022), (1282, 1074), (1256, 1060), (1230, 1058), (1190, 1076)]
GLASSES_ON_FACE = ((842, 522), (1012, 515))  # centros dos aros sobre os olhos da referência


def build_glasses() -> np.ndarray:
    """Óculos da prancha (DEC-11): só o aro escuro e a ponte, com a haste desenhada até a orelha."""
    art = load_medallion_source()
    lum = base.luminance(art)
    size = (art.shape[1], art.shape[0])
    band = np.zeros(lum.shape, np.float32)
    for outer_c, outer_r, inner_c, inner_r in GLASSES_RINGS:
        ring = ellipse_aa(outer_c, outer_r, 2, size) * (1.0 - ellipse_aa(inner_c, inner_r, 2, size))
        band = np.maximum(band, ring)
    bridge = Image.new("L", size, 0)
    ImageDraw.Draw(bridge).polygon(GLASSES_BRIDGE, fill=255)
    band = np.maximum(band, np.array(bridge, np.float32) / 255.0)
    dark = np.clip((110.0 - lum) / 30.0, 0.0, 1.0)
    alpha = band * dark
    color = np.median(art[:, :, :3][(band > 0.9) & (lum < 40)], axis=0).astype(np.float32)
    layer = np.zeros(art.shape, np.float32)
    layer[:, :, :3] = color
    layer[:, :, 3] = cv2.GaussianBlur(alpha, (0, 0), 0.9) * 255.0

    (a, _, _, _), (b, _, _, _) = GLASSES_RINGS
    (p, q) = GLASSES_ON_FACE
    scale = math.hypot(q[0] - p[0], q[1] - p[1]) / math.hypot(b[0] - a[0], b[1] - a[1])
    turn = math.degrees(math.atan2(q[1] - p[1], q[0] - p[0]) - math.atan2(b[1] - a[1], b[0] - a[0]))
    matrix = similarity(scale, turn, a, p)
    out = premultiplied_warp(layer, matrix, flags=cv2.INTER_LINEAR)
    temple = np.maximum(base.capsule_aa((766, 523), (728, 530), 4.5), base.capsule_aa((728, 530), (696, 548), 4.5))
    temple_layer = base.layer(np.zeros((H, W, 3), np.float32) + color, temple * (out[:, :, 3] < 250))
    return finish(base.over(temple_layer, out))


# ─────────────────────────── Medalhão candidato (DEC-11) ───────────────────────────

# Moldura do medalhão 2048x2048: centro e raio da borda interna (lilás) e da externa.
MEDAL_INNER = ((1023.3, 1010.3), 759.0)
MEDAL_OUTER = ((1023.5, 1015.5), 982.0)
# Trechos (graus, sentido horário a partir das 3h) cobertos pelos coques antigos: limpo até, limpo a partir.
MEDAL_COVERED = ((166.0, 234.0), (280.0, 350.0))
MEDAL_BUST = (1.9, (850.0, 560.0), (1095.0, 1010.0))  # escala, ponto da pose e onde ele cai no medalhão


def resize_premultiplied(image: np.ndarray, size: tuple[int, int]) -> Image.Image:
    pre = image.copy()
    pre[:, :, :3] *= pre[:, :, 3:4] / 255.0
    planes = [np.array(Image.fromarray(pre[:, :, c].astype(np.float32), "F").resize(size, Image.LANCZOS))
              for c in range(4)]
    out = np.stack(planes, axis=2)
    alpha = np.clip(out[:, :, 3], 0, 255)
    rgb = np.clip(out[:, :, :3] * 255.0 / np.maximum(alpha, 1.0)[:, :, None], 0, 255)
    result = np.round(np.dstack([rgb, alpha])).astype(np.uint8)
    result[result[:, :, 3] == 0] = 0
    return Image.fromarray(base.bleed(result), "RGBA")


def build_medallion(body: Body, pencil: np.ndarray) -> Image.Image:
    """Moldura e fundo lilás do medalhão atual com o busto da Bia das poses (um coque, sem óculos)."""
    art = load_medallion_source()
    side = art.shape[0]
    yy, xx = np.mgrid[0:side, 0:side].astype(np.float32)
    (ix, iy), inner_r = MEDAL_INNER
    (ox, oy), outer_r = MEDAL_OUTER
    first = np.hypot(xx - ix, yy - iy)
    t = np.clip((first - inner_r) / (outer_r - inner_r), 0.0, 1.0)
    cx, cy = ix + (ox - ix) * t, iy + (oy - iy) * t
    radius = np.hypot(xx - cx, yy - cy)
    theta = np.degrees(np.arctan2(yy - cy, xx - cx)) % 360.0

    # moldura: nos trechos cobertos, interpola entre os dois lados limpos no mesmo raio
    pre = art.copy()
    pre[:, :, :3] *= pre[:, :, 3:4] / 255.0
    fixed = pre.copy()
    ring = radius > inner_r - 6.0
    for start, end in MEDAL_COVERED:
        covered = ring & (theta >= start) & (theta <= end) & (radius < outer_r + 120.0)
        weight = ((theta[covered] - start) / (end - start))[:, None]
        sides = []
        for angle in (start, end):
            rad = math.radians(angle)
            at = [cy[covered] + radius[covered] * math.sin(rad), cx[covered] + radius[covered] * math.cos(rad)]
            sides.append(np.stack([ndimage.map_coordinates(pre[:, :, c], at, order=1) for c in range(4)], axis=1))
        fixed[covered] = sides[0] * (1.0 - weight) + sides[1] * weight
    alpha = fixed[:, :, 3:4].copy()
    frame = np.dstack([np.clip(fixed[:, :, :3] * 255.0 / np.maximum(alpha, 1.0), 0, 255), alpha]).astype(np.float32)

    # fundo lilás: superfície quadrática ajustada ao lilás visível, onde estava o busto antigo
    rgb = frame[:, :, :3]
    lilac = ((rgb[:, :, 2] > 190) & (rgb[:, :, 2] - rgb[:, :, 1] > 35) & (rgb[:, :, 0] > 170)
             & (first < inner_r - 8.0))
    lilac = ndimage.binary_erosion(lilac, iterations=6)
    u, v = (xx - ix) / inner_r, (yy - iy) / inner_r
    basis = np.stack([np.ones_like(u), u, v, u * u, u * v, v * v], -1)
    sample = lilac
    for _ in range(3):
        coef = [np.linalg.lstsq(basis[sample][::7], rgb[:, :, c][sample][::7], rcond=None)[0] for c in range(3)]
        background = np.stack([basis @ k for k in coef], -1).astype(np.float32)
        sample = lilac & (np.abs(rgb - background).max(-1) < 14)
    old = (np.abs(rgb - background).max(-1) > 16) & (first < inner_r - 2.0)
    old = base_dilate_large(old, 6) & (first < inner_r - 1.0)
    soft = cv2.GaussianBlur(old.astype(np.float32), (0, 0), 2.0)
    soft = np.where(old, 1.0, soft) * (first < inner_r - 1.0)
    frame[:, :, :3] += (background - rgb) * soft[:, :, None]

    # busto novo: dentro do lilás; cabeça, coque e lápis também passam por cima da moldura
    figure = body.idle.astype(np.float32)
    figure = base.over(figure, pencil.astype(np.float32))
    scale, source, target = MEDAL_BUST
    matrix = similarity(scale, 0.0, source, target)
    bust = premultiplied_warp(figure, matrix, size=(side, side))
    over_frame = body.vis["head_base__closed"] | body.vis["hair_puff"] | (pencil[:, :, 3] > 127)
    over_frame = cv2.GaussianBlur(base.dilate(over_frame, 1).astype(np.float32), (0, 0), 0.8)
    over_frame = cv2.warpAffine(over_frame, np.float32(matrix), (side, side), flags=cv2.INTER_LINEAR)
    inside = np.clip(inner_r - first + 0.5, 0.0, 1.0)
    bust[:, :, 3] *= np.maximum(inside, over_frame)
    result = base.over(frame, bust)

    # mesmo recorte e tamanho com que o medalhão atual foi gerado (margem 4 sobre alfa > 12)
    ys, xs = np.nonzero(art[:, :, 3] > 12)
    box = (max(xs.min() - 4, 0), max(ys.min() - 4, 0), min(xs.max() + 5, side), min(ys.max() + 5, side))
    return resize_premultiplied(result[box[1]:box[3], box[0]:box[2]], (184, 184))


def base_dilate_large(mask: np.ndarray, px: int) -> np.ndarray:
    """Como base.dilate, para imagens de outro tamanho que o canvas das poses."""
    return cv2.dilate(mask.astype(np.uint8), base.ellipse(2 * px + 1)) > 0


# ─────────────────────────── Geração ───────────────────────────

CONVENTIONS = {
    "offset": "canto superior esquerdo do PNG no canvas da pose idle_alt (cabeças e rosto alinhados pela face, "
              "mãos pelo punho)",
    "offset_pose": "canto superior esquerdo, sem escala, no canvas da pose de origem",
    "pivot": "no canvas da pose de origem",
    "pivot_canvas": "onde o pivô fica no canvas da idle_alt",
    "source_scale": "escala aplicada à pose de origem para chegar ao tamanho da idle_alt",
    "axis_deg": "direção do punho para os dedos (graus, sentido horário a partir das 3h)",
    "rotation_to_rest_deg": "giro que alinha a mão alternativa ao antebraço em repouso",
    "z": "0 = fundo; as mãos alternativas usam o z da mão que substituem",
}


class Generator:
    def __init__(self, out: "Output") -> None:
        self.out = out
        self.records: list[dict] = []
        self.rest: dict[str, tuple[np.ndarray, int, int]] = {}

    def save(self, folder: str, name: str, cropped: np.ndarray, x0: int, y0: int, record: dict) -> None:
        self.out.add_png(LOTE_DIR / folder / piece_file(name), Image.fromarray(base.bleed(cropped), "RGBA"))
        head = {"file": piece_file(name), "folder": folder, "source_pose": record.pop("source_pose"),
                "offset": [int(x0), int(y0)], "size": [int(cropped.shape[1]), int(cropped.shape[0])]}
        head.update(record)
        head["needs_retouch"] = RETOUCH[name]
        head["status"] = status_of(name)
        self.records.append(head)
        self.rest[name] = (cropped, int(x0), int(y0))

    def raw(self, label: str, pose_rgba: np.ndarray, box: tuple[int, int, int, int]) -> None:
        x0, y0, x1, y1 = box
        height, width = pose_rgba.shape[:2]
        crop = pose_rgba[max(y0, 0):min(y1, height), max(x0, 0):min(x1, width)]
        self.out.add_png(LOTE_DIR / RAW_FOLDER / f"chr_bia_{label}__raw_crop.png", Image.fromarray(crop, "RGBA"))

    def canvas_piece(self, name: str, piece: np.ndarray, source_pose: str, z: int, parent: str, joint: str,
                     **extra) -> None:
        cropped, x0, y0 = base.padded_crop(finish(piece))
        record = {"source_pose": source_pose, "pivot": list(JOINTS[joint]), "parent": parent_name(parent), "z": z}
        record.update(extra)
        self.save(extra_folder(name), name, cropped, x0, y0, record)

    def body_pieces(self, body: Body) -> None:
        for name, info in sorted(PIECES.items(), key=lambda item: item[1]["z"]):
            if name == "pencil":
                continue
            piece = body.build(name)
            cropped, x0, y0 = base.padded_crop(piece)
            record = {"source_pose": REF_POSE, "pivot": list(JOINTS[info["pivot"]]),
                      "parent": parent_name(info["parent"]), "z": info["z"]}
            self.save(info.get("folder", PARTS_FOLDER), name, cropped, x0, y0, record)
            h, w = cropped.shape[:2]
            self.raw(name, body.idle, (x0, y0, x0 + w, y0 + h))

    def face_pieces(self, body: Body) -> None:
        head = body.visible_layer("head_base__closed")
        face = Face(body, head)
        eyes = {name: face.eyes(name) for name in EYES}
        mouths = {name: face.mouth(name) for name in MOUTHS}
        for pose, box in FACE_CROPS.items():
            self.raw(f"face_{pose}", load_pose(pose), box)
        head_info = PIECES["head_base__closed"]
        head_common = {"pivot": list(JOINTS["head"]), "parent": parent_name(head_info["parent"]), "z": head_info["z"]}
        self.canvas_piece("head_base__open", face.head_with(None, mouths["open_small"]), "learn_explain",
                          head_info["z"], head_info["parent"], "head")
        for name, (eye, mouth) in HEADS.items():
            piece = face.head_with(eyes[eye], mouths[mouth])
            cropped, x0, y0 = base.padded_crop(finish(piece))
            self.save(HEADS_FOLDER, f"head_{name}", cropped, x0, y0,
                      {"source_pose": HEAD_POSE[name], **head_common})
        self.canvas_piece("eyelid__closed", face.eyelid(), REF_POSE, 203, "head", "eyes", hidden_at_rest=True)
        for name, expression in MOUTHS.items():
            pose = REF_POSE if expression in (None, "round_o") else EXPRESSIONS[expression]["pose"]
            self.canvas_piece(f"mouth_{name}", mouths[name], pose, 201, "head", "head", hidden_at_rest=True)
        for name, expression in EYES.items():
            pose = REF_POSE if expression is None else EXPRESSIONS[expression]["pose"]
            self.canvas_piece(f"eyes_{name}", eyes[name], pose, 202, "head", "eyes", hidden_at_rest=True)

    def hand_pieces(self, body: Body) -> None:
        rest_axis = {side: math.degrees(math.atan2(*reversed(unit(JOINTS[f"elbow_{side}"], JOINTS[f"wrist_{side}"]))))
                     for side in ("r", "l")}
        for name, spec in HANDS.items():
            piece, center, normal = cut_hand(spec)
            cropped, x0, y0 = scaled_crop(piece, spec["scale"])
            local = (MARGIN + (center[0] - x0) * spec["scale"], MARGIN + (center[1] - y0) * spec["scale"])
            side = spec["side"]
            pivot_canvas = JOINTS[f"wrist_{side}"]
            axis = math.degrees(math.atan2(normal[1], normal[0]))
            record = {"source_pose": spec["pose"], "offset_pose": [x0, y0], "pivot": [round(c, 1) for c in center],
                      "pivot_canvas": list(pivot_canvas), "source_scale": spec["scale"],
                      "parent": parent_name(f"arm_{side}_fore"), "z": PIECES[f"hand_{side}"]["z"],
                      "axis_deg": round(axis, 1), "rotation_to_rest_deg": round(wrap(rest_axis[side] - axis), 1),
                      "hidden_at_rest": True, "alternative_of": f"chr_bia_hand_{side}"}
            offset = (round(pivot_canvas[0] - local[0]), round(pivot_canvas[1] - local[1]))
            self.save(EXTRAS_FOLDER, name, cropped, offset[0], offset[1], record)
            ys, xs = np.nonzero(piece[:, :, 3] > 0.5)
            self.raw(name, load_pose(spec["pose"]), (xs.min() - MARGIN, ys.min() - MARGIN,
                                                     xs.max() + MARGIN, ys.max() + MARGIN))

        # mão esquerda relaxada: a direita em repouso, espelhada no punho (para usar sem o caderno)
        cropped, x0, y0 = self.rest["hand_r"]
        wrist_r, wrist_l = JOINTS["wrist_r"], JOINTS["wrist_l"]
        mirrored = cropped[:, ::-1].copy()
        offset = (round(wrist_l[0] - (x0 + cropped.shape[1] - wrist_r[0])), y0 + wrist_l[1] - wrist_r[1])
        axis_r = rest_axis["r"]
        axis = math.degrees(math.atan2(math.sin(math.radians(axis_r)), -math.cos(math.radians(axis_r))))
        record = {"source_pose": REF_POSE, "pivot": list(wrist_r), "pivot_canvas": list(wrist_l),
                  "parent": parent_name("arm_l_fore"), "z": PIECES["hand_l"]["z"], "axis_deg": round(axis, 1),
                  "rotation_to_rest_deg": round(wrap(rest_axis["l"] - axis), 1), "hidden_at_rest": True,
                  "alternative_of": "chr_bia_hand_l"}
        self.save(EXTRAS_FOLDER, "hand_relaxed_l", mirrored, offset[0], offset[1], record)

    def props(self, body: Body) -> np.ndarray:
        pencil = build_pencil(body)
        cropped, x0, y0 = base.padded_crop(pencil)
        info = PIECES["pencil"]
        self.save(EXTRAS_FOLDER, "pencil", cropped, x0, y0,
                  {"source_pose": "pose_idle", "pivot": list(JOINTS[info["pivot"]]),
                   "parent": parent_name(info["parent"]), "z": info["z"]})
        self.raw("pencil", load_pose("pose_idle"), (x0, y0, x0 + cropped.shape[1], y0 + cropped.shape[0]))
        self.canvas_piece("glasses", build_glasses(), "medalhao_prancha", 215, "head", "eyes", hidden_at_rest=True,
                          optional="DEC-11")
        art = np.clip(load_medallion_source(), 0, 255).astype(np.uint8)
        self.raw("glasses", art, (640, 780, 1620, 1280))
        return pencil


def extra_folder(name: str) -> str:
    return EXTRAS_FOLDER if name == "glasses" else HEADS_FOLDER


def wrap(angle: float) -> float:
    return (angle + 180.0) % 360.0 - 180.0


# ─────────────────────────── Conferência ───────────────────────────

def rest_names(with_pencil: bool) -> list[str]:
    names = [name for name in PIECES if with_pencil or name != "pencil"]
    return sorted(names, key=lambda name: PIECES[name]["z"])


def recompose(rest: dict, with_pencil: bool) -> np.ndarray:
    canvas = np.zeros((H, W, 4), np.float32)
    for name in rest_names(with_pencil):
        piece, x, y = rest[name]
        x0, y0 = max(x, 0), max(y, 0)
        x1, y1 = min(x + piece.shape[1], W), min(y + piece.shape[0], H)
        top = piece[y0 - y:y1 - y, x0 - x:x1 - x].astype(np.float32)
        canvas[y0:y1, x0:x1] = base.over(canvas[y0:y1, x0:x1], top)
    return np.clip(np.round(canvas), 0, 255).astype(np.uint8)


def difference(rest: np.ndarray, idle: np.ndarray) -> float:
    """% dos pixels do personagem com diferença > 16 níveis em qualquer canal."""
    a, b = rest.astype(np.int16), idle.astype(np.int16)
    a[a[:, :, 3] == 0] = 0
    b[b[:, :, 3] == 0] = 0
    bad = np.abs(a - b).max(axis=2) > 16
    body = (a[:, :, 3] > 0) | (b[:, :, 3] > 0)
    return 100.0 * bad.sum() / body.sum()


# ─────────────────────────── Guia ───────────────────────────

def guide_text(records: list[dict], diff: float, diff_pencil: float) -> str:
    count = {status: sum(r["status"] == status for r in records) for status in ("ok", "retocar", "criar")}
    folder_number = {PARTS_FOLDER: "01", HEADS_FOLDER: "02", EXTRAS_FOLDER: "03"}

    def table(status: str) -> list[str]:
        rows = ["| Pasta | Arquivo | O que fazer | Tamanho |", "| --- | --- | --- | --- |"]
        for r in records:
            if r["status"] == status:
                rows.append(f"| {folder_number[r['folder']]} | `{r['file']}` | {r['needs_retouch']} "
                            f"| {r['size'][0]}x{r['size'][1]} |")
        return rows

    fine = ", ".join(f"`{r['file'][:-4]}`" for r in records if r["status"] == "ok")
    lines = [
        "# Guia de retoque no Krita: Lote 3B (Bia)",
        "",
        f"As peças da Bia foram recortadas automaticamente das poses. São {len(records)} arquivos: "
        f"{count['ok']} não precisam de nada, {count['retocar']} pedem retoque e {count['criar']} têm desenho "
        "para criar ou refazer.",
        "Onde o desenho estava escondido atrás de outra peça, o computador preencheu com cor chapada: é aí que o "
        "seu retoque entra.",
        "",
        "Esquerdo e direito são sempre os da própria Bia. O braço **esquerdo** dela aparece no lado **direito** "
        "da tela.",
        "",
        "## 1. Visual: um coque e sem óculos (DEC-11 em aberto)",
        "",
        "As 10 poses mostram a Bia com **um** coque preso por fitas e **sem** óculos. A prancha, o medalhão e o "
        "inventário mostram dois coques e óculos. As peças seguem as poses.",
        "",
        "- Os óculos existem só como camada opcional, escondida (`03/chr_bia_glasses.png`), para o caso de a "
        "decisão mudar. Não desenhe o segundo coque sem a decisão.",
        "- `ui_portrait_bia_medallion__candidato_dec11.png`, nesta pasta, é o medalhão atual (moldura e fundo "
        "lilás) com a Bia das poses. Ele **não** substitui o medalhão do jogo: é só para comparar e decidir.",
        "- O Caderno-Semente é verde, como nas poses (o guia de animação mostra marrom; só a pose de vitória tem "
        "capa marrom).",
        "",
        "## 2. Onde está cada coisa",
        "",
        "Todas as pastas abaixo ficam dentro de `lote3b_bia_tico_krita_review`.",
        "",
        "| Pasta | O que tem | Pode editar? |",
        "| --- | --- | --- |",
        "| `00_GUIAS_E_PROJETOS_KRITA` | este guia, os projetos `.ora`, a folha de contato e o medalhão candidato "
        "| não precisa |",
        "| `00_bia_poses_originais` | as 10 poses originais | **não** (use só como referência) |",
        f"| `{PARTS_FOLDER}` | coque, mochila, pescoço, tronco, quadril, pernas, tênis, braços e mãos "
        "(pasta \"01\" nas tabelas) | sim |",
        f"| `{HEADS_FOLDER}` | cabeças, pálpebra, bocas e olhos (pasta \"02\") | sim |",
        f"| `{EXTRAS_FOLDER}` | mãos alternativas, Caderno-Semente, lápis e óculos (pasta \"03\") | sim |",
        f"| `{RAW_FOLDER}` | recortes `chr_bia_*__raw_crop.png` sem tratamento, para comparar | não precisa |",
        f"| `{RESERVE_FOLDER}` | cópias do que era seu, feitas antes de o script regravar | não precisa |",
        "",
        f"Comece olhando `{SHEET_NAME}`: moldura verde é \"pronta\", amarela é \"retocar\", vermelha é "
        "\"criar\".",
        "",
        "## 3. Como conferir o encaixe",
        "",
        "- `bia_rig.ora`: a Bia inteira montada. No grupo `REFERENCIA` está a pose original escondida: ligue o "
        "olho da camada para comparar. As mãos alternativas e os óculos estão em grupos escondidos.",
        "- `bia_expressoes.ora`: cabeças, olhos, bocas e pálpebra alinhados. Ligue uma cabeça, ou um par de olhos "
        "e uma boca, por vez.",
        f"- Conferido na geração: a montagem em repouso difere da pose idle_alt em {diff:.2f}% dos pixels do "
        f"personagem (diferença maior que 16 níveis; o ruído quase invisível de alfa do recorte da pose não conta). "
        f"Com o lápis, que a idle_alt não tem, são {diff_pencil:.2f}%.",
        "- Gire braços e pernas no Krita para testar as juntas: as pontas redondas não podem abrir fresta.",
        "",
        "**Pintar dentro do `.ora` não muda os PNGs.** O `.ora` serve só para olhar. Pinte sempre no PNG, salve "
        "por cima com o mesmo nome (PNG com transparência) e não mude o tamanho da imagem.",
        "Depois do retoque, para os `.ora` e a folha de contato mostrarem o desenho novo, rode na pasta do projeto:",
        "",
        "```powershell",
        "python -B tools/art_pipeline/extract_lote3b_bia.py --so-projetos",
        "```",
        "",
        "Esse comando não altera nenhum PNG de peça. Proteção do seu trabalho:",
        "",
        "- **Antes de tudo, faça uma cópia da pasta `lote3b_bia_tico_krita_review`.** Ela não fica no histórico "
        "do projeto (git).",
        "- Sem `--so-projetos`, o comando para, lista os arquivos retocados e não altera nada.",
        f"- `--forcar` recria tudo a partir das poses; a sua versão vai para `{RESERVE_FOLDER}`, mas deixa de ser "
        "a que vale.",
        f"- Não apague `{HASHES_PATH.name}`: é ele que sabe o que o script escreveu.",
        "",
        "## 4. Parece erro, mas é de propósito",
        "",
        "- **Pontas redondas nas juntas** (cotovelo, punho, quadril, joelho, tornozelo, pescoço): uma peça entra "
        "por dentro da outra para não abrir buraco quando o membro dobra. Não apague.",
        "- **Bocas e olhos vêm com um pedaço de pele em volta**: esse retalho cobre os traços da cabeça de baixo.",
        "- **`chr_bia_hand_l` é só as pontas dos dedos**: é o que aparece na frente do caderno.",
        "- **O coque vai balançar com mola** no jogo: por isso é uma peça solta, presa nas fitas, e continua por "
        "baixo da cabeça.",
        "- A mochila tem tons diferentes em algumas poses (vinho ou roxo): vale o vinho da pose de referência.",
        "",
        "## 5. CRIAR ou refazer",
        "",
        *table("criar"),
        "",
        "Arquivo novo que faltar (mãos direitas extras, adereços) não entra sozinho no `.ora` nem no jogo: avise "
        "quem cuida do código.",
        "",
        "## 6. REVISAR",
        "",
        *table("retocar"),
        "",
        "## 7. Não precisa mexer",
        "",
        fine + ".",
        "",
    ]
    return "\n".join(lines)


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


def layers_of(records: dict, images: dict, names: list[str], visible: set[str] = frozenset()) -> list:
    return [(name, images[name], *records[name]["offset"], name in visible) for name in names]


def by_z(records: dict, names) -> list[str]:
    return sorted(names, key=lambda name: (-records[name]["z"], name))


def reference_group() -> tuple[str, list]:
    idle = Image.fromarray(np.array(load_pose(REF_POSE)), "RGBA")
    return "REFERENCIA (ligar para comparar)", [(f"chr_bia_{REF_POSE}", idle, 0, 0, False)]


def write_rig_ora(records: dict, images: dict, path: io.BytesIO) -> None:
    rig = by_z(records, [f"chr_bia_{name}" for name in PIECES])
    hands = by_z(records, [f"chr_bia_{name}" for name in list(HANDS) + ["hand_relaxed_l"]])
    base.write_ora(path, [
        reference_group(),
        ("opcional_DEC-11 (oculos)", layers_of(records, images, ["chr_bia_glasses"])),
        ("maos_alternativas", layers_of(records, images, hands)),
        ("rig_pose_idle_alt", layers_of(records, images, rig, set(rig))),
    ])


def write_faces_ora(records: dict, images: dict, path: io.BytesIO) -> None:
    def named(prefix: str) -> list[str]:
        return sorted(name for name in records if name.startswith(prefix))

    neutral = "chr_bia_head_base__closed"
    heads = [neutral] + [name for name in named("chr_bia_head_") if name != neutral]
    base.write_ora(path, [
        reference_group(),
        ("opcional_DEC-11 (oculos)", layers_of(records, images, ["chr_bia_glasses"])),
        ("palpebra (ligar para piscar)", layers_of(records, images, ["chr_bia_eyelid__closed"])),
        ("olhos", layers_of(records, images, named("chr_bia_eyes_"))),
        ("bocas", layers_of(records, images, named("chr_bia_mouth_"))),
        ("lapis", layers_of(records, images, ["chr_bia_pencil"], {"chr_bia_pencil"})),
        ("cabecas", layers_of(records, images, heads, {neutral})),
        ("coque_e_pescoco", layers_of(records, images, ["chr_bia_hair_puff", "chr_bia_neck"],
                                      {"chr_bia_hair_puff", "chr_bia_neck"})),
    ])


def write_contact_sheet(records: dict, images: dict, resized: dict, path: io.BytesIO) -> None:
    """Todas as peças em miniatura: nome, tamanho em pixels e situação (ok, retocar, criar)."""
    columns, cell_w, cell_h, header = 6, 380, 360, 90
    names = sorted(records, key=lambda name: (records[name]["folder"], name))
    rows = (len(names) + columns - 1) // columns
    sheet = Image.new("RGB", (columns * cell_w, header + rows * cell_h), (30, 34, 44))
    draw = ImageDraw.Draw(sheet)
    big, small = ImageFont.load_default(size=30), ImageFont.load_default(size=17)
    draw.text((16, 12), "Lote 3B - Bia: folha de contato", font=big, fill=(250, 232, 178))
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
        draw.text((ox + 2, oy + checker.height + 6), name.removeprefix("chr_bia_"), font=small, fill=(236, 240, 250))
        draw.text((ox + 2, oy + checker.height + 28), f"{size}  {status.upper()}", font=small,
                  fill=STATUS_COLORS[status])
    sheet.save(path, format="PNG", optimize=True)


def write_krita_projects(out: "Output") -> None:
    records = load_records()
    images, resized = load_images(records)
    for file_name, writer in (("bia_rig.ora", write_rig_ora), ("bia_expressoes.ora", write_faces_ora)):
        buffer = io.BytesIO()
        writer(records, images, buffer)
        print(f"{file_name}: {base.check_ora(buffer, file_name)} camadas, estrutura conferida")
        out.add(GUIDES_DIR / file_name, buffer.getvalue())
    buffer = io.BytesIO()
    write_contact_sheet(records, images, resized, buffer)
    print(f"{SHEET_NAME}: {len(records)} peças")
    out.add(GUIDES_DIR / SHEET_NAME, buffer.getvalue())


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


def hand_edited() -> list[str]:
    """PNGs de peça que a geração não pode sobrescrever: mudaram desde que foram gravados, ou já existem com o nome
    de uma peça e não estão no manifesto."""
    saved = load_hashes()
    targets = {f"{folder}/{piece_file(name)}" for folder, name in piece_names()}
    return sorted(name for name in targets | set(filter(is_piece, saved))
                  if (LOTE_DIR / name).exists() and saved.get(name) != base.digest((LOTE_DIR / name).read_bytes()))


def refused() -> bool:
    edited = hand_edited()
    if edited:
        print("Há PNGs retocados à mão (ou fora do manifesto); nada foi alterado:\n  " + "\n  ".join(edited))
        print("Use extract_lote3b_bia.py --so-projetos para remontar os .ora com o retoque, ou --forcar para recriar "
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
    parser = argparse.ArgumentParser(description="Lote 3B: peças da Bia e projetos do Krita.")
    parser.add_argument("--so-projetos", action="store_true",
                        help="só remonta os .ora e a folha de contato com os PNGs atuais (depois do retoque)")
    parser.add_argument("--forcar", action="store_true",
                        help=f"recria tudo mesmo que haja retoque (o que era seu vai antes para {RESERVE_FOLDER})")
    args = parser.parse_args(argv)
    load_hashes()
    out = Output(args.forcar)
    if args.so_projetos:
        write_krita_projects(out)
        out.commit()
        return 0
    for path in (POSES_DIR, MEDALLION_SOURCE):
        if not path.exists():
            raise SystemExit(f"Original ausente: {path.relative_to(REPO_ROOT).as_posix()}")
    if not args.forcar and refused():
        return 1

    body = Body()
    gen = Generator(out)
    gen.body_pieces(body)
    gen.face_pieces(body)
    gen.hand_pieces(body)
    pencil = gen.props(body)
    diff = difference(recompose(gen.rest, False), body.idle)
    diff_pencil = difference(recompose(gen.rest, True), body.idle)
    out.add_json(META_PATH, {"canvas": [W, H], "reference_pose": REF_POSE, "conventions": CONVENTIONS,
                             "pieces": gen.records})
    out.add_png(GUIDES_DIR / MEDALLION_NAME, build_medallion(body, pencil))
    out.add(GUIDE_PATH, guide_text(gen.records, diff, diff_pencil).encode("utf-8"))

    expected = {f"{folder}/{piece_file(name)}" for folder, name in piece_names()}
    written = {f"{r['folder']}/{r['file']}" for r in gen.records}
    if expected != written:
        raise SystemExit(f"Lista de peças inconsistente: {sorted(expected ^ written)}")
    for r in gen.records:
        print(f"{r['file']:36s} {r['size'][0]:4d}x{r['size'][1]:<4d} offset=({r['offset'][0]},{r['offset'][1]}) "
              f"z={r['z']} {r['status']}")
    counts = {status: sum(r["status"] == status for r in gen.records) for status in STATUS_COLORS}
    print(f"{len(gen.records)} peças: {counts}. Recomposição x {REF_POSE}: {diff:.3f}% dos pixels do personagem "
          f"com diferença > 16 ({diff_pencil:.3f}% com o lápis)")
    if not args.forcar and refused():
        return 1
    skipped = out.commit()
    projects = Output(args.forcar)
    write_krita_projects(projects)
    projects.commit()
    return 1 if skipped else 0


if __name__ == "__main__":
    sys.exit(main())
