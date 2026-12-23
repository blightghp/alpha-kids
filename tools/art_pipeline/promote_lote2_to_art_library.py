#!/usr/bin/env python3
"""
WBS 0.5.1 — Promoção da arte retocada do LOTE 2 (Splash da Ilha 1, Praia) para a Biblioteca ISO (/assets/art/),
job do atlas `splash_ilha1`, exportações multi-escala (0.5x, 1x, 1.5x, 2x) e registro de proveniência.

Entrada (somente leitura; nada em _inbox_raw é alterado):
  - assets/art/_inbox_raw/lote2_krita_review/01_wallpaper_ilha1_camadas_parallax/ref_mini_camada_{1..4}_*.png
  - assets/art/_inbox_raw/lote2_krita_review/02_wallpaper_ilha1_props_animaveis/ (farol, veleiros, caranguejo, notas)

Saídas:
  1. Masters 2x em assets/art/environments/wallpapers_parallax/env_isl01_*.png e assets/art/vfx/vfx_floating_notes_beam.png
  2. art/jobs/splash_ilha1.job.json
  3. art/export_splash_ilha1/<s>x/<id>@<s>x.png (reamostragem em alfa pré-multiplicado, RGB = 0 onde A = 0, sem bleed:
     o AlphaKids.AtlasPacker faz o bleed de 4 px)
  4. art/manifest/lote2_provenance.json (sha256 e presença de manifesto C2PA/JUMBF de cada fonte retocada)

As peças do rig da Lalá (pastas 03 e 04) NÃO são processadas aqui (ver build_lala_rig.py); entram só na proveniência.

Uso: python tools/art_pipeline/promote_lote2_to_art_library.py [--review DIR] [--scales 0.5,1,1.5,2] [--dry-run]
Saída: 0 = concluído; 2 = argumento inválido ou fonte ausente / com dimensões inesperadas (nada é gravado).
"""
from __future__ import annotations

import argparse
import hashlib
import io
import json
import math
import sys
from pathlib import Path

import cv2
import numpy as np
from PIL import Image
from scipy import ndimage

REPO_ROOT = Path(__file__).resolve().parents[2]
ART_ROOT = REPO_ROOT / "assets" / "art"
REVIEW_ROOT = ART_ROOT / "_inbox_raw" / "lote2_krita_review"
WALLPAPER_DIR = ART_ROOT / "environments" / "wallpapers_parallax"
VFX_DIR = ART_ROOT / "vfx"
EXPORTS_DIR = REPO_ROOT / "art" / "export_splash_ilha1"
JOB_PATH = REPO_ROOT / "art" / "jobs" / "splash_ilha1.job.json"
PROVENANCE_PATH = REPO_ROOT / "art" / "manifest" / "lote2_provenance.json"

ATLAS_CONTEXT = "splash_ilha1"
SCALE_NAMES = {0.5: "0.5", 1.0: "1", 1.5: "1.5", 2.0: "2"}
MASTER_SCALE = 2  # master da biblioteca = 2x lógico; nenhuma exportação amplia o master

LAYERS_SUBDIR = "01_wallpaper_ilha1_camadas_parallax"
PROPS_SUBDIR = "02_wallpaper_ilha1_props_animaveis"
RIG_SUBDIR = "03_lala_rig_pecas_modulares"
HEADS_SUBDIR = "04_lala_expressoes_e_bicos"

CANVAS_HEIGHT = 1460  # as camadas são alinhadas num canvas 2816x1460 (a camada 4 tem 1464 linhas)

# Fontes processadas: chave -> (caminho na pasta de revisão, (largura, altura) exigidas, sha256 usado na calibração).
# Os retângulos de limpeza e de recorte dependem dos pixels atuais: dimensão diferente é erro; sha diferente, aviso.
SOURCES: dict[str, tuple[str, tuple[int, int], str]] = {
    "c1": (f"{LAYERS_SUBDIR}/ref_mini_camada_1_fundo.png", (2816, 1460),
           "72cb8bf1d421a1a195c41063ef9f7af549c0044fa0f39d4b97a9ea6c16f354a1"),
    "c2": (f"{LAYERS_SUBDIR}/ref_mini_camada_2_meio_fundo.png", (2816, 1460),
           "6ea684d55cdd60718e1d8d0626b5a7ecc6e0adcf4379d49b68ca3af4c8940505"),
    "c3": (f"{LAYERS_SUBDIR}/ref_mini_camada_3_plano_medio.png", (2816, 1460),
           "c57b6477b7ffb371f7d6c1a59fd30665dab73d37155c528a101142797d46fae4"),
    "c4": (f"{LAYERS_SUBDIR}/ref_mini_camada_4_primeiro_plano.png", (2816, 1464),
           "97ef1c1149ff53d58fdd1d885103097196c5f328236901fd7c417204c73b79d8"),
    "env_isl01_lighthouse_beam_cone": (f"{PROPS_SUBDIR}/env_isl01_lighthouse_beam_cone.png", (3140, 1216),
                                       "aeed9ee685ad075c4b24797b6870c049fe6166a6bfc82831de3866ec04a50763"),
    "env_isl01_sailboat_far": (f"{PROPS_SUBDIR}/env_isl01_sailboat_far.png", (2048, 2048),
                               "8a90152d6f0b4386cdcf415ce638c947155b0e5758cd418dfc5041ff16ccd27a"),
    "env_isl01_sailboat_right": (f"{PROPS_SUBDIR}/env_isl01_sailboat_right.png", (1856, 2118),
                                 "453cabc8918e1d64111977d4cfd3c61e04c6bb6537ed4937c1117f295f6e4d1a"),
    "env_isl01_sailboat_main": (f"{PROPS_SUBDIR}/env_isl01_sailboat_main.png", (1792, 2188),
                                "b6da599b3848c057b2b1f56178e5b79b1093c5e9b2c572974f32692022dc0876"),
    "env_isl01_crab_idle": (f"{PROPS_SUBDIR}/env_isl01_crab_idle.png", (2204, 1792),
                            "1367736f02b13926bddc9e1f965e3bef0ad2004bbd1f3c8573d496525441a27e"),
    "vfx_floating_notes_beam": (f"{PROPS_SUBDIR}/vfx_floating_notes_beam.png", (2694, 1472),
                                "d6557b0ddf3cea3126701d60be206ba75729e0fb553861a1bc8384462cde3fb7"),
}

# Camadas de parallax: (id, fonte, recorte (x0, y0, x1, y1) no canvas limpo). Lógico = recorte / 2; pivô (0, 0).
# Na tela 1280x720 todas usam a escala 1.013699 com o canto (0, 0) do canvas em (-73.64, -10).
LAYERS: list[tuple[str, str, tuple[int, int, int, int]]] = [
    ("env_isl01_l1_sky_horizon", "c1", (0, 0, 2816, 832)),
    ("env_isl01_l2_promontory_lighthouse", "c2", (0, 152, 1152, 808)),
    ("env_isl01_l3_pier_shore", "c3", (0, 756, 2816, 1460)),
    ("env_isl01_l4_foreground_left", "c4", (0, 0, 1212, 1460)),
    ("env_isl01_l4_foreground_right", "c4", (1552, 0, 2816, 1460)),
]

# Props animáveis: (id, (largura, altura) lógicas, (pivô x, pivô y)). Recorte = bbox com alfa > 8 da própria fonte.
PROPS: list[tuple[str, tuple[int, int], tuple[float, float]]] = [
    ("env_isl01_lighthouse_beam_cone", (512, 108), (28.8, 62.6)),  # pivô = ápice do facho
    ("env_isl01_sailboat_far", (72, 82), (36.0, 76.3)),            # pivô = linha d'água
    ("env_isl01_sailboat_right", (72, 84), (36.0, 78.1)),
    ("env_isl01_sailboat_main", (120, 147), (60.0, 136.7)),
    ("env_isl01_crab_idle", (84, 64), (42.0, 58.9)),               # pivô = patas
    ("vfx_floating_notes_beam", (320, 148), (160.0, 74.0)),        # pivô = centro
]

# Fontes do rig da Lalá (processadas por build_lala_rig.py): arquivo -> ids de região do atlas `lala_rig`.
# Só alimenta a proveniência; este script não grava nenhuma peça do rig.
RIG_SOURCE_IDS: dict[str, tuple[str, ...]] = {
    f"{RIG_SUBDIR}/chr_lala_crest_tuft.png": ("chr_lala_crest_tuft",),
    f"{RIG_SUBDIR}/chr_lala_head_base.png": (
        "chr_lala_head_base_open", "chr_lala_head_base_closed", "chr_lala_eyelid_closed"),
    f"{RIG_SUBDIR}/chr_lala_legs_anklet_compass.png": ("chr_lala_legs_anklet_compass",),
    f"{RIG_SUBDIR}/chr_lala_perch_wood_sign.png": ("chr_lala_prop_perch_wood_sign",),
    f"{RIG_SUBDIR}/chr_lala_prop_compass_open.png": ("chr_lala_prop_compass_open",),
    f"{RIG_SUBDIR}/chr_lala_tail_fan.png": ("chr_lala_tail_fan",),
    f"{RIG_SUBDIR}/chr_lala_torso_belly.png": ("chr_lala_torso_belly",),
    f"{RIG_SUBDIR}/chr_lala_wing_back_open.png": ("chr_lala_wing_back_open",),
    f"{RIG_SUBDIR}/chr_lala_wing_front_folded.png": ("chr_lala_wing_front_folded",),
    f"{RIG_SUBDIR}/chr_lala_wing_front_open.png": ("chr_lala_wing_front_open",),
    f"{RIG_SUBDIR}/chr_lala_wing_point.png": ("chr_lala_wing_far_point",),
    f"{HEADS_SUBDIR}/chr_lala_head_courageous.png": ("chr_lala_head_courageous",),
    f"{HEADS_SUBDIR}/chr_lala_head_gentle_doubt.png": ("chr_lala_head_gentle_doubt",),
    f"{HEADS_SUBDIR}/chr_lala_head_incentive.png": ("chr_lala_head_incentive",),
    f"{HEADS_SUBDIR}/chr_lala_head_neutral.png": ("chr_lala_head_base_closed",),  # doador do bico fechado
    f"{HEADS_SUBDIR}/chr_lala_head_startled.png": ("chr_lala_head_startled",),
    f"{HEADS_SUBDIR}/chr_lala_head_victory.png": ("chr_lala_head_victory",),
}

# Limpeza da camada 1: a partir desta linha do canvas o céu pintado começa a virar mar.
SKY_MIRROR_Y = 776

# Brilhos sobre canvas largo (facho e notas): um véu de alfa baixo cobre o retângulo inteiro e vira uma caixa visível.
GLOW_IDS = ("env_isl01_lighthouse_beam_cone", "vfx_floating_notes_beam")
GLOW_HAZE_ALPHA = 8  # mesmo limiar do recorte
# Pauta e brilhos das notas saem cortados pela borda da própria fonte: faixa esmaecida no master, em px
# (esquerda, cima, direita, baixo).
EDGE_FADE: dict[str, tuple[int, int, int, int]] = {"vfx_floating_notes_beam": (48, 16, 24, 0)}

# Limpeza da camada 3: caixas (x0, y0, x1, y1) no canvas com os troncos sem copa (semente e limite de crescimento).
TRUNK_SEED_BOXES = [(0, 240, 420, 770), (2300, 230, 2630, 770), (2640, 490, 2816, 770)]
TRUNK_LIMIT_BOXES = [(0, 200, 420, 900), (2300, 200, 2780, 1125), (2600, 470, 2816, 940)]
TRUNK_HORIZON_Y = 766  # acima: transparente; a partir daqui: mar/vegetação reconstruídos por clonagem


# ─────────────────────────── Limpeza das camadas (parallax) ───────────────────────────

def clean_c1(a: np.ndarray) -> np.ndarray:
    """
    Camada 1 (céu): troca o mar pintado abaixo do horizonte pelo reflexo vertical do céu. No parallax vertical a camada 3
    desce até ~5 px a mais que o fundo, e o mar pintado aqui aparecia como um segundo horizonte acima do mar.
    """
    out = a.copy()
    rows = out.shape[0] - SKY_MIRROR_Y
    out[SKY_MIRROR_Y:] = a[SKY_MIRROR_Y - rows: SKY_MIRROR_Y][::-1]
    return out


def clean_c2(a: np.ndarray) -> np.ndarray:
    """Camada 2 (promontório e farol): tira os 3 barcos pintados, o mar coberto pela camada 3 e o facho pintado."""
    x = np.arange(a.shape[1])[None, :]
    al = a[:, :, 3]
    al[800:] = 0                      # coberto pelo mar opaco da camada 3 (opaco a partir da linha 796)
    al[:, 1200:] = 0                  # pontas dos três barcos pintados (viram sprites animados)
    al[780:, 1080:] = 0               # faixa lisa de mar à direita das pedras (atrás do horizonte da camada 3)
    ramp = np.clip((745 - x) / 20.0, 0, 1)
    al[:500] = (al[:500] * ramp + 0.5).astype(np.uint8)   # facho do farol pintado (vira o cone animado)
    return a


def trunk_mask(c3: np.ndarray) -> np.ndarray:
    """Máscara dos troncos sem copa da camada 3, que apareceriam duplicados sob o parallax das palmeiras da camada 4."""
    r, g, b = [c3[:, :, i].astype(int) for i in range(3)]
    a = c3[:, :, 3]
    brown = (r - b > 22) & (r < 215) & (r >= g - 4) & (a > 60)
    dark = (np.maximum(np.maximum(r, g), b) < 95) & (a > 60) & (r >= g - 6)
    seed, limit = np.zeros(a.shape, bool), np.zeros(a.shape, bool)
    for x0, y0, x1, y1 in TRUNK_SEED_BOXES:
        seed[y0:y1, x0:x1] = a[y0:y1, x0:x1] > 40
    for x0, y0, x1, y1 in TRUNK_LIMIT_BOXES:
        limit[y0:y1, x0:x1] = True
    grow = ndimage.binary_propagation(seed, mask=limit & (brown | dark | seed))
    m = ndimage.binary_fill_holes(ndimage.binary_closing(grow | seed, iterations=4))
    return ndimage.binary_dilation(m, iterations=6) & limit


def clone_rows(img: np.ndarray, mask: np.ndarray, y_from: int) -> np.ndarray:
    """Clonagem horizontal espelhada, linha a linha, dos pixels mascarados: preserva as faixas de horizonte e ondas."""
    height, width = mask.shape
    res = img.copy()
    for y in range(y_from, height):
        xs = np.where(mask[y])[0]
        if xs.size == 0:
            continue
        for run in np.split(xs, np.where(np.diff(xs) > 1)[0] + 1):
            x0, x1 = int(run[0]), int(run[-1]) + 1
            n = x1 - x0
            for i, x in enumerate(range(x0, x1)):
                left, right = x0 - 1 - i, x1 + (n - 1 - i)
                left_ok = left >= 0 and not mask[y, left]
                right_ok = right < width and not mask[y, right]
                if left_ok and (i < n / 2 or not right_ok):
                    res[y, x] = img[y, left]
                elif right_ok:
                    res[y, x] = img[y, right]
                else:
                    res[y, x] = img[y, max(0, x0 - 1) if x0 > 0 else min(width - 1, x1)]
    return res


def clean_c3(c3: np.ndarray) -> tuple[np.ndarray, int]:
    """Camada 3 (píer e praia): remove os troncos duplicados e o segundo caranguejo. Devolve (imagem, px de tronco)."""
    m = trunk_mask(c3)
    res = clone_rows(c3, m, TRUNK_HORIZON_Y)      # abaixo do horizonte: reconstrói mar e vegetação
    above = m.copy()
    above[TRUNK_HORIZON_Y:] = False
    res[above, 3] = 0                             # acima do horizonte: transparente
    crab = np.zeros(c3.shape[:2], np.uint8)
    cv2.ellipse(crab, (1866, 1368), (86, 66), 0, 0, 360, 255, -1)
    bgr = cv2.cvtColor(res[:, :, :3], cv2.COLOR_RGB2BGR)
    res[:, :, :3] = cv2.cvtColor(cv2.inpaint(bgr, crab, 9, cv2.INPAINT_TELEA), cv2.COLOR_BGR2RGB)
    return res, int(m.sum())


def clean_c4(c4: np.ndarray) -> tuple[np.ndarray, tuple[float, float]]:
    """
    Camada 4 (primeiro plano): remove o caranguejo pintado (vira sprite) e reconstrói a areia abaixo da sua borda.
    Uma máscara de cor não serve: os pixels transparentes guardam RGB cinza e deixam um borrão. Devolve também a reta
    (k, b) da borda da areia, y = k*x + b.
    """
    cols = list(range(1900, 1929)) + list(range(2150, 2196))
    pts = np.array([(x, 1230 + int(np.argmax(c4[1230:1380, x, 3] >= 128))) for x in cols])
    k, b = np.polyfit(pts[:, 0], pts[:, 1], 1)          # borda superior da areia atrás do caranguejo
    wx0, wy0, wx1, wy1 = 1880, 1180, 2200, 1400
    xw, yw = np.meshgrid(np.arange(wx0, wx1), np.arange(wy0, wy1))
    edge = k * xw + b
    win = c4[wy0:wy1, wx0:wx1]                          # visão: as escritas abaixo alteram c4
    zone = (xw >= 1935) & (xw < 2142) & (yw < edge + 2)
    good = (win[:, :, 3] >= 250) & (yw >= edge + 10) & ~zone & ~((xw >= 1928) & (xw < 2150) & (yw < 1356))
    ind = ndimage.distance_transform_edt(~good, return_distances=False, return_indices=True)
    base = np.where(((win[:, :, 3] < 250) | zone)[..., None], win[:, :, :3][tuple(ind)], win[:, :, :3]).astype(np.uint8)
    mask = (((xw >= 1928) & (xw < 2150) & (yw >= edge - 8) & (yw < 1356)) * 255).astype(np.uint8)
    fill = cv2.inpaint(base[:, :, ::-1].copy(), mask, 6, cv2.INPAINT_TELEA)[:, :, ::-1].astype(np.float32)
    px = good & (yw >= 1300)
    rgb = win[:, :, :3].astype(np.float32)
    grain = rgb[px] - cv2.GaussianBlur(rgb, (0, 0), 2)[px]
    noise = np.random.default_rng(7).normal(0, 0.35 * float(grain.std()), mask.shape)[..., None]
    fill = np.clip(fill + noise, 0, 255)
    soft = cv2.GaussianBlur(mask, (0, 0), 2).astype(np.float32)[..., None] / 255
    win[:, :, :3] = (win[:, :, :3] * (1 - soft) + fill * soft + 0.5).astype(np.uint8)
    body = (xw >= 1935) & (xw < 2142)
    aa = np.clip(yw - edge + 1.5, 0, 3) / 3
    win[:, :, 3] = np.where(body & (yw < edge + 2), (255 * aa).astype(np.uint8),
                            np.where(body & (yw < 1356), 255, win[:, :, 3]))
    win[body & (yw < edge - 1.5), 3] = 0
    return c4, (round(float(k), 4), round(float(b), 1))


# ─────────────────────────── Recorte, reamostragem e PNG ───────────────────────────

def zero_hidden_rgb(a: np.ndarray) -> np.ndarray:
    """RGB = 0 onde A = 0 (os retoques guardam cinza escondido, que só pesa no PNG e na página do atlas)."""
    out = a.copy()
    out[out[:, :, 3] == 0, :3] = 0
    return out


def premultiply_resize(rgba: np.ndarray, width: int, height: int) -> np.ndarray:
    """
    Lanczos em alfa pré-multiplicado (float), devolvido em alfa direto com RGB = 0 onde A = 0.
    Sem bleed: o AtlasPacker propaga a cor da borda (4 px) e extruda ao montar as páginas.
    """
    if (rgba.shape[1], rgba.shape[0]) == (width, height):
        return zero_hidden_rgb(rgba)
    planes = rgba.astype(np.float32)
    planes[:, :, :3] *= planes[:, :, 3:4] / 255.0
    res = np.stack(
        [np.asarray(Image.fromarray(planes[:, :, c]).resize((width, height), Image.Resampling.LANCZOS))
         for c in range(4)],
        axis=2,
    )
    alpha = np.clip(res[:, :, 3], 0.0, 255.0)
    out = np.zeros((height, width, 4), dtype=np.uint8)
    out[:, :, 3] = np.round(alpha).astype(np.uint8)
    visible = out[:, :, 3] > 0
    out[visible, :3] = np.clip(np.round(res[visible, :3] * (255.0 / alpha[visible, None])), 0, 255).astype(np.uint8)
    return out


def remove_haze(a: np.ndarray, floor: int) -> np.ndarray:
    """Desconta um piso do alfa (e reescala até 255): zera o véu dos brilhos sem degrau no restante."""
    out = a.copy()
    alpha = out[:, :, 3].astype(np.float32)
    out[:, :, 3] = np.clip((alpha - floor) * (255.0 / (255 - floor)) + 0.5, 0, 255).astype(np.uint8)
    return out


def fade_edges(a: np.ndarray, left: int, top: int, right: int, bottom: int) -> np.ndarray:
    """Esmaece o alfa (smoothstep) junto às bordas indicadas, para desenho cortado não terminar em linha reta."""
    height, width = a.shape[:2]

    def ramp(distance: np.ndarray, band: int) -> np.ndarray:
        if band <= 0:
            return np.ones(distance.shape, np.float32)
        t = np.clip((distance.astype(np.float32) + 0.5) / band, 0.0, 1.0)
        return t * t * (3.0 - 2.0 * t)

    x, y = np.arange(width), np.arange(height)
    wx = ramp(x, left) * ramp(width - 1 - x, right)
    wy = ramp(y, top) * ramp(height - 1 - y, bottom)
    out = a.copy()
    out[:, :, 3] = (out[:, :, 3] * (wy[:, None] * wx[None, :]) + 0.5).astype(np.uint8)
    return zero_hidden_rgb(out)


def crop_alpha_bbox(a: np.ndarray, threshold: int = 8) -> np.ndarray:
    """Recorta na caixa dos pixels com alfa acima do limiar (sem folga)."""
    ys, xs = np.nonzero(a[:, :, 3] > threshold)
    if xs.size == 0:
        raise ValueError("imagem sem pixels visíveis")
    return a[ys.min(): ys.max() + 1, xs.min(): xs.max() + 1]


def scaled_size(logical: int, scale: float) -> int:
    """Igual a ToonAtlasScalePolicy.ScaledSize (Math.Round com MidpointRounding.AwayFromZero)."""
    return max(1, int(math.floor(logical * scale + 0.5)))


def encode_png(a: np.ndarray, optimize: bool) -> bytes:
    buffer = io.BytesIO()
    Image.fromarray(a).save(buffer, format="PNG", optimize=optimize)
    return buffer.getvalue()


# ─────────────────────────── Fontes e proveniência ───────────────────────────

def image_format(data: bytes) -> str:
    """Formato pelo conteúdo, não pela extensão (a camada 1 é um JPEG com nome .png)."""
    if data.startswith(b"\x89PNG\r\n\x1a\n"):
        return "png"
    return "jpeg" if data.startswith(b"\xff\xd8") else "desconhecido"


def has_c2pa_manifest(data: bytes) -> bool:
    """Manifesto C2PA/JUMBF pela estrutura: chunk `caBX` (PNG) ou segmento APP11 "JP" com caixa `jumb` (JPEG)."""
    kind = image_format(data)
    if kind == "png":
        offset = 8
        while offset + 8 <= len(data):
            length = int.from_bytes(data[offset: offset + 4], "big")
            chunk = data[offset + 4: offset + 8]
            if chunk == b"caBX":
                return b"jumb" in data[offset + 8: offset + 8 + length]
            if chunk == b"IEND":
                break
            offset += 12 + length
    elif kind == "jpeg":
        offset = 2
        while offset + 4 <= len(data) and data[offset] == 0xFF:
            marker = data[offset + 1]
            if marker == 0xFF:  # byte de preenchimento
                offset += 1
                continue
            if marker in (0x01, 0xD8) or 0xD0 <= marker <= 0xD7:  # marcadores sem comprimento
                offset += 2
                continue
            if marker in (0xD9, 0xDA):  # fim da imagem ou início dos dados comprimidos
                break
            length = int.from_bytes(data[offset + 2: offset + 4], "big")
            payload = data[offset + 4: offset + 2 + length]
            if marker == 0xEB and payload.startswith(b"JP") and b"jumb" in payload:
                return True
            offset += 2 + length
    return False


def display_path(path: Path, review: Path) -> str:
    """Caminho relativo ao repositório (ou à pasta de revisão, se ela estiver fora dele): nunca absoluto."""
    resolved = path.resolve()
    if resolved.is_relative_to(REPO_ROOT):
        return resolved.relative_to(REPO_ROOT).as_posix()
    return resolved.relative_to(review.resolve()).as_posix()


def load_sources(review: Path) -> tuple[dict[str, np.ndarray], list[str], list[str]]:
    """Lê e confere as fontes processadas. Devolve (RGBA por chave, erros, avisos); com erro, nada deve ser gravado."""
    images: dict[str, np.ndarray] = {}
    errors: list[str] = []
    warnings: list[str] = []
    for key, (rel, size, calibrated_sha) in SOURCES.items():
        path = review / rel
        if not path.is_file():
            errors.append(f"{rel}: fonte ausente.")
            continue
        data = path.read_bytes()
        try:
            with Image.open(io.BytesIO(data)) as im:
                if im.size != size:
                    errors.append(f"{rel}: {im.width}x{im.height} px; esperado {size[0]}x{size[1]} "
                                  "(os retângulos de limpeza e recorte dependem dos pixels atuais).")
                    continue
                images[key] = np.array(im.convert("RGBA"))
        except (OSError, ValueError, SyntaxError) as exc:
            errors.append(f"{rel}: imagem ilegível ({exc}).")
            continue
        if hashlib.sha256(data).hexdigest() != calibrated_sha:
            warnings.append(f"{rel}: mudou desde a calibração (sha256 diferente); confira a limpeza no QA visual.")
    return images, errors, warnings


def build_provenance(review: Path) -> tuple[dict, list[str]]:
    """Uma entrada por PNG das pastas 01..04: sha256, C2PA e os ids produzidos (lista vazia = não promovido)."""
    splash_ids: dict[str, list[str]] = {}
    for drawing_id, source, _ in LAYERS:
        splash_ids.setdefault(SOURCES[source][0], []).append(drawing_id)
    for drawing_id, _, _ in PROPS:
        splash_ids.setdefault(SOURCES[drawing_id][0], []).append(drawing_id)

    entries = []
    seen: set[str] = set()
    paths = sorted(review.glob("0[1-4]_*/*.png"), key=lambda p: p.relative_to(review).as_posix())
    for path in paths:
        rel = path.relative_to(review).as_posix()
        data = path.read_bytes()
        seen.add(rel)
        produced_by, ids = None, []
        if rel in splash_ids:
            produced_by, ids = Path(__file__).name, splash_ids[rel]
        elif rel in RIG_SOURCE_IDS:
            produced_by, ids = "build_lala_rig.py", list(RIG_SOURCE_IDS[rel])
        try:
            with Image.open(io.BytesIO(data)) as im:
                width, height = im.size
        except (OSError, ValueError, SyntaxError):
            width = height = 0
        entries.append({
            "path": display_path(path, review),
            "sha256": hashlib.sha256(data).hexdigest(),
            "format": image_format(data),
            "width": width,
            "height": height,
            "c2pa": has_c2pa_manifest(data),
            "produced_by": produced_by,
            "ids": ids,
        })

    warnings = [f"{rel}: fonte do rig ausente; sem registro de proveniência."
                for rel in sorted(RIG_SOURCE_IDS) if rel not in seen]
    provenance = {
        "schema_version": 1,
        "lote": 2,
        "notes": (
            "c2pa = o original carrega manifesto C2PA/JUMBF (credenciais de conteúdo). A reexportação em PNG remove o "
            "manifesto, por isso a origem fica registrada aqui. Os originais ficam fora do git e não são alterados."
        ),
        "sources": entries,
    }
    return provenance, warnings


# ─────────────────────────── Promoção ───────────────────────────

def warn_cut_content(name: str, canvas: np.ndarray, boxes: list[tuple[int, int, int, int]]) -> list[str]:
    """Avisa se sobrou desenho visível (alfa > 32) fora dos recortes: ele sumiria com uma borda dura."""
    outside = canvas[:, :, 3] > 32
    for x0, y0, x1, y1 in boxes:
        outside[y0:y1, x0:x1] = False
    count = int(outside.sum())
    return [f"{name}: {count} px visíveis fora do recorte; confira bordas cortadas."] if count else []


def build_masters(images: dict[str, np.ndarray]) -> tuple[dict[str, tuple[np.ndarray, int, int, float, float]], list[str]]:
    """Limpa e recorta as fontes. Devolve id -> (master 2x, largura, altura, pivô x, pivô y) e avisos."""
    c1 = clean_c1(images["c1"][:CANVAS_HEIGHT])
    c2 = clean_c2(images["c2"][:CANVAS_HEIGHT].copy())
    c3, trunk_px = clean_c3(images["c3"][:CANVAS_HEIGHT].copy())
    c4, (k, b) = clean_c4(images["c4"][:CANVAS_HEIGHT].copy())
    canvases = {"c1": c1, "c2": c2, "c3": c3, "c4": c4}
    print(f"  Limpeza: {trunk_px} px de tronco na camada 3; borda da areia na camada 4: y = {k}x + {b}")

    warnings: list[str] = []
    for source in ("c2", "c3", "c4"):  # a camada 1 é opaca: o que sobra do recorte fica sempre coberto
        warnings += warn_cut_content(source, canvases[source], [box for _, src, box in LAYERS if src == source])

    masters: dict[str, tuple[np.ndarray, int, int, float, float]] = {}
    for drawing_id, source, (x0, y0, x1, y1) in LAYERS:
        master = zero_hidden_rgb(canvases[source][y0:y1, x0:x1])
        masters[drawing_id] = (master, (x1 - x0) // MASTER_SCALE, (y1 - y0) // MASTER_SCALE, 0.0, 0.0)

    for drawing_id, (width, height), (pivot_x, pivot_y) in PROPS:
        crop = crop_alpha_bbox(images[drawing_id])
        if drawing_id in GLOW_IDS:
            crop = remove_haze(crop, GLOW_HAZE_ALPHA)
        target = (width * MASTER_SCALE, height * MASTER_SCALE)
        if target[0] > crop.shape[1] or target[1] > crop.shape[0]:
            raise ValueError(f"{drawing_id}: o master {target[0]}x{target[1]} ampliaria o recorte "
                             f"{crop.shape[1]}x{crop.shape[0]}.")
        master = premultiply_resize(crop, *target)
        if drawing_id in EDGE_FADE:
            master = fade_edges(master, *EDGE_FADE[drawing_id])
        masters[drawing_id] = (master, width, height, pivot_x, pivot_y)
    return masters, warnings


def master_path(drawing_id: str) -> Path:
    return (VFX_DIR if drawing_id.startswith("vfx_") else WALLPAPER_DIR) / f"{drawing_id}.png"


def plan_outputs(masters: dict[str, tuple[np.ndarray, int, int, float, float]],
                 scales: list[float]) -> dict[Path, tuple[bytes, str]]:
    """Monta em memória todos os arquivos (caminho -> (bytes, descrição)) antes de gravar qualquer um."""
    outputs: dict[Path, tuple[bytes, str]] = {}
    drawings = []
    for drawing_id in sorted(masters):
        master, width, height, pivot_x, pivot_y = masters[drawing_id]
        outputs[master_path(drawing_id)] = (encode_png(master, optimize=True),
                                            f"master {master.shape[1]}x{master.shape[0]}")
        for scale in scales:
            tag = SCALE_NAMES[scale]
            w, h = scaled_size(width, scale), scaled_size(height, scale)
            outputs[EXPORTS_DIR / f"{tag}x" / f"{drawing_id}@{tag}x.png"] = (
                encode_png(premultiply_resize(master, w, h), optimize=False), f"export {w}x{h}")
        drawings.append({
            "id": drawing_id,
            "width": width,
            "height": height,
            "pivot_x": pivot_x,
            "pivot_y": pivot_y,
            "sockets": [],
            "rects": [],
        })

    job = {"schema_version": 1, "context": ATLAS_CONTEXT, "variants": [], "drawings": drawings, "clips": []}
    outputs[JOB_PATH] = ((json.dumps(job, indent=2) + "\n").encode("utf-8"), f"job com {len(drawings)} desenhos")
    return outputs


def parse_scales(text: str) -> list[float]:
    try:
        scales = sorted({float(part) for part in text.split(",") if part.strip()})
    except ValueError as exc:
        raise argparse.ArgumentTypeError(f"escalas inválidas: {text!r}") from exc
    if 1.0 not in scales or any(scale not in SCALE_NAMES for scale in scales):
        raise argparse.ArgumentTypeError("use um subconjunto de 0.5,1,1.5,2 que inclua 1 (exigência do AtlasPacker).")
    return scales


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Promove a arte do Lote 2 (Splash Ilha 1) para a biblioteca ISO.")
    parser.add_argument("--review", type=Path, default=REVIEW_ROOT,
                        help="pasta de revisão do Lote 2, somente leitura "
                             "(padrão: assets/art/_inbox_raw/lote2_krita_review)")
    parser.add_argument("--scales", type=parse_scales, default="0.5,1,1.5,2",
                        help="escalas exportadas (padrão: 0.5,1,1.5,2)")
    parser.add_argument("--dry-run", action="store_true", help="processa e lista as saídas sem gravar nada")
    args = parser.parse_args(argv)
    review: Path = args.review

    print("=== WBS 0.5.1 — PROMOÇÃO LOTE 2 (SPLASH ILHA 1) PARA BIBLIOTECA ISO (/assets/art/) ===")
    if not review.is_dir():
        print(f"ERRO: pasta de revisão do Lote 2 não encontrada: {review}", file=sys.stderr)
        return 2
    images, errors, warnings = load_sources(review)
    if errors:
        print("ERRO: fontes do Lote 2 ausentes ou inesperadas (nada foi gravado):", file=sys.stderr)
        for message in errors:
            print(f"  * {message}", file=sys.stderr)
        return 2

    masters, cut_warnings = build_masters(images)
    provenance, provenance_warnings = build_provenance(review)
    outputs = plan_outputs(masters, args.scales)
    outputs[PROVENANCE_PATH] = (
        (json.dumps(provenance, indent=2, ensure_ascii=False) + "\n").encode("utf-8"),
        f"proveniência de {len(provenance['sources'])} fontes, "
        f"{sum(entry['c2pa'] for entry in provenance['sources'])} com C2PA",
    )

    for message in warnings + cut_warnings + provenance_warnings:
        print(f"AVISO: {message}", file=sys.stderr)

    for path, (data, description) in outputs.items():
        if not args.dry_run:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
        print(f"  {path.relative_to(REPO_ROOT).as_posix()}  [{description}, {len(data)} bytes]")

    verb = "seriam gravados (--dry-run: nada foi alterado)" if args.dry_run else "gravados"
    print(f"{len(outputs)} arquivos {verb}.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
