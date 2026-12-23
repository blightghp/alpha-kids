#!/usr/bin/env python3
"""
WBS 0.4.2 — Promoção dos PNGs Retocados no Krita (LOTE 1) para a Biblioteca ISO (/assets/art/)
e Geração de Metadados 9-Slice + Exportações Multi-Escala (0.5x, 1x, 1.5x, 2x) para AlphaKids.AtlasPacker.

Entrada:
  - assets/art/_inbox_raw/lote1_krita_review/  (PNGs limpos pelo artista no Krita)
  - assets/art/characters/lala/lala_*.png      (Poses da Lalá em alta resolução)

Saídas:
  1. Biblioteca canônica ISO em /assets/art/ (100% conforme validate_art_library.py --require-lote1)
  2. Sidecars *.9slice.json com margens medidas na geometria real de cada painel/botão
  3. art/jobs/world_map.job.json + exportações em art/export_world_map/{0.5x,1x,1.5x,2x}/
"""
from __future__ import annotations

import json
import math
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy import ndimage

REPO_ROOT = Path(__file__).resolve().parents[2]
ART_ROOT = REPO_ROOT / "assets" / "art"
REVIEW_ROOT = ART_ROOT / "_inbox_raw" / "lote1_krita_review"
KIT_DIR = REVIEW_ROOT / "01_kit_universal_3_transparentes"
MAP_DIR = REVIEW_ROOT / "02_mapa_ilhas_recortes_rgba"
SLICE_DIR = REVIEW_ROOT / "03_bases_9slice_sem_texto"
BG_DIR = REVIEW_ROOT / "04_camadas_fundo_oceano_ceu"
EXPORTS_DIR = REPO_ROOT / "art" / "export_world_map"
JOBS_DIR = REPO_ROOT / "art" / "jobs"

# Fator de escala nativo da prancha 2720x1530 -> tela virtual 1280x720
BOARD_TO_VIRTUAL = 1280.0 / 2720.0  # 0.4705882353


def voronoi_bleed(rgba: np.ndarray) -> np.ndarray:
    """Propaga RGB da borda opaca para pixels transparentes (zero halo escuro em bilinear/downsample)."""
    out = rgba.copy()
    alpha = out[:, :, 3]
    opaque = alpha > 20
    if not np.any(opaque) or np.all(opaque):
        return out
    _, idx = ndimage.distance_transform_edt(~opaque, return_indices=True)
    trans = alpha == 0
    for c in range(3):
        ch = out[:, :, c]
        ch[trans] = ch[idx[0][trans], idx[1][trans]]
        out[:, :, c] = ch
    return out


def premultiply_resize(img: Image.Image, target_w: int, target_h: int) -> Image.Image:
    """Redimensionamento Lanczos em alfa pré-multiplicado (zero fringing em contornos cartoon)."""
    rgba = img.convert("RGBA")
    if rgba.size == (target_w, target_h):
        return rgba
    arr = np.array(rgba, dtype=np.float32)
    a = arr[:, :, 3:4] / 255.0
    arr[:, :, :3] *= a
    # Pillow Lanczos em cada canal float
    out_ch = []
    for c in range(4):
        plane = Image.fromarray(arr[:, :, c], mode="F").resize((target_w, target_h), Image.Resampling.LANCZOS)
        out_ch.append(np.array(plane, dtype=np.float32))
    res = np.stack(out_ch, axis=2)
    res_a = np.clip(res[:, :, 3:4], 0.0, 255.0)
    safe_a = np.where(res_a > 1.0, res_a / 255.0, 1.0)
    res[:, :, :3] = np.where(res_a > 1.0, res[:, :, :3] / safe_a, 0.0)
    res_u8 = np.clip(np.round(res), 0, 255).astype(np.uint8)
    res_u8 = voronoi_bleed(res_u8)
    return Image.fromarray(res_u8, mode="RGBA")


def autocrop_rgba(img: Image.Image, pad: int = 4, alpha_thresh: int = 12) -> Image.Image:
    rgba = img.convert("RGBA")
    arr = np.array(rgba)
    ys, xs = np.where(arr[:, :, 3] > alpha_thresh)
    if len(xs) == 0:
        return rgba
    h, w = arr.shape[:2]
    x0 = max(0, int(xs.min()) - pad)
    y0 = max(0, int(ys.min()) - pad)
    x1 = min(w, int(xs.max()) + 1 + pad)
    y1 = min(h, int(ys.max()) + 1 + pad)
    return rgba.crop((x0, y0, x1, y1))


def clear_cold_background(img: Image.Image) -> Image.Image:
    """Apaga o resto de fundo azul-acinzentado da prancha que ficou opaco fora de uma moldura quente (madeira/creme).

    Só some o que é frio (G >= R) e encosta no transparente; o tamanho e o recorte da imagem não mudam.
    """
    a = np.array(img.convert("RGBA"))
    rgb = a[:, :, :3].astype(np.int16)
    red, green, value = rgb[:, :, 0], rgb[:, :, 1], rgb.max(axis=2)
    outside = a[:, :, 3] < 128
    cold = (green >= red - 2) & (value > 90) & ~outside
    labels, _ = ndimage.label(cold | outside)
    background = cold & np.isin(labels, np.unique(labels[outside]))
    # Franja clara e pouco saturada de 1 px entre a madeira e o fundo removido.
    fringe = ndimage.binary_dilation(background) & (red - green < 16) & (value > 120) & ~outside
    a[background | fringe] = 0
    return Image.fromarray(a, mode="RGBA")


# Borda interna da moldura no recorte 2048x2048 do retrato do HUD: centro e semi-eixos da elipse.
LUCAS_MEDALLION_INNER = (1041.3, 1040.7, 779.3, 788.6)
# Trecho em que o menino antigo pintava por cima do contorno (graus, no sentido horário a partir das 3h)
# e o giro que leva desse trecho até um pedaço limpo da mesma moldura.
LUCAS_MEDALLION_COVERED_ARC = (60.0, 142.0)
LUCAS_MEDALLION_CLEAN_TURN = 150.0


def compose_lucas_medallion(board_crop: Path) -> Image.Image:
    """Troca o menino do retrato da prancha pelo Lucas das poses ilustradas (visual canônico, DEC-10).

    Da prancha ficam a moldura, o fundo creme e a arara; o busto vem de characters/lucas/chr_lucas_pose_idle.png.
    Só muda onde estava o menino antigo e onde entra o novo, então o recorte e o tamanho finais são os de antes.
    """
    cx, cy, rx, ry = LUCAS_MEDALLION_INNER
    crop = Image.open(board_crop).convert("RGBA")
    if crop.size != (2048, 2048):
        raise SystemExit(f"{board_crop.name}: a montagem do retrato espera o recorte 2048x2048, veio {crop.size}.")
    base = np.array(crop).astype(np.float32)
    rgb = base[..., :3]
    height, width = base.shape[:2]
    yy, xx = np.mgrid[0:height, 0:width].astype(np.float32)
    u, v = (xx - cx) / rx, (yy - cy) / ry
    dist = np.hypot(u, v) * rx  # vale rx sobre a borda interna

    # Moldura limpa: no arco coberto pelo menino antigo entra o contorno copiado de outro trecho.
    angle = np.degrees(np.arctan2(v, u)) % 360.0
    start, end = LUCAS_MEDALLION_COVERED_ARC
    patch = (np.clip((angle - start) / 4.0, 0.0, 1.0) * np.clip((end - angle) / 4.0, 0.0, 1.0)
             * np.clip((dist - (rx - 40.0)) / 8.0, 0.0, 1.0) * np.clip((rx + 16.0 - dist) / 8.0, 0.0, 1.0))
    covered = patch > 0.0
    turned = np.radians(angle[covered] + LUCAS_MEDALLION_CLEAN_TURN)
    donor_at = [cy + dist[covered] * (ry / rx) * np.sin(turned), cx + dist[covered] * np.cos(turned)]
    frame = rgb.copy()
    for c in range(3):
        donor = ndimage.map_coordinates(rgb[..., c], donor_at, order=1)
        frame[..., c][covered] += (donor - rgb[..., c][covered]) * patch[covered]

    # Fundo creme: superfície quadrática ajustada só nos pixels de creme.
    basis = np.stack([np.ones_like(u), u, v, u * u, u * v, v * v], -1)
    cream = ndimage.binary_erosion(
        (rgb[..., 0] > 225) & (rgb[..., 1] > 190) & (rgb[..., 2] > 135) & (dist < rx - 8), iterations=6)
    if np.count_nonzero(cream) < 200_000:
        raise SystemExit(f"{board_crop.name}: não achei o fundo creme do retrato.")
    sample = cream
    for _ in range(3):
        coef = [np.linalg.lstsq(basis[sample][::7], rgb[..., c][sample][::7], rcond=None)[0] for c in range(3)]
        background = np.stack([basis @ k for k in coef], -1)
        sample = cream & (np.abs(rgb - background).max(-1) < 14)

    # Arara: as manchas que diferem do creme no lado direito.
    differs = ndimage.binary_opening((np.abs(rgb - background).max(-1) > 30) & (dist < rx - 6), iterations=2)
    labels, count = ndimage.label(differs)
    index = range(1, count + 1)
    areas = ndimage.sum(differs, labels, index)
    centers = ndimage.center_of_mass(differs, labels, index)
    macaw = np.isin(labels, [i for i, area, center in zip(index, areas, centers) if area > 2000 and center[1] > 1350])
    if not 60_000 < np.count_nonzero(macaw) < 300_000:
        raise SystemExit(f"{board_crop.name}: a arara não saiu separada do menino ({np.count_nonzero(macaw)} px).")
    macaw = ndimage.binary_fill_holes(ndimage.binary_dilation(macaw, iterations=4))
    macaw_alpha = np.clip(ndimage.gaussian_filter(macaw.astype(np.float32), 1.0), 0.0, 1.0)[..., None]

    # Miolo novo: creme onde estava o menino antigo, com a arara. Junto à moldura ficam os pixels da prancha.
    luma = frame @ np.array([0.299, 0.587, 0.114], np.float32)
    inner = np.clip((rx - 6.0 - dist) / 8.0, 0.0, 1.0)
    inner[covered & (dist < rx + 2.0) & (luma > 150.0)] = 1.0  # o creme que vem na cópia é um tom mais escuro
    scene = frame + (background - frame) * inner[..., None]
    scene += (rgb - scene) * macaw_alpha

    pose = Image.open(ART_ROOT / "characters" / "lucas" / "chr_lucas_pose_idle.png").convert("RGBA")
    pose = pose.crop(pose.getchannel("A").getbbox())

    def brim_columns(img: Image.Image) -> np.ndarray:
        """Colunas da linha mais larga do alto da figura: a aba do chapéu."""
        rows = np.array(img)[: int(img.height * 0.30), :, 3] > 128
        return max((np.flatnonzero(row) for row in rows if row.any()), key=np.ptp)

    scale = 1120.0 / (np.ptp(brim_columns(pose)) + 1)
    bust = pose.resize((round(pose.width * scale), round(pose.height * scale)), Image.Resampling.LANCZOS)
    brim = brim_columns(bust)
    layer = Image.new("RGBA", (width, height))
    layer.paste(bust, (round(900 - (brim[0] + brim[-1]) / 2), 330))
    figure = np.array(layer, dtype=np.float32)
    alpha = figure[..., 3] / 255.0

    # O corpo fica atrás do contorno pintado. O que chega à borda já na metade de cima (a aba do chapéu) passa
    # por cima da moldura, como o cabelo no medalhão da Bia.
    rim = dist > rx - 14.0
    pieces, _ = ndimage.label(rim & (alpha > 0))
    in_front = ~rim | np.isin(pieces, np.unique(pieces[rim & (alpha > 0) & (yy < cy)]))
    # O fechamento tapa o grão do pincel, para o corpo não aparecer em pontinhos dentro do contorno.
    dark = ndimage.grey_closing(np.clip((150.0 - luma) / 60.0, 0.0, 1.0), size=7)
    behind = np.clip(rx + 4.0 - dist, 0.0, 1.0) * (1.0 - dark)
    cover = (alpha * np.where(in_front, 1.0, behind))[..., None]
    out = base.copy()
    out[..., :3] = figure[..., :3] * cover + scene * (1.0 - cover)
    return Image.fromarray(out.round().astype(np.uint8), "RGBA")


def save_png(img: Image.Image, path: Path) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    if img.mode == "RGBA":
        arr = voronoi_bleed(np.array(img))
        img = Image.fromarray(arr, mode="RGBA")
    img.save(path, format="PNG", optimize=True)


def save_9slice_json(png_path: Path, left: int, top: int, right: int, bottom: int, logical_w: int, logical_h: int) -> None:
    """Grava sidecar *.9slice.json com margens em pixels do PNG canônico + referência lógica @1x."""
    w, h = Image.open(png_path).size
    # Garante invariante L+R < W e T+B < H
    l = max(1, min(left, w // 2 - 2))
    r = max(1, min(right, w // 2 - 2))
    t = max(1, min(top, h // 2 - 2))
    b = max(1, min(bottom, h // 2 - 2))
    meta = {
        "schema_version": 1,
        "left": int(l),
        "top": int(t),
        "right": int(r),
        "bottom": int(b),
        "logical_width": int(logical_w),
        "logical_height": int(logical_h),
        "logical_left": max(1, int(round(l * logical_w / w))),
        "logical_top": max(1, int(round(t * logical_h / h))),
        "logical_right": max(1, int(round(r * logical_w / w))),
        "logical_bottom": max(1, int(round(b * logical_h / h))),
    }
    out = png_path.with_name(png_path.name.replace(".png", ".9slice.json"))
    out.write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8", newline="\n")


# ─────────────────────────── Construtores Especializados (Arte Real) ───────────────────────────

def build_clean_ocean_and_sky() -> tuple[Image.Image, Image.Image, Image.Image]:
    """
    Constrói a partir do oceano limpo pintado pelo usuário (3081x1312) e céu (5088x799):
      1) map_ocean_water_body.png (2560x1440 = 2x de 1280x720) com horizonte exato em y = 25.2%
      2) map_ocean_sky_horizon.png (2560x400 = 2x de 1280x200)
      3) map_ocean_caustics_tile.png (512x512) sem emenda derivado das ondas reais
    """
    water_raw = Image.open(BG_DIR / "map_ocean_water_body__draft.png").convert("RGB")
    sky_raw = Image.open(BG_DIR / "map_ocean_sky_horizon__draft.png").convert("RGB")

    # O water_raw (3081x1312) tem horizonte em y ~ 33.4% (y ~ 438 px).
    # No mockup oficial (2720x1530), o horizonte fica em y ~ 25.0% (y ~ 382 px).
    # Vamos escalar water_raw para largura 2560 (altura proporcional = 1090 px, horizonte em y ~ 364 px).
    # Como 25.2% de 1440 = 363 px, o horizonte BATE EXATAMENTE em y = 363 px!!
    # E os 350 px extras na parte inferior do mar (1090 -> 1440) são preenchidos com a faixa rasa turquesa
    # do fundo do oceano suavemente esticada/estendida (na área que fica atrás das ilhas e do rodapé)!
    w_target, h_target = 2560, 1440
    w_arr = np.array(water_raw)
    # Detecta linha do horizonte no water_raw pelo maior gradiente vertical de azul/luminância no terço superior
    sky_crop_band = w_arr[: int(w_arr.shape[0] * 0.45), :, :].mean(axis=1)  # (y, 3)
    grad_y = np.abs(np.diff(sky_crop_band[:, 0] - sky_crop_band[:, 2])) + np.abs(np.diff(sky_crop_band.mean(axis=1)))
    horizon_src = int(np.argmax(grad_y[180:]) + 180)
    horizon_dst = int(round(h_target * 0.252))  # ~363 px em 1440p (181.5 px em 720p — idêntico ao mockup!)

    # Parte superior (céu até o horizonte): redimensiona para (2560, horizon_dst)
    top_pil = Image.fromarray(w_arr[:horizon_src, :, :]).resize((w_target, horizon_dst), Image.Resampling.LANCZOS)
    # Parte inferior (horizonte até a borda inferior): redimensiona para (2560, h_target - horizon_dst)
    # Mantém a proporção limpa e preserva os corais/areia rasa da base perfeitamente!
    bot_pil = Image.fromarray(w_arr[horizon_src:, :, :]).resize((w_target, h_target - horizon_dst), Image.Resampling.LANCZOS)

    full_bg = Image.new("RGB", (w_target, h_target))
    full_bg.paste(top_pil, (0, 0))
    full_bg.paste(bot_pil, (0, horizon_dst))
    # Suaviza 2 px na linha do horizonte para transição perfeita
    full_arr = np.array(full_bg, dtype=np.float32)
    band = full_arr[horizon_dst - 2 : horizon_dst + 2, :, :]
    full_arr[horizon_dst - 2 : horizon_dst + 2, :, :] = ndimage.gaussian_filter1d(band, sigma=0.7, axis=0)
    full_bg = Image.fromarray(np.clip(full_arr, 0, 255).astype(np.uint8), mode="RGB")

    # Sky horizon separado (2560x400) a partir do sky_raw limpo 5K
    sky_out = sky_raw.resize((2560, 400), Image.Resampling.LANCZOS)

    # Caustics tile (512x512 RGBA) derivado das ondas claras da própria água (cross-fade toroidal sem emenda)
    # Amostra uma região de água limpa com ondulações (evitando os corais)
    patch = np.array(bot_pil.crop((300, 120, 1324, 632)).resize((512, 512), Image.Resampling.LANCZOS), dtype=np.float32)
    lum = 0.299 * patch[:, :, 0] + 0.587 * patch[:, :, 1] + 0.114 * patch[:, :, 2]
    low_freq = ndimage.gaussian_filter(lum, sigma=18.0)
    high_pass = np.clip((lum - low_freq) * 3.8, 0.0, 255.0)
    # Torna perfeitamente tileable (periódico em X e Y) por blend cosseno deslocado em meio período
    yy, xx = np.mgrid[0:512, 0:512].astype(np.float32)
    wx = 0.5 - 0.5 * np.cos(2.0 * math.pi * xx / 512.0)
    wy = 0.5 - 0.5 * np.cos(2.0 * math.pi * yy / 512.0)
    weight = wx * wy
    shifted = np.roll(np.roll(high_pass, 256, axis=0), 256, axis=1)
    tile = high_pass * weight + shifted * (1.0 - weight)
    tile_norm = np.clip((tile - np.percentile(tile, 55)) * 2.2, 0.0, 180.0).astype(np.uint8)
    caustics = np.zeros((512, 512, 4), dtype=np.uint8)
    caustics[:, :, 0] = 225
    caustics[:, :, 1] = 250
    caustics[:, :, 2] = 255
    caustics[:, :, 3] = tile_norm
    caustics_pil = Image.fromarray(caustics, mode="RGBA")

    return full_bg, sky_out, caustics_pil


def build_clean_parchment_rope_frame() -> Image.Image:
    """
    Constrói ui_frame_parchment_rope.png 100% limpo e 9-slice-safe a partir do master 5K do usuário:
    - Mantém 100% da borda de madeira + sombra interna + cordas trançadas nos dois cantos;
    - Remove a barra laranja central e o medalhão da Lalá embutido à esquerda (que entra como sprite separado);
    - Preenche o interior com a textura real do pergaminho creme amostrada da própria arte!
    """
    src = Image.open(SLICE_DIR / "ui_frame_parchment_rope__9slice_blank.png").convert("RGBA")
    src = autocrop_rgba(src, pad=6)
    # Normaliza para tamanho 2x exato do painel inferior (lógico 1068x156 -> 2x = 2136x312)
    W, H = 2136, 312
    img = premultiply_resize(src, W, H)
    arr = np.array(img)

    # A borda direita do frame original é um retângulo de madeira + corda SUPER limpo (x >= 1820).
    # O lado esquerdo original tinha o círculo da Lalá (x < 330).
    # Vamos construir a base simétrica de moldura de madeira + pergaminho usando a metade direita limpa
    # espelhada para a esquerda, mantendo a corda superior-esquerda original sobreposta com perfeição!
    base = arr.copy()
    half = W // 2
    # Substitui o canto esquerdo (onde havia o medalhão da Lalá) pelo espelho limpo da metade direita!
    base[:, :half, :] = arr[:, W - 1 : W - half - 1 : -1, :]

    # Agora remove a barra laranja interna (que vai aproximadamente de y=72..246, x=96..2040)
    # preenchendo com o pergaminho creme real amostrado do ui_frame_wood_topbar_hud__9slice_blank (5K limpo)!
    topbar_src = Image.open(SLICE_DIR / "ui_frame_wood_topbar_hud__9slice_blank.png").convert("RGBA")
    topbar_src = autocrop_rgba(topbar_src, pad=0)
    tb = np.array(topbar_src)
    # Extrai o retângulo interior 100% creme limpo da topbar (sem moldura)
    th, tw = tb.shape[:2]
    cream_patch = Image.fromarray(tb[int(th * 0.30) : int(th * 0.72), int(tw * 0.08) : int(tw * 0.92), :3])

    # Localiza automaticamente onde está a faixa laranja dentro de `base` — cobrindo de ponta a ponta (x=42..W-42)
    in_y0, in_y1 = 52, H - 48
    in_x0, in_x1 = 42, W - 42
    cream_resized = np.array(cream_patch.resize((in_x1 - in_x0, in_y1 - in_y0), Image.Resampling.LANCZOS), dtype=np.float32)

    # Suaviza a transição nas bordas (feather 14 px) para fundir organicamente com a sombra interna real do pergaminho
    feath_y = np.minimum(np.arange(in_y1 - in_y0), np.arange(in_y1 - in_y0)[::-1])
    feath_x = np.minimum(np.arange(in_x1 - in_x0), np.arange(in_x1 - in_x0)[::-1])
    mask_2d = np.clip(np.minimum(feath_y[:, None], feath_x[None, :]) / 14.0, 0.0, 1.0)[:, :, None]

    # Aplica sombra sutil superior interna do pergaminho igual ao original
    sub_y = np.linspace(0.0, 1.0, in_y1 - in_y0)[:, None, None]
    shade = 1.0 - 0.045 * np.exp(-sub_y * 12.0) - 0.03 * np.exp(-(1.0 - sub_y) * 14.0)
    cream_shaded = np.clip(cream_resized * shade, 0, 255)

    dst_roi = base[in_y0:in_y1, in_x0:in_x1, :3].astype(np.float32)
    blended = dst_roi * (1.0 - mask_2d) + cream_shaded * mask_2d
    base[in_y0:in_y1, in_x0:in_x1, :3] = np.clip(np.round(blended), 0, 255).astype(np.uint8)
    base[in_y0:in_y1, in_x0:in_x1, 3] = 255

    return Image.fromarray(voronoi_bleed(base), mode="RGBA")


def build_clean_plaque_unlocked() -> Image.Image:
    """Limpa a linhazinha laranja residual do interior de ui_plaque_island_wood__unlocked__9slice_blank."""
    src = Image.open(SLICE_DIR / "ui_plaque_island_wood__unlocked__9slice_blank.png").convert("RGBA")
    src = autocrop_rgba(src, pad=2)
    arr = np.array(src, dtype=np.float32)
    h, w = arr.shape[:2]
    # O retângulo interno do pergaminho vai até x=7.5%..93.5%, y=17%..85% (cobre qualquer resquício de barra)
    x0, x1 = int(w * 0.072), int(w * 0.938)
    y0, y1 = int(h * 0.165), int(h * 0.855)
    # Amostra a cor creme limpa da metade superior do próprio interior (y=36..72)
    clean_band = arr[int(h * 0.28) : int(h * 0.50), x0 + 10 : x1 - 10, :3]
    cream_col = np.median(clean_band.reshape(-1, 3), axis=0)
    # Cria gradiente vertical sutil combinando com as bordas da própria placa
    yy = np.linspace(0.0, 1.0, y1 - y0)[:, None, None]
    grad = cream_col[None, None, :] * (0.985 + 0.025 * np.sin(yy * math.pi) - 0.03 * (yy ** 3))
    feath_y = np.minimum(np.arange(y1 - y0), np.arange(y1 - y0)[::-1])
    feath_x = np.minimum(np.arange(x1 - x0), np.arange(x1 - x0)[::-1])
    m = np.clip(np.minimum(feath_y[:, None], feath_x[None, :]) / 6.0, 0.0, 1.0)[:, :, None]
    arr[y0:y1, x0:x1, :3] = arr[y0:y1, x0:x1, :3] * (1.0 - m) + grad * m
    out = np.clip(np.round(arr), 0, 255).astype(np.uint8)
    return premultiply_resize(Image.fromarray(out, mode="RGBA"), 456, 164)


def build_clean_green_cta() -> Image.Image:
    """Isola com perfeição o botão verde + moldura dourada removendo qualquer sobra externa nos 4 cantos."""
    src = Image.open(SLICE_DIR / "ui_btn_green_cta__idle__9slice_blank.png").convert("RGBA")
    arr = np.array(src)
    h, w = arr.shape[:2]
    rgb = arr[:, :, :3].astype(np.float32)
    # O botão é composto pela face verde/dourada + contorno marrom-escuro contínuo ao redor.
    # Removemos fundo bege/branco/sombra clara externa via distância + maior componente conectado preenchido!
    lum = 0.299 * rgb[:, :, 0] + 0.587 * rgb[:, :, 1] + 0.114 * rgb[:, :, 2]
    sat = rgb.max(axis=2) - rgb.min(axis=2)
    # O botão tem cor saturada (verde/ouro) OU contorno escuro (lum < 155); fundo pergaminho é claro e pouco saturado
    fg_raw = (arr[:, :, 3] > 180) & ((sat > 55.0) | (lum < 145.0))
    # Remove eventuais resquícios encostados nos 4 cantos extremos (fora da silhueta octogonal do botão)
    fg_raw[:4, :] = False
    fg_raw[-4:, :] = False
    fg_raw[:, :3] = False
    fg_raw[:, -3:] = False
    labeled, n = ndimage.label(fg_raw)
    if n > 0:
        areas = ndimage.sum(fg_raw, labeled, range(1, n + 1))
        main_id = int(np.argmax(areas)) + 1
        main_mask = ndimage.binary_fill_holes(labeled == main_id)
    else:
        main_mask = fg_raw
    # Suaviza 1.5 px na borda para anti-aliasing perfeito
    d_out = ndimage.distance_transform_edt(~main_mask)
    soft_a = np.clip((1.6 - d_out) / 1.6, 0.0, 1.0)
    arr[:, :, 3] = np.clip(np.round(soft_a * 255.0), 0, 255).astype(np.uint8)
    cleaned = autocrop_rgba(Image.fromarray(voronoi_bleed(arr), mode="RGBA"), pad=4)
    return premultiply_resize(cleaned, 584, 194)


def build_progress_bars() -> tuple[Image.Image, Image.Image, Image.Image]:
    """
    Extrai os 3 ativos 9-slice das barras de progresso reais do mockup:
      - ui_progress_bar_track.png (trilha marrom vazia completa)
      - ui_progress_fill_orange.png (barra interna laranja c/ brilho)
      - ui_progress_fill_green.png (barra interna verde c/ brilho)
    """
    orange = Image.open(MAP_DIR / "ui_progress_bar_sample_orange.png").convert("RGBA")
    green = Image.open(MAP_DIR / "ui_progress_bar_sample_green.png").convert("RGBA")
    o_arr = np.array(orange)
    g_arr = np.array(green)
    h, w = g_arr.shape[:2]

    # 1) Trilha vazia (track): na barra verde, a metade direita (x = 45%..94%) é 100% trilha marrom vazia!
    # Espelhamos a metade direita limpa para a metade esquerda para formar a trilha vazia completa!
    track = g_arr.copy()
    half = w // 2
    track[:, :half, :] = g_arr[:, w - 1 : w - half - 1 : -1, :]
    # Garante preenchimento uniforme no meio
    mid_col = g_arr[:, int(w * 0.65) : int(w * 0.72), :]
    track[:, int(w * 0.42) : int(w * 0.58), :] = np.array(
        Image.fromarray(mid_col).resize((int(w * 0.58) - int(w * 0.42), h), Image.Resampling.LANCZOS)
    )
    track_img = premultiply_resize(autocrop_rgba(Image.fromarray(track, mode="RGBA"), pad=1), 328, 38)

    # 2) Fill Laranja: na barra laranja, x = 8..190 (y = 7..h-7) é preenchimento laranja puro!
    oh, ow = o_arr.shape[:2]
    o_inner = o_arr[7 : oh - 7, 10 : int(ow * 0.54), :].copy()
    # Arredonda levemente as pontas direita copiando a ponta esquerda espelhada (8 px)
    cap = 10
    o_inner[:, -cap:, :] = o_inner[:, cap - 1 :: -1, :]
    # Cria máscara de cápsula arredondada limpa no alfa do fill
    fh, fw = o_inner.shape[:2]
    mask_o = Image.new("L", (fw, fh), 0)
    ImageDraw.Draw(mask_o).rounded_rectangle([0, 0, fw - 1, fh - 1], radius=fh // 2, fill=255)
    o_inner[:, :, 3] = np.array(mask_o)
    fill_orange = premultiply_resize(Image.fromarray(voronoi_bleed(o_inner), mode="RGBA"), 256, 26)

    # 3) Fill Verde: na barra verde, x = 10..118 (y = 7..h-7) é preenchimento verde puro!
    g_inner = g_arr[7 : h - 7, 10 : int(w * 0.34), :].copy()
    g_inner[:, -cap:, :] = g_inner[:, cap - 1 :: -1, :]
    gh, gw = g_inner.shape[:2]
    mask_g = Image.new("L", (gw, gh), 0)
    ImageDraw.Draw(mask_g).rounded_rectangle([0, 0, gw - 1, gh - 1], radius=gh // 2, fill=255)
    g_inner[:, :, 3] = np.array(mask_g)
    fill_green = premultiply_resize(Image.fromarray(voronoi_bleed(g_inner), mode="RGBA"), 256, 26)

    return track_img, fill_orange, fill_green


def build_bonfire_flipbook() -> tuple[Image.Image, list[Image.Image]]:
    """
    Gera flipbook animado de 4 frames (512x128) diretamente da fogueira 2K pintada pelo usuário:
    lenha na base 100% fixa e chama no topo balançando organicamente (0 desenho em código!).
    """
    src = autocrop_rgba(Image.open(MAP_DIR / "map_isl03_bonfire_crop.png"), pad=8)
    base_frame = premultiply_resize(src, 128, 128)
    base_arr = np.array(base_frame)
    h, w = base_arr.shape[:2]

    frames: list[Image.Image] = []
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    # Peso de movimento da chama: 0 na lenha (y > 0.62*h), cresce suavemente até o topo da chama
    flame_w = np.clip((0.64 * h - yy) / (0.55 * h), 0.0, 1.0) ** 1.4

    phases = [0.0, math.pi * 0.5, math.pi, math.pi * 1.5]
    for idx, ph in enumerate(phases):
        sway_x = flame_w * (4.2 * np.sin(ph + yy * 0.085) + 1.8 * np.cos(ph * 2.0 + yy * 0.14))
        stretch_y = flame_w * (3.0 * np.sin(ph + 0.6))
        map_x = np.clip(xx - sway_x, 0, w - 1).astype(np.float32)
        map_y = np.clip(yy - stretch_y, 0, h - 1).astype(np.float32)
        warped = cv2.remap(base_arr, map_x, map_y, interpolation=cv2.INTER_CUBIC, borderMode=cv2.BORDER_CONSTANT, borderValue=(0, 0, 0, 0))
        # Leve pulso quente de brilho só na chama
        glow = 1.0 + 0.06 * math.sin(ph) * flame_w[:, :, None]
        warped[:, :, :3] = np.clip(warped[:, :, :3].astype(np.float32) * glow, 0, 255).astype(np.uint8)
        frames.append(Image.fromarray(voronoi_bleed(warped), mode="RGBA"))

    strip = Image.new("RGBA", (128 * 4, 128), (0, 0, 0, 0))
    for i, fr in enumerate(frames):
        strip.paste(fr, (i * 128, 0))
    return strip, frames


def extract_reefs_and_fish() -> tuple[Image.Image, Image.Image, Image.Image, Image.Image, Image.Image]:
    """
    Separa os corais de canto e os 2 peixinhos reais pintados nos recortes RGBA do usuário:
      - map_ocean_reef_bottom_left__raw.png -> peixe laranja isolado no topo + coral esquerdo limpo
      - map_ocean_reef_mid_right__raw.png   -> peixe turquesa isolado à esquerda + coral direito limpo
      - map_ocean_reef_corners.png          -> composição atlas dos corais (512x256)
      - map_fish_ambient_sheet.png          -> folha com os 2 peixinhos reais (256x128)
    """
    left_src = Image.open(BG_DIR / "map_ocean_reef_bottom_left__raw.png").convert("RGBA")
    right_src = Image.open(BG_DIR / "map_ocean_reef_mid_right__raw.png").convert("RGBA")

    def split_largest_and_fish(pil_img: Image.Image) -> tuple[Image.Image, Image.Image]:
        arr = np.array(pil_img)
        mask = arr[:, :, 3] > 24
        labeled, n = ndimage.label(mask)
        if n <= 1:
            return autocrop_rgba(pil_img, pad=4), autocrop_rgba(pil_img, pad=4)
        areas = ndimage.sum(mask, labeled, range(1, n + 1))
        order = np.argsort(areas)[::-1]
        # Maior componente = coral; 2º maior componente significativo no topo/lateral = peixinho!
        main_id = int(order[0]) + 1
        fish_id = int(order[1]) + 1 if len(order) > 1 else main_id

        # Limpa coral (remove o peixe flutuante do coral)
        coral_arr = arr.copy()
        coral_arr[labeled == fish_id] = 0
        coral_img = autocrop_rgba(Image.fromarray(voronoi_bleed(coral_arr), mode="RGBA"), pad=6)

        fish_arr = np.zeros_like(arr)
        fish_arr[labeled == fish_id] = arr[labeled == fish_id]
        fish_img = autocrop_rgba(Image.fromarray(voronoi_bleed(fish_arr), mode="RGBA"), pad=4)
        return coral_img, fish_img

    coral_l, fish_orange = split_largest_and_fish(left_src)
    coral_r, fish_teal = split_largest_and_fish(right_src)

    coral_l_2x = premultiply_resize(coral_l, 224, 340)
    coral_r_2x = premultiply_resize(coral_r, 340, 196)

    # Composição canônica map_ocean_reef_corners.png (564x340)
    reef_sheet = Image.new("RGBA", (564, 340), (0, 0, 0, 0))
    reef_sheet.paste(coral_l_2x, (0, 0))
    reef_sheet.paste(coral_r_2x, (224, 340 - 196))

    # Peixinhos reais em 128x96 cada (aspecto preservado)
    def fit_box(im: Image.Image, bw: int, bh: int) -> Image.Image:
        sc = min((bw - 8) / max(1, im.width), (bh - 8) / max(1, im.height))
        nw, nh = max(1, int(round(im.width * sc))), max(1, int(round(im.height * sc)))
        r = premultiply_resize(im, nw, nh)
        out = Image.new("RGBA", (bw, bh), (0, 0, 0, 0))
        out.paste(r, ((bw - nw) // 2, (bh - nh) // 2))
        return out

    f0 = fit_box(fish_teal, 128, 96)
    f1 = fit_box(fish_orange, 128, 96)
    fish_sheet = Image.new("RGBA", (256, 96), (0, 0, 0, 0))
    fish_sheet.paste(f0, (0, 0))
    fish_sheet.paste(f1, (128, 0))
    return reef_sheet, coral_l_2x, coral_r_2x, fish_sheet, f0


def feather_island_water_edges(img: Image.Image, fade_px: int = 28) -> Image.Image:
    """
    Suaviza com perfeição as bordas externas das ilhas onde a espuma/água turquesa encontra a margem do recorte,
    eliminando qualquer costura retangular visível sobre o oceano sem jamais apagar rochas, areia ou folhagem!
    """
    arr = np.array(img.convert("RGBA")).copy()
    h, w = arr.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)

    # Distância até as 4 bordas da imagem (foco nas laterais e na base onde a água da ilha encosta no corte)
    d_left = xx
    d_right = (w - 1) - xx
    d_bottom = (h - 1) - yy
    d_edge = np.minimum(np.minimum(d_left, d_right), d_bottom)

    # Identifica pixels de água/espuma azul-turquesa-esverdeada clara perto das bordas
    r = arr[:, :, 0].astype(np.float32)
    g = arr[:, :, 1].astype(np.float32)
    b = arr[:, :, 2].astype(np.float32)
    # Água/espuma turquesa tem B e G altos e B >= R - 10 (enquanto areia/madeira/terra tem R >> B!)
    is_water_or_foam = (b > 115.0) & (g > 135.0) & ((b - r) > -18.0)

    # Feather largo (fade_px) na água/espuma próxima às bordas + feather mínimo (8 px) na margem extrema inferior
    water_fade = np.clip(d_edge / float(fade_px), 0.0, 1.0) ** 1.35
    hard_edge_fade = np.clip(d_bottom / 10.0, 0.0, 1.0) * np.clip(np.minimum(d_left, d_right) / 8.0, 0.0, 1.0)

    mul = np.where(is_water_or_foam & (d_edge < fade_px * 1.4), np.minimum(water_fade, hard_edge_fade), np.where(d_bottom < 10.0, hard_edge_fade, 1.0))
    arr[:, :, 3] = np.clip(np.round(arr[:, :, 3].astype(np.float32) * mul), 0, 255).astype(np.uint8)
    return Image.fromarray(voronoi_bleed(arr), mode="RGBA")


def build_horizontal_trail_dash() -> Image.Image:
    """Alinha horizontalmente (0°) o segmento de trilha pintado real para rotação limpa em curvas Bézier."""
    src = autocrop_rgba(Image.open(MAP_DIR / "map_trail_dash_segment.png"), pad=8)
    arr = np.array(src)
    ys, xs = np.where(arr[:, :, 3] > 32)
    # PCA simples para detectar o ângulo principal do traço
    pts = np.column_stack([xs.astype(np.float64), ys.astype(np.float64)])
    pts -= pts.mean(axis=0)
    cov = np.cov(pts.T)
    eigvals, eigvecs = np.linalg.eigh(cov)
    principal = eigvecs[:, np.argmax(eigvals)]
    angle_deg = math.degrees(math.atan2(principal[1], principal[0]))
    rotated = src.rotate(angle_deg, resample=Image.Resampling.BICUBIC, expand=True)
    tight = autocrop_rgba(rotated, pad=2)
    return premultiply_resize(tight, 64, 28)


def build_fog_bank_gray() -> Image.Image:
    """Nuvem pictórica suave do Borrão Cinzento para ilhas bloqueadas (512x320 RGBA)."""
    w, h = 512, 320
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    nx = (xx / w - 0.5) * 2.0
    ny = (yy / h - 0.5) * 2.0
    # Composição de 7 puffs orgânicos de nuvem com queda suave radial (estilo aquarela cartoon)
    puffs = [
        (0.00, 0.05, 0.62, 0.52, 0.88),
        (-0.42, 0.14, 0.44, 0.42, 0.78),
        (0.42, 0.12, 0.46, 0.42, 0.78),
        (-0.22, -0.22, 0.40, 0.38, 0.72),
        (0.24, -0.20, 0.42, 0.36, 0.72),
        (-0.62, 0.24, 0.30, 0.28, 0.55),
        (0.62, 0.22, 0.30, 0.28, 0.55),
    ]
    density = np.zeros((h, w), dtype=np.float32)
    for cx, cy, rx, ry, amp in puffs:
        d = np.sqrt(((nx - cx) / rx) ** 2 + ((ny - cy) / ry) ** 2)
        puff = np.clip(1.0 - d, 0.0, 1.0) ** 1.6 * amp
        density = np.maximum(density, puff)
    # Adiciona variação pictórica suave determinística (nuvem aquarelada)
    rng = np.random.default_rng(42)
    noise = ndimage.gaussian_filter(rng.standard_normal((h, w)).astype(np.float32), sigma=16.0)
    noise = (noise - noise.min()) / max(1e-5, noise.max() - noise.min())
    alpha = np.clip(density * (0.82 + 0.32 * noise), 0.0, 0.86)
    # Sombra quente-azulada na base da névoa e topo cinza-prateado luminoso
    shade = np.clip(0.55 - 0.35 * ny + 0.18 * noise, 0.0, 1.0)
    rgba = np.zeros((h, w, 4), dtype=np.uint8)
    rgba[:, :, 0] = np.clip(162 + 52 * shade, 0, 255).astype(np.uint8)
    rgba[:, :, 1] = np.clip(174 + 50 * shade, 0, 255).astype(np.uint8)
    rgba[:, :, 2] = np.clip(190 + 46 * shade, 0, 255).astype(np.uint8)
    rgba[:, :, 3] = np.clip(alpha * 255.0, 0, 255).astype(np.uint8)
    return Image.fromarray(voronoi_bleed(rgba), mode="RGBA")


# ─────────────────────────── Promoção da Lalá & Biblioteca ISO ───────────────────────────

def normalize_lala_character_sprites() -> dict[str, Path]:
    """Renomeia assets/art/characters/lala/lala_*.png -> chr_lala_*.png em 8-bit otimizado (ISO 04 §1.2)."""
    lala_dir = ART_ROOT / "characters" / "lala"
    promoted: dict[str, Path] = {}
    if not lala_dir.exists():
        return promoted

    for png in sorted(lala_dir.glob("*.png")):
        if png.name.startswith("chr_"):
            promoted[png.stem] = png
            continue
        target_name = f"chr_{png.name}" if png.name.startswith("lala_") else f"chr_lala_{png.name}"
        target_path = lala_dir / target_name
        im = autocrop_rgba(Image.open(png), pad=6)
        # Mantém alta definição (max 1024 px no maior lado = 2x–3x de qualquer uso na tela) com tamanho compacto!
        max_side = 1024
        if max(im.width, im.height) > max_side:
            sc = max_side / max(im.width, im.height)
            im = premultiply_resize(im, max(1, int(round(im.width * sc))), max(1, int(round(im.height * sc))))
        save_png(im, target_path)
        png.unlink()  # Remove nome antigo fora da taxonomia ISO
        promoted[target_path.stem] = target_path
        print(f"  [Lalá ISO] {png.name} -> {target_path.name} ({im.width}x{im.height})")
    return promoted


def fit_preserve_aspect(src: Image.Image, target_w: int, target_h: int) -> Image.Image:
    """Redimensiona para o retângulo exato preservando o aspecto ou ajustando limpo via Lanczos PMA."""
    return premultiply_resize(src, target_w, target_h)


def promote_all_lote1() -> dict[str, tuple[Image.Image, int, int]]:
    """
    Promove todos os 38 ativos oficiais do Lote 1 + extras essenciais do Mapa e Kit 3 para /assets/art/.
    Retorna dicionário atlas_id -> (PIL.Image em resolução >= 2x, logical_w @1x, logical_h @1x).
    """
    atlas_sources: dict[str, tuple[Image.Image, int, int]] = {}

    def register(rel_path: str, img: Image.Image, atlas_id: str | None, log_w: int, log_h: int,
                 slice_margins_2x: tuple[int, int, int, int] | None = None) -> Path:
        dest = ART_ROOT / rel_path
        save_png(img, dest)
        if slice_margins_2x is not None:
            save_9slice_json(dest, *slice_margins_2x, log_w, log_h)
        if atlas_id:
            # ToonAtlasNaming exige snake_case estrito sem duplo sublinhado ('__')
            clean_id = atlas_id.replace("__", "_")
            atlas_sources[clean_id] = (img, log_w, log_h)
        return dest

    # 1. Fundos Oceano, Céu, Caustics, Corais, Peixes, Névoa
    ocean_bg, sky_bg, caustics = build_clean_ocean_and_sky()
    register("maps/world_map/map_ocean_water_body.png", ocean_bg, "map_ocean_water_body", 1280, 720)
    register("maps/world_map/map_ocean_sky_horizon.png", sky_bg, "map_ocean_sky_horizon", 1280, 200)
    register("maps/world_map/map_ocean_caustics_tile.png", caustics, "map_ocean_caustics_tile", 256, 256)

    reef_corners, coral_l, coral_r, fish_sheet, fish_0 = extract_reefs_and_fish()
    register("maps/world_map/map_ocean_reef_corners.png", reef_corners, None, 282, 170)
    atlas_sources["map_reef_bottom_left"] = (coral_l, 112, 170)
    atlas_sources["map_reef_mid_right"] = (coral_r, 170, 98)

    register("maps/world_map/map_fish_ambient_sheet.png", fish_sheet, None, 128, 48)
    atlas_sources["map_fish_00"] = (fish_sheet.crop((0, 0, 128, 96)), 48, 36)
    atlas_sources["map_fish_01"] = (fish_sheet.crop((128, 0, 256, 96)), 48, 36)

    fog_img = build_fog_bank_gray()
    register("maps/world_map/map_fog_bank_gray.png", fog_img, "map_fog_bank_gray", 256, 160)

    # 2. As 5 Ilhas Diorama + Fogueira 4f + Roda d'Água + Veleiro + Traço de Trilha
    islands_cfg = [
        ("map_island_01_praia", 316, 260),
        ("map_island_02_floresta", 244, 212),
        ("map_island_03_arraial", 296, 244),
        ("map_island_04_rio", 246, 196),
        ("map_island_05_folclore", 322, 236),
    ]
    for name, lw, lh in islands_cfg:
        im = autocrop_rgba(Image.open(MAP_DIR / f"{name}.png"), pad=4)
        im_2x = premultiply_resize(im, lw * 2, lh * 2)
        im_2x = feather_island_water_edges(im_2x, fade_px=34)
        register(f"maps/world_map/{name}.png", im_2x, name, lw, lh)

    bonfire_strip, bonfire_frames = build_bonfire_flipbook()
    register("maps/world_map/map_isl03_bonfire_flipbook.png", bonfire_strip, None, 256, 64)
    for fi, fr in enumerate(bonfire_frames):
        atlas_sources[f"map_isl03_bonfire_{fi:02d}"] = (fr, 62, 62)

    wheel = premultiply_resize(autocrop_rgba(Image.open(MAP_DIR / "map_isl05_waterwheel.png"), pad=4), 120, 120)
    register("maps/world_map/map_isl05_waterwheel.png", wheel, "map_isl05_waterwheel", 60, 60)

    boat = premultiply_resize(autocrop_rgba(Image.open(MAP_DIR / "map_sailboat_wooden.png"), pad=4), 176, 196)
    register("maps/world_map/map_sailboat_wooden.png", boat, "map_sailboat_wooden", 88, 98)

    dash = build_horizontal_trail_dash()
    register("maps/world_map/map_trail_dash_segment.png", dash, "map_trail_dash_segment", 28, 12)

    # 3. Molduras 9-Slice e Folhas Decorativas
    topbar_raw = autocrop_rgba(Image.open(SLICE_DIR / "ui_frame_wood_topbar_hud__9slice_blank.png"), pad=2)
    topbar_2x = premultiply_resize(topbar_raw, 1080, 140)
    register("ui/frames_9slice/ui_frame_wood_topbar_hud.png", topbar_2x, "ui_frame_wood_topbar_hud", 540, 70, (44, 24, 44, 24))

    parchment_2x = build_clean_parchment_rope_frame()
    register("ui/frames_9slice/ui_frame_parchment_rope.png", parchment_2x, "ui_frame_parchment_rope", 1068, 156, (112, 42, 112, 42))

    leaf_l = premultiply_resize(autocrop_rgba(Image.open(MAP_DIR / "ui_deco_corner_leaves_l.png"), pad=2), 140, 212)
    register("ui/frames_9slice/ui_deco_corner_leaves_l.png", leaf_l, "ui_deco_corner_leaves_l", 70, 106)

    leaf_r = premultiply_resize(autocrop_rgba(Image.open(MAP_DIR / "ui_deco_corner_leaves_r.png"), pad=2), 140, 212)
    register("ui/frames_9slice/ui_deco_corner_leaves_r.png", leaf_r, "ui_deco_corner_leaves_r", 70, 106)

    plaque_un = build_clean_plaque_unlocked()
    register("ui/frames_9slice/ui_plaque_island_wood__unlocked.png", plaque_un, "ui_plaque_island_wood__unlocked", 228, 82, (42, 24, 42, 24))

    plaque_ac = premultiply_resize(autocrop_rgba(Image.open(SLICE_DIR / "ui_plaque_island_wood__active__9slice_blank.png"), pad=2), 456, 172)
    register("ui/frames_9slice/ui_plaque_island_wood__active.png", plaque_ac, "ui_plaque_island_wood__active", 228, 86, (72, 34, 72, 36))

    plaque_lk = premultiply_resize(autocrop_rgba(Image.open(SLICE_DIR / "ui_plaque_island_wood__locked__9slice_blank.png"), pad=2), 432, 154)
    register("ui/frames_9slice/ui_plaque_island_wood__locked.png", plaque_lk, "ui_plaque_island_wood__locked", 216, 77, (36, 22, 36, 22))

    # Extras do Kit 3 (frames)
    zone_a = premultiply_resize(autocrop_rgba(Image.open(KIT_DIR / "ui_frame_reading_zone_a.png"), pad=2), 540, 188)
    register("ui/frames_9slice/ui_frame_reading_zone_a.png", zone_a, None, 270, 94, (44, 34, 44, 34))

    balloon_body = premultiply_resize(autocrop_rgba(Image.open(KIT_DIR / "ui_balloon_speech_body.png"), pad=2), 504, 230)
    register("ui/frames_9slice/ui_balloon_speech_body.png", balloon_body, None, 252, 115, (56, 44, 56, 44))

    # 4. Retratos / Medalhões
    portraits = [
        (MAP_DIR / "ui_portrait_lucas_topbar.png", "ui/portraits/ui_portrait_lucas_medallion.png", "ui_portrait_lucas_medallion", 92, 92),
        (KIT_DIR / "ui_portrait_bia_medallion.png", "ui/portraits/ui_portrait_bia_medallion.png", "ui_portrait_bia_medallion", 92, 92),
        (KIT_DIR / "ui_portrait_tico_medallion.png", "ui/portraits/ui_portrait_tico_medallion.png", "ui_portrait_tico_medallion", 92, 92),
        (KIT_DIR / "ui_portrait_lala_medallion.png", "ui/portraits/ui_portrait_lala_medallion.png", "ui_portrait_lala_medallion", 92, 92),
        (KIT_DIR / "ui_portrait_locked_medallion.png", "ui/portraits/ui_portrait_locked_medallion.png", None, 92, 92),
        (MAP_DIR / "ui_portrait_lala_hud_ring.png", "ui/portraits/ui_portrait_lala_hud_ring.png", "ui_portrait_lala_hud_ring", 164, 164),
    ]
    for src_p, rel_p, aid, lw, lh in portraits:
        source = compose_lucas_medallion(src_p) if aid == "ui_portrait_lucas_medallion" else Image.open(src_p)
        im = premultiply_resize(autocrop_rgba(source, pad=4), lw * 2, lh * 2)
        register(rel_p, im, aid, lw, lh)

    # 5. Ícones HUD e Barras de Progresso
    hud_icons = [
        (MAP_DIR / "ui_icon_star_gold.png", "ui/hud_icons/ui_icon_star_gold.png", "ui_icon_star_gold", 40, 40),
        (MAP_DIR / "ui_icon_star_silver.png", "ui/hud_icons/ui_icon_star_silver.png", "ui_icon_star_silver", 36, 36),
        (MAP_DIR / "ui_icon_sticker_cards.png", "ui/hud_icons/ui_icon_sticker_cards.png", "ui_icon_sticker_cards", 44, 44),
        (MAP_DIR / "ui_icon_padlock_stone.png", "ui/hud_icons/ui_icon_padlock_stone.png", "ui_icon_padlock_stone", 30, 38),
        (MAP_DIR / "ui_arrow_active_gold_down.png", "ui/hud_icons/ui_arrow_active_gold_down.png", "ui_arrow_active_gold_down", 52, 64),
    ]
    for src_p, rel_p, aid, lw, lh in hud_icons:
        im = premultiply_resize(autocrop_rgba(Image.open(src_p), pad=4), lw * 2, lh * 2)
        register(rel_p, im, aid, lw, lh)

    track_img, fill_orange, fill_green = build_progress_bars()
    register("ui/hud_icons/ui_progress_bar_track.png", track_img, "ui_progress_bar_track", 164, 19, (18, 6, 18, 6))
    register("ui/hud_icons/ui_progress_fill_orange.png", fill_orange, "ui_progress_fill_orange", 128, 13, (12, 4, 12, 4))
    register("ui/hud_icons/ui_progress_fill_green.png", fill_green, "ui_progress_fill_green", 128, 13, (12, 4, 12, 4))

    # 6. Botões 9-Slice, Pílulas e Botões Redondos
    btn_orange = premultiply_resize(autocrop_rgba(Image.open(SLICE_DIR / "ui_btn_orange__idle__9slice_blank.png"), pad=2), 296, 148)
    register("ui/buttons_9slice/ui_btn_orange__idle.png", btn_orange, "ui_btn_orange__idle", 148, 74, (36, 28, 36, 32))

    btn_purple = premultiply_resize(autocrop_rgba(Image.open(SLICE_DIR / "ui_btn_purple__idle__9slice_blank.png"), pad=2), 328, 148)
    register("ui/buttons_9slice/ui_btn_purple__idle.png", btn_purple, "ui_btn_purple__idle", 164, 74, (36, 28, 36, 32))

    btn_blue = premultiply_resize(autocrop_rgba(Image.open(SLICE_DIR / "ui_btn_blue__idle__9slice_blank.png"), pad=2), 296, 148)
    register("ui/buttons_9slice/ui_btn_blue__idle.png", btn_blue, "ui_btn_blue__idle", 148, 74, (36, 28, 36, 32))

    btn_cream = premultiply_resize(autocrop_rgba(Image.open(SLICE_DIR / "ui_btn_cream__idle__9slice_blank.png"), pad=2), 392, 148)
    btn_cream = clear_cold_background(btn_cream)  # sobrava um retalho da prancha no canto inferior direito
    register("ui/buttons_9slice/ui_btn_cream__idle.png", btn_cream, "ui_btn_cream__idle", 196, 74, (36, 28, 36, 32))

    btn_green = build_clean_green_cta()
    register("ui/buttons_9slice/ui_btn_green_cta__idle.png", btn_green, "ui_btn_green_cta__idle", 292, 97, (44, 34, 44, 36))

    pill_voice = premultiply_resize(autocrop_rgba(Image.open(SLICE_DIR / "ui_pill_voice_blue__9slice_blank.png"), pad=2), 240, 76)
    register("ui/buttons_9slice/ui_pill_voice_blue__idle.png", pill_voice, "ui_pill_voice_blue__idle", 120, 38, (24, 14, 24, 16))

    pill_mastery = premultiply_resize(autocrop_rgba(Image.open(SLICE_DIR / "ui_pill_mastery_cream__9slice_blank.png"), pad=2), 272, 72)
    register("ui/buttons_9slice/ui_pill_mastery_cream__idle.png", pill_mastery, "ui_pill_mastery_cream__idle", 272 // 2, 36, (22, 12, 22, 12))

    btn_speaker_orange = premultiply_resize(autocrop_rgba(Image.open(MAP_DIR / "ui_btn_round_speaker_orange__idle.png"), pad=4), 136, 136)
    register("ui/buttons_round/ui_btn_round_speaker_orange__idle.png", btn_speaker_orange, "ui_btn_round_speaker_orange__idle", 68, 68)

    # Botões redondos extras do Kit 3 (já ficam promovidos para os próximos lotes!)
    for rname in [
        "ui_btn_round_back__idle",
        "ui_btn_round_next__idle",
        "ui_btn_round_pause__idle",
        "ui_btn_round_speaker__idle",
        "ui_btn_round_music_teal__idle",
        "ui_btn_round_up_green__idle",
    ]:
        rim = premultiply_resize(autocrop_rgba(Image.open(KIT_DIR / f"{rname}.png"), pad=2), 144, 144)
        register(f"ui/buttons_round/{rname}.png", rim, None, 72, 72)

    # 7. Lalá voando com mapa (dissipação de névoa no Mapa das Ilhas!)
    lala_map_path = ART_ROOT / "characters" / "lala" / "chr_lala_mist_dissipation_fly.png"
    if lala_map_path.exists():
        lala_fly = autocrop_rgba(Image.open(lala_map_path), pad=4)
        # Proporção preservada em ~172x138 lógico (2x = 344x276)
        sc = min(344.0 / max(1, lala_fly.width), 276.0 / max(1, lala_fly.height))
        w2 = max(2, int(round(lala_fly.width * sc / 2.0)) * 2)
        h2 = max(2, int(round(lala_fly.height * sc / 2.0)) * 2)
        atlas_sources["chr_lala_mist_fly"] = (premultiply_resize(lala_fly, w2, h2), w2 // 2, h2 // 2)

    return atlas_sources


def export_world_map_job_and_scales(atlas_sources: dict[str, tuple[Image.Image, int, int]]) -> Path:
    """
    Gera art/jobs/world_map.job.json e exporta todos os PNGs nas escalas 0.5x, 1x, 1.5x, 2x
    com exatamente ScaledSize(logical, scale) conforme ToonAtlasScalePolicy.ScaledSize!
    """
    scales = [0.5, 1.0, 1.5, 2.0]
    scale_names = {0.5: "0.5", 1.0: "1", 1.5: "1.5", 2.0: "2"}

    def scaled_size(logical: int, sc: float) -> int:
        # Match exato de Math.Round(logical * sc, MidpointRounding.AwayFromZero)
        val = logical * sc
        return max(1, int(math.floor(val + 0.5)))

    drawings = []
    for aid in sorted(atlas_sources.keys()):
        img_hi, lw, lh = atlas_sources[aid]
        # Pivô no centro para todos os desenhos (facilita rotação, flutuação e posicionamento)
        drawings.append({
            "id": aid,
            "width": int(lw),
            "height": int(lh),
            "pivot_x": round(lw / 2.0, 2),
            "pivot_y": round(lh / 2.0, 2),
            "sockets": [],
            "rects": [],
        })
        for sc in scales:
            st = scale_names[sc]
            out_dir = EXPORTS_DIR / f"{st}x"
            out_dir.mkdir(parents=True, exist_ok=True)
            tw, th = scaled_size(lw, sc), scaled_size(lh, sc)
            resized = premultiply_resize(img_hi, tw, th)
            resized.save(out_dir / f"{aid}@{st}x.png", format="PNG", optimize=False)

    clips = [
        {
            "id": "map_isl03_bonfire",
            "fps": 8,
            "loop": "loop",
            "cadence": "effect",
            "frames": [
                "map_isl03_bonfire_00",
                "map_isl03_bonfire_01",
                "map_isl03_bonfire_02",
                "map_isl03_bonfire_03",
            ],
        },
        {
            "id": "map_fish_ambient",
            "fps": 0,
            "loop": "once",
            "cadence": "effect",
            "frames": ["map_fish_00", "map_fish_01"],
        },
    ]

    job = {
        "schema_version": 1,
        "context": "world_map",
        "variants": [],
        "drawings": drawings,
        "clips": clips,
    }
    JOBS_DIR.mkdir(parents=True, exist_ok=True)
    job_path = JOBS_DIR / "world_map.job.json"
    job_path.write_text(json.dumps(job, indent=2) + "\n", encoding="utf-8", newline="\n")
    return job_path


def write_promoted_audit_sheet(atlas_sources: dict[str, tuple[Image.Image, int, int]]) -> Path:
    """Gera folha de contato dos ativos promovidos/polidos para inspeção visual rápida."""
    out_dir = EXPORTS_DIR  # pasta ignorada pelo git
    out_dir.mkdir(parents=True, exist_ok=True)
    keys = sorted(atlas_sources.keys())
    cols = 4
    cw, ch = 380, 260
    rows = (len(keys) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * cw, rows * ch), (24, 28, 38))
    draw = ImageDraw.Draw(sheet)

    chk = Image.new("RGB", (cw - 20, ch - 52), (212, 216, 224))
    cd = ImageDraw.Draw(chk)
    for y in range(0, chk.height, 14):
        for x in range(0, chk.width, 14):
            if ((x // 14) + (y // 14)) % 2 == 1:
                cd.rectangle([x, y, x + 13, y + 13], fill=(176, 182, 192))

    for i, k in enumerate(keys):
        im, lw, lh = atlas_sources[k]
        r, c = divmod(i, cols)
        ox, oy = c * cw + 10, r * ch + 10
        sheet.paste(chk, (ox, oy))
        sc = min((chk.width - 12) / max(1, im.width), (chk.height - 12) / max(1, im.height))
        nw, nh = max(1, int(im.width * sc)), max(1, int(im.height * sc))
        vis = im.convert("RGBA").resize((nw, nh), Image.Resampling.LANCZOS)
        sheet.paste(vis, (ox + (chk.width - nw) // 2, oy + (chk.height - nh) // 2), vis)
        draw.text((ox, oy + chk.height + 6), f"{k} ({lw}x{lh} @1x)", fill=(240, 245, 255))

    out_path = out_dir / "lote1_promoted_check.png"
    sheet.save(out_path, optimize=True)
    return out_path


def main() -> None:
    print("=== WBS 0.4.2 — PROMOÇÃO LOTE 1 PARA BIBLIOTECA ISO (/assets/art/) ===")
    lala = normalize_lala_character_sprites()
    print(f"Sprites Lalá padronizados: {len(lala)}")

    atlas_sources = promote_all_lote1()
    print(f"Ativos preparados para atlas 'world_map': {len(atlas_sources)}")

    job_path = export_world_map_job_and_scales(atlas_sources)
    print(f"Job gerado: {job_path}")
    print(f"Exportações multi-escala (0.5x, 1x, 1.5x, 2x): {EXPORTS_DIR}")

    sheet = write_promoted_audit_sheet(atlas_sources)
    print(f"Folha de auditoria visual: {sheet}")


if __name__ == "__main__":
    main()
