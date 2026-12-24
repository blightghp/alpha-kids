#!/usr/bin/env python3
"""Lote 4 - casca do app: molduras 9-slice e botões sem texto recortados das telas ilustradas.

Lê, sem alterar, cinco pranchas de docs/toons, recorta as peças com transparência por fora, reconstrói o
miolo onde havia texto e monta os projetos .ora para o retoque no Krita.

Saída em assets/art/_inbox_raw/lote4_ui_krita_review/:
    00_GUIAS_E_PROJETOS_KRITA/      guia, folha de contato, um .ora por tela, índice das peças e manifesto de hashes
    01_molduras_9slice_sem_texto/   PNG + .9slice.json (left/top/right/bottom) de cada moldura
    02_botoes_e_icones/             PNG (+ .9slice.json nos que esticam)
    03_recortes_brutos_com_margem/  o mesmo trecho da prancha, ainda com texto, para comparar
    05_reserva/<data_hora>/         cópia do que era seu antes de ser regravado

Uso:
    python -B tools/art_pipeline/extract_lote4_ui_shell.py                  gera tudo
    python -B tools/art_pipeline/extract_lote4_ui_shell.py --so-projetos    só .ora e folha, com os PNGs atuais
    python -B tools/art_pipeline/extract_lote4_ui_shell.py --forcar         recria tudo (o retoque vai para a reserva)

A geometria de cada peça está descrita em pixels da própria prancha; o script não carrega arte nenhuma.
"""
from __future__ import annotations

import argparse
import hashlib
import io
import json
import math
import re
import shutil
import sys
import unicodedata
import xml.etree.ElementTree as ET
import zipfile
from dataclasses import dataclass, field
from datetime import datetime
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage, sparse
from scipy.sparse.linalg import splu

cv2.setNumThreads(1)
if hasattr(cv2, "ocl"):
    cv2.ocl.setUseOpenCL(False)

REPO_ROOT = Path(__file__).resolve().parents[2]
TOONS_DIR = REPO_ROOT / "docs" / "toons"
LOTE_DIR = REPO_ROOT / "assets" / "art" / "_inbox_raw" / "lote4_ui_krita_review"
GUIDES_DIR = LOTE_DIR / "00_GUIAS_E_PROJETOS_KRITA"
FRAMES_FOLDER = "01_molduras_9slice_sem_texto"
BUTTONS_FOLDER = "02_botoes_e_icones"
RAW_FOLDER = "03_recortes_brutos_com_margem"
RESERVE_FOLDER = "05_reserva"
PIECE_FOLDERS = (FRAMES_FOLDER, BUTTONS_FOLDER)
INDEX_PATH = GUIDES_DIR / "lote4_ui_pieces.json"
HASHES_PATH = GUIDES_DIR / "lote4_hashes_gerados.json"
GUIDE_PATH = GUIDES_DIR / "GUIA_LOTE4_UI.md"
UPDATED_ON = "24/12/2026"
RAW_MARGIN = 16
BLEED = 8
SS = 4                      # supersampling do contorno
VIRTUAL_WIDTH = 1280        # largura lógica do jogo (@1x)

BOARDS = {
    "kit_universal": ("Kit_universal_3.jpg", "Kit universal"),
    "premio_bau": ("NOVO MODELO REPAGINADO - TELA DE PRÊMIO DO BAÚ.jpeg", "Prêmio do baú"),
    "configuracoes": ("NOVO MODELO REPAGINADO - PAINEL DE CONFIGURAÇÕES.jpeg", "Configurações"),
    "educador_resumo": ("NOVO MODELO REPAGINADO - PAINEL DO EDUCADOR (TELA DE RESUMO).jpeg",
                        "Educador: resumo"),
    "educador_sistema": ("NOVO MODELO REPAGINADO - PAINEL DO EDUCADOR (TELA DE SISTEMA DE IA).jpeg",
                         "Educador: sistema"),
}
STATUS_COLORS = {"ok": (110, 220, 130), "retocar": (245, 205, 90), "criar": (250, 120, 110)}
LUMA = np.array([0.299, 0.587, 0.114], np.float32)


# ─────────────────────────── Geometria (pixels da prancha) ───────────────────────────

def P(*points) -> np.ndarray:
    return np.array(points, np.float64)


def ret(x0: float, y0: float, x1: float, y1: float) -> np.ndarray:
    return P((x0, y0), (x1, y0), (x1, y1), (x0, y1))


def rr(x0: float, y0: float, x1: float, y1: float, r: float, n: int = 12) -> np.ndarray:
    """Retângulo de cantos arredondados."""
    r = min(r, (x1 - x0) / 2, (y1 - y0) / 2)
    points = []
    for cx, cy, start in ((x1 - r, y0 + r, -90), (x1 - r, y1 - r, 0), (x0 + r, y1 - r, 90), (x0 + r, y0 + r, 180)):
        for i in range(n + 1):
            a = math.radians(start + 90 * i / n)
            points.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return np.array(points)


def capsula(x0: float, y0: float, x1: float, y1: float) -> np.ndarray:
    return rr(x0, y0, x1, y1, (y1 - y0) / 2, n=24)


def suave(poly: np.ndarray, n: int = 8) -> np.ndarray:
    """Curva fechada (Catmull-Rom) que passa pelos pontos traçados: laços de corda sem quinas."""
    a, b, c, d = (np.roll(poly, k, axis=0) for k in (1, 0, -1, -2))
    t = (np.arange(n) / n)[:, None, None]
    curve = 0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t ** 2 + (3 * b - a - 3 * c + d) * t ** 3)
    return curve.transpose(1, 0, 2).reshape(-1, 2)


def cir(cx: float, cy: float, r: float, n: int = 128) -> np.ndarray:
    a = np.linspace(0, 2 * math.pi, n, endpoint=False)
    return np.stack([cx + r * np.cos(a), cy + r * np.sin(a)], axis=1)


def canto(x: float, y: float, lado: float, qual: str) -> np.ndarray:
    """Triângulo que cobre um canto (x, y) até `lado` pixels em cada direção (a corda do canto)."""
    sx = 1 if qual[1] == "l" else -1
    sy = 1 if qual[0] == "t" else -1
    return P((x - 20 * sx, y - 20 * sy), (x + (lado + 20) * sx, y - 20 * sy), (x - 20 * sx, y + (lado + 20) * sy))


def espelhada(poly: np.ndarray, eixo: float) -> np.ndarray:
    out = poly.copy()
    out[:, 0] = 2 * eixo - out[:, 0]
    return out[::-1]


def em(x: float, y: float, pontos) -> np.ndarray:
    """Polígono com pontos relativos a (x, y)."""
    return np.array([(x + dx, y + dy) for dx, dy in pontos], np.float64)


# ─────────────────────────── Reconstruções ───────────────────────────

def linhas(regiao, doadores, arco=None, pena: float = 3.0, grao: float = 0.8, faixas=(), veios: int = 0) -> dict:
    """Refaz a região linha a linha com a cor das colunas doadoras (1 ou 2 faixas x0, x1).

    `faixas` são linhas limpas (v0, v1) que atravessam a região: a diferença medida nelas corrige, coluna a
    coluna, a variação de luz ao longo da peça, que as doadoras das pontas não enxergam. `veios` (janela em px)
    tira da cor doadora os riscos finos da madeira, que virariam listras de ponta a ponta.
    """
    return {"tipo": "linhas", "regiao": regiao, "doadores": doadores, "arco": arco, "pena": pena, "grao": grao,
            "faixas": faixas, "veios": veios}


def pergaminho(regiao, amostras, excluir=(), pena: float = 9.0, pena_excluir: float = 2.5, grau: int = 2,
               grao: float = 0.9, alcance: float = 22.0) -> dict:
    """Miolo liso: gradiente ajustado nas amostras limpas + granulado do próprio material.

    `pena` suaviza a borda da região; `pena_excluir`, a borda dos enfeites que ficam como estão. `alcance` é o
    raio (px) da correção local de luz: num miolo grande com poucas amostras, um alcance maior evita degraus.
    """
    return {"tipo": "pergaminho", "regiao": regiao, "amostras": amostras, "excluir": excluir,
            "pena": pena, "pena_excluir": pena_excluir, "grau": grau, "grao": grao, "alcance": alcance}


def harmonico(regiao, grao: float = 0.8) -> dict:
    """Preenche um disco continuando as cores da borda (botões redondos)."""
    return {"tipo": "harmonico", "regiao": regiao, "grao": grao}


def espelho(regiao, eixo: float, pena: float = 2.0) -> dict:
    """Copia o lado oposto, espelhado em torno de x = eixo."""
    return {"tipo": "espelho", "regiao": regiao, "eixo": eixo, "pena": pena}


def clone(regiao, dx: int, dy: int = 0, pena: float = 3.0) -> dict:
    """Carimbo: a região recebe os pixels de (x + dx, y + dy)."""
    return {"tipo": "clone", "regiao": regiao, "dx": dx, "dy": dy, "pena": pena}


@dataclass
class Peca:
    nome: str
    grupo: str                      # molduras | botoes | icones
    prancha: str
    formas: list                    # união dos polígonos da silhueta
    fills: list = field(default_factory=list)
    furos: list = field(default_factory=list)
    fatias: tuple | None = None     # linhas de corte do 9-slice (xa, ya, xb, yb); None numa posição = margem 0
    snap: float = 3.0               # raio da procura do contorno (0 = usa o traçado)
    matte: str = "forma"            # forma | branco | icone | corpo
    contorno: float = 0.0           # matte "corpo": traço escuro (px) em volta do miolo claro
    so_escuro: bool = False         # matte "icone": brilho do papel em volta não entra
    recusar: list = field(default_factory=list)  # matte "icone": (cor, tolerância) que são sempre fundo
    limiar: float = 24.0
    tampar: bool = True             # matte icone/branco: tampa os buracos da peça
    margem: tuple = (4, 4, 4, 4)    # folga transparente (esq, topo, dir, base)
    status: str = "ok"
    nota: str = ""
    cores: list = field(default_factory=list)   # (polígono, faixas de fundo, limiar): enfeites separados pela cor
    direto: bool = False            # usa o polígono como está (sem alisar nem ajustar ao traço)
    limpar: bool = False            # borda decidida pela cor (fundo claro e liso em volta)
    manter: list = field(default_factory=list)  # regiões em que o `limpar` não mexe

    @property
    def pasta(self) -> str:
        return FRAMES_FOLDER if self.grupo == "molduras" else BUTTONS_FOLDER


# ─────────────────────────── Peças ───────────────────────────

def pecas_resumo() -> list[Peca]:
    b = "educador_resumo"
    out = []
    # Painel grande de pergaminho com cordas (a moldura de baixo, sem título nem o cartão de sucesso).
    x0, y0, x1, y1 = 50.6, 460.7, 1332.9, 1431.9
    cordas = [
        P((111, 464), (117, 456), (127, 453.6), (135, 455), (143, 462), (130, 472), (114, 472)),
        P((55, 525), (47, 529), (44, 535), (44, 543), (47, 548), (55, 552), (64, 545), (64, 528)),
        P((1240, 463), (1246, 455.6), (1255, 453.6), (1265, 455.6), (1273, 462), (1262, 472), (1248, 472)),
        P((1330, 520), (1338, 527), (1341, 539), (1339, 549), (1332, 555), (1322, 548), (1322, 526)),
        P((55, 1343), (45, 1349), (42, 1356), (43, 1363), (47, 1369), (55, 1374), (64, 1366), (64, 1348)),
        P((112, 1429), (119, 1437), (129, 1441), (136, 1438), (139, 1429), (130, 1420), (118, 1420)),
        P((1330, 1341), (1339, 1347), (1341, 1357), (1338, 1366), (1330, 1374), (1322, 1366), (1322, 1346)),
        P((1240, 1430), (1246, 1438), (1255, 1441), (1265, 1438), (1271, 1430), (1262, 1420), (1248, 1420)),
    ]
    out.append(Peca(
        "ui_frame_panel_parchment_rope", "molduras", b, [rr(x0, y0, x1, y1, 28)] + [suave(c) for c in cordas],
        fills=[
            pergaminho(ret(74, 484, 1310, 1411),
                       amostras=[ret(75, 935, 1308, 1398), ret(1297, 500, 1313, 1400), ret(200, 484, 1060, 510),
                                 ret(68, 560, 84, 690), ret(68, 870, 88, 1340)],
                       excluir=[canto(x0, y0, 94, "tl"), canto(x1, y0, 94, "tr"),
                                canto(x0, y1, 87, "bl"), canto(x1, y1, 97, "br")], pena=10, alcance=70),
        ],
        fatias=(176, 582, 1208, 1308), snap=0, direto=True,   # fundo de folhagem: vale o contorno traçado
        nota="Textos e o cartão de sucesso saíram; miolo de pergaminho refeito."))
    # Bandeja de madeira das abas (sem as abas).
    out.append(Peca(
        "ui_frame_tabbar_wood", "molduras", b, [rr(989, 35.5, 1874.5, 142.8, 22)],
        fills=[linhas(P((989, 28), (1849, 28), (1849, 48), (1861.5, 48), (1861.5, 131), (1849, 131), (1849, 150),
                        (989, 150)), [(1540, 1562)], pena=1.5, grao=0.3),
               espelho(ret(986, 28, 1012, 150), (989 + 1874.5) / 2)],
        fatias=(1015, 58, 1848, 122),
        nota="Abas retiradas; a madeira é a faixa entre duas abas repetida e a ponta esquerda é a direita "
             "espelhada."))
    # Os quatro cartões de indicadores (mesma geometria, cores diferentes).
    lacos = [
        [(38.5, 2), (44.75, -4.25), (53.5, -6.1), (60.4, -4.25), (66, 2), (56, 12), (46, 12)],
        [(2, 40), (-2.75, 44.5), (-6.25, 50.75), (-6.75, 55.75), (-4.6, 62), (1, 68), (10, 60), (10, 45)],
    ]
    largura, altura = 626.5, 218.0
    for nome, cx0, folhagem in (("blue", 51.0, True), ("purple", 714.5, False), ("teal", 1378.0, False),
                                ("green", 2042.5, True)):
        cx1, cy0 = cx0 + largura, 207.5
        cy1 = cy0 + altura
        formas = [rr(cx0, cy0, cx1, cy1, 24)]
        formas += [em(cx0, cy0, lacos[0]), em(cx0, cy0, lacos[1])]
        formas.append(em(cx1, cy0, [(-66.1, 2), (-60.5, -4.9), (-53, -6.1), (-45.5, -4.25), (-39.25, 2),
                                    (-48, 12), (-58, 12)]))
        formas.append(em(cx1, cy0, [(-2, 41), (0.5, 43.25), (5, 49.5), (6.4, 54.5), (4.75, 60.75), (0, 68),
                                    (-10, 60), (-10, 46)]))
        formas.append(em(cx0, cy1, [(2, -66), (-4.6, -58.5), (-6.25, -53.5), (-5.9, -48.5), (-2.75, -43.5),
                                    (2, -39), (10, -45), (10, -60)]))
        formas.append(em(cx0, cy1, [(37.25, -1), (44.75, 4.6), (51, 6.5), (58.5, 5.25), (64.75, -1), (56, -10),
                                    (46, -10)]))
        formas.append(em(cx1, cy1, [(-2, -66), (0.5, -65.5), (5, -57.9), (6, -52.25), (3.25, -47.25), (-1, -43),
                                    (-10, -45), (-10, -60)]))
        formas.append(em(cx1, cy1, [(-65.5, -1), (-60.5, 4.6), (-53, 6.5), (-45.5, 4.6), (-38, -1), (-48, -10),
                                    (-58, -10)]))
        out.append(Peca(
            f"ui_frame_stat_card_{nome}", "molduras", b, formas,
            fills=[pergaminho(ret(cx0 + 24, 233, cx1 - 24, 400),
                              amostras=[ret(cx0 + 26, 233, cx0 + 480, 243), ret(cx0 + 26, 388, cx1 - 26, 398),
                                        ret(cx0 + 24, 285, cx0 + 42, 350), ret(cx1 - 38, 325, cx1 - 24, 380)],
                              excluir=[canto(cx0, cy0, 71, "tl"), canto(cx1, cy0, 71, "tr"),
                                       canto(cx0, cy1, 68, "bl"), canto(cx1, cy1, 69, "br")], pena=5,
                              pena_excluir=1)],
            fatias=(cx0 + 92, cy0 + 82, cx1 - 92, cy1 - 76),
            # Azul e verde ficam sobre folhagem: o traçado vale como está, sem procurar contorno no cenário.
            snap=0 if folhagem else 3, direto=folhagem, limpar=not folhagem,
            nota="Textos e ícone retirados."))
    # Cartão azul da síntese.
    out.append(Peca(
        "ui_frame_card_inset_blue", "molduras", b, [rr(1439, 575, 2625, 837, 17)],
        fills=[linhas(ret(1452, 586, 2598, 828), [(1446, 1462), (2602, 2614)], grao=0.5)],
        fatias=(1474, 610, 2590, 802),
        nota="Texto e linha divisória retirados."))
    # Cartão de sucesso com folhas e flor.
    sx0, sy0, sx1, sy1 = 94.7, 601, 1286, 904.7
    enfeites = [
        P((132, 603), (139, 596), (150, 592.7), (162, 593.7), (171, 602), (158, 610), (142, 610)),
        P((96, 645), (91, 650), (87.5, 656), (86.3, 663), (86.3, 670), (88, 676.5), (90.5, 681.5), (96, 686),
          (100, 680), (106, 662), (102, 648)),
        P((96, 820), (90.5, 826), (87, 833), (85.8, 840), (86.5, 846), (88.8, 852), (92, 856.5), (97, 860),
          (104, 850), (104, 826)),
        P((136, 900), (145, 909.5), (152, 913), (158, 914), (164, 913), (169, 910.5), (173, 907), (173.5, 903),
          (165, 896), (150, 892)),
        P((1209, 603), (1214, 595), (1222, 593), (1233, 595), (1241, 602), (1230, 610), (1218, 610)),
        P((1283, 641), (1287, 646), (1291, 652), (1294, 659), (1294.8, 666), (1294, 673), (1291, 680),
          (1286, 686), (1278, 682), (1276, 660)),
        P((1283, 821), (1290, 826.5), (1293.5, 833), (1294.5, 840), (1293.5, 846), (1290.5, 852), (1286, 857),
          (1280, 860), (1276, 848), (1276, 826)),
        P((1205, 903), (1208, 908), (1212, 911.5), (1218, 914), (1225, 914), (1232, 911.5), (1238, 906),
          (1242, 900), (1230, 893), (1214, 896)),
        P((177, 603), (176.3, 592), (180.3, 583.7), (188.7, 579.3), (190.3, 587), (188.7, 603)),
        P((190.5, 603), (191, 599.5), (194, 593.8), (198.3, 588), (203.3, 583.6), (210.4, 580), (216.1, 578.2),
          (223.3, 576.9), (229, 576.8), (230.3, 578.2), (228.8, 582), (226.6, 586.5), (224.4, 590.8), (222, 594.5),
          (219, 598), (215.6, 601), (212, 603)),
        P((1165, 578.8), (1173.5, 579.4), (1180.7, 581.4), (1186.6, 584), (1192.5, 588.5), (1196.4, 593.8),
          (1197.8, 599.5), (1198, 603), (1176, 603), (1171.3, 597.5), (1167.5, 590.8), (1165.4, 584.5)),
        P((179.5, 902), (192, 903), (202, 908.5), (207, 914), (209.7, 921), (211, 929), (210.7, 935.4),
          (207, 935.5), (201, 933), (194.5, 929.5), (188, 924.7), (183, 918.8), (180.3, 911), (179.6, 906)),
        P((200, 903), (207, 906.5), (215.5, 910.8), (224.5, 911.4), (234.5, 909.3), (242.5, 906.2), (250, 903),
          (254, 903), (252.5, 906), (248.5, 908.7), (240.5, 912.8), (232.5, 916.4), (224.5, 917.7),
          (215.5, 916.3), (207.5, 914.3), (200, 909)),
        P((1139.7, 927.5), (1139.8, 925.5), (1143.2, 919), (1148.3, 912), (1154.3, 907), (1160, 903),
          (1182.5, 903), (1182, 906), (1178.8, 909.3), (1173, 917), (1167, 923), (1159, 927.2), (1151, 928.8),
          (1143, 928.6)),
        P((1188, 903), (1198.5, 903), (1199.2, 908.7), (1197.2, 915), (1194.2, 923), (1188, 930.2),
          (1182.8, 933.3), (1180.8, 931), (1180, 924.5), (1180, 917.5), (1184, 910.3)),
    ]
    out.append(Peca(
        "ui_frame_card_success_leaves", "molduras", b, [rr(sx0, sy0, sx1, sy1, 24)] + enfeites,
        furos=[P((207, 905.6), (209.5, 908.4), (215.6, 910.8), (224.6, 911.3), (234.6, 909.3), (241, 906.4),
                 (242.5, 905.6))],   # vão entre o galho e a madeira
        fills=[pergaminho(ret(115, 624, 1259, 887),
                          amostras=[ret(250, 628, 1150, 655), ret(250, 868, 1150, 884), ret(1236, 690, 1256, 830),
                                    ret(118, 700, 134, 840)],
                          excluir=[canto(sx0, sy0, 84, "tl"), canto(sx1, sy0, 80, "tr"),
                                   canto(sx0, sy1, 80, "bl"), canto(sx1, sy1, 76, "br"),
                                   # flor e folhas de dentro de cada canto, com a sombra
                                   P((100, 604), (150, 604), (148, 618), (143, 626), (157, 632), (165, 645),
                                     (166, 654), (150, 656), (138, 650), (134, 660), (134, 672), (127, 686),
                                     (122, 691), (115, 683), (108, 670), (103, 660), (100, 655)),
                                   P((1205, 655), (1213, 636), (1226, 625), (1243, 621), (1255, 634),
                                     (1249, 649), (1238, 660), (1222, 666), (1208, 665)),
                                   P((171, 847), (165, 871), (153, 885), (140, 889), (127, 879), (129, 863),
                                     (140, 851), (155, 845)),
                                   P((1209, 846), (1232, 848), (1247, 857), (1253, 872), (1243, 885),
                                     (1228, 883), (1213, 873), (1207, 856))],
                          pena=7, pena_excluir=6)],
        fatias=(262, 694, 1128, 838), snap=3, limpar=True,
        nota="Textos e selo retirados. O miolo aquarelado ficou mais liso que o original."))
    # Botões do topo.
    lacos_exportar = [
        P((1932, 38), (1940, 31.6), (1948.7, 29.1), (1956, 30.6), (1962, 36), (1952, 46), (1940, 46)),
        P((1902, 72), (1896, 78), (1893.3, 85), (1892.7, 94), (1894.4, 99.5), (1902, 109), (1912, 98),
          (1912, 80)),
        P((1935, 141), (1941.6, 147.3), (1948.7, 150.1), (1956, 148.7), (1962, 143), (1954, 134), (1942, 134)),
    ]
    meio = (1900.4 + 2279.3) / 2
    formas = [rr(1900.4, 36.4, 2279.3, 142.5, 18)] + lacos_exportar + [espelhada(p, meio) for p in lacos_exportar]
    out.append(Peca(
        "ui_btn_rope_green__idle", "botoes", b, formas,
        fills=[linhas(P((1936, 52), (2236, 52), (2244, 66), (2252, 76), (2253, 101), (2246, 113), (2236, 128),
                        (1936, 128), (1929, 112), (1927, 104), (1927, 78), (1930, 68)),   # poupa o brilho das bordas
                      [(1976.5, 1987.5)], pena=3)],
        fatias=(1968, 62, 2212, 118), limpar=True,
        nota="Texto e ícone retirados."))
    lacos_refazer = [
        P((2336.6, 38), (2344.4, 30.9), (2353, 29.1), (2360, 31), (2366, 36), (2356, 46), (2344, 46)),
        P((2306, 71), (2299.4, 78), (2297, 85), (2297, 94), (2299.4, 101), (2306, 108), (2316, 98), (2316, 80)),
        P((2341, 141), (2347.3, 148), (2354.4, 150.1), (2361.6, 147.3), (2366, 142), (2358, 134), (2346, 134)),
        P((2620.9, 36), (2626.6, 30.6), (2632.3, 29.1), (2641, 30.6), (2650, 37), (2640, 46), (2628, 46)),
        P((2678, 73), (2685, 78), (2688.3, 85), (2688.7, 94), (2686.6, 101), (2678, 109), (2668, 98),
          (2668, 80)),
        P((2619.4, 142), (2624.4, 148), (2631.6, 150.1), (2639.4, 148.7), (2647, 143), (2638, 134),
          (2627, 134)),
    ]
    out.append(Peca(
        "ui_btn_rope_orange__idle", "botoes", b, [rr(2304, 36.4, 2680.8, 142.5, 18)] + lacos_refazer,
        fills=[linhas(P((2340, 52), (2640, 52), (2646, 64), (2653, 74), (2654, 103), (2649, 112), (2640, 128),
                        (2340, 128), (2334, 112), (2330, 104), (2330, 74), (2334, 66)),
                      [(2469.5, 2477.5)], pena=3)],
        fatias=(2372, 62, 2612, 118), limpar=True,
        nota="Texto retirado. A única faixa limpa era estreita: conferir o veio da madeira.",
        status="retocar"))
    # Abas.
    aba_azul = [
        rr(989, 36, 1232.8, 143, 22),
        P((1025, 46), (1024.3, 36.6), (1025.6, 35.3), (1033, 32.5), (1042, 29.2), (1050.6, 26.2), (1052.5, 26.7),
          (1053.7, 29.5), (1055.2, 37), (1054, 48)),
        P((1199.3, 44), (1199.2, 28.5), (1200.4, 26.7), (1202.8, 26), (1204.8, 26.7), (1207.7, 29.6),
          (1210.4, 33), (1213.8, 35.8), (1218.5, 40), (1219, 49), (1215, 55), (1208, 52)),
        P((980, 108), (981, 92), (990, 82), (995, 74), (996, 66), (1004, 63), (1014, 64), (1012, 78),
          (1000, 98)),
        P((1205, 95), (1214, 84), (1232, 72), (1241.5, 70), (1240, 86), (1235.5, 95), (1231, 101.5),
          (1229, 106), (1229, 109.8), (1236.5, 110), (1239.3, 112), (1235.2, 116.8), (1226.8, 123.5),
          (1216, 127.5), (1205, 126)),
    ]
    out.append(Peca(
        "ui_tab_blue_leaves__active", "botoes", b, aba_azul,
        # Duas passadas: as notas ocupam parte das colunas doadoras no alto; a faixa de cima usa o vão acima do texto.
        fills=[linhas(ret(1034, 74, 1190, 111), [(1186, 1196)], pena=6),
               linhas(ret(1034, 68, 1184, 82), [(1100, 1130)], pena=4)],
        fatias=(1064, 74, 1178, 104), snap=2.5,
        nota="Texto retirado; folhas e notas musicais mantidas."))
    out.append(Peca(
        "ui_tab_cream__idle", "botoes", b, [rr(1256.3, 47.5, 1536.5, 132.8, 19)],
        fills=[linhas(ret(1285, 66, 1510, 113), [(1269, 1284), (1511, 1522)], pena=3),
               linhas(ret(1285, 74, 1510, 108), [(1269, 1284), (1511, 1522)], pena=6, veios=11)],
        fatias=(1290, 70, 1502, 110), snap=0, direto=True,   # sobre madeira, o ajuste automático serrilha
        nota="Texto retirado."))
    out.append(Peca(
        "ui_btn_parchment_wood__idle", "botoes", b,
        [P((2340.5, 1453.3), (2657.6, 1453.3), (2668.4, 1464), (2668.4, 1506.5), (2657.6, 1517), (2340.5, 1517),
           (2329, 1506.5), (2329, 1464))],
        fills=[linhas(ret(2388, 1465, 2608, 1508), [(2370, 2387), (2609, 2626)], pena=9)],
        fatias=(2356, 1472, 2644, 1500), snap=0, direto=True,   # folhagem encostada: vale o contorno traçado
        nota="Texto retirado."))
    # Botão redondo de voltar, com e sem a seta.
    out.append(Peca("ui_btn_round_rope_back__idle", "botoes", b, [cir(101.2, 90, 60.5)], snap=0,
                    direto=True))
    out.append(Peca(
        "ui_btn_round_rope__idle", "botoes", b, [cir(101.2, 90, 60.5)],
        fills=[harmonico(cir(101, 90, 37))], snap=0, direto=True,
        nota="Seta retirada (disco reconstruído)."))
    out.append(Peca("ui_icon_arrow_back", "icones", b, [cir(101, 90, 38)], matte="icone", limiar=40,
                    snap=0, so_escuro=True))
    # Ícones dos indicadores (a região passa por fora do desenho; o halo branco das telas fica de fora).
    out.append(Peca(
        "ui_icon_blocks_stack", "icones", b,
        [P((607.5, 238), (632, 247), (634, 268), (650, 275), (650, 304), (628, 315), (606, 308), (590, 314),
           (566, 303), (566, 273), (586, 264), (586, 246))],
        matte="icone", limiar=40, snap=0))
    out.append(Peca(
        "ui_icon_scroll_quill", "icones", b,
        [P((1226, 249), (1234, 241), (1277, 236), (1287, 245), (1290, 252), (1297, 247), (1304.5, 242.8),
           (1307.2, 243.8), (1307.5, 250), (1305, 258), (1299, 269), (1293, 279), (1295, 288), (1304, 292),
           (1306, 300), (1301, 310), (1262, 317), (1248, 315), (1240, 306), (1239, 296), (1240, 266),
           (1231, 265), (1226, 258))],
        matte="icone", limiar=36, snap=0, nota="Papel claro sobre fundo claro: conferir a borda do rolo.",
        status="retocar"))
    out.append(Peca(
        "ui_icon_clock_hourglass", "icones", b,
        [cir(1925.9, 274.6, 36.5), rr(1936.5, 263.5, 1972.5, 315.5, 5)],
        matte="icone", limiar=40, snap=0))
    out.append(Peca(
        "ui_icon_target_star", "icones", b,
        [cir(2594.6, 276.3, 36.5), rr(2552, 271, 2637, 282, 3), rr(2589, 233, 2600, 320, 3),
         P((2606, 257), (2620, 235), (2628, 235), (2630, 246), (2638, 248), (2637, 253), (2624, 268),
           (2604, 274))],
        matte="icone", limiar=36, snap=0, tampar=False,
        recusar=[((255, 253, 246), 14), ((254, 252, 224), 16)],    # papel e o brilho junto à flecha
        nota="O centro do alvo é transparente."))
    out.append(Peca(
        "ui_icon_check_badge_green", "icones", b,
        [cir(189.2, 751.2, 54.5), P((200, 700), (206, 683), (214, 682), (226, 695), (238, 684), (252, 682),
                                    (254, 690), (249, 710), (261, 719), (262, 728), (250, 737), (236, 743))],
        matte="icone", limiar=48, snap=0, so_escuro=True, recusar=[((196, 208, 182), 34)]))
    out.append(Peca("ui_icon_download", "icones", b, [rr(1935, 64, 1978, 114, 8)], matte="icone", limiar=30,
                    snap=0))
    return out


def pecas_sistema() -> list[Peca]:
    b = "educador_sistema"
    out = []
    # Cartões grandes com cordas (pacotes).
    for nome, y0 in (("blue", 484.5), ("orange", 759.5), ("green", 1035.5)):
        x0, x1, y1 = 92.5, 1295.5, y0 + 251.5
        formas = [rr(x0, y0, x1, y1, 21)]
        formas += [
            em(x0, y0, [(36.8, 2), (43.5, -4.3), (51.8, -5.5), (60.2, -3.8), (66.5, 1), (56, 12), (46, 12)]),
            em(x0, y0, [(2, 37), (-4.8, 44.8), (-7.3, 52.3), (-6.5, 58.2), (-3.2, 63.2), (2, 68), (11, 59),
                        (11, 44)]),
            em(x1, y0, [(-66.5, 2), (-61.2, -4.8), (-52.8, -6.5), (-44.5, -4.8), (-36.2, 2), (-46, 12),
                        (-58, 12)]),
            em(x1, y0, [(-2, 37), (5.5, 44.8), (7.5, 53.2), (6.3, 59.8), (2.2, 66.5), (-2, 68), (-11, 59),
                        (-11, 44)]),
            em(x0, y1, [(2, -68), (-3, -66), (-6.5, -60), (-7.6, -54), (-6.8, -48.5), (-4.5, -43), (-1, -37),
                        (2, -34), (11, -42), (11, -62)]),
            em(x0, y1, [(36.8, -2), (45.2, 5), (53.5, 7), (61.8, 5), (66.8, -1), (56, -11), (46, -11)]),
            em(x1, y1, [(-2, -68), (1, -67.5), (5.2, -63), (7.4, -57.3), (7.6, -52), (5.8, -45.6), (2.5, -40),
                        (-2, -34), (-11, -42), (-11, -62)]),
            em(x1, y1, [(-66.8, -1), (-61.8, 5), (-53.5, 7), (-45.2, 5), (-36.8, -2), (-46, -11), (-56, -11)]),
        ]
        out.append(Peca(
            f"ui_frame_card_rope_{nome}", "molduras", b, formas,
            fills=[pergaminho(ret(x0 + 19, y0 + 19.5, x1 - 19, y1 - 19.5),
                              amostras=[ret(x0 + 80, y0 + 21, x1 - 150, y0 + 33),
                                        ret(x0 + 80, y1 - 54, x1 - 80, y1 - 23),
                                        ret(x0 + 21, y0 + 90, x0 + 34, y1 - 90),
                                        ret(x1 - 34, y0 + 115, x1 - 21, y1 - 80)],
                              excluir=[canto(x0, y0, 73, "tl"), canto(x1, y0, 73, "tr"),
                                       canto(x0, y1, 70, "bl"), canto(x1, y1, 70, "br")], pena=6)],
            fatias=(x0 + 95, y0 + 80, x1 - 95, y1 - 74), limpar=True,
            nota="Textos e ícone retirados. O fundo aquarelado ficou mais liso que o original."))
    out.append(Peca(
        "ui_frame_card_inset_cream", "molduras", b, [rr(1425, 319.3, 2626, 631, 21)],
        fills=[linhas(ret(1439, 333, 2610, 618), [(1433, 1449), (2592, 2610)], grao=0.6)],
        fatias=(1458, 352, 2594, 598), snap=2,
        nota="Texto, ícone e botão retirados."))
    out.append(Peca(
        "ui_frame_card_inset_purple", "molduras", b, [rr(1425, 989.3, 2626, 1317, 21)],
        fills=[linhas(ret(1439, 1003, 2611, 1303), [(1434, 1450), (2596, 2610)], grao=0.6)],
        fatias=(1458, 1022, 2594, 1284), snap=2,
        nota="Texto e botão retirados."))
    out.append(Peca(
        "ui_btn_framed_blue__idle", "botoes", b, [rr(673.7, 358, 970.3, 455.3, 20)],
        fills=[linhas(ret(701, 378, 946, 437), [(697, 706), (937.5, 944.5)], pena=3)],
        fatias=(716, 388, 928, 425),
        nota="Texto e ícone retirados."))
    out.append(Peca(
        "ui_btn_framed_orange__idle", "botoes", b, [rr(992, 358, 1294.7, 455.3, 20)],
        fills=[linhas(ret(1018, 377, 1264, 437), [(1011.5, 1019.5), (1263, 1271)], pena=3)],
        fatias=(1032, 388, 1252, 425),
        nota="Texto e ícone retirados."))
    out.append(Peca(
        "ui_btn_flat_blue__idle", "botoes", b, [rr(1458.4, 526.8, 1875.2, 602.7, 16)],
        fills=[linhas(ret(1481, 535, 1858, 594), [(1472.5, 1482), (1855, 1861)], pena=2)],
        fatias=(1486, 546, 1848, 584), snap=2,
        nota="Texto e ícone retirados."))
    out.append(Peca(
        "ui_btn_flat_purple__idle", "botoes", b, [rr(1458.2, 1206.4, 1994.8, 1282, 16)],
        fills=[linhas(ret(1480.5, 1215, 1979, 1273), [(1471.5, 1481), (1976, 1983)], pena=2)],
        fatias=(1486, 1226, 1968, 1264), snap=2,
        nota="Texto e ícone retirados."))
    # Ícones claros sobre botões coloridos: forma pelo miolo claro, com a largura do traço de cada um.
    for nome, roi, contorno in (("ui_icon_refresh", rr(707, 385, 749, 426, 10), 0.5),
                                ("ui_icon_folder", rr(1023, 386, 1070, 425, 8), 2.2),
                                ("ui_icon_check_light", rr(133, 386, 178, 425, 8), 2.6)):
        out.append(Peca(nome, "icones", b, [roi], matte="corpo", limiar=180, contorno=contorno, snap=0,
                        tampar=nome != "ui_icon_refresh"))
    # Ícones escuros sobre papel claro: separados pela diferença para o fundo.
    for nome, roi, limiar in (("ui_icon_warning", rr(1204, 787, 1263, 843, 8), 45),
                              ("ui_icon_speaker_green", rr(1204, 1068, 1263, 1120, 8), 45),
                              ("ui_icon_chip_blue", rr(1202, 520, 1251, 573, 8), 40)):
        out.append(Peca(nome, "icones", b, [roi], matte="icone", limiar=limiar, snap=0))
    return out


def pecas_configuracoes() -> list[Peca]:
    b = "configuracoes"
    out = []
    # Faixa de pergaminho do topo (tira compacta que se repete).
    out.append(Peca(
        "ui_frame_topbar_parchment", "molduras", b, ["topo_rasgado"],
        fills=[espelho(ret(1290, 0, 1712, 185), 1290, pena=0)],
        fatias=(None, None, None, 140), snap=0, margem=(0, 0, 0, 4), direto=True,
        nota="Tira compacta (trecho sem título, duplicado em espelho) para esticar na largura da tela."))
    # Placa da GPU (moldura de madeira com cordas, folhas e flor).
    placa = [
        rr(1364.5, 36, 2648.5, 123.7, 17),
        P((1404, 39), (1408, 35.8), (1413.5, 31.6), (1420, 28), (1425, 26.3), (1430, 25.6), (1436, 25.7),
          (1441, 26.8), (1446, 29), (1450, 32), (1454, 36.2), (1456, 39), (1444, 44), (1424, 44)),
        P((1368, 70), (1360, 74), (1359.5, 80), (1363, 85), (1370, 88), (1378, 80)),
        P((1396, 122), (1406, 131), (1418, 134.5), (1431, 131), (1442, 123), (1430, 114), (1408, 114)),
        P((2573, 38), (2582, 29), (2594, 26), (2606, 29), (2619, 37), (2606, 45), (2586, 45)),
        P((2556, 122), (2566, 131), (2580, 134.5), (2594, 131), (2609, 123), (2596, 114), (2570, 114)),
    ]
    # Folhas e flor saem pela cor (o fundo é creme liso): assim as fendas das folhas ficam transparentes.
    enfeites = [
        (P((1316, 36), (1366, 36), (1380, 60), (1380, 126), (1376, 142), (1316, 142)),
         [ret(1312, 30, 1320, 140)], 90),
        (P((2634, 18), (2696, 18), (2702, 58), (2680, 74), (2700, 92), (2700, 122), (2674, 124), (2660, 124),
           (2653, 123), (2652.5, 130), (2646, 134), (2640, 137.5), (2633, 135), (2627, 130), (2625, 122),
           (2619, 123), (2611, 118), (2605, 108), (2606, 102), (2616, 76), (2640, 72), (2640, 44)),
         [ret(2700, 30, 2708, 140)], 90),
    ]
    out.append(Peca(
        "ui_frame_plaque_rope_leaves", "molduras", b, placa, cores=enfeites,
        fills=[linhas(ret(1672, 54, 2358, 108), [(1580, 1668), (2364, 2420)], pena=4)],
        fatias=(1482, 62, 2518, 100), snap=2.5,
        nota="Texto retirado; cordas, folhas e flor ficam nas pontas (fora do trecho que estica)."))
    # Cartão verde da proteção de 60 quadros.
    out.append(Peca(
        "ui_frame_card_inset_green", "molduras", b, [rr(119, 1136, 1282, 1258.3, 18)],
        fills=[linhas(ret(131, 1143.5, 1272, 1251), [(128, 144), (1262, 1274)], grao=0.6),
               clone(ret(1270, 1188, 1286, 1218), 0, -34), clone(ret(116, 1196, 132, 1222), 0, -32)],
        fatias=(146, 1160, 1255, 1234), snap=2, limpar=True,
        nota="Texto e interruptor retirados; as duas falhas do contorno foram carimbadas."))
    # Linhas das opções de qualidade (a ponta esquerda ficava escondida atrás do botão).
    for estado, ly0, ly1 in (("active", 655.2, 733.9), ("idle", 748.8, 827.5)):
        out.append(Peca(
            f"ui_frame_row_option__{estado}", "molduras", b, [rr(122, ly0, 1281, ly1, 19)],
            fills=[linhas(ret(149, ly0 - 5, 1256, ly1 + 5), [(1190, 1250)], pena=1.5, grao=0.6),
                   espelho(ret(117, ly0 - 5, 162, ly1 + 5), (122 + 1281) / 2, pena=7)],
            fatias=(150, ly0 + 24, 1253, ly1 - 24), snap=1.5,
            nota="Texto e botão retirados; a ponta esquerda é a direita espelhada."))
    # Faixa verde "proteção ativa".
    faixa = P((1704.3, 199.3), (1760, 198.8), (1804.3, 198.6), (1814, 200.3), (1826, 204), (1838, 200.3),
              (1846, 199), (2000, 199.5), (2200, 199.5), (2400, 199.8), (2580, 200), (2595, 201), (2598, 209),
              (2613, 200), (2648.5, 199), (2646.5, 207), (2643, 219), (2636, 224.5), (2630, 226.5), (2636, 229),
              (2639, 234), (2642, 243), (2640, 251.5), (2643, 256.5), (2644.5, 268), (2636.5, 271.5),
              (2580, 271), (2400, 271.5), (2200, 271), (2000, 271.5), (1846, 272), (1773, 271.5),
              (1762.8, 264.8), (1761, 264.5), (1749.5, 271.3), (1709.5, 272), (1704.3, 268.5), (1705.2, 259.3),
              (1709.3, 247.7), (1714.3, 242), (1720.2, 239.7), (1709.3, 236), (1705.7, 227.7), (1706, 221.3),
              (1716, 218), (1710.2, 217.7), (1704.3, 211))
    out.append(Peca(
        "ui_banner_ribbon_green", "molduras", b, [faixa],
        fills=[linhas(ret(1780, 209, 2566, 263), [(1750, 1780), (2566, 2588)], pena=12)],
        fatias=(1846, 222, 2568, 252), snap=0, direto=True,   # folhas escuras atrás: vale o contorno traçado
        nota="Texto retirado; contorno traçado à mão (há folhas escuras atrás)."))
    # Botão largo "salvar".
    salvar = [
        P((991, 1336), (1727, 1336), (1743.5, 1354), (1743.5, 1370), (1741, 1373), (1743.5, 1376),
          (1743.5, 1412), (1741, 1415), (1743.5, 1419), (1743.5, 1442.7), (1727.7, 1459.3), (988.5, 1459.3),
          (976, 1444), (976, 1421), (985.5, 1416), (976, 1411), (976, 1351.8)),
    ]
    for cx, topo in ((1026, True), (1051.5, True), (1666.5, True), (1693, True),
                     (1026.5, False), (1052.5, False), (1666, False), (1694, False)):
        if topo:
            salvar.append(P((cx - 9, 1339), (cx - 7, 1333), (cx, 1330.3), (cx + 7, 1333), (cx + 10, 1339),
                            (cx + 2, 1345), (cx - 6, 1345)))
        else:
            salvar.append(P((cx - 9, 1456), (cx - 6, 1463), (cx, 1465.5), (cx + 7, 1463), (cx + 10, 1456),
                            (cx + 2, 1450), (cx - 6, 1450)))
    out.append(Peca(
        "ui_btn_rope_green_wide__idle", "botoes", b, salvar,
        fills=[linhas(ret(1150, 1356, 1570, 1441), [(1118, 1150), (1568, 1602)], pena=5)],
        fatias=(1120, 1366, 1600, 1430), snap=2.5,
        nota="Texto retirado."))
    # Botões de opção.
    auto = [
        rr(120.3, 655.3, 388.6, 733.6, 17),
        P((121, 688), (117, 694.5), (121, 701)), P((388, 688), (392.5, 694.5), (388, 701)),
        P((340, 657), (342, 653.5), (350, 653.5), (354, 657)),
        P((160, 732), (166, 736.5), (172, 735), (170, 731)),
    ]
    out.append(Peca(
        "ui_btn_option_teal__active", "botoes", b, auto,
        fills=[linhas(ret(171, 673, 350, 716), [(165.5, 172), (348.5, 354)], pena=2)],
        fatias=(172, 684, 346, 705), snap=2,
        nota="Texto retirado; enfeites das pontas mantidos."))
    out.append(Peca(
        "ui_btn_option_wood__idle", "botoes", b, [rr(119.5, 749, 388.6, 827.8, 19)],
        fills=[linhas(ret(204, 764, 320, 810), [(184, 204), (320, 342)], pena=3)],
        fatias=(186, 770, 322, 806), snap=2,
        nota="Texto retirado."))
    praia = [
        rr(1440.3, 1166, 1656.8, 1261, 19),
        P((1444, 1212), (1438, 1216), (1439, 1222), (1446, 1226)),
        P((1652, 1204), (1658, 1208.5), (1656, 1214), (1650, 1214)),
    ]
    out.append(Peca(
        "ui_btn_chip_teal__active", "botoes", b, praia,
        # Embaixo, à direita, está a onda: a sombra do texto ali embaixo é refeita só com a cor da esquerda.
        fills=[linhas(ret(1501, 1191, 1597, 1229), [(1488, 1500), (1598, 1606)], pena=3),
               linhas(P((1501, 1221), (1592, 1221), (1592, 1228), (1578, 1235), (1562, 1238), (1501, 1238)),
                      [(1488, 1500)], pena=3)],
        fatias=(1492, 1194, 1600, 1226), snap=2, limpar=True,
        nota="Texto retirado; concha, folhas e onda mantidas."))
    out.append(Peca(
        "ui_btn_chip_wood__idle", "botoes", b, [rr(1676.5, 1166, 1892.2, 1261, 19)],
        fills=[linhas(ret(1716, 1190, 1854, 1234), [(1701, 1716), (1854, 1866)], pena=3)],
        fatias=(1712, 1196, 1858, 1230), snap=2, limpar=True,
        nota="Texto retirado."))
    # Abas de cima.
    out.append(Peca(
        "ui_tab_wood__idle", "botoes", b, [rr(68, 189, 791.3, 282.3, 21)],
        fills=[linhas(ret(92, 182, 766, 290), [(713, 760)], pena=2, grao=0.5),
               espelho(ret(62, 182, 93, 290), (68 + 791.3) / 2, pena=0)],
        fatias=(96, 212, 762, 258), snap=1.5,
        nota="Texto e tucano retirados; madeira repetida e ponta esquerda espelhada."))
    teal_tab = [
        rr(819, 186, 1643, 284.5, 22),
        P((857, 190.5), (862, 184), (869, 181.8), (879, 179.8), (889, 183.5), (897.3, 180.2), (907.3, 181.8),
          (912, 186.5), (904, 192), (880, 193)),
        P((822, 221.5), (815, 226), (816.5, 231), (823, 232)),
        P((822, 233), (813, 240), (809.3, 249), (808.6, 256.3), (815, 255.5), (824, 250), (831, 238)),
        P((843.8, 268), (846, 262), (850, 260.5), (854.5, 268), (857, 280), (861.3, 285), (860, 289.3),
          (854.5, 290.8), (848.5, 284), (844.3, 275)),
        P((1600, 197), (1601.3, 181), (1603.5, 177), (1608.8, 177.5), (1613, 183), (1618, 188), (1621.3, 193.5),
          (1616, 197)),
        P((1628, 232), (1640, 217), (1653.3, 213.8), (1651, 224), (1645, 236), (1638, 241)),
        P((1549.5, 284), (1556, 289.5), (1566, 291.8), (1579, 288.5), (1584, 286.5), (1592, 289),
          (1598, 290.5), (1606, 289), (1614, 284), (1600, 278), (1566, 278)),
    ]
    out.append(Peca(
        "ui_tab_teal_leaves__active", "botoes", b, teal_tab,
        fills=[linhas(ret(930, 203, 1540, 266), [(922, 931), (1521, 1548)], pena=3)],
        fatias=(924, 214, 1546, 258), snap=2, limpar=True,
        nota="Texto retirado; folhas, concha e notas mantidas."))
    # Interruptores.
    for estado, ty0 in (("active", 428.6), ("idle", 526.6)):
        forma = [capsula(2428.8, ty0, 2599.2, ty0 + 77)]
        out.append(Peca(f"ui_toggle_switch__{estado}", "botoes", b, forma, snap=1.5))
        if estado == "active":
            fill = espelho(ret(2514, ty0 - 8, 2606, ty0 + 85), 2514, pena=0)
        else:
            fill = espelho(ret(2422, ty0 - 8, 2514, ty0 + 85), 2514, pena=0)
        out.append(Peca(
            f"ui_toggle_track__{estado}", "botoes", b, forma, fills=[fill], snap=1.5,
            fatias=(2468, ty0 + 36, 2560, ty0 + 41),
            nota="Trilho sem o pino (metade limpa espelhada)."))
    out.append(Peca("ui_toggle_knob", "botoes", b, [cir(2559.1, 467, 28.2)], snap=0, direto=True,
                    nota="Pino separado para animar sobre o trilho."))
    return out


def arco_fita(x):
    """Curva do topo da fita dourada (o texto acompanha este arco)."""
    xs = np.array([662.7, 693, 763, 850, 928, 993, 1068, 1118, 1192.7], np.float64)
    ys = np.array([322.7, 312.3, 298, 286.5, 283.8, 286, 294.3, 303, 320], np.float64)
    return np.polyval(np.polyfit(xs, ys, 4), x)


def faixa_fita(x0: float, x1: float, v0: float, v1: float) -> np.ndarray:
    xs = np.linspace(x0, x1, 40)
    cima = np.stack([xs, arco_fita(xs) + v0], axis=1)
    baixo = np.stack([xs[::-1], arco_fita(xs[::-1]) + v1], axis=1)
    return np.concatenate([cima, baixo])


def pecas_bau() -> list[Peca]:
    b = "premio_bau"
    out = []
    # Painel de recompensa.
    x0, y0, x1, y1 = 1449.6, 307.7, 2299.3, 893.6
    eixo = 1874.4       # eixo de simetria do painel
    cordas_tl = [
        P((1483.5, 310), (1490, 303.5), (1497.7, 301), (1506, 303.5), (1512, 310), (1500, 320), (1490, 320)),
        P((1451, 343), (1444.3, 348.5), (1441.8, 356), (1443.5, 363.5), (1450, 370), (1460, 362), (1460, 350)),
    ]
    cordas_bl = [
        P((1451, 830), (1444.3, 834.3), (1441.8, 841), (1443.5, 850), (1450, 857), (1460, 848), (1460, 836)),
        P((1484, 892), (1491, 898.5), (1499.3, 900), (1508, 897), (1512, 891), (1502, 884), (1492, 884)),
    ]
    cordas_br = [
        P((2295, 829), (2300, 830.5), (2305, 835), (2307.8, 842), (2306.8, 850), (2303, 855.5), (2296, 861),
          (2286, 854), (2286, 840)),
        P((2237, 892), (2242.7, 898.5), (2251, 900.3), (2259.3, 897.7), (2265, 892), (2255, 884), (2245, 884)),
    ]
    cordas = cordas_tl + [espelhada(p, eixo) for p in cordas_tl] + cordas_bl + cordas_br
    formas = [rr(x0, y0, x1, y1, 20)] + [suave(c) for c in cordas]
    out.append(Peca(
        "ui_frame_panel_parchment_reward", "molduras", b, formas,
        fills=[
            espelho(ret(2196, 288, 2312, 408), eixo, pena=9),
            pergaminho(ret(1499, 354, 2251, 873),
                       amostras=[ret(1505, 356, 2245, 412), ret(1502, 430, 1540, 830), ret(2215, 430, 2248, 830),
                                 ret(1605, 529, 2150, 541), ret(1605, 740, 2150, 753), ret(1520, 862, 2230, 871),
                                 ret(1505, 757, 1563, 828), ret(2188, 757, 2248, 828)],
                       pena=9),
        ],
        fatias=(1532, 392, 2214, 814), snap=0, direto=True,   # bandeirinhas atrás: vale o contorno traçado
        nota="Textos, pílulas, figurinha e alto-falante retirados. O canto superior direito é o esquerdo "
             "espelhado: conferir.", status="retocar"))
    # Cartão da figurinha, com os cantos enfeitados.
    ex0, ey0, ex1, ey1 = 1556, 545, 2197, 736.4
    meio = (ex0 + ex1) / 2
    enf_tl = P((1550, 540), (1611, 540), (1611, 572), (1586, 576), (1581, 603), (1550, 603))
    enf_bl = P((1550, 681), (1582, 681), (1582, 708), (1608, 714), (1608, 740), (1550, 740))
    out.append(Peca(
        "ui_frame_card_sticker_ornate", "molduras", b, [rr(ex0, ey0, ex1, ey1, 17)],
        fills=[pergaminho(ret(1560.5, 549.5, 2192.5, 732.5),
                          amostras=[ret(1614, 550, 2138, 558), ret(1614, 727, 2138, 732), ret(2178, 610, 2191, 678),
                                    ret(1561, 610, 1575, 672)],
                          excluir=[enf_tl, espelhada(enf_tl, meio), enf_bl, espelhada(enf_bl, meio)], pena=4,
                          pena_excluir=2)],
        fatias=(1614, 606, 2139, 680), snap=2,
        nota="Título, texto e figurinha retirados; cantoneiras mantidas."))
    # Fita "subiu de nível" (peça inteira, sem 9-slice porque é arqueada).
    fita = P((639.3, 344), (641, 336), (649.3, 329.3), (662.7, 322.7), (679.3, 315.2), (693, 312.2),
             (728, 302), (750, 298.2), (760.2, 297.8), (769, 306.3), (774, 297), (790, 292.6), (820, 289.3),
             (850, 286.5), (880, 285), (928, 283.8), (960, 284.3), (993, 286), (1016, 288), (1049, 291.8),
             (1083, 296.8), (1116, 302.7), (1141.8, 307.7), (1148, 317.5), (1158.5, 312.3), (1172.7, 314),
             (1192.7, 320.2), (1206, 331), (1212.7, 341), (1212.7, 348), (1210, 354.5), (1206.5, 367),
             (1229, 370), (1251.5, 379), (1270.8, 388.8), (1227, 429), (1234.5, 450), (1246, 496.5),
             (1221.5, 489.5), (1196.5, 482), (1171.5, 474.8), (1150, 473), (1140, 469), (1134, 462),
             (1134, 440), (1130, 436.5), (1124.5, 436), (1108, 434), (1089.5, 431.5), (1070, 428.8),
             (1058, 425.8), (1049, 424.6), (1043, 419), (1036, 423.6), (1021, 422.8), (1002, 421.3),
             (977, 419.7), (952, 418.8), (919, 419.2), (894, 419), (869.5, 419.6), (844.5, 421),
             (819.5, 423.4), (800, 426), (784.5, 428.8), (772, 430.5), (753, 433), (741, 434.8),
             (733.5, 435.5), (729.5, 431.2), (726, 427.4), (723.8, 432.2), (721.5, 437.8), (715.3, 440),
             (718.5, 459), (716.5, 466.5), (706.5, 473),
             (684, 479.5), (656.5, 479.5), (650, 472.5), (646.5, 480), (622.7, 489.5), (606, 497),
             (609.3, 479), (614.3, 459.3), (621, 442.7), (626.5, 428.5), (589.3, 397.5), (580.7, 388.8),
             (599, 381.5), (624, 372.5), (645.3, 368), (640.3, 354))
    out.append(Peca(
        "ui_banner_ribbon_gold", "botoes", b, [fita],
        fills=[linhas([faixa_fita(723, 1128, 12, 79), faixa_fita(752, 1106, 74, 113.5),
                       faixa_fita(1005, 1025, 9.5, 20)],      # ponta do acento de "NÍVEL"
                      [(711.5, 716.5), (1135, 1139)], arco=arco_fita, pena=2,
                      faixas=((13, 18), (70, 76), (111, 113)))],
        snap=1.5,
        nota="Os dois textos saíram (reconstrução seguindo o arco): conferir o miolo. Sem 9-slice.",
        status="retocar"))
    # Botões de madeira.
    for cor, bx0, bx1, reg, doa in (("orange", 1462.8, 1716.5, (1505, 1672), [(1484, 1504), (1680, 1696)]),
                                    ("blue", 1737.8, 2006.5, (1759, 1986), [(1757.5, 1764.5), (1978, 1987)]),
                                    ("green", 2026.5, 2285.5, (2051, 2262), [(2044, 2055), (2261, 2268)])):
        out.append(Peca(
            f"ui_btn_wood_{cor}__idle", "botoes", b, [rr(bx0, 911.3, bx1, 992.3, 17)],
            # A 2ª passada tira do meio os veios das pontas (na tela, os vãos entre as palavras são lisos).
            fills=[linhas(ret(reg[0], 924, reg[1], 977), doa, pena=3),
                   linhas(ret(reg[0], 932, reg[1], 972), doa, pena=6, veios=11)],
            fatias=(bx0 + 30, 934, bx1 - 30, 966), snap=2.5,
            nota="Texto retirado."))
    out.append(Peca("ui_btn_round_speaker_blue__idle", "botoes", b, [cir(2271.75, 336.65, 53.3)], snap=0,
                    direto=True))
    # Pílulas de recompensa.
    # A cor do miolo vem das pontas limpas (entre o enfeite do canto e o texto), sem os riscos dos veios; a pena
    # larga faz os veios das pontas sumirem aos poucos, como na tela.
    for nome, caixa, reg, doa in (("orange", (1560, 472, 1769.5, 524.6), (1582, 476, 1749, 521),
                                   [(1582, 1594), (1737, 1752)]),
                                  ("green", (1789, 471.7, 2190.3, 525.3), (1800, 476, 2178, 521),
                                   [(1795.5, 1810), (2176, 2184)]),
                                  ("teal", (1575.3, 757.6, 2175, 811.2), (1595, 759.5, 2162, 808),
                                   [(1590, 1601), (2151, 2163)])):
        out.append(Peca(
            f"ui_pill_reward_{nome}", "botoes", b, [rr(*caixa, 14)],
            fills=[linhas(ret(*reg), doa, pena=6, grao=0.5, veios=11)],
            fatias=(caixa[0] + 24, caixa[1] + 20, caixa[2] - 24, caixa[3] - 20), snap=2, limpar=True,
            nota="Texto retirado." if nome != "teal" else "Texto e cadeado retirados."))
    out.append(Peca("ui_icon_padlock_gold", "icones", b, [rr(1600.3, 763.3, 1630.8, 803, 7)], matte="icone",
                    limiar=40, snap=0, tampar=False))
    return out


def pecas_kit() -> list[Peca]:
    b = "kit_universal"
    out = []
    eixo = (1212 + 1560) / 2
    out.append(Peca(
        "ui_pill_counter_slot", "molduras", b, [capsula(1212, 838.8, 1560, 964.8)],
        fills=[espelho(ret(1180, 815, 1345, 990), eixo, pena=1)],
        fatias=(1290, 898, 1482, 906), snap=2, limpar=True,
        nota="Cápsula sem a moeda: a ponta esquerda é a direita espelhada."))
    out.append(Peca(
        "ui_balloon_speech_body_kit3", "molduras", b, [ret(1600, 755, 2135, 1022)],
        fills=[espelho(ret(1590, 930, 1867, 1056), 1867, pena=6)],
        fatias=(1722, 860, 2012, 920), matte="branco", limiar=20, snap=2.5, limpar=True,
        nota="Corpo sem o rabicho (canto inferior esquerdo espelhado). Candidato a substituir o balão com "
             "blocos da biblioteca."))
    out.append(Peca(
        "ui_balloon_speech_tail_kit3", "botoes", b,
        [P((1688, 981), (1700, 978), (1714, 978), (1730, 984), (1746, 995), (1741, 1004), (1726, 1018),
           (1708, 1032), (1690, 1041), (1668, 1044), (1656, 1038), (1668, 1024), (1682, 1004), (1686, 992))],
        matte="branco", limiar=20, snap=2, limpar=True,
        # Em cima o rabicho continua o creme do balão (sem traço): ali a borda é o próprio traçado.
        manter=[P((1672, 968), (1752, 968), (1752, 998), (1733, 997), (1687, 988), (1672, 988))],
        nota="Rabicho separado: sobrepor à borda de baixo do balão."))
    # Botões redondos sem o ícone e os ícones separados.
    for nome, cx, raio, miolo in (("wood", 231.0, 164.2, 101), ("green", 1154.5, 164.2, 112),
                                  ("teal", 1612.6, 164.2, 111)):
        out.append(Peca(
            f"ui_btn_round_{nome}__idle", "botoes", b, [cir(cx, 1350, raio)],
            fills=[harmonico(cir(cx, 1349, miolo), grao=0.6)], snap=3, limpar=True,
            nota="Ícone retirado: disco reconstruído."))
    for nome, cx, raio, limiar, tampar in (("ui_icon_arrow_left", 231.0, 104, 45, True),
                                           ("ui_icon_arrow_right", 693.0, 104, 45, True),
                                           ("ui_icon_arrow_up", 1154.5, 112, 40, True),
                                           ("ui_icon_pause", 2070.0, 104, 45, True),
                                           ("ui_icon_speaker", 2524.5, 112, 45, False)):
        out.append(Peca(nome, "icones", b, [cir(cx, 1349, raio)], matte="icone", limiar=limiar, snap=0,
                        tampar=tampar))
    # A nota com ondas chega perto da borda interna do botão: contorno próprio, sem tocar o aro.
    nota = P((1512, 1381), (1530, 1367), (1553, 1364), (1553, 1294), (1560, 1283), (1631, 1266), (1647, 1267),
             (1654, 1279), (1656, 1300), (1666, 1302), (1676, 1293), (1679, 1283), (1693, 1282), (1704, 1289),
             (1710, 1300), (1721, 1327),
             (1724, 1350), (1718, 1380), (1701, 1405), (1681, 1413), (1662, 1402), (1662, 1384), (1651, 1381),
             (1649, 1391), (1636, 1410), (1610, 1418), (1590, 1409), (1579, 1396), (1570, 1407), (1561, 1422),
             (1536, 1425), (1520, 1415), (1509, 1399))
    out.append(Peca("ui_icon_music_note", "icones", b, [nota], matte="icone", limiar=40, snap=0, tampar=False,
                    recusar=[((45, 200, 210), 45)]))
    return out


MISSING = [
    ("ui_btn_wood_{orange,blue,green}__{hover,pressed,disabled}", "estados que nenhuma prancha desenha"),
    ("ui_btn_rope_{green,green_wide,orange}__{hover,pressed,disabled}", "estados que nenhuma prancha desenha"),
    ("ui_btn_framed_{blue,orange}__{hover,pressed,disabled}", "estados que nenhuma prancha desenha"),
    ("ui_btn_flat_{blue,purple}__{hover,pressed,disabled}", "estados que nenhuma prancha desenha"),
    ("ui_btn_round_{wood,green,teal,rope}__{hover,pressed,disabled}", "estados que nenhuma prancha desenha"),
    ("ui_btn_{chip,option}_{teal,wood}__{hover,pressed,disabled}", "estados que nenhuma prancha desenha"),
    ("ui_btn_{parchment_wood,round_speaker_blue}__{hover,pressed,disabled}", "estados que nenhuma prancha desenha"),
    ("ui_tab_{blue_leaves,cream,teal_leaves,wood}__{hover,pressed,disabled}", "estados que nenhuma prancha desenha"),
    ("ui_toggle_switch__disabled", "interruptor bloqueado não aparece nas telas"),
]


def all_pieces() -> list[Peca]:
    pieces = pecas_resumo() + pecas_sistema() + pecas_configuracoes() + pecas_bau() + pecas_kit()
    names = [p.nome for p in pieces]
    if len(names) != len(set(names)):
        raise SystemExit("há nomes de peça repetidos")
    return pieces


def piece_target(piece: Peca) -> str:
    return f"{piece.pasta}/{piece.nome}.png"


# ─────────────────────────── Pranchas e máscaras ───────────────────────────

def board_path(key: str) -> Path:
    name = BOARDS[key][0]
    direct = TOONS_DIR / name
    if direct.exists():
        return direct
    if TOONS_DIR.is_dir():
        wanted = unicodedata.normalize("NFC", name)
        for candidate in sorted(TOONS_DIR.iterdir()):
            if unicodedata.normalize("NFC", candidate.name) == wanted:
                return candidate
    raise SystemExit(f"Prancha ausente: docs/toons/{name}")


def load_boards() -> dict[str, np.ndarray]:
    return {key: np.array(Image.open(board_path(key)).convert("RGB")) for key in BOARDS}


def lum(rgb: np.ndarray) -> np.ndarray:
    return rgb.astype(np.float32) @ LUMA


def mask_of(polys, origin, size, scale: int = 1) -> np.ndarray:
    """Máscara 0/255 (h, w) da união dos polígonos (coordenadas da prancha), ampliada por `scale`."""
    h, w = size
    mask = np.zeros((h * scale, w * scale), np.uint8)
    if isinstance(polys, np.ndarray):
        polys = [polys]
    for poly in polys:
        pts = ((poly - np.array(origin, np.float64)) * scale - 0.5) * 16
        cv2.fillPoly(mask, [np.round(pts).astype(np.int32)], 255, cv2.LINE_8, 4)
    return mask


def feathered(mask: np.ndarray, pena: float) -> np.ndarray:
    if pena <= 0:
        return (mask > 0).astype(np.float32)
    padded = cv2.copyMakeBorder(mask, 1, 1, 1, 1, cv2.BORDER_REPLICATE)
    dist = cv2.distanceTransform(padded, cv2.DIST_L2, 5)[1:-1, 1:-1]
    return np.clip(dist / pena, 0, 1).astype(np.float32)


def seeded(name: str) -> np.random.Generator:
    return np.random.default_rng(int.from_bytes(hashlib.sha256(name.encode("utf-8")).digest()[:8], "little"))


def grain(rng: np.random.Generator, size) -> np.ndarray:
    noise = cv2.GaussianBlur(rng.standard_normal(size).astype(np.float32), (0, 0), 0.7)
    return noise / max(float(noise.std()), 1e-6)


# ─────────────────────────── Preenchimentos ───────────────────────────

def fill_rows(work, origin, fill, rng) -> np.ndarray:
    h, w = work.shape[:2]
    ox, oy = origin
    mask = mask_of(fill["regiao"], origin, (h, w))
    ys, xs = np.nonzero(mask)
    if not len(ys):
        return mask > 0
    base = np.zeros(w) if fill["arco"] is None else fill["arco"](ox + np.arange(w) + 0.5)
    v = (oy + ys + 0.5) - base[xs]
    grid = np.arange(math.floor(v.min()) - 1, math.ceil(v.max()) + 2, dtype=np.float64)
    centres = oy + np.arange(h) + 0.5
    profiles, middles, spreads = [], [], []
    for dx0, dx1 in fill["doadores"]:
        cols = [c for c in range(int(math.floor(dx0 - ox)), int(math.ceil(dx1 - ox))) if 0 <= c < w]
        if not cols:
            raise SystemExit("coluna doadora fora do recorte")
        samples = np.zeros((len(grid), len(cols), 3), np.float32)
        for j, col in enumerate(cols):
            shift = 0.0 if fill["arco"] is None else float(fill["arco"](ox + col + 0.5))
            for ch in range(3):
                samples[:, j, ch] = np.interp(shift + grid, centres, work[:, col, ch])
        profile = np.median(samples, axis=1)
        if fill["veios"]:
            profile = ndimage.median_filter(profile, size=(fill["veios"], 1), mode="nearest")
        profiles.append(profile)
        middles.append(ox + float(np.mean(cols)) + 0.5)
        resid = lum(samples - profile[:, None, :])
        spreads.append(float(np.percentile(np.abs(resid), 68)))
    values = np.zeros((len(ys), 3), np.float32)
    weights = [np.ones(len(ys), np.float32)]
    if len(profiles) == 2:
        t = np.clip((ox + xs + 0.5 - middles[0]) / max(middles[1] - middles[0], 1.0), 0, 1)
        t = (t * t * (3 - 2 * t)).astype(np.float32)
        weights = [1 - t, t]
    for profile, weight in zip(profiles, weights):
        for ch in range(3):
            values[:, ch] += weight * np.interp(v, grid, profile[:, ch]).astype(np.float32)
    if fill["faixas"]:
        first = int(xs.min())
        strips = np.concatenate([np.arange(a, b + 1, dtype=np.float64) for a, b in fill["faixas"]])
        difference = np.zeros((len(strips), int(xs.max()) + 1 - first, 3), np.float32)
        for j in range(difference.shape[1]):
            col = first + j
            shift = 0.0 if fill["arco"] is None else float(fill["arco"](ox + col + 0.5))
            if len(profiles) == 2:
                t = min(max((ox + col + 0.5 - middles[0]) / max(middles[1] - middles[0], 1.0), 0.0), 1.0)
                mix = [1 - t * t * (3 - 2 * t), t * t * (3 - 2 * t)]
            else:
                mix = [1.0]
            for ch in range(3):
                expected = sum(m * np.interp(strips, grid, pr[:, ch]) for m, pr in zip(mix, profiles))
                difference[:, j, ch] = np.interp(shift + strips, centres, work[:, col, ch]) - expected
        correction = ndimage.median_filter(np.median(difference, axis=0), (31, 1), mode="nearest")
        correction = ndimage.gaussian_filter1d(correction, 12, axis=0, mode="nearest")
        values += correction[xs - first]
    values += (grain(rng, (h, w))[ys, xs] * min(np.mean(spreads), 3.5) * fill["grao"])[:, None]
    alpha = feathered(mask, fill["pena"])[ys, xs][:, None]
    work[ys, xs] = work[ys, xs] * (1 - alpha) + values * alpha
    return mask > 0


def fill_parchment(work, origin, fill, rng) -> np.ndarray:
    h, w = work.shape[:2]
    region = mask_of(fill["regiao"], origin, (h, w))
    keep_out = mask_of(list(fill["excluir"]), origin, (h, w)) if fill["excluir"] else np.zeros((h, w), np.uint8)
    region[keep_out > 0] = 0
    samples = (mask_of(list(fill["amostras"]), origin, (h, w)) > 0) & (keep_out == 0)
    light = lum(work).astype(np.float32)
    closed = cv2.morphologyEx(light, cv2.MORPH_CLOSE, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (25, 25)))
    ink = cv2.dilate(((closed - light) > 10).astype(np.uint8), np.ones((5, 5), np.uint8)) > 0
    samples &= ~ink
    sy, sx = np.nonzero(samples)
    if len(sy) < 200:
        raise SystemExit("amostras limpas insuficientes para refazer o miolo")

    def design(ys, xs):
        nx, ny = (xs - w / 2) / (w / 2), (ys - h / 2) / (h / 2)
        columns = [np.ones_like(nx), nx, ny]
        if fill["grau"] >= 2:
            columns += [nx * nx, nx * ny, ny * ny]
        return np.stack(columns, axis=1)

    matrix, values = design(sy, sx), work[sy, sx].astype(np.float64)
    keep = np.ones(len(sy), bool)
    for _ in range(5):
        coef = np.linalg.lstsq(matrix[keep], values[keep], rcond=None)[0]
        resid = (values - matrix @ coef) @ LUMA.astype(np.float64)
        keep = np.abs(resid - np.median(resid[keep])) < 2.2 * np.std(resid[keep]) + 0.5
    coef = np.linalg.lstsq(matrix[keep], values[keep], rcond=None)[0]

    residual = np.zeros((h, w, 3), np.float32)
    weight = np.zeros((h, w), np.float32)
    residual[sy[keep], sx[keep]] = (values[keep] - matrix[keep] @ coef).astype(np.float32)
    weight[sy[keep], sx[keep]] = 1
    num = cv2.GaussianBlur(residual, (0, 0), fill["alcance"])
    den = cv2.GaussianBlur(weight, (0, 0), fill["alcance"])
    correction = num / (den[:, :, None] + 1e-6) * np.clip(den / 0.08, 0, 1)[:, :, None]

    highpass = light - cv2.GaussianBlur(light, (0, 0), 2.0)
    sigma = min(float(np.std(highpass[sy[keep], sx[keep]])), 3.0)

    ys, xs = np.nonzero(region)
    painted = (design(ys, xs) @ coef).astype(np.float32) + correction[ys, xs]
    painted += (grain(rng, (h, w))[ys, xs] * sigma * fill["grao"])[:, None]
    # A borda da região e a dos enfeites preservados têm suavizações próprias (senão sobra fantasma de texto).
    weight = feathered(mask_of(fill["regiao"], origin, (h, w)), fill["pena"])
    if keep_out.any():
        weight = weight * feathered(255 - keep_out, fill["pena_excluir"])
    alpha = weight[ys, xs][:, None]
    work[ys, xs] = work[ys, xs] * (1 - alpha) + painted * alpha
    return region > 0


def fill_harmonic(work, origin, fill, rng) -> np.ndarray:
    h, w = work.shape[:2]
    mask = mask_of(fill["regiao"], origin, (h, w)) > 0
    mask[[0, -1], :] = False
    mask[:, [0, -1]] = False
    ys, xs = np.nonzero(mask)
    index = -np.ones((h, w), np.int64)
    index[ys, xs] = np.arange(len(ys))
    rows, cols = [np.arange(len(ys))], [np.arange(len(ys))]
    data = [np.full(len(ys), 4.0)]
    rhs = np.zeros((len(ys), 3))
    for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
        ny, nx = ys + dy, xs + dx
        neighbour = index[ny, nx]
        inside = neighbour >= 0
        rows.append(np.nonzero(inside)[0])
        cols.append(neighbour[inside])
        data.append(np.full(int(inside.sum()), -1.0))
        rhs[~inside] += work[ny[~inside], nx[~inside]]
    system = sparse.csc_matrix((np.concatenate(data), (np.concatenate(rows), np.concatenate(cols))),
                               shape=(len(ys), len(ys)))
    solved = splu(system).solve(rhs).astype(np.float32)
    ring = cv2.dilate(mask.astype(np.uint8), np.ones((9, 9), np.uint8)).astype(bool) & ~mask
    light = lum(work)
    sigma = min(float(np.std((light - cv2.GaussianBlur(light, (0, 0), 1.5))[ring])), 2.0)
    work[ys, xs] = solved + (grain(rng, (h, w))[ys, xs] * sigma * fill["grao"])[:, None]
    return mask


def fill_mirror(work, origin, fill, rng) -> np.ndarray:
    h, w = work.shape[:2]
    mask = mask_of(fill["regiao"], origin, (h, w))
    source = np.clip(np.round(2 * (fill["eixo"] - origin[0]) - 1 - np.arange(w)).astype(int), 0, w - 1)
    mirrored = work[:, source].copy()
    alpha = feathered(mask, fill["pena"])[:, :, None]
    work[:] = work * (1 - alpha) + mirrored * alpha
    return mask > 0


def fill_clone(work, origin, fill, rng) -> np.ndarray:
    h, w = work.shape[:2]
    mask = mask_of(fill["regiao"], origin, (h, w))
    ys = np.clip(np.arange(h) + fill["dy"], 0, h - 1)
    xs = np.clip(np.arange(w) + fill["dx"], 0, w - 1)
    source = work[np.ix_(ys, xs)].copy()
    alpha = feathered(mask, fill["pena"])[:, :, None]
    work[:] = work * (1 - alpha) + source * alpha
    return mask > 0


FILLERS = {"linhas": fill_rows, "pergaminho": fill_parchment, "harmonico": fill_harmonic,
           "espelho": fill_mirror, "clone": fill_clone}


# ─────────────────────────── Contorno ───────────────────────────

def resample(points: np.ndarray, step: float = 1.0) -> np.ndarray:
    closed = np.vstack([points, points[:1]])
    length = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(closed, axis=0).T))])
    count = max(int(length[-1] / step), 16)
    at = np.linspace(0, length[-1], count, endpoint=False)
    return np.stack([np.interp(at, length, closed[:, 0]), np.interp(at, length, closed[:, 1])], axis=1)


def snap(light: np.ndarray, points: np.ndarray, radius: float) -> np.ndarray:
    """Ajusta o contorno (coordenadas locais) à passagem traço escuro -> fundo mais claro (programação dinâmica)."""
    n = len(points)
    tangent = ndimage.gaussian_filter1d(np.roll(points, -3, axis=0) - np.roll(points, 3, axis=0), 2, axis=0,
                                        mode="wrap")
    tangent /= np.linalg.norm(tangent, axis=1, keepdims=True) + 1e-9
    normal = np.stack([tangent[:, 1], -tangent[:, 0]], axis=1)
    area = 0.5 * float(np.sum(points[:, 0] * np.roll(points[:, 1], -1) - np.roll(points[:, 0], -1) * points[:, 1]))
    if area < 0:
        normal = -normal
    offsets = np.arange(-radius, radius + 1e-6, 0.5)
    at = points[:, None, :] + offsets[None, :, None] * normal[:, None, :]

    def sample(where):
        return ndimage.map_coordinates(light, [where[..., 1] - 0.5, where[..., 0] - 0.5], order=1, mode="nearest")

    gradient = sample(at + 0.8 * normal[:, None, :]) - sample(at - 0.8 * normal[:, None, :])
    cost = -np.clip(gradient / 70.0, 0, 1) + 0.45 * (offsets / radius) ** 2
    k = len(offsets)
    order = np.concatenate([np.arange(n)] * 3)
    best = cost[order[0]].copy()
    back = np.zeros((len(order), k), np.int8)
    moves = (-2, -1, 0, 1, 2)
    for i in range(1, len(order)):
        options = np.full((len(moves), k), np.inf)
        for m, move in enumerate(moves):
            low, high = max(0, -move), min(k, k - move)
            options[m, low:high] = best[low + move:high + move] + 0.12 * abs(move)
        choice = np.argmin(options, axis=0)
        back[i] = choice.astype(np.int8) - 2
        best = options[choice, np.arange(k)] + cost[order[i]]
    state = int(np.argmin(best))
    path = np.zeros(len(order), int)
    for i in range(len(order) - 1, -1, -1):
        path[i] = state
        state += int(back[i, state])
    chosen = offsets[path[n:2 * n]]
    chosen = ndimage.median_filter(chosen, 9, mode="wrap")
    chosen = ndimage.gaussian_filter1d(chosen, 1.5, mode="wrap")
    return points + chosen[:, None] * normal


def silhouette(light: np.ndarray, mask4: np.ndarray, radius: float, holes4: np.ndarray | None) -> np.ndarray:
    """Alfa (0..1) da peça a partir da máscara ampliada, com o contorno ajustado ao traço."""
    h, w = light.shape
    contours = cv2.findContours(mask4, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_NONE)[0]
    out = np.zeros_like(mask4)
    soft = cv2.GaussianBlur(light, (0, 0), 0.6)
    for contour in contours:
        points = (contour[:, 0, :].astype(np.float64) + 0.5) / SS
        if len(points) < 8 or cv2.contourArea(contour) < 16 * SS * SS:
            continue
        points = resample(points)
        points = ndimage.gaussian_filter1d(points, 1.0, axis=0, mode="wrap")
        if radius > 0:
            points = snap(soft, points, radius)
        cv2.fillPoly(out, [np.round((points * SS - 0.5) * 16).astype(np.int32)], 255, cv2.LINE_8, 4)
    if holes4 is not None:
        out[holes4 > 0] = 0
    return cv2.resize(out, (w, h), interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0


def torn_band(work: np.ndarray, origin) -> np.ndarray:
    """Polígono da faixa do topo: a borda rasgada é onde o pergaminho (quente) vira céu (frio)."""
    ox, oy = origin
    xs, ys = [], []
    for x in range(870, 1291):
        column = work[:, x - ox]
        edge_seen = False
        for y in range(150, 186):
            warmth = float(column[y - oy, 0]) - float(column[y - oy, 2])
            if warmth > 45:                     # o filete marrom da borda
                edge_seen = True
            elif edge_seen and warmth < 30:     # primeiro pixel de céu
                break
        xs.append(x)
        ys.append(y)
    ys = ndimage.median_filter(np.array(ys, np.float64), 9, mode="nearest")
    ys = ndimage.gaussian_filter1d(ys, 2, mode="nearest")
    xs = np.array(xs, np.float64)
    left = np.stack([xs, ys], axis=1)
    mirrored = np.stack([2 * 1290 - xs[::-1], ys[::-1]], axis=1)
    edge = np.concatenate([left, mirrored])
    return np.concatenate([P((870, -6)), P((1710, -6)), edge[::-1]])


def matte_icon(work: np.ndarray, roi: np.ndarray, piece: Peca) -> tuple[np.ndarray, np.ndarray]:
    """Alfa e cor de um ícone: diferença para o fundo estimado a partir do contorno da região.

    Na borda, o alfa é a posição do pixel entre o fundo estimado e a cor firme logo ao lado, o que evita a
    franja clara do fundo original quando o ícone vai para outro fundo.
    """
    inside = roi > 0
    inside[[0, -1], :] = False
    inside[:, [0, -1]] = False
    background = work.copy()
    fill_harmonic_mask(background, inside)
    diff = np.abs(cv2.GaussianBlur(work, (0, 0), 0.5) - background).max(axis=2)
    core = ndimage.binary_closing((diff > piece.limiar) & inside, np.ones((3, 3)))
    # Os filtros vêm depois do fechamento (que tapa cantos côncavos) e antes de tampar os buracos.
    if piece.so_escuro:
        core &= lum(work) < lum(background) + 4
    for colour, tolerance in piece.recusar:
        core &= np.abs(work - np.array(colour, np.float32)).max(axis=2) > tolerance
    if piece.tampar:
        core = ndimage.binary_fill_holes(core)
    labels, count = ndimage.label(core)
    if count:
        sizes = ndimage.sum_labels(core, labels, index=np.arange(1, count + 1))
        core = np.isin(labels, 1 + np.nonzero(sizes >= max(14, 0.012 * sizes.max()))[0])
    solid = ndimage.binary_erosion(core, np.ones((3, 3)))
    if not solid.any():
        raise SystemExit(f"{piece.nome}: nenhum traço firme encontrado")
    band = ndimage.binary_dilation(core, np.ones((3, 3))) & inside & ~solid
    distance, (iy, ix) = ndimage.distance_transform_edt(~solid, return_indices=True)
    ys, xs = np.nonzero(band)
    front, back, pixel = work[iy[ys, xs], ix[ys, xs]], background[ys, xs], work[ys, xs]
    vector = front - back
    norm = np.sum(vector * vector, axis=1)
    projected = np.clip(np.sum((pixel - back) * vector, axis=1) / np.maximum(norm, 1.0), 0, 1)
    ramp = np.clip((diff[ys, xs] - 0.5 * piece.limiar) / (2.0 * piece.limiar), 0, 1)
    trusted = (distance[ys, xs] <= 2.5) & (norm >= piece.limiar ** 2)   # há cor firme representativa perto
    value = np.where(trusted, projected, ramp)
    safe = np.maximum(value, 0.35)[:, None]
    unmixed = np.clip((pixel - (1 - safe) * back) / safe, 0, 255)
    alpha = solid.astype(np.float32)
    alpha[ys, xs] = value
    colour = work.copy()
    colour[ys, xs] = np.where(trusted[:, None], np.where(value[:, None] > 0.9, pixel, front), unmixed)
    return alpha, colour


def fill_harmonic_mask(work: np.ndarray, mask: np.ndarray) -> None:
    ys, xs = np.nonzero(mask)
    index = -np.ones(mask.shape, np.int64)
    index[ys, xs] = np.arange(len(ys))
    rows, cols = [np.arange(len(ys))], [np.arange(len(ys))]
    data = [np.full(len(ys), 4.0)]
    rhs = np.zeros((len(ys), 3))
    for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
        ny, nx = ys + dy, xs + dx
        neighbour = index[ny, nx]
        inside = neighbour >= 0
        rows.append(np.nonzero(inside)[0])
        cols.append(neighbour[inside])
        data.append(np.full(int(inside.sum()), -1.0))
        rhs[~inside] += work[ny[~inside], nx[~inside]]
    system = sparse.csc_matrix((np.concatenate(data), (np.concatenate(rows), np.concatenate(cols))),
                               shape=(len(ys), len(ys)))
    work[ys, xs] = splu(system).solve(rhs)


def decontaminate(rgb: np.ndarray, alpha: np.ndarray) -> np.ndarray:
    """Pixels parciais da borda recebem a cor do pixel opaco mais próximo, sem o fundo da prancha."""
    opaque = alpha >= 0.995
    if not opaque.any():
        return rgb
    distance, (iy, ix) = ndimage.distance_transform_edt(~opaque, return_indices=True)
    near = (alpha > 0) & ~opaque & (distance <= 2.3)
    out = rgb.copy()
    out[near] = rgb[iy[near], ix[near]]
    return out


def refine_edge(work: np.ndarray, alpha: np.ndarray, limit: np.ndarray, holes: np.ndarray | None = None,
                reach: int = 3) -> np.ndarray:
    """Onde o fundo vizinho é liso e bem mais claro que o traço, decide a borda pela cor.

    Some a franja clara que o contorno ajustado deixa passar e devolve o pedaço de traço que ele cortou,
    nunca além do traçado feito à mão (`limit`), para não levar folhagem escura do cenário junto. Só mexe
    numa faixa estreita em volta do contorno; sobre fundo escuro ou desenhado, o alfa fica como veio.
    """
    def disk(radius):
        return cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * radius + 1, 2 * radius + 1))

    solid = (alpha > 0.5).astype(np.uint8)
    inner = cv2.erode(solid, disk(reach)) > 0
    outer = cv2.dilate(solid, disk(reach))
    light = lum(work).astype(np.float32)
    mean = cv2.blur(light, (5, 5))
    spread = np.sqrt(np.maximum(cv2.blur(light * light, (5, 5)) - mean * mean, 0))
    holes = np.zeros(alpha.shape, bool) if holes is None else holes
    clean = (((cv2.dilate(outer, disk(5)) > 0) & (outer == 0)) | holes) & (spread < 9)
    if not clean.any():
        return alpha
    distance, (iy, ix) = ndimage.distance_transform_edt(~clean, return_indices=True)
    back = work[iy, ix]
    front = cv2.erode(work, disk(5))            # a cor mais escura ao lado: o traço
    vector = front - back
    norm = np.sum(vector * vector, axis=2)
    position = np.clip(np.sum((work - back) * vector, axis=2) / np.maximum(norm, 1.0), 0, 1)
    usable = ((outer > 0) & ~inner & (distance <= 2 * reach + 6) & (norm > 60.0 ** 2)
              & (lum(back) > lum(front) + 45))
    pale = usable & (position < 0.5)
    outside = (outer == 0) | holes             # vãos declarados também são fundo
    labels, _ = ndimage.label(pale | outside)
    connected = pale & np.isin(labels, np.unique(labels[outside]))
    soft = usable & (cv2.dilate(connected.astype(np.uint8), np.ones((3, 3), np.uint8)) > 0)
    out = alpha.copy()
    out[usable & ~soft] = 1.0                   # atrás do traço: é peça
    out[soft] = np.clip((position[soft] - 0.2) / 0.65, 0, 1)
    out = np.minimum(out, np.maximum(alpha, limit))
    out[holes] = 0.0
    # Pixel da própria cor do fundo, ligado ao lado de fora, sai mesmo sem traço escuro por perto.
    band = (outer > 0) & ~inner & (distance <= 2 * reach + 6)
    same = band & (np.abs(work - back).sum(axis=2) < 18) & (lum(back) > 200)
    labels, _ = ndimage.label(same | outside)
    out[same & np.isin(labels, np.unique(labels[outside]))] = 0.0
    labels, count = ndimage.label(out > 0.1, structure=np.ones((3, 3)))
    if count > 1:   # riscos soltos do fundo claro, separados da peça por um vão transparente
        sizes = np.bincount(labels.ravel())[1:]
        out[np.isin(labels, np.nonzero(sizes < 0.02 * sizes.max())[0] + 1)] = 0.0
    return out


def body_matte(light: np.ndarray, roi4: np.ndarray, piece: Peca) -> np.ndarray:
    """Alfa de um ícone claro sobre botão colorido: o miolo claro, engordado até o traço, com borda lisa.

    Usado quando a sombra do botão em volta faz a separação por cor sair serrilhada.
    """
    h, w = light.shape
    large = cv2.resize(light.astype(np.float32), (w * SS, h * SS), interpolation=cv2.INTER_CUBIC)
    body = (large > piece.limiar) & (roi4 > 0)
    labels, count = ndimage.label(body)
    if not count:
        raise SystemExit(f"{piece.nome}: nenhum miolo claro encontrado")
    sizes = ndimage.sum_labels(body, labels, index=np.arange(1, count + 1))
    body = np.isin(labels, 1 + np.nonzero(sizes >= 0.04 * sizes.max())[0])
    if piece.contorno > 0:
        radius = int(round(piece.contorno * SS))
        disk = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * radius + 1, 2 * radius + 1))
        body = cv2.dilate(body.astype(np.uint8), disk) > 0
    if piece.tampar:
        body = ndimage.binary_fill_holes(body)
    smooth = cv2.GaussianBlur(body.astype(np.float32), (0, 0), 0.6 * SS) > 0.5
    return cv2.resize(smooth.astype(np.uint8) * 255, (w, h), interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0


def colour_matte(work: np.ndarray, origin, polygon: np.ndarray, background_bands, threshold: float) -> np.ndarray:
    """Alfa de um enfeite sobre fundo liso: o que difere da cor do fundo, dentro do polígono."""
    h, w = work.shape[:2]
    background = np.median(work[mask_of(list(background_bands), origin, (h, w)) > 0], axis=0)
    diff = np.abs(work - background).max(axis=2).astype(np.float32)
    large = cv2.resize(diff, (w * SS, h * SS), interpolation=cv2.INTER_LINEAR)
    solid = (large > threshold) & (mask_of(polygon, origin, (h, w), SS) > 0)
    # Miolos claros cercados pelo contorno (pétalas) voltam; as fendas das folhas abrem para fora e ficam vazias.
    solid = ndimage.binary_fill_holes(ndimage.binary_opening(solid, np.ones((5, 5))))
    labels, count = ndimage.label(solid)
    if count:
        sizes = ndimage.sum_labels(solid, labels, index=np.arange(1, count + 1))
        solid = np.isin(labels, 1 + np.nonzero(sizes >= 30 * SS * SS)[0])
    return cv2.resize(solid.astype(np.uint8) * 255, (w, h), interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0


def bleed(rgba: np.ndarray) -> np.ndarray:
    out = rgba.copy()
    opaque = out[:, :, 3] > 0
    distance, (iy, ix) = ndimage.distance_transform_edt(~opaque, return_indices=True)
    near = (~opaque) & (distance <= BLEED)
    out[near, :3] = out[iy[near], ix[near], :3]
    out[(~opaque) & (distance > BLEED), :3] = 0
    return out


# ─────────────────────────── Uma peça ───────────────────────────

def bounds(piece: Peca) -> tuple[float, float, float, float]:
    points = []
    for shape in piece.formas:
        points.append(P((870, 0), (1710, 190)) if isinstance(shape, str) else shape)
    for polygon, background_bands, _ in piece.cores:
        points.append(polygon)
        points.extend(background_bands)
    for fill in piece.fills:
        regions = fill["regiao"] if isinstance(fill["regiao"], list) else [fill["regiao"]]
        points.extend(regions)
        for x0, x1 in fill.get("doadores", []):
            points.append(P((x0, regions[0][:, 1].min()), (x1, regions[0][:, 1].max())))
        points.extend(fill.get("amostras", []))
        if fill["tipo"] == "espelho":
            points.extend(espelhada(r, fill["eixo"]) for r in regions)
        if fill["tipo"] == "clone":
            points.extend(r + np.array((fill["dx"], fill["dy"])) for r in regions)
    stacked = np.concatenate(points)
    return (*stacked.min(axis=0), *stacked.max(axis=0))


def build_piece(piece: Peca, board: np.ndarray) -> dict:
    bx0, by0, bx1, by1 = bounds(piece)
    height, width = board.shape[:2]
    ox, oy = max(int(bx0) - 24, 0), max(int(by0) - 24, 0)
    ex, ey = min(int(math.ceil(bx1)) + 24, width), min(int(math.ceil(by1)) + 24, height)
    original = board[oy:ey, ox:ex].astype(np.float32)
    work = original.copy()
    size = work.shape[:2]
    rng = seeded(piece.nome)
    rebuilt = np.zeros(size, bool)
    for fill in piece.fills:
        rebuilt |= FILLERS[fill["tipo"]](work, (ox, oy), fill, rng)
    work = np.clip(work, 0, 255)

    shapes = [torn_band(original, (ox, oy)) if isinstance(s, str) else s for s in piece.formas]
    if piece.matte == "icone":
        roi = mask_of(shapes, (ox, oy), size)
        alpha, rgb = matte_icon(work, roi, piece)
    elif piece.matte == "corpo":
        alpha = body_matte(lum(work), mask_of(shapes, (ox, oy), size, SS), piece)
        rgb = decontaminate(work, alpha)
    else:
        mask4 = mask_of(shapes, (ox, oy), size, SS)
        if piece.matte == "branco":
            diff = (255.0 - work).max(axis=2)
            diff4 = cv2.resize(diff, None, fx=SS, fy=SS, interpolation=cv2.INTER_LINEAR)
            solid = (diff4 > piece.limiar) & (mask4 > 0)
            solid = ndimage.binary_fill_holes(solid)
            labels, count = ndimage.label(solid)
            sizes = ndimage.sum_labels(solid, labels, index=np.arange(1, count + 1))
            mask4 = np.where(labels == 1 + int(np.argmax(sizes)), 255, 0).astype(np.uint8)
        holes4 = mask_of(piece.furos, (ox, oy), size, SS) if piece.furos else None
        if piece.direto:
            alpha = cv2.resize(mask4, (size[1], size[0]), interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0
        else:
            alpha = silhouette(lum(work), mask4, piece.snap, holes4)
        for polygon, background_bands, threshold in piece.cores:
            alpha = np.maximum(alpha, colour_matte(work, (ox, oy), polygon, background_bands, threshold))
        if piece.limpar:
            holes = None
            if piece.furos:
                holes = cv2.erode(mask_of(piece.furos, (ox, oy), size), np.ones((3, 3), np.uint8)) > 0
            limit = cv2.resize(mask4, (size[1], size[0]), interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0
            refined = refine_edge(work, alpha, limit, holes)
            if piece.manter:
                keep = mask_of(piece.manter, (ox, oy), size) > 0
                refined[keep] = alpha[keep]
            alpha = refined
        rgb = decontaminate(work, alpha)

    alpha8 = np.clip(np.round(alpha * 255), 0, 255).astype(np.uint8)
    rgba = np.dstack([np.clip(np.round(rgb), 0, 255).astype(np.uint8), alpha8])
    ys, xs = np.nonzero(alpha8)
    if not len(ys):
        raise SystemExit(f"{piece.nome}: recorte vazio")
    left, top, right, bottom = piece.margem
    px0, py0 = int(xs.min()) - left, int(ys.min()) - top
    px1, py1 = int(xs.max()) + 1 + right, int(ys.max()) + 1 + bottom
    canvas = np.zeros((py1 - py0, px1 - px0, 4), np.uint8)
    sx0, sy0 = max(px0, 0), max(py0, 0)
    sx1, sy1 = min(px1, size[1]), min(py1, size[0])
    canvas[sy0 - py0:sy1 - py0, sx0 - px0:sx1 - px0] = rgba[sy0:sy1, sx0:sx1]
    offset = (ox + px0, oy + py0)
    w, h = px1 - px0, py1 - py0

    # Conferência: onde nada foi reconstruído, a peça sobre a prancha tem de devolver a prancha.
    a = (rgba[:, :, 3:] / 255.0)
    composite = rgba[:, :, :3] * a + original * (1 - a)
    visible = (rgba[:, :, 3] > 0) & ~rebuilt
    differs = (np.abs(composite - original).max(axis=2) > 8) & visible

    cut = None
    if piece.fatias is not None:
        xa, ya, xb, yb = piece.fatias
        cut = {
            "left": 0 if xa is None else int(round(xa - offset[0])),
            "top": 0 if ya is None else int(round(ya - offset[1])),
            "right": 0 if xb is None else int(round(offset[0] + w - xb)),
            "bottom": 0 if yb is None else int(round(offset[1] + h - yb)),
        }
        if min(cut.values()) < 0 or cut["left"] + cut["right"] >= w or cut["top"] + cut["bottom"] >= h:
            raise SystemExit(f"{piece.nome}: margens 9-slice inválidas {cut} para {w}x{h}")

    opaque = rgba[:, :, 3] > 0
    raw_box = (max(offset[0] - RAW_MARGIN, 0), max(offset[1] - RAW_MARGIN, 0),
               min(offset[0] + w + RAW_MARGIN, width), min(offset[1] + h + RAW_MARGIN, height))
    return {
        "image": bleed(canvas),
        "offset": [int(offset[0]), int(offset[1])],
        "size": [int(w), int(h)],
        "slice": cut,
        "raw_box": raw_box,
        "rebuilt_pct": round(100.0 * float((rebuilt & opaque).sum()) / max(int(opaque.sum()), 1), 1),
        "compared": int(visible.sum()),
        "different": int(differs.sum()),
    }


def slice_json(cut: dict, size, board_width: int) -> dict:
    scale = VIRTUAL_WIDTH / board_width
    w, h = size

    def logical(value):
        return 0 if value == 0 else max(1, int(round(value * scale)))

    return {
        "schema_version": 1,
        "left": cut["left"],
        "top": cut["top"],
        "right": cut["right"],
        "bottom": cut["bottom"],
        "logical_width": int(round(w * scale)),
        "logical_height": int(round(h * scale)),
        "logical_left": logical(cut["left"]),
        "logical_top": logical(cut["top"]),
        "logical_right": logical(cut["right"]),
        "logical_bottom": logical(cut["bottom"]),
    }


# ─────────────────────────── Projetos do Krita e folha de contato ───────────────────────────

def png_bytes(image: Image.Image, **options) -> bytes:
    buffer = io.BytesIO()
    image.save(buffer, format="PNG", **options)
    return buffer.getvalue()


def zip_entry(name: str, method: int) -> zipfile.ZipInfo:
    """Entrada com data e permissões fixas: o .ora sai idêntico a cada execução."""
    info = zipfile.ZipInfo(name, date_time=(1980, 1, 1, 0, 0, 0))
    info.compress_type, info.create_system, info.external_attr = method, 3, 0o644 << 16
    return info


def paste_clipped(canvas: Image.Image, piece: Image.Image, x: int, y: int) -> None:
    left, top = max(-x, 0), max(-y, 0)
    right, bottom = min(piece.width, canvas.width - x), min(piece.height, canvas.height - y)
    if right > left and bottom > top:
        canvas.alpha_composite(piece.crop((left, top, right, bottom)), (x + left, y + top))


def write_ora(target: io.BytesIO, size, groups) -> None:
    """OpenRaster: grupos e camadas vão do topo para o fundo; cada camada é (nome, imagem, x, y)."""
    image = ET.Element("image", {"version": "0.0.3", "w": str(size[0]), "h": str(size[1])})
    root = ET.SubElement(image, "stack")
    entries, shown = [], []
    for group, layers in groups:
        node = ET.SubElement(root, "stack", {"name": group, "opacity": "1.0", "visibility": "visible"})
        for name, layer, x, y in layers:
            source = f"data/layer{len(entries):03d}.png"
            entries.append((source, png_bytes(layer)))
            ET.SubElement(node, "layer", {"name": name, "src": source, "x": str(x), "y": str(y), "opacity": "1.0",
                                          "visibility": "visible", "composite-op": "svg:src-over"})
            shown.append((layer, x, y))
    merged = Image.new("RGBA", size, (0, 0, 0, 0))
    for layer, x, y in reversed(shown):
        paste_clipped(merged, layer.convert("RGBA"), x, y)
    thumbnail = merged.copy()
    thumbnail.thumbnail((256, 256), Image.LANCZOS)
    xml = b'<?xml version="1.0" encoding="UTF-8"?>\n' + ET.tostring(image, encoding="utf-8")
    with zipfile.ZipFile(target, "w") as archive:
        archive.writestr(zip_entry("mimetype", zipfile.ZIP_STORED), b"image/openraster")
        archive.writestr(zip_entry("stack.xml", zipfile.ZIP_DEFLATED), xml)
        for name, data in [("mergedimage.png", png_bytes(merged)),
                           ("Thumbnails/thumbnail.png", png_bytes(thumbnail))] + entries:
            archive.writestr(zip_entry(name, zipfile.ZIP_DEFLATED), data)


def check_ora(source: io.BytesIO, label: str) -> int:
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


def add_projects(out: "Output", records: list[dict], images: dict[str, Image.Image],
                 boards: dict[str, np.ndarray]) -> None:
    for key in BOARDS:
        mine = [r for r in records if r["source_board"] == BOARDS[key][0]]
        groups = []
        for label, group in (("icones", "icones"), ("botoes", "botoes"), ("molduras", "molduras")):
            members = sorted((r for r in mine if r["group"] == group),
                             key=lambda r: (r["size"][0] * r["size"][1], r["file"]))
            groups.append((label, [(r["file"][:-4], images[r["file"]], *r["offset"]) for r in members]))
        board = Image.fromarray(boards[key]).convert("RGBA")
        groups.append(("referencia", [("prancha_original", board, 0, 0)]))
        buffer = io.BytesIO()
        write_ora(buffer, board.size, groups)
        name = f"lote4_{key}.ora"
        print(f"{name}: {check_ora(buffer, name)} camadas, estrutura conferida")
        out.add(GUIDES_DIR / name, buffer.getvalue())


def checker(size) -> Image.Image:
    image = Image.new("RGB", size, (214, 218, 226))
    brush = ImageDraw.Draw(image)
    for y in range(0, size[1], 16):
        for x in range((y // 16 % 2) * 16, size[0], 32):
            brush.rectangle([x, y, x + 15, y + 15], fill=(180, 186, 196))
    return image


def label_font(size: int) -> tuple[ImageFont.ImageFont, bool]:
    """Fonte com acentos, achada pelo nome; sem nenhuma, a padrão do Pillow (rótulos sem acentos)."""
    for name in ("arial.ttf", "DejaVuSans.ttf", "LiberationSans-Regular.ttf"):
        try:
            return ImageFont.truetype(name, size), True
        except OSError:
            continue
    return ImageFont.load_default(size=size), False


def wrapped(draw: ImageDraw.ImageDraw, text: str, font, width: int) -> list[str]:
    """Quebra um rótulo longo depois de espaço, vírgula ou sublinhado, para não invadir a célula vizinha."""
    lines, current = [], ""
    for token in re.split(r"(?<=[ ,_])", text):
        if current and draw.textlength(current + token, font=font) > width:
            lines.append(current.rstrip())
            current = token
        else:
            current += token
    return lines + [current.rstrip()]


def contact_sheet(records: list[dict], images: dict[str, Image.Image]) -> bytes:
    """Todas as peças em miniatura: nome, tamanho em pixels e situação (ok, retocar, criar)."""
    columns, cell_w, cell_h, header = 6, 400, 300, 90
    ordered = sorted(records, key=lambda r: (r["folder"], r["file"]))
    total = len(ordered) + len(MISSING)
    rows = (total + columns - 1) // columns
    sheet = Image.new("RGB", (columns * cell_w, header + rows * cell_h), (30, 34, 44))
    draw = ImageDraw.Draw(sheet)
    (big, accents), (small, _) = label_font(30), label_font(16)

    def plain(text: str) -> str:
        if accents:
            return text
        return unicodedata.normalize("NFD", text).encode("ascii", "ignore").decode("ascii")

    draw.text((16, 12), plain("Lote 4 - casca do app: folha de contato"), font=big, fill=(250, 232, 178))
    for index, (status, color) in enumerate(STATUS_COLORS.items()):
        draw.text((16 + index * 150, 56), status.upper(), font=small, fill=color)
    tile_bg = checker((cell_w - 16, cell_h - 62))
    for index in range(total):
        ox, oy = index % columns * cell_w + 8, header + index // columns * cell_h + 6
        if index < len(ordered):
            record = ordered[index]
            piece = images[record["file"]].copy()
            size = f"{piece.width}x{piece.height} px"
            if [piece.width, piece.height] != record["size"]:
                size += " (tamanho mudou)"
            piece.thumbnail((tile_bg.width - 8, tile_bg.height - 8), Image.LANCZOS)
            tile = tile_bg.convert("RGBA")
            tile.alpha_composite(piece, ((tile.width - piece.width) // 2, (tile.height - piece.height) // 2))
            sheet.paste(tile.convert("RGB"), (ox, oy))
            status, label = record["status"], record["file"][:-4]
            detail = f"{size}  {status.upper()}"
        else:
            status = "criar"
            names, note = MISSING[index - len(ordered)]
            label, detail = f"grupo a criar {index - len(ordered) + 1}", "CRIAR (ver o guia)"
            draw.rectangle([ox, oy, ox + tile_bg.width, oy + tile_bg.height], fill=(54, 40, 46))
            lines = wrapped(draw, names, small, tile_bg.width - 24) + [""] + wrapped(draw, note, small,
                                                                                     tile_bg.width - 24)
            top = oy + (tile_bg.height - 22 * len(lines)) // 2
            for number, line in enumerate(lines):
                draw.text((ox + 12, top + 22 * number), plain(line), font=small, fill=(236, 240, 250))
        draw.rectangle([ox, oy, ox + tile_bg.width, oy + tile_bg.height], outline=STATUS_COLORS[status], width=3)
        draw.text((ox + 2, oy + tile_bg.height + 6), plain(label), font=small, fill=(236, 240, 250))
        draw.text((ox + 2, oy + tile_bg.height + 28), plain(detail), font=small, fill=STATUS_COLORS[status])
    return png_bytes(sheet, optimize=True)


# ─────────────────────────── Guia ───────────────────────────

def guide_text(records: list[dict]) -> str:
    count = {s: sum(1 for r in records if r["status"] == s) for s in ("ok", "retocar")}
    lines = [
        "# Lote 4 - casca do app: molduras e botões sem texto",
        "",
        f"Atualizado em {UPDATED_ON}. Gerado por `tools/art_pipeline/extract_lote4_ui_shell.py` a partir de cinco "
        "telas em `docs/toons/` (as telas não são alteradas).",
        "",
        f"**Situação:** {count['ok']} peças prontas, {count['retocar']} para retocar, {len(MISSING)} grupos a criar "
        "(veja o fim do guia).",
        "",
        "## 1. Onde está cada coisa",
        "",
        "| Pasta ou arquivo | O que tem | Pode editar? |",
        "| --- | --- | --- |",
        f"| `{FRAMES_FOLDER}/` | molduras 9-slice, cada uma com o seu `.9slice.json` | sim |",
        f"| `{BUTTONS_FOLDER}/` | botões, abas, interruptores, pílulas e ícones | sim |",
        f"| `{RAW_FOLDER}/` | o mesmo trecho da tela, ainda com texto, para comparar | não (é refeito) |",
        "| `00_GUIAS_E_PROJETOS_KRITA/lote4_<tela>.ora` | cada tela com as peças no lugar certo, para conferir | "
        "só para ver |",
        "| `00_GUIAS_E_PROJETOS_KRITA/folha_de_contato.png` | todas as peças de uma vez, com a situação | não |",
        "| `00_GUIAS_E_PROJETOS_KRITA/lote4_ui_pieces.json` | origem, caixa, margens e situação de cada peça | não |",
        "",
        "## 2. Como abrir e salvar",
        "",
        "1. Antes de mexer, faça uma cópia da pasta do lote em outro lugar.",
        "2. Abra o **PNG da peça** no Krita (não o `.ora`).",
        "3. Retoque e salve por cima, com o mesmo nome, mantendo a transparência.",
        "4. Não mude o tamanho da tela da imagem: a posição no `.ora` e as margens do 9-slice contam com ele.",
        "5. Arquivos `.kra` de trabalho ficam fora destas pastas.",
        "",
        "## 3. Como conferir o encaixe",
        "",
        "Abra o `lote4_<tela>.ora`: o grupo `referencia` é a tela original; desligue-o para ver só os recortes. "
        "Depois de salvar um PNG retocado, remonte os `.ora` e a folha de contato:",
        "",
        "```powershell",
        "python -B tools/art_pipeline/extract_lote4_ui_shell.py --so-projetos",
        "```",
        "",
        "**Seu trabalho fica protegido.** Se algum PNG ou `.9slice.json` das pastas 01 e 02 tiver sido mudado à mão, "
        "a geração completa para sem alterar nada. Com `--forcar` ela recria tudo, mas antes copia o que era seu "
        f"para `{RESERVE_FOLDER}/<data_hora>/`. Não apague `lote4_hashes_gerados.json`; a reserva não é limpa "
        "sozinha.",
        "",
        "## 4. As margens 9-slice",
        "",
        "Cada `.9slice.json` traz `left`, `top`, `right` e `bottom` em pixels do PNG (e os equivalentes "
        "`logical_*` na resolução de 1280x720). Cantos, cordas, folhas e enfeites ficam dentro das margens; só o "
        "miolo estica. Se você aumentar um enfeite, aumente a margem junto.",
        "",
        "## 5. Parece erro, mas é de propósito",
        "",
        "- O miolo dos painéis e cartões é mais liso que na tela: o texto saiu e o papel foi refeito para esticar "
        "sem borrões.",
        "- Em botões, abas e pílulas, os riscos da madeira ficam só nas pontas: o meio saiu liso, sem os veios que "
        "passariam por baixo do texto.",
        "- `ui_frame_topbar_parchment` é uma tira curta: ela repete na largura da tela.",
        "- `ui_frame_row_option__*`, `ui_tab_wood__idle`, `ui_frame_tabbar_wood` e `ui_pill_counter_slot` têm uma "
        "ponta espelhada, porque na tela ela ficava escondida atrás de outra peça.",
        "- A sombra suave que as telas desenham em volta das peças não vai no recorte (o jogo desenha a sua).",
        "",
        "## 6. Peças",
        "",
        "| Peça | Pasta | Tela | Situação | Observação |",
        "| --- | --- | --- | --- | --- |",
    ]
    titles = {name: title for name, title in (BOARDS[k] for k in BOARDS)}
    for record in sorted(records, key=lambda r: (r["folder"], r["file"])):
        folder = "01" if record["folder"] == FRAMES_FOLDER else "02"
        lines.append(f"| `{record['file']}` | {folder} | {titles[record['source_board']]} | {record['status']} | "
                     f"{record['needs_retouch'] or record['note'] or '-'} |")
    lines += ["", "## 7. O que falta criar", "", "| Arquivos | Motivo |", "| --- | --- |"]
    lines += [f"| `{name}.png` | {note} |" for name, note in MISSING]
    lines += [
        "",
        "Também não entram neste lote (não são casca de interface): o baú e os raios, o tucano da aba de "
        "leitura, a figurinha da onça e os personagens.",
        "",
    ]
    return "\n".join(lines)


# ─────────────────────────── Proteção do trabalho do usuário ───────────────────────────

def digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def is_piece(name: str) -> bool:
    return name.split("/")[0] in PIECE_FOLDERS


def load_hashes() -> dict[str, str]:
    """Manifesto: digest do que o extrator gravou. Sem ele, nada do que já existe é conhecido."""
    if not HASHES_PATH.exists():
        return {}
    try:
        return dict(json.loads(HASHES_PATH.read_text(encoding="utf-8")))
    except (TypeError, ValueError):
        raise SystemExit(f"{HASHES_PATH.name} está ilegível; nada foi alterado. Renomeie-o e rode de novo (todo "
                         "arquivo que já existe passa a contar como seu).")


def hand_edited(targets: set[str]) -> list[str]:
    """PNGs e .9slice.json de 01/02 que a geração não pode sobrescrever: mudaram desde que foram gravados, ou já
    existem com o nome de uma peça e não estão no manifesto."""
    saved = load_hashes()
    return sorted(name for name in targets | set(filter(is_piece, saved))
                  if (LOTE_DIR / name).exists() and saved.get(name) != digest((LOTE_DIR / name).read_bytes()))


def refused(targets: set[str]) -> bool:
    """Lista o que a geração apagaria; True quando é para parar sem alterar nada."""
    edited = hand_edited(targets)
    if edited:
        print("Há arquivos de peça retocados à mão (ou fora do manifesto); nada foi alterado:\n  "
              + "\n  ".join(edited))
        print("Use extract_lote4_ui_shell.py --so-projetos para remontar os .ora com o retoque, ou --forcar para "
              f"recriar (o que é seu fica guardado em {RESERVE_FOLDER}).")
    return bool(edited)


class Output:
    """Tudo o que o extrator grava passa por aqui.

    Os arquivos são preparados em memória (`add`) e gravados juntos (`commit`). Um destino que já existe e não está
    no manifesto, ou que mudou desde a gravação, é trabalho do usuário: peça só é sobrescrita com `forcar`, e nada
    nessas condições é sobrescrito sem antes ir para a reserva. O manifesto só recebe o que foi gravado aqui.
    """

    def __init__(self, forcar: bool = False) -> None:
        self.forcar = forcar
        self.files: dict[str, bytes] = {}
        self.reserve: Path | None = None

    def add(self, path: Path, data: bytes) -> None:
        self.files[path.relative_to(LOTE_DIR).as_posix()] = data

    def add_png(self, path: Path, image: Image.Image) -> None:
        self.add(path, png_bytes(image, optimize=True))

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
                except BaseException:  # interrompido: o que ficou, inteiro ou pela metade, é do script
                    written = path.read_bytes() if path.exists() else None
                    if written is not None and data.startswith(written):
                        saved[name] = digest(written)
                    raise
        finally:
            HASHES_PATH.parent.mkdir(parents=True, exist_ok=True)
            HASHES_PATH.write_text(json.dumps(dict(sorted(saved.items())), indent=2) + "\n", encoding="utf-8",
                                   newline="\n")
            if kept:
                print(f"AVISO: o que era seu foi guardado em {self.reserve.relative_to(REPO_ROOT).as_posix()} antes "
                      "de regravar:\n  " + "\n  ".join(kept))
            if skipped:
                print("ATENÇÃO: mudados por você, ficaram como estão:\n  " + "\n  ".join(skipped))
        self.files.clear()
        return skipped


# ─────────────────────────── Principal ───────────────────────────

def rebuild_projects(out: Output) -> int:
    if not INDEX_PATH.exists():
        raise SystemExit(f"{INDEX_PATH.name} não existe; rode a geração completa primeiro.")
    records = json.loads(INDEX_PATH.read_text(encoding="utf-8"))["pieces"]
    missing = [r["file"] for r in records if not (LOTE_DIR / r["folder"] / r["file"]).exists()]
    if missing:
        raise SystemExit("Peças ausentes (nada foi alterado): " + ", ".join(missing))
    images = {r["file"]: Image.open(LOTE_DIR / r["folder"] / r["file"]).convert("RGBA") for r in records}
    add_projects(out, records, images, load_boards())
    out.add(GUIDES_DIR / "folha_de_contato.png", contact_sheet(records, images))
    out.commit()
    print(f"folha_de_contato.png e {len(BOARDS)} projetos .ora remontados com os PNGs atuais.")
    return 0


def main(argv: list[str] | None = None) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description="Lote 4: molduras 9-slice e botões sem texto.")
    parser.add_argument("--so-projetos", action="store_true",
                        help="só remonta os .ora e a folha de contato com os PNGs atuais (depois do retoque)")
    parser.add_argument("--forcar", action="store_true",
                        help=f"recria tudo mesmo que haja retoque (o que era seu vai antes para {RESERVE_FOLDER})")
    args = parser.parse_args(argv)
    load_hashes()
    out = Output(args.forcar)
    if args.so_projetos:
        return rebuild_projects(out)

    pieces = all_pieces()
    targets = {piece_target(p) for p in pieces}
    targets |= {f"{p.pasta}/{p.nome}.9slice.json" for p in pieces if p.fatias is not None}
    if not args.forcar and refused(targets):
        return 1
    boards = load_boards()
    records, images = [], {}
    compared = different = 0
    for z, piece in enumerate(pieces):
        board = boards[piece.prancha]
        result = build_piece(piece, board)
        file_name = f"{piece.nome}.png"
        image = Image.fromarray(result["image"], "RGBA")
        images[file_name] = image
        out.add_png(LOTE_DIR / piece.pasta / file_name, image)
        out.add_png(LOTE_DIR / RAW_FOLDER / f"{piece.nome}__raw_crop.png",
                    Image.fromarray(board).crop(result["raw_box"]))
        ox, oy = result["offset"]
        w, h = result["size"]
        record = {
            "file": file_name,
            "folder": piece.pasta,
            "group": piece.grupo,
            "source_board": BOARDS[piece.prancha][0],
            "box": [ox, oy, ox + w, oy + h],
            "offset": result["offset"],
            "size": result["size"],
            "slice": result["slice"],
            "z": {"molduras": 10, "botoes": 20, "icones": 30}[piece.grupo],
            "rebuilt_pct": result["rebuilt_pct"],
            "note": piece.nota if piece.status == "ok" else "",
            "needs_retouch": piece.nota if piece.status == "retocar" else "",
            "status": piece.status,
        }
        records.append(record)
        if result["slice"] is not None:
            out.add_json(LOTE_DIR / piece.pasta / f"{piece.nome}.9slice.json",
                         slice_json(result["slice"], result["size"], board.shape[1]))
        compared += result["compared"]
        different += result["different"]
        share = 100.0 * result["different"] / max(result["compared"], 1)
        print(f"{file_name:38s} {w:5d}x{h:<4d} offset=({ox},{oy}) refeito={result['rebuilt_pct']:5.1f}% "
              f"difere={share:.2f}%")

    overall = 100.0 * different / max(compared, 1)
    out.add_json(INDEX_PATH, {
        "schema_version": 1,
        "lote": "lote4_ui_shell",
        "virtual_width": VIRTUAL_WIDTH,
        "boards": {BOARDS[k][0]: {"width": boards[k].shape[1], "height": boards[k].shape[0]} for k in BOARDS},
        "recomposition_diff_pct": round(overall, 3),
        "pieces": records,
        "criar": [{"file": name, "status": "criar", "note": note} for name, note in MISSING],
    })
    add_projects(out, records, images, boards)
    out.add(GUIDES_DIR / "folha_de_contato.png", contact_sheet(records, images))
    out.add(GUIDE_PATH, guide_text(records).encode("utf-8"))
    if not args.forcar and refused(targets):   # algo pode ter sido salvo durante a geração
        return 1
    skipped = out.commit()
    status = {s: sum(1 for r in records if r["status"] == s) for s in ("ok", "retocar")}
    print(f"{len(records)} peças ({status['ok']} ok, {status['retocar']} retocar, {len(MISSING)} grupos a criar). "
          f"Fora do que foi reconstruído, {overall:.3f}% dos pixels diferem da prancha em mais de 8 níveis.")
    print(f"Saída: {LOTE_DIR.relative_to(REPO_ROOT).as_posix()}")
    return 1 if skipped else 0


if __name__ == "__main__":
    sys.exit(main())
