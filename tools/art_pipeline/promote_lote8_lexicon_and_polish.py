#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Lote 8 Pré-v1.0 (v0.4.0-alpha.5): Pictogramas Ilustrados do Léxico (`lexicon_icons`) e
Fechamento 100% Pintado dos Minijogos + Acabamento Toon 2D (`mg_polish`).

Lê exclusivamente fontes pré-v1.0 confinadas ao repositório (CWE-22), com bloqueio de symlinks/ReparsePoints
nos segmentos não resolvidos (CWE-59), tetos de bytes e pixels antes da decodificação (CWE-400),
bloqueio explícito contra ativos reservados pós-v1.0 (Chefes Ilhas 1–6 e Phase Building) e gravação atômica
via tempfile + os.fsync + os.replace.

Gera:
    assets/art/lexicon/word_cards/lex_word_<chave>.png   30 pictogramas ilustrados do léxico
    assets/art/lexicon/word_cards/lex_cat_<cat>.png       6 medalhões de categoria dos 42 cartões educativos
    assets/art/minigames/mg02/mg_02_tree_canopy.png       copa pintada do cajueiro (PomarMiniGame)
    assets/art/minigames/mg02/mg_02_tree_trunk.png        tronco tropical pintado (PomarMiniGame)
    assets/art/minigames/mg04/mg_04_pond_basin.png        lagoa pintada em aquarela/cáusticas (RimasMiniGame)
    assets/art/minigames/mg04/mg_04_scenery_log.png       tronco musgoso da lagoa (RimasMiniGame)
    assets/art/minigames/mg04/mg_04_scenery_rope_posts.png mourões com corda da lagoa (RimasMiniGame)
    assets/art/minigames/mg11/mg_11_frog_idle.png         sapinho pintado na margem (PonteSilabasMiniGame)
    assets/art/minigames/mg11/mg_11_frog_jump.png         sapinho pintado saltando (PonteSilabasMiniGame)
    assets/art/minigames/mg11/mg_11_rope_hanger.png       corda trançada vertical XPBD (PonteSilabasMiniGame)
    assets/art/vfx/vfx_toon_paper_grain.png               textura sutil de papel pergaminho (TA-05)
    assets/art/vfx/vfx_toon_vignette.png                  vinheta suave de palco fora da Zona A (TA-05)
    art/export_{lexicon_icons,mg_polish}/2x/<id>@2x.png
    art/jobs/{lexicon_icons,mg_polish}.job.json
    art/manifest/lote8_lexicon_polish_provenance.json

Uso:
    python -B tools/art_pipeline/promote_lote8_lexicon_and_polish.py --pack --contact-sheets
"""
from __future__ import annotations

import argparse
import hashlib
import io
import json
import math
import os
import stat
import subprocess
import sys
import tempfile
from pathlib import Path
from typing import Any

MAX_SOURCE_BYTES = 48 * 1024 * 1024
MAX_OUTPUT_BYTES = 32 * 1024 * 1024
MAX_SOURCE_PIXELS = 25_000_000
os.environ.setdefault("OPENCV_IO_MAX_IMAGE_PIXELS", str(MAX_SOURCE_PIXELS))

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy import ndimage as ndi

Image.MAX_IMAGE_PIXELS = MAX_SOURCE_PIXELS
cv2.setNumThreads(1)
if hasattr(cv2, "ocl"):
    cv2.ocl.setUseOpenCL(False)

REPO_ROOT = Path(__file__).resolve().parents[2]
ATLAS_OUT_DIR = REPO_ROOT / "src" / "AlphaKids.Game" / "Assets" / "Toon" / "atlas"
ATLAS_PACKER_DLL = (
    REPO_ROOT / "tools" / "AlphaKids.AtlasPacker" / "bin" / "Release" / "net9.0" / "AlphaKids.AtlasPacker.dll"
)

# Guarda estrita pós-v1.0: nunca pode ser lida, promovida ou referenciada nesta etapa
FORBIDDEN_FRAGMENTS = (
    "07_chefes_de_ilha_rigs_veiculos_vfx",
    "02_chefes_ilhas_04_a_06_pos_v1_jogos_eletronicos",
    "06_phase_building_ilha01_praia",
)

LOTE6_VFX = "assets/art/_inbox_raw/lote6_acervo_minijogos_vfx_rigs/04_vfx_shaders_atmosfera"
LOTE7_XPBD = "assets/art/_inbox_raw/lote7_acervo_toons_fases_chefes_rigs_ui/04_fisica_xpbd_correntes_cordas_vegetacao"
LOTE7_SHD = "assets/art/_inbox_raw/lote7_acervo_toons_fases_chefes_rigs_ui/05_vfx_flipbooks_smears_e_mascaras_shader"
LOTE7_FLORESTA = "assets/art/_inbox_raw/lote7_acervo_toons_fases_chefes_rigs_ui/01_camadas_parallax_hd_6_biomas/ilha_02_floresta"


class PipelineError(RuntimeError):
    """Falha determinística de segurança ou processamento no Lote 8."""


# ─────────────────────────── Disco seguro (CWE-22 / CWE-59 / CWE-400) ───────────────────────────


def _is_reparse_or_link(path: Path) -> bool:
    info = os.lstat(path)
    reparse = getattr(info, "st_file_attributes", 0) & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0x400)
    return stat.S_ISLNK(info.st_mode) or bool(reparse)


def _check_forbidden(rel: str) -> None:
    low = rel.replace("\\", "/").lower()
    for frag in FORBIDDEN_FRAGMENTS:
        if frag in low:
            raise PipelineError(f"acesso negado a ativo reservado pós-v1.0: {rel}")


def safe_path(rel: str) -> Path:
    _check_forbidden(rel)
    relativo = Path(rel)
    if not relativo.parts or relativo.is_absolute() or relativo.drive or any(p in ("..", "") for p in relativo.parts):
        raise PipelineError(f"caminho recusado (CWE-22): {rel}")
    atual = REPO_ROOT
    for parte in relativo.parts:
        atual = atual / parte
        if os.path.lexists(atual) and _is_reparse_or_link(atual):
            raise PipelineError(f"link simbólico ou junção recusado (CWE-59): {rel}")
    resolved = (REPO_ROOT / relativo).resolve()
    if not resolved.is_relative_to(REPO_ROOT.resolve()):
        raise PipelineError(f"caminho escapou da raiz (CWE-22): {rel}")
    _check_forbidden(resolved.as_posix())
    return REPO_ROOT / relativo


def read_bounded(rel: str, limit: int = MAX_SOURCE_BYTES) -> bytes:
    path = safe_path(rel)
    if not path.is_file():
        raise PipelineError(f"arquivo ausente: {rel}")
    with path.open("rb") as fh:
        data = fh.read(limit + 1)
    if len(data) > limit:
        raise PipelineError(f"arquivo excede limite de {limit} bytes (CWE-400): {rel}")
    return data


def write_atomic(rel: str, data: bytes) -> None:
    if len(data) > MAX_OUTPUT_BYTES:
        raise PipelineError(f"saída excede teto de {MAX_OUTPUT_BYTES} bytes (CWE-400): {rel}")
    path = safe_path(rel)
    if os.path.lexists(path):
        if _is_reparse_or_link(path):
            raise PipelineError(f"link simbólico ou junção recusado na escrita (CWE-59): {rel}")
        st = os.lstat(path)
        if stat.S_ISREG(st.st_mode) and st.st_size == len(data) and path.read_bytes() == data:
            return
    path.parent.mkdir(parents=True, exist_ok=True)
    path = safe_path(rel)
    fd, tmp_name = tempfile.mkstemp(prefix=".tmp_", suffix=".part", dir=str(path.parent))
    try:
        with os.fdopen(fd, "wb") as fh:
            fh.write(data)
            fh.flush()
            os.fsync(fh.fileno())
        os.replace(tmp_name, path)
    except Exception:
        if os.path.exists(tmp_name):
            os.unlink(tmp_name)
        raise


def sha256_hex(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def png_bytes(rgba: np.ndarray) -> bytes:
    buf = io.BytesIO()
    Image.fromarray(rgba, "RGBA").save(buf, "PNG", optimize=False, compress_level=9)
    return buf.getvalue()


class SourceCache:
    """Cache de leitura confinada com verificação pré-decodificação de pixels (CWE-400)."""

    def __init__(self) -> None:
        self.digests: dict[str, str] = {}
        self._images: dict[str, np.ndarray] = {}

    def open_rgba(self, rel: str) -> np.ndarray:
        if rel in self._images:
            return self._images[rel]
        raw = read_bounded(rel)
        self.digests[rel] = sha256_hex(raw)
        try:
            with Image.open(io.BytesIO(raw)) as probe:
                w, h = probe.size
                if w <= 0 or h <= 0 or w * h > MAX_SOURCE_PIXELS:
                    raise PipelineError(f"CWE-400: dimensões excedem teto ({w}x{h}): {rel}")
                arr = np.array(probe.convert("RGBA"), dtype=np.uint8, copy=True)
        except PipelineError:
            raise
        except Exception as exc:
            raise PipelineError(f"falha ao decodificar imagem '{rel}': {exc}") from exc
        self._images[rel] = arr
        return arr


# ─────────────────────────── Utilitários de Imagem / PMA / Recorte ───────────────────────────


def resize_pma(rgba: np.ndarray, width: int, height: int) -> np.ndarray:
    """Redimensionamento Lanczos em alfa pré-multiplicado (evita halos escuros nas bordas)."""
    src = rgba.astype(np.float32)
    a = src[..., 3:4] / 255.0
    pma = np.concatenate([src[..., :3] * a, src[..., 3:4]], axis=-1)
    resized = cv2.resize(pma, (width, height), interpolation=cv2.INTER_LANCZOS4)
    out_a = np.clip(resized[..., 3:4], 0.0, 255.0)
    rgb = np.zeros_like(resized[..., :3])
    mask = out_a[..., 0] > 0.5
    rgb[mask] = np.clip(resized[..., :3][mask] * (255.0 / out_a[mask]), 0.0, 255.0)
    out = np.concatenate([rgb, out_a], axis=-1)
    return np.round(out).astype(np.uint8)


def trim_alpha(rgba: np.ndarray, thresh: int = 10, pad: int = 2) -> np.ndarray:
    ys, xs = np.where(rgba[..., 3] > thresh)
    if len(xs) == 0:
        return rgba
    x0 = max(0, int(xs.min()) - pad)
    y0 = max(0, int(ys.min()) - pad)
    x1 = min(rgba.shape[1], int(xs.max()) + pad + 1)
    y1 = min(rgba.shape[0], int(ys.max()) + pad + 1)
    return rgba[y0:y1, x0:x1].copy()


def fit_square_rgba(rgba: np.ndarray, size: int, margin: int = 8) -> np.ndarray:
    trimmed = trim_alpha(rgba, thresh=10, pad=1)
    h, w = trimmed.shape[:2]
    avail = max(4, size - 2 * margin)
    scale = min(avail / max(1, w), avail / max(1, h))
    nw = max(2, int(round(w * scale)))
    nh = max(2, int(round(h * scale)))
    scaled = resize_pma(trimmed, nw, nh)
    canvas = np.zeros((size, size, 4), dtype=np.uint8)
    ox = (size - nw) // 2
    oy = (size - nh) // 2
    canvas[oy:oy + nh, ox:ox + nw] = scaled
    return canvas


def fit_box_rgba(rgba: np.ndarray, target_w: int, target_h: int, margin: int = 4, bottom_align: bool = False) -> np.ndarray:
    trimmed = trim_alpha(rgba, thresh=10, pad=1)
    h, w = trimmed.shape[:2]
    aw = max(4, target_w - 2 * margin)
    ah = max(4, target_h - 2 * margin)
    scale = min(aw / max(1, w), ah / max(1, h))
    nw = max(2, int(round(w * scale)))
    nh = max(2, int(round(h * scale)))
    scaled = resize_pma(trimmed, nw, nh)
    canvas = np.zeros((target_h, target_w, 4), dtype=np.uint8)
    ox = (target_w - nw) // 2
    oy = (target_h - margin - nh) if bottom_align else (target_h - nh) // 2
    oy = max(0, min(target_h - nh, oy))
    canvas[oy:oy + nh, ox:ox + nw] = scaled
    return canvas


def extract_on_light_bg(patch: np.ndarray, tol: float = 34.0, feather: float = 10.0) -> np.ndarray:
    """Remove fundo creme/branco por flood-fill a partir das 4 bordas preservando brancos internos."""
    out = patch.copy()
    rgb = out[..., :3].astype(np.float32)
    h, w = rgb.shape[:2]
    border = np.concatenate([rgb[0, :], rgb[-1, :], rgb[:, 0], rgb[:, -1]], axis=0)
    bg = np.median(border, axis=0)
    dist = np.sqrt(np.sum((rgb - bg) ** 2, axis=-1))
    seed_mask = dist < tol
    # Flood-fill a partir das bordas da região
    labeled, _ = ndi.label(seed_mask)
    edge_labels = set(np.unique(np.concatenate([
        labeled[0, :], labeled[-1, :], labeled[:, 0], labeled[:, -1],
    ])))
    edge_labels.discard(0)
    bg_mask = np.isin(labeled, list(edge_labels))
    # Suaviza a transição de 1-2 px na fronteira
    dilated = ndi.binary_dilation(bg_mask, iterations=1)
    rim = dilated & (~bg_mask)
    alpha = out[..., 3].astype(np.float32)
    alpha[bg_mask] = 0.0
    if np.any(rim):
        rim_factor = np.clip((dist[rim] - (tol - feather)) / max(1.0, feather * 1.6), 0.0, 1.0)
        alpha[rim] = np.minimum(alpha[rim], rim_factor * 255.0)
    out[..., 3] = np.clip(np.round(alpha), 0, 255).astype(np.uint8)
    return out


def extract_on_dark_bg(patch: np.ndarray, bg_rgb: tuple[float, float, float] | None = None, tol: float = 38.0) -> np.ndarray:
    """Remove fundo escuro (ex.: pranchas XPBD) por flood-fill a partir das bordas."""
    out = patch.copy()
    rgb = out[..., :3].astype(np.float32)
    if bg_rgb is None:
        border = np.concatenate([rgb[0, :], rgb[-1, :], rgb[:, 0], rgb[:, -1]], axis=0)
        bg = np.median(border, axis=0)
    else:
        bg = np.array(bg_rgb, dtype=np.float32)
    dist = np.sqrt(np.sum((rgb - bg) ** 2, axis=-1))
    seed_mask = dist < tol
    labeled, _ = ndi.label(seed_mask)
    edge_labels = set(np.unique(np.concatenate([
        labeled[0, :], labeled[-1, :], labeled[:, 0], labeled[:, -1],
    ])))
    edge_labels.discard(0)
    bg_mask = np.isin(labeled, list(edge_labels))
    dilated = ndi.binary_dilation(bg_mask, iterations=1)
    rim = dilated & (~bg_mask)
    alpha = out[..., 3].astype(np.float32)
    alpha[bg_mask] = 0.0
    if np.any(rim):
        rim_factor = np.clip((dist[rim] - (tol * 0.65)) / max(1.0, tol * 0.6), 0.0, 1.0)
        alpha[rim] = np.minimum(alpha[rim], rim_factor * 255.0)
    out[..., 3] = np.clip(np.round(alpha), 0, 255).astype(np.uint8)
    return out


def keep_largest_component(rgba: np.ndarray, min_area_ratio: float = 0.04) -> np.ndarray:
    """Elimina riscos de movimento/poeira soltos ao redor do personagem principal."""
    mask = rgba[..., 3] > 24
    labeled, n = ndi.label(mask)
    if n <= 1:
        return rgba
    sizes = ndi.sum(mask, labeled, range(1, n + 1))
    max_sz = float(np.max(sizes))
    keep = {idx + 1 for idx, sz in enumerate(sizes) if sz >= max_sz * min_area_ratio}
    out = rgba.copy()
    drop = ~np.isin(labeled, list(keep))
    out[drop, 3] = 0
    return out


def make_circular_medallion(src_rgba: np.ndarray, size: int = 192, crop_box: tuple[float, float, float, float] | None = None,
                            rim_color: tuple[int, int, int] = (145, 96, 46)) -> np.ndarray:
    """Recorta o miolo ilustrado de uma figurinha/cena num medalhão circular nítido com anel de contorno cartum."""
    h, w = src_rgba.shape[:2]
    if crop_box is not None:
        fx0, fy0, fx1, fy1 = crop_box
        patch = src_rgba[int(h * fy0):int(h * fy1), int(w * fx0):int(w * fx1)].copy()
    else:
        patch = src_rgba.copy()

    # Recorte quadrado centrado no alvo
    ph, pw = patch.shape[:2]
    side = min(ph, pw)
    ox = (pw - side) // 2
    oy = (ph - side) // 2
    sq = patch[oy:oy + side, ox:ox + side]
    inner_size = size - 14
    scaled = resize_pma(sq, inner_size, inner_size)

    # Renderiza em supersampling 2x para borda circular antialias impecável
    ss = size * 2
    canvas = Image.new("RGBA", (ss, ss), (0, 0, 0, 0))
    draw = ImageDraw.Draw(canvas)
    pad = 8
    # Contorno externo de nanquim cartum + aro de madeira quente
    draw.ellipse([pad, pad, ss - pad, ss - pad], fill=(43, 33, 24, 255))
    draw.ellipse([pad + 5, pad + 5, ss - pad - 5, ss - pad - 5], fill=(*rim_color, 255))
    draw.ellipse([pad + 11, pad + 11, ss - pad - 11, ss - pad - 11], fill=(251, 245, 230, 255))

    # Máscara circular interna
    mask = Image.new("L", (ss, ss), 0)
    mdraw = ImageDraw.Draw(mask)
    inner_pad = pad + 14
    mdraw.ellipse([inner_pad, inner_pad, ss - inner_pad, ss - inner_pad], fill=255)

    inner_pil = Image.fromarray(scaled, "RGBA").resize((ss - 2 * inner_pad, ss - 2 * inner_pad), Image.LANCZOS)
    layer = Image.new("RGBA", (ss, ss), (0, 0, 0, 0))
    layer.paste(inner_pil, (inner_pad, inner_pad), inner_pil)
    canvas.paste(layer, (0, 0), mask)

    final_pil = canvas.resize((size, size), Image.LANCZOS)
    return np.array(final_pil, dtype=np.uint8, copy=True)


def alpha_over(dst: np.ndarray, src: np.ndarray, x: int, y: int) -> None:
    """Compõe `src` (RGBA) sobre `dst` (RGBA) na posição `(x, y)` com clipping seguro."""
    dh, dw = dst.shape[:2]
    sh, sw = src.shape[:2]
    x0 = max(0, x)
    y0 = max(0, y)
    x1 = min(dw, x + sw)
    y1 = min(dh, y + sh)
    if x0 >= x1 or y0 >= y1:
        return
    sx0, sy0 = x0 - x, y0 - y
    sx1, sy1 = sx0 + (x1 - x0), sy0 + (y1 - y0)

    s_patch = src[sy0:sy1, sx0:sx1].astype(np.float32) / 255.0
    d_patch = dst[y0:y1, x0:x1].astype(np.float32) / 255.0
    sa = s_patch[..., 3:4]
    da = d_patch[..., 3:4]
    out_a = sa + da * (1.0 - sa)
    out_rgb = np.zeros_like(s_patch[..., :3])
    nz = out_a[..., 0] > 1e-5
    out_rgb[nz] = (s_patch[..., :3][nz] * sa[nz] + d_patch[..., :3][nz] * da[nz] * (1.0 - sa[nz])) / out_a[nz]
    out = np.concatenate([np.clip(out_rgb, 0.0, 1.0), np.clip(out_a, 0.0, 1.0)], axis=-1)
    dst[y0:y1, x0:x1] = np.round(out * 255.0).astype(np.uint8)


# ─────────────────────────── Coletor de Lote ───────────────────────────


class BatchCollector:
    def __init__(self) -> None:
        self.contexts: dict[str, list[dict[str, Any]]] = {}
        self.assets: list[dict[str, Any]] = []
        self.previews: dict[str, list[tuple[str, np.ndarray]]] = {}

    def emit(
        self,
        ctx: str,
        region_id: str,
        rgba_2x: np.ndarray,
        master_rel: str,
        sources: list[str],
        pivot_bottom: bool = False,
    ) -> None:
        h2, w2 = rgba_2x.shape[:2]
        # Garante dimensões pares para 2x -> 1x exato
        if (w2 % 2) != 0 or (h2 % 2) != 0:
            w2 = w2 + (w2 % 2)
            h2 = h2 + (h2 % 2)
            rgba_2x = resize_pma(rgba_2x, w2, h2)
        lw, lh = w2 // 2, h2 // 2

        raw_png = png_bytes(rgba_2x)
        sha = sha256_hex(raw_png)
        write_atomic(master_rel, raw_png)
        write_atomic(f"art/export_{ctx}/2x/{region_id}@2x.png", raw_png)

        self.contexts.setdefault(ctx, []).append({
            "id": region_id,
            "width": lw,
            "height": lh,
            "pivot_x": round(lw / 2.0, 2),
            "pivot_y": float(lh - 1) if pivot_bottom else round(lh / 2.0, 2),
            "sockets": [],
            "rects": [],
        })
        self.assets.append({
            "id": region_id,
            "context": ctx,
            "file": master_rel,
            "logical_size": [lw, lh],
            "master_size": [w2, h2],
            "sha256": sha,
            "sources": sources,
        })
        self.previews.setdefault(ctx, []).append((region_id, rgba_2x))

    def write_jobs_and_manifest(self, sources: SourceCache) -> None:
        for ctx, drawings in sorted(self.contexts.items()):
            job = {
                "schema_version": 1,
                "context": ctx,
                "variants": [],
                "drawings": drawings,
                "clips": [],
            }
            write_atomic(f"art/jobs/{ctx}.job.json", (json.dumps(job, indent=2, ensure_ascii=False) + "\n").encode("utf-8"))

        manifest = {
            "schema_version": 1,
            "lote": "lote8_lexicon_polish",
            "stage": "v0.4.0-alpha.5",
            "single_master_scale": 2,
            "sources": [
                {"path": rel, "sha256": digest}
                for rel, digest in sorted(sources.digests.items())
            ],
            "assets": self.assets,
        }
        write_atomic(
            "art/manifest/lote8_lexicon_polish_provenance.json",
            (json.dumps(manifest, indent=2, ensure_ascii=False) + "\n").encode("utf-8"),
        )


# ─────────────────────────── Etapa A: Pictogramas do Léxico (`lexicon_icons`) ───────────────────────────


def promote_lexicon_icons(sources: SourceCache, batch: BatchCollector) -> None:
    ctx = "lexicon_icons"
    out_dir = "assets/art/lexicon/word_cards"
    tile = 192  # @2x -> 96x96 lógico

    # 1. Palavras extraídas das 48 figurinhas ilustradas (miolo da obra em medalhão circular limpo)
    sticker_words: list[tuple[str, str, tuple[float, float, float, float]]] = [
        ("arara", "assets/art/ui/stickers/ui_sticker_01_arara_azul.png", (0.12, 0.14, 0.88, 0.80)),
        ("tucano", "assets/art/ui/stickers/ui_sticker_02_tucano.png", (0.12, 0.14, 0.88, 0.80)),
        ("onca", "assets/art/ui/stickers/ui_sticker_03_onca_pintada.png", (0.12, 0.14, 0.88, 0.80)),
        ("boto", "assets/art/ui/stickers/ui_sticker_05_boto.png", (0.12, 0.14, 0.88, 0.80)),
        ("tatu", "assets/art/ui/stickers/ui_sticker_06_tatu_bola.png", (0.12, 0.14, 0.88, 0.80)),
        ("caju", "assets/art/ui/stickers/ui_sticker_18_caju.png", (0.12, 0.14, 0.88, 0.80)),
        ("pipa", "assets/art/ui/stickers/ui_sticker_20_pipa.png", (0.12, 0.14, 0.88, 0.80)),
        ("peteca", "assets/art/ui/stickers/ui_sticker_21_peteca.png", (0.12, 0.14, 0.88, 0.80)),
        ("fogueira", "assets/art/ui/stickers/ui_sticker_22_fogueira.png", (0.12, 0.14, 0.88, 0.80)),
        ("pao", "assets/art/ui/stickers/ui_sticker_24_pao_de_queijo.png", (0.12, 0.16, 0.88, 0.82)),
    ]
    for word, src, box in sticker_words:
        im = sources.open_rgba(src)
        med = make_circular_medallion(im, size=tile, crop_box=box)
        batch.emit(ctx, f"lex_word_{word}", med, f"{out_dir}/lex_word_{word}.png", [src])

    # 2. Palavras recortadas diretamente de cartões de minijogos (fundo pergaminho removido -> transparente)
    card_cutouts: list[tuple[str, str, tuple[float, float, float, float], float]] = [
        ("abacaxi", "assets/art/minigames/mg13/mg_13_card_abacaxi.png", (0.12, 0.08, 0.88, 0.72), 32.0),
        ("bola", "assets/art/minigames/mg08/mg_08_card_bola.png", (0.14, 0.15, 0.86, 0.68), 28.0),
        ("gato", "assets/art/minigames/mg08/mg_08_card_gato.png", (0.10, 0.10, 0.90, 0.72), 28.0),
        ("pato", "assets/art/minigames/mg15/mg_15_card_pato.png", (0.10, 0.15, 0.90, 0.74), 28.0),
        ("macaco", "assets/art/minigames/mg10/mg_10_card_macaco.png", (0.12, 0.12, 0.88, 0.76), 28.0),
    ]
    for word, src, (fx0, fy0, fx1, fy1), tol in card_cutouts:
        im = sources.open_rgba(src)
        h, w = im.shape[:2]
        patch = im[int(h * fy0):int(h * fy1), int(w * fx0):int(w * fx1)].copy()
        cut = keep_largest_component(extract_on_light_bg(patch, tol=tol), min_area_ratio=0.05)
        sq = fit_square_rgba(cut, tile, margin=10)
        batch.emit(ctx, f"lex_word_{word}", sq, f"{out_dir}/lex_word_{word}.png", [src])

    # 3. Cenas/insetos em medalhão circular limpo (sem halo retangular nem letras estranhas!)
    medallion_cards: list[tuple[str, str, tuple[float, float, float, float]]] = [
        ("casa", "assets/art/minigames/mg08/mg_08_card_casa.png", (0.10, 0.08, 0.90, 0.73)),
        ("dado", "assets/art/minigames/mg06/mg_06_recorte_card_d_dado.png", (0.64, 0.70, 0.94, 0.95)),
        ("queijo", "assets/art/minigames/mg06/mg_06_recorte_card_q_queijo.png", (0.64, 0.70, 0.94, 0.95)),
    ]
    for word, src, box in medallion_cards:
        med = make_circular_medallion(sources.open_rgba(src), size=tile, crop_box=box)
        batch.emit(ctx, f"lex_word_{word}", med, f"{out_dir}/lex_word_{word}.png", [src])

    # Coco limpo: cacho de cocos verdes tropicais pintados de xpbd_08 (Row 1 esquerda — zero etiqueta/texto!)
    src_coco = f"{LOTE7_XPBD}/xpbd_08_copa_coqueiro_palmas_articuladas_vento__d0b6dbeeb34b4a2f.jpeg"
    coco_sheet = sources.open_rgba(src_coco)
    ch_c, cw_c = coco_sheet.shape[:2]
    coco_patch = coco_sheet[int(ch_c * 0.21):int(ch_c * 0.31), int(cw_c * 0.255):int(cw_c * 0.320)].copy()
    coco_med = make_circular_medallion(coco_patch, size=tile)
    batch.emit(ctx, "lex_word_coco", coco_med, f"{out_dir}/lex_word_coco.png", [src_coco])

    transparent_props: list[tuple[str, str, tuple[float, float, float, float] | None]] = [
        ("banana", "assets/art/minigames/mg11/mg_11_medal_banana.png", None),
        ("sapo", "assets/art/minigames/mg04/mg_04_host_frog_lilypad.png", None),
        ("peixe", "assets/art/minigames/mg07/mg_07_fish_tangerine.png", None),
        ("trem", "assets/art/minigames/mg03/mg_03_prop_locomotive.png", None),
        ("flor", "assets/art/minigames/mg15/mg_15_scenery_flowers.png", None),
        ("sol", "assets/art/vfx/vfx_sun.png", None),
        ("lua", "assets/art/vfx/vfx_moon.png", None),
        ("estrela", "assets/art/ui/album/ui_album_star_gold.png", None),
        ("ilha", "assets/art/maps/world_map/map_island_01_praia.png", None),
        ("navio", "assets/art/maps/world_map/map_sailboat_wooden.png", None),
        ("mala", "assets/art/minigames/mg14/mg_14_scenery_crates_suitcase.png", (0.00, 0.36, 0.44, 1.00)),
    ]
    for word, src, crop in transparent_props:
        im = sources.open_rgba(src)
        if crop is not None:
            h, w = im.shape[:2]
            im = im[int(h * crop[1]):int(h * crop[3]), int(w * crop[0]):int(w * crop[2])].copy()
        sq = fit_square_rgba(im, tile, margin=10)
        batch.emit(ctx, f"lex_word_{word}", sq, f"{out_dir}/lex_word_{word}.png", [src])

    # 5. Os 6 medalhões ilustrados das categorias dos 42 cartões neuroeducativos (LoadingTransitionScene)
    category_sources: list[tuple[str, str]] = [
        ("cerebro", "assets/art/ui/avatars/ui_seal_mitos.png"),
        ("aprendizagem", "assets/art/ui/avatars/ui_seal_colecao_completa.png"),
        ("afetividade", "assets/art/ui/avatars/ui_seal_festas.png"),
        ("historia", "assets/art/minigames/mg08/mg_08_prop_books_stack.png"),
        ("dislexia", "assets/art/ui/avatars/ui_seal_fauna.png"),
        ("dica", "assets/art/ui/avatars/ui_seal_flora.png"),
    ]
    for cat, src in category_sources:
        im = sources.open_rgba(src)
        sq = fit_square_rgba(im, tile, margin=8)
        batch.emit(ctx, f"lex_cat_{cat}", sq, f"{out_dir}/lex_cat_{cat}.png", [src])


# ─────────────────────────── Etapa B: Peças Pintadas dos 3 Minijogos + TA-05 (`mg_polish`) ───────────────────────────


def build_painted_pond_basin(sources: SourceCache) -> tuple[np.ndarray, list[str]]:
    """Compõe lagoa oval orgânica 100% pintada em aquarela/cáusticas para RimasMiniGame (mg_04)."""
    src_water = f"{LOTE6_VFX}/vfx_agua_causticas_ondas_splashes__5d1fb4838b013bf9.jpeg"
    src_shore = f"{LOTE7_FLORESTA}/pr_bg_02_floresta_L3_clareira_lagoa_vitorias_regias.png"
    src_grass = f"{LOTE7_XPBD}/xpbd_02_tufos_grama_flores_interacao_passagem__06d9e298f54c804f.jpeg"

    water_sheet = sources.open_rgba(src_water)
    shore_sheet = sources.open_rgba(src_shore)
    grass_sheet = sources.open_rgba(src_grass)

    # @2x: 1200x448 -> lógico 600x224 (desenhado em ~2x cobre toda a bacia de 1200x448 com nitidez)
    W, H = 1200, 448
    canvas = np.zeros((H, W, 4), dtype=np.uint8)

    # Extrai água turquesa com cáusticas da prancha vfx_agua (Row 1, quadro 1) e espelha sem costura!
    wh, ww = water_sheet.shape[:2]
    caustic_tile = water_sheet[int(wh * 0.09):int(wh * 0.29), int(ww * 0.05):int(ww * 0.165)].copy()
    # Monta faixa 3x espelhada [tile | espelhado | tile] -> continuidade C0 perfeita, zero costura vertical!
    caustic_strip = np.concatenate([caustic_tile, caustic_tile[:, ::-1], caustic_tile], axis=1)
    caustic_wide = resize_pma(caustic_strip, W, H)

    # Extrai textura orgânica de margem de areia/musgo da clareira da Ilha 2
    sh, sw = shore_sheet.shape[:2]
    bank_tex = resize_pma(shore_sheet[int(sh * 0.72):int(sh * 0.94), int(sw * 0.04):int(sw * 0.30)], W, H)

    # Coordenadas normalizadas elípticas com leve ondulação orgânica na margem (não círculo geométrico!)
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    nx = (xx - W * 0.5) / (W * 0.475)
    ny = (yy - H * 0.5) / (H * 0.455)
    ang = np.arctan2(ny, nx)
    wobble = 0.022 * np.sin(ang * 5.0 + 0.4) + 0.015 * np.cos(ang * 9.0 - 0.7) + 0.010 * np.sin(ang * 13.0)
    r = np.sqrt(nx * nx + ny * ny) - wobble

    # 1. Margem externa de grama/musgo pintada (suave, sem borda recortada dura)
    outer_alpha = np.clip((1.03 - r) / 0.045, 0.0, 1.0)
    # 2. Margem de areia/barro úmido
    sand_alpha = np.clip((0.975 - r) / 0.035, 0.0, 1.0)
    # 3. Corpo de água com profundidade (mais escuro nas bordas, luminoso no centro)
    water_alpha = np.clip((0.935 - r) / 0.040, 0.0, 1.0)

    # Mistura margem pintada (L3 floresta) com tom verde-musgo natural
    grass_rgb = bank_tex[..., :3].astype(np.float32) * 0.65 + np.array([76.0, 126.0, 62.0]) * 0.35
    sand_rgb = np.array([186.0, 152.0, 102.0], dtype=np.float32) * 0.55 + bank_tex[..., :3].astype(np.float32) * 0.45

    depth_grad = np.clip(1.0 - 0.28 * (r ** 2) - 0.08 * ((yy / H) - 0.4), 0.68, 1.08)[..., None]
    water_rgb = np.clip(
        (caustic_wide[..., :3].astype(np.float32) * 0.72 + np.array([48.0, 148.0, 162.0]) * 0.28) * depth_grad,
        0.0,
        255.0,
    )

    # Reflexo solar suave na metade superior da lagoa
    sun_glow = np.exp(-(((nx + 0.06) ** 2) / 0.35 + ((ny + 0.14) ** 2) / 0.22))[..., None]
    water_rgb = np.clip(water_rgb + sun_glow * np.array([28.0, 42.0, 38.0]), 0.0, 255.0)

    # Contorno sutil pintado em tinta orgânica na borda da água
    ink_rim = np.exp(-(((r - 0.935) / 0.012) ** 2))[..., None] * 0.38

    comp_rgb = grass_rgb * (1.0 - sand_alpha[..., None]) + sand_rgb * sand_alpha[..., None]
    comp_rgb = comp_rgb * (1.0 - water_alpha[..., None]) + water_rgb * water_alpha[..., None]
    comp_rgb = comp_rgb * (1.0 - ink_rim) + np.array([43.0, 38.0, 32.0]) * ink_rim

    canvas[..., :3] = np.clip(np.round(comp_rgb), 0, 255).astype(np.uint8)
    canvas[..., 3] = np.clip(np.round(outer_alpha * 255.0), 0, 255).astype(np.uint8)

    # Estampa tufos de grama e florzinhas pintados (xpbd_02) em pontos estratégicos da margem superior/lateral
    gh, gw = grass_sheet.shape[:2]
    tuft_raw = grass_sheet[int(gh * 0.03):int(gh * 0.23), int(gw * 0.20):int(gw * 0.36)].copy()
    tuft_cut = trim_alpha(extract_on_dark_bg(tuft_raw, tol=44.0), thresh=16, pad=1)
    tuft_small = resize_pma(tuft_cut, 72, 62)
    tuft_flip = tuft_small[:, ::-1].copy()

    shore_stamps = [
        (165, 22, False), (385, 4, True), (815, 6, False), (1005, 34, True),
        (26, 152, False), (1108, 148, True), (138, 344, True), (998, 342, False),
    ]
    for sx, sy, flip in shore_stamps:
        alpha_over(canvas, tuft_flip if flip else tuft_small, sx, sy)

    return canvas, [src_water, src_shore, src_grass]


def build_painted_cashew_tree(sources: SourceCache) -> tuple[np.ndarray, np.ndarray, list[str]]:
    """Compõe copa pintada exuberante e tronco tropical esculpido para PomarMiniGame (mg_02)."""
    src_floresta = f"{LOTE7_FLORESTA}/pr_bg_02_floresta_L2_troncos_samaumas_silhueta.png"
    src_branch = "assets/art/minigames/mg02/mg_02_scenery_branch_flowering.png"
    src_leaves = "assets/art/minigames/mg02/mg_02_vfx_leaves_twig_fall.png"

    floresta = sources.open_rgba(src_floresta)
    branch = sources.open_rgba(src_branch)
    leaves = sources.open_rgba(src_leaves)

    fh, fw = floresta.shape[:2]

    # ── 1. Tronco pintado (520x520 @2x -> 260x260 lógico) ──
    # Recorta o tronco principal da Samaúma pintada à direita em pr_bg_02_floresta_L2 (raízes + casca esculpida)
    trunk_crop = floresta[int(fh * 0.56):int(fh * 0.99), int(fw * 0.57):int(fw * 0.80)].copy()
    th, tw = trunk_crop.shape[:2]
    # Máscara orgânica destacando tronco, forquilha superior e raízes em leque (suaviza névoa ao redor)
    ty, tx = np.mgrid[0:th, 0:tw].astype(np.float32)
    tx_n = (tx - tw * 0.48) / (tw * 0.5)
    ty_n = ty / float(th)
    # Largura do tronco alarga na copa (topo) e nas raízes (base), estreita no meio
    half_w = 0.24 + 0.34 * np.clip((ty_n - 0.58) / 0.42, 0.0, 1.0) ** 1.3 + 0.32 * np.clip((0.32 - ty_n) / 0.32, 0.0, 1.0) ** 1.2
    # Também usa cor quente de casca para manter os galhos reais e apagar fundo azulado/verde neblinado
    rgb_t = trunk_crop[..., :3].astype(np.float32)
    bark_warmth = (rgb_t[..., 0] - rgb_t[..., 2]) + 0.35 * (rgb_t[..., 1] - rgb_t[..., 2])
    geo_mask = np.clip((half_w - np.abs(tx_n)) / 0.14, 0.0, 1.0)
    color_mask = np.clip((bark_warmth - 18.0) / 28.0, 0.0, 1.0)
    bot_fade = np.clip((1.0 - ty_n) / 0.06, 0.0, 1.0)
    top_fade = np.clip(ty_n / 0.14, 0.0, 1.0)
    trunk_alpha = np.clip(geo_mask * (0.35 + 0.65 * color_mask) * bot_fade * top_fade, 0.0, 1.0)
    trunk_crop[..., 3] = np.clip(np.round(trunk_alpha * 255.0), 0, 255).astype(np.uint8)
    trunk_2x = fit_box_rgba(trunk_crop, 480, 480, margin=8, bottom_align=True)

    # ── 2. Copa pintada do cajueiro (1040x480 @2x -> 520x240 lógico) ──
    CW, CH = 1040, 480
    canopy = np.zeros((CH, CW, 4), dtype=np.uint8)

    # Base pictórica suave sem troncos verticais nem costuras: mistura aquarelada da folhagem superior + volume orgânico
    crown_patch = floresta[int(fh * 0.04):int(fh * 0.20), int(fw * 0.04):int(fw * 0.24)].copy()
    crown_smooth = cv2.GaussianBlur(crown_patch[..., :3], (25, 25), 0)
    crown_h = np.concatenate([crown_smooth, crown_smooth[:, ::-1]], axis=1)
    crown_2d = np.concatenate([crown_h, crown_h[::-1, :]], axis=0)
    wash_tex = cv2.resize(crown_2d, (CW, CH), interpolation=cv2.INTER_CUBIC).astype(np.float32)

    # Harmoniza base pictórica de folhagem de cajueiro (verde-esmeralda vivo e quente, sem manchas azuis nem listras)
    base_mid = np.array([76.0, 126.0, 50.0], dtype=np.float32)
    f_rgb = wash_tex * 0.35 + base_mid * 0.65

    # Silhueta composta de 8 lóbulos frondosos com volume de luz/sombra pintada por lóbulo
    cy, cx = np.mgrid[0:CH, 0:CW].astype(np.float32)
    lobes = [
        (0.18 * CW, 0.56 * CH, 0.17 * CW, 0.34 * CH),
        (0.32 * CW, 0.40 * CH, 0.19 * CW, 0.36 * CH),
        (0.50 * CW, 0.34 * CH, 0.22 * CW, 0.34 * CH),
        (0.68 * CW, 0.40 * CH, 0.19 * CW, 0.36 * CH),
        (0.82 * CW, 0.56 * CH, 0.17 * CW, 0.34 * CH),
        (0.34 * CW, 0.68 * CH, 0.19 * CW, 0.26 * CH),
        (0.52 * CW, 0.70 * CH, 0.21 * CW, 0.26 * CH),
        (0.68 * CW, 0.68 * CH, 0.19 * CW, 0.26 * CH),
    ]
    min_d = np.full((CH, CW), 9.0, dtype=np.float32)
    lobe_hi = np.zeros((CH, CW), dtype=np.float32)
    for lx, ly, rx, ry in lobes:
        dx = (cx - lx) / rx
        dy = (cy - ly) / ry
        ang = np.arctan2(dy, dx)
        scallop = 0.055 * np.sin(ang * 11.0 + lx * 0.01) + 0.03 * np.cos(ang * 17.0)
        d = np.sqrt(dx * dx + dy * dy) - scallop
        min_d = np.minimum(min_d, d)
        hi = np.exp(-(((dx) ** 2) / 0.55 + ((dy + 0.32) ** 2) / 0.35))
        lobe_hi = np.maximum(lobe_hi, hi)

    vert_shade = np.clip(1.06 - 0.34 * (cy / float(CH)) + 0.24 * lobe_hi, 0.68, 1.24)[..., None]
    edge_ink = np.exp(-(((min_d - 0.96) / 0.028) ** 2))[..., None] * 0.78
    c_rgb = np.clip(f_rgb * vert_shade, 0.0, 255.0)
    c_rgb = c_rgb * (1.0 - edge_ink) + np.array([34.0, 44.0, 28.0]) * edge_ink
    c_alpha = np.clip((1.01 - min_d) / 0.042, 0.0, 1.0)

    canopy[..., :3] = np.clip(np.round(c_rgb), 0, 255).astype(np.uint8)
    canopy[..., 3] = np.clip(np.round(c_alpha * 255.0), 0, 255).astype(np.uint8)

    # Preenche a copa com textura orgânica de folhas pintadas reais (mg_02_vfx_leaves_twig_fall + branch_flowering)
    rng = np.random.default_rng(20260405)
    lv_clean = trim_alpha(leaves, thresh=14, pad=1)
    lh, lw = lv_clean.shape[:2]
    # Extrai 4 folhas pintadas individuais do sprite de folhas caindo
    leaf_crops = [
        trim_alpha(lv_clean[0:lh // 2, 0:lw // 2], thresh=14, pad=1),
        trim_alpha(lv_clean[0:lh // 2, lw // 2:lw], thresh=14, pad=1),
        trim_alpha(lv_clean[lh // 2:lh, 0:lw // 2], thresh=14, pad=1),
        trim_alpha(lv_clean[lh // 2:lh, lw // 2:lw], thresh=14, pad=1),
    ]
    leaf_crops = [c for c in leaf_crops if c.shape[0] > 8 and c.shape[1] > 8] or [lv_clean]

    # Carimba ~120 cachos de folhas pintadas em camadas (sombra -> médio -> luz solar no topo), confinados à copa
    leaf_layer = np.zeros_like(canopy)
    for idx in range(135):
        px = int(rng.uniform(0.06, 0.94) * CW)
        py = int(rng.uniform(0.08, 0.90) * CH)
        if min_d[py, px] > 0.88:
            continue
        crop = leaf_crops[idx % len(leaf_crops)]
        sc = float(rng.uniform(0.75, 1.35))
        ang_deg = float(rng.uniform(-180.0, 180.0))
        pil_lf = Image.fromarray(crop, "RGBA")
        nw = max(12, int(round(pil_lf.width * sc)))
        nh = max(12, int(round(pil_lf.height * sc)))
        pil_lf = pil_lf.resize((nw, nh), Image.LANCZOS).rotate(ang_deg, resample=Image.BICUBIC, expand=True)
        arr = np.array(pil_lf, dtype=np.uint8)
        # Ilumina folhas no alto da copa e aprofunda na base
        shade = float(np.clip(1.12 - 0.34 * (py / float(CH)), 0.72, 1.15))
        arr[..., :3] = np.clip(np.round(arr[..., :3].astype(np.float32) * shade), 0, 255).astype(np.uint8)
        arr[..., 3] = np.clip(np.round(arr[..., 3].astype(np.float32) * 0.78), 0, 255).astype(np.uint8)
        alpha_over(leaf_layer, arr, px - arr.shape[1] // 2, py - arr.shape[0] // 2)

    # Recorta a camada de folhas estritamente dentro da silhueta da copa (borda limpa com nanquim)
    leaf_layer[..., 3] = np.clip(np.round(leaf_layer[..., 3].astype(np.float32) * c_alpha), 0, 255).astype(np.uint8)
    alpha_over(canopy, leaf_layer, 0, 0)

    # Estampa raminhos floridos de caju nas pontas laterais
    br_small = resize_pma(trim_alpha(branch, thresh=14, pad=1), 166, 148)
    alpha_over(canopy, br_small, 845, 200)
    alpha_over(canopy, br_small[:, ::-1], 30, 200)

    return canopy, trunk_2x, [src_floresta, src_branch, src_leaves]


def promote_mg_polish(sources: SourceCache, batch: BatchCollector) -> None:
    ctx = "mg_polish"

    # 1. Lagoa pintada + tronco e mourões para RimasMiniGame (mg_04)
    pond_2x, pond_srcs = build_painted_pond_basin(sources)
    batch.emit(ctx, "mg_04_pond_basin", pond_2x, "assets/art/minigames/mg04/mg_04_pond_basin.png", pond_srcs)

    src_log = "assets/art/minigames/mg04/mg_04_recorte_scenery_log.png"
    log_2x = fit_box_rgba(sources.open_rgba(src_log), 340, 200, margin=4, bottom_align=True)
    batch.emit(ctx, "mg_04_scenery_log", log_2x, "assets/art/minigames/mg04/mg_04_scenery_log.png", [src_log], pivot_bottom=True)

    src_posts = "assets/art/minigames/mg04/mg_04_recorte_scenery_rope_posts.png"
    posts_2x = fit_box_rgba(sources.open_rgba(src_posts), 300, 250, margin=4, bottom_align=True)
    batch.emit(ctx, "mg_04_scenery_rope_posts", posts_2x, "assets/art/minigames/mg04/mg_04_scenery_rope_posts.png", [src_posts], pivot_bottom=True)

    # 2. Copa e tronco pintados do Cajueiro para PomarMiniGame (mg_02)
    canopy_2x, trunk_2x, tree_srcs = build_painted_cashew_tree(sources)
    batch.emit(ctx, "mg_02_tree_canopy", canopy_2x, "assets/art/minigames/mg02/mg_02_tree_canopy.png", tree_srcs)
    batch.emit(ctx, "mg_02_tree_trunk", trunk_2x, "assets/art/minigames/mg02/mg_02_tree_trunk.png", tree_srcs, pivot_bottom=True)

    # 3. Sapinho pintado (parado + saltando) e cordas trançadas verticais para PonteSilabasMiniGame (mg_11)
    src_frog_idle = "assets/art/minigames/mg04/mg_04_recorte_pose_frog_crouch.png"
    frog_idle_clean = keep_largest_component(sources.open_rgba(src_frog_idle), min_area_ratio=0.06)
    frog_idle_2x = fit_box_rgba(frog_idle_clean, 224, 192, margin=6, bottom_align=True)
    batch.emit(ctx, "mg_11_frog_idle", frog_idle_2x, "assets/art/minigames/mg11/mg_11_frog_idle.png", [src_frog_idle], pivot_bottom=True)

    src_frog_jump = "assets/art/minigames/mg04/mg_04_pose_frog_jump.png"
    frog_jump_clean = keep_largest_component(sources.open_rgba(src_frog_jump), min_area_ratio=0.06)
    frog_jump_2x = fit_box_rgba(frog_jump_clean, 288, 216, margin=6, bottom_align=True)
    batch.emit(ctx, "mg_11_frog_jump", frog_jump_2x, "assets/art/minigames/mg11/mg_11_frog_jump.png", [src_frog_jump], pivot_bottom=True)

    # Corda trançada vertical XPBD (xpbd_05 Row 2 esquerda: "Tensioned Taut")
    src_rope = f"{LOTE7_XPBD}/xpbd_05_cordas_trancadas_catenaria_chicote__a2695a896a1cff9b.jpeg"
    rope_sheet = sources.open_rgba(src_rope)
    rh, rw = rope_sheet.shape[:2]
    rope_patch = rope_sheet[int(rh * 0.34):int(rh * 0.52), int(rw * 0.255):int(rw * 0.315)].copy()
    rope_cut = keep_largest_component(extract_on_dark_bg(rope_patch, tol=40.0), min_area_ratio=0.10)
    rope_2x = fit_box_rgba(rope_cut, 64, 192, margin=4)
    batch.emit(ctx, "mg_11_rope_hanger", rope_2x, "assets/art/minigames/mg11/mg_11_rope_hanger.png", [src_rope])

    # 4. Textura de papel pergaminho e vinheta suave de palco (TA-05 — usadas fora da Zona A, desligadas no Baixo/Conforto)
    src_shd = f"{LOTE7_SHD}/shd_01_mascaras_pergaminho_nanquim_ruido_iris_wipe__2ea24a4227d02189.jpeg"
    shd = sources.open_rgba(src_shd)
    sh, sw = shd.shape[:2]

    # Row 1 #2: miolo estritamente interno do papel pergaminho (sem moldura da célula) + espelhamento 2x2 periódico (zero grade!)
    paper_raw = shd[int(sh * 0.138):int(sh * 0.232), int(sw * 0.376):int(sw * 0.434)].copy()
    paper_gray = cv2.cvtColor(paper_raw[..., :3], cv2.COLOR_RGB2GRAY).astype(np.float32)
    paper_hp = paper_gray - cv2.GaussianBlur(paper_gray, (15, 15), 0)
    # Remove borda residual de 3 px do filtro antes de espelhar 2x2 para tilar 100% sem costuras
    paper_hp = paper_hp[3:-3, 3:-3]
    paper_h = np.concatenate([paper_hp, paper_hp[:, ::-1]], axis=1)
    paper_tile = np.concatenate([paper_h, paper_h[::-1, :]], axis=0)
    paper_norm = np.clip(np.abs(paper_tile) * 1.15, 0.0, 22.0)
    paper_rgba = np.zeros((paper_tile.shape[0], paper_tile.shape[1], 4), dtype=np.uint8)
    paper_rgba[..., 0] = 74
    paper_rgba[..., 1] = 58
    paper_rgba[..., 2] = 40
    paper_rgba[..., 3] = np.round(paper_norm).astype(np.uint8)
    paper_2x = resize_pma(paper_rgba, 256, 256)
    batch.emit(ctx, "vfx_toon_paper_grain", paper_2x, "assets/art/vfx/vfx_toon_paper_grain.png", [src_shd])

    # Row 1 #3: vinheta suave -> inverte luminância para borda quente translúcida que preserva 100% do centro
    vig_raw = shd[int(sh * 0.11):int(sh * 0.26), int(sw * 0.56):int(sw * 0.64)].copy()
    vig_gray = cv2.cvtColor(vig_raw[..., :3], cv2.COLOR_RGB2GRAY).astype(np.float32) / 255.0
    vig_alpha = np.clip((0.92 - vig_gray) / 0.92, 0.0, 1.0) ** 1.35
    vig_rgba = np.zeros((vig_gray.shape[0], vig_gray.shape[1], 4), dtype=np.uint8)
    vig_rgba[..., 0] = 43
    vig_rgba[..., 1] = 33
    vig_rgba[..., 2] = 24
    vig_rgba[..., 3] = np.clip(np.round(vig_alpha * 110.0), 0, 110).astype(np.uint8)
    vig_2x = resize_pma(vig_rgba, 320, 180)
    batch.emit(ctx, "vfx_toon_vignette", vig_2x, "assets/art/vfx/vfx_toon_vignette.png", [src_shd])


# ─────────────────────────── Empacotamento e Folhas de Contato ───────────────────────────


def pack_contexts(contexts: list[str]) -> None:
    safe_path(ATLAS_PACKER_DLL.relative_to(REPO_ROOT).as_posix())
    safe_path(ATLAS_OUT_DIR.relative_to(REPO_ROOT).as_posix())
    if not ATLAS_PACKER_DLL.is_file():
        raise PipelineError(f"AtlasPacker.dll ausente (execute dotnet build -c Release): {ATLAS_PACKER_DLL}")
    for ctx in contexts:
        job_path = safe_path(f"art/jobs/{ctx}.job.json")
        exports_dir = safe_path(f"art/export_{ctx}")
        cmd = [
            "dotnet", str(ATLAS_PACKER_DLL), "pack",
            "--job", str(job_path),
            "--exports", str(exports_dir),
            "--out", str(ATLAS_OUT_DIR),
            "--scales", "0.5,1,1.5,2",
            "--single-master-scale", "2",
            "--palette",
        ]
        res = subprocess.run(cmd, cwd=str(REPO_ROOT), capture_output=True, text=True, timeout=180)
        if res.returncode != 0:
            raise PipelineError(f"AtlasPacker pack falhou em '{ctx}':\n{res.stdout}\n{res.stderr}")
        print(res.stdout.strip())

        val = subprocess.run(
            ["dotnet", str(ATLAS_PACKER_DLL), "validate", "--deep", "--atlas", str(ATLAS_OUT_DIR / f"{ctx}.atlas.json")],
            cwd=str(REPO_ROOT), capture_output=True, text=True, timeout=180,
        )
        if val.returncode != 0:
            raise PipelineError(f"AtlasPacker validate --deep falhou em '{ctx}':\n{val.stdout}\n{val.stderr}")


def write_contact_sheets(batch: BatchCollector) -> None:
    for ctx, items in sorted(batch.previews.items()):
        cols = 6 if ctx == "lexicon_icons" else 4
        rows = math.ceil(len(items) / cols)
        cell_w, cell_h = (220, 240) if ctx == "lexicon_icons" else (360, 260)
        board = Image.new("RGB", (cols * cell_w, rows * cell_h), (42, 46, 54))
        draw = ImageDraw.Draw(board)
        for idx, (name, rgba) in enumerate(items):
            r, c = divmod(idx, cols)
            x0, y0 = c * cell_w, r * cell_h
            for by in range(y0 + 8, y0 + cell_h - 32, 16):
                for bx in range(x0 + 8, x0 + cell_w - 8, 16):
                    shade = 70 if ((bx // 16) + (by // 16)) % 2 == 0 else 56
                    draw.rectangle([bx, by, min(bx + 15, x0 + cell_w - 9), min(by + 15, y0 + cell_h - 33)],
                                   fill=(shade, shade, shade))
            im = Image.fromarray(rgba, "RGBA")
            im.thumbnail((cell_w - 20, cell_h - 46), Image.LANCZOS)
            px = x0 + (cell_w - im.width) // 2
            py = y0 + 10 + ((cell_h - 46) - im.height) // 2
            board.paste(im, (px, py), im)
            draw.text((x0 + 10, y0 + cell_h - 24), name[:34], fill=(245, 240, 225))
        buf = io.BytesIO()
        board.save(buf, "PNG", compress_level=6)
        write_atomic(f"art/relatorios/capturas_alpha5/contato_{ctx}.png", buf.getvalue())


def main() -> int:
    parser = argparse.ArgumentParser(description="Promove Lote 8 Pré-v1.0 (lexicon_icons + mg_polish).")
    parser.add_argument("--pack", action="store_true", help="Empacota os atlas em mestra única 2x e valida --deep.")
    parser.add_argument("--contact-sheets", action="store_true", help="Gera folhas de contato para revisão visual.")
    args = parser.parse_args()

    sources = SourceCache()
    batch = BatchCollector()

    promote_lexicon_icons(sources, batch)
    promote_mg_polish(sources, batch)
    batch.write_jobs_and_manifest(sources)

    if args.contact_sheets:
        write_contact_sheets(batch)

    if args.pack:
        pack_contexts(sorted(batch.contexts))

    print(
        f"Lote 8 Pré-v1.0: promovidos {len(batch.assets)} ativos de {len(sources.digests)} fontes em "
        f"{len(batch.contexts)} contextos ({', '.join(sorted(batch.contexts))})."
    )
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except PipelineError as exc:
        print(f"ERRO: {exc}", file=sys.stderr)
        sys.exit(2)
