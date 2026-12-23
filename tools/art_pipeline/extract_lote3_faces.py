#!/usr/bin/env python3
"""
WBS 0.5.2 — Lote 3 (Frente 3A): extração assistida das CABEÇAS, EXPRESSÕES, BOCAS, OLHOS,
MÃOS (variantes de socket) e ADEREÇOS do rig 2D modular do Lucas.

Fonte (somente leitura):
  assets/art/_inbox_raw/lote3_krita_review/00_lucas_poses_originais/chr_lucas_*.png
  Canvas de referência do rig: chr_lucas_pose_idle.png (1728x2304). Esquerda/direita = do próprio Lucas.

Saídas em assets/art/_inbox_raw/lote3_krita_review/:
  02_lucas_cabecas_e_expressoes/  cabeças sem chapéu, sangria do pescoço, pálpebra, bocas e olhos
  03_lucas_maos_e_aderecos/       mãos e adereços
  04_recortes_brutos_com_margem/  face_*, hand_*, prop_* (recorte retangular intacto da pose)
  00_GUIAS_E_PROJETOS_KRITA/      lote3_pieces_faces.json, alinhamento_poses_guia.json e
                                  folha_poses_x_guia.png (lê docs/toons/guia_animacao_lucas.jpg)

Todos os recortes usam polígonos definidos abaixo, em pixels nativos da pose de origem (sem reescala).
Uso: python -B tools/art_pipeline/extract_lote3_faces.py [--qa-dir PASTA]
Grava pela mesma proteção do extract_lote3_boards.py: recusa apagar retoque e guarda na reserva o que for do usuário.
Requer numpy, scipy, opencv-python e Pillow.
"""
from __future__ import annotations

import argparse
import json
import sys
import unicodedata
from functools import lru_cache
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage

REPO_ROOT = Path(__file__).resolve().parents[2]
LOTE_DIR = REPO_ROOT / "assets" / "art" / "_inbox_raw" / "lote3_krita_review"
POSES_DIR = LOTE_DIR / "00_lucas_poses_originais"
GUIDE_PATH = REPO_ROOT / "docs" / "toons" / "guia_animacao_lucas.jpg"
HEAD_FOLDER = "02_lucas_cabecas_e_expressoes"
HAND_FOLDER = "03_lucas_maos_e_aderecos"
RAW_FOLDER = "04_recortes_brutos_com_margem"
GUIDE_FOLDER = "00_GUIAS_E_PROJETOS_KRITA"

W, H = 1728, 2304
MARGIN = 56   # margem transparente de cada PNG (>= 48 px para o artista pintar)
BLEED = 16    # alcance do bleed de cor para dentro do transparente

# Similaridade idle -> pose medida na cabeça (SIFT + RANSAC). Poses sem rotação diferem ~1 px.
TO_POSE = {
    "pose_idle": [[1.0, 0.0, 0.0], [0.0, 1.0, 0.0]],
    "speaking": [[1.0, 0.0, 1.03], [0.0, 1.0, -0.18]],
    "compass": [[1.0, 0.0, -0.46], [0.0, 1.0, -0.42]],
    "gentle_doubt": [[1.0, 0.0, 0.70], [0.0, 1.0, -0.86]],
    "incentive": [[1.0, 0.0, -1.56], [0.0, 1.0, 0.54]],
    "pose_victory": [[0.976243, 0.237647, -175.810138], [-0.237647, 0.976243, 227.142187]],
    "damage": [[0.988094, 0.164090, -163.633463], [-0.164090, 0.988094, 158.917703]],
}
# Base do pescoço (meio das duas junções com a gola, ~25 px abaixo).
NECK = {"pose_idle": (896, 1060), "pose_victory": (916, 1062), "damage": (868, 1062),
        "speaking": (897, 1060), "gentle_doubt": (897, 1059), "incentive": (894, 1061)}
ROTATION_DEG = {"pose_victory": -13.7, "damage": -9.4}  # negativo = anti-horário na tela
# Ajuste fino das poses giradas para bocas e olhos, medido no nariz (parte que não muda).
FACE_NUDGE = {"pose_victory": (16, -11), "damage": (5, 1)}
IDLE_WRIST = {"l": (1160, 1510), "r": (547, 1497)}      # igual a extract_lote3_boards.JOINTS
IDLE_HEAD_TOP = [(1247, 541), (1253, 530), (1240, 502), (1225, 482), (1200, 453), (1150, 457), (1100, 461),
                 (1050, 468), (1000, 477), (940, 485), (900, 496), (850, 512), (800, 528), (760, 543),
                 (700, 564), (650, 585), (600, 605), (560, 622), (526, 637), (515, 645)]

# Área do chapéu na idle: tudo que for criado acima da aba precisa caber aqui (invisível em repouso).
IDLE_HAT = [(250, 90), (1500, 90), (1500, 560), (1265, 593), (1212, 612)] + IDLE_HEAD_TOP + [(500, 725), (250, 800)]

# ───────────────────────────── Polígonos das cabeças ─────────────────────────────

# Idle: linha da aba do chapéu em cima, linha da gola embaixo (mesma pose para speaking/incentive/dúvida).
HEAD_IDLE = [
    (515, 645), (520, 665), (527, 690), (530, 702), (526, 704), (500, 726), (490, 750), (486, 774), (488, 800),
    (489, 812), (492, 825), (497, 837), (504, 849), (511, 859),
    (520, 869), (531, 880), (546, 889), (564, 896), (584, 900), (600, 901), (620, 896),
    (622, 908), (634, 915), (646, 918), (655, 926), (663, 933), (672, 941), (685, 951), (700, 961), (720, 973),
    (735, 981), (750, 990), (767, 998), (785, 1004), (810, 1011),
    (818, 1006), (816, 1030), (826, 1040), (840, 1053), (855, 1065), (880, 1078),
    (905, 1085), (930, 1087), (948, 1083), (962, 1073), (972, 1058), (976, 1040), (976, 1027), (995, 1025),
    (1010, 1021), (1025, 1017), (1040, 1012), (1052, 1008), (1077, 1003), (1102, 992), (1130, 975), (1155, 958), (1175, 936), (1192, 911),
    (1205, 890), (1215, 866), (1221, 840), (1224, 820), (1224, 800), (1220, 775), (1212, 750), (1197, 722),
    (1193, 707), (1192, 680), (1192, 655), (1202, 642), (1216, 614), (1220, 590), (1219, 562), (1212, 542),
    (1232, 543),
] + IDLE_HEAD_TOP[:-1]

HEAD_DAMAGE = [
    (430, 703), (427, 727), (425, 747), (422, 770), (428, 773), (447, 753), (453, 773), (463, 790), (453, 800),
    (448, 820), (447, 843), (453, 867), (463, 887), (480, 913), (503, 927), (527, 937), (557, 943), (580, 935),
    (585, 943), (595, 962), (610, 973), (620, 987), (631, 988), (634, 978), (650, 990), (668, 998), (690, 1003),
    (723, 1016), (757, 1025), (787, 1028), (790, 1047), (797, 1053), (820, 1073), (847, 1085), (873, 1092),
    (903, 1093), (923, 1090), (940, 1082), (948, 1067), (950, 1047), (945, 1030), (953, 1026), (973, 1023),
    (1013, 1007), (1047, 990), (1070, 973), (1093, 953), (1117, 930), (1137, 903), (1147, 893), (1157, 873),
    (1163, 850), (1167, 847), (1173, 820), (1175, 793), (1174, 767), (1168, 743), (1160, 720), (1143, 693),
    (1132, 673), (1125, 650), (1122, 628), (1127, 610), (1133, 573), (1135, 560), (1137, 543), (1133, 520),
    (1127, 505), (1122, 487), (1155, 492), (1168, 495), (1166, 480), (1157, 460), (1140, 440), (1122, 420),
    (1107, 407), (1130, 383), (1137, 368), (1143, 347), (1143, 330), (1135, 328), (1110, 335), (1083, 343),
    (1057, 347), (1034, 344), (1037, 335), (1040, 307), (1037, 282), (1030, 260), (1022, 246), (1012, 242),
    (1008, 245), (1000, 262), (992, 280), (975, 308), (950, 335), (946, 336), (947, 310), (932, 335),
    (920, 352), (917, 355), (883, 375), (850, 393), (800, 420), (780, 427), (747, 450), (713, 473), (680, 497),
    (620, 543), (580, 573), (560, 583), (537, 603), (503, 640), (470, 667), (437, 700),
]

HEAD_VICTORY = [
    (1050, 338), (1065, 337), (1090, 340), (1115, 345), (1140, 368), (1158, 382), (1167, 396), (1163, 403),
    (1148, 407), (1128, 408), (1137, 415), (1147, 427), (1155, 441), (1163, 455), (1170, 465), (1175, 473),
    (1180, 482), (1184, 490), (1186, 496), (1182, 503), (1170, 506), (1152, 505),
    (1157, 522), (1161, 545), (1161, 570), (1159, 595), (1152, 615), (1147, 622), (1150, 645), (1155, 672),
    (1165, 692), (1180, 712), (1195, 735), (1205, 757), (1210, 770), (1212, 797), (1210, 827), (1205, 855),
    (1197, 872), (1187, 895), (1175, 915), (1163, 932), (1150, 947), (1125, 967), (1100, 985), (1075, 1000),
    (1050, 1012), (1025, 1020), (1000, 1028), (990, 1035), (988, 1045), (989, 1060), (985, 1075), (972, 1087),
    (952, 1095), (927, 1094), (902, 1087), (870, 1072), (852, 1055), (845, 1042), (844, 1030), (815, 1031),
    (790, 1026), (765, 1019), (740, 1010), (715, 1000), (702, 990), (670, 980), (655, 975), (640, 962),
    (630, 955), (620, 955), (608, 964), (597, 953), (587, 947), (580, 940), (561, 921), (536, 896), (511, 871),
    (495, 851), (493, 832), (497, 820), (503, 807), (512, 795), (519, 790), (512, 780), (505, 765), (497, 747),
    (500, 745), (550, 695), (600, 645), (650, 600), (700, 560), (765, 510), (840, 460), (915, 408), (990, 365),
]
# Orelha e mandíbula da idle, usadas por baixo da cabeça da vitória (o braço erguido as cobre).
EAR_IDLE = [
    (560, 660), (620, 660), (690, 720), (720, 820), (730, 900), (720, 950), (710, 976), (685, 958), (672, 950),
    (660, 940), (648, 930), (638, 919), (627, 906), (620, 896), (600, 901), (584, 900), (564, 895), (544, 884),
    (528, 870), (512, 852), (498, 830), (490, 812), (486, 800), (486, 774), (490, 750), (500, 726), (526, 704),
    (530, 702),
]
# Fresta entre o traço do lóbulo e o do queixo, onde aparece a mochila: vira contorno.
JAW_SLIVER = [(626, 890), (634, 887), (646, 904), (655, 920), (647, 919), (636, 905)]
OUTLINE_RGB = (38, 19, 12)
# Faixa de contorno sob o queixo, à direita do pescoço: cobre a fresta até a alça/colete do corpo.
CHIN_OVERLAP = [(975, 1022), (996, 1018), (1012, 1015), (1041, 1014), (1038, 1020), (1018, 1026), (998, 1030), (975, 1031)]
# Canto direito entre a franja e a aba: o cabelo avança um pouco sob o chapéu para não abrir fresta.
BRIM_CORNER = [(1207, 538), (1226, 541), (1224, 566), (1213, 568)]
# Região da mão no queixo (pose da dúvida), reposta com os pixels da idle (mesma posição de cabeça).
DOUBT_HAND = [
    (1022, 955), (1030, 938), (1050, 932), (1085, 932), (1108, 928), (1125, 912), (1160, 900), (1240, 900),
    (1240, 1060), (1000, 1060), (1000, 1015), (1025, 1000), (1030, 985), (1022, 970),
]
# Alto da cabeça (sob o chapéu): não existe em pose nenhuma; silhueta inventada, em coordenadas da idle.
DOME = [
    (515, 665), (497, 610), (468, 580), (502, 556), (496, 505), (478, 468), (524, 466), (546, 420), (532, 383),
    (585, 388), (626, 352), (628, 312), (690, 328), (742, 298), (764, 258), (818, 294), (880, 284), (902, 250),
    (948, 288), (1030, 292), (1052, 262), (1092, 320), (1150, 346), (1190, 338), (1196, 398), (1238, 424),
    (1224, 456), (1262, 490), (1250, 508), (1253, 532), (1247, 548), (1200, 525), (1100, 515), (1000, 525),
    (900, 545), (800, 578), (700, 614), (600, 662), (540, 692),
]
# Cabelo real da pose damage (chapéu tombado), em coordenadas da idle: borda de cima logo abaixo
# da aba dela, borda de baixo na aba da idle (o que fica sob o chapéu; em repouso nada muda).
HAIR_TOP = [
    (450, 700), (497, 653), (573, 603), (640, 563), (707, 520), (773, 485), (800, 470), (867, 436), (933, 410),
    (1000, 393), (1033, 383), (1062, 357), (1100, 322), (1130, 298), (1143, 289), (1154, 300), (1157, 345),
    (1150, 386), (1200, 399), (1249, 393), (1237, 421), (1209, 449), (1205, 461), (1232, 499), (1249, 548),
]
HAIR_PATCH = HAIR_TOP + [(x, y + 3) for x, y in IDLE_HEAD_TOP]

# ───────────────────────────── Bocas e olhos (coordenadas da idle) ─────────────────────────────

MOUTH_REGION = [
    (782, 790), (880, 786), (920, 800), (945, 828), (1000, 832), (1065, 834), (1095, 815), (1122, 828),
    (1128, 880), (1110, 935), (1080, 975), (1040, 997), (990, 1010), (920, 1010), (870, 1002), (830, 985),
    (800, 960), (782, 930), (772, 880), (774, 830),
]
EYE_REGION_R = [(722, 505), (945, 505), (945, 700), (935, 760), (905, 790), (760, 795), (722, 740)]
EYE_REGION_L = [(1040, 505), (1179, 505), (1182, 560), (1178, 650), (1180, 700), (1182, 760), (1176, 798),
                (1110, 802), (1090, 785), (1076, 762), (1052, 745), (1040, 725), (1036, 700), (1040, 690)]
# Sobrancelhas erguidas das poses giradas passam à frente da franja da idle (contornos já com o ajuste fino).
RAISED_BROWS = {
    "pose_victory": [
        [(766, 578), (780, 550), (815, 526), (858, 513), (895, 518), (912, 540), (912, 560), (875, 556),
         (830, 560), (800, 570), (775, 588)],
        [(1082, 556), (1096, 542), (1122, 538), (1150, 548), (1172, 570), (1183, 600), (1180, 612),
         (1162, 606), (1148, 588), (1120, 576), (1086, 578)],
    ],
    "damage": [
        [(762, 605), (772, 578), (803, 553), (848, 537), (888, 520), (908, 528), (908, 546), (894, 563),
         (862, 571), (822, 578), (782, 610), (768, 612)],
        [(1070, 525), (1090, 522), (1117, 543), (1150, 562), (1173, 595), (1169, 606), (1150, 598),
         (1132, 585), (1096, 574), (1072, 552)],
    ],
}
FRINGE_CUT = [(720, 450), (1192, 450), (1192, 542), (1175, 542), (1155, 537), (1130, 534), (1105, 531),
              (1080, 527), (1055, 522), (1047, 522), (1055, 537), (1056, 550), (1047, 560), (1030, 564),
              (1005, 565), (980, 562), (955, 557), (930, 552), (905, 546), (880, 539), (855, 527),
              (830, 517), (720, 500)]
LID_R = [(762, 690), (770, 648), (795, 622), (835, 610), (875, 612), (905, 630), (930, 662), (942, 702),
         (936, 748), (915, 778), (878, 792), (825, 790), (788, 772), (766, 738)]
LID_L = [(1048, 690), (1056, 650), (1074, 624), (1104, 610), (1134, 620), (1156, 650), (1170, 692),
         (1168, 728), (1156, 752), (1130, 766), (1100, 770), (1076, 758), (1060, 730)]

MOUTHS = {  # nome -> pose de origem da forma labial
    "closed_smile": "pose_idle",
    "open_small": "compass",
    "open_wide": "incentive",
    "laugh": "pose_victory",
    "round_o": None,
    "pursed": "gentle_doubt",
}
EYES = {"neutral": "pose_idle", "victory": "pose_victory", "gentle_doubt": "gentle_doubt",
        "encouraging": "incentive", "startled": "damage"}
# As poses giradas (vitória e susto) não servem como recorte cheio: entram a pele limpa sob os olhos neutros
# e, por cima, só os traços da expressão (polígonos nas coordenadas de `face_aligned`).
NEUTRAL_FEATURES = [
    [(765, 700), (777, 667), (797, 643), (823, 627), (853, 621), (887, 627), (913, 650), (928, 680), (931, 717),
     (923, 747), (903, 773), (877, 783), (837, 783), (807, 770), (785, 753), (772, 733)],
    [(1048, 673), (1057, 647), (1077, 625), (1107, 617), (1133, 625), (1153, 647), (1164, 680), (1163, 717),
     (1150, 747), (1127, 763), (1100, 765), (1073, 757), (1055, 730), (1050, 700)],
    [(758, 620), (767, 600), (797, 570), (827, 553), (860, 544), (887, 547), (900, 567), (899, 580), (873, 580),
     (840, 587), (807, 600), (780, 617), (763, 628)],
    [(1068, 570), (1070, 555), (1087, 543), (1113, 542), (1140, 555), (1158, 580), (1164, 603), (1153, 603),
     (1130, 583), (1103, 575), (1073, 577)],
]
NOSE_KEEP = [(997, 715), (1044, 732), (1064, 750), (1074, 775), (1076, 825), (997, 825)]
EYE_FEATURES = {
    "pose_victory": [
        [(770, 703), (768, 680), (777, 653), (790, 630), (813, 610), (840, 604), (873, 607), (893, 620), (910, 643),
         (917, 670), (916, 693), (907, 723), (890, 745), (873, 737), (840, 720), (807, 712), (770, 710)],
        [(870, 593), (893, 600), (912, 622), (907, 625), (887, 608), (870, 600)],
        [(1063, 703), (1061, 680), (1070, 657), (1087, 637), (1113, 630), (1140, 635), (1160, 653), (1172, 680),
         (1171, 710), (1160, 740), (1147, 742), (1113, 747), (1090, 757), (1080, 750), (1063, 723)],
        [(1072, 637), (1083, 625), (1102, 619), (1103, 624), (1088, 632), (1075, 641)],
        [(743, 732), (797, 737), (810, 763), (757, 765)],
        [(1135, 768), (1177, 770), (1185, 793), (1147, 795)],
    ],
    "damage": [
        [(773, 727), (769, 693), (780, 663), (800, 637), (827, 620), (860, 614), (890, 620), (913, 640), (928, 670),
         (931, 703), (925, 733), (907, 760), (873, 780), (840, 782), (807, 770), (780, 740)],
        [(1057, 703), (1054, 677), (1062, 653), (1080, 630), (1107, 618), (1133, 622), (1155, 640), (1166, 670),
         (1167, 707), (1158, 737), (1140, 757), (1113, 767), (1087, 763), (1067, 740), (1057, 717)],
        [(763, 750), (780, 752), (807, 780), (797, 785), (767, 768)],
        [(1142, 758), (1163, 737), (1173, 740), (1160, 763), (1147, 767)],
        [(907, 520), (943, 520), (940, 540), (927, 560), (908, 557)],
        [(1057, 520), (1072, 522), (1070, 555), (1060, 555)],
    ],
}

# ───────────────────────────── Mãos ─────────────────────────────

HAND_POLYS = {
    "point_l": [
        (1410, 935), (1427, 918), (1450, 902), (1483, 892), (1523, 881), (1570, 868), (1597, 860), (1620, 853),
        (1637, 855), (1649, 866), (1649, 882), (1638, 897), (1620, 910), (1590, 923), (1570, 928), (1583, 947),
        (1587, 960), (1582, 975), (1588, 988), (1590, 1000), (1585, 1012), (1580, 1018), (1580, 1030),
        (1573, 1047), (1560, 1057), (1537, 1060), (1517, 1057), (1510, 1052), (1497, 1057), (1477, 1060),
        (1457, 1057), (1437, 1047), (1424, 1040)],
    "open_l": [
        (1308, 1130), (1307, 1107), (1308, 1087), (1317, 1067), (1333, 1043), (1347, 1023), (1352, 1000),
        (1355, 987), (1367, 980), (1380, 982), (1392, 990), (1397, 1007), (1397, 1023), (1393, 1043),
        (1388, 1060), (1400, 1060), (1433, 1053), (1460, 1043), (1487, 1028), (1510, 1022), (1527, 1025),
        (1538, 1033), (1537, 1047), (1530, 1055), (1547, 1058), (1563, 1063), (1570, 1072), (1569, 1087),
        (1563, 1093), (1568, 1103), (1567, 1117), (1553, 1127), (1542, 1133), (1543, 1142), (1540, 1152),
        (1527, 1163), (1500, 1178), (1467, 1187), (1440, 1193), (1410, 1200), (1390, 1203), (1372, 1201)],
    "fist_r": [
        (308, 827), (287, 825), (260, 817), (227, 797), (200, 770), (182, 740), (177, 720), (180, 703),
        (187, 690), (185, 677), (190, 660), (207, 645), (210, 630), (225, 605), (250, 600), (260, 584),
        (280, 572), (297, 574), (320, 585), (340, 605), (350, 621), (370, 625), (390, 640), (407, 667),
        (410, 693), (408, 720), (400, 753)],
    "fist_l": [
        (1347, 708), (1337, 687), (1327, 657), (1323, 630), (1330, 610), (1347, 590), (1357, 578),
        (1370, 572), (1375, 573), (1390, 550), (1405, 527), (1430, 523), (1452, 532), (1466, 550),
        (1486, 553), (1507, 578), (1512, 586), (1527, 593), (1538, 610), (1540, 627), (1550, 640),
        (1556, 655), (1556, 670), (1548, 690), (1534, 710), (1508, 737), (1488, 753), (1468, 767),
        (1447, 773)],
    "spread_r": [
        (388, 1302), (370, 1313), (343, 1325), (310, 1322), (277, 1315), (250, 1333), (230, 1345),
        (213, 1345), (205, 1337), (205, 1327), (217, 1313), (237, 1297), (260, 1280), (243, 1273),
        (217, 1277), (193, 1280), (177, 1277), (167, 1263), (168, 1250), (180, 1243), (217, 1233),
        (250, 1230), (265, 1227), (250, 1217), (217, 1205), (190, 1197), (175, 1183), (173, 1170),
        (183, 1162), (200, 1158), (230, 1163), (260, 1170), (290, 1183), (293, 1180), (273, 1160),
        (247, 1133), (237, 1113), (238, 1100), (250, 1092), (267, 1095), (290, 1110), (323, 1143),
        (350, 1170), (368, 1177), (373, 1153), (383, 1133), (400, 1120), (413, 1117), (425, 1127),
        (425, 1143), (417, 1163), (413, 1183), (417, 1190)],
    "spread_l": [
        (1325, 857), (1317, 837), (1312, 817), (1313, 790), (1313, 777), (1307, 750), (1302, 737),
        (1307, 725), (1320, 721), (1337, 725), (1350, 740), (1357, 753), (1360, 770), (1363, 778),
        (1383, 750), (1410, 703), (1430, 677), (1443, 668), (1457, 670), (1465, 680), (1462, 700),
        (1450, 727), (1437, 747), (1430, 765), (1447, 753), (1477, 727), (1503, 707), (1520, 705),
        (1530, 715), (1530, 730), (1517, 750), (1490, 773), (1467, 797), (1463, 803), (1497, 790),
        (1523, 777), (1543, 773), (1557, 780), (1560, 793), (1553, 807), (1530, 820), (1497, 832),
        (1477, 840), (1483, 843), (1517, 847), (1540, 855), (1548, 863), (1547, 877), (1533, 883),
        (1510, 885), (1473, 880), (1457, 893), (1437, 913), (1413, 923), (1388, 922)],
}

# Lupa: polegar + palma (à esquerda do cabo) e os quatro dedos (à direita).
MAG_THUMB = [
    (1240, 1149), (1239, 1120), (1242, 1098), (1252, 1078), (1266, 1064), (1280, 1050), (1288, 1034),
    (1292, 1018), (1300, 1006), (1310, 1001), (1320, 1004), (1326, 1014), (1331, 1026), (1329, 1046),
    (1324, 1064), (1314, 1080), (1309, 1086), (1307, 1100), (1299, 1140), (1291, 1178), (1283, 1216),
    (1277, 1232), (1274, 1252),
]
MAG_FINGERS = [
    (1338, 1056), (1342, 1046), (1350, 1040), (1364, 1032), (1378, 1028), (1392, 1028), (1408, 1034),
    (1416, 1046), (1418, 1060), (1415, 1074), (1406, 1084), (1413, 1096), (1413, 1108), (1410, 1120),
    (1402, 1130), (1405, 1146), (1403, 1160), (1396, 1168), (1393, 1172), (1392, 1182), (1390, 1196),
    (1380, 1208), (1364, 1218), (1344, 1222), (1342, 1220), (1346, 1200), (1340, 1198), (1324, 1192),
    (1314, 1180), (1311, 1172), (1316, 1160), (1310, 1152), (1309, 1140), (1316, 1130), (1314, 1120),
    (1313, 1108), (1320, 1094), (1332, 1086), (1340, 1082), (1348, 1078), (1338, 1072), (1336, 1064),
]
MAG_PROP = [
    (1255, 600), (1590, 600), (1590, 975), (1430, 990), (1395, 1000), (1390, 1012), (1340, 1236), (1338, 1248),
    (1332, 1258), (1322, 1265), (1312, 1268), (1300, 1267), (1290, 1262), (1280, 1256), (1273, 1248),
    (1271, 1238), (1272, 1232), (1326, 1012), (1324, 996), (1300, 990), (1255, 950),
]
MAG_HANDLE = [(1326, 1012), (1390, 1012), (1340, 1236), (1272, 1236)]

# Bússola: cilindro = elipse da borda superior arrastada pela altura (ajuste por mínimos quadrados).
COMPASS_CYL = {"cx": 1340.85, "cy": 1073.27, "a": 104.86, "b": 69.70, "theta": -0.2833, "dx": 8.40, "h": 31.05}
COMPASS_FINGERS = [
    [(1448, 1047), (1457, 1033), (1467, 1030), (1477, 1035), (1483, 1053), (1489, 1078), (1487, 1092),
     (1477, 1110), (1470, 1103), (1460, 1087), (1450, 1062)],
    [(1425, 1085), (1430, 1077), (1440, 1072), (1450, 1075), (1460, 1090), (1473, 1112), (1477, 1128),
     (1473, 1147), (1463, 1157), (1452, 1162), (1447, 1137), (1433, 1113), (1426, 1098)],
    [(1397, 1115), (1403, 1107), (1413, 1103), (1423, 1107), (1437, 1127), (1448, 1147), (1451, 1163),
     (1445, 1177), (1433, 1188), (1418, 1197), (1415, 1170), (1405, 1147), (1397, 1128)],
    [(1368, 1147), (1373, 1138), (1385, 1134), (1395, 1137), (1407, 1153), (1415, 1170), (1417, 1187),
     (1412, 1203), (1397, 1215), (1382, 1218), (1368, 1200), (1368, 1178), (1367, 1160)],
]
COMPASS_PALM = [
    (1263, 1165), (1285, 1165), (1295, 1172), (1320, 1178), (1340, 1177), (1368, 1172), (1368, 1147),
    (1385, 1134), (1397, 1128), (1397, 1115), (1413, 1103), (1425, 1085), (1440, 1072), (1448, 1047),
    (1467, 1030), (1483, 1053), (1489, 1078), (1487, 1092), (1477, 1110), (1477, 1128), (1473, 1147),
    (1463, 1157), (1451, 1163), (1445, 1177), (1433, 1188), (1418, 1197), (1412, 1203), (1400, 1217),
    (1380, 1230), (1360, 1236), (1337, 1237),
]
COMPASS_THUMB = [(1270, 1035), (1295, 1000), (1305, 975), (1322, 966), (1340, 970), (1352, 990), (1356, 1010),
                 (1340, 1020), (1300, 1035)]
COMPASS_LID = [(1370, 815), (1560, 815), (1560, 1027), (1440, 1027), (1425, 1034), (1405, 1022), (1390, 1003),
               (1375, 990), (1368, 960)]
COMPASS_KNOB = [(1248, 1150), (1256, 1139), (1266, 1135), (1278, 1139), (1286, 1150), (1288, 1160),
                (1281, 1170), (1268, 1171), (1256, 1163), (1249, 1158)]
COMPASS_RING = {"center": (1251.5, 1179.0), "outer": 37.5, "inner": 18.5}

# Mapa: contorno externo do pergaminho (inclui a borda escondida pelas mãos).
MAP_POLY = [
    (932, 1062), (936, 1060), (1020, 1087), (1025, 1100), (1040, 1090), (1090, 1104), (1160, 1078),
    (1235, 1060), (1300, 1067), (1306, 1087), (1318, 1069), (1355, 1071), (1380, 1062), (1380, 1056),
    (1406, 986), (1412, 983), (1436, 986), (1456, 996), (1472, 1014), (1475, 1027), (1470, 1042),
    (1460, 1064), (1440, 1108), (1420, 1150), (1405, 1188), (1367, 1336), (1361, 1362), (1354, 1410),
    (1313, 1429), (1307, 1419), (1300, 1436), (1255, 1462), (1235, 1463), (1180, 1456), (1140, 1450),
    (1110, 1463), (1078, 1471), (1071, 1460), (1060, 1477), (1000, 1493), (947, 1484), (940, 1471),
    (932, 1480), (875, 1467), (840, 1459), (853, 1420), (868, 1380), (903, 1227), (910, 1203), (918, 1163),
    (920, 1150), (933, 1145), (925, 1132), (926, 1100),
]
MAP_HAND_R = [
    (880, 1225), (900, 1219), (917, 1228), (940, 1236), (967, 1248), (978, 1263), (976, 1277), (964, 1281),
    (977, 1298), (974, 1317), (961, 1321), (961, 1337), (949, 1351), (941, 1361), (930, 1371), (900, 1378),
    (873, 1381), (857, 1378), (843, 1374), (820, 1371), (820, 1225),
]
MAP_HAND_L = [
    (1401, 1191), (1410, 1178), (1430, 1188), (1436, 1206), (1427, 1226), (1431, 1245), (1421, 1265),
    (1421, 1281), (1409, 1300), (1406, 1320), (1393, 1333), (1368, 1337), (1348, 1327), (1343, 1311),
    (1340, 1290), (1339, 1260), (1344, 1247), (1359, 1237), (1358, 1215), (1374, 1199),
]


# ───────────────────────────── Utilitários ─────────────────────────────

@lru_cache(maxsize=None)
def _load(pose: str) -> np.ndarray:
    path = POSES_DIR / f"chr_lucas_{pose}.png"
    arr = np.array(Image.open(path).convert("RGBA"))
    arr.setflags(write=False)
    return arr


def load(pose: str) -> np.ndarray:
    """RGBA float32 (alfa reto) da pose original, nunca modificada no disco."""
    return _load(pose).astype(np.float32)


def disk(r: int) -> np.ndarray:
    return cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * r + 1, 2 * r + 1))


def dilate(mask: np.ndarray, r: int) -> np.ndarray:
    return cv2.dilate(mask.astype(np.float32), disk(r))


def poly_mask(points, ss: int = 4) -> np.ndarray:
    """Máscara antialias (0..1) de um polígono, por supersampling na caixa do polígono."""
    pts = np.asarray(points, np.float64)
    x0, y0 = np.maximum(np.floor(pts.min(axis=0)).astype(int) - 2, 0)
    x1, y1 = np.minimum(np.ceil(pts.max(axis=0)).astype(int) + 2, [W, H])
    hi = np.zeros(((y1 - y0) * ss, (x1 - x0) * ss), np.uint8)
    cv2.fillPoly(hi, [np.round((pts - [x0, y0]) * ss).astype(np.int32)], 255)
    out = np.zeros((H, W), np.float32)
    out[y0:y1, x0:x1] = cv2.resize(hi, (x1 - x0, y1 - y0), interpolation=cv2.INTER_AREA) / 255.0
    return out


def luminance(rgb: np.ndarray) -> np.ndarray:
    return rgb[..., 0] * 0.299 + rgb[..., 1] * 0.587 + rgb[..., 2] * 0.114


def nearest_fill(rgb: np.ndarray, known: np.ndarray, target: np.ndarray) -> None:
    """Copia para os pixels `target` a cor do pixel `known` mais próximo (no próprio array)."""
    if not target.any():
        return
    ys, xs = np.nonzero(target)
    y0, y1 = max(ys.min() - 24, 0), min(ys.max() + 25, H)
    x0, x1 = max(xs.min() - 24, 0), min(xs.max() + 25, W)
    _, (iy, ix) = ndimage.distance_transform_edt(~known[y0:y1, x0:x1], return_indices=True)
    sub = rgb[y0:y1, x0:x1]
    t = target[y0:y1, x0:x1]
    sub[t] = sub[iy[t], ix[t]]


def cut(src: np.ndarray, mask: np.ndarray, push: int = 3) -> np.ndarray:
    """
    Recorta `src` (RGBA float) por uma máscara traçada na borda externa do contorno.
    Bordas livres (junto ao transparente) usam o antialias original; bordas de contato (contra outra
    parte) usam o antialias do polígono com cor tirada do miolo, sem halo da peça vizinha.
    """
    sa = src[..., 3] / 255.0
    free = cv2.dilate((sa < 0.03).astype(np.uint8), disk(push + 2)) > 0
    grown = dilate(mask, push)
    m = np.where(free, grown, mask).astype(np.float32)
    closed = cv2.morphologyEx(m, cv2.MORPH_CLOSE, disk(push + 2))
    m = np.maximum(m, np.minimum(closed, grown))          # fecha furos entre o miolo e a faixa livre
    out = src.copy()
    out[..., 3] = np.minimum(m, sa) * 255.0
    core = mask > 0.999
    band = (out[..., 3] > 0) & ~core & ~free & (m <= mask + 1e-3)
    inner = cv2.erode(core.astype(np.uint8), disk(1)) > 0
    rgb = out[..., :3]
    nearest_fill(rgb, inner, band)
    return out


def over(bottom: np.ndarray, top: np.ndarray) -> np.ndarray:
    ta = top[..., 3:4] / 255.0
    ba = bottom[..., 3:4] / 255.0
    a = ta + ba * (1 - ta)
    rgb = (top[..., :3] * ta + bottom[..., :3] * ba * (1 - ta)) / np.maximum(a, 1e-6)
    return np.concatenate([rgb, a * 255.0], axis=2).astype(np.float32)


def layer(rgb: np.ndarray, alpha01: np.ndarray) -> np.ndarray:
    return np.dstack([rgb, alpha01 * 255.0]).astype(np.float32)


def blend(a: np.ndarray, b: np.ndarray, t: np.ndarray) -> np.ndarray:
    """Mistura premultiplicada: a*(1-t) + b*t."""
    pa, pb = a.copy(), b.copy()
    pa[..., :3] *= pa[..., 3:4] / 255.0
    pb[..., :3] *= pb[..., 3:4] / 255.0
    mix = pa * (1 - t[..., None]) + pb * t[..., None]
    mix[..., :3] *= 255.0 / np.maximum(mix[..., 3:4], 1.0)
    return mix.astype(np.float32)


def warp(rgba: np.ndarray, matrix, inverse: bool) -> np.ndarray:
    """inverse=True traz uma pose para o canvas da idle; False leva uma camada da idle para a pose."""
    pre = rgba.copy()
    pre[..., :3] *= pre[..., 3:4] / 255.0
    flags = cv2.INTER_CUBIC | (cv2.WARP_INVERSE_MAP if inverse else 0)
    out = cv2.warpAffine(pre, np.float32(matrix), (W, H), flags=flags, borderValue=(0, 0, 0, 0))
    a = np.clip(out[..., 3], 0, 255)
    rgb = np.clip(out[..., :3] * 255.0 / np.maximum(a, 1.0)[..., None], 0, 255)
    return np.dstack([rgb, a]).astype(np.float32)


def aligned(pose: str) -> np.ndarray:
    """Pose trazida para o canvas da idle pelo alinhamento da cabeça."""
    return load(pose) if pose == "pose_idle" else warp(load(pose), TO_POSE[pose], inverse=True)


def face_aligned(pose: str) -> np.ndarray:
    """Como `aligned`, com o nariz casado ao da idle (para sobreposições de boca e olhos)."""
    if pose not in FACE_NUDGE:
        return aligned(pose)
    matrix = np.float32(TO_POSE[pose])
    dx, dy = FACE_NUDGE[pose]
    matrix[:, 2] -= matrix[:, :2] @ np.float32([dx, dy])
    return warp(load(pose), matrix, inverse=True)


def feather_in(region: np.ndarray, width: float) -> np.ndarray:
    """Alfa 0 na borda da região e 1 a `width` px para dentro."""
    dist = cv2.distanceTransform((region > 0.5).astype(np.uint8), cv2.DIST_L2, 5)
    return np.clip(dist / width, 0, 1).astype(np.float32)


def smooth_fill(rgb: np.ndarray, known: np.ndarray, target: np.ndarray, sigmas=(5, 12, 28, 60)) -> np.ndarray:
    """Preenche `target` com a média gaussiana (normalizada) dos pixels `known`, do local ao amplo."""
    ys, xs = np.nonzero(target)
    pad = 120
    y0, y1 = max(ys.min() - pad, 0), min(ys.max() + pad, H)
    x0, x1 = max(xs.min() - pad, 0), min(xs.max() + pad, W)
    sub = rgb[y0:y1, x0:x1].astype(np.float32)
    k = known[y0:y1, x0:x1].astype(np.float32)
    todo = target[y0:y1, x0:x1].copy()
    out = sub.copy()
    for sigma in sigmas:
        den = cv2.GaussianBlur(k, (0, 0), sigma, borderType=cv2.BORDER_REFLECT)
        num = cv2.GaussianBlur(sub * k[..., None], (0, 0), sigma, borderType=cv2.BORDER_REFLECT)
        hit = todo & (den > 0.04)
        out[hit] = num[hit] / den[hit][:, None]
        todo &= ~hit
    result = rgb.copy()
    result[y0:y1, x0:x1] = out
    return result


def color_match(src: np.ndarray, ref: np.ndarray, region: np.ndarray) -> np.ndarray:
    """Ajusta a pele de `src` à de `ref` pela diferença medida num anel em volta da região."""
    ring = (dilate(region, 18) > 0.5) & ~(region > 0.5)
    diff = ref[..., :3] - src[..., :3]
    ring &= (luminance(ref) > 85) & (luminance(src) > 85) & (np.abs(diff).max(axis=2) < 40)
    ring &= (src[..., 3] > 250) & (ref[..., 3] > 250)
    target = region > 0.01
    field = smooth_fill(np.where(ring[..., None], diff, 0.0), ring, target, sigmas=(14, 30, 60, 120))
    return np.clip(src[..., :3] + np.where(target[..., None], field, 0.0), 0, 255)


def finalize(piece: np.ndarray) -> np.ndarray:
    out = np.clip(np.round(piece), 0, 255).astype(np.uint8)
    out[out[..., 3] < 6] = 0
    labels, count = ndimage.label(out[..., 3] > 0)
    if count > 1:
        areas = np.bincount(labels.ravel())
        specks = np.flatnonzero(areas < 80)
        out[np.isin(labels, specks[specks > 0])] = 0
    return out


def padded_crop(rgba: np.ndarray) -> tuple[np.ndarray, int, int]:
    ys, xs = np.nonzero(rgba[..., 3])
    x0, x1 = int(xs.min()) - MARGIN, int(xs.max()) + 1 + MARGIN
    y0, y1 = int(ys.min()) - MARGIN, int(ys.max()) + 1 + MARGIN
    out = np.zeros((y1 - y0, x1 - x0, 4), np.uint8)
    sx0, sy0, sx1, sy1 = max(x0, 0), max(y0, 0), min(x1, W), min(y1, H)
    out[sy0 - y0:sy1 - y0, sx0 - x0:sx1 - x0] = rgba[sy0:sy1, sx0:sx1]
    return out, x0, y0


def bleed(rgba: np.ndarray) -> np.ndarray:
    out = rgba.copy()
    opaque = out[..., 3] > 0
    distance, (iy, ix) = ndimage.distance_transform_edt(~opaque, return_indices=True)
    near = (~opaque) & (distance <= BLEED)
    out[near, :3] = out[iy[near], ix[near], :3]
    return out


# ───────────────────────────── Cabeças ─────────────────────────────

def draw_hair_dome(idle: np.ndarray) -> np.ndarray:
    """Placeholder do alto da cabeça: cor do cabelo da pose damage, mechas e contorno. Redesenhar."""
    sample = aligned("damage")[380:470, 850:1150]
    lum = luminance(sample)
    hair = sample[(lum > 30) & (lum < 80) & (sample[..., 3] > 250)][:, :3]
    base = tuple(int(v) for v in np.median(hair, axis=0))
    light = tuple(int(min(255, v * 1.35 + 8)) for v in base)
    line = (38, 19, 12)
    ss = 3
    im = Image.new("RGBA", (W * ss // 1, 800 * ss), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    pts = [(x * ss, y * ss) for x, y in DOME]
    d.polygon(pts, fill=base + (255,))
    rng = np.random.default_rng(7)
    crown = np.array([905.0, 322.0])
    for end_x in np.linspace(548, 1215, 14):
        end = np.array([end_x + rng.uniform(-14, 14), 615 - 0.22 * abs(end_x - 900) + rng.uniform(-25, 20)])
        ctrl = np.array([(crown[0] + end[0]) / 2 + (end[0] - crown[0]) * 0.28, crown[1] + rng.uniform(-18, 30)])
        ts = np.linspace(0.08, 0.92, 30)[:, None]
        curve = (1 - ts) ** 2 * crown + 2 * (1 - ts) * ts * ctrl + ts ** 2 * end
        for i in range(len(curve) - 1):
            width = max(1, int(round(8 * ss * np.sin(np.pi * (i + 0.5) / len(curve)))))
            d.line([tuple(curve[i] * ss), tuple(curve[i + 1] * ss)], fill=light + (255,), width=width)
    d.line(pts + pts[:2], fill=line + (255,), width=11 * ss, joint="curve")
    small = np.array(im.resize((W, 800), Image.LANCZOS)).astype(np.float32)
    out = np.zeros((H, W, 4), np.float32)
    out[:800] = small
    # em repouso o domo precisa ficar inteiro atrás do chapéu
    inside = cv2.erode((idle[..., 3] > 250).astype(np.uint8), disk(5)).astype(np.float32)
    out[..., 3] *= cv2.GaussianBlur(inside, (0, 0), 0.8)
    return out


def straw_mask(rgba: np.ndarray) -> np.ndarray:
    """Pixels cor de palha (chapéu) que sobram entre as mechas."""
    return (luminance(rgba) > 105) & (rgba[..., 0] - rgba[..., 1] < 56) & (rgba[..., 3] > 0)


def hair_patch(idle: np.ndarray) -> np.ndarray:
    """Franja da pose damage, sem os pixels de palha do chapéu nem a testa (acima da aba fica só cabelo)."""
    src = aligned("damage")
    region = poly_mask(HAIR_PATCH)
    src[..., :3] = color_match(src, idle, region)
    straw = straw_mask(src) & (dilate(region, 6) > 0.5)
    skin = (luminance(src) > 55) & (src[..., 0] - src[..., 1] > 52) & (dilate(region, 6) > 0.5)
    top = np.ones((H, W), np.uint8)
    cv2.polylines(top, [np.array(HAIR_TOP, np.int32)], False, 0, 1)
    ramp = np.clip(cv2.distanceTransform(top, cv2.DIST_L2, 5) / 14.0, 0, 1)
    inside = cv2.erode((idle[..., 3] > 250).astype(np.uint8), disk(5)).astype(np.float32)
    hat = cv2.erode(poly_mask(IDLE_HAT), disk(1))
    alpha = np.minimum(cv2.GaussianBlur(region, (0, 0), 1.6), hat) * ramp * inside   # nada aparece sob a aba
    alpha *= 1 - cv2.GaussianBlur(dilate(straw.astype(np.float32), 2), (0, 0), 1.0)
    alpha *= 1 - cv2.GaussianBlur(dilate(skin.astype(np.float32), 3), (0, 0), 1.2)
    out = src.copy()
    out[..., 3] = src[..., 3] * alpha
    return out


def shift_points(points, pose: str):
    tx, ty = TO_POSE[pose][0][2], TO_POSE[pose][1][2]
    return [(x + tx, y + ty) for x, y in points]


def build_heads(idle: np.ndarray, mouths: dict[str, np.ndarray]) -> dict[str, tuple[np.ndarray, str]]:
    """nome -> (camada no canvas da própria pose, pose de origem)."""
    dome, patch = draw_hair_dome(idle), hair_patch(idle)
    patch[..., 3] = np.minimum(patch[..., 3], dome[..., 3])
    dome = over(dome, layer(np.full((H, W, 3), OUTLINE_RGB, np.float32), poly_mask(BRIM_CORNER)))
    heads: dict[str, tuple[np.ndarray, str]] = {}

    def to_pose(part: np.ndarray, pose: str) -> np.ndarray:
        return part if pose == "pose_idle" else warp(part, TO_POSE[pose], inverse=False)

    def aligned_head(pose: str, src: np.ndarray) -> np.ndarray:
        visible = cut(src, poly_mask(shift_points(HEAD_IDLE, pose)))
        sliver = poly_mask(shift_points(JAW_SLIVER, pose))[..., None]
        visible[..., :3] = visible[..., :3] * (1 - sliver) + np.float32(OUTLINE_RGB) * sliver
        overlap = poly_mask(shift_points(CHIN_OVERLAP, pose))
        visible = over(layer(np.full((H, W, 3), OUTLINE_RGB, np.float32), overlap * (visible[..., 3] < 250)), visible)
        return over(over(to_pose(dome, pose), visible), to_pose(patch, pose))

    closed = aligned_head("pose_idle", idle)
    heads["chr_lucas_head_base__closed"] = (closed, "pose_idle")
    heads["chr_lucas_head_base__open"] = (over(closed, mouths["open_small_talk"]), "speaking")
    heads["chr_lucas_head_speaking"] = (aligned_head("speaking", load("speaking")), "speaking")
    heads["chr_lucas_head_incentive"] = (aligned_head("incentive", load("incentive")), "incentive")

    region = poly_mask(shift_points(DOUBT_HAND, "gentle_doubt"))
    idle_there = warp(idle, TO_POSE["gentle_doubt"], inverse=False)
    doubt = load("gentle_doubt")
    idle_there[..., :3] = color_match(idle_there, doubt, region)
    doubt_src = blend(doubt, idle_there, cv2.GaussianBlur(region, (0, 0), 1.6))
    heads["chr_lucas_head_gentle_doubt"] = (aligned_head("gentle_doubt", doubt_src), "gentle_doubt")

    visible = cut(load("pose_victory"), poly_mask(HEAD_VICTORY))
    straw = straw_mask(visible) & (np.mgrid[0:H, 0:W][0] < 450)            # lascas da aba no alto do cabelo
    visible[..., 3] *= 1 - np.clip(dilate(straw.astype(np.float32), 1), 0, 1)
    ear = to_pose(cut(idle, poly_mask(EAR_IDLE)), "pose_victory")
    under = over(to_pose(dome, "pose_victory"), ear)
    heads["chr_lucas_head_victory"] = (over(over(under, visible), to_pose(patch, "pose_victory")), "pose_victory")

    visible = cut(load("damage"), poly_mask(HEAD_DAMAGE))
    straw = straw_mask(visible) & (np.mgrid[0:H, 0:W][0] < 450)
    visible[..., 3] *= 1 - np.clip(dilate(straw.astype(np.float32), 1), 0, 1)
    heads["chr_lucas_head_startled"] = (over(to_pose(dome, "damage"), visible), "damage")
    return heads


def neck_bleed(idle: np.ndarray) -> np.ndarray:
    """Sangria do pescoço: semicírculo centrado no pivô, para ficar SOB a gola (compartilhada)."""
    cx, cy = NECK["pose_idle"]
    r = 80
    arc = [(cx + r * np.cos(a), cy + r * np.sin(a)) for a in np.linspace(0, np.pi, 48)]
    shape = [(cx - r, 1028), (cx + r, 1028)] + arc
    skin = idle[1040:1072, 870:940]
    pick = skin[(luminance(skin) > 70) & (luminance(skin) < 150) & (skin[..., 3] > 250)][:, :3]
    color = np.median(pick, axis=0)
    mask = poly_mask(shape)
    rgb = np.empty((H, W, 3), np.float32)
    rgb[:] = color
    ss = 4
    lines = Image.new("L", (W * ss // 4, 200 * ss), 0)
    ox, oy = 700, 1000
    d = ImageDraw.Draw(lines)
    for x in (cx - r + 5, cx + r - 5):
        d.line([((x - ox) * ss, (1028 - oy) * ss), ((x - ox) * ss, (cy + 4 - oy) * ss)], fill=255, width=10 * ss)
    small = np.array(lines.resize((lines.width // ss, lines.height // ss), Image.LANCZOS)) / 255.0
    line = np.zeros((H, W), np.float32)
    line[oy:oy + small.shape[0], ox:ox + small.shape[1]] = small
    rgb = rgb * (1 - line[..., None]) + np.array([38, 19, 12], np.float32) * line[..., None]
    return layer(rgb, mask)


# ───────────────────────────── Bocas, olhos, pálpebra ─────────────────────────────

def overlay_from(src: np.ndarray, idle: np.ndarray, region: np.ndarray, feather: float) -> np.ndarray:
    rgb = color_match(src, idle, region)
    head = poly_mask(HEAD_IDLE)
    alpha = feather_in(region, feather) * np.minimum(head, idle[..., 3] / 255.0)
    return layer(rgb, alpha)


def mouthless_skin(idle: np.ndarray, region: np.ndarray) -> np.ndarray:
    """Idle sem o sorriso nem a sombra do lábio (inpaint), base para bocas sintéticas."""
    rgb = idle[..., :3].astype(np.uint8)
    inner = cv2.erode((region > 0.5).astype(np.uint8), disk(3)) > 0
    median = np.median(rgb[inner], axis=0)
    features = inner & (np.abs(rgb.astype(np.float32) - median).max(axis=2) > 16)
    features = cv2.dilate(features.astype(np.uint8), disk(5))
    out = idle.copy()
    out[..., :3] = cv2.inpaint(rgb, features, 9, cv2.INPAINT_TELEA)
    return out


def draw_round_o(skin: np.ndarray) -> np.ndarray:
    """Boca em O: nenhuma pose tem essa forma; desenho provisório no estilo do traço."""
    ss = 4
    ox, oy = 860, 800
    im = Image.new("RGBA", (200 * ss, 220 * ss), (0, 0, 0, 0))

    def box(cx, cy, rx, ry):
        return [(cx - rx - ox) * ss, (cy - ry - oy) * ss, (cx + rx - ox) * ss, (cy + ry - oy) * ss]

    d = ImageDraw.Draw(im)
    d.ellipse(box(950, 906, 58, 66), fill=(52, 22, 14, 255))
    inner = Image.new("RGBA", im.size, (0, 0, 0, 0))
    di = ImageDraw.Draw(inner)
    di.ellipse(box(950, 906, 47, 55), fill=(104, 38, 32, 255))
    di.ellipse(box(950, 966, 44, 30), fill=(205, 101, 92, 255))
    di.ellipse(box(950, 838, 56, 27), fill=(250, 242, 232, 255))
    clip = Image.new("L", im.size, 0)
    ImageDraw.Draw(clip).ellipse(box(950, 906, 47, 55), fill=255)
    im.paste(inner, (0, 0), clip)
    ImageDraw.Draw(im).arc(box(950, 972, 34, 16), 35, 145, fill=(150, 80, 55, 255), width=6 * ss)
    small = np.array(im.resize((200, 220), Image.LANCZOS)).astype(np.float32)
    mouth = np.zeros((H, W, 4), np.float32)
    mouth[oy:oy + 220, ox:ox + 200] = small
    return over(skin, mouth)


def build_mouths(idle: np.ndarray) -> dict[str, np.ndarray]:
    region = poly_mask(MOUTH_REGION)
    out: dict[str, np.ndarray] = {}
    for name, pose in MOUTHS.items():
        if name == "round_o":
            src = draw_round_o(mouthless_skin(idle, region))
        elif name == "pursed":
            hand = cv2.GaussianBlur(poly_mask(DOUBT_HAND), (0, 0), 1.2)
            src = blend(aligned(pose), idle, hand)
        else:
            src = face_aligned(pose)
        out[name] = overlay_from(src, idle, region, 7.0)
        if name == "laugh":      # o canto curvo passa um pouco acima da região: entra só o traço
            corner = np.zeros((H, W), bool)
            corner[778:815, 795:875] = True
            stroke = cv2.GaussianBlur(dilate((corner & (luminance(src) < 90)).astype(np.float32), 2), (0, 0), 0.8)
            out[name][..., 3] = np.maximum(out[name][..., 3], stroke * 255.0)
    # boca aberta usada em head_base__open (fala)
    out["open_small_talk"] = overlay_from(aligned("speaking"), idle, region, 7.0)
    return out


def eye_region() -> np.ndarray:
    return np.maximum(poly_mask(EYE_REGION_R), poly_mask(EYE_REGION_L)) * (1 - poly_mask(FRINGE_CUT))


def union_mask(polygons) -> np.ndarray:
    out = np.zeros((H, W), np.float32)
    for points in polygons:
        out = np.maximum(out, poly_mask(points))
    return out


def expression_eyes(idle: np.ndarray, pose: str) -> np.ndarray:
    """Pele limpa sobre os olhos e sobrancelhas neutros + traços da expressão vindos da pose girada."""
    erase = (dilate(union_mask(NEUTRAL_FEATURES), 6) > 0.5) & ~(poly_mask(NOSE_KEEP) > 0.5)
    lum = luminance(idle)
    skin = (dilate(erase.astype(np.float32), 34) > 0.5) & ~erase & (lum > 92) & (lum < 172)
    skin &= (idle[..., 0] - idle[..., 2] > 70) & (idle[..., 3] > 250)
    clean = smooth_fill(idle[..., :3], skin, erase)
    head = np.minimum(poly_mask(HEAD_IDLE), idle[..., 3] / 255.0)
    fringe = poly_mask(FRINGE_CUT)
    soft = cv2.GaussianBlur(dilate(erase.astype(np.float32), 2), (0, 0), 1.4)
    base_rgb = np.where(erase[..., None], clean, idle[..., :3])
    base = layer(base_rgb, soft * head * (1 - fringe))
    features = cv2.GaussianBlur(dilate(union_mask(EYE_FEATURES[pose] + RAISED_BROWS[pose]), 2), (0, 0), 0.8)
    src = face_aligned(pose)
    # sobre a franja da idle entra só o traço escuro da sobrancelha, sem a pele em volta
    halo = (fringe > 0.5) & (luminance(src) > 68)
    features = features * (1 - cv2.GaussianBlur(halo.astype(np.float32), (0, 0), 0.8))
    # o ajuste de cor é da pele: sobrancelha e traço ficam com a cor original
    weight = np.clip((luminance(src) - 70.0) / 40.0, 0.0, 1.0)[..., None]
    rgb = src[..., :3] * (1 - weight) + color_match(src, idle, features) * weight
    top = layer(rgb, features * head)
    return over(base, top)


def build_eyes(idle: np.ndarray) -> dict[str, np.ndarray]:
    region = eye_region()
    brim = np.clip(cv2.GaussianBlur(dilate(poly_mask(IDLE_HAT), 7), (0, 0), 1.0), 0, 1)
    face_edge = (feather_in(region, 10.0) < 1.0) & (np.mgrid[0:H, 0:W][1] > 1170)
    out = {}
    for name, pose in EYES.items():
        if pose in EYE_FEATURES:
            out[name] = expression_eyes(idle, pose)
            continue
        piece = overlay_from(face_aligned(pose), idle, region, 8.0)
        # traço escuro junto à aba ou na borda direita é do chapéu ou do contorno do rosto, não do olho
        stray = (face_edge & (luminance(piece) < 70) & (piece[..., 3] > 0)).astype(np.float32)
        piece[..., 3] *= (1 - np.clip(cv2.GaussianBlur(dilate(stray, 1), (0, 0), 0.8), 0, 1)) * (1 - brim)
        out[name] = piece
    return out


def bezier(p0, p1, p2, n=48) -> np.ndarray:
    t = np.linspace(0, 1, n)[:, None]
    p0, p1, p2 = (np.array(p, np.float64) for p in (p0, p1, p2))
    return (1 - t) ** 2 * p0 + 2 * (1 - t) * t * p1 + t ** 2 * p2


def build_eyelid(idle: np.ndarray) -> np.ndarray:
    """Pálpebras fechadas: nenhuma pose pisca; pele preenchida e cílios desenhados (provisório)."""
    lids = np.maximum(poly_mask(LID_R), poly_mask(LID_L))
    cover = dilate(lids, 9)
    lum = luminance(idle)
    rgb = idle[..., :3]
    median = np.median(rgb[(dilate(cover, 14) > 0.5) & ~(cover > 0.01) & (lum > 90) & (lum < 160)], axis=0)
    skin = (np.abs(rgb - median).max(axis=2) < 22) & (idle[..., 3] > 250) & ~(dilate(lids, 6) > 0.01)
    filled = smooth_fill(rgb, skin, cover > 0.01, sigmas=(9, 18, 36, 70))
    ss = 4
    ox, oy = 700, 580
    im = Image.new("RGBA", (520 * ss, 240 * ss), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)

    def stroke(curve, width, color):
        for i in range(len(curve) - 1):
            w = width * (0.35 + 0.65 * np.sin(np.pi * (i + 0.5) / len(curve)))
            a = tuple((curve[i] - (ox, oy)) * ss)
            b = tuple((curve[i + 1] - (ox, oy)) * ss)
            d.line([a, b], fill=color, width=int(round(w * ss)))
            r = w * ss / 2
            d.ellipse([b[0] - r, b[1] - r, b[0] + r, b[1] + r], fill=color)

    dark = (44, 20, 13, 255)
    shade = (158, 84, 56, 255)
    stroke(bezier((774, 710), (851, 778), (932, 706)), 15, dark)
    stroke(bezier((1056, 703), (1110, 752), (1163, 696)), 14, dark)
    stroke(bezier((796, 690), (852, 664), (912, 686)), 6, shade)
    stroke(bezier((1071, 682), (1108, 660), (1148, 678)), 5, shade)
    for p0, p1, p2 in (((786, 721), (772, 726), (764, 738)), ((806, 734), (797, 746), (794, 757)),
                       ((1154, 707), (1166, 711), (1173, 723)), ((1138, 720), (1147, 731), (1150, 741))):
        stroke(bezier(p0, p1, p2, 16), 7, dark)
    small = np.array(im.resize((520, 240), Image.LANCZOS)).astype(np.float32)
    lines = np.zeros((H, W, 4), np.float32)
    lines[oy:oy + 240, ox:ox + 520] = small
    alpha = feather_in(cover, 5.0)
    return over(layer(filled, alpha), lines)


# ───────────────────────────── Mãos ─────────────────────────────

def wrist_cap(w1, w2, hand_poly) -> tuple[np.ndarray, tuple[float, float], float]:
    """Meio disco de antebraço real além do pulso (sangria de junta) centrado no pivô."""
    w1, w2 = np.array(w1, float), np.array(w2, float)
    c = (w1 + w2) / 2
    r = float(np.linalg.norm(w2 - w1) / 2)
    n = np.array([-(w2 - w1)[1], (w2 - w1)[0]]) / (2 * r)
    if np.dot(n, np.mean(hand_poly, axis=0) - c) > 0:
        n = -n
    u = (w1 - c) / r
    pts = [tuple(c + r * (np.cos(a) * u + np.sin(a) * n)) for a in np.linspace(0, np.pi, 40)]
    pts += [tuple(w2 - 3 * n), tuple(w1 - 3 * n)]
    return poly_mask(pts), (float(c[0]), float(c[1])), r


def compass_silhouette(grow: float = 0.0) -> np.ndarray:
    c = COMPASS_CYL
    t = np.linspace(0, 2 * np.pi, 180)
    cs, sn = np.cos(c["theta"]), np.sin(c["theta"])
    a, b = c["a"] + grow, c["b"] + grow
    x = c["cx"] + a * np.cos(t) * cs - b * np.sin(t) * sn
    y = c["cy"] + a * np.cos(t) * sn + b * np.sin(t) * cs
    pts = np.concatenate([np.stack([x, y], 1), np.stack([x + c["dx"], y + c["h"]], 1)]).astype(np.float32)
    hull = cv2.convexHull(pts)[:, 0, :]
    return poly_mask(hull)


def compass_ring() -> np.ndarray:
    cx, cy = COMPASS_RING["center"]
    t = np.linspace(0, 2 * np.pi, 90)

    def circle(r):
        return poly_mask(np.stack([cx + r * np.cos(t), cy + r * np.sin(t)], 1))

    return np.clip(circle(COMPASS_RING["outer"]) - circle(COMPASS_RING["inner"]), 0, 1)


def compass_fingers() -> np.ndarray:
    return np.maximum.reduce([poly_mask(f) for f in COMPASS_FINGERS])


HANDS = {
    # nome: (pose, pulso (2 pontos), lado, nota de retoque)
    "point_l": ("incentive", ((1410, 935), (1424, 1040)), "l", ""),
    "open_l": ("speaking", ((1308, 1130), (1372, 1201)), "l", ""),
    "fist_r": ("pose_victory", ((400, 753), (308, 827)), "r", ""),
    "fist_l": ("pose_victory", ((1347, 708), (1447, 773)), "l", ""),
    "spread_r": ("damage", ((417, 1190), (388, 1302)), "r", ""),
    "spread_l": ("damage", ((1325, 857), (1388, 922)), "l", ""),
    "hold_magnifier_l": ("learn_explain", ((1240, 1149), (1273, 1252)), "l",
                         "Só o que fica na frente do cabo (polegar, palma e dedos): usar sempre com a lupa por "
                         "baixo; a palma atrás do cabo não existe."),
    "hold_compass_l": ("compass", ((1263, 1165), (1337, 1237)), "l",
                       "Só o que fica na frente/fora da bússola (usar com a bússola por baixo); buracos da "
                       "argola são intencionais. Conferir o contorno do polegar atrás da caixa."),
}


def build_hand(name: str) -> tuple[np.ndarray, tuple[float, float]]:
    pose, (w1, w2), _, _ = HANDS[name]
    src = load(pose)
    if name == "hold_magnifier_l":
        outline = MAG_THUMB + MAG_FINGERS
        mask = np.maximum(poly_mask(MAG_THUMB), poly_mask(MAG_FINGERS))
    elif name == "hold_compass_l":
        outline = COMPASS_PALM
        behind = np.maximum(poly_mask(COMPASS_PALM), poly_mask(COMPASS_THUMB))
        mask = np.maximum(behind * (1 - compass_silhouette(-1.5)), compass_fingers())   # sobrepõe 1,5 px
    else:
        outline = HAND_POLYS[name]
        mask = poly_mask(outline)
    cap, pivot, _ = wrist_cap(w1, w2, outline)
    mask = np.maximum(mask, cap)
    if name == "hold_compass_l":
        knob_ring = np.maximum(compass_ring(), poly_mask(COMPASS_KNOB))
        mask = mask * (1 - knob_ring)
    piece = cut(src, mask)
    if name == "hold_magnifier_l":
        trim_to(piece, mask, poly_mask(MAG_HANDLE))      # sem fiapos do cabo na fresta dos dedos
    if name == "hold_compass_l":
        drop_slivers(piece)
    return piece, pivot


def drop_slivers(piece: np.ndarray, width: int = 5, skin_px: int = 500) -> None:
    """Tira lascas da borda da bússola e da argola: traços finos e ilhas quase sem pele."""
    solid = (piece[..., 3] > 127).astype(np.uint8)
    core = cv2.morphologyEx(solid, cv2.MORPH_OPEN, disk(width))
    piece[..., 3] *= dilate(core.astype(np.float32), width) > 0.5
    labels, count = ndimage.label(piece[..., 3] > 0)
    skin = (luminance(piece) > 80) & (piece[..., 3] > 127)
    for index in range(1, count + 1):
        island = labels == index
        if skin[island].sum() < skin_px:
            piece[island] = 0


# ───────────────────────────── Adereços ─────────────────────────────

def trim_to(prop: np.ndarray, shape: np.ndarray, fingers: np.ndarray) -> None:
    """Junto aos dedos, o contorno é só o do polígono: nada do traço da mão sobra no adereço."""
    near = dilate(fingers, 8) > 0.5
    prop[near, 3] = np.minimum(prop[near, 3], shape[near] * 255.0)


def build_magnifier() -> np.ndarray:
    src = load("learn_explain")
    prop = cut(src, poly_mask(MAG_PROP))
    handle = poly_mask(MAG_HANDLE)
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    left = 1326 - 0.2411 * (yy - 1012)
    right = 1390 - 0.2232 * (yy - 1012)
    hidden = np.maximum(poly_mask(MAG_FINGERS), poly_mask(MAG_THUMB))
    covered = (dilate(hidden, 13) > 0.5) & (handle > 0.01) & (yy >= 1015) & (yy <= 1227)

    # perfil transversal do cabo nas duas faixas sem dedos, extrudado ao longo do eixo
    s_axis = np.linspace(0, 1, 161)

    def profile(rows):
        samples = []
        for y in rows:
            x0 = 1326 - 0.2411 * (y - 1012)
            x1 = 1390 - 0.2232 * (y - 1012)
            xs = x0 + s_axis * (x1 - x0)
            samples.append(np.stack([ndimage.map_coordinates(src[..., c], [np.full_like(xs, y), xs], order=1)
                                     for c in range(3)], 1))
        return np.median(np.stack(samples), axis=0)

    top, bottom = profile(range(1015, 1023)), profile(range(1213, 1228))
    s = np.clip((xx[covered] - left[covered]) / (right[covered] - left[covered]), 0, 1)
    w = np.clip((yy[covered] - 1040) / (1210 - 1040), 0, 1)[:, None]
    synth = np.stack([(1 - w[:, 0]) * np.interp(s, s_axis, top[:, c]) + w[:, 0] * np.interp(s, s_axis, bottom[:, c])
                      for c in range(3)], 1)
    prop[covered, :3] = synth
    prop[covered, 3] = handle[covered] * 255.0
    trim_to(prop, np.maximum(poly_mask(MAG_PROP), handle), hidden)
    return prop


def fold(x: np.ndarray, lo: float, hi: float) -> np.ndarray:
    span = hi - lo
    y = np.mod(x - lo, 2 * span)
    return lo + np.where(y > span, 2 * span - y, y)


def build_compass() -> np.ndarray:
    src = load("compass")
    sil = compass_silhouette()
    body = np.maximum.reduce([sil, poly_mask(COMPASS_LID), poly_mask(COMPASS_KNOB), compass_ring()])
    prop = cut(src, body)
    covered = (dilate(compass_fingers(), 6) > 0.5) & (sil > 0.01)

    c = COMPASS_CYL
    cs, sn = np.cos(c["theta"]), np.sin(c["theta"])
    ys, xs = np.nonzero(covered)

    def local(x, y):
        u = ((x - c["cx"]) * cs + (y - c["cy"]) * sn) / c["a"]
        v = (-(x - c["cx"]) * sn + (y - c["cy"]) * cs) / c["b"]
        return u, v

    # t = quanto o pixel está descido na parede lateral (0 = face de cima)
    t = np.zeros(len(xs))
    done = np.zeros(len(xs), bool)
    for step in np.linspace(0, 1, 65):
        u, v = local(xs - step * c["dx"], ys - step * c["h"])
        hit = ~done & (np.hypot(u, v) <= 1.0)
        t[hit], done[hit] = step, True
    t[~done] = 1.0
    u, v = local(xs - t * c["dx"], ys - t * c["h"])
    r = np.hypot(u, v)
    phi = np.degrees(np.arctan2(v, u))

    def sample(angle):
        a = np.radians(angle)
        lu, lv = r * np.cos(a) * c["a"], r * np.sin(a) * c["b"]
        x = c["cx"] + lu * cs - lv * sn + t * c["dx"]
        y = c["cy"] + lu * sn + lv * cs + t * c["h"]
        return np.stack([ndimage.map_coordinates(src[..., k], [y, x], order=1) for k in range(3)], 1)

    w = np.clip((phi - 25) / 30, 0, 1)[:, None]
    prop[ys, xs, :3] = w * sample(fold(phi, 93, 126)) + (1 - w) * sample(fold(phi, -16, 7))
    prop[ys, xs, 3] = body[ys, xs] * 255.0
    trim_to(prop, body, compass_fingers())
    drop_skin_halo(prop, COMPASS_RING["center"], COMPASS_RING["outer"])
    return prop


def drop_skin_halo(prop: np.ndarray, center: tuple[float, float], radius: float) -> None:
    """Tira a pele da mão que sobra na borda de fora da argola e os pontos soltos que ela deixa."""
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    distance = np.hypot(xx - center[0], yy - center[1])
    skin = (prop[..., 0] - prop[..., 1] > 60) & (luminance(prop) > 45)
    prop[(distance > radius - 10) & (distance < radius + 4) & skin, 3] = 0
    labels, _ = ndimage.label(prop[..., 3] > 0)
    specks = np.flatnonzero(np.bincount(labels.ravel()) < 60)
    prop[np.isin(labels, specks[specks > 0]), 3] = 0


def segment_distance(yy, xx, a, b) -> np.ndarray:
    ax, ay = a
    bx, by = b
    t = np.clip(((xx - ax) * (bx - ax) + (yy - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2), 0, 1)
    return np.hypot(xx - ax - t * (bx - ax), yy - ay - t * (by - ay))


def build_map() -> np.ndarray:
    src = load("map")
    shape = poly_mask(MAP_POLY)
    prop = cut(src, shape)
    hand_r, hand_l = poly_mask(MAP_HAND_R), poly_mask(MAP_HAND_L)
    core = np.maximum(hand_r, hand_l)
    lum = luminance(src)
    hole = ((dilate(hand_r, 24) > 0.5) | (dilate(hand_l, 16) > 0.5)) & (shape > 0.02)
    hole &= ~((lum < 120) & ~(dilate(core, 5) > 0.5))      # preserva traços do mapa fora das mãos
    hole[1348:1376, 953:983] = False                        # letra N da rosa dos ventos
    hole |= (dilate(core, 4) > 0.5) & (shape > 0.02)
    known = (shape > 0.999) & ~hole & (lum > 150) & (src[..., 3] > 250) & ~(dilate(core, 14) > 0.5)
    filled = smooth_fill(src[..., :3], known, hole, sigmas=(8, 18, 40, 80))

    # textura do pergaminho: ruído reprodutível na escala do grão medido num trecho limpo (sem ladrilho)
    clean = luminance(src[1085:1125, 962:1012])
    grain = clean - ndimage.gaussian_filter(clean, 4)
    amplitude = float(1.4826 * np.median(np.abs(grain - np.median(grain))))
    rng = np.random.default_rng(11)
    ys, xs = np.nonzero(hole)
    y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1

    def noise(sigma: float) -> np.ndarray:
        field = ndimage.gaussian_filter(rng.standard_normal((y1 - y0, x1 - x0)), sigma)
        return field / field.std()

    texture = amplitude * noise(1.1) + 2.0 * noise(9.0)
    filled[ys, xs] = np.clip(filled[ys, xs] + texture[ys - y0, xs - x0][:, None] * np.float32([1.0, 0.95, 0.85]),
                             0, 255)
    prop[hole, :3] = filled[hole]
    prop[hole, 3] = shape[hole] * 255.0

    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)

    def paint(distance, width, color, region):
        a = np.clip(width - distance + 0.5, 0, 1) * region
        prop[..., :3] = prop[..., :3] * (1 - a[..., None]) + np.array(color, np.float32) * a[..., None]

    outline = (72, 44, 27)
    paint(segment_distance(yy, xx, (906, 1215), (866, 1386)), 9.0, outline, hole)
    paint(segment_distance(yy, xx, (1407, 1182), (1366, 1340)), 9.0, outline, hole)
    paint(segment_distance(yy, xx, (884, 1276), (1032, 1314)), 1.3, (150, 118, 84), hole)
    trim_to(prop, shape, core)
    return prop


PROPS = {
    "chr_lucas_prop_magnifying_glass": (
        "learn_explain", build_magnifier, "hold_magnifier_l", (1333, 1120), 29,
        "Cabo sob os dedos reconstruído por extrusão do perfil: conferir o sombreado e a emenda. Vidro "
        "semitransparente como na pose."),
    "chr_lucas_prop_compass": (
        "compass", build_compass, "hold_compass_l", (1345, 1150), 29,
        "Borda e lateral direita sob os dedos reconstruídas espelhando o metal: repintar o brilho e o traço "
        "e alisar o contorno serrilhado da argola de baixo."),
    "chr_lucas_prop_map": (
        "map", build_map, None, (1150, 1270), 239,
        "Pergaminho sob as duas mãos é sintético (inclusive as bordas esquerda e direita): redesenhar "
        "litorais e textura escondidos."),
}

# ───────────────────────────── Guia x poses ─────────────────────────────

ALIGNMENT = [
    ("pose_idle", "Anatomia: Pose Idle / 3/4", (262, 432, 545, 925),
     "Mesma base. No guia o short é azul-petróleo, a camisa laranja forte e o tênis de cano alto vermelho; "
     "na pose o short é verde-oliva, a camisa salmão e as botas marrons. Chapéu do guia tem 3-4 contas "
     "grandes; a pose tem um cordão de contas pequenas."),
    ("pose_victory", "Poses de reação: Vitória!", (1085, 475, 1305, 745),
     "Braços erguidos e punhos fechados batem. Guia troca os olhos por estrelas; a pose tem estrelas dentro "
     "da íris. Cabeça inclinada ~14 graus."),
    ("gentle_doubt", "Poses de reação: Dúvida Gentil", (770, 855, 960, 1085),
     "Mão no queixo bate. No guia a outra mão coça o chapéu; na pose ela fica abaixada."),
    ("incentive", "Poses de reação: Incentivo", (1075, 855, 1330, 1080),
     "Mesmo gesto: aponta com a mão esquerda do Lucas e segura a alça com a direita."),
    ("speaking", "Poses de reação: Falando / Ativo", (755, 1165, 1000, 1420),
     "Guia: as duas palmas abertas. Pose: só a esquerda aberta, a direita segura a alça da mochila."),
    ("damage", "Poses de reação: Susto / Dano", (1085, 1175, 1330, 1440),
     "Guia usa óculos e o chapéu voa; na pose não há óculos, o chapéu só tomba para trás e há gotas de "
     "suor. Cabeça inclinada ~9 graus."),
    ("jumping", "Poses de ação: Salto / Pulo", (1665, 780, 1870, 1070),
     "Intenção igual (salto), mas posição de braços e pernas difere; usar o guia só como tempo de animação."),
    ("falling", "Poses de ação: Deslizamento / Queda", (1610, 1155, 1865, 1420),
     "Guia: sem chapéu, olhos apertados, escorregando (única referência do cabelo sob o chapéu e de olhos "
     "fechados). Pose: com chapéu e olhos abertos."),
    ("moving", "Poses de ação: Corrida", (1760, 475, 1975, 760),
     "Corrida de perfil 3/4; a pose é mais ampla que a figura do guia e está em canvas horizontal."),
    ("map", "No mapa-múndi (figura esquerda)", (2160, 525, 2360, 740),
     "Guia: correndo com mapa pequeno. Pose: parado com mapa-múndi grande nas duas mãos."),
    ("compass", "No mapa-múndi (figura direita)", (2430, 525, 2610, 740),
     "Bússola nos dois. No guia a figura corre e a bússola não tem a tampa aberta; na pose Lucas está "
     "parado com a tampa aberta."),
    ("learn_explain", "Em exercícios / tutoria: lupa", (2100, 1175, 2290, 1410),
     "Guia: em pé/correndo com a lupa junto à placa. Pose: parado apresentando a lupa ao lado do rosto."),
]


def label_font(size: int) -> tuple[ImageFont.ImageFont, bool]:
    """Fonte com acentos, achada pelo nome; sem nenhuma, a padrão do Pillow (rótulo sem acentos)."""
    for name in ("arial.ttf", "DejaVuSans.ttf", "LiberationSans-Regular.ttf"):
        try:
            return ImageFont.truetype(name, size), True
        except OSError:
            continue
    try:
        return ImageFont.load_default(size=size), False
    except TypeError:
        return ImageFont.load_default(), False


def write_guide_alignment(folder: Path, out) -> None:
    records = [{"pose": pose, "file": f"00_lucas_poses_originais/chr_lucas_{pose}.png", "guide_panel": panel,
                "guide_rect": list(rect), "differences": note} for pose, panel, rect, note in ALIGNMENT]
    data = {"guide": "docs/toons/guia_animacao_lucas.jpg", "guide_size": [2752, 1536], "poses": records}
    out.add_json(folder / "alinhamento_poses_guia.json", data)
    if not GUIDE_PATH.exists():
        print(f"aviso: {GUIDE_PATH.relative_to(REPO_ROOT).as_posix()} ausente; folha_poses_x_guia.png não gerada")
        return
    guide = Image.open(GUIDE_PATH).convert("RGB")
    font, accents = label_font(22)
    tile_w, tile_h, height = 900, 520, 470
    sheet = Image.new("RGB", (tile_w * 2, tile_h * 6), (255, 255, 255))
    for i, (pose, panel, rect, _) in enumerate(ALIGNMENT):
        art = Image.fromarray(_load(pose))
        art = art.crop(art.getbbox())
        art.thumbnail((500, height), Image.LANCZOS)
        ref = guide.crop(rect)
        scale = min(360 / ref.width, height / ref.height)
        ref = ref.resize((int(ref.width * scale), int(ref.height * scale)), Image.LANCZOS)
        tile = Image.new("RGB", (tile_w, tile_h), (236, 236, 236))
        tile.paste(art, ((500 - art.width) // 2 + 10, 45 + (height - art.height) // 2), art)
        tile.paste(ref, (525, 45 + (height - ref.height) // 2))
        d = ImageDraw.Draw(tile)
        label = f"chr_lucas_{pose}  |  guia: {panel}"
        if not accents:
            label = unicodedata.normalize("NFKD", label).encode("ascii", "ignore").decode("ascii")
        d.text((14, 10), label, fill=(20, 20, 20), font=font)
        d.rectangle([0, 0, tile_w - 1, tile_h - 1], outline=(150, 150, 150), width=2)
        sheet.paste(tile, ((i % 2) * tile_w, (i // 2) * tile_h))
    out.add_png(folder / "folha_poses_x_guia.png", sheet)


# ───────────────────────────── Exportação ─────────────────────────────

def export(name: str, piece: np.ndarray, folder: str, record: dict, records: list, out) -> None:
    cropped, x0, y0 = padded_crop(finalize(piece))
    out.add_png(LOTE_DIR / folder / f"{name}.png", Image.fromarray(bleed(cropped)))
    h, w = cropped.shape[:2]
    shift = record.pop("_shift", (0, 0))
    local = record.pop("_pivot_local_from", record["pivot"])
    full = {"file": f"{name}.png", "folder": folder, "source_pose": record.pop("source_pose"),
            "offset": [x0 + shift[0], y0 + shift[1]], "offset_pose": [x0, y0], "size": [w, h],
            "pivot_local": [round(local[0] - x0), round(local[1] - y0)]}
    full.update(record)
    records.append(full)
    print(f"{name + '.png':44s} {w:4d}x{h:<4d} offset={tuple(full['offset'])} z={full['z']}")


def raw_crop(pose: str, piece: np.ndarray, file_name: str, out) -> None:
    ys, xs = np.nonzero(piece[..., 3] > 8)
    box = (max(int(xs.min()) - 2 * MARGIN, 0), max(int(ys.min()) - 2 * MARGIN, 0),
           min(int(xs.max()) + 2 * MARGIN, W), min(int(ys.max()) + 2 * MARGIN, H))
    img = Image.open(POSES_DIR / f"chr_lucas_{pose}.png").convert("RGBA")
    out.add_png(LOTE_DIR / RAW_FOLDER / file_name, img.crop(box))


HEAD_NOTES = {
    "chr_lucas_head_base__closed": "Alto da cabeça (sob o chapéu) é inventado: CRIAR o cabelo. A faixa de "
                                   "sombra da aba na testa continua pintada.",
    "chr_lucas_head_base__open": "Cabeça base com a boca da pose speaking. Mesmo alto de cabeça provisório.",
    "chr_lucas_head_speaking": "Alto da cabeça provisório (criar cabelo).",
    "chr_lucas_head_incentive": "Alto da cabeça provisório (criar cabelo).",
    "chr_lucas_head_gentle_doubt": "Queixo/mandíbula sob a mão reposto com pixels da idle (conferir); alto da "
                                   "cabeça provisório.",
    "chr_lucas_head_victory": "Parte baixa da orelha e da mandíbula atrás do braço reconstruída com a idle "
                              "(repintar a emenda); alto da cabeça provisório. Com o chapéu girado sobra uma "
                              "frestinha de fundo junto à orelha.",
    "chr_lucas_head_startled": "Cabelo real visível é o melhor de todas as poses; topo acima dele é "
                               "provisório. Gota de suor faz parte da peça. Com o chapéu girado, uma mecha passa "
                               "por cima dele e sobra uma frestinha de fundo junto à orelha.",
}
MOUTH_NOTES = {
    "closed_smile": "",
    "open_small": "",
    "open_wide": "",
    "laugh": "Vem da vitória (cabeça girada de volta ~14 graus, reamostrada): conferir nitidez do traço.",
    "round_o": "CRIAR: nenhuma pose tem boca em O; desenho provisório.",
    "pursed": "CRIAR: o arquivo tem a boca ondulada da dúvida; falta o bico em U.",
}
EYE_NOTES = {
    "neutral": "",
    "victory": "Reamostrado (rotação de ~14 graus): conferir nitidez e emenda no nariz.",
    "gentle_doubt": "",
    "encouraging": "",
    "startled": "Reamostrado (rotação de ~9 graus): conferir nitidez e sobrancelhas.",
}


def targets() -> list[str]:
    """PNGs de peça que este script gera (caminhos relativos à pasta do lote)."""
    heads = [*HEAD_NOTES, "chr_lucas_head_neck_bleed", "chr_lucas_eyelid__closed",
             *(f"chr_lucas_mouth_{name}" for name in MOUTHS), *(f"chr_lucas_eyes_{name}" for name in EYES)]
    hands = [*(f"chr_lucas_hand_{name}" for name in HANDS), *PROPS]
    return [f"{HEAD_FOLDER}/{name}.png" for name in heads] + [f"{HAND_FOLDER}/{name}.png" for name in hands]


def main(argv: list[str] | None = None, out=None) -> int:
    """Prepara os arquivos em `out` (quem chamou grava); sem `out`, confere o retoque e grava aqui mesmo."""
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[1])
    parser.add_argument("--qa-dir", type=Path, help="pasta para composições de conferência (fora do repositório)")
    args = parser.parse_args(argv if argv is not None else [])

    standalone = out is None
    if standalone:
        import extract_lote3_boards as boards  # mesma pasta; é lá que está a proteção do trabalho do usuário

        if boards.refused():
            return 1
        out = boards.Output()
    idle = load("pose_idle")
    records: list[dict] = []
    neck_idle = NECK["pose_idle"]

    mouths = build_mouths(idle)
    heads = build_heads(idle, mouths)
    for name, (piece, pose) in heads.items():
        base_pose = "pose_idle" if name.startswith("chr_lucas_head_base") else pose
        pivot = NECK[base_pose]
        shift = (neck_idle[0] - pivot[0], neck_idle[1] - pivot[1])
        record = {
            "source_pose": pose, "pivot": list(pivot), "pivot_canvas": list(neck_idle), "_shift": shift,
            "parent": "chr_lucas_torso_vest", "z": 200, "needs_retouch": HEAD_NOTES[name],
            "status": "criar" if "base" in name else "retocar",
            "rotation_vs_neutral_deg": ROTATION_DEG.get(base_pose, 0.0),
        }
        if base_pose in ROTATION_DEG:
            matrix = np.array(TO_POSE[base_pose])
            matrix[:, 2] += shift
            record["hat_matrix"] = [[round(float(v), 4) for v in row] for row in matrix]
        export(name, piece, HEAD_FOLDER, record, records, out)
        raw_name = name.replace("chr_lucas_", "face_") + "__raw_crop.png"
        raw_crop(base_pose, piece, raw_name, out)

    export("chr_lucas_head_neck_bleed", neck_bleed(idle), HEAD_FOLDER, {
        "source_pose": "pose_idle", "pivot": list(neck_idle), "pivot_canvas": list(neck_idle),
        "parent": "chr_lucas_torso_vest", "z": 125, "status": "ok",
        "needs_retouch": "Não precisa mexer: repete o chr_lucas_neck do corpo, que é o usado pelo rig.",
    }, records, out)

    eyelid = build_eyelid(idle)
    export("chr_lucas_eyelid__closed", eyelid, HEAD_FOLDER, {
        "source_pose": "pose_idle", "pivot": [955, 700], "parent": "head", "z": 203, "status": "criar",
        "needs_retouch": "CRIAR: nenhuma pose tem olhos fechados; pele preenchida e cílios provisórios.",
    }, records, out)
    for name in MOUTHS:
        note = MOUTH_NOTES[name]
        export(f"chr_lucas_mouth_{name}", mouths[name], HEAD_FOLDER, {
            "source_pose": MOUTHS[name] or "sintetico", "pivot": [949, 895], "parent": "head", "z": 201,
            "needs_retouch": note, "status": "criar" if name in ("round_o", "pursed") else ("retocar" if note else "ok"),
        }, records, out)
    eyes = build_eyes(idle)
    for name, piece in eyes.items():
        note = EYE_NOTES[name]
        export(f"chr_lucas_eyes_{name}", piece, HEAD_FOLDER, {
            "source_pose": EYES[name], "pivot": [955, 690], "parent": "head", "z": 202,
            "needs_retouch": note, "status": "retocar" if note else "ok",
        }, records, out)
    raw_crop("compass", mouths["open_small"], "face_mouth_open_small__raw_crop.png", out)

    hands: dict[str, np.ndarray] = {}
    hand_shift: dict[str, tuple[int, int]] = {}
    for name, (pose, _, side, note) in HANDS.items():
        piece, pivot = build_hand(name)
        hands[name] = piece
        wrist = IDLE_WRIST[side]
        shift = (round(wrist[0] - pivot[0]), round(wrist[1] - pivot[1]))
        hand_shift[name] = shift
        export(f"chr_lucas_hand_{name}", piece, HAND_FOLDER, {
            "source_pose": pose, "pivot": [round(pivot[0]), round(pivot[1])], "pivot_canvas": list(wrist),
            "_shift": shift, "parent": f"chr_lucas_arm_{side}_fore", "z": 30 if side == "l" else 240,
            "needs_retouch": note, "status": "retocar" if note else "ok",
        }, records, out)
        raw_crop(pose, piece, f"hand_{name}__raw_crop.png", out)

    props: dict[str, np.ndarray] = {}
    for name, (pose, builder, holder, pivot, z, note) in PROPS.items():
        piece = builder()
        props[name] = piece
        shift = hand_shift[holder] if holder else (0, 0)
        export(name, piece, HAND_FOLDER, {
            "source_pose": pose, "pivot": list(pivot), "pivot_canvas": [pivot[0] + shift[0], pivot[1] + shift[1]],
            "_shift": shift, "parent": f"chr_lucas_hand_{holder}" if holder else "chr_lucas_hand_r", "z": z,
            "needs_retouch": note, "status": "retocar",
        }, records, out)
        raw_crop(pose, piece, name.replace("chr_lucas_", "") + "__raw_crop.png", out)

    meta = {
        "canvas": [W, H],
        "conventions": {
            "offset": "canto superior esquerdo do PNG no canvas da idle (cabeças alinhadas pelo pescoço, mãos e "
                      "adereços pelo pulso)",
            "offset_pose": "canto superior esquerdo no canvas da pose de origem",
            "pivot": "no canvas da pose de origem (base do pescoço nas cabeças, centro do pulso nas mãos)",
            "pivot_canvas": "onde o pivô fica no canvas da idle",
            "rotation_vs_neutral_deg": "inclinação desenhada da cabeça",
            "hat_matrix": "matriz 2x3 (canvas da idle) que leva o chapéu ao encaixe nas cabeças inclinadas",
            "z": "chapéu do corpo = 210, colete = 130; subir a cadeia do braço quando a pose passar à frente",
        },
        "pieces": records,
    }
    out.add_json(LOTE_DIR / GUIDE_FOLDER / "lote3_pieces_faces.json", meta)
    write_guide_alignment(LOTE_DIR / GUIDE_FOLDER, out)
    print(f"{len(records)} arquivos PNG gerados.")
    if standalone:
        if boards.refused() or out.commit():  # conferido de novo: algo pode ter sido salvo durante a geração
            return 1
    if args.qa_dir:
        write_qa(args.qa_dir, records)
    return 0


# ───────────────────────────── Conferência ─────────────────────────────

def _place(canvas: np.ndarray, record: dict, key: str = "offset", folder_root: Path = LOTE_DIR) -> np.ndarray:
    img = np.array(Image.open(folder_root / record["folder"] / record["file"]).convert("RGBA")).astype(np.float32)
    full = np.zeros((H, W, 4), np.float32)
    x0, y0 = record[key]
    h, w = img.shape[:2]
    sx0, sy0, sx1, sy1 = max(x0, 0), max(y0, 0), min(x0 + w, W), min(y0 + h, H)
    full[sy0:sy1, sx0:sx1] = img[sy0 - y0:sy1 - y0, sx0 - x0:sx1 - x0]
    return over(canvas, full)


def _on_color(rgba: np.ndarray, color=(255, 0, 255)) -> Image.Image:
    bg = np.zeros_like(rgba)
    bg[..., :3], bg[..., 3] = color, 255
    return Image.fromarray(finalize(over(bg, rgba))).convert("RGB")


def _sheet(tiles: list[tuple[str, Image.Image]], cols: int, path: Path) -> None:
    tw = max(t.width for _, t in tiles)
    th = max(t.height for _, t in tiles) + 26
    sheet = Image.new("RGB", (tw * cols, th * ((len(tiles) + cols - 1) // cols)), (40, 40, 40))
    for i, (label, tile) in enumerate(tiles):
        x, y = (i % cols) * tw, (i // cols) * th
        sheet.paste(tile, (x, y + 26))
        ImageDraw.Draw(sheet).text((x + 6, y + 6), label, fill=(255, 255, 255))
    sheet.save(path)


def write_qa(qa: Path, records: list[dict]) -> None:
    qa.mkdir(parents=True, exist_ok=True)
    by_name = {r["file"][:-4]: r for r in records}
    idle = load("pose_idle")
    empty = np.zeros((H, W, 4), np.float32)

    # cada peça sobre magenta
    for group, prefix in (("heads", "chr_lucas_head"), ("overlays", "chr_lucas_mouth"), ("eyes", "chr_lucas_eye"),
                          ("hands", "chr_lucas_hand"), ("props", "chr_lucas_prop")):
        tiles = []
        for name, r in by_name.items():
            if name.startswith(prefix):
                img = Image.open(LOTE_DIR / r["folder"] / r["file"]).convert("RGBA")
                tile = Image.new("RGB", img.size, (255, 0, 255))
                tile.paste(img, (0, 0), img)
                if group == "heads":
                    tile.thumbnail((440, 560), Image.LANCZOS)
                elif group == "props":
                    tile.thumbnail((700, 620), Image.LANCZOS)
                tiles.append((name[10:], tile))
        _sheet(tiles, 4 if group != "props" else 3, qa / f"magenta_{group}.png")

    # cabeças sobre o corpo da idle (sem a cabeça), com e sem chapéu
    head_zone = np.maximum(poly_mask(HEAD_IDLE), poly_mask(DOME))
    brim = IDLE_HAT
    hat = cut(idle, poly_mask(brim))
    body = idle.copy()
    body[..., 3] *= (1 - dilate(np.maximum(head_zone, poly_mask(brim)), 10))   # sem sobras da cabeça parada
    box = (330, 120, 1420, 1220)
    tiles, bare = [], []
    for name in [n for n in by_name if n.startswith("chr_lucas_head_") and not n.endswith("neck_bleed")]:
        comp = _place(body, by_name["chr_lucas_head_neck_bleed"])
        torso = body.copy()
        torso[..., 3] *= (np.mgrid[0:H, 0:W][0] > 1000)
        comp = over(comp, torso)
        comp = _place(comp, by_name[name])
        matrix = by_name[name].get("hat_matrix")
        worn = warp(hat, matrix, inverse=False) if matrix else hat
        tiles.append((name[10:], _on_color(over(comp, worn), (120, 220, 225)).crop(box).resize((545, 550))))
        bare.append((name[10:], _on_color(comp, (120, 220, 225)).crop(box).resize((545, 550))))
    _sheet(tiles, 4, qa / "heads_over_idle_hat.png")
    _sheet(bare, 4, qa / "heads_over_idle_bare.png")

    face = (640, 440, 1260, 1060)
    for group, prefix in (("mouths", "chr_lucas_mouth_"), ("eyes", "chr_lucas_eye")):
        tiles = [("idle", _on_color(idle).crop(face))]
        tiles += [(n[10:], _on_color(_place(idle, r)).crop(face)) for n, r in by_name.items() if n.startswith(prefix)]
        _sheet(tiles, 4, qa / f"{group}_over_idle.png")

    # mãos + adereços recompostos no canvas da pose, ao lado do original
    tiles = []
    for prop, hand in (("chr_lucas_prop_magnifying_glass", "chr_lucas_hand_hold_magnifier_l"),
                       ("chr_lucas_prop_compass", "chr_lucas_hand_hold_compass_l"),
                       ("chr_lucas_prop_map", None)):
        comp = _place(empty, by_name[prop], "offset_pose")
        if hand:
            comp = _place(comp, by_name[hand], "offset_pose")
        ys, xs = np.nonzero(comp[..., 3] > 8)
        crop = (xs.min() - 30, ys.min() - 30, xs.max() + 30, ys.max() + 30)
        original = _on_color(load(by_name[prop]["source_pose"]), (120, 220, 225)).crop(crop)
        tiles.append((prop[10:] + " recomposto", _on_color(comp, (120, 220, 225)).crop(crop)))
        tiles.append(("original", original))
    _sheet(tiles, 2, qa / "props_recomposed.png")

    # cada cabeça montada nas peças reais do corpo, se já existirem
    body_meta = LOTE_DIR / GUIDE_FOLDER / "lote3_pieces_body.json"
    if body_meta.exists():
        parts = json.loads(body_meta.read_text(encoding="utf-8"))["pieces"]
        if all((LOTE_DIR / p["folder"] / p["file"]).exists() for p in parts):
            under, hat_piece, over_head = empty, empty, []
            for piece in sorted(parts, key=lambda p: p["z"]):
                if piece["z"] < 200:
                    under = _place(under, piece)
                elif piece["file"] == "chr_lucas_hat_straw.png":
                    hat_piece = _place(empty, piece)
                else:
                    over_head.append(piece)
            tiles = []
            for name in [n for n in by_name if n.startswith("chr_lucas_head_") and not n.endswith("neck_bleed")]:
                comp = _place(under, by_name[name])
                matrix = by_name[name].get("hat_matrix")
                comp = over(comp, warp(hat_piece, matrix, inverse=False) if matrix else hat_piece)
                for piece in over_head:
                    comp = _place(comp, piece)
                tiles.append((name[10:], _on_color(comp, (120, 220, 225)).crop(box).resize((545, 550))))
            _sheet(tiles, 4, qa / "heads_on_body_pieces.png")

    # rig completo com as peças do corpo, se já existirem
    body_meta = LOTE_DIR / GUIDE_FOLDER / "lote3_pieces_body.json"
    if body_meta.exists():
        parts = json.loads(body_meta.read_text(encoding="utf-8"))["pieces"]
        stack = parts + [by_name["chr_lucas_head_base__closed"]]
        if all((LOTE_DIR / p["folder"] / p["file"]).exists() for p in stack):
            comp = empty
            for piece in sorted(stack, key=lambda p: p["z"]):
                comp = _place(comp, piece)
            diff = np.abs(comp - idle).max(axis=2)
            diff[(comp[..., 3] < 8) & (idle[..., 3] < 8)] = 0
            heat = _on_color(idle, (0, 0, 0))
            heat_arr = np.array(heat)
            heat_arr[diff > 40] = (255, 0, 0)
            _sheet([("rig remontado", _on_color(comp, (120, 220, 225)).resize((864, 1152))),
                    ("diferencas x idle (vermelho)", Image.fromarray(heat_arr).resize((864, 1152)))],
                   2, qa / "rig_recomposed.png")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main(sys.argv[1:]))
