#!/usr/bin/env python3
"""
WBS 0.5.1 — Extração Assistida e Pré-Recorte Inteligente do LOTE 2 para Revisão no Krita

Frentes processadas:
  - FRENTE 2A: Wallpaper Animado em 4 Camadas Parallax (Tela Inicial — Ilha 1: Praia das Vogais)
      Fonte: docs/toons/PRANCHA DE PAISAGEM - WALLPAPER ANIMADO (TELA INICIAL) - MODELO ILHA 1.jpeg (2720x1530)
  - FRENTE 2B: Rig & Mesh 2D Modular da Lalá + Expressões Canônicas + Poleiro de Tutoria
      Fontes: assets/art/characters/lala/chr_lala_*.png (12 poses limpas) + docs/toons/guia_animacao_lala.jpg

Saída gerada em /assets/art/_inbox_raw/lote2_krita_review/:
  - 00_GUIAS_E_PROJETOS_KRITA/
      * lote2_wallpaper_ilha1_parallax.ora     (Projeto multicamada nativo Krita — 4 camadas + props + ref)
      * lote2_lala_rig_modular.ora             (Projeto multicamada nativo Krita — peças de rig + guia de pivôs)
      * prancha_contato_wallpaper_ilha1.png    (Folha de contato c/ xadrez alpha)
      * prancha_contato_lala_rig.png           (Folha de contato c/ xadrez alpha)
      * GUIA_RETOQUE_KRITA_LOTE2.md            (Guia prático peça a peça)
  - 01_wallpaper_ilha1_camadas_parallax/       (L1..L4, master limpo sem setas e 4 mini-quadros de ref)
  - 02_wallpaper_ilha1_props_animaveis/        (Barcos, bote, caranguejo, Tico, placa, conchas, feixe, notas)
  - 03_lala_rig_pecas_modulares/               (Topete XPBD, tronco, asas dobrada/abertas/apontando, cauda, patas, bússola, mapa, poleiro)
  - 04_lala_expressoes_e_bicos/                (Cabeças alinhadas das 7 expressões canônicas + bico)
  - 05_recortes_brutos_com_margem/             (Backups retangulares intactos p/ máscara rápida no Krita)
"""
from __future__ import annotations

import io
import math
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
LALA_DIR = REPO_ROOT / "assets" / "art" / "characters" / "lala"
OUT_ROOT = REPO_ROOT / "assets" / "art" / "_inbox_raw" / "lote2_krita_review"

BOARD_SPLASH_1 = TOONS_DIR / "PRANCHA DE PAISAGEM - WALLPAPER ANIMADO (TELA INICIAL) - MODELO ILHA 1.jpeg"
BOARD_LALA = TOONS_DIR / "guia_animacao_lala.jpg"

# Moldura interna exata da arte principal 16:9 dentro de BOARD_SPLASH_1 (2720x1530)
SPLASH_MAIN_RECT = (300, 230, 2420, 1092)  # 2120x862


# ─────────────────────────── Utilitários de Alpha Matting, Bleed & .ORA ───────────────────────────

def voronoi_bleed(rgba: np.ndarray) -> np.ndarray:
    """Propaga RGB da borda opaca para pixels transparentes (zero dark fringing em bilinear)."""
    out = rgba.copy()
    alpha = out[:, :, 3]
    opaque = alpha > 24
    if not np.any(opaque) or np.all(opaque):
        return out
    _, idx = ndimage.distance_transform_edt(~opaque, return_indices=True)
    trans = alpha == 0
    for c in range(3):
        ch = out[:, :, c]
        ch[trans] = ch[idx[0][trans], idx[1][trans]]
        out[:, :, c] = ch
    return out


def tighten_alpha_bbox(rgba: np.ndarray, pad: int = 4, thresh: int = 10) -> tuple[np.ndarray, int, int]:
    ys, xs = np.where(rgba[:, :, 3] > thresh)
    if len(xs) == 0:
        return rgba, 0, 0
    h, w = rgba.shape[:2]
    x0 = max(0, int(xs.min()) - pad)
    y0 = max(0, int(ys.min()) - pad)
    x1 = min(w, int(xs.max()) + 1 + pad)
    y1 = min(h, int(ys.max()) + 1 + pad)
    return rgba[y0:y1, x0:x1].copy(), x0, y0


def grabcut_organic_matte(
    crop_rgb: np.ndarray,
    fg_seed_mask: np.ndarray | None = None,
    bg_seed_mask: np.ndarray | None = None,
    border_margin: int = 4,
    keep_largest_only: bool = True,
    iters: int = 5,
    force_center_fg: bool = True,
) -> np.ndarray:
    """Extração orgânica em resolução nativa usando cv2.grabCut com sementes de contorno + Voronoi bleed."""
    h, w, _ = crop_rgb.shape
    mask = np.full((h, w), cv2.GC_PR_FGD, dtype=np.uint8)
    m = max(2, min(border_margin, min(h, w) // 8))
    mask[:m, :] = cv2.GC_BGD
    mask[-m:, :] = cv2.GC_BGD
    mask[:, :m] = cv2.GC_BGD
    mask[:, -m:] = cv2.GC_BGD

    # Centro provável FG (desligável p/ objetos triangulares como velas de barcos)
    if force_center_fg:
        cy0, cy1 = int(h * 0.28), int(h * 0.74)
        cx0, cx1 = int(w * 0.28), int(w * 0.74)
        if cy1 > cy0 and cx1 > cx0:
            mask[cy0:cy1, cx0:cx1] = cv2.GC_FGD

    if bg_seed_mask is not None:
        mask[bg_seed_mask] = cv2.GC_BGD
    if fg_seed_mask is not None:
        mask[fg_seed_mask] = cv2.GC_FGD

    bgr = cv2.cvtColor(crop_rgb, cv2.COLOR_RGB2BGR)
    bgd_model = np.zeros((1, 65), np.float64)
    fgd_model = np.zeros((1, 65), np.float64)
    try:
        cv2.grabCut(bgr, mask, None, bgd_model, fgd_model, iters, cv2.GC_INIT_WITH_MASK)
    except cv2.error:
        pass

    fg = (mask == cv2.GC_FGD) | (mask == cv2.GC_PR_FGD)
    if bg_seed_mask is not None:
        fg &= ~bg_seed_mask
    fg = ndimage.binary_fill_holes(fg)

    if keep_largest_only:
        labeled, n = ndimage.label(fg)
        if n > 1:
            areas = ndimage.sum(fg, labeled, range(1, n + 1))
            max_area = float(np.max(areas))
            keep_ids = [i + 1 for i, a in enumerate(areas) if a >= max_area * 0.08]
            fg = np.isin(labeled, keep_ids)

    d_out = ndimage.distance_transform_edt(~fg)
    alpha = np.clip((1.6 - d_out) / 1.6, 0.0, 1.0)
    rgba = np.dstack([crop_rgb, np.clip(np.round(alpha * 255.0), 0, 255).astype(np.uint8)])
    return voronoi_bleed(rgba)


def matte_from_flat_bg(crop_rgb: np.ndarray, bg_rgb: tuple[float, float, float], tol: float = 34.0) -> np.ndarray:
    """Flood-fill externo a partir das 4 bordas para fundo uniforme (ex.: cinza da ficha da Lalá)."""
    h, w, _ = crop_rgb.shape
    bg = np.array(bg_rgb, dtype=np.float32)
    dist = np.linalg.norm(crop_rgb.astype(np.float32) - bg, axis=2)
    cand = dist < tol
    seeds = np.zeros((h, w), dtype=bool)
    seeds[0, :] = cand[0, :]
    seeds[-1, :] = cand[-1, :]
    seeds[:, 0] = cand[:, 0]
    seeds[:, -1] = cand[:, -1]
    labeled, _ = ndimage.label(cand)
    b_ids = np.unique(labeled[seeds])
    b_ids = b_ids[b_ids != 0]
    ext = np.isin(labeled, b_ids)
    fg = ~ext
    d_out = ndimage.distance_transform_edt(~fg)
    a = np.clip((1.5 - d_out) / 1.5, 0.0, 1.0)
    rgba = np.dstack([crop_rgb, np.clip(np.round(a * 255.0), 0, 255).astype(np.uint8)])
    return voronoi_bleed(rgba)


def build_contact_sheet(items: list[tuple[str, np.ndarray]], title: str, cols: int = 3) -> Image.Image:
    cw, ch = 440, 310
    header_h = 56
    rows = max(1, (len(items) + cols - 1) // cols)
    sheet = Image.new("RGB", (cols * cw, header_h + rows * ch), (24, 28, 38))
    draw = ImageDraw.Draw(sheet)
    draw.text((18, 16), title, fill=(250, 232, 178))

    chk_w, chk_h = cw - 20, ch - 54
    chk = Image.new("RGB", (chk_w, chk_h), (212, 216, 224))
    cd = ImageDraw.Draw(chk)
    for y in range(0, chk_h, 16):
        for x in range(0, chk_w, 16):
            if ((x // 16) + (y // 16)) % 2 == 1:
                cd.rectangle([x, y, x + 15, y + 15], fill=(176, 182, 192))

    for i, (label, rgba) in enumerate(items):
        r, c = divmod(i, cols)
        ox = c * cw + 10
        oy = header_h + r * ch + 6
        sheet.paste(chk, (ox, oy))
        pil = Image.fromarray(rgba, mode="RGBA")
        sc = min((chk_w - 14) / max(1, pil.width), (chk_h - 14) / max(1, pil.height))
        nw, nh = max(1, int(round(pil.width * sc))), max(1, int(round(pil.height * sc)))
        res = pil.resize((nw, nh), Image.Resampling.LANCZOS)
        sheet.paste(res, (ox + (chk_w - nw) // 2, oy + (chk_h - nh) // 2), res)
        draw.rectangle([ox, oy, ox + chk_w, oy + chk_h], outline=(82, 90, 110), width=2)
        draw.text((ox + 2, oy + chk_h + 8), f"{label} ({pil.width}x{pil.height})"[:52], fill=(235, 240, 250))

    return sheet


def write_openraster_ora(
    ora_path: Path,
    canvas_w: int,
    canvas_h: int,
    layer_groups: list[tuple[str, list[tuple[str, np.ndarray, int, int, bool]]]],
    merged_rgb: np.ndarray,
) -> None:
    """Gera projeto multicamada OpenRaster (.ora) 100% compatível com Krita."""
    ora_path.parent.mkdir(parents=True, exist_ok=True)
    image_el = ET.Element("image", {"version": "0.0.5", "w": str(canvas_w), "h": str(canvas_h)})
    root_stack = ET.SubElement(image_el, "stack")

    png_entries: list[tuple[str, bytes]] = []
    idx = 0
    for gname, layers in layer_groups:
        grp = ET.SubElement(root_stack, "stack", {"name": gname, "opacity": "1.0", "visibility": "visible"})
        for lname, rgba, lx, ly, vis in layers:
            idx += 1
            src_rel = f"data/layer_{idx:03d}_{lname}.png"
            buf = io.BytesIO()
            Image.fromarray(rgba, mode="RGBA").save(buf, format="PNG", optimize=True)
            png_entries.append((src_rel, buf.getvalue()))
            ET.SubElement(grp, "layer", {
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
    mbuf = io.BytesIO()
    merged_pil.save(mbuf, format="PNG")
    tw = 256
    th = max(1, int(round(canvas_h * (256.0 / canvas_w))))
    tbuf = io.BytesIO()
    merged_pil.resize((tw, th), Image.Resampling.LANCZOS).save(tbuf, format="PNG")

    with zipfile.ZipFile(ora_path, "w", compression=zipfile.ZIP_DEFLATED) as zf:
        zf.writestr(zipfile.ZipInfo("mimetype"), b"image/openraster", compress_type=zipfile.ZIP_STORED)
        zf.writestr("stack.xml", xml_bytes)
        zf.writestr("mergedimage.png", mbuf.getvalue())
        zf.writestr("Thumbnails/thumbnail.png", tbuf.getvalue())
        for rel, data in png_entries:
            zf.writestr(rel, data)


# ─────────────────────────── FRENTE 2A: WALLPAPER PARALLAX ILHA 1 ───────────────────────────

def remove_annotation_arrows_from_splash(main_rgb: np.ndarray) -> np.ndarray:
    """Pré-remove as 6 pontas de setas brancas c/ contorno preto que invadem as margens esquerda/direita."""
    h, w, _ = main_rgb.shape
    mask = np.zeros((h, w), dtype=np.uint8)

    # Regiões exatas onde entram as 6 setas (3 à esquerda, 3 à direita)
    arrow_zones = [
        (0, 514, 194, 566),
        (0, 636, 138, 682),
        (0, 718, 172, 818),
        (2066, 178, 2120, 236),
        (2038, 378, 2120, 446),
        (2048, 484, 2120, 536),
    ]
    for x0, y0, x1, y1 in arrow_zones:
        sub = main_rgb[y0:y1, x0:x1].astype(np.float32)
        # Seta é branca/creme brilhante (alta luminância, baixa saturação) cercada por contorno preto fino
        lum = 0.299 * sub[:, :, 0] + 0.587 * sub[:, :, 1] + 0.114 * sub[:, :, 2]
        sat = sub.max(axis=2) - sub.min(axis=2)
        bright_arrow = (lum > 218.0) & (sat < 36.0)
        if np.any(bright_arrow):
            dil = ndimage.binary_dilation(bright_arrow, iterations=5)
            mask[y0:y1, x0:x1] = np.maximum(mask[y0:y1, x0:x1], (dil.astype(np.uint8) * 255))

    bgr = cv2.cvtColor(main_rgb, cv2.COLOR_RGB2BGR)
    cleaned_bgr = cv2.inpaint(bgr, mask, inpaintRadius=7, flags=cv2.INPAINT_TELEA)
    return cv2.cvtColor(cleaned_bgr, cv2.COLOR_BGR2RGB)


def extract_splash_ilha1() -> int:
    board = np.array(Image.open(BOARD_SPLASH_1).convert("RGB"))
    mx0, my0, mx1, my1 = SPLASH_MAIN_RECT
    raw_main = board[my0:my1, mx0:mx1].copy()
    mh, mw, _ = raw_main.shape

    clean_main = remove_annotation_arrows_from_splash(raw_main)

    dir_layers = OUT_ROOT / "01_wallpaper_ilha1_camadas_parallax"
    dir_props = OUT_ROOT / "02_wallpaper_ilha1_props_animaveis"
    dir_raw = OUT_ROOT / "05_recortes_brutos_com_margem"
    for d in (dir_layers, dir_props, dir_raw):
        d.mkdir(parents=True, exist_ok=True)

    # Salva arte principal bruta e limpa sem setas
    Image.fromarray(raw_main).save(dir_raw / "env_isl01_full_master__raw.png", optimize=True)
    Image.fromarray(clean_main).save(dir_layers / "env_isl01_full_master_clean__draft.png", optimize=True)

    # Extrai os 4 mini-quadros de guia da prancha (referência visual direta no Krita!)
    mini_specs = [
        ("ref_mini_camada_1_fundo", 298, 1181, 795, 1439),
        ("ref_mini_camada_2_meio_fundo", 841, 1181, 1338, 1439),
        ("ref_mini_camada_3_plano_medio", 1384, 1181, 1881, 1439),
        ("ref_mini_camada_4_primeiro_plano", 1925, 1181, 2421, 1439),
    ]
    for mname, x0, y0, x1, y1 in mini_specs:
        Image.fromarray(board[y0:y1, x0:x1]).save(dir_layers / f"{mname}.png", optimize=True)

    contact_items: list[tuple[str, np.ndarray]] = []
    ora_layers_l1: list[tuple[str, np.ndarray, int, int, bool]] = []
    ora_layers_l2: list[tuple[str, np.ndarray, int, int, bool]] = []
    ora_layers_l3: list[tuple[str, np.ndarray, int, int, bool]] = []
    ora_layers_l4: list[tuple[str, np.ndarray, int, int, bool]] = []
    ora_props: list[tuple[str, np.ndarray, int, int, bool]] = []

    # --- 1. Props Animáveis (Recortes RGBA + backups brutos) ---
    # (name, x0, y0, x1, y1, mode)
    prop_specs = [
        ("env_isl01_sailboat_main", 1244, 344, 1452, 566, "water_prop"),
        ("env_isl01_sailboat_mid", 948, 372, 1054, 478, "water_prop"),
        ("env_isl01_sailboat_far", 1130, 380, 1192, 438, "water_prop"),
        ("env_isl01_sailboat_right", 1556, 370, 1662, 478, "water_prop"),
        ("env_isl01_rowboat_sand", 1362, 636, 1668, 788, "sand_prop"),
        ("env_isl01_crab_idle", 1318, 762, 1432, 842, "sand_prop"),
        ("env_isl01_tico_on_sign", 1700, 438, 1956, 856, "organic"),
        ("env_isl01_tico_only", 1700, 438, 1956, 682, "tico_top"),
        ("env_isl01_wood_sign_empty", 1706, 608, 1938, 856, "sign_only"),
        ("env_isl01_shell_pink", 768, 764, 862, 836, "sand_prop"),
        ("env_isl01_shell_conch", 1652, 774, 1762, 844, "sand_prop"),
    ]

    for pname, x0, y0, x1, y1, mode in prop_specs:
        crop = clean_main[y0:y1, x0:x1].copy()
        Image.fromarray(crop).save(dir_raw / f"{pname}__raw_crop.png", optimize=True)
        ch, cw = crop.shape[:2]
        bg_seed = np.zeros((ch, cw), dtype=bool)
        fg_seed = np.zeros((ch, cw), dtype=bool)

        if mode == "water_prop":
            # Borda externa + cantos superiores são céu/mar; semente FG apenas nos contornos escuros/vela/casco!
            bg_seed[:6, :] = True
            bg_seed[-5:, :] = True
            bg_seed[:, :6] = True
            bg_seed[:, -6:] = True
            bg_seed[: int(ch * 0.40), : int(cw * 0.28)] = True
            bg_seed[: int(ch * 0.40), int(cw * 0.74) :] = True
            lum = crop.mean(axis=2)
            # Traço escuro do mastro/vela/casco dentro da área interna
            inner = np.zeros((ch, cw), dtype=bool)
            inner[8 : ch - 8, 8 : cw - 8] = True
            fg_seed = inner & (lum < 110)
            rgba = grabcut_organic_matte(crop, fg_seed, bg_seed, border_margin=4, keep_largest_only=True, force_center_fg=False)
        elif mode == "sand_prop":
            # Areia clara nas bordas externas
            lum = crop.mean(axis=2)
            bg_seed = np.zeros((ch, cw), dtype=bool)
            bg_seed[:5, :] = True
            bg_seed[-5:, :] = True
            bg_seed[:, :5] = True
            bg_seed[:, -5:] = True
            # Objetos na areia têm contorno escuro/cores mais saturadas que a areia pálida
            fg_seed = (lum < 135) & (np.arange(ch)[:, None] > 6) & (np.arange(ch)[:, None] < ch - 6) & (np.arange(cw)[None, :] > 6) & (np.arange(cw)[None, :] < cw - 6)
            rgba = grabcut_organic_matte(crop, fg_seed, bg_seed, border_margin=4, keep_largest_only=True)
        elif mode == "tico_top":
            # Tico pousado: exclui a placa de madeira abaixo de y=214 (relativo a y0=438 => global 652)
            bg_seed[:6, :] = True
            bg_seed[:, :6] = True
            bg_seed[:, -6:] = True
            bg_seed[208:, :160] = True
            # Corpo preto + bico laranja vibrante são sementes garantidas de FG
            r, g, b = crop[:, :, 0].astype(float), crop[:, :, 1].astype(float), crop[:, :, 2].astype(float)
            beak = (r > 190) & (g > 90) & (b < 80)
            dark_body = (r < 55) & (g < 55) & (b < 70)
            fg_seed = beak | dark_body
            rgba = grabcut_organic_matte(crop, fg_seed, bg_seed, border_margin=4, keep_largest_only=True)
        elif mode == "sign_only":
            # Placa de madeira (abaixo das garras do Tico)
            bg_seed[:12, :] = True
            bg_seed[:, :5] = True
            bg_seed[:, -5:] = True
            bg_seed[-4:, :80] = True
            bg_seed[-4:, 165:] = True
            fg_seed[32:108, 30:195] = True
            fg_seed[110:225, 95:142] = True
            rgba = grabcut_organic_matte(crop, fg_seed, bg_seed, border_margin=4, keep_largest_only=True)
        else:
            bg_seed[:6, :] = True
            bg_seed[:, :6] = True
            bg_seed[:, -6:] = True
            r, g, b = crop[:, :, 0].astype(float), crop[:, :, 1].astype(float), crop[:, :, 2].astype(float)
            fg_seed = ((r > 190) & (g > 90) & (b < 80)) | ((r < 55) & (g < 55) & (b < 70))
            fg_seed[210:290, 40:195] = True
            rgba = grabcut_organic_matte(crop, fg_seed, bg_seed, border_margin=4, keep_largest_only=True)

        tight, dx, dy = tighten_alpha_bbox(rgba, pad=4)
        Image.fromarray(tight, mode="RGBA").save(dir_props / f"{pname}.png", optimize=True)
        contact_items.append((pname, tight))
        ora_props.append((pname, tight, x0 + dx, y0 + dy, True))

    # --- 2. Feixe do Farol + Notas/Vogais Luminosas (Aditivo) ---
    # Extrai as notas/vogais claras brilhantes na faixa do feixe e acima das ondas
    beam_crop = clean_main[50:290, 625:1245].copy()
    Image.fromarray(beam_crop).save(dir_raw / "env_isl01_lighthouse_beam__raw_crop.png", optimize=True)
    # Sintetiza cone luminoso suave transparente (sem notas) para camada aditiva no Krita/Shader
    bh, bw = 240, 620
    yy, xx = np.mgrid[0:bh, 0:bw].astype(np.float32)
    t_x = xx / float(bw)
    half_h = 18.0 + t_x * 96.0
    cy = 82.0 - t_x * 16.0
    dy_norm = np.abs(yy - cy) / np.maximum(half_h, 1.0)
    radial = np.clip(1.0 - dy_norm, 0.0, 1.0) ** 1.7
    along = ((1.0 - t_x) ** 0.75) * np.clip(t_x * 18.0, 0.0, 1.0)
    beam_a = np.clip(radial * along * 235.0, 0, 255).astype(np.uint8)
    beam_rgba = np.zeros((bh, bw, 4), dtype=np.uint8)
    beam_rgba[:, :, 0] = 255
    beam_rgba[:, :, 1] = 244
    beam_rgba[:, :, 2] = 198
    beam_rgba[:, :, 3] = beam_a
    Image.fromarray(beam_rgba, mode="RGBA").save(dir_props / "env_isl01_lighthouse_beam_cone.png", optimize=True)
    contact_items.append(("env_isl01_lighthouse_beam_cone", beam_rgba))
    ora_props.append(("env_isl01_lighthouse_beam_cone", beam_rgba, 625, 50, True))

    # Recorte das notas/vogais brilhantes (alta luminância pura) p/ retoque/referência
    notes_crop = clean_main[82:265, 830:1165].copy()
    nlum = notes_crop.mean(axis=2)
    notes_a = np.clip((nlum - 222.0) * 8.5, 0, 255).astype(np.uint8)
    notes_rgba = np.dstack([np.full_like(notes_crop, 255), notes_a])
    Image.fromarray(notes_rgba, mode="RGBA").save(dir_props / "vfx_floating_notes_beam.png", optimize=True)
    contact_items.append(("vfx_floating_notes_beam", notes_rgba))

    # --- 3. Camada 2: Promontório + Farol das Vogais + Casinha ---
    px0, py0, px1, py1 = 195, 86, 855, 488
    prom_crop = clean_main[py0:py1, px0:px1].copy()
    Image.fromarray(prom_crop).save(dir_raw / "env_isl01_L2_promontory_lighthouse__raw_crop.png", optimize=True)
    ph, pw = prom_crop.shape[:2]
    p_bg = np.zeros((ph, pw), dtype=bool)
    p_fg = np.zeros((ph, pw), dtype=bool)
    p_bg[:10, :] = True
    p_bg[:, -10:] = True
    p_bg[:190, 470:] = True  # Céu atrás à direita do farol
    p_bg[:190, :360] = True  # Céu à esquerda do farol
    p_bg[-12:, :] = True     # Mar abaixo da falésia
    # Torre do farol + casinha + falésia rochosa
    p_fg[35:230, 408:462] = True   # Farol
    p_fg[192:245, 338:410] = True  # Casinha
    p_fg[242:350, 220:540] = True  # Falésia
    prom_rgba = grabcut_organic_matte(prom_crop, p_fg, p_bg, border_margin=5, keep_largest_only=True)
    prom_tight, pdx, pdy = tighten_alpha_bbox(prom_rgba, pad=4)
    Image.fromarray(prom_tight, mode="RGBA").save(dir_layers / "env_isl01_L2_promontory_lighthouse.png", optimize=True)
    contact_items.append(("env_isl01_L2_promontory_lighthouse", prom_tight))
    ora_layers_l2.append(("env_isl01_L2_promontory_lighthouse", prom_tight, px0 + pdx, py0 + pdy, True))

    # --- 4. Camada 4: Coqueiros Esquerdo e Direito + Folhagens de Canto ---
    # Coqueiro Esquerdo (x=0..412, y=0..565)
    pl_crop = clean_main[0:565, 0:412].copy()
    Image.fromarray(pl_crop).save(dir_raw / "env_isl01_L4_palm_left__raw_crop.png", optimize=True)
    plh, plw = pl_crop.shape[:2]
    pl_bg = np.zeros((plh, plw), dtype=bool)
    pl_fg = np.zeros((plh, plw), dtype=bool)
    # Céu claro azul/amarelo à direita e entre troncos
    r, g, b = pl_crop[:, :, 0].astype(float), pl_crop[:, :, 1].astype(float), pl_crop[:, :, 2].astype(float)
    is_sky_or_sand = ((r > 195) & (g > 180) & (b > 155)) | ((b > 175) & (g > 165) & (r > 135))
    pl_bg = is_sky_or_sand
    pl_bg[475:, 230:] = True  # Areia clara direita
    # Folhas verdes escuras e troncos marrons
    is_foliage_or_trunk = ((g > r + 8) & (g > b + 6)) | ((r < 145) & (g < 125) & (b < 95))
    pl_fg = is_foliage_or_trunk & (~pl_bg)
    palm_l_rgba = grabcut_organic_matte(pl_crop, pl_fg, pl_bg, border_margin=1, keep_largest_only=False)
    Image.fromarray(palm_l_rgba, mode="RGBA").save(dir_layers / "env_isl01_L4_palm_left.png", optimize=True)
    contact_items.append(("env_isl01_L4_palm_left", palm_l_rgba))
    ora_layers_l4.append(("env_isl01_L4_palm_left", palm_l_rgba, 0, 0, True))

    # Coqueiro Direito (x=1500..2120, y=0..725)
    pr_crop = clean_main[0:725, 1500:2120].copy()
    Image.fromarray(pr_crop).save(dir_raw / "env_isl01_L4_palm_right__raw_crop.png", optimize=True)
    r, g, b = pr_crop[:, :, 0].astype(float), pr_crop[:, :, 1].astype(float), pr_crop[:, :, 2].astype(float)
    pr_bg = ((r > 195) & (g > 180) & (b > 155)) | ((b > 165) & (g > 160) & (r < 170))
    pr_bg[435:, :440] = True  # Exclui o Tico e o mar à esquerda
    pr_fg = (((g > r + 8) & (g > b + 6)) | ((r < 145) & (g < 120) & (b < 95))) & (~pr_bg)
    palm_r_rgba = grabcut_organic_matte(pr_crop, pr_fg, pr_bg, border_margin=1, keep_largest_only=False)
    Image.fromarray(palm_r_rgba, mode="RGBA").save(dir_layers / "env_isl01_L4_palm_right.png", optimize=True)
    contact_items.append(("env_isl01_L4_palm_right", palm_r_rgba))
    ora_layers_l4.append(("env_isl01_L4_palm_right", palm_r_rgba, 1500, 0, True))

    # Folhagens inferiores esquerda e direita
    for fname, x0, y0, x1, y1 in [
        ("env_isl01_L4_foliage_bottom_l", 150, 710, 650, 862),
        ("env_isl01_L4_foliage_bottom_r", 1885, 675, 2120, 862),
    ]:
        fc = clean_main[y0:y1, x0:x1].copy()
        Image.fromarray(fc).save(dir_raw / f"{fname}__raw_crop.png", optimize=True)
        r, g, b = fc[:, :, 0].astype(float), fc[:, :, 1].astype(float), fc[:, :, 2].astype(float)
        f_bg = (r > 185) & (g > 165) & (b > 125)
        f_bg[:8, :] = True
        f_fg = ((g > r + 6) & (g > b + 6)) | ((r > 195) & (g > 110) & (b > 110) & (r > b + 20))
        f_rgba = grabcut_organic_matte(fc, f_fg, f_bg, border_margin=2, keep_largest_only=False)
        Image.fromarray(f_rgba, mode="RGBA").save(dir_layers / f"{fname}.png", optimize=True)
        contact_items.append((fname, f_rgba))
        ora_layers_l4.append((fname, f_rgba, x0, y0, True))

    # --- 5. Camada 3 (Draft): Píer + Areia + Ondas (y=390..862) ---
    # Mantém a parte inferior do clean_main c/ bote/caranguejo/Tico/placa pré-apagados p/ facilitar retoque!
    l3_mask = np.zeros((mh, mw), dtype=np.uint8)
    for rx0, ry0, rx1, ry1 in [
        (1355, 632, 1672, 790),  # bote
        (1315, 760, 1435, 845),  # caranguejo
        (1696, 434, 1962, 858),  # Tico + placa
    ]:
        l3_mask[ry0:ry1, rx0:rx1] = 255
    l3_clean_bgr = cv2.inpaint(cv2.cvtColor(clean_main, cv2.COLOR_RGB2BGR), l3_mask, 11, cv2.INPAINT_TELEA)
    l3_clean = cv2.cvtColor(l3_clean_bgr, cv2.COLOR_BGR2RGB)
    l3_slice = l3_clean[410:mh, :, :]
    l3_rgba = np.dstack([l3_slice, np.full((mh - 410, mw), 255, dtype=np.uint8)])
    # Suaviza a borda superior (40 px) para fundir com L1/L2 no Krita
    fade = np.linspace(0.0, 255.0, 44)[:, None]
    l3_rgba[:44, :, 3] = np.clip(fade, 0, 255).astype(np.uint8)
    Image.fromarray(l3_rgba, mode="RGBA").save(dir_layers / "env_isl01_L3_pier_shore_beach__draft.png", optimize=True)
    contact_items.append(("env_isl01_L3_pier_shore_beach__draft", l3_rgba))
    ora_layers_l3.append(("env_isl01_L3_pier_shore_beach__draft", l3_rgba, 0, 410, True))

    # --- 6. Camada 1 (Draft): Céu + Sol + Horizonte Marítimo Limpo ---
    # Combina o mini-quadro 'CAMADA 1: FUNDO' (sem ilhas/barcos/coqueiros!) como guia escalada + céu 2.1K limpo
    mini_l1 = Image.fromarray(board[1183:1437, 300:793]).resize((mw, mh), Image.Resampling.LANCZOS)
    mini_l1_rgba = np.dstack([np.array(mini_l1), np.full((mh, mw), 255, dtype=np.uint8)])
    Image.fromarray(np.array(mini_l1)).save(dir_layers / "env_isl01_L1_sky_horizon__draft.png", optimize=True)
    contact_items.append(("env_isl01_L1_sky_horizon__draft", mini_l1_rgba))
    ora_layers_l1.append(("env_isl01_L1_sky_horizon__draft", mini_l1_rgba, 0, 0, True))

    # --- Folha de Contato + Projeto .ORA Multicamadas (Krita) ---
    guides_dir = OUT_ROOT / "00_GUIAS_E_PROJETOS_KRITA"
    guides_dir.mkdir(parents=True, exist_ok=True)
    sheet = build_contact_sheet(contact_items, "LOTE 2A — WALLPAPER PARALLAX ILHA 1 (PRAIA DAS VOGAIS)", cols=3)
    sheet.save(guides_dir / "prancha_contato_wallpaper_ilha1.png", optimize=True)

    ref_rgba = np.dstack([clean_main, np.full((mh, mw), 255, dtype=np.uint8)])
    ora_groups = [
        ("04_Camada4_PrimeiroPlano_Coqueiros_Folhas", ora_layers_l4),
        ("03_Props_Animaveis_Barcos_Tico_VFX", ora_props),
        ("02_Camada3_Pier_Areia_Ondas", ora_layers_l3),
        ("01_Camada2_Promontorio_Farol", ora_layers_l2),
        ("00_Camada1_Ceu_Sol_Oceano_Fundo", ora_layers_l1),
        ("99_Referencia_Original_Limpa_Trancada", [("ref_wallpaper_ilha1_clean", ref_rgba, 0, 0, False)]),
    ]
    write_openraster_ora(guides_dir / "lote2_wallpaper_ilha1_parallax.ora", mw, mh, ora_groups, clean_main)
    return len(contact_items)


# ─────────────────────────── FRENTE 2B: RIG & MESH 2D MODULAR DA LALÁ ───────────────────────────

def poly_mask(h: int, w: int, pts: list[tuple[int, int]]) -> np.ndarray:
    m = Image.new("L", (w, h), 0)
    ImageDraw.Draw(m).polygon(pts, fill=255)
    return np.array(m) > 127


def cut_lala_part(rgba: np.ndarray, keep_mask: np.ndarray, feather_px: float = 1.4) -> tuple[np.ndarray, int, int]:
    """Recorta uma peça de um sprite RGBA já transparente preservando o alfa original e suavizando a junta."""
    out = rgba.copy()
    if feather_px > 0:
        d = ndimage.distance_transform_edt(~keep_mask)
        m_a = np.clip((feather_px - d) / feather_px, 0.0, 1.0)
        out[:, :, 3] = np.clip(np.round(out[:, :, 3].astype(np.float32) * m_a), 0, 255).astype(np.uint8)
    else:
        out[~keep_mask, 3] = 0
    out = voronoi_bleed(out)
    return tighten_alpha_bbox(out, pad=6)


def extract_lala_modular_rig() -> int:
    dir_parts = OUT_ROOT / "03_lala_rig_pecas_modulares"
    dir_expr = OUT_ROOT / "04_lala_expressoes_e_bicos"
    dir_raw = OUT_ROOT / "05_recortes_brutos_com_margem"
    for d in (dir_parts, dir_expr, dir_raw):
        d.mkdir(parents=True, exist_ok=True)

    contact_items: list[tuple[str, np.ndarray]] = []
    ora_rig_parts: list[tuple[str, np.ndarray, int, int, bool]] = []

    # 1. Base principal: chr_lala_pose_idle.png (695x1024)
    idle = np.array(Image.open(LALA_DIR / "chr_lala_pose_idle.png").convert("RGBA"))
    ih, iw = idle.shape[:2]

    # Topete XPBD (3 penas acima do crânio, c/ sangria arredondada para o osso do topete)
    m_crest = poly_mask(ih, iw, [(260, 0), (520, 0), (510, 145), (430, 175), (365, 225), (275, 255), (250, 160)])
    crest, cx, cy = cut_lala_part(idle, m_crest)
    Image.fromarray(crest, mode="RGBA").save(dir_parts / "chr_lala_crest_tuft.png", optimize=True)
    contact_items.append(("chr_lala_crest_tuft", crest))
    ora_rig_parts.append(("08_topete_xpbd", crest, cx, cy, True))

    # Cabeça base sem o topete (inclui pescoço com sangria semicircular sob o colar!)
    m_head_body = poly_mask(ih, iw, [(310, 130), (560, 130), (695, 165), (695, 445), (565, 470), (380, 465), (320, 390), (295, 250)])
    head_base, hx, hy = cut_lala_part(idle, m_head_body & (~poly_mask(ih, iw, [(260, 0), (470, 0), (430, 138), (340, 185), (265, 225)])))
    Image.fromarray(head_base, mode="RGBA").save(dir_parts / "chr_lala_head_base.png", optimize=True)
    contact_items.append(("chr_lala_head_base", head_base))
    ora_rig_parts.append(("07_cabeca_base", head_base, hx, hy, True))

    # Bico isolado (para lip-sync / substituição de visemas)
    m_beak = poly_mask(ih, iw, [(492, 172), (695, 172), (695, 440), (545, 442), (492, 330)])
    beak, bx, by = cut_lala_part(idle, m_beak)
    Image.fromarray(beak, mode="RGBA").save(dir_expr / "chr_lala_beak_open_smile.png", optimize=True)
    contact_items.append(("chr_lala_beak_open_smile", beak))

    # Asa dobrada (repouso/idle)
    m_wing_fold = poly_mask(ih, iw, [(360, 435), (445, 470), (455, 575), (370, 690), (235, 765), (155, 750), (205, 600), (285, 490)])
    wfold, wfx, wfy = cut_lala_part(idle, m_wing_fold)
    Image.fromarray(wfold, mode="RGBA").save(dir_parts / "chr_lala_wing_front_folded.png", optimize=True)
    contact_items.append(("chr_lala_wing_front_folded", wfold))
    ora_rig_parts.append(("06_asa_dobrada", wfold, wfx, wfy, True))

    # Tronco + colar com medalhão dourado (base da malha deformável!)
    m_torso = poly_mask(ih, iw, [(345, 420), (615, 420), (650, 560), (610, 720), (515, 795), (360, 795), (325, 695), (335, 540)])
    torso, tx, ty = cut_lala_part(idle, m_torso)
    Image.fromarray(torso, mode="RGBA").save(dir_parts / "chr_lala_torso_belly.png", optimize=True)
    contact_items.append(("chr_lala_torso_belly", torso))
    ora_rig_parts.append(("04_tronco_colar_mesh", torso, tx, ty, True))

    # Patas + tornozeleira com bússola fechada (sempre na pata esquerda!)
    m_legs = poly_mask(ih, iw, [(300, 735), (565, 735), (575, 935), (315, 945)])
    legs, lx, ly = cut_lala_part(idle, m_legs)
    Image.fromarray(legs, mode="RGBA").save(dir_parts / "chr_lala_legs_anklet_compass.png", optimize=True)
    contact_items.append(("chr_lala_legs_anklet_compass", legs))
    ora_rig_parts.append(("03_patas_bussola", legs, lx, ly, True))

    # Só a tornozeleira com bússola fechada (socket não-espelhável!)
    m_ank = poly_mask(ih, iw, [(302, 742), (425, 742), (425, 845), (302, 845)])
    ank, ax, ay = cut_lala_part(idle, m_ank)
    Image.fromarray(ank, mode="RGBA").save(dir_parts / "chr_lala_anklet_compass_closed.png", optimize=True)
    contact_items.append(("chr_lala_anklet_compass_closed", ank))

    # Cauda longa azul (malha deformável!)
    m_tail = poly_mask(ih, iw, [(220, 705), (345, 725), (325, 845), (165, 1024), (0, 1024), (0, 860)])
    tail, tlx, tly = cut_lala_part(idle, m_tail)
    Image.fromarray(tail, mode="RGBA").save(dir_parts / "chr_lala_tail_fan.png", optimize=True)
    contact_items.append(("chr_lala_tail_fan", tail))
    ora_rig_parts.append(("02_cauda_mesh", tail, tlx, tly, True))

    # 2. Asas abertas de voo (de chr_lala_flying_idle.png, 1024x741)
    fly = np.array(Image.open(LALA_DIR / "chr_lala_flying_idle.png").convert("RGBA"))
    fh, fw = fly.shape[:2]
    m_wf_open = poly_mask(fh, fw, [(0, 20), (310, 120), (435, 255), (415, 395), (275, 420), (0, 310)])
    wf_open, _, _ = cut_lala_part(fly, m_wf_open)
    Image.fromarray(wf_open, mode="RGBA").save(dir_parts / "chr_lala_wing_front_open.png", optimize=True)
    contact_items.append(("chr_lala_wing_front_open", wf_open))

    m_wb_open = poly_mask(fh, fw, [(585, 235), (890, 75), (960, 185), (840, 365), (610, 415), (580, 355)])
    wb_open, _, _ = cut_lala_part(fly, m_wb_open)
    Image.fromarray(wb_open, mode="RGBA").save(dir_parts / "chr_lala_wing_back_open.png", optimize=True)
    contact_items.append(("chr_lala_wing_back_open", wb_open))

    # 3. Asa apontando sílabas na tutoria (de chr_lala_incentive.png, 901x1024)
    inc = np.array(Image.open(LALA_DIR / "chr_lala_incentive.png").convert("RGBA"))
    inch, incw = inc.shape[:2]
    m_wpoint = poly_mask(inch, incw, [(0, 310), (220, 310), (355, 445), (345, 625), (150, 640), (0, 460)])
    wpoint, _, _ = cut_lala_part(inc, m_wpoint)
    Image.fromarray(wpoint, mode="RGBA").save(dir_parts / "chr_lala_wing_point.png", optimize=True)
    contact_items.append(("chr_lala_wing_point", wpoint))

    # 4. Adereços narrativos (Bússola aberta de gentle_doubt + Mini-mapa de mist_dissipation_fly)
    doubt = np.array(Image.open(LALA_DIR / "chr_lala_gentle_doubt.png").convert("RGBA"))
    dh, dw = doubt.shape[:2]
    m_comp = poly_mask(dh, dw, [(655, 315), (839, 315), (839, 575), (655, 575)])
    comp_open, _, _ = cut_lala_part(doubt, m_comp)
    Image.fromarray(comp_open, mode="RGBA").save(dir_parts / "chr_lala_prop_compass_open.png", optimize=True)
    contact_items.append(("chr_lala_prop_compass_open", comp_open))

    mist = np.array(Image.open(LALA_DIR / "chr_lala_mist_dissipation_fly.png").convert("RGBA"))
    msh, msw = mist.shape[:2]
    m_map = poly_mask(msh, msw, [(380, 560), (745, 560), (745, 820), (380, 820)])
    mini_map, _, _ = cut_lala_part(mist, m_map)
    Image.fromarray(mini_map, mode="RGBA").save(dir_parts / "chr_lala_prop_mini_map.png", optimize=True)
    contact_items.append(("chr_lala_prop_mini_map", mini_map))

    # 5. Placa de madeira + galho lateral de tutoria (de guia_animacao_lala.jpg, canto inferior direito)
    gl_rgb = np.array(Image.open(BOARD_LALA).convert("RGB"))
    px0, py0, px1, py1 = 2426, 1170, 2714, 1458
    perch_crop = gl_rgb[py0:py1, px0:px1].copy()
    Image.fromarray(perch_crop).save(dir_raw / "chr_lala_perch_wood_sign__raw_crop.png", optimize=True)
    # Fundo cinza-bege da ficha da Lalá amostrado direto dos cantos superiores esquerdos do recorte!
    bg_sample = perch_crop[:20, :20, :].reshape(-1, 3).mean(axis=0)
    perch_rgba = matte_from_flat_bg(perch_crop, (float(bg_sample[0]), float(bg_sample[1]), float(bg_sample[2])), tol=46.0)
    # Remove a Lalá acima da placa (mantendo galho direito x>=230 + placa + galho horizontal + folhas!)
    perch_rgba[:134, :232, 3] = 0
    # Gera versão LIMPA sem a palavra "sílabas" nem as garras da Lalá (amostrando madeira limpa do rodapé da placa!)
    perch_clean = perch_rgba.copy()
    # Faixa limpa de madeira na base inferior interna da placa (abaixo do texto "sílabas"): y=218..228, x=26..186
    wood_strip = perch_clean[216:228, 30:182, :3]
    wood_patch = np.array(Image.fromarray(wood_strip).resize((180, 82), Image.Resampling.LANCZOS))
    perch_clean[140:222, 22:202, :3] = wood_patch
    perch_clean[140:222, 22:202, 3] = 255
    perch_tight, _, _ = tighten_alpha_bbox(voronoi_bleed(perch_clean), pad=4)
    Image.fromarray(perch_tight, mode="RGBA").save(dir_parts / "chr_lala_perch_wood_sign.png", optimize=True)
    contact_items.append(("chr_lala_perch_wood_sign", perch_tight))

    # 6. Banco das 7 Expressões Canônicas da Cabeça (recortadas das 12 poses limpas da Lalá!)
    expr_sources = [
        ("chr_lala_head_neutral", "chr_lala_pose_idle.png", (0.36, 0.00, 1.00, 0.44)),
        ("chr_lala_head_victory", "chr_lala_pose_victory.png", (0.28, 0.00, 0.82, 0.47)),
        ("chr_lala_head_gentle_doubt", "chr_lala_gentle_doubt.png", (0.32, 0.00, 0.84, 0.44)),
        ("chr_lala_head_incentive", "chr_lala_incentive.png", (0.26, 0.00, 0.74, 0.43)),
        ("chr_lala_head_speaking", "chr_lala_speaking.png", (0.30, 0.00, 0.80, 0.47)),
        ("chr_lala_head_startled", "chr_lala_damage.png", (0.30, 0.00, 0.80, 0.46)),
        ("chr_lala_head_courageous", "chr_lala_courageous.png", (0.30, 0.00, 0.90, 0.45)),
    ]
    for ename, fname, (fx0, fy0, fx1, fy1) in expr_sources:
        p = LALA_DIR / fname
        if not p.exists():
            continue
        arr = np.array(Image.open(p).convert("RGBA"))
        eh, ew = arr.shape[:2]
        x0, y0, x1, y1 = int(ew * fx0), int(eh * fy0), int(ew * fx1), int(eh * fy1)
        sub = arr[y0:y1, x0:x1].copy()
        tight_e, _, _ = tighten_alpha_bbox(sub, pad=6)
        Image.fromarray(tight_e, mode="RGBA").save(dir_expr / f"{ename}.png", optimize=True)
        contact_items.append((ename, tight_e))

    # Camada guia de pivôs anatômicos (para ajudar o usuário no Krita a checar as sangrias de junta!)
    guide_img = Image.new("RGBA", (iw, ih), (0, 0, 0, 0))
    gd = ImageDraw.Draw(guide_img)
    pivots = [
        ("root_pelvis", 455, 710, (40, 220, 80, 230)),
        ("neck_head", 465, 435, (255, 220, 40, 230)),
        ("crest_xpbd", 395, 165, (255, 120, 40, 230)),
        ("shoulder_front", 385, 485, (60, 210, 255, 230)),
        ("tail_root", 295, 745, (190, 100, 255, 230)),
        ("ankle_compass_L", 375, 795, (255, 60, 120, 230)),
    ]
    for label, px, py, col in pivots:
        r = 16
        gd.ellipse([px - r, py - r, px + r, py + r], outline=col, width=3)
        gd.ellipse([px - 4, py - 4, px + 4, py + 4], fill=col)
        gd.text((px + 20, py - 7), label, fill=col)

    guides_dir = OUT_ROOT / "00_GUIAS_E_PROJETOS_KRITA"
    guides_dir.mkdir(parents=True, exist_ok=True)
    sheet = build_contact_sheet(contact_items, "LOTE 2B — RIG MODULAR & EXPRESSÕES DA LALÁ", cols=4)
    sheet.save(guides_dir / "prancha_contato_lala_rig.png", optimize=True)

    # Projeto .ORA multicamada do Rig da Lalá
    bg_merged = Image.new("RGB", (iw, ih), (235, 240, 248))
    bg_merged.paste(Image.fromarray(idle, mode="RGBA"), (0, 0), Image.fromarray(idle, mode="RGBA"))
    ora_groups = [
        ("00_Guia_Pivos_E_Sangrias_Ocultavel", [("guia_pivos_esqueleto", np.array(guide_img), 0, 0, True)]),
        ("01_Pecas_Rig_Lala", ora_rig_parts),
        ("99_Referencia_Pose_Idle_Trancada", [("ref_chr_lala_pose_idle", idle, 0, 0, False)]),
    ]
    write_openraster_ora(guides_dir / "lote2_lala_rig_modular.ora", iw, ih, ora_groups, np.array(bg_merged))
    return len(contact_items)


def write_krita_guide(splash_count: int, lala_count: int) -> Path:
    guide_path = OUT_ROOT / "00_GUIAS_E_PROJETOS_KRITA" / "GUIA_RETOQUE_KRITA_LOTE2.md"
    content = f"""# Guia Objetivo de Retoque no Krita — LOTE 2 Visual (`WBS 0.5`)

Este pacote contém **2 frentes completas** pré-recortadas e organizadas em projetos nativos multicamada `.ora` para o Krita, seguindo o mesmo fluxo que gerou fidelidade 1:1 no Lote 1:

- **Frente 2A — Wallpaper Animado Parallax (Tela Inicial — Ilha 1: Praia das Vogais):** `{splash_count}` camadas/props extraídos em `01_wallpaper_ilha1_camadas_parallax/` e `02_wallpaper_ilha1_props_animaveis/` + projeto `lote2_wallpaper_ilha1_parallax.ora`.
- **Frente 2B — Rig & Mesh 2D Modular da Lalá + Expressões + Poleiro de Tutoria:** `{lala_count}` peças extraídas das suas 12 poses limpas em `03_lala_rig_pecas_modulares/` e `04_lala_expressoes_e_bicos/` + projeto `lote2_lala_rig_modular.ora`.

---

## Como trabalhar (mesmo fluxo simples do Lote 1!)
1. Abra as duas folhas de contato para visão geral imediata:
   - `00_GUIAS_E_PROJETOS_KRITA/prancha_contato_wallpaper_ilha1.png`
   - `00_GUIAS_E_PROJETOS_KRITA/prancha_contato_lala_rig.png`
2. Limpe/retoque no Krita apenas os PNGs que precisarem de acabamento fino (ou abra os arquivos `.ora` para ver as camadas sobrepostas) e **salve substituindo os arquivos com o mesmo nome na mesma pasta**.

---

## Checklist Prioritário — Frente 2A (Wallpaper Parallax Ilha 1)
1. **`01_wallpaper_ilha1_camadas_parallax/env_isl01_L1_sky_horizon__draft.png`**
   - *Objetivo:* Céu + sol + nuvens + mar de fundo **sem o farol, sem barcos e sem coqueiros** (usamos o mini-quadro `CAMADA 1: FUNDO` como base limpa; se quiser mais nitidez em 2K, pinte/clonagem rápida usando o céu do `env_isl01_full_master_clean__draft.png`).
2. **`01_wallpaper_ilha1_camadas_parallax/env_isl01_L2_promontory_lighthouse.png`**
   - *Objetivo:* Conferir as bordas da falésia, da torre do farol e da casinha (transparência limpa ao redor).
3. **`01_wallpaper_ilha1_camadas_parallax/env_isl01_L3_pier_shore_beach__draft.png`**
   - *Objetivo:* Píer de madeira + arrebentação das ondas + areia dourada limpa (já pré-apagamos o bote, o caranguejo e o Tico; dê um retoque suave onde ficavam o bote e a placa da direita).
4. **`01_wallpaper_ilha1_camadas_parallax/env_isl01_L4_palm_left.png` e `env_isl01_L4_palm_right.png`**
   - *Objetivo:* Garantir fundo 100% transparente entre as folhas dos coqueiros para o balanço independente ao vento.
5. **`02_wallpaper_ilha1_props_animaveis/`**
   - Conferir bordas transparentes dos 4 veleiros, bote na areia, caranguejo, **Tico Tucano isolado (`env_isl01_tico_only.png`)**, **placa vazia (`env_isl01_wood_sign_empty.png`)** e conchas.

---

## Checklist Prioritário — Frente 2B (Rig Modular da Lalá)
Abra `lote2_lala_rig_modular.ora` para ver todas as peças alinhadas junto com os marcadores de pivô (camada `00_Guia_Pivos_E_Sangrias_Ocultavel`):
1. **Regra da Sangria Semicircular nas Juntas (ISO 04 §3.2):**
   - Em **`chr_lala_crest_tuft.png`**, **`chr_lala_wing_front_folded.png`**, **`chr_lala_wing_front_open.png`**, **`chr_lala_wing_back_open.png`**, **`chr_lala_wing_point.png`** e **`chr_lala_tail_fan.png`**, prolongue ligeiramente a base que encaixa no corpo em forma arredondada (12–20 px) para que, ao girar no solver 2-Bone IK / XPBD, nunca apareça fresta transparente!
2. **`chr_lala_torso_belly.png`**:
   - Fechar suavemente o contorno azul no ombro esquerdo (onde estava a asa dobrada) para que a asa possa abrir/levantar sem deixar buraco no tronco.
3. **`chr_lala_perch_wood_sign.png`**:
   - Conferir a limpeza da madeira onde ficava o texto `"sílabas"` e as bordas das 2 folhinhas verdes do galho.
4. **`04_lala_expressoes_e_bicos/`**:
   - Conferir os recortes das 7 cabeças expressivas (elas já vieram das suas poses limpas com canal alfa pronto!).

Quando terminar, avise que eu promovo automaticamente tudo para `/assets/art/`, gero o `lala.rig.json` real com malha UV + pivôs, empacoto os atlases multi-escala (`splash_ilha1` e `lala_rig`) e reconstruo a **`SplashScene` 100% ilustrada em 4 camadas Parallax**!
"""
    guide_path.write_text(content, encoding="utf-8")
    return guide_path


def main() -> None:
    print("=== WBS 0.5.1 — EXTRAÇÃO ASSISTIDA LOTE 2 (WALLPAPER ILHA 1 + RIG LALÁ) ===")
    n_splash = extract_splash_ilha1()
    print(f"Frente 2A (Wallpaper Parallax Ilha 1): {n_splash} camadas/props extraídos.")
    n_lala = extract_lala_modular_rig()
    print(f"Frente 2B (Rig & Expressões Lalá)    : {n_lala} peças extraídas.")
    guide = write_krita_guide(n_splash, n_lala)
    print(f"Guia Krita gerado                    : {guide}")
    print(f"Saída completa em                    : {OUT_ROOT}")


if __name__ == "__main__":
    main()
