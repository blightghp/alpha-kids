"""Correções de arte do álbum usadas por ``promote_lote7_album_and_profiles.py``.

* ``compose_album_desk``: reposiciona os objetos pintados da mesa nas bordas, para o caderno não os encobrir.
* ``peel_light_rim``: remove a faixa clara (recorte mal aparado) em volta do livro, da capa e dos botões.

Tudo é determinístico (semente fixa no GrabCut), para a proveniência por SHA-256 continuar reproduzível.
"""

from __future__ import annotations

import cv2
import numpy as np
from PIL import Image
from scipy import ndimage as ndi

W, H = 2560, 1440

# (nome, recorte na base 2560x1440, destino do canto superior esquerdo do recorte, escala)
PIECES = (
    ("cup", (172, 92, 515, 412), (10, 150), 1.0),
    ("cheese", (462, 318, 732, 578), (52, 505), 1.0),
    ("moka", (728, 68, 1048, 398), (34, 792), 0.92),
    ("leaves", (358, 1000, 612, 1262), (148, 1070), 0.80),
    ("ruler", (1876, 140, 2166, 355), (1876, 84), 1.0),
    ("loupe", (2176, 336, 2400, 618), (2222, 352), 1.0),
    ("ribbons", (1838, 1046, 2244, 1398), (2222, 646), 0.78),
)

# Partes que o GrabCut confunde com a madeira (mesma cor), acrescentadas à mão.
EXTRA_ELLIPSES = {"cup": (((372, 270), (130, 128)),), "ribbons": (((2200, 1124), (30, 24)),)}
EXTRA_STROKES = {"loupe": (((2292, 492), (2380, 604), 34),), "ribbons": (((2200, 1118), (2176, 1176), 18),)}

# Alcance (direita, baixo) da sombra pintada que também precisa sair junto com cada objeto.
SHADOW_REACH = {"cup": (120, 110), "moka": (140, 80), "cheese": (70, 70)}

# Sombras que se estendem longe do objeto, contornadas sobre a arte original.
SHADOWS = (
    ((280, 385), (310, 455), (335, 505), (400, 530), (450, 520), (485, 470), (470, 420), (520, 320), (500, 280), (430, 360)),
    ((840, 370), (900, 420), (940, 505), (1010, 530), (1090, 520), (1150, 440), (1160, 380), (1120, 310), (1040, 300), (1000, 220), (940, 300)),
    ((1080, 90), (1180, 100), (1190, 190), (1100, 200)),
)

# Objetos que ficam onde estão (guardanapo, capivara, esteira, pedra): não são apagados nem tingem o preenchimento.
KEPT = (
    ((2190, 1255), (2250, 1236), (2330, 1220), (2420, 1178), (2465, 1095), (2560, 1040), (2560, 1440), (2190, 1440)),
    ((2212, 1035), (2260, 1012), (2310, 1018), (2408, 1085), (2408, 1170), (2230, 1172)),
    ((0, 1095), (100, 1058), (262, 1048), (322, 1098), (352, 1168), (422, 1258), (442, 1330), (492, 1440), (0, 1440)),
    ((486, 1272), (616, 1272), (616, 1384), (486, 1384)),
)

# Moldura vertical da mesa.
FRAME = (
    ((0, 0), (150, 0), (150, 1440), (0, 1440)),
    ((2402, 0), (2560, 0), (2560, 1440), (2402, 1440)),
)

# Faixas de madeira limpa (sem nós) usadas para preencher o que saiu, na mesma altura: as tábuas são horizontais.
CLEAN_TOP = (1180, 1690)
CLEAN_BOTTOM = (960, 1780)
SHADOW_OFFSET = (16, 22)
SHADOW_COLOR_BGR = (22, 40, 66)


def _polygons(shapes) -> np.ndarray:
    mask = np.zeros((H, W), np.uint8)
    cv2.fillPoly(mask, [np.array(shape, np.int32) for shape in shapes], 255)
    return mask


def _ellipse(size: int) -> np.ndarray:
    return cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (size, size))


def _cut(base: np.ndarray, name: str, rect: tuple[int, int, int, int]) -> np.ndarray:
    """Recorta o objeto do retângulo com GrabCut; devolve a máscara do tamanho da imagem."""
    x0, y0, x1, y1 = rect
    pad = 28
    cx0, cy0, cx1, cy1 = max(0, x0 - pad), max(0, y0 - pad), min(W, x1 + pad), min(H, y1 + pad)
    crop = base[cy0:cy1, cx0:cx1].copy()
    mask = np.zeros(crop.shape[:2], np.uint8)
    cv2.setRNGSeed(42)
    background, foreground = np.zeros((1, 65)), np.zeros((1, 65))
    cv2.grabCut(crop, mask, (x0 - cx0, y0 - cy0, x1 - x0, y1 - y0), background, foreground, 6, cv2.GC_INIT_WITH_RECT)
    piece = ((mask == cv2.GC_FGD) | (mask == cv2.GC_PR_FGD)).astype(np.uint8) * 255
    piece = cv2.morphologyEx(piece, cv2.MORPH_CLOSE, _ellipse(7))
    piece = cv2.morphologyEx(piece, cv2.MORPH_OPEN, _ellipse(3))
    full = np.zeros((H, W), np.uint8)
    full[cy0:cy1, cx0:cx1] = piece
    for center, axes in EXTRA_ELLIPSES.get(name, ()):
        cv2.ellipse(full, center, axes, 0, 0, 360, 255, -1)
    for start, end, width in EXTRA_STROKES.get(name, ()):
        cv2.line(full, start, end, 255, width, cv2.LINE_8)
    return full


def _mirror_tile(x: np.ndarray, lo: int, hi: int) -> np.ndarray:
    span = hi - lo
    t = np.mod(x - lo, 2 * span)
    return lo + np.where(t < span, t, 2 * span - 1 - t)


def _lowpass(image: np.ndarray, valid: np.ndarray) -> np.ndarray:
    """Tom local da madeira (convolução normalizada); onde quase não há amostra válida, amplia a janela."""
    weights = valid.astype(np.float32)
    weighted = image.astype(np.float32) * weights[..., None]
    result = None
    trust = None
    for sigma_x, sigma_y in ((90, 5), (300, 30)):
        numerator = cv2.GaussianBlur(weighted, (0, 0), sigmaX=sigma_x, sigmaY=sigma_y)
        denominator = cv2.GaussianBlur(weights, (0, 0), sigmaX=sigma_x, sigmaY=sigma_y)
        low = numerator / np.maximum(denominator, 1e-6)[..., None]
        if result is None:
            result, trust = low, np.clip((denominator - 0.04) / 0.12, 0.0, 1.0)[..., None]
        else:
            result = result * trust + low * (1.0 - trust)
    return result


def _clean_plate(base: np.ndarray, erase: np.ndarray) -> np.ndarray:
    xs = np.arange(W)
    donor = np.empty((H, W, 3), np.float32)
    for rows, (lo, hi) in ((slice(0, H // 2), CLEAN_TOP), (slice(H // 2, H), CLEAN_BOTTOM)):
        donor[rows] = base[rows][:, _mirror_tile(xs, lo, hi)]
    wood = (erase == 0) & (_polygons(KEPT) == 0) & (_polygons(FRAME) == 0)
    target_low = _lowpass(base, wood)
    donor_low = _lowpass(donor.astype(np.uint8), np.ones((H, W), bool))
    donor = np.clip(donor - donor_low + target_low, 0, 255)
    soft = cv2.GaussianBlur(erase.astype(np.float32) / 255.0, (0, 0), 3.0)[..., None]
    return np.clip(donor * soft + base.astype(np.float32) * (1.0 - soft), 0, 255).astype(np.uint8)


def _paste(canvas, base, mask, rect, dest, scale):
    ys, xs = np.nonzero(mask)
    if len(xs) == 0:  # recorte vazio: não há objeto para colar
        return canvas
    bx0, by0, bx1, by1 = xs.min(), ys.min(), xs.max() + 1, ys.max() + 1
    sprite = base[by0:by1, bx0:bx1]
    alpha = mask[by0:by1, bx0:bx1]
    dx = dest[0] + int((bx0 - rect[0]) * scale)
    dy = dest[1] + int((by0 - rect[1]) * scale)
    if scale != 1.0:
        size = (max(1, int(sprite.shape[1] * scale)), max(1, int(sprite.shape[0] * scale)))
        sprite = cv2.resize(sprite, size, interpolation=cv2.INTER_AREA)
        alpha = cv2.resize(alpha, size, interpolation=cv2.INTER_AREA)
    a = cv2.GaussianBlur(alpha.astype(np.float32) / 255.0, (0, 0), 0.8)
    sh, sw = a.shape
    px0, py0, px1, py1 = max(0, dx), max(0, dy), min(W, dx + sw), min(H, dy + sh)
    full = np.zeros((H, W), np.float32)
    full[py0:py1, px0:px1] = a[py0 - dy:py1 - dy, px0 - dx:px1 - dx]
    shadow = np.roll(np.roll(full, SHADOW_OFFSET[1], axis=0), SHADOW_OFFSET[0], axis=1)
    shadow = cv2.GaussianBlur(shadow, (0, 0), 11.0) * 0.42 * (1.0 - full)
    out = canvas.astype(np.float32)
    out = out * (1.0 - shadow[..., None]) + np.array(SHADOW_COLOR_BGR, np.float32) * shadow[..., None]
    color = np.zeros_like(out)
    color[py0:py1, px0:px1] = sprite[py0 - dy:py1 - dy, px0 - dx:px1 - dx]
    out = color * full[..., None] + out * (1.0 - full[..., None])
    return np.clip(out, 0, 255).astype(np.uint8)


def compose_album_desk(rgba: np.ndarray) -> np.ndarray:
    """Recebe a mesa original (RGBA) e devolve a mesa 2560x1440 com os objetos nas bordas."""
    rgb = np.array(Image.fromarray(rgba[..., :3]).resize((W, H), Image.LANCZOS))
    base = cv2.cvtColor(rgb, cv2.COLOR_RGB2BGR)
    masks = [_cut(base, name, rect) for name, rect, _, _ in PIECES]

    erase = np.zeros((H, W), np.uint8)
    for (name, _, _, _), mask in zip(PIECES, masks):
        reach_x, reach_y = SHADOW_REACH.get(name, (48, 56))
        grown = cv2.dilate(mask, _ellipse(27))
        for step in (0.25, 0.5, 0.75, 1.0):
            shifted = np.roll(np.roll(mask, int(step * reach_y), axis=0), int(step * reach_x), axis=1)
            grown = cv2.max(grown, cv2.dilate(shifted, _ellipse(23)))
        erase = cv2.max(erase, grown)
    erase = cv2.max(erase, _polygons(SHADOWS))
    erase[(_polygons(KEPT) > 0) | (_polygons(FRAME) > 0)] = 0

    canvas = _clean_plate(base, erase)
    for (_, rect, dest, scale), mask in zip(PIECES, masks):
        canvas = _paste(canvas, base, mask, rect, dest, scale)

    out = np.empty((H, W, 4), np.uint8)
    out[..., :3] = cv2.cvtColor(canvas, cv2.COLOR_BGR2RGB)
    out[..., 3] = 255
    return out


def peel_light_rim(rgba: np.ndarray, min_value: int = 150, max_saturation: float = 0.22) -> np.ndarray:
    """Descasca pixels claros e sem cor ligados ao lado de fora, até encontrar o contorno real da peça."""
    rgb = rgba[..., :3].astype(np.float32)
    alpha = rgba[..., 3]
    value = rgb.max(axis=2)
    saturation = (value - rgb.min(axis=2)) / np.maximum(value, 1.0)
    light = (value >= min_value) & (saturation <= max_saturation)
    outside = alpha < 8
    outside[0, :] = outside[-1, :] = outside[:, 0] = outside[:, -1] = True
    rim = ndi.binary_propagation(outside, mask=outside | light) & ~(alpha < 8)
    trimmed = np.where(rim, 0, alpha).astype(np.float32)

    labels, count = ndi.label(trimmed > 12)
    if count > 1:
        areas = np.bincount(labels.ravel(), minlength=count + 1)
        keep = (labels > 0) & (areas[labels] >= max(64, int(areas[1:].max() * 0.002)))
        trimmed = np.where(keep, trimmed, 0.0)

    # Amacia só para dentro: o contorno novo não pode devolver a faixa removida.
    trimmed = np.minimum(trimmed, cv2.GaussianBlur(trimmed, (0, 0), 0.7) * 1.15)
    out = rgba.copy()
    out[..., 3] = np.clip(np.round(trimmed), 0, 255).astype(np.uint8)
    return out
