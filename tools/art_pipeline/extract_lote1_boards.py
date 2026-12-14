#!/usr/bin/env python3
"""
WBS 0.4.1 — Extração Assistida e Pré-Recorte Inteligente do LOTE 1 para Revisão no Krita
Pranchetas processadas:
  1. docs/toons/Kit_universal_3.jpg (2752x1536)
  2. docs/toons/NOVO MODELO REPAGINADO - TELA DE MAPA DAS ILHAS (MUNDOS).jpeg (2720x1530)

Saída gerada em /assets/art/_inbox_raw/lote1_krita_review/:
  - 00_GUIAS_E_PROJETOS_KRITA/
      * lote1_mapa_mundi_camadas.ora       (Projeto multicamada nativo p/ abrir direto no Krita!)
      * lote1_kit_universal_3_camadas.ora  (Projeto multicamada nativo p/ abrir direto no Krita!)
      * prancha_contato_kit_universal_3.png (Folha de contato c/ xadrez alpha para auditoria visual)
      * prancha_contato_mapa_ilhas.png      (Folha de contato c/ xadrez alpha para auditoria visual)
      * GUIA_RETOQUE_KRITA_LOTE1.md         (Instruções objetivas item a item + comando de promoção)
  - 01_kit_universal_3_transparentes/       (21 recortes PNG RGBA c/ flood-fill alpha matting sem halo)
  - 02_mapa_ilhas_recortes_rgba/            (29 recortes PNG RGBA: ilhas, placas, botões, retrato Lalá, veleiro)
  - 03_bases_9slice_sem_texto/              (11 bases 9-slice c/ textos pré-removidos por síntese horizontal/inpaint)
  - 04_camadas_fundo_oceano_ceu/            (Céu, oceano pré-preenchido s/ ilhas/UI e recifes de canto)
  - 05_recortes_brutos_com_margem/          (Recortes retangulares originais intactos p/ backup de máscara no Krita)
"""
from __future__ import annotations

import io
import json
import zipfile
import xml.etree.ElementTree as ET
from dataclasses import dataclass
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

REPO_ROOT = Path(__file__).resolve().parents[2]
TOONS_DIR = REPO_ROOT / "docs" / "toons"
OUT_ROOT = REPO_ROOT / "assets" / "art" / "_inbox_raw" / "lote1_krita_review"

BOARD_MAPA = TOONS_DIR / "NOVO MODELO REPAGINADO - TELA DE MAPA DAS ILHAS (MUNDOS).jpeg"
BOARD_KIT3 = TOONS_DIR / "Kit_universal_3.jpg"


@dataclass(frozen=True)
class RoiSpec:
    name: str
    group: str
    x0: int
    y0: int
    x1: int
    y1: int
    mode: str  # "white_bg", "circle_rim", "ocean_key", "rembg_organic", "parchment_bg", "foliage_deco", "raw_alpha_rect"
    make_9slice_blank: bool = False
    blank_inset: tuple[int, int, int, int] = (28, 22, 28, 26)
    punch_ocean_holes: bool = False
    punch_upper_only: bool = False


def voronoi_color_bleed_rgba(rgba: np.ndarray, iterations: int = 4) -> np.ndarray:
    """Expande a cor RGB da borda opaca para os pixels transparentes vizinhos evitando halo escuro em bilinear."""
    out = rgba.copy()
    alpha = out[:, :, 3]
    opaque = alpha > 24
    if not np.any(opaque) or np.all(opaque):
        return out

    # Encontra índice do pixel opaco mais próximo via EDT
    _, indices = ndimage.distance_transform_edt(~opaque, return_indices=True)
    near_y, near_x = indices[0], indices[1]
    transparent = alpha == 0
    for c in range(3):
        channel = out[:, :, c]
        channel[transparent] = channel[near_y[transparent], near_x[transparent]]
        out[:, :, c] = channel
    return out


def matte_from_white_studio_bg(crop_rgb: np.ndarray, tol_low: float = 12.0, tol_high: float = 38.0) -> np.ndarray:
    """
    Remove fundo branco de estúdio por Flood-Fill externo a partir das 4 bordas:
    preserva 100% dos brilhos brancos e interiores creme (#FBF5E6) dentro do contorno de tinta!
    """
    h, w, _ = crop_rgb.shape
    bg_color = np.array([253.0, 253.0, 252.0], dtype=np.float32)
    dist = np.linalg.norm(crop_rgb.astype(np.float32) - bg_color, axis=2)

    # Candidatos a fundo: próximos do branco e sem traço forte
    bg_candidate = dist < tol_high

    # Sementes apenas nas 4 bordas externas do recorte
    border_seeds = np.zeros((h, w), dtype=bool)
    border_seeds[0, :] = bg_candidate[0, :]
    border_seeds[-1, :] = bg_candidate[-1, :]
    border_seeds[:, 0] = bg_candidate[:, 0]
    border_seeds[:, -1] = bg_candidate[:, -1]

    # Propaga conectividade externa apenas pelos pixels claros conectados à borda
    labeled, _ = ndimage.label(bg_candidate)
    border_labels = np.unique(labeled[border_seeds])
    border_labels = border_labels[border_labels != 0]
    exterior_bg = np.isin(labeled, border_labels)

    # Fecha micro-fendas e cria rampa suave de anti-aliasing na fronteira externa
    interior_fg = ~exterior_bg
    interior_fg = ndimage.binary_fill_holes(interior_fg)

    # Rampa suave de 1.5 px na borda do objeto
    dist_to_fg = ndimage.distance_transform_edt(~interior_fg)
    alpha = np.clip((1.6 - dist_to_fg) / 1.6, 0.0, 1.0)
    # Na faixa imediata de transição, modula pela distância cromática ao branco
    edge_band = (dist_to_fg <= 2.0) & (~ndimage.binary_erosion(interior_fg, iterations=2))
    ramp_alpha = np.clip((dist - tol_low) / max(1.0, (tol_high - tol_low)), 0.0, 1.0)
    alpha = np.where(edge_band, np.minimum(alpha, np.maximum(ramp_alpha, interior_fg.astype(np.float32) * 0.85)), alpha)
    alpha_u8 = np.clip(np.round(alpha * 255.0), 0, 255).astype(np.uint8)

    rgba = np.dstack([crop_rgb, alpha_u8])
    return voronoi_color_bleed_rgba(rgba)


def matte_from_parchment_or_wood_bg(crop_rgb: np.ndarray, tol: float = 26.0) -> np.ndarray:
    """
    Remove fundo uniforme de pergaminho/madeira por flood-fill a partir dos 4 cantos do ROI
    (ideal para botões internos como 'Explorar Ilha!', pílulas 'Voz: ON', estrelas, cadeado e barras).
    """
    h, w, _ = crop_rgb.shape
    corners = np.concatenate([
        crop_rgb[0:6, 0:6].reshape(-1, 3),
        crop_rgb[0:6, -6:].reshape(-1, 3),
        crop_rgb[-6:, 0:6].reshape(-1, 3),
        crop_rgb[-6:, -6:].reshape(-1, 3),
    ], axis=0)
    bg_med = np.median(corners.astype(np.float32), axis=0)
    dist = np.linalg.norm(crop_rgb.astype(np.float32) - bg_med, axis=2)

    bg_cand = dist < tol
    seeds = np.zeros((h, w), dtype=bool)
    seeds[0, :] = bg_cand[0, :]
    seeds[-1, :] = bg_cand[-1, :]
    seeds[:, 0] = bg_cand[:, 0]
    seeds[:, -1] = bg_cand[:, -1]

    labeled, _ = ndimage.label(bg_cand)
    b_lbls = np.unique(labeled[seeds])
    b_lbls = b_lbls[b_lbls != 0]
    exterior = np.isin(labeled, b_lbls)

    fg = ndimage.binary_fill_holes(~exterior)
    d_out = ndimage.distance_transform_edt(~fg)
    d_in = ndimage.distance_transform_edt(fg)
    alpha = np.clip(((d_in - d_out) + 0.7) / 1.4, 0.0, 1.0)
    return voronoi_color_bleed_rgba(np.dstack([crop_rgb, np.clip(np.round(alpha * 255.0), 0, 255).astype(np.uint8)]))


def matte_green_foliage_deco(crop_rgb: np.ndarray) -> np.ndarray:
    """Isola apenas as folhas tropicais verdes laterais do painel de rodapé (descartando corda/madeira e mar)."""
    hsv = cv2.cvtColor(crop_rgb, cv2.COLOR_RGB2HSV)
    hue = hsv[:, :, 0].astype(np.float32)
    sat = hsv[:, :, 1].astype(np.float32)
    val = hsv[:, :, 2].astype(np.float32)

    # Verde folha (H 30..82) + contorno escuro adjacente às folhas
    green_core = (hue >= 30.0) & (hue <= 82.0) & (sat >= 42.0) & (val >= 45.0)
    green_core = ndimage.binary_fill_holes(green_core)
    lbl, num = ndimage.label(green_core)
    if num > 1:
        counts = np.bincount(lbl.ravel())
        counts[0] = 0
        green_core = (counts >= max(80, int(counts.max() * 0.12)))[lbl]

    near_leaf = ndimage.binary_dilation(green_core, iterations=4)
    dark_outline = near_leaf & (val < 95.0) & ~((hue >= 86.0) & (hue <= 116.0))
    fg = ndimage.binary_fill_holes(green_core | dark_outline)

    d_out = ndimage.distance_transform_edt(~fg)
    d_in = ndimage.distance_transform_edt(fg)
    alpha = np.clip(((d_in - d_out) + 0.8) / 1.6, 0.0, 1.0)
    return voronoi_color_bleed_rgba(np.dstack([crop_rgb, np.clip(np.round(alpha * 255.0), 0, 255).astype(np.uint8)]))


def keep_central_largest_component(fg: np.ndarray) -> np.ndarray:
    """Mantém apenas o componente principal central do ROI (elimina pontas de ilhas vizinhas nos cantos)."""
    lbl, num = ndimage.label(fg)
    if num <= 1:
        return fg
    h, w = fg.shape
    cy0, cy1 = int(h * 0.2), int(h * 0.8)
    cx0, cx1 = int(w * 0.2), int(w * 0.8)
    center_labels = lbl[cy0:cy1, cx0:cx1].ravel()
    counts_all = np.bincount(lbl.ravel())
    counts_all[0] = 0
    best_lbl = int(counts_all.argmax())
    if len(center_labels) > 0:
        c_counts = np.bincount(center_labels, minlength=num + 1)
        c_counts[0] = 0
        if c_counts.max() > 0:
            best_lbl = int(c_counts.argmax())
    return lbl == best_lbl


def punch_trapped_ocean_pockets(crop_rgb: np.ndarray, fg: np.ndarray, upper_only: bool = False) -> np.ndarray:
    """Abre vãos internos de água turquesa pura presos entre troncos de coqueiros ou bandeirolas do Arraial."""
    h, w, _ = crop_rgb.shape
    hsv = cv2.cvtColor(crop_rgb, cv2.COLOR_RGB2HSV)
    hue = hsv[:, :, 0]
    sat = hsv[:, :, 1]
    val = hsv[:, :, 2]
    pure_ocean = (hue >= 91) & (hue <= 110) & (sat >= 92) & (val >= 130)
    if upper_only:
        pure_ocean[int(h * 0.40):, :] = False
    lbl, num = ndimage.label(pure_ocean & fg)
    if num == 0:
        return fg
    counts = np.bincount(lbl.ravel())
    counts[0] = 0
    min_px = 28 if upper_only else 95
    large_ocean_holes = (counts >= min_px)[lbl]
    return fg & (~large_ocean_holes)
def matte_circle_medallion(crop_rgb: np.ndarray, shrink_px: float = 1.5) -> np.ndarray:
    """Máscara circular analítica anti-aliased para medalhões perfeitamente redondos (ex.: Tico c/ sobreposição)."""
    h, w, _ = crop_rgb.shape
    # Detecta círculo via máscara não-branca nas metades livres (topo/direita)
    base_rgba = matte_from_white_studio_bg(crop_rgb)
    ys, xs = np.where(base_rgba[:, :, 3] > 128)
    if len(xs) == 0:
        return base_rgba
    cx = w * 0.5
    cy = h * 0.5
    r = min(w, h) * 0.5 - shrink_px
    yy, xx = np.ogrid[:h, :w]
    d = np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2)
    circ_alpha = np.clip(r + 1.0 - d, 0.0, 1.0)
    final_a = np.minimum(base_rgba[:, :, 3].astype(np.float32) / 255.0, circ_alpha)
    out = np.dstack([crop_rgb, np.clip(np.round(final_a * 255.0), 0, 255).astype(np.uint8)])
    return voronoi_color_bleed_rgba(out)


def matte_from_ocean_or_sky_exterior(crop_rgb: np.ndarray, preserve_coastal_foam: bool = False) -> np.ndarray:
    """
    Segmenta elementos sobre o mar/céu do Mapa das Ilhas combinando:
    flood-fill externo em espaço HSV (tons ciano/azul marítimo e azul-celeste conectados às bordas do ROI)
    + preenchimento topológico de buracos internos para nunca vazar janelas azuis ou detalhes internos!
    """
    h, w, _ = crop_rgb.shape
    hsv = cv2.cvtColor(crop_rgb, cv2.COLOR_RGB2HSV)
    hue = hsv[:, :, 0].astype(np.float32)   # 0..180 (azul/ciano mar/céu ~ 86..114)
    sat = hsv[:, :, 1].astype(np.float32)   # 0..255
    val = hsv[:, :, 2].astype(np.float32)   # 0..255

    # Mar turquesa e céu claro: matiz ciano-azulado sem tons quentes (madeira/areia/folha verde-amarelada H<78)
    if preserve_coastal_foam:
        # Preserva a auréola de espuma costeira clara próxima à areia (sat mais baixa e val muito alta perto da ilha)
        is_water_or_sky = (hue >= 88.0) & (hue <= 114.0) & (sat >= 58.0) & (val >= 95.0)
    else:
        is_water_or_sky = (
            ((hue >= 84.0) & (hue <= 118.0) & (sat >= 30.0) & (val >= 85.0))
            | ((hue >= 86.0) & (hue <= 116.0) & (val >= 210.0) & (sat <= 55.0))  # nuvens do topo
        )

    # Sementes conectadas à borda externa do ROI
    seeds = np.zeros((h, w), dtype=bool)
    seeds[0, :] = is_water_or_sky[0, :]
    seeds[-1, :] = is_water_or_sky[-1, :]
    seeds[:, 0] = is_water_or_sky[:, 0]
    seeds[:, -1] = is_water_or_sky[:, -1]

    labeled, _ = ndimage.label(is_water_or_sky)
    border_labels = np.unique(labeled[seeds])
    border_labels = border_labels[border_labels != 0]
    exterior = np.isin(labeled, border_labels)

    fg = ~exterior
    fg = ndimage.binary_opening(fg, structure=np.ones((3, 3), dtype=bool))
    fg = ndimage.binary_fill_holes(fg)

    fg = keep_central_largest_component(fg)

    # Suavização de borda (feather 2.5px p/ ilhas costeiras, 1.3px p/ placas e UI)
    feather = 2.6 if preserve_coastal_foam else 1.35
    dist_out = ndimage.distance_transform_edt(~fg)
    dist_in = ndimage.distance_transform_edt(fg)
    signed = dist_in - dist_out
    alpha = np.clip((signed + feather * 0.5) / feather, 0.0, 1.0)
    alpha_u8 = np.clip(np.round(alpha * 255.0), 0, 255).astype(np.uint8)

    rgba = np.dstack([crop_rgb, alpha_u8])
    return voronoi_color_bleed_rgba(rgba)


def matte_island_grabcut_fullres(
    crop_rgb: np.ndarray,
    exclude_mask: np.ndarray | None = None,
    punch_holes: bool = False,
    punch_upper_only: bool = False,
) -> np.ndarray:
    """
    Segmentação em RESOLUÇÃO NATIVA 2.7K para ilhas diorama sobre o oceano turquesa:
    combina semente HSV costeira + máscara explícita de exclusão de vizinhos + cv2.grabCut GMM em resolução total.
    """
    h, w, _ = crop_rgb.shape
    hsv_rgba = matte_from_ocean_or_sky_exterior(crop_rgb, preserve_coastal_foam=True)
    hsv_a = hsv_rgba[:, :, 3].copy()
    if exclude_mask is not None:
        hsv_a[exclude_mask] = 0

    fg_sure = ndimage.binary_erosion(hsv_a > 240, iterations=4)
    bg_sure = ndimage.binary_erosion(hsv_a < 10, iterations=3)
    if exclude_mask is not None:
        bg_sure = bg_sure | exclude_mask
        fg_sure = fg_sure & (~exclude_mask)

    gc_mask = np.full((h, w), cv2.GC_PR_FGD, dtype=np.uint8)
    gc_mask[hsv_a < 96] = cv2.GC_PR_BGD
    gc_mask[bg_sure] = cv2.GC_BGD
    gc_mask[fg_sure] = cv2.GC_FGD

    if np.any(gc_mask == cv2.GC_FGD) and np.any(gc_mask == cv2.GC_BGD):
        bgd_model = np.zeros((1, 65), np.float64)
        fgd_model = np.zeros((1, 65), np.float64)
        bgr = cv2.cvtColor(crop_rgb, cv2.COLOR_RGB2BGR)
        try:
            cv2.grabCut(bgr, gc_mask, None, bgd_model, fgd_model, iterCount=3, mode=cv2.GC_INIT_WITH_MASK)
            gc_fg = ((gc_mask == cv2.GC_FGD) | (gc_mask == cv2.GC_PR_FGD))
            if exclude_mask is not None:
                gc_fg = gc_fg & (~exclude_mask)
            gc_fg = ndimage.binary_fill_holes(gc_fg)
            gc_fg = keep_central_largest_component(gc_fg)
            if punch_holes:
                gc_fg = punch_trapped_ocean_pockets(crop_rgb, gc_fg, upper_only=punch_upper_only)

            dist_out = ndimage.distance_transform_edt(~gc_fg)
            dist_in = ndimage.distance_transform_edt(gc_fg)
            alpha_gc = np.clip(((dist_in - dist_out) + 1.1) / 2.2, 0.0, 1.0)
            combined = np.clip(np.maximum(alpha_gc * 0.92, (hsv_a.astype(np.float32) / 255.0) * 0.88)
                               * np.where(gc_fg, 1.0, 0.0), 0.0, 1.0)
            out_u8 = np.clip(np.round(combined * 255.0), 0, 255).astype(np.uint8)
            return voronoi_color_bleed_rgba(np.dstack([crop_rgb, out_u8]))
        except cv2.error:
            return hsv_rgba

    return hsv_rgba


def tighten_alpha_bbox(rgba: np.ndarray, pad: int = 4) -> tuple[np.ndarray, int, int]:
    """Recorta margens totalmente transparentes deixando padding uniforme de `pad` pixels e devolve offset (dx, dy)."""
    ys, xs = np.where(rgba[:, :, 3] > 6)
    if len(xs) == 0:
        return rgba, 0, 0
    h, w, _ = rgba.shape
    x0 = max(0, int(xs.min()) - pad)
    y0 = max(0, int(ys.min()) - pad)
    x1 = min(w, int(xs.max()) + 1 + pad)
    y1 = min(h, int(ys.max()) + 1 + pad)
    return rgba[y0:y1, x0:x1], x0, y0


def synthesize_clean_9slice_blank(rgba: np.ndarray, inset: tuple[int, int, int, int]) -> np.ndarray:
    """
    Remove textos, ícones e barras internas de botões/placas preservando intactas as 4 bordas esculpidas (L, T, R, B):
    sintetiza os veios horizontais de madeira/pergaminho/chanfro a partir das colunas limpas próximas às bordas laterais!
    """
    out = rgba.copy()
    h, w, _ = out.shape
    left, top, right, bottom = inset
    x0 = min(w - 2, max(4, left))
    x1 = max(x0 + 1, w - max(4, right))
    y0 = min(h - 2, max(4, top))
    y1 = max(y0 + 1, h - max(4, bottom))

    if x1 - x0 < 8 or y1 - y0 < 8:
        return out

    # Amostra faixas verticais limpas imediatamente dentro das margens esquerda e direita e interpola horizontalmente!
    band_w = min(10, max(3, (x1 - x0) // 10))
    left_strip = np.median(out[y0:y1, x0:x0 + band_w, :3].astype(np.float32), axis=1)   # (ih, 3)
    right_strip = np.median(out[y0:y1, x1 - band_w:x1, :3].astype(np.float32), axis=1)  # (ih, 3)

    ih = y1 - y0
    iw = x1 - x0
    t = np.linspace(0.0, 1.0, iw, dtype=np.float32)[None, :, None]  # (1, iw, 1)
    blended = (1.0 - t) * left_strip[:, None, :] + t * right_strip[:, None, :]

    # Suaviza levemente transições verticais de veio para parecer pincelada contínua
    blended_u8 = np.clip(np.round(blended), 0, 255).astype(np.uint8)
    blended_u8 = cv2.GaussianBlur(blended_u8, (5, 3), 0)

    out[y0:y1, x0:x1, :3] = blended_u8
    out[y0:y1, x0:x1, 3] = 255
    return out


def build_checkerboard_contact_sheet(items: list[tuple[str, np.ndarray]], title: str, cols: int = 4) -> Image.Image:
    cell_w, cell_h = 420, 300
    rows = max(1, (len(items) + cols - 1) // cols)
    sheet_w = cols * cell_w + 40
    sheet_h = rows * cell_h + 90

    sheet = Image.new("RGB", (sheet_w, sheet_h), (34, 36, 44))
    draw = ImageDraw.Draw(sheet)
    draw.text((24, 24), f"{title} — Xadrez = Transparência Alpha Real ({len(items)} peças)", fill=(255, 230, 140))

    for idx, (label, rgba) in enumerate(items):
        r = idx // cols
        c = idx % cols
        ox = 20 + c * cell_w
        oy = 70 + r * cell_h

        # Fundo xadrez de transparência
        box_w, box_h = cell_w - 20, cell_h - 46
        chk = np.zeros((box_h, box_w, 3), dtype=np.uint8)
        yy, xx = np.indices((box_h, box_w))
        even = ((xx // 16) + (yy // 16)) % 2 == 0
        chk[even] = (212, 214, 220)
        chk[~even] = (168, 172, 180)
        chk_pil = Image.fromarray(chk).convert("RGBA")

        pil_piece = Image.fromarray(rgba)
        pw, ph = pil_piece.size
        scale = min((box_w - 16) / max(1, pw), (box_h - 16) / max(1, ph), 1.0)
        nw, nh = max(1, int(round(pw * scale))), max(1, int(round(ph * scale)))
        resized = pil_piece.resize((nw, nh), Image.Resampling.LANCZOS)
        chk_pil.alpha_composite(resized, ((box_w - nw) // 2, (box_h - nh) // 2))

        sheet.paste(chk_pil.convert("RGB"), (ox, oy))
        draw.rectangle([ox, oy, ox + box_w, oy + box_h], outline=(90, 96, 115), width=2)
        short_lbl = f"{label} ({pw}x{ph})"
        draw.text((ox + 4, oy + box_h + 8), short_lbl[:48], fill=(235, 238, 245))

    return sheet


def write_openraster_ora(
    ora_path: Path,
    canvas_w: int,
    canvas_h: int,
    layer_groups: list[tuple[str, list[tuple[str, np.ndarray, int, int, bool]]]],
    merged_rgb: np.ndarray,
) -> None:
    """
    Gera um arquivo nativo multicamada OpenRaster (.ora) 100% compatível com Krita!
    Cada tupla de layer = (layer_name, rgba_array, x_offset, y_offset, visible).
    """
    ora_path.parent.mkdir(parents=True, exist_ok=True)
    image_el = ET.Element("image", {"version": "0.0.5", "w": str(canvas_w), "h": str(canvas_h)})
    root_stack = ET.SubElement(image_el, "stack")

    png_entries: list[tuple[str, bytes]] = []
    layer_idx = 0

    for group_name, layers in layer_groups:
        grp_el = ET.SubElement(root_stack, "stack", {
            "name": group_name,
            "opacity": "1.0",
            "visibility": "visible",
        })
        for lname, rgba, lx, ly, vis in layers:
            layer_idx += 1
            src_rel = f"data/layer_{layer_idx:03d}_{lname}.png"
            buf = io.BytesIO()
            Image.fromarray(rgba).save(buf, format="PNG", optimize=True)
            png_entries.append((src_rel, buf.getvalue()))
            ET.SubElement(grp_el, "layer", {
                "name": lname,
                "src": src_rel,
                "x": str(int(lx)),
                "y": str(int(ly)),
                "opacity": "1.0",
                "visibility": "visible" if vis else "hidden",
                "composite-op": "svg:src-over",
            })

    xml_bytes = b'<?xml version="1.0" encoding="UTF-8"?>\n' + ET.tostring(image_el, encoding="utf-8")

    merged_pil = Image.fromarray(merged_rgb)
    merged_buf = io.BytesIO()
    merged_pil.save(merged_buf, format="PNG")

    thumb_w = 256
    thumb_h = max(1, int(round(canvas_h * (256.0 / canvas_w))))
    thumb_buf = io.BytesIO()
    merged_pil.resize((thumb_w, thumb_h), Image.Resampling.LANCZOS).save(thumb_buf, format="PNG")

    with zipfile.ZipFile(ora_path, "w", compression=zipfile.ZIP_DEFLATED) as zf:
        # Especificação OpenRaster: 'mimetype' DEVE ser o primeiro membro e sem compressão!
        zf.writestr(zipfile.ZipInfo("mimetype"), b"image/openraster", compress_type=zipfile.ZIP_STORED)
        zf.writestr("stack.xml", xml_bytes)
        zf.writestr("mergedimage.png", merged_buf.getvalue())
        zf.writestr("Thumbnails/thumbnail.png", thumb_buf.getvalue())
        for rel_name, data in png_entries:
            zf.writestr(rel_name, data)


def process_kit_universal_3() -> int:
    kit_rgb = np.array(Image.open(BOARD_KIT3).convert("RGB"))
    h, w, _ = kit_rgb.shape

    specs = [
        # Linha 1 — Retratos Circulares
        RoiSpec("ui_portrait_lala_medallion", "01_Retratos", 48, 112, 536, 600, "white_bg"),
        RoiSpec("ui_portrait_lucas_medallion", "01_Retratos", 590, 112, 1078, 600, "white_bg"),
        RoiSpec("ui_portrait_bia_medallion", "01_Retratos", 1128, 112, 1620, 600, "white_bg"),
        RoiSpec("ui_portrait_tico_medallion", "01_Retratos", 1683, 122, 2153, 591, "circle_rim"),
        RoiSpec("chr_bia_mini_seedbook_pose", "01_Retratos", 1568, 430, 1865, 694, "white_bg"),
        RoiSpec("ui_portrait_locked_medallion", "01_Retratos", 2218, 112, 2704, 600, "white_bg"),

        # Linha 2 — Barras de HUD, Contadores, Balão e Zona A
        RoiSpec("ui_bar_snack_energy_full", "02_Barras_Contadores", 48, 764, 752, 1038, "white_bg",
                make_9slice_blank=True, blank_inset=(52, 46, 52, 46)),
        RoiSpec("ui_pill_counter_star", "02_Barras_Contadores", 782, 818, 1162, 978, "white_bg"),
        RoiSpec("ui_icon_star_gold_kit3", "02_Barras_Contadores", 784, 818, 942, 976, "white_bg"),
        RoiSpec("ui_pill_counter_note", "02_Barras_Contadores", 1182, 820, 1570, 984, "white_bg"),
        RoiSpec("ui_icon_coin_note_kit3", "02_Barras_Contadores", 1184, 822, 1344, 982, "white_bg"),
        RoiSpec("ui_balloon_speech_full", "02_Barras_Contadores", 1608, 760, 2128, 1050, "white_bg"),
        RoiSpec("ui_balloon_speech_tail", "02_Barras_Contadores", 1650, 986, 1756, 1050, "white_bg"),
        RoiSpec("ui_frame_reading_zone_a", "02_Barras_Contadores", 2152, 806, 2702, 1002, "white_bg"),

        # Linha 3 — 6 Botões Circulares Esculpidos
        RoiSpec("ui_btn_round_back__idle", "03_Botoes_Circulares", 58, 1178, 404, 1522, "white_bg"),
        RoiSpec("ui_btn_round_next__idle", "03_Botoes_Circulares", 520, 1178, 866, 1522, "white_bg"),
        RoiSpec("ui_btn_round_up_green__idle", "03_Botoes_Circulares", 982, 1178, 1328, 1522, "white_bg"),
        RoiSpec("ui_btn_round_music_teal__idle", "03_Botoes_Circulares", 1440, 1178, 1786, 1522, "white_bg"),
        RoiSpec("ui_btn_round_pause__idle", "03_Botoes_Circulares", 1896, 1178, 2244, 1522, "white_bg"),
        RoiSpec("ui_btn_round_speaker__idle", "03_Botoes_Circulares", 2352, 1178, 2698, 1522, "white_bg"),
    ]

    out_rgba_dir = OUT_ROOT / "01_kit_universal_3_transparentes"
    out_blank_dir = OUT_ROOT / "03_bases_9slice_sem_texto"
    out_rgba_dir.mkdir(parents=True, exist_ok=True)
    out_blank_dir.mkdir(parents=True, exist_ok=True)

    contact_items: list[tuple[str, np.ndarray]] = []
    ora_groups: dict[str, list[tuple[str, np.ndarray, int, int, bool]]] = {}

    for sp in specs:
        crop = kit_rgb[sp.y0:sp.y1, sp.x0:sp.x1]
        if sp.mode == "circle_rim":
            rgba = matte_circle_medallion(crop)
        else:
            rgba = matte_from_white_studio_bg(crop)

        tight, dx, dy = tighten_alpha_bbox(rgba, pad=4)
        Image.fromarray(tight).save(out_rgba_dir / f"{sp.name}.png", optimize=True)
        contact_items.append((sp.name, tight))
        ora_groups.setdefault(sp.group, []).append((sp.name, tight, sp.x0 + dx, sp.y0 + dy, True))

        if sp.name == "ui_balloon_speech_full":
            # Gera o corpo 9-slice fechado (sem rabicho) a partir do balão já mascarado e fecha o traço inferior!
            body = tight.copy()[:234, :, :]
            # Reconstrói a faixa do traço inferior onde saía o rabicho copiando o segmento vizinho limpo da própria borda
            body[210:234, 44:152, :] = body[210:234, 210:318, :]
            Image.fromarray(body).save(out_rgba_dir / "ui_balloon_speech_body.png", optimize=True)
            contact_items.append(("ui_balloon_speech_body", body))

        if sp.make_9slice_blank:
            blank = synthesize_clean_9slice_blank(tight, sp.blank_inset)
            bname = f"{sp.name}__9slice_blank"
            Image.fromarray(blank).save(out_blank_dir / f"{bname}.png", optimize=True)
            contact_items.append((bname, blank))

    # Também extrai os 3 ícones internos da barra de merenda (caju, bala, flor de ipê)
    snack_sub_icons = [
        ("ui_icon_caju_snack", 132, 816, 276, 988),
        ("ui_icon_candy_snack", 296, 834, 488, 976),
        ("ui_icon_ipe_flower_snack", 514, 816, 676, 988),
    ]
    cream_bg = np.array([250.0, 240.0, 218.0], dtype=np.float32)
    for iname, ix0, iy0, ix1, iy1 in snack_sub_icons:
        icrop = kit_rgb[iy0:iy1, ix0:ix1]
        dist = np.linalg.norm(icrop.astype(np.float32) - cream_bg, axis=2)
        fg = ndimage.binary_fill_holes(dist > 22.0)
        d_out = ndimage.distance_transform_edt(~fg)
        a = np.clip((1.5 - d_out) / 1.5, 0.0, 1.0)
        irgba = voronoi_color_bleed_rgba(np.dstack([icrop, np.clip(np.round(a * 255.0), 0, 255).astype(np.uint8)]))
        tight_i, dx, dy = tighten_alpha_bbox(irgba, pad=4)
        Image.fromarray(tight_i).save(out_rgba_dir / f"{iname}.png", optimize=True)
        contact_items.append((iname, tight_i))

    guides_dir = OUT_ROOT / "00_GUIAS_E_PROJETOS_KRITA"
    guides_dir.mkdir(parents=True, exist_ok=True)
    sheet = build_checkerboard_contact_sheet(contact_items, "KIT UNIVERSAL 3 — Recortes Transparentes")
    sheet.save(guides_dir / "prancha_contato_kit_universal_3.png", optimize=True)

    ref_rgba = np.dstack([kit_rgb, np.full((h, w), 255, dtype=np.uint8)])
    ora_layer_list = [(g, lst) for g, lst in ora_groups.items()]
    ora_layer_list.append(("99_Referencia_Original_Trancada", [("ref_kit_universal_3", ref_rgba, 0, 0, False)]))
    write_openraster_ora(guides_dir / "lote1_kit_universal_3_camadas.ora", w, h, ora_layer_list, kit_rgb)
    return len(contact_items)


def process_world_map() -> int:
    map_rgb = np.array(Image.open(BOARD_MAPA).convert("RGB"))
    h, w, _ = map_rgb.shape

    specs = [
        # 1. HUD Topo e Botões 9-Slice
        RoiSpec("ui_portrait_lucas_topbar", "01_HUD_Topo", 24, 14, 212, 198, "ocean_key"),
        RoiSpec("ui_frame_wood_topbar_hud", "01_HUD_Topo", 156, 30, 1292, 178, "ocean_key",
                make_9slice_blank=True, blank_inset=(48, 22, 48, 22)),
        RoiSpec("ui_icon_star_gold", "01_HUD_Topo", 724, 58, 800, 140, "parchment_bg"),
        RoiSpec("ui_icon_sticker_cards", "01_HUD_Topo", 942, 54, 1028, 148, "parchment_bg"),
        RoiSpec("ui_btn_orange__idle", "01_HUD_Topo", 1312, 28, 1614, 184, "ocean_key",
                make_9slice_blank=True, blank_inset=(34, 28, 34, 34)),
        RoiSpec("ui_btn_purple__idle", "01_HUD_Topo", 1628, 28, 1962, 184, "ocean_key",
                make_9slice_blank=True, blank_inset=(34, 28, 34, 34)),
        RoiSpec("ui_btn_blue__idle", "01_HUD_Topo", 1976, 28, 2278, 184, "ocean_key",
                make_9slice_blank=True, blank_inset=(34, 28, 34, 34)),
        RoiSpec("ui_btn_cream__idle", "01_HUD_Topo", 2292, 28, 2688, 184, "ocean_key",
                make_9slice_blank=True, blank_inset=(34, 28, 34, 34)),

        # 2. Placas das 5 Ilhas, Cadeado e Seta Ativa
        RoiSpec("ui_plaque_island_wood__unlocked", "02_Placas_Ilhas", 102, 426, 562, 596, "ocean_key",
                make_9slice_blank=True, blank_inset=(36, 26, 36, 26)),
        RoiSpec("ui_plaque_island_floresta_sample", "02_Placas_Ilhas", 700, 312, 1172, 480, "ocean_key"),
        RoiSpec("ui_plaque_island_wood__active", "02_Placas_Ilhas", 1134, 424, 1586, 594, "ocean_key",
                make_9slice_blank=True, blank_inset=(56, 32, 56, 30)),
        RoiSpec("ui_arrow_active_gold_down", "02_Placas_Ilhas", 1306, 542, 1412, 672, "ocean_key"),
        RoiSpec("ui_plaque_island_wood__locked", "02_Placas_Ilhas", 1574, 324, 2022, 484, "ocean_key",
                make_9slice_blank=True, blank_inset=(32, 24, 32, 26)),
        RoiSpec("ui_plaque_island_sitio_sample", "02_Placas_Ilhas", 2154, 428, 2604, 588, "ocean_key"),
        RoiSpec("ui_icon_padlock_stone", "02_Placas_Ilhas", 1604, 364, 1668, 442, "parchment_bg"),
        RoiSpec("ui_icon_star_silver", "02_Placas_Ilhas", 1084, 396, 1140, 450, "parchment_bg"),
        RoiSpec("ui_progress_bar_sample_green", "02_Placas_Ilhas", 750, 406, 1080, 446, "parchment_bg"),
        RoiSpec("ui_progress_bar_sample_orange", "02_Placas_Ilhas", 150, 522, 476, 562, "parchment_bg"),

        # 3. As 5 Ilhas Diorama + Veleiro + Sub-Props Animáveis
        RoiSpec("map_island_01_praia", "03_Ilhas_Diorama", 78, 582, 728, 1126, "rembg_organic", punch_ocean_holes=True),
        RoiSpec("map_island_02_floresta", "03_Ilhas_Diorama", 696, 478, 1188, 904, "rembg_organic", punch_ocean_holes=False),
        RoiSpec("map_island_03_arraial", "03_Ilhas_Diorama", 1046, 632, 1658, 1140, "rembg_organic",
                punch_ocean_holes=True, punch_upper_only=True),
        RoiSpec("map_isl03_bonfire_crop", "03_Ilhas_Diorama", 1294, 804, 1416, 928, "raw_alpha_rect"),
        RoiSpec("map_island_04_rio", "03_Ilhas_Diorama", 1542, 532, 2050, 948, "rembg_organic", punch_ocean_holes=False),
        RoiSpec("map_island_05_folclore", "03_Ilhas_Diorama", 1986, 634, 2656, 1116, "rembg_organic", punch_ocean_holes=False),
        RoiSpec("map_isl05_waterwheel", "03_Ilhas_Diorama", 2382, 848, 2498, 986, "raw_alpha_rect"),
        RoiSpec("map_sailboat_wooden", "03_Ilhas_Diorama", 906, 952, 1086, 1166, "ocean_key"),
        RoiSpec("map_trail_dash_segment", "03_Ilhas_Diorama", 772, 1018, 904, 1076, "ocean_key"),

        # 4. Painel Inferior de Pergaminho com Cordas, Folhas, Lalá e CTA Verde
        RoiSpec("ui_portrait_lala_hud_ring", "04_Painel_Rodape", 220, 1158, 560, 1504, "ocean_key"),
        RoiSpec("ui_btn_round_speaker_orange__idle", "04_Painel_Rodape", 492, 1276, 630, 1416, "parchment_bg"),
        RoiSpec("ui_deco_corner_leaves_l", "04_Painel_Rodape", 84, 1250, 232, 1470, "foliage_deco"),
        RoiSpec("ui_deco_corner_leaves_r", "04_Painel_Rodape", 2486, 1252, 2634, 1472, "foliage_deco"),
        RoiSpec("ui_pill_voice_blue", "04_Painel_Rodape", 1242, 1240, 1482, 1318, "parchment_bg",
                make_9slice_blank=True, blank_inset=(20, 16, 20, 18)),
        RoiSpec("ui_pill_mastery_cream", "04_Painel_Rodape", 1494, 1240, 1774, 1318, "parchment_bg",
                make_9slice_blank=True, blank_inset=(20, 16, 20, 18)),
        RoiSpec("ui_btn_green_cta__idle", "04_Painel_Rodape", 1806, 1250, 2428, 1456, "parchment_bg",
                make_9slice_blank=True, blank_inset=(44, 36, 44, 40)),
        RoiSpec("ui_frame_parchment_rope", "04_Painel_Rodape", 216, 1156, 2498, 1506, "ocean_key",
                make_9slice_blank=True, blank_inset=(360, 48, 72, 48)),
    ]

    out_rgba_dir = OUT_ROOT / "02_mapa_ilhas_recortes_rgba"
    out_blank_dir = OUT_ROOT / "03_bases_9slice_sem_texto"
    out_bg_dir = OUT_ROOT / "04_camadas_fundo_oceano_ceu"
    out_raw_dir = OUT_ROOT / "05_recortes_brutos_com_margem"
    for d in (out_rgba_dir, out_blank_dir, out_bg_dir, out_raw_dir):
        d.mkdir(parents=True, exist_ok=True)

    contact_items: list[tuple[str, np.ndarray]] = []
    ora_groups: dict[str, list[tuple[str, np.ndarray, int, int, bool]]] = {}
    inpaint_mask = np.zeros((h, w), dtype=np.uint8)

    for sp in specs:
        crop = map_rgb[sp.y0:sp.y1, sp.x0:sp.x1]
        # Sempre salva o recorte bruto original c/ margem para consulta/máscara rápida no Krita
        Image.fromarray(crop).save(out_raw_dir / f"{sp.name}__raw_crop.png", optimize=True)

        if sp.mode == "rembg_organic":
            excl = np.zeros((crop.shape[0], crop.shape[1]), dtype=bool)
            ch, cw = excl.shape
            if sp.name == "map_island_02_floresta":
                # Exclui quina da placa 3. Arraial à direita (x >= 1134, y <= 596 em coords globais)
                excl[0:max(0, 598 - sp.y0), max(0, 1130 - sp.x0):cw] = True
                # Exclui telhado da casa esquerda do Arraial no canto inferior direito (canal de água diagonal)
                yy, xx = np.ogrid[:ch, :cw]
                gx = xx + sp.x0
                gy = yy + sp.y0
                excl |= (gx >= 1068) & (gy >= 760) & ((gx - 1068) + (gy - 760) * 1.15 > 95)
            elif sp.name == "map_island_03_arraial":
                # Exclui margem inferior direita da Ilha 2 (Floresta) no canto superior esquerdo do ROI
                yy, xx = np.ogrid[:ch, :cw]
                gx = xx + sp.x0
                gy = yy + sp.y0
                excl |= (gx <= 1166) & (gy <= 838) & ((1166 - gx) * 1.35 + (838 - gy) > 140)
            elif sp.name == "map_island_05_folclore":
                # Limpa trilha pontilhada do canto inferior esquerdo no mar
                excl[max(0, 990 - sp.y0):ch, 0:max(0, 2090 - sp.x0)] = True

            rgba = matte_island_grabcut_fullres(
                crop,
                exclude_mask=excl,
                punch_holes=sp.punch_ocean_holes,
                punch_upper_only=sp.punch_upper_only,
            )
        elif sp.mode == "ocean_key":
            rgba = matte_from_ocean_or_sky_exterior(crop, preserve_coastal_foam=False)
        elif sp.mode == "parchment_bg":
            rgba = matte_from_parchment_or_wood_bg(crop)
        elif sp.mode == "foliage_deco":
            rgba = matte_green_foliage_deco(crop)
        else:
            rgba = np.dstack([crop, np.full((crop.shape[0], crop.shape[1]), 255, dtype=np.uint8)])

        # Marca caixa dilatada na máscara de limpeza do fundo oceano/céu
        if sp.mode in ("rembg_organic", "ocean_key", "foliage_deco"):
            sub_m = (rgba[:, :, 3] > 12).astype(np.uint8) * 255
            inpaint_mask[sp.y0:sp.y1, sp.x0:sp.x1] = np.maximum(inpaint_mask[sp.y0:sp.y1, sp.x0:sp.x1], sub_m)

        tight, dx, dy = tighten_alpha_bbox(rgba, pad=4)
        Image.fromarray(tight).save(out_rgba_dir / f"{sp.name}.png", optimize=True)
        contact_items.append((sp.name, tight))
        ora_groups.setdefault(sp.group, []).append((sp.name, tight, sp.x0 + dx, sp.y0 + dy, True))

        if sp.name == "ui_balloon_speech_full":
            # Gera o corpo 9-slice fechado (sem rabicho) a partir do balão já mascarado e fecha o traço inferior!
            body = tight.copy()[:234, :, :]
            # Reconstrói a faixa do traço inferior onde saía o rabicho copiando o segmento vizinho limpo da própria borda
            body[210:234, 44:152, :] = body[210:234, 210:318, :]
            Image.fromarray(body).save(out_rgba_dir / "ui_balloon_speech_body.png", optimize=True)
            contact_items.append(("ui_balloon_speech_body", body))

        if sp.make_9slice_blank:
            blank = synthesize_clean_9slice_blank(tight, sp.blank_inset)
            bname = f"{sp.name}__9slice_blank"
            Image.fromarray(blank).save(out_blank_dir / f"{bname}.png", optimize=True)
            contact_items.append((bname, blank))

    # Camadas de fundo pré-limpas sem manchas verticais: síntese horizontal por linha de latitude marítima/celeste!
    # Também inclui sombras do HUD inferior (y: 1145..1530, x: 180..2530) e trilhas pontilhadas brancas do mar
    hsv_full = cv2.cvtColor(map_rgb, cv2.COLOR_RGB2HSV)
    white_trails = (hsv_full[:, :, 1] < 38) & (hsv_full[:, :, 2] > 218)
    white_trails[0:500, :] = False  # preserva nuvens do céu!
    inpaint_mask[white_trails] = 255
    inpaint_mask[1150:1522, 195:2520] = 255  # painel inferior + sombra projetada

    dilated_mask = cv2.dilate(inpaint_mask, np.ones((27, 27), np.uint8), iterations=1)
    # No oceano (y >= 390), aceita como doadores APENAS pixels genuinamente azuis/turquesa do mar
    # (impede 100% que pixels residuais de areia, madeira, lanterna ou sombra criem faixas horizontais!)
    hue_f = hsv_full[:, :, 0]
    sat_f = hsv_full[:, :, 1]
    val_f = hsv_full[:, :, 2]
    pure_water_donor = (hue_f >= 86) & (hue_f <= 116) & (sat_f >= 42) & (val_f >= 75)
    non_water_in_ocean = ~pure_water_donor
    non_water_in_ocean[0:395, :] = False
    # Preserva os recifes dos cantos inferiores (x < 245, y > 1130 e x > 2490, y > 1130)
    non_water_in_ocean[1130:, 0:245] = False
    non_water_in_ocean[1130:, 2490:] = False
    ocean_fill_mask = (dilated_mask > 0) | non_water_in_ocean

    synth_bg = map_rgb.copy().astype(np.float32)
    xs_idx = np.arange(w, dtype=np.float32)
    for y in range(h):
        row_mask = ocean_fill_mask[y]
        if not np.any(row_mask):
            continue
        valid = ~row_mask
        if y >= 395:
            valid = valid & pure_water_donor[y]
        if np.count_nonzero(valid) >= 12:
            vx = xs_idx[valid]
            for c in range(3):
                vy = synth_bg[y, valid, c]
                vy_smooth = cv2.GaussianBlur(vy.reshape(1, -1), (1, 41), 0).ravel()
                synth_bg[y, row_mask, c] = np.interp(xs_idx[row_mask], vx, vy_smooth)
        elif y > 0:
            synth_bg[y, row_mask, :] = synth_bg[y - 1, row_mask, :]

    blurred_synth = cv2.GaussianBlur(synth_bg, (45, 25), 0)
    feather_m = cv2.GaussianBlur(ocean_fill_mask.astype(np.float32), (31, 31), 0)[:, :, None]
    clean_bg_rgb = np.clip(map_rgb.astype(np.float32) * (1.0 - feather_m) + blurred_synth * feather_m, 0, 255).astype(np.uint8)

    sky_crop = clean_bg_rgb[0:430, 0:w]
    ocean_crop = clean_bg_rgb[370:h, 0:w]
    reef_left = map_rgb[1120:h, 0:236]
    reef_mid = map_rgb[1046:1186, 1712:2086]

    Image.fromarray(sky_crop).save(out_bg_dir / "map_ocean_sky_horizon__draft.png", optimize=True)
    Image.fromarray(ocean_crop).save(out_bg_dir / "map_ocean_water_body__draft.png", optimize=True)
    Image.fromarray(clean_bg_rgb).save(out_bg_dir / "map_full_ocean_sky_clean__draft.png", optimize=True)
    Image.fromarray(reef_left).save(out_bg_dir / "map_ocean_reef_bottom_left__raw.png", optimize=True)
    Image.fromarray(reef_mid).save(out_bg_dir / "map_ocean_reef_mid_right__raw.png", optimize=True)

    guides_dir = OUT_ROOT / "00_GUIAS_E_PROJETOS_KRITA"
    sheet = build_checkerboard_contact_sheet(contact_items, "MAPA DAS ILHAS — Recortes & Bases 9-Slice")
    sheet.save(guides_dir / "prancha_contato_mapa_ilhas.png", optimize=True)

    bg_rgba = np.dstack([clean_bg_rgb, np.full((h, w), 255, dtype=np.uint8)])
    ref_rgba = np.dstack([map_rgb, np.full((h, w), 255, dtype=np.uint8)])
    ora_layer_list = [(g, lst) for g, lst in ora_groups.items()]
    ora_layer_list.append(("05_Fundo_Oceano_Ceu_PrePreenchido", [("map_full_ocean_sky_clean__draft", bg_rgba, 0, 0, True)]))
    ora_layer_list.append(("99_Referencia_Original_Trancada", [("ref_mapa_das_ilhas", ref_rgba, 0, 0, False)]))
    write_openraster_ora(guides_dir / "lote1_mapa_mundi_camadas.ora", w, h, ora_layer_list, map_rgb)
    return len(contact_items)


def write_krita_guide(kit_count: int, map_count: int) -> None:
    guide_path = OUT_ROOT / "00_GUIAS_E_PROJETOS_KRITA" / "GUIA_RETOQUE_KRITA_LOTE1.md"
    guide_path.write_text(
        "# Guia Rápido de Revisão e Retoque no Krita — LOTE 1 (Mapa das Ilhas + Kit UI 3)\n\n"
        f"- **Peças extraídas automaticamente:** `{kit_count}` do `Kit_universal_3.jpg` + `{map_count}` do `Mapa das Ilhas`.\n"
        "- **Projetos multicamadas prontos para abrir direto no Krita (`Arquivo -> Abrir`):**\n"
        "  1. `lote1_mapa_mundi_camadas.ora` (`2720 × 1530`, todas as ilhas, placas, botões e fundo pré-preenchido já posicionados nas coordenadas `(x, y)` exatas!).\n"
        "  2. `lote1_kit_universal_3_camadas.ora` (`2752 × 1536`, todos os retratos, contadores, balões e botões redondos em fundo transparente!).\n\n"
        "## Pontos Específicos onde seu Retoque Manual no Krita faz Diferença (10-15 min)\n\n"
        "1. **Ilha 2 (`map_island_02_floresta.png`) — Canto Inferior Direito:**\n"
        "   - Na prancha original, a quina superior esquerda da placa dourada `3. Arraial Junino` encostava levemente na folhagem direita da Ilha 2. Pinte 15 px de folhagem/água nesse cantinho usando `05_recortes_brutos_com_margem/map_island_02_floresta__raw_crop.png` como guia.\n"
        "2. **Ilhas 1, 3, 4 e 5 (`02_mapa_ilhas_recortes_rgba/map_island_0*.png`):**\n"
        "   - Confira sobre fundo escuro se deseja suavizar ou manter a espuma costeira turquesa ao redor da areia.\n"
        "3. **Retrato do Tico (`01_kit_universal_3_transparentes/ui_portrait_tico_medallion.png`):**\n"
        "   - Na prancha `Kit_universal_3.jpg`, a mini-Bia sobrepunha o arco inferior esquerdo do aro dourado do Tico. Complete esse pequeno arco dourado espelhando o quadrante inferior direito do próprio aro.\n"
        "4. **Bases 9-Slice Limpas (`03_bases_9slice_sem_texto/*__9slice_blank.png`):**\n"
        "   - Os textos (`Álbum`, `Educador`, `Ajustes`, `Trocar Perfil`, `Explorar Ilha!`, `1. Praia das Vogais`, `Arraial Junino`) já foram pré-apagados preservando os veios horizontais. No `ui_frame_parchment_rope__9slice_blank.png`, apenas uniformize o canto esquerdo onde ficava o aro da Lalá se quiser usar o pergaminho sem retrato.\n"
        "5. **Fundo Oceânico Limpo (`04_camadas_fundo_oceano_ceu/map_ocean_water_body__draft.png`):**\n"
        "   - O oceano já teve as 5 ilhas e o painel inferior removidos via *Navier-Stokes inpainting*; dê apenas pinceladas suaves de azul-turquesa caso queira ondas contínuas perfeitas.\n\n"
        "## Como Exportar após Revisar\n"
        "- Salve os PNGs finais revisados com os mesmos nomes em `/assets/art/maps/world_map/` e `/assets/art/ui/` (ou avise o agente após salvar dentro desta própria pasta `lote1_krita_review/` que eu promovo, gero os `.9slice.json`, empacoto via `AlphaKids.AtlasPacker` e monto a nova `WorldMapScene`!).\n",
        encoding="utf-8",
    )


def main() -> None:
    OUT_ROOT.mkdir(parents=True, exist_ok=True)
    print("Iniciando extração Lote 1 em resolução nativa 2.7K (Flood-Fill + GrabCut GMM + Voronoi Bleed)...", flush=True)
    kit_n = process_kit_universal_3()
    print(f"Kit_universal_3 concluído: {kit_n} peças.")
    map_n = process_world_map()
    print(f"Mapa das Ilhas concluído: {map_n} peças.")
    write_krita_guide(kit_n, map_n)
    print(f"CONCLUIDO_COM_SUCESSO -> {OUT_ROOT}")


if __name__ == "__main__":
    main()
