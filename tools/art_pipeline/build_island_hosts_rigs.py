#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Construtor dos 5 rigs 2D texturizados dos anfitriões das Ilhas 2 a 5 (Alpha Kids v0.4.0-alpha.4 — Lote 7):
  - host_caju     (Ilha 2 — Floresta Amazônica: Caju Sapo + papo-tambor inflável)
  - host_capivara (Ilha 3 — Arraial Junino: Dona Capivara + sanfona articulada)
  - host_pipoca   (Ilha 4 — Rio dos Botos: Pipoca Boto + respingo d'água)
  - host_saci     (Ilha 5 — Sítio do Folclore: Saci-Pererê + carapuça animada, sem cachimbo)
  - host_boibumba (Ilha 5 — Sítio do Folclore: Boi-Bumbá + fitas coloridas e manta bordada)

Segurança e higiene:
  - Leitura confinada ao repositório (CWE-22), bloqueio de symlinks/ReparsePoints (CWE-59),
    tetos rígidos de bytes/pixels (CWE-400) e guarda explícita contra ativos reservados pós-v1.0.
  - Gravação atômica via arquivo temporário + os.replace.
  - Empacotamento em mestra única 2x truecolor (NUNCA --palette em rigs!) para preservar
    fidelidade de linha/gradiente e manter cada atlas enxuto (~250–450 KB).

Uso:
  python -B tools/art_pipeline/build_island_hosts_rigs.py [--pack] [--contact-sheet]
"""
from __future__ import annotations

import argparse
import hashlib
import io
import json
import os
import stat
import subprocess
import sys
import tempfile
from dataclasses import dataclass
from pathlib import Path
from typing import Any

MAX_SOURCE_PIXELS = 4096 * 4096
os.environ.setdefault("OPENCV_IO_MAX_IMAGE_PIXELS", str(MAX_SOURCE_PIXELS))

import cv2
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

Image.MAX_IMAGE_PIXELS = MAX_SOURCE_PIXELS

REPO_ROOT = Path(__file__).resolve().parents[2]
INBOX_DIR = (
    REPO_ROOT
    / "assets"
    / "art"
    / "_inbox_raw"
    / "lote7_acervo_toons_fases_chefes_rigs_ui"
    / "02_rigs_deformaveis_e_visemas_60hz_elenco"
)
PROVENANCE_PATH = REPO_ROOT / "art" / "manifest" / "lote7_island_hosts_provenance.json"
CONTACT_SHEET_PATH = REPO_ROOT / "art" / "relatorios" / "capturas_alpha4" / "contato_hosts_rigs.png"
ATLAS_OUT_DIR = REPO_ROOT / "src" / "AlphaKids.Game" / "Assets" / "Toon" / "atlas"
ATLAS_PACKER_DLL = REPO_ROOT / "tools" / "AlphaKids.AtlasPacker" / "bin" / "Release" / "net9.0" / "AlphaKids.AtlasPacker.dll"

# Guarda estrita pós-v1.0 (Chefes e Phase Building proibidos nesta etapa)
FORBIDDEN_PATH_TOKENS = (
    "07_chefes_de_ilha_rigs_veiculos_vfx",
    "02_chefes_ilhas_04_a_06_pos_v1_jogos_eletronicos",
    "06_phase_building_ilha01_praia",
)

MAX_SOURCE_BYTES = 24 * 1024 * 1024
MAX_OUTPUT_BYTES = 32 * 1024 * 1024
MAX_RIG_VERTICES = 220
TIER_VERTEX_BUDGET = {"LOW": 96, "MEDIUM": 112, "HIGH": 112}

# Escala dos masters: 1 unidade lógica = 1 px @1x; master @2x = 2 px por unidade lógica
MASTER_SCALE = 2
LALA_EXPRESSIONS = ("Neutral", "Speaking", "Encouraging", "Victory", "GentleDoubt", "ComicStartle")


class HostRigError(RuntimeError):
    """Falha determinística de validação ou construção de rig de anfitrião."""


# ─────────────────────────── Segurança de E/S (CWE-22/59/400) ───────────────────────────


def _is_reparse_or_link(path: Path) -> bool:
    info = os.lstat(path)
    reparse = getattr(info, "st_file_attributes", 0) & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0x400)
    return stat.S_ISLNK(info.st_mode) or bool(reparse)


def _check_forbidden_tokens(raw_text: str) -> None:
    low = raw_text.replace("\\", "/").lower()
    for token in FORBIDDEN_PATH_TOKENS:
        if token in low:
            raise HostRigError(f"Reserva pós-v1.0 violada: acesso proibido a '{raw_text}'.")


def check_no_symlink_chain(path: Path, root: Path = REPO_ROOT) -> None:
    """Caminha segmentos NÃO resolvidos de `path` dentro de `root` e bloqueia symlinks/ReparsePoints (CWE-59)."""
    try:
        rel = path.relative_to(root)
    except ValueError:
        try:
            rel = path.relative_to(root.resolve())
        except ValueError as exc:
            raise HostRigError(f"CWE-22: caminho '{path}' fora da raiz '{root}'.") from exc
    if any(p == ".." for p in rel.parts):
        raise HostRigError(f"CWE-22: travessia '..' recusada em '{path}'.")
    cur = root
    for part in rel.parts:
        cur = cur / part
        if os.path.lexists(cur) and _is_reparse_or_link(cur):
            raise HostRigError(f"CWE-59: symlink ou ReparsePoint não permitido em '{cur}'.")


def ensure_safe_dir(path: Path, root: Path = REPO_ROOT) -> None:
    _check_forbidden_tokens(path.as_posix())
    check_no_symlink_chain(path, root)
    path.mkdir(parents=True, exist_ok=True)
    check_no_symlink_chain(path, root)
    if not path.resolve().is_relative_to(root.resolve()):
        raise HostRigError(f"CWE-22: diretório '{path}' escapou da raiz '{root}'.")


def read_confined_bytes(path: Path, root: Path = REPO_ROOT, max_bytes: int = MAX_SOURCE_BYTES) -> bytes:
    _check_forbidden_tokens(path.as_posix())
    check_no_symlink_chain(path, root)
    resolved_root = root.resolve()
    resolved = path.resolve()
    try:
        rel = resolved.relative_to(resolved_root)
    except ValueError as exc:
        raise HostRigError(f"CWE-22: caminho '{path}' fora da raiz '{root}'.") from exc

    rel_posix = rel.as_posix()
    _check_forbidden_tokens(rel_posix)

    if not resolved.is_file():
        raise HostRigError(f"Arquivo inexistente: '{rel_posix}'.")

    size = resolved.stat().st_size
    if size <= 0 or size > max_bytes:
        raise HostRigError(f"CWE-400: tamanho de '{rel_posix}' fora do teto ({size} B).")

    with open(resolved, "rb") as fh:
        data = fh.read(max_bytes + 1)
    if len(data) > max_bytes:
        raise HostRigError(f"CWE-400: leitura excedeu {max_bytes} B em '{rel_posix}'.")
    return data


def atomic_write_bytes(path: Path, payload: bytes) -> None:
    if len(payload) > MAX_OUTPUT_BYTES:
        raise HostRigError(f"CWE-400: saída '{path.name}' excede teto de {MAX_OUTPUT_BYTES} B ({len(payload)} B).")
    _check_forbidden_tokens(path.as_posix())
    check_no_symlink_chain(path, REPO_ROOT)
    ensure_safe_dir(path.parent, REPO_ROOT)
    check_no_symlink_chain(path, REPO_ROOT)
    resolved_root = REPO_ROOT.resolve()
    if not path.parent.resolve().is_relative_to(resolved_root):
        raise HostRigError(f"CWE-22: destino '{path}' fora do repositório.")

    fd, tmp_name = tempfile.mkstemp(prefix=".tmp_", suffix=".part", dir=str(path.parent))
    try:
        with os.fdopen(fd, "wb") as fh:
            fh.write(payload)
            fh.flush()
            os.fsync(fh.fileno())
        os.replace(tmp_name, path)
    except Exception:
        if os.path.exists(tmp_name):
            os.unlink(tmp_name)
        raise


def atomic_write_text(path: Path, text: str) -> None:
    atomic_write_bytes(path, text.encode("utf-8"))


def save_png_atomic(path: Path, rgba: np.ndarray) -> str:
    pil = Image.fromarray(rgba, mode="RGBA")
    buf = io.BytesIO()
    pil.save(buf, format="PNG", optimize=True, compress_level=9)
    raw = buf.getvalue()
    atomic_write_bytes(path, raw)
    return hashlib.sha256(raw).hexdigest()


def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


# ─────────────────────────── Processamento de Imagem & Matting ───────────────────────────


def decode_sheet_rgb(path: Path) -> tuple[np.ndarray, str]:
    raw = read_confined_bytes(path)
    # Verifica cabeçalho de dimensões ANTES de decodificar pixels no OpenCV (CWE-400 decompression bomb)
    try:
        with Image.open(io.BytesIO(raw)) as probe:
            pw, ph = probe.size
    except Exception as exc:
        raise HostRigError(f"CWE-400: cabeçalho de imagem recusado em '{path.name}': {exc}") from exc
    if pw <= 0 or ph <= 0 or pw * ph > MAX_SOURCE_PIXELS:
        raise HostRigError(f"CWE-400: imagem '{path.name}' excede limite de pixels ({pw}x{ph}).")
    arr = np.frombuffer(raw, dtype=np.uint8)
    bgr = cv2.imdecode(arr, cv2.IMREAD_COLOR)
    if bgr is None:
        raise HostRigError(f"Falha ao decodificar imagem '{path.name}'.")
    h, w = bgr.shape[:2]
    if w * h > MAX_SOURCE_PIXELS:
        raise HostRigError(f"CWE-400: imagem '{path.name}' excede limite de pixels ({w}x{h}).")
    rgb = cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB)
    return rgb, sha256_bytes(raw)


def estimate_bg_rgb(sheet: np.ndarray) -> np.ndarray:
    h, w = sheet.shape[:2]
    samples = np.concatenate(
        [
            sheet[16:36, :].reshape(-1, 3),
            sheet[h - 36 : h - 16, :].reshape(-1, 3),
            sheet[:, 16:36].reshape(-1, 3),
            sheet[:, w - 36 : w - 16].reshape(-1, 3),
        ],
        axis=0,
    )
    return np.median(samples, axis=0).astype(np.float32)


def extract_cutout(
    sheet: np.ndarray,
    bg_rgb: np.ndarray,
    box: tuple[int, int, int, int],
    *,
    bg_tol: float = 28.0,
    soft_band: float = 16.0,
    keep_internal_holes: bool = False,
    flip_x: bool = False,
    rotate_deg: float = 0.0,
    clean_joint_pins: bool = False,
    pad: int = 8,
) -> np.ndarray:
    """
    Recorta a caixa (x1, y1, x2, y2) da prancha, remove o fundo estúdio via flood-fill a partir
    das bordas (preservando olhos brancos e detalhes claros internos!), aplica antisserrilhado
    suave nas bordas com descontaminação de cor, opcionalmente limpa pinos de articulação e
    gira/espelha com filtro Lanczos em espaço pré-multiplicado.
    """
    h_img, w_img = sheet.shape[:2]
    x1, y1, x2, y2 = box
    x1 = max(0, x1 - pad)
    y1 = max(0, y1 - pad)
    x2 = min(w_img, x2 + pad)
    y2 = min(h_img, y2 + pad)
    crop = sheet[y1:y2, x1:x2].copy()
    ch, cw = crop.shape[:2]

    # Suavização bilateral leve para eliminar artefatos JPEG sem borrar traços de contorno
    bgr_clean = cv2.bilateralFilter(cv2.cvtColor(crop, cv2.COLOR_RGB2BGR), 5, 18, 18)
    rgb = cv2.cvtColor(bgr_clean, cv2.COLOR_BGR2RGB).astype(np.float32)

    # Distância ao fundo cinza-azulado do estúdio
    dist = np.linalg.norm(rgb - bg_rgb[None, None, :], axis=2)

    # Flood-fill a partir de toda a moldura externa (1 px) em pixels semelhantes ao fundo
    bg_candidate = (dist < bg_tol).astype(np.uint8)
    # Adiciona 1 px de borda de fundo artificial para garantir conectividade completa ao redor
    padded_cand = np.pad(bg_candidate, 1, mode="constant", constant_values=1)
    ff_mask = np.zeros((ch + 4, cw + 4), dtype=np.uint8)
    work = padded_cand.copy()
    cv2.floodFill(work, ff_mask, (0, 0), 2)
    exterior_bg = (work[1:-1, 1:-1] == 2)

    if keep_internal_holes:
        # Remove também buracos internos de fundo puro (ex.: entre alça de sanfona ou chifres)
        # Apenas regiões cujo RGB seja muito próximo do fundo e de baixa saturação
        sat = np.max(rgb, axis=2) - np.min(rgb, axis=2)
        bg_sat = float(np.max(bg_rgb) - np.min(bg_rgb))
        interior_bg = (dist < (bg_tol * 0.72)) & (np.abs(sat - bg_sat) < 12.0)
        bg_mask = exterior_bg | interior_bg
    else:
        bg_mask = exterior_bg

    # Transição macia (1.5 px) somente junto à fronteira exterior com o fundo
    fg_hard = (~bg_mask).astype(np.uint8)
    # Remove poeira isolada minúscula (<= 16 px)
    num, lbl, stats, _ = cv2.connectedComponentsWithStats(fg_hard, connectivity=8)
    for idx in range(1, num):
        if stats[idx, cv2.CC_STAT_AREA] <= 20:
            fg_hard[lbl == idx] = 0

    # Distância da borda do objeto em direção ao fundo
    near_bg = ndimage.binary_dilation(fg_hard == 0, iterations=2) & (fg_hard == 1)
    alpha = fg_hard.astype(np.float32)
    if np.any(near_bg):
        edge_ramp = np.clip((dist - (bg_tol * 0.65)) / max(soft_band, 1.0), 0.0, 1.0)
        alpha[near_bg] = np.minimum(alpha[near_bg], edge_ramp[near_bg])

    # Descontaminação do halo do fundo em pixels semitransparentes
    semi = (alpha > 0.02) & (alpha < 0.98)
    if np.any(semi):
        a = alpha[semi, None]
        rgb[semi] = np.clip((rgb[semi] - bg_rgb[None, :] * (1.0 - a)) / np.maximum(a, 0.18), 0.0, 255.0)

    rgb_u8 = np.clip(np.rint(rgb), 0, 255).astype(np.uint8)
    alpha_u8 = np.clip(np.rint(alpha * 255.0), 0, 255).astype(np.uint8)
    rgb_u8[alpha_u8 == 0] = 0

    if clean_joint_pins:
        rgb_u8 = remove_joint_pin_dots(rgb_u8, alpha_u8)

    rgba = np.dstack([rgb_u8, alpha_u8])
    if flip_x:
        rgba = rgba[:, ::-1, :].copy()
    if abs(rotate_deg) > 0.01:
        rgba = rotate_rgba_pma(rgba, rotate_deg)

    return trim_rgba(rgba, margin=2)


def remove_joint_pin_dots(rgb: np.ndarray, alpha: np.ndarray) -> np.ndarray:
    """
    Suaviza os pequenos círculos cinza-claros (pinos de articulação da prancha de produção)
    localizados no interior de torsos e membros, sem afetar olhos nem detalhes grandes.
    """
    h, w = alpha.shape
    interior = ndimage.binary_erosion(alpha > 235, iterations=4)
    if not np.any(interior):
        return rgb

    hsv = cv2.cvtColor(rgb, cv2.COLOR_RGB2HSV)
    sat = hsv[:, :, 1]
    val = hsv[:, :, 2]
    # Pinos de articulação são discos pequenos, dessaturados (cinza claro #C8..#EC) no interior da peça
    pin_cand = (interior & (sat < 38) & (val > 175) & (val < 246)).astype(np.uint8)
    num, lbl, stats, _ = cv2.connectedComponentsWithStats(pin_cand, connectivity=8)
    inpaint_mask = np.zeros((h, w), dtype=np.uint8)
    found = False
    for idx in range(1, num):
        area = int(stats[idx, cv2.CC_STAT_AREA])
        bw = int(stats[idx, cv2.CC_STAT_WIDTH])
        bh = int(stats[idx, cv2.CC_STAT_HEIGHT])
        if not (45 <= area <= 1450 and 7 <= bw <= 46 and 7 <= bh <= 46):
            continue
        aspect = bw / max(bh, 1)
        fill = area / max(bw * bh, 1)
        if 0.65 <= aspect <= 1.55 and fill >= 0.52:
            comp = (lbl == idx).astype(np.uint8)
            # Dilata um pouco para englobar o contorno fino do pino
            comp = cv2.dilate(comp, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9)))
            inpaint_mask |= comp * 255
            found = True

    if not found:
        return rgb

    bgr = cv2.cvtColor(rgb, cv2.COLOR_RGB2BGR)
    healed = cv2.inpaint(bgr, inpaint_mask, 5, cv2.INPAINT_TELEA)
    out = cv2.cvtColor(healed, cv2.COLOR_BGR2RGB)
    out[alpha == 0] = 0
    return out


def rotate_rgba_pma(rgba: np.ndarray, angle_deg: float) -> np.ndarray:
    a = rgba[:, :, 3:4].astype(np.float32) / 255.0
    pma = np.concatenate([rgba[:, :, :3].astype(np.float32) * a, rgba[:, :, 3:4].astype(np.float32)], axis=2)
    h, w = rgba.shape[:2]
    diag = int(np.ceil(np.hypot(w, h))) + 8
    canvas = np.zeros((diag, diag, 4), dtype=np.float32)
    ox = (diag - w) // 2
    oy = (diag - h) // 2
    canvas[oy : oy + h, ox : ox + w] = pma
    M = cv2.getRotationMatrix2D((diag / 2.0, diag / 2.0), -angle_deg, 1.0)
    rot = cv2.warpAffine(canvas, M, (diag, diag), flags=cv2.INTER_CUBIC, borderMode=cv2.BORDER_CONSTANT)
    rot = np.clip(rot, 0.0, 255.0)
    ra = rot[:, :, 3:4]
    rgb = np.where(ra > 1.0, np.clip(rot[:, :, :3] * (255.0 / np.maximum(ra, 1.0)), 0.0, 255.0), 0.0)
    out = np.concatenate([np.rint(rgb), np.rint(ra)], axis=2).astype(np.uint8)
    out[out[:, :, 3] == 0, :3] = 0
    return out


def trim_rgba(rgba: np.ndarray, margin: int = 2) -> np.ndarray:
    ys, xs = np.nonzero(rgba[:, :, 3] > 6)
    if len(xs) == 0:
        return np.zeros((8, 8, 4), dtype=np.uint8)
    x1 = max(0, int(xs.min()) - margin)
    y1 = max(0, int(ys.min()) - margin)
    x2 = min(rgba.shape[1], int(xs.max()) + 1 + margin)
    y2 = min(rgba.shape[0], int(ys.max()) + 1 + margin)
    return rgba[y1:y2, x1:x2].copy()


def resize_rgba_pma(rgba: np.ndarray, target_w: int, target_h: int) -> np.ndarray:
    tw = max(4, int(target_w))
    th = max(4, int(target_h))
    a = rgba[:, :, 3:4].astype(np.float32) / 255.0
    pma = np.concatenate([rgba[:, :, :3].astype(np.float32) * a, rgba[:, :, 3:4].astype(np.float32)], axis=2)
    pma_u8 = np.clip(np.rint(pma), 0, 255).astype(np.uint8)
    resized = np.asarray(Image.fromarray(pma_u8, mode="RGBA").resize((tw, th), Image.Resampling.LANCZOS), dtype=np.float32)
    ra = resized[:, :, 3:4]
    rgb = np.where(ra > 1.0, np.clip(resized[:, :, :3] * (255.0 / np.maximum(ra, 1.0)), 0.0, 255.0), 0.0)
    out = np.concatenate([np.rint(rgb), np.rint(ra)], axis=2).astype(np.uint8)
    out[out[:, :, 3] == 0, :3] = 0
    return out


def fit_into_box_rgba(rgba: np.ndarray, box_w: int, box_h: int, *, fill_mode: str = "contain") -> np.ndarray:
    """Ajusta a peça mantendo proporção (ou preenchendo) em um retângulo @2x limpo."""
    sh, sw = rgba.shape[:2]
    if fill_mode == "stretch":
        return resize_rgba_pma(rgba, box_w, box_h)
    scale = min(box_w / max(sw, 1), box_h / max(sh, 1))
    nw = max(4, int(round(sw * scale)))
    nh = max(4, int(round(sh * scale)))
    scaled = resize_rgba_pma(rgba, nw, nh)
    canvas = np.zeros((box_h, box_w, 4), dtype=np.uint8)
    ox = (box_w - nw) // 2
    oy = (box_h - nh) // 2
    canvas[oy : oy + nh, ox : ox + nw] = scaled
    return canvas


def compose_rgba_over(base: np.ndarray, overlay: np.ndarray, ox: int, oy: int) -> np.ndarray:
    out = base.copy()
    bh, bw = out.shape[:2]
    oh, ow = overlay.shape[:2]
    x1 = max(0, ox)
    y1 = max(0, oy)
    x2 = min(bw, ox + ow)
    y2 = min(bh, oy + oh)
    if x2 <= x1 or y2 <= y1:
        return out
    src = overlay[y1 - oy : y2 - oy, x1 - ox : x2 - ox].astype(np.float32)
    dst = out[y1:y2, x1:x2].astype(np.float32)
    sa = src[:, :, 3:4] / 255.0
    da = dst[:, :, 3:4] / 255.0
    oa = sa + da * (1.0 - sa)
    rgb = np.where(oa > 1e-5, (src[:, :, :3] * sa + dst[:, :, :3] * da * (1.0 - sa)) / np.maximum(oa, 1e-5), 0.0)
    out[y1:y2, x1:x2, :3] = np.clip(np.rint(rgb), 0, 255).astype(np.uint8)
    out[y1:y2, x1:x2, 3] = np.clip(np.rint(oa[:, :, 0] * 255.0), 0, 255).astype(np.uint8)
    out[out[:, :, 3] == 0, :3] = 0
    return out


def make_opaque_blink_patch(blink_rgba: np.ndarray, skin_rgb: tuple[int, int, int]) -> np.ndarray:
    """
    Adiciona um fundo elíptico suave na cor da pele atrás dos olhos fechados de piscada,
    para que ao sobrepor o slot 'eyelid' acima de 'eyes' nenhuma pupila vaze por baixo.
    """
    h, w = blink_rgba.shape[:2]
    patch = np.zeros((h, w, 4), dtype=np.uint8)
    pil = Image.fromarray(patch, mode="RGBA")
    drw = ImageDraw.Draw(pil)
    # Duas elipses suaves cobrindo a área dos olhos esquerdo e direito
    pad_x = max(2, int(w * 0.05))
    pad_y = max(2, int(h * 0.08))
    drw.ellipse([pad_x, pad_y, int(w * 0.48), h - pad_y], fill=(*skin_rgb, 245))
    drw.ellipse([int(w * 0.52), pad_y, w - pad_x, h - pad_y], fill=(*skin_rgb, 245))
    backing = np.array(pil, dtype=np.uint8, copy=True)
    # Suaviza a borda da pálpebra
    backing[:, :, 3] = cv2.GaussianBlur(backing[:, :, 3], (5, 5), 1.4)
    return compose_rgba_over(backing, blink_rgba, 0, 0)


def make_single_eye_blink_patch(blink_rgba: np.ndarray, skin_rgb: tuple[int, int, int]) -> np.ndarray:
    h, w = blink_rgba.shape[:2]
    patch = np.zeros((h, w, 4), dtype=np.uint8)
    pil = Image.fromarray(patch, mode="RGBA")
    drw = ImageDraw.Draw(pil)
    pad_x = max(2, int(w * 0.06))
    pad_y = max(2, int(h * 0.08))
    drw.ellipse([pad_x, pad_y, w - pad_x, h - pad_y], fill=(*skin_rgb, 245))
    backing = np.array(pil, dtype=np.uint8, copy=True)
    backing[:, :, 3] = cv2.GaussianBlur(backing[:, :, 3], (5, 5), 1.4)
    return compose_rgba_over(backing, blink_rgba, 0, 0)


def compose_limb(upper_rgba: np.ndarray, lower_rgba: np.ndarray, offset_xy: tuple[int, int]) -> np.ndarray:
    """Combina coxa + pata/pé num membro único sem costura para evitar folgas em animações leves."""
    uh, uw = upper_rgba.shape[:2]
    lh, lw = lower_rgba.shape[:2]
    ox, oy = offset_xy
    min_x = min(0, ox)
    min_y = min(0, oy)
    max_x = max(uw, ox + lw)
    max_y = max(uh, oy + lh)
    canvas = np.zeros((max_y - min_y, max_x - min_x, 4), dtype=np.uint8)
    canvas = compose_rgba_over(canvas, lower_rgba, ox - min_x, oy - min_y)
    canvas = compose_rgba_over(canvas, upper_rgba, -min_x, -min_y)
    return trim_rgba(canvas, margin=2)


# ─────────────────────────── Definição dos 5 Anfitriões ───────────────────────────


@dataclass(frozen=True)
class PieceSpec:
    region_suffix: str                 # vira chr_<host>_<suffix>
    rect: tuple[float, float, float, float]  # (x1, y1, x2, y2) em unidades lógicas (pés em (0, 0), y negativo para cima)
    bone_idx: int
    mesh_id: str | None = None         # se compartilhado (ex.: eyes, mouth), usa mesmo mesh_id
    source_box: tuple[int, int, int, int] = (0, 0, 0, 0)
    flip_x: bool = False
    rotate_deg: float = 0.0
    keep_holes: bool = False
    clean_pins: bool = False
    fill_mode: str = "contain"
    # Montagem composta opcional (ex.: perna = coxa + pé)
    extra_box: tuple[int, int, int, int] | None = None
    extra_offset_px: tuple[int, int] = (0, 0)
    # Patch de pálpebra opaca sobre a cor da pele
    blink_skin_rgb: tuple[int, int, int] | None = None
    blink_single_eye: bool = False
    # Malha deformável 2x2 no torso (opcional)
    deform_grid: tuple[int, int] | None = None
    deform_parent_bone: int | None = None


def quad_mesh_json(mesh_id: str, region_id: str, rect: tuple[float, float, float, float], bone: int) -> dict[str, Any]:
    x1, y1, x2, y2 = rect
    return {
        "id": mesh_id,
        "regionId": region_id,
        "vertices": [round(x1, 3), round(y1, 3), round(x2, 3), round(y1, 3), round(x1, 3), round(y2, 3), round(x2, 3), round(y2, 3)],
        "uvs": [0.0, 0.0, 1.0, 0.0, 0.0, 1.0, 1.0, 1.0],
        "triangles": [0, 1, 2, 1, 3, 2],
        "weights": [[[bone, 1.0]], [[bone, 1.0]], [[bone, 1.0]], [[bone, 1.0]]],
    }


def grid_mesh_json(
    mesh_id: str,
    region_id: str,
    rect: tuple[float, float, float, float],
    top_bone: int,
    bottom_bone: int,
    cols: int = 2,
    rows: int = 2,
) -> dict[str, Any]:
    x1, y1, x2, y2 = rect
    verts: list[float] = []
    uvs: list[float] = []
    weights: list[list[list[float]]] = []
    for r in range(rows + 1):
        v = r / rows
        y = y1 + (y2 - y1) * v
        # topo acompanha torso, base mistura com root para squash & stretch orgânico
        w_top = round(1.0 - 0.65 * v, 4)
        w_bot = round(1.0 - w_top, 4)
        for c in range(cols + 1):
            u = c / cols
            x = x1 + (x2 - x1) * u
            verts.extend([round(x, 3), round(y, 3)])
            uvs.extend([round(u, 4), round(v, 4)])
            if w_bot <= 0.001:
                weights.append([[top_bone, 1.0]])
            else:
                weights.append([[top_bone, w_top], [bottom_bone, w_bot]])

    tris: list[int] = []
    stride = cols + 1
    for r in range(rows):
        for c in range(cols):
            i0 = r * stride + c
            i1 = i0 + 1
            i2 = i0 + stride
            i3 = i2 + 1
            tris.extend([i0, i1, i2, i1, i3, i2])

    return {
        "id": mesh_id,
        "regionId": region_id,
        "vertices": verts,
        "uvs": uvs,
        "triangles": tris,
        "weights": weights,
    }


def build_caju_spec() -> dict[str, Any]:
    """Ilha 2 — Caju Sapo (altura lógica ~164 u, pés em y=0)."""
    # Ossos: 0=root, 1=torso, 2=head, 3=sac, 4=arm_far, 5=arm_near, 6=leg_far, 7=leg_near
    bones = [
        {"id": "root", "parent": -1, "bind": [0.0, 0.0]},
        {"id": "torso", "parent": 0, "bind": [0.0, -56.0]},
        {"id": "head", "parent": 1, "bind": [4.0, -108.0]},
        {"id": "sac", "parent": 1, "bind": [6.0, -96.0]},
        {"id": "arm_far", "parent": 1, "bind": [26.0, -92.0]},
        {"id": "arm_near", "parent": 1, "bind": [-26.0, -92.0]},
        {"id": "leg_far", "parent": 0, "bind": [16.0, -34.0]},
        {"id": "leg_near", "parent": 0, "bind": [-16.0, -34.0]},
    ]
    torso_rect = (-36.0, -114.0, 38.0, -24.0)
    head_rect = (-42.0, -164.0, 46.0, -92.0)
    eyes_rect = (-32.0, -162.0, 36.0, -126.0)
    mouth_rect = (-34.0, -134.0, 36.0, -92.0)
    sac_rect = (-34.0, -108.0, 44.0, -38.0)
    arm_far_rect = (10.0, -104.0, 72.0, -62.0)
    arm_near_rect = (-70.0, -104.0, -8.0, -62.0)
    leg_far_rect = (4.0, -48.0, 54.0, 4.0)
    leg_near_rect = (-44.0, -48.0, 6.0, 4.0)

    pieces = [
        PieceSpec("torso", torso_rect, 1, "torso", (646, 112, 952, 470), clean_pins=True, deform_grid=(2, 2), deform_parent_bone=0),
        PieceSpec("head", head_rect, 2, "head", (1028, 128, 1362, 430)),
        PieceSpec("sac_idle", (-24.0, -106.0, 32.0, -60.0), 3, "sac_idle", (1692, 192, 1922, 394), clean_pins=True),
        PieceSpec("sac_mid", (-28.0, -108.0, 36.0, -52.0), 3, "sac_mid", (1984, 186, 2218, 424), clean_pins=True),
        PieceSpec("sac_puff", sac_rect, 3, "sac_puff", (2272, 168, 2550, 458), clean_pins=True),
        PieceSpec("arm_far", arm_far_rect, 4, "arm_far", (828, 524, 1282, 720), clean_pins=True),
        PieceSpec("arm_near", arm_near_rect, 5, "arm_near", (1564, 524, 2032, 726), flip_x=True, clean_pins=True),
        PieceSpec("leg_far", leg_far_rect, 6, "leg_far", (608, 774, 764, 1018), extra_box=(1844, 822, 2064, 1026), extra_offset_px=(24, 130), clean_pins=True),
        PieceSpec("leg_near", leg_near_rect, 7, "leg_near", (1358, 774, 1516, 1018), extra_box=(1030, 822, 1248, 1026), extra_offset_px=(-68, 130), clean_pins=True),
        # Olhos (Row 4)
        PieceSpec("eyes_neutral", eyes_rect, 2, "eyes", (590, 1086, 826, 1222)),
        PieceSpec("eyes_happy", eyes_rect, 2, "eyes", (862, 1086, 1096, 1222)),
        PieceSpec("eyes_wide", eyes_rect, 2, "eyes", (1132, 1082, 1366, 1222)),
        PieceSpec("eyes_wink", eyes_rect, 2, "eyes", (1402, 1086, 1636, 1222)),
        PieceSpec("eyes_blink", eyes_rect, 2, "eyes", (1940, 1086, 2176, 1222), blink_skin_rgb=(136, 178, 74)),
        # Bocas / Visemas (Row 5)
        PieceSpec("mouth_closed", mouth_rect, 2, "mouth", (590, 1296, 826, 1424)),
        PieceSpec("mouth_small", mouth_rect, 2, "mouth", (1420, 1286, 1650, 1426)),
        PieceSpec("mouth_mid", mouth_rect, 2, "mouth", (1142, 1280, 1378, 1434)),
        PieceSpec("mouth_wide", mouth_rect, 2, "mouth", (868, 1278, 1104, 1442)),
        PieceSpec("mouth_round", mouth_rect, 2, "mouth", (1700, 1266, 1862, 1448)),
    ]

    slots = [
        {"id": "arm_far", "order": 10, "attachments": {"default": {"mesh": "arm_far", "region": "chr_host_caju_arm_far"}}},
        {"id": "leg_far", "order": 20, "attachments": {"default": {"mesh": "leg_far", "region": "chr_host_caju_leg_far"}}},
        {"id": "leg_near", "order": 30, "attachments": {"default": {"mesh": "leg_near", "region": "chr_host_caju_leg_near"}}},
        {"id": "torso", "order": 40, "attachments": {"default": {"mesh": "torso", "liteMesh": "torso_q", "region": "chr_host_caju_torso"}}},
        {
            "id": "sac",
            "order": 55,
            "attachments": {
                "idle": {"mesh": "sac_idle", "region": "chr_host_caju_sac_idle"},
                "mid": {"mesh": "sac_mid", "region": "chr_host_caju_sac_mid"},
                "puff": {"mesh": "sac_puff", "region": "chr_host_caju_sac_puff"},
            },
        },
        {"id": "arm_near", "order": 70, "attachments": {"default": {"mesh": "arm_near", "region": "chr_host_caju_arm_near"}}},
        {"id": "head", "order": 100, "attachments": {"neutral": {"mesh": "head", "region": "chr_host_caju_head"}}},
        {
            "id": "mouth",
            "order": 102,
            "attachments": {
                "closed": {"mesh": "mouth", "region": "chr_host_caju_mouth_closed"},
                "open_small": {"mesh": "mouth", "region": "chr_host_caju_mouth_small"},
                "open_mid": {"mesh": "mouth", "region": "chr_host_caju_mouth_mid"},
                "open_wide": {"mesh": "mouth", "region": "chr_host_caju_mouth_wide"},
                "round_o": {"mesh": "mouth", "region": "chr_host_caju_mouth_round"},
            },
        },
        {
            "id": "eyes",
            "order": 104,
            "attachments": {
                "neutral": {"mesh": "eyes", "region": "chr_host_caju_eyes_neutral"},
                "happy": {"mesh": "eyes", "region": "chr_host_caju_eyes_happy"},
                "wide": {"mesh": "eyes", "region": "chr_host_caju_eyes_wide"},
                "wink": {"mesh": "eyes", "region": "chr_host_caju_eyes_wink"},
            },
        },
        {"id": "eyelid", "order": 106, "attachments": {"closed": {"mesh": "eyes", "region": "chr_host_caju_eyes_blink"}}},
    ]

    base_state = {
        "arm_far": "default", "leg_far": "default", "leg_near": "default", "torso": "default",
        "sac": "idle", "arm_near": "default", "head": "neutral", "mouth": "lip", "eyes": "neutral",
    }
    states = {
        "Neutral": dict(base_state),
        "Speaking": {**base_state, "sac": "mid", "eyes": "happy"},
        "Encouraging": {**base_state, "sac": "mid", "eyes": "wink"},
        "Victory": {**base_state, "sac": "puff", "eyes": "happy", "mouth": "lip:open_wide"},
        "GentleDoubt": {**base_state, "eyes": "neutral"},
        "ComicStartle": {**base_state, "sac": "puff", "eyes": "wide", "mouth": "lip:round_o"},
    }
    poses = {
        "Speaking": {"arm_far": -18.0, "arm_near": 10.0, "head": 3.0},
        "Encouraging": {"arm_far": -28.0, "arm_near": 14.0, "head": -4.0},
        "Victory": {"arm_far": -42.0, "arm_near": 36.0, "torso": -3.0, "head": -5.0},
        "GentleDoubt": {"head": 7.0, "arm_near": 8.0},
        "ComicStartle": {"arm_far": -34.0, "arm_near": 32.0, "torso": 4.0, "head": -6.0},
    }
    motion = {
        "breath": ["torso", "sac"],
        "breathLite": ["torso"],
        "breathScale": 2.4,
        "hopScale": 4.8,
        "chestLeanGain": 0.6,
        "headTiltGain": 0.8,
        "gesture": {"arm_far": 10.0, "sac": 4.0},
        "gestureFrequency": 6.5,
    }
    return {
        "id": "host_caju",
        "source": "rig_mesh_caju_sapo_ilha02_visemas_60hz__8cbcc70257cc4eb5.jpeg",
        "bones": bones,
        "pieces": pieces,
        "slots": slots,
        "states": states,
        "poses": poses,
        "motion": motion,
        "hitSlots": ["torso", "head", "sac", "leg_far", "leg_near"],
    }


def build_capivara_spec() -> dict[str, Any]:
    """Ilha 3 — Dona Capivara com chapéu de palha, bandana e sanfona (altura lógica ~170 u)."""
    # Nota: a arte da prancha olha para a esquerda; flip_x=True coloca a pose canônica olhando para +1 (direita).
    bones = [
        {"id": "root", "parent": -1, "bind": [0.0, 0.0]},
        {"id": "torso", "parent": 0, "bind": [0.0, -56.0]},
        {"id": "head", "parent": 1, "bind": [6.0, -108.0]},
        {"id": "hat", "parent": 2, "bind": [2.0, -144.0]},
        {"id": "arm_far", "parent": 1, "bind": [20.0, -90.0]},
        {"id": "arm_near", "parent": 1, "bind": [-20.0, -88.0]},
        {"id": "accordion", "parent": 1, "bind": [24.0, -76.0]},
        {"id": "leg_far", "parent": 0, "bind": [14.0, -34.0]},
        {"id": "leg_near", "parent": 0, "bind": [-16.0, -34.0]},
        {"id": "tail", "parent": 1, "bind": [-30.0, -38.0]},
    ]
    torso_rect = (-36.0, -112.0, 36.0, -24.0)
    bandana_rect = (-32.0, -110.0, 38.0, -66.0)
    head_rect = (-38.0, -158.0, 44.0, -92.0)
    hat_rect = (-54.0, -172.0, 52.0, -116.0)
    eyes_rect = (2.0, -138.0, 38.0, -118.0)
    mouth_rect = (14.0, -132.0, 46.0, -94.0)
    acc_rect = (-10.0, -102.0, 58.0, -48.0)
    arm_far_rect = (8.0, -102.0, 48.0, -56.0)
    arm_near_rect = (-36.0, -100.0, 12.0, -52.0)
    leg_far_rect = (2.0, -52.0, 46.0, 4.0)
    leg_near_rect = (-34.0, -52.0, 10.0, 4.0)
    tail_rect = (-54.0, -56.0, -20.0, -22.0)

    pieces = [
        PieceSpec("tail", tail_rect, 9, "tail", (2102, 836, 2246, 984), flip_x=True),
        PieceSpec("torso", torso_rect, 1, "torso", (1892, 102, 2208, 468), flip_x=True, clean_pins=True, deform_grid=(2, 2), deform_parent_bone=0),
        PieceSpec("bandana", bandana_rect, 1, "bandana", (1482, 118, 1830, 416), flip_x=True, keep_holes=True),
        PieceSpec("head", head_rect, 2, "head", (1062, 102, 1420, 458), flip_x=True, clean_pins=True),
        PieceSpec("hat", hat_rect, 3, "hat", (574, 96, 1022, 464), flip_x=True, keep_holes=True),
        PieceSpec("arm_far", arm_far_rect, 4, "arm_far", (598, 498, 796, 728), flip_x=True, clean_pins=True),
        PieceSpec("arm_near", arm_near_rect, 5, "arm_near", (1326, 498, 1522, 754), flip_x=True, clean_pins=True),
        PieceSpec("accordion_mid", acc_rect, 6, "accordion", (2188, 550, 2368, 722), flip_x=True, keep_holes=True),
        PieceSpec("accordion_open", (-16.0, -104.0, 66.0, -44.0), 6, "accordion_open", (1792, 498, 2030, 744), flip_x=True, keep_holes=True),
        PieceSpec("leg_far", leg_far_rect, 7, "leg_far", (590, 774, 762, 1012), extra_box=(1066, 794, 1264, 1016), extra_offset_px=(8, 128), flip_x=True, clean_pins=True),
        PieceSpec("leg_near", leg_near_rect, 8, "leg_near", (1354, 774, 1526, 1012), extra_box=(1830, 794, 2028, 1016), extra_offset_px=(8, 128), flip_x=True, clean_pins=True),
        # Olhos (Row 4)
        PieceSpec("eyes_neutral", eyes_rect, 2, "eyes", (582, 1094, 794, 1196), flip_x=True),
        PieceSpec("eyes_happy", eyes_rect, 2, "eyes", (842, 1094, 1058, 1196), flip_x=True),
        PieceSpec("eyes_wide", eyes_rect, 2, "eyes", (1116, 1094, 1308, 1204), flip_x=True),
        PieceSpec("eyes_wink", eyes_rect, 2, "eyes", (1370, 1094, 1582, 1196), flip_x=True),
        PieceSpec("eyes_blink", eyes_rect, 2, "eyes", (1900, 1096, 2112, 1190), flip_x=True, blink_skin_rgb=(188, 130, 84)),
        # Focinho / Visemas (Row 5)
        PieceSpec("mouth_closed", mouth_rect, 2, "mouth", (586, 1260, 752, 1440), flip_x=True),
        PieceSpec("mouth_small", mouth_rect, 2, "mouth", (1258, 1260, 1424, 1444), flip_x=True),
        PieceSpec("mouth_mid", mouth_rect, 2, "mouth", (806, 1260, 976, 1448), flip_x=True),
        PieceSpec("mouth_wide", mouth_rect, 2, "mouth", (1916, 1260, 2084, 1450), flip_x=True),
        PieceSpec("mouth_round", mouth_rect, 2, "mouth", (1484, 1260, 1638, 1448), flip_x=True),
    ]

    slots = [
        {"id": "tail", "order": 5, "attachments": {"default": {"mesh": "tail", "region": "chr_host_capivara_tail"}}},
        {"id": "arm_far", "order": 10, "attachments": {"default": {"mesh": "arm_far", "region": "chr_host_capivara_arm_far"}}},
        {"id": "leg_far", "order": 20, "attachments": {"default": {"mesh": "leg_far", "region": "chr_host_capivara_leg_far"}}},
        {"id": "leg_near", "order": 30, "attachments": {"default": {"mesh": "leg_near", "region": "chr_host_capivara_leg_near"}}},
        {"id": "torso", "order": 40, "attachments": {"default": {"mesh": "torso", "liteMesh": "torso_q", "region": "chr_host_capivara_torso"}}},
        {"id": "bandana", "order": 50, "attachments": {"default": {"mesh": "bandana", "region": "chr_host_capivara_bandana"}}},
        {
            "id": "accordion",
            "order": 60,
            "attachments": {
                "mid": {"mesh": "accordion", "region": "chr_host_capivara_accordion_mid"},
                "open": {"mesh": "accordion_open", "region": "chr_host_capivara_accordion_open"},
            },
        },
        {"id": "arm_near", "order": 70, "attachments": {"default": {"mesh": "arm_near", "region": "chr_host_capivara_arm_near"}}},
        {"id": "head", "order": 100, "attachments": {"neutral": {"mesh": "head", "region": "chr_host_capivara_head"}}},
        {
            "id": "mouth",
            "order": 102,
            "attachments": {
                "closed": {"mesh": "mouth", "region": "chr_host_capivara_mouth_closed"},
                "open_small": {"mesh": "mouth", "region": "chr_host_capivara_mouth_small"},
                "open_mid": {"mesh": "mouth", "region": "chr_host_capivara_mouth_mid"},
                "open_wide": {"mesh": "mouth", "region": "chr_host_capivara_mouth_wide"},
                "round_o": {"mesh": "mouth", "region": "chr_host_capivara_mouth_round"},
            },
        },
        {
            "id": "eyes",
            "order": 104,
            "attachments": {
                "neutral": {"mesh": "eyes", "region": "chr_host_capivara_eyes_neutral"},
                "happy": {"mesh": "eyes", "region": "chr_host_capivara_eyes_happy"},
                "wide": {"mesh": "eyes", "region": "chr_host_capivara_eyes_wide"},
                "wink": {"mesh": "eyes", "region": "chr_host_capivara_eyes_wink"},
            },
        },
        {"id": "eyelid", "order": 106, "attachments": {"closed": {"mesh": "eyes", "region": "chr_host_capivara_eyes_blink"}}},
        {"id": "hat", "order": 110, "attachments": {"default": {"mesh": "hat", "region": "chr_host_capivara_hat"}}},
    ]

    base_state = {
        "tail": "default", "arm_far": "default", "leg_far": "default", "leg_near": "default",
        "torso": "default", "bandana": "default", "accordion": "mid", "arm_near": "default",
        "head": "neutral", "mouth": "lip", "eyes": "neutral", "hat": "default",
    }
    states = {
        "Neutral": dict(base_state),
        "Speaking": {**base_state, "accordion": "open", "eyes": "happy"},
        "Encouraging": {**base_state, "accordion": "open", "eyes": "wink"},
        "Victory": {**base_state, "accordion": "open", "eyes": "happy", "mouth": "lip:open_wide"},
        "GentleDoubt": {**base_state, "eyes": "neutral"},
        "ComicStartle": {**base_state, "accordion": "open", "eyes": "wide", "mouth": "lip:round_o"},
    }
    poses = {
        "Speaking": {"accordion": -8.0, "arm_near": -12.0, "hat": 3.0},
        "Encouraging": {"accordion": -12.0, "arm_near": -16.0, "head": -4.0, "hat": -4.0},
        "Victory": {"accordion": -16.0, "arm_far": -18.0, "arm_near": -20.0, "hat": -7.0, "tail": 18.0},
        "GentleDoubt": {"head": 6.0, "hat": 4.0},
        "ComicStartle": {"accordion": -18.0, "arm_near": -24.0, "hat": -9.0, "tail": 22.0},
    }
    motion = {
        "breath": ["torso", "hat"],
        "breathLite": ["torso"],
        "breathScale": 2.0,
        "hopScale": 4.4,
        "chestLeanGain": 0.55,
        "headTiltGain": 0.75,
        "gesture": {"accordion": 9.0, "arm_near": 8.0, "hat": 3.5},
        "gestureFrequency": 6.8,
    }
    return {
        "id": "host_capivara",
        "source": "rig_mesh_dona_capivara_sanfona_ilha03_visemas_60hz__ff41fa6dcc7c5e42.jpeg",
        "bones": bones,
        "pieces": pieces,
        "slots": slots,
        "states": states,
        "poses": poses,
        "motion": motion,
        "hitSlots": ["torso", "head", "hat", "accordion", "leg_far", "leg_near"],
    }


def build_pipoca_spec() -> dict[str, Any]:
    """Ilha 4 — Pipoca (Boto Cor-de-Rosa) com chapéu de folha, nadadeiras e respingo (altura lógica ~166 u)."""
    bones = [
        {"id": "root", "parent": -1, "bind": [0.0, 0.0]},
        {"id": "torso", "parent": 0, "bind": [0.0, -64.0]},
        {"id": "head", "parent": 1, "bind": [6.0, -112.0]},
        {"id": "hat", "parent": 2, "bind": [-4.0, -148.0]},
        {"id": "flipper_far", "parent": 1, "bind": [22.0, -88.0]},
        {"id": "flipper_near", "parent": 1, "bind": [-18.0, -82.0]},
        {"id": "tail", "parent": 1, "bind": [-12.0, -34.0]},
        {"id": "splash", "parent": 0, "bind": [0.0, -10.0]},
    ]
    torso_rect = (-36.0, -118.0, 38.0, -28.0)
    dorsal_rect = (-48.0, -108.0, -12.0, -68.0)
    head_rect = (-32.0, -158.0, 56.0, -90.0)
    hat_rect = (-42.0, -166.0, 28.0, -128.0)
    eyes_rect = (5.0, -136.0, 25.0, -116.0)
    mouth_rect = (6.0, -133.0, 62.0, -89.0)
    flip_far_rect = (12.0, -98.0, 56.0, -56.0)
    flip_near_rect = (-46.0, -94.0, -2.0, -48.0)
    tail_rect = (-68.0, -54.0, 26.0, 4.0)
    splash_rect = (-56.0, -52.0, 62.0, 6.0)

    pieces = [
        PieceSpec("splash_idle", (-48.0, -36.0, 54.0, 6.0), 7, "splash_idle", (1882, 564, 2174, 740)),
        PieceSpec("splash_big", splash_rect, 7, "splash_big", (1604, 546, 1876, 740)),
        PieceSpec("dorsal", dorsal_rect, 1, "dorsal", (1500, 178, 1708, 366), flip_x=True, clean_pins=True),
        PieceSpec("tail", tail_rect, 6, "tail", (2030, 766, 2506, 1028), flip_x=True, clean_pins=True),
        PieceSpec("flipper_far", flip_far_rect, 4, "flipper_far", (1344, 540, 1554, 742), clean_pins=True),
        PieceSpec("torso", torso_rect, 1, "torso", (1806, 110, 2122, 468), flip_x=True, clean_pins=True, deform_grid=(2, 2), deform_parent_bone=0),
        PieceSpec("flipper_near", flip_near_rect, 5, "flipper_near", (582, 498, 796, 740), clean_pins=True),
        PieceSpec("head", head_rect, 2, "head", (1004, 110, 1418, 454), flip_x=True),
        PieceSpec("hat", hat_rect, 3, "hat", (580, 166, 964, 362)),
        # Olho único de perfil 3/4 (Row 4 — olho direito virado para +1)
        PieceSpec("eyes_neutral", eyes_rect, 2, "eyes", (582, 1094, 670, 1196), flip_x=True),
        PieceSpec("eyes_happy", eyes_rect, 2, "eyes", (854, 1094, 934, 1196), flip_x=True),
        PieceSpec("eyes_wide", eyes_rect, 2, "eyes", (1118, 1094, 1198, 1204), flip_x=True),
        PieceSpec("eyes_wink", eyes_rect, 2, "eyes", (1488, 1126, 1580, 1188), flip_x=True, blink_skin_rgb=(245, 178, 190), blink_single_eye=True),
        PieceSpec("eyes_blink", eyes_rect, 2, "eyes", (1894, 1104, 1986, 1192), flip_x=True, blink_skin_rgb=(245, 178, 190), blink_single_eye=True),
        # Bico / Visemas (Row 5)
        PieceSpec("mouth_closed", mouth_rect, 2, "mouth", (586, 1280, 822, 1424), flip_x=True),
        PieceSpec("mouth_small", mouth_rect, 2, "mouth", (1380, 1274, 1618, 1428), flip_x=True),
        PieceSpec("mouth_mid", mouth_rect, 2, "mouth", (850, 1272, 1088, 1448), flip_x=True),
        PieceSpec("mouth_wide", mouth_rect, 2, "mouth", (2090, 1260, 2328, 1452), flip_x=True),
        PieceSpec("mouth_round", mouth_rect, 2, "mouth", (1650, 1268, 1830, 1444), flip_x=True),
    ]

    slots = [
        {"id": "dorsal", "order": 10, "attachments": {"default": {"mesh": "dorsal", "region": "chr_host_pipoca_dorsal"}}},
        {"id": "tail", "order": 15, "attachments": {"default": {"mesh": "tail", "region": "chr_host_pipoca_tail"}}},
        {"id": "flipper_far", "order": 20, "attachments": {"default": {"mesh": "flipper_far", "region": "chr_host_pipoca_flipper_far"}}},
        {"id": "torso", "order": 40, "attachments": {"default": {"mesh": "torso", "liteMesh": "torso_q", "region": "chr_host_pipoca_torso"}}},
        {"id": "flipper_near", "order": 60, "attachments": {"default": {"mesh": "flipper_near", "region": "chr_host_pipoca_flipper_near"}}},
        {"id": "head", "order": 90, "attachments": {"neutral": {"mesh": "head", "region": "chr_host_pipoca_head"}}},
        {
            "id": "mouth",
            "order": 92,
            "attachments": {
                "closed": {"mesh": "mouth", "region": "chr_host_pipoca_mouth_closed"},
                "open_small": {"mesh": "mouth", "region": "chr_host_pipoca_mouth_small"},
                "open_mid": {"mesh": "mouth", "region": "chr_host_pipoca_mouth_mid"},
                "open_wide": {"mesh": "mouth", "region": "chr_host_pipoca_mouth_wide"},
                "round_o": {"mesh": "mouth", "region": "chr_host_pipoca_mouth_round"},
            },
        },
        {
            "id": "eyes",
            "order": 94,
            "attachments": {
                "neutral": {"mesh": "eyes", "region": "chr_host_pipoca_eyes_neutral"},
                "happy": {"mesh": "eyes", "region": "chr_host_pipoca_eyes_happy"},
                "wide": {"mesh": "eyes", "region": "chr_host_pipoca_eyes_wide"},
                "wink": {"mesh": "eyes", "region": "chr_host_pipoca_eyes_wink"},
            },
        },
        {"id": "eyelid", "order": 96, "attachments": {"closed": {"mesh": "eyes", "region": "chr_host_pipoca_eyes_blink"}}},
        {"id": "hat", "order": 100, "attachments": {"default": {"mesh": "hat", "region": "chr_host_pipoca_hat"}}},
        {
            "id": "splash",
            "order": 110,
            "attachments": {
                "idle": {"mesh": "splash_idle", "region": "chr_host_pipoca_splash_idle"},
                "big": {"mesh": "splash_big", "region": "chr_host_pipoca_splash_big"},
            },
        },
    ]

    base_state = {
        "dorsal": "default", "tail": "default", "flipper_far": "default", "torso": "default",
        "flipper_near": "default", "head": "neutral", "mouth": "lip", "eyes": "neutral",
        "hat": "default", "splash": "idle",
    }
    states = {
        "Neutral": dict(base_state),
        "Speaking": {**base_state, "eyes": "happy"},
        "Encouraging": {**base_state, "eyes": "wink", "splash": "big"},
        "Victory": {**base_state, "eyes": "happy", "splash": "big", "mouth": "lip:open_wide"},
        "GentleDoubt": {**base_state, "eyes": "neutral"},
        "ComicStartle": {**base_state, "eyes": "wide", "splash": "big", "mouth": "lip:round_o"},
    }
    poses = {
        "Speaking": {"flipper_far": -14.0, "flipper_near": 12.0, "tail": 8.0},
        "Encouraging": {"flipper_far": -24.0, "flipper_near": 18.0, "tail": 14.0, "hat": -5.0},
        "Victory": {"flipper_far": -36.0, "flipper_near": 30.0, "tail": 20.0, "head": -6.0, "hat": -8.0},
        "GentleDoubt": {"head": 7.0, "hat": 5.0},
        "ComicStartle": {"flipper_far": -30.0, "flipper_near": 28.0, "tail": -16.0, "hat": -10.0},
    }
    motion = {
        "breath": ["torso", "tail"],
        "breathLite": ["torso"],
        "breathScale": 2.4,
        "hopScale": 5.2,
        "chestLeanGain": 0.65,
        "headTiltGain": 0.8,
        "gesture": {"flipper_far": 12.0, "tail": 9.0, "hat": 4.0},
        "gestureFrequency": 6.4,
    }
    return {
        "id": "host_pipoca",
        "source": "rig_mesh_pipoca_boto_ilha04_visemas_60hz__9a62960b0e1bcfdd.jpeg",
        "bones": bones,
        "pieces": pieces,
        "slots": slots,
        "states": states,
        "poses": poses,
        "motion": motion,
        "hitSlots": ["torso", "head", "hat", "tail"],
    }


def build_saci_spec() -> dict[str, Any]:
    """Ilha 5 — Saci-Pererê com carapuça animada, short vermelho e perna única (sem cachimbo — adequado para 5–10 anos)."""
    bones = [
        {"id": "root", "parent": -1, "bind": [0.0, 0.0]},
        {"id": "torso", "parent": 0, "bind": [0.0, -76.0]},
        {"id": "head", "parent": 1, "bind": [0.0, -120.0]},
        {"id": "hat", "parent": 2, "bind": [0.0, -152.0]},
        {"id": "arm_far", "parent": 1, "bind": [20.0, -106.0]},
        {"id": "arm_near", "parent": 1, "bind": [-20.0, -106.0]},
        {"id": "leg", "parent": 0, "bind": [0.0, -48.0]},
    ]
    torso_rect = (-26.0, -120.0, 26.0, -64.0)
    shorts_rect = (-30.0, -78.0, 30.0, -34.0)
    leg_rect = (-22.0, -56.0, 28.0, 4.0)
    head_rect = (-36.0, -168.0, 38.0, -108.0)
    hat_rect = (-42.0, -182.0, 44.0, -144.0)
    eyes_rect = (-20.0, -144.0, 20.0, -128.0)
    mouth_rect = (-18.0, -131.0, 18.0, -110.0)
    arm_far_rect = (10.0, -124.0, 68.0, -86.0)
    arm_near_rect = (-62.0, -122.0, -10.0, -84.0)

    pieces = [
        PieceSpec("arm_far", arm_far_rect, 4, "arm_far", (826, 516, 1280, 728), clean_pins=True),
        PieceSpec("leg", leg_rect, 6, "leg", (1696, 760, 1918, 1032), clean_pins=True),
        PieceSpec("shorts", shorts_rect, 1, "shorts", (582, 786, 860, 1016)),
        PieceSpec("torso", torso_rect, 1, "torso", (1558, 110, 1800, 470), clean_pins=True, deform_grid=(2, 2), deform_parent_bone=0),
        PieceSpec("arm_near", arm_near_rect, 5, "arm_near", (1564, 524, 1986, 724), flip_x=True, clean_pins=True),
        PieceSpec("head", head_rect, 2, "head", (1108, 102, 1452, 470)),
        # Olhos (Row 4)
        PieceSpec("eyes_neutral", eyes_rect, 2, "eyes", (588, 1104, 792, 1200)),
        PieceSpec("eyes_happy", eyes_rect, 2, "eyes", (848, 1098, 1052, 1212)),
        PieceSpec("eyes_wide", eyes_rect, 2, "eyes", (1112, 1096, 1314, 1222)),
        PieceSpec("eyes_wink", eyes_rect, 2, "eyes", (1372, 1098, 1584, 1202)),
        PieceSpec("eyes_blink", eyes_rect, 2, "eyes", (1894, 1100, 2124, 1200), blink_skin_rgb=(152, 98, 66)),
        # Nariz + Bocas / Visemas (Row 5)
        PieceSpec("mouth_closed", mouth_rect, 2, "mouth", (580, 1296, 740, 1408)),
        PieceSpec("mouth_small", mouth_rect, 2, "mouth", (1250, 1272, 1398, 1422)),
        PieceSpec("mouth_mid", mouth_rect, 2, "mouth", (1016, 1274, 1190, 1430)),
        PieceSpec("mouth_wide", mouth_rect, 2, "mouth", (796, 1274, 968, 1432)),
        PieceSpec("mouth_round", mouth_rect, 2, "mouth", (1492, 1270, 1592, 1438)),
        PieceSpec("hat", hat_rect, 3, "hat", (580, 102, 1018, 406), rotate_deg=-8.0, fill_mode="stretch"),
    ]

    slots = [
        {"id": "arm_far", "order": 10, "attachments": {"default": {"mesh": "arm_far", "region": "chr_host_saci_arm_far"}}},
        {"id": "leg", "order": 20, "attachments": {"default": {"mesh": "leg", "region": "chr_host_saci_leg"}}},
        {"id": "torso", "order": 35, "attachments": {"default": {"mesh": "torso", "liteMesh": "torso_q", "region": "chr_host_saci_torso"}}},
        {"id": "shorts", "order": 40, "attachments": {"default": {"mesh": "shorts", "region": "chr_host_saci_shorts"}}},
        {"id": "arm_near", "order": 60, "attachments": {"default": {"mesh": "arm_near", "region": "chr_host_saci_arm_near"}}},
        {"id": "head", "order": 90, "attachments": {"neutral": {"mesh": "head", "region": "chr_host_saci_head"}}},
        {
            "id": "mouth",
            "order": 92,
            "attachments": {
                "closed": {"mesh": "mouth", "region": "chr_host_saci_mouth_closed"},
                "open_small": {"mesh": "mouth", "region": "chr_host_saci_mouth_small"},
                "open_mid": {"mesh": "mouth", "region": "chr_host_saci_mouth_mid"},
                "open_wide": {"mesh": "mouth", "region": "chr_host_saci_mouth_wide"},
                "round_o": {"mesh": "mouth", "region": "chr_host_saci_mouth_round"},
            },
        },
        {
            "id": "eyes",
            "order": 94,
            "attachments": {
                "neutral": {"mesh": "eyes", "region": "chr_host_saci_eyes_neutral"},
                "happy": {"mesh": "eyes", "region": "chr_host_saci_eyes_happy"},
                "wide": {"mesh": "eyes", "region": "chr_host_saci_eyes_wide"},
                "wink": {"mesh": "eyes", "region": "chr_host_saci_eyes_wink"},
            },
        },
        {"id": "eyelid", "order": 96, "attachments": {"closed": {"mesh": "eyes", "region": "chr_host_saci_eyes_blink"}}},
        {"id": "hat", "order": 100, "attachments": {"default": {"mesh": "hat", "region": "chr_host_saci_hat"}}},
    ]

    base_state = {
        "arm_far": "default", "leg": "default", "torso": "default", "shorts": "default",
        "arm_near": "default", "head": "neutral", "mouth": "lip", "eyes": "neutral", "hat": "default",
    }
    states = {
        "Neutral": dict(base_state),
        "Speaking": {**base_state, "eyes": "happy"},
        "Encouraging": {**base_state, "eyes": "wink"},
        "Victory": {**base_state, "eyes": "happy", "mouth": "lip:open_wide"},
        "GentleDoubt": {**base_state, "eyes": "neutral"},
        "ComicStartle": {**base_state, "eyes": "wide", "mouth": "lip:round_o"},
    }
    poses = {
        "Speaking": {"arm_far": -18.0, "hat": 4.0},
        "Encouraging": {"arm_far": -32.0, "arm_near": 12.0, "hat": -6.0},
        "Victory": {"arm_far": -46.0, "arm_near": 36.0, "hat": -10.0, "leg": -8.0},
        "GentleDoubt": {"head": 7.0, "hat": 6.0},
        "ComicStartle": {"arm_far": -36.0, "arm_near": 32.0, "hat": -14.0},
    }
    motion = {
        "breath": ["torso", "hat"],
        "breathLite": ["torso"],
        "breathScale": 2.4,
        "hopScale": 5.6,
        "chestLeanGain": 0.7,
        "headTiltGain": 0.85,
        "gesture": {"arm_far": 12.0, "hat": 5.0},
        "gestureFrequency": 7.2,
    }
    return {
        "id": "host_saci",
        "source": "rig_mesh_saci_carapuca_xpbd_ilha05_visemas_60hz__caa7d030f3b58b16.jpeg",
        "bones": bones,
        "pieces": pieces,
        "slots": slots,
        "states": states,
        "poses": poses,
        "motion": motion,
        "hitSlots": ["torso", "head", "hat", "shorts", "leg"],
    }


def build_boibumba_spec() -> dict[str, Any]:
    """Ilha 5 — Boi-Bumbá (Boi Estrela) com manta bordada, fitas coloridas e estrela na testa."""
    bones = [
        {"id": "root", "parent": -1, "bind": [0.0, 0.0]},
        {"id": "torso", "parent": 0, "bind": [0.0, -68.0]},
        {"id": "head", "parent": 1, "bind": [44.0, -102.0]},
        {"id": "ribbons", "parent": 2, "bind": [26.0, -134.0]},
        {"id": "leg_fl", "parent": 0, "bind": [28.0, -44.0]},
        {"id": "leg_fr", "parent": 0, "bind": [14.0, -44.0]},
        {"id": "leg_bl", "parent": 0, "bind": [-24.0, -44.0]},
        {"id": "leg_br", "parent": 0, "bind": [-38.0, -44.0]},
        {"id": "tail", "parent": 1, "bind": [-50.0, -76.0]},
    ]
    torso_rect = (-56.0, -108.0, 44.0, -34.0)
    blanket_rect = (-58.0, -112.0, 40.0, -36.0)
    head_rect = (10.0, -162.0, 96.0, -74.0)
    eyes_rect = (42.0, -121.0, 82.0, -101.0)
    mouth_rect = (50.0, -108.0, 90.0, -74.0)
    ribbons_rect = (-4.0, -148.0, 38.0, -96.0)
    leg_fl_rect = (12.0, -56.0, 44.0, 4.0)
    leg_fr_rect = (2.0, -56.0, 30.0, 4.0)
    leg_bl_rect = (-36.0, -58.0, -4.0, 4.0)
    leg_br_rect = (-52.0, -58.0, -22.0, 4.0)
    tail_rect = (-96.0, -86.0, -42.0, -38.0)

    pieces = [
        PieceSpec("tail", tail_rect, 8, "tail", (2090, 786, 2344, 1012), flip_x=True),
        PieceSpec("leg_br", leg_br_rect, 7, "leg_br", (1852, 770, 2000, 1050), flip_x=True, clean_pins=True),
        PieceSpec("leg_fr", leg_fr_rect, 5, "leg_fr", (878, 786, 984, 1046), flip_x=True, clean_pins=True),
        PieceSpec("torso", torso_rect, 1, "torso", (2040, 108, 2492, 444), flip_x=True, clean_pins=True, deform_grid=(2, 2), deform_parent_bone=0),
        PieceSpec("leg_bl", leg_bl_rect, 6, "leg_bl", (1600, 770, 1752, 1044), flip_x=True, clean_pins=True),
        PieceSpec("leg_fl", leg_fl_rect, 4, "leg_fl", (602, 792, 768, 1032), flip_x=True, clean_pins=True),
        PieceSpec("blanket", blanket_rect, 1, "blanket", (1506, 96, 2000, 476), flip_x=True, keep_holes=True),
        PieceSpec("ribbons", ribbons_rect, 3, "ribbons", (586, 486, 836, 762), flip_x=True, keep_holes=True),
        PieceSpec("head", head_rect, 2, "head", (1056, 94, 1476, 458), flip_x=True, keep_holes=True, clean_pins=True),
        # Olhos (Row 4)
        PieceSpec("eyes_neutral", eyes_rect, 2, "eyes", (576, 1094, 804, 1204), flip_x=True),
        PieceSpec("eyes_happy", eyes_rect, 2, "eyes", (836, 1094, 1066, 1212), flip_x=True),
        PieceSpec("eyes_wide", eyes_rect, 2, "eyes", (1098, 1094, 1328, 1222), flip_x=True),
        PieceSpec("eyes_wink", eyes_rect, 2, "eyes", (1360, 1094, 1590, 1204), flip_x=True),
        PieceSpec("eyes_blink", eyes_rect, 2, "eyes", (1894, 1106, 2116, 1204), flip_x=True, blink_skin_rgb=(54, 56, 66)),
        # Focinho / Visemas (Row 5)
        PieceSpec("mouth_closed", mouth_rect, 2, "mouth", (578, 1280, 758, 1428), flip_x=True),
        PieceSpec("mouth_small", mouth_rect, 2, "mouth", (1254, 1272, 1430, 1440), flip_x=True),
        PieceSpec("mouth_mid", mouth_rect, 2, "mouth", (802, 1272, 982, 1440), flip_x=True),
        PieceSpec("mouth_wide", mouth_rect, 2, "mouth", (1028, 1268, 1208, 1442), flip_x=True),
        PieceSpec("mouth_round", mouth_rect, 2, "mouth", (1476, 1262, 1652, 1440), flip_x=True),
    ]

    slots = [
        {"id": "tail", "order": 5, "attachments": {"default": {"mesh": "tail", "region": "chr_host_boibumba_tail"}}},
        {"id": "leg_br", "order": 10, "attachments": {"default": {"mesh": "leg_br", "region": "chr_host_boibumba_leg_br"}}},
        {"id": "leg_fr", "order": 15, "attachments": {"default": {"mesh": "leg_fr", "region": "chr_host_boibumba_leg_fr"}}},
        {"id": "torso", "order": 30, "attachments": {"default": {"mesh": "torso", "liteMesh": "torso_q", "region": "chr_host_boibumba_torso"}}},
        {"id": "leg_bl", "order": 35, "attachments": {"default": {"mesh": "leg_bl", "region": "chr_host_boibumba_leg_bl"}}},
        {"id": "leg_fl", "order": 40, "attachments": {"default": {"mesh": "leg_fl", "region": "chr_host_boibumba_leg_fl"}}},
        {"id": "blanket", "order": 50, "attachments": {"default": {"mesh": "blanket", "region": "chr_host_boibumba_blanket"}}},
        {"id": "ribbons", "order": 75, "attachments": {"default": {"mesh": "ribbons", "region": "chr_host_boibumba_ribbons"}}},
        {"id": "head", "order": 90, "attachments": {"neutral": {"mesh": "head", "region": "chr_host_boibumba_head"}}},
        {
            "id": "mouth",
            "order": 92,
            "attachments": {
                "closed": {"mesh": "mouth", "region": "chr_host_boibumba_mouth_closed"},
                "open_small": {"mesh": "mouth", "region": "chr_host_boibumba_mouth_small"},
                "open_mid": {"mesh": "mouth", "region": "chr_host_boibumba_mouth_mid"},
                "open_wide": {"mesh": "mouth", "region": "chr_host_boibumba_mouth_wide"},
                "round_o": {"mesh": "mouth", "region": "chr_host_boibumba_mouth_round"},
            },
        },
        {
            "id": "eyes",
            "order": 94,
            "attachments": {
                "neutral": {"mesh": "eyes", "region": "chr_host_boibumba_eyes_neutral"},
                "happy": {"mesh": "eyes", "region": "chr_host_boibumba_eyes_happy"},
                "wide": {"mesh": "eyes", "region": "chr_host_boibumba_eyes_wide"},
                "wink": {"mesh": "eyes", "region": "chr_host_boibumba_eyes_wink"},
            },
        },
        {"id": "eyelid", "order": 96, "attachments": {"closed": {"mesh": "eyes", "region": "chr_host_boibumba_eyes_blink"}}},
    ]

    base_state = {
        "tail": "default", "leg_br": "default", "leg_fr": "default", "torso": "default",
        "leg_bl": "default", "leg_fl": "default", "blanket": "default", "ribbons": "default",
        "head": "neutral", "mouth": "lip", "eyes": "neutral",
    }
    states = {
        "Neutral": dict(base_state),
        "Speaking": {**base_state, "eyes": "happy"},
        "Encouraging": {**base_state, "eyes": "wink"},
        "Victory": {**base_state, "eyes": "happy", "mouth": "lip:open_wide"},
        "GentleDoubt": {**base_state, "eyes": "neutral"},
        "ComicStartle": {**base_state, "eyes": "wide", "mouth": "lip:round_o"},
    }
    poses = {
        "Speaking": {"head": -4.0, "ribbons": 8.0, "tail": 12.0},
        "Encouraging": {"head": -7.0, "ribbons": 14.0, "leg_fl": -14.0, "tail": 18.0},
        "Victory": {"head": -10.0, "ribbons": 22.0, "leg_fl": -22.0, "leg_bl": 14.0, "tail": 24.0},
        "GentleDoubt": {"head": 6.0, "ribbons": -6.0},
        "ComicStartle": {"head": -12.0, "ribbons": 26.0, "leg_fl": -24.0, "tail": 28.0},
    }
    motion = {
        "breath": ["torso", "ribbons"],
        "breathLite": ["torso"],
        "breathScale": 2.2,
        "hopScale": 4.8,
        "chestLeanGain": 0.55,
        "headTiltGain": 0.75,
        "gesture": {"ribbons": 14.0, "tail": 16.0, "head": 4.0},
        "gestureFrequency": 6.6,
    }
    return {
        "id": "host_boibumba",
        "source": "rig_mesh_boi_bumba_fitas_xpbd_ilha05_visemas_60hz__de669daf8a83d057.jpeg",
        "bones": bones,
        "pieces": pieces,
        "slots": slots,
        "states": states,
        "poses": poses,
        "motion": motion,
        "hitSlots": ["torso", "head", "blanket", "leg_fl", "leg_bl"],
    }


ALL_HOST_SPECS = [
    build_caju_spec,
    build_capivara_spec,
    build_pipoca_spec,
    build_saci_spec,
    build_boibumba_spec,
]


# ─────────────────────────── Geração, Empacotamento e Preview ───────────────────────────


def build_host(spec: dict[str, Any]) -> tuple[dict[str, Any], dict[str, np.ndarray]]:
    host_id: str = spec["id"]
    atlas_context = f"{host_id}_rig"
    source_path = INBOX_DIR / spec["source"]
    sheet, source_sha = decode_sheet_rgb(source_path)
    bg_rgb = estimate_bg_rgb(sheet)

    art_dir = REPO_ROOT / "assets" / "art" / "characters" / host_id / "rig"
    export_2x_dir = REPO_ROOT / "art" / f"export_{atlas_context}" / "2x"
    job_path = REPO_ROOT / "art" / "jobs" / f"{atlas_context}.job.json"

    ensure_safe_dir(art_dir, REPO_ROOT)
    ensure_safe_dir(export_2x_dir, REPO_ROOT)

    piece_images: dict[str, np.ndarray] = {}
    drawings: list[dict[str, Any]] = []
    meshes: list[dict[str, Any]] = []
    emitted_mesh_ids: set[str] = set()
    master_records: list[dict[str, Any]] = []

    for p in spec["pieces"]:
        region_id = f"chr_{host_id}_{p.region_suffix}"
        x1, y1, x2, y2 = p.rect
        logical_w = max(8, int(round(x2 - x1)))
        logical_h = max(8, int(round(y2 - y1)))
        # Alinha para múltiplos de 2 para evitar drift de UV na mestra 2x
        logical_w = logical_w + (logical_w % 2)
        logical_h = logical_h + (logical_h % 2)
        master_w = logical_w * MASTER_SCALE
        master_h = logical_h * MASTER_SCALE

        cut = extract_cutout(
            sheet,
            bg_rgb,
            p.source_box,
            keep_internal_holes=p.keep_holes,
            flip_x=p.flip_x,
            rotate_deg=p.rotate_deg,
            clean_joint_pins=p.clean_pins,
        )
        if p.extra_box is not None:
            extra = extract_cutout(
                sheet,
                bg_rgb,
                p.extra_box,
                keep_internal_holes=p.keep_holes,
                flip_x=p.flip_x,
                clean_joint_pins=p.clean_pins,
            )
            ox = -p.extra_offset_px[0] if p.flip_x else p.extra_offset_px[0]
            cut = compose_limb(cut, extra, (ox, p.extra_offset_px[1]))

        fitted = fit_into_box_rgba(cut, master_w, master_h, fill_mode=p.fill_mode)
        if p.blink_skin_rgb is not None:
            if p.blink_single_eye:
                fitted = make_single_eye_blink_patch(fitted, p.blink_skin_rgb)
            else:
                fitted = make_opaque_blink_patch(fitted, p.blink_skin_rgb)

        master_file = art_dir / f"{region_id}.png"
        export_file = export_2x_dir / f"{region_id}@2x.png"
        sha = save_png_atomic(master_file, fitted)
        save_png_atomic(export_file, fitted)
        piece_images[region_id] = fitted

        drawings.append(
            {
                "id": region_id,
                "width": logical_w,
                "height": logical_h,
                "pivot_x": round(logical_w / 2.0, 2),
                "pivot_y": round(logical_h / 2.0, 2),
                "sockets": [],
                "rects": [],
            }
        )
        master_records.append(
            {
                "regionId": region_id,
                "masterPath": master_file.relative_to(REPO_ROOT).as_posix(),
                "logicalSize": [logical_w, logical_h],
                "masterSize": [master_w, master_h],
                "sha256": sha,
            }
        )

        mesh_key = p.mesh_id or p.region_suffix
        if mesh_key not in emitted_mesh_ids:
            emitted_mesh_ids.add(mesh_key)
            if p.deform_grid is not None and p.deform_parent_bone is not None:
                cols, rows = p.deform_grid
                meshes.append(grid_mesh_json(mesh_key, region_id, p.rect, p.bone_idx, p.deform_parent_bone, cols, rows))
                meshes.append(quad_mesh_json(f"{mesh_key}_q", region_id, p.rect, p.bone_idx))
            else:
                meshes.append(quad_mesh_json(mesh_key, region_id, p.rect, p.bone_idx))

    total_verts = sum(len(m["vertices"]) // 2 for m in meshes)
    if total_verts > MAX_RIG_VERTICES:
        raise HostRigError(f"Rig '{host_id}' excedeu orçamento ISO de vértices: {total_verts} > {MAX_RIG_VERTICES}.")

    clips = [
        {"id": "idle", "expression": "Neutral", "loop": True},
        {"id": "greet", "expression": "Encouraging", "trigger": "manual", "durationSeconds": 2.2},
        {"id": "speak", "expression": "Speaking", "trigger": "manual", "whileSpeaking": True, "maxSeconds": 8.0},
        {"id": "react", "expression": "ComicStartle", "trigger": "tap", "durationSeconds": 1.3},
        {"id": "celebrate", "expression": "Victory", "trigger": "manual", "durationSeconds": 1.8},
    ]

    lip_sync = {
        "slot": "mouth",
        "levels": [
            {"attachment": "closed"},
            {"attachment": "open_small", "open": 0.14, "close": 0.08},
            {"attachment": "open_mid", "open": 0.34, "close": 0.24},
            {"attachment": "open_wide", "open": 0.56, "close": 0.44},
            {"attachment": "round_o", "open": 0.80, "close": 0.68},
        ],
    }

    rig_doc = {
        "schemaVersion": 1,
        "rigId": host_id,
        "driver": "poses",
        "atlasContext": atlas_context,
        "boneCount": len(spec["bones"]),
        "bones": spec["bones"],
        "roles": {"root": "root", "chest": "torso", "head": "head"},
        "motion": spec["motion"],
        "lipSync": lip_sync,
        "blink": {"slot": "eyelid", "attachment": "closed", "whenHead": ["neutral"]},
        "poses": spec["poses"],
        "hitSlots": spec["hitSlots"],
        "tierVertexBudget": TIER_VERTEX_BUDGET,
        "slots": spec["slots"],
        "states": spec["states"],
        "clips": clips,
        "meshes": meshes,
    }

    rig_path = art_dir / f"{host_id}.rig.json"
    rig_json_text = json.dumps(rig_doc, indent=2, ensure_ascii=False) + "\n"
    atomic_write_text(rig_path, rig_json_text)
    rig_sha = sha256_bytes(rig_json_text.encode("utf-8"))

    job_doc = {
        "schema_version": 1,
        "context": atlas_context,
        "variants": [],
        "drawings": drawings,
        "clips": [],
    }
    atomic_write_text(job_path, json.dumps(job_doc, indent=2, ensure_ascii=False) + "\n")

    prov = {
        "hostId": host_id,
        "atlasContext": atlas_context,
        "sourceRelPath": source_path.relative_to(REPO_ROOT).as_posix(),
        "sourceSha256": source_sha,
        "rigPath": rig_path.relative_to(REPO_ROOT).as_posix(),
        "rigSha256": rig_sha,
        "jobPath": job_path.relative_to(REPO_ROOT).as_posix(),
        "boneCount": len(spec["bones"]),
        "totalVertices": total_verts,
        "regionCount": len(drawings),
        "masters": master_records,
    }
    return prov, piece_images


def render_host_preview(spec: dict[str, Any], piece_images: dict[str, np.ndarray], state_name: str, *, blink: bool = False) -> np.ndarray:
    """Renderiza a montagem estática em 2x no estado pedido para inspeção visual de alinhamento."""
    canvas_w, canvas_h = 460, 440
    origin_x, origin_y = 220, 408
    canvas = np.zeros((canvas_h, canvas_w, 4), dtype=np.uint8)
    # Fundo creme suave de inspeção
    canvas[:, :, :3] = (244, 240, 232)
    canvas[:, :, 3] = 255

    piece_rects = {f"chr_{spec['id']}_{p.region_suffix}": p.rect for p in spec["pieces"]}
    state = spec["states"][state_name]
    ordered_slots = sorted(spec["slots"], key=lambda s: s["order"])

    for slot in ordered_slots:
        sid = slot["id"]
        if sid == "eyelid":
            if not blink:
                continue
            att_key = "closed"
        else:
            att_key = state.get(sid)
            if not att_key:
                continue
            if att_key == "lip":
                att_key = "closed" if state_name == "Neutral" else "open_mid"
            elif att_key.startswith("lip:"):
                att_key = att_key[4:]

        att = slot["attachments"][att_key]
        reg = att["region"]
        img = piece_images[reg]
        x1, y1, x2, y2 = piece_rects[reg]
        ox = int(round(origin_x + x1 * MASTER_SCALE))
        oy = int(round(origin_y + y1 * MASTER_SCALE))
        canvas = compose_rgba_over(canvas, img, ox, oy)

    return canvas


def pack_host_atlas(host_id: str) -> int:
    atlas_context = f"{host_id}_rig"
    job_path = REPO_ROOT / "art" / "jobs" / f"{atlas_context}.job.json"
    export_dir = REPO_ROOT / "art" / f"export_{atlas_context}"
    cmd = [
        "dotnet",
        str(ATLAS_PACKER_DLL),
        "pack",
        "--job",
        str(job_path),
        "--exports",
        str(export_dir),
        "--out",
        str(ATLAS_OUT_DIR),
        "--scales",
        "0.5,1,1.5,2",
        "--single-master-scale",
        "2",
    ]
    # NUNCA passar --palette em rigs!
    res = subprocess.run(cmd, cwd=str(REPO_ROOT), capture_output=True, text=True)
    if res.returncode != 0:
        raise HostRigError(f"AtlasPacker pack falhou para {atlas_context}:\n{res.stdout}\n{res.stderr}")

    atlas_json = ATLAS_OUT_DIR / f"{atlas_context}.atlas.json"
    val = subprocess.run(
        ["dotnet", str(ATLAS_PACKER_DLL), "validate", "--atlas", str(atlas_json), "--deep"],
        cwd=str(REPO_ROOT),
        capture_output=True,
        text=True,
    )
    if val.returncode != 0:
        raise HostRigError(f"AtlasPacker validate --deep falhou para {atlas_context}:\n{val.stdout}\n{val.stderr}")

    png_path = ATLAS_OUT_DIR / f"{atlas_context}@2x_0.png"
    return png_path.stat().st_size if png_path.exists() else 0


def main() -> int:
    parser = argparse.ArgumentParser(description="Constrói e empacota os rigs dos anfitriões das Ilhas 2–5.")
    parser.add_argument("--pack", action="store_true", help="Empacota em mestra única 2x truecolor e valida --deep.")
    parser.add_argument("--contact-sheet", action="store_true", help="Gera prancha de contato visual em art/relatorios/capturas_alpha4/.")
    args = parser.parse_args()

    records: list[dict[str, Any]] = []
    preview_rows: list[np.ndarray] = []
    total_atlas_bytes = 0

    for factory in ALL_HOST_SPECS:
        spec = factory()
        prov, piece_images = build_host(spec)
        if args.pack:
            size_b = pack_host_atlas(spec["id"])
            prov["packedAtlasBytes"] = size_b
            total_atlas_bytes += size_b
            print(
                f"[OK] {spec['id']}: {prov['regionCount']} peças, {prov['boneCount']} ossos, "
                f"{prov['totalVertices']} vértices, atlas={size_b / 1024:.1f} KB"
            )
        else:
            print(
                f"[OK] {spec['id']}: {prov['regionCount']} peças, {prov['boneCount']} ossos, "
                f"{prov['totalVertices']} vértices"
            )
        records.append(prov)

        if args.contact_sheet:
            p_idle = render_host_preview(spec, piece_images, "Neutral", blink=False)
            p_blink = render_host_preview(spec, piece_images, "Neutral", blink=True)
            p_speak = render_host_preview(spec, piece_images, "Speaking", blink=False)
            p_react = render_host_preview(spec, piece_images, "ComicStartle", blink=False)
            row = np.concatenate([p_idle, p_blink, p_speak, p_react], axis=1)
            pil = Image.fromarray(row, mode="RGBA")
            drw = ImageDraw.Draw(pil)
            labels = [f"{spec['id']} — Neutral", "Blink", "Speaking", "React/Startle"]
            for i, txt in enumerate(labels):
                drw.rectangle([i * 460 + 8, 8, i * 460 + 230, 34], fill=(43, 43, 43, 220))
                drw.text((i * 460 + 16, 14), txt, fill=(251, 245, 230, 255))
            preview_rows.append(np.asarray(pil, dtype=np.uint8))

    manifest = {
        "schemaVersion": 1,
        "stage": "v0.4.0-alpha.4",
        "scope": "lote7_island_hosts_2_to_5",
        "paletteAllowed": False,
        "singleMasterScale": 2,
        "hosts": records,
    }
    atomic_write_text(PROVENANCE_PATH, json.dumps(manifest, indent=2, ensure_ascii=False) + "\n")

    if args.contact_sheet and preview_rows:
        sheet_img = np.concatenate(preview_rows, axis=0)
        save_png_atomic(CONTACT_SHEET_PATH, sheet_img)
        print(f"[CONTATO] Prancha de inspeção salva em {CONTACT_SHEET_PATH.relative_to(REPO_ROOT).as_posix()}")

    if args.pack:
        print(f"[TOTAL] 5 rigs truecolor @2x empacotados e validados --deep: {total_atlas_bytes / (1024 * 1024):.2f} MB")

    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except HostRigError as exc:
        print(f"[ERRO] {exc}", file=sys.stderr)
        sys.exit(2)
