#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Construtor dos 5 rigs 2D dos anfitriões das Ilhas 2 a 5 (Alpha Kids v0.4.0-alpha.7 — Lote 7 refeito).

Cada anfitrião usa a ilustração INTEIRA das pranchas de arte (sem recortes de boneco de papel):
  - corpo: uma malha densa (LBS) sobre o desenho completo, com pés presos ao chão e pesos suaves para
    tronco, cabeça, braço que acena e ponta do gorro;
  - rosto: retalho da cabeça, pálpebra (piscada) e boca em 5 níveis (sincronia labial), pintados sobre
    o próprio desenho;
  - segunda pose (sanfona, salto do boto, aceno do boi) trocada nas expressões de festa.

Fontes (locais e fora do Git): docs/toons/ — "anfitrioes_das_ilhas.jpg" e as pranchas C3, C4 e C5.

Segurança e higiene:
  - Leitura confinada ao repositório (CWE-22), bloqueio de symlinks/ReparsePoints (CWE-59),
    tetos de bytes/pixels (CWE-400) e guarda contra ativos reservados pós-v1.0.
  - Gravação atômica via arquivo temporário + os.replace.
  - Empacotamento em mestra única 2x truecolor (NUNCA --palette em rigs).

Uso:
  python -B tools/art_pipeline/build_island_hosts_rigs.py [--pack] [--contact-sheet]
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
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any, Callable

MAX_SOURCE_PIXELS = 4096 * 4096
os.environ.setdefault("OPENCV_IO_MAX_IMAGE_PIXELS", str(MAX_SOURCE_PIXELS))

import cv2
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

Image.MAX_IMAGE_PIXELS = MAX_SOURCE_PIXELS

REPO_ROOT = Path(__file__).resolve().parents[2]
SOURCE_DIR = REPO_ROOT / "docs" / "toons"
PROVENANCE_PATH = REPO_ROOT / "art" / "manifest" / "lote7_island_hosts_provenance.json"
CONTACT_SHEET_PATH = REPO_ROOT / "art" / "relatorios" / "capturas_alpha7" / "contato_hosts_rigs.png"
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
EXPRESSIONS = ("Neutral", "Speaking", "Encouraging", "Victory", "GentleDoubt", "ComicStartle")
LIP_LEVELS = ("closed", "open_small", "open_mid", "open_wide", "round_o")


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
    if not path.parent.resolve().is_relative_to(REPO_ROOT.resolve()):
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
    buf = io.BytesIO()
    Image.fromarray(rgba, mode="RGBA").save(buf, format="PNG", optimize=True, compress_level=9)
    raw = buf.getvalue()
    atomic_write_bytes(path, raw)
    return hashlib.sha256(raw).hexdigest()


def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def find_sheet(prefix: str) -> Path:
    """Localiza a prancha pelo começo do nome (os nomes têm travessão e parênteses)."""
    matches = sorted(p for p in SOURCE_DIR.iterdir() if p.name.startswith(prefix)) if SOURCE_DIR.is_dir() else []
    if len(matches) != 1:
        raise HostRigError(f"Prancha '{prefix}*' ausente ou ambígua em docs/toons ({len(matches)} encontradas).")
    return matches[0]


def decode_sheet_rgb(path: Path) -> tuple[np.ndarray, str]:
    raw = read_confined_bytes(path)
    # Confere as dimensões antes de decodificar os pixels (CWE-400, bomba de descompressão)
    try:
        with Image.open(io.BytesIO(raw)) as probe:
            pw, ph = probe.size
    except Exception as exc:
        raise HostRigError(f"CWE-400: cabeçalho de imagem recusado em '{path.name}': {exc}") from exc
    if pw <= 0 or ph <= 0 or pw * ph > MAX_SOURCE_PIXELS:
        raise HostRigError(f"CWE-400: imagem '{path.name}' excede o limite de pixels ({pw}x{ph}).")
    bgr = cv2.imdecode(np.frombuffer(raw, dtype=np.uint8), cv2.IMREAD_COLOR)
    if bgr is None:
        raise HostRigError(f"Falha ao decodificar '{path.name}'.")
    return cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB), sha256_bytes(raw)


# ─────────────────────────────── Recorte (matting) ───────────────────────────────


def _trim(rgba: np.ndarray, margin: int = 2) -> np.ndarray:
    ys, xs = np.nonzero(rgba[:, :, 3] > 8)
    if not len(ys):
        raise HostRigError("Recorte vazio.")
    return rgba[max(0, ys.min() - margin): ys.max() + margin + 1, max(0, xs.min() - margin): xs.max() + margin + 1]


def cut_white(sheet: np.ndarray, box: tuple[int, int, int, int], *, keep_frac: float = 0.004,
              shadow_from: float = 0.88, holes: tuple[tuple[int, int], ...] = ()) -> np.ndarray:
    """Personagem sobre fundo branco: inunda a partir da borda, tira a sombra do chão e suaviza o contorno."""
    x1, y1, x2, y2 = box
    crop = sheet[y1:y2, x1:x2].astype(np.float32)
    h = crop.shape[0]
    mn = crop.min(axis=2)
    mx = crop.max(axis=2)
    white = ((mn >= 234) & (mx - mn <= 20)).astype(np.uint8)
    _, lbl = cv2.connectedComponents(np.pad(white, 1, constant_values=1), connectivity=4)
    bg = (lbl == lbl[0, 0])[1:-1, 1:-1]

    # Sombra de contato no chão (bege claro) na faixa de baixo, ligada ao fundo
    soft = ((mn >= 165) & (mx - mn <= 52)).astype(np.uint8)
    soft[: int(h * shadow_from)] = 0
    count, soft_lbl = cv2.connectedComponents(soft, connectivity=4)
    near = ndimage.binary_dilation(bg, iterations=2)
    for i in range(1, count):
        comp = soft_lbl == i
        if (comp & near).any():
            bg |= comp

    if holes:  # vãos brancos fechados pelo contorno (entre braço e corpo)
        loose = ((mn >= 190) & (mx - mn <= 46)).astype(np.uint8)
        _, hole_lbl = cv2.connectedComponents(loose, connectivity=4)
        for hx, hy in holes:
            if hole_lbl[hy, hx] == 0:
                raise HostRigError(f"Semente de vão fora do branco: {(hx, hy)}.")
            bg |= hole_lbl == hole_lbl[hy, hx]

    fg = ~bg
    # Remove sujeira pequena (folhas, notas musicais, poeira)
    count, comp_lbl, stats, _ = cv2.connectedComponentsWithStats(fg.astype(np.uint8), connectivity=8)
    if count > 1:
        biggest = stats[1:, cv2.CC_STAT_AREA].max()
        for i in range(1, count):
            if stats[i, cv2.CC_STAT_AREA] < max(24, biggest * keep_frac):
                fg[comp_lbl == i] = False

    # Antisserrilhado: a faixa de 2 px junto ao fundo vira alfa por "cor para alfa" sobre branco
    band = fg & ndimage.binary_dilation(~fg, iterations=2)
    alpha = fg.astype(np.float32)
    estimate = np.clip((255.0 - mn) / (255.0 - 110.0), 0.0, 1.0)
    alpha[band] = np.minimum(1.0, estimate[band])
    out = crop.copy()
    semi = (alpha > 0.02) & (alpha < 0.999)
    a = alpha[semi, None]
    out[semi] = np.clip((out[semi] - 255.0 * (1 - a)) / np.maximum(a, 0.2), 0, 255)
    rgba = np.dstack([np.clip(np.rint(out), 0, 255), np.clip(np.rint(alpha * 255), 0, 255)]).astype(np.uint8)
    rgba[rgba[:, :, 3] == 0, :3] = 0
    return _trim(rgba)


def cut_outline(sheet: np.ndarray, box: tuple[int, int, int, int]) -> np.ndarray:
    """Personagem com contorno preto sobre cenário pintado: preenche o interior do contorno."""
    x1, y1, x2, y2 = box
    crop = sheet[y1:y2, x1:x2].copy()
    mx = crop.max(axis=2)
    dark = ndimage.binary_closing(mx < 62, iterations=1)
    count, lbl, stats, _ = cv2.connectedComponentsWithStats(dark.astype(np.uint8), 8)
    if count < 2:
        raise HostRigError("Contorno do personagem não encontrado.")
    big = 1 + int(np.argmax(stats[1:, cv2.CC_STAT_AREA]))
    mask = ndimage.binary_fill_holes(lbl == big)
    # Vãos de cenário presos pelo contorno (entre os dedos) são verde-azulados
    signed = crop.astype(np.int16)
    teal = mask & ((signed[:, :, 1] - signed[:, :, 0]) > 14) & (mx > 62)
    count, teal_lbl, stats, _ = cv2.connectedComponentsWithStats(teal.astype(np.uint8), 8)
    for i in range(1, count):
        if 12 <= stats[i, cv2.CC_STAT_AREA] < 900:
            mask[teal_lbl == i] = False
    soft = cv2.GaussianBlur(mask.astype(np.float32), (3, 3), 0.7)
    rgba = np.dstack([crop, np.clip(soft * 255, 0, 255).astype(np.uint8)])
    rgba[rgba[:, :, 3] == 0, :3] = 0
    return _trim(rgba)


# ─────────────────────────────── Pintura do rosto ───────────────────────────────

Point = tuple[float, float]
_SS = 4  # superamostragem das formas pintadas


def _layer(shape: tuple[int, int]) -> tuple[Image.Image, ImageDraw.ImageDraw]:
    img = Image.new("RGBA", (shape[1] * _SS, shape[0] * _SS), (0, 0, 0, 0))
    return img, ImageDraw.Draw(img)


def _scaled(points: list[Point]) -> list[Point]:
    return [(x * _SS, y * _SS) for x, y in points]


def _smooth(points: list[Point], steps: int = 8) -> list[Point]:
    """Catmull-Rom aberta: curvas suaves a partir de poucos pontos."""
    if len(points) < 3:
        return list(points)
    pts = [points[0], *points, points[-1]]
    out: list[Point] = []
    for i in range(1, len(pts) - 2):
        p0, p1, p2, p3 = pts[i - 1], pts[i], pts[i + 1], pts[i + 2]
        for s in range(steps):
            t = s / steps
            t2, t3 = t * t, t * t * t
            out.append(tuple(
                0.5 * ((2 * p1[k]) + (-p0[k] + p2[k]) * t + (2 * p0[k] - 5 * p1[k] + 4 * p2[k] - p3[k]) * t2
                       + (-p0[k] + 3 * p1[k] - 3 * p2[k] + p3[k]) * t3)
                for k in (0, 1)))
    out.append(points[-1])
    return out


def _composite(base: np.ndarray, layer: Image.Image) -> np.ndarray:
    small = np.asarray(layer.resize((base.shape[1], base.shape[0]), Image.LANCZOS), dtype=np.float32)
    src_a = small[:, :, 3:4] / 255.0
    dst = base.astype(np.float32)
    dst_a = dst[:, :, 3:4] / 255.0
    out_a = src_a + dst_a * (1 - src_a)
    rgb = (small[:, :, :3] * src_a + dst[:, :, :3] * dst_a * (1 - src_a)) / np.maximum(out_a, 1e-4)
    result = np.dstack([np.clip(np.rint(rgb), 0, 255), np.clip(np.rint(out_a[:, :, 0] * 255), 0, 255)])
    return result.astype(np.uint8)


def _poly_mask(shape: tuple[int, int], points: list[Point]) -> np.ndarray:
    img = Image.new("L", (shape[1] * _SS, shape[0] * _SS), 0)
    ImageDraw.Draw(img).polygon(_scaled(points), fill=255)
    return np.asarray(img.resize((shape[1], shape[0]), Image.LANCZOS)) > 110


def _ellipse_mask(shape: tuple[int, int], center: Point, radius: Point) -> np.ndarray:
    yy, xx = np.mgrid[0: shape[0], 0: shape[1]]
    return ((xx - center[0]) / radius[0]) ** 2 + ((yy - center[1]) / radius[1]) ** 2 <= 1.0


def _fill_from_ring(rgba: np.ndarray, mask: np.ndarray, *, ring: int = 6, min_light: int = 70,
                    shade: float = 0.0) -> np.ndarray:
    """Cobre a região com a cor mediana da pele em volta (ignorando contornos escuros)."""
    around = ndimage.binary_dilation(mask, iterations=ring) & ~ndimage.binary_dilation(mask, iterations=1)
    pixels = rgba[around & (rgba[:, :, 3] > 250)][:, :3]
    pixels = pixels[pixels.max(axis=1) > min_light]
    if not len(pixels):
        raise HostRigError("Sem pele em volta para pintar o rosto.")
    color = np.median(pixels, axis=0)
    ys = np.nonzero(mask)[0]
    top, bottom = ys.min(), max(ys.max(), ys.min() + 1)
    paint = rgba[:, :, :3].astype(np.float32)
    for y in range(top, bottom + 1):
        factor = 1.0 - shade * ((y - top) / (bottom - top) - 0.5)
        paint[y] = np.clip(color * factor, 0, 255)
    soft = np.clip(ndimage.gaussian_filter(mask.astype(np.float32), 1.3) * 1.15, 0, 1)[:, :, None]
    out = rgba.copy()
    out[:, :, :3] = np.clip(paint * soft + rgba[:, :, :3] * (1 - soft), 0, 255).astype(np.uint8)
    out[mask, 3] = 255
    return out


def _fill_columns_from_below(rgba: np.ndarray, mask: np.ndarray, gap: int = 3) -> np.ndarray:
    """Boca fechada sobre boca aberta: cada coluna recebe a pele logo abaixo dela (mantém a sombra do queixo)."""
    out = rgba.astype(np.float32)
    h = rgba.shape[0]
    xs = np.nonzero(mask.any(axis=0))[0]
    colors = np.zeros((rgba.shape[1], 3), dtype=np.float32)
    for x in xs:
        bottom = np.nonzero(mask[:, x])[0].max()
        y = min(h - 1, bottom + gap)
        while y < h - 1 and out[y, x, :3].max() < 90:
            y += 1
        colors[x] = out[y, x, :3]
    colors[xs] = ndimage.uniform_filter1d(colors[xs], size=21, axis=0, mode="nearest")
    for x in xs:
        out[mask[:, x], x, :3] = colors[x]
    blurred = ndimage.gaussian_filter(out[:, :, :3], sigma=(3.0, 3.0, 0))
    soft = ndimage.gaussian_filter(mask.astype(np.float32), 1.2)[:, :, None]
    out[:, :, :3] = blurred * soft + out[:, :, :3] * (1 - soft)
    return np.clip(np.rint(out), 0, 255).astype(np.uint8)


def _stroke(rgba: np.ndarray, points: list[Point], color: tuple[int, int, int], width: float,
            *, smooth: bool = True) -> np.ndarray:
    layer, draw = _layer(rgba.shape[:2])
    line = _smooth(points) if smooth else points
    w = max(1, int(round(width * _SS)))
    draw.line(_scaled(line), fill=(*color, 255), width=w, joint="curve")
    r = w / 2
    for x, y in (_scaled(line)[0], _scaled(line)[-1]):
        draw.ellipse([x - r, y - r, x + r, y + r], fill=(*color, 255))
    return _composite(rgba, layer)


def _blob(rgba: np.ndarray, points: list[Point], fill: tuple[int, int, int], outline: tuple[int, int, int],
          width: float, *, tongue: tuple[int, int, int] | None = None) -> np.ndarray:
    """Boca aberta pintada: forma escura com contorno e, se couber, língua no fundo."""
    layer, draw = _layer(rgba.shape[:2])
    shape = _scaled(_smooth([*points, points[0]], 6))
    draw.polygon(shape, fill=(*fill, 255))
    if tongue is not None:
        xs = [p[0] for p in shape]
        ys = [p[1] for p in shape]
        cx, bottom = (min(xs) + max(xs)) / 2, max(ys)
        tw, th = (max(xs) - min(xs)) * 0.30, (max(ys) - min(ys)) * 0.34
        if th > 2 * _SS:
            inner = Image.new("L", layer.size, 0)
            ImageDraw.Draw(inner).polygon(shape, fill=255)
            tongue_img = Image.new("RGBA", layer.size, (0, 0, 0, 0))
            ImageDraw.Draw(tongue_img).ellipse([cx - tw, bottom - th, cx + tw, bottom + th * 0.6], fill=(*tongue, 255))
            layer.paste(tongue_img, (0, 0), Image.composite(tongue_img, Image.new("RGBA", layer.size), inner))
            draw = ImageDraw.Draw(layer)
    draw.line(shape + [shape[0]], fill=(*outline, 255), width=max(1, int(round(width * _SS))), joint="curve")
    return _composite(rgba, layer)


def _squeeze_mouth(closed: np.ndarray, original: np.ndarray, mask: np.ndarray, top_curve: list[Point],
                   factor: float, outline: tuple[int, int, int], width: float) -> np.ndarray:
    """Meia abertura: comprime o interior original da boca contra o lábio de cima."""
    out = closed.copy()
    xs = np.nonzero(mask.any(axis=0))[0]
    cx = np.array([p[0] for p in top_curve], dtype=np.float32)
    cy = np.array([p[1] for p in top_curve], dtype=np.float32)
    lip: list[Point] = []
    for x in xs:
        rows = np.nonzero(mask[:, x])[0]
        top = float(np.interp(x, cx, cy))
        bottom = float(rows.max())
        if bottom - top < 1.5:
            continue
        new_bottom = top + (bottom - top) * factor
        for y in range(int(math.floor(top)), int(math.ceil(new_bottom)) + 1):
            src = int(round(top + (y - top) / max(factor, 1e-3)))
            src = min(max(src, 0), original.shape[0] - 1)
            if mask[src, x]:
                out[y, x, :3] = original[src, x, :3]
        lip.append((float(x), new_bottom))
    if len(lip) > 3:
        out = _stroke(out, lip[1:-1][:: max(1, len(lip) // 12)] + [lip[-2]], outline, width)
    return out


def _closed_eye(rgba: np.ndarray, center: Point, half_width: float, sag: float,
                color: tuple[int, int, int], width: float) -> np.ndarray:
    cx, cy = center
    return _stroke(rgba, [(cx - half_width, cy - sag * 0.3), (cx, cy + sag), (cx + half_width, cy - sag * 0.3)],
                   color, width)


# ─────────────────────────────── Desenho de cada rosto ───────────────────────────────


def paint_caju(img: np.ndarray) -> dict[str, np.ndarray]:
    line = (22, 12, 6)
    top = [(134, 116), (160, 123), (195, 125), (225, 121), (250, 111), (268, 99), (282, 87)]
    inner = [(136, 118), (160, 123), (190, 125), (220, 121), (245, 113), (262, 104), (275, 93), (283, 86),
             (281, 101), (271, 129), (256, 147), (240, 157), (215, 161), (190, 159), (170, 150), (155, 139),
             (143, 127)]
    mask = _poly_mask(img.shape[:2], inner)
    grown = ndimage.binary_dilation(mask, iterations=4)
    for x in range(img.shape[1]):  # não cobre o lábio de cima
        grown[: int(np.interp(x, [p[0] for p in top], [p[1] for p in top])), x] = False
    closed = _stroke(_fill_columns_from_below(img, grown), top, line, 4.6)

    eyes = closed_eyes = img
    for center, radius in (((148, 66), (36, 37)), ((258, 43), (30, 34))):
        closed_eyes = _fill_from_ring(closed_eyes, _ellipse_mask(img.shape[:2], center, radius), shade=0.18)
        closed_eyes = _closed_eye(closed_eyes, (center[0], center[1] + 4), radius[0] * 0.72, 11, line, 5.0)
    del eyes

    return {
        "closed": closed,
        "open_small": _squeeze_mouth(closed, img, mask, top, 0.34, line, 3.6),
        "open_mid": _squeeze_mouth(closed, img, mask, top, 0.66, line, 3.8),
        "open_wide": img,
        "round_o": _blob(closed, [(208, 124), (224, 138), (208, 154), (192, 138)], (112, 34, 36), line, 4.0,
                         tongue=(232, 110, 120)),
        "eyelid": closed_eyes,
    }


def paint_capivara(img: np.ndarray) -> dict[str, np.ndarray]:
    line = (44, 22, 14)
    teeth = _poly_mask(img.shape[:2], [(185, 97), (201, 96), (200, 108), (193, 110), (186, 108)])

    def opened(depth: float, half: float) -> np.ndarray:
        shape = [(182 - half, 101), (182, 100), (182 + half, 101), (182 + half * 0.55, 102 + depth),
                 (182, 103 + depth), (182 - half * 0.55, 102 + depth)]
        out = _blob(img, shape, (96, 30, 30), line, 2.0, tongue=(214, 106, 112))
        out[teeth] = img[teeth]  # os dentes ficam na frente
        return out

    closed_eyes = _fill_from_ring(img, _ellipse_mask(img.shape[:2], (126, 45), (10, 9)), min_light=120)
    closed_eyes = _closed_eye(closed_eyes, (126, 46), 8.5, 3.5, line, 2.6)
    return {
        "closed": img,
        "open_small": opened(3.5, 9),
        "open_mid": opened(6.5, 11),
        "open_wide": opened(10.0, 12),
        "round_o": opened(9.0, 7),
        "eyelid": closed_eyes,
    }


def paint_pipoca(img: np.ndarray) -> dict[str, np.ndarray]:
    line = (58, 24, 30)
    upper = [(5, 45), (20, 55), (40, 63), (55, 69), (70, 71), (90, 70), (105, 68), (115, 70)]
    lower = [(11, 95), (30, 97), (50, 97), (65, 95), (80, 90), (95, 83), (105, 75), (115, 70)]

    def beak(opening: float) -> np.ndarray:
        """Cobre o vão do bico com o rosa da mandíbula, deixando aberta só a fração `opening`."""
        fill = [(3, 46), *upper[1:], *reversed(lower[:-1]), (4, 72)]
        mask = _poly_mask(img.shape[:2], fill)
        out = img.copy()
        ys, xs = np.nonzero(mask)
        jaw = np.array([250, 196, 204], dtype=np.float32)
        shade = np.array([236, 172, 184], dtype=np.float32)
        t = np.clip((ys - 45) / 48.0, 0, 1)[:, None]
        out[ys, xs, :3] = np.clip(shade * (1 - t) + jaw * t, 0, 255).astype(np.uint8)
        out[ys, xs, 3] = 255
        if opening > 0.01:
            ux = [p[0] for p in upper]
            uy = [p[1] for p in upper]
            lx = [p[0] for p in lower]
            ly = [p[1] for p in lower]
            gap = [(x, float(np.interp(x, ux, uy)) + 1) for x in range(14, 112, 7)]
            floor = [(x, float(np.interp(x, ux, uy)) + 2
                      + (float(np.interp(x, lx, ly)) - float(np.interp(x, ux, uy))) * opening)
                     for x in range(105, 13, -7)]
            out = _blob(out, gap + floor, (136, 58, 70), line, 2.6, tongue=(226, 128, 132))
        out = _stroke(out, upper, line, 3.6)
        out = _stroke(out, [(6, 46), (3, 62), (4, 78), (11, 91)], line, 3.4)
        return out

    closed_eyes = _fill_from_ring(img, _ellipse_mask(img.shape[:2], (125, 56), (9, 10)), min_light=150)
    closed_eyes = _closed_eye(closed_eyes, (125, 57), 7.5, 4.0, line, 2.6)
    # Em repouso o boto sorri de bico aberto (desenho original); falando, o bico fecha e abre
    return {
        "closed": img,
        "open_small": beak(0.22),
        "open_mid": beak(0.55),
        "open_wide": img,
        "round_o": beak(0.55),
        "eyelid": closed_eyes,
    }


def paint_saci(img: np.ndarray) -> dict[str, np.ndarray]:
    line = (48, 18, 12)
    top = [(91, 104), (100, 108), (111, 110), (122, 108), (131, 104)]
    inner = [(91, 104), (100, 107), (111, 109), (122, 107), (131, 103), (129, 111), (123, 119), (113, 123),
             (103, 121), (96, 114)]
    mask = _poly_mask(img.shape[:2], inner)
    closed = _fill_columns_from_below(img, ndimage.binary_dilation(mask, iterations=3))
    closed = _stroke(closed, [(92, 106), (101, 112), (111, 114), (121, 112), (130, 105)], line, 2.6)
    def lens(depth: float, half: float, teeth: bool) -> np.ndarray:
        shape = [(111 - half, 107), (111, 109), (111 + half, 107), (111 + half * 0.55, 109 + depth),
                 (111, 110 + depth), (111 - half * 0.55, 109 + depth)]
        out = _blob(closed, shape, (84, 24, 22), line, 1.8, tongue=(214, 96, 92))
        if teeth:
            out = _stroke(out, [(111 - half + 4, 109.6), (111, 110.8), (111 + half - 4, 109.6)],
                          (250, 244, 236), 2.2)
        return out

    # O Saci sorri de olhos fechados: a "piscada" aperta os olhos de alegria (arcos mais grossos)
    squint = _closed_eye(img, (91.3, 83.5), 8.0, -2.6, line, 3.6)
    squint = _closed_eye(squint, (131.2, 80.6), 6.3, -2.8, line, 3.4)

    return {
        "closed": closed,
        "open_small": lens(4.5, 13, False),
        "open_mid": lens(9.0, 16, True),
        "open_wide": img,
        "round_o": _blob(closed, [(111, 106), (118, 113), (111, 121), (104, 113)], (96, 28, 26), line, 2.4,
                         tongue=(214, 96, 92)),
        "eyelid": squint,
    }


def paint_boi(img: np.ndarray) -> dict[str, np.ndarray]:
    line = (26, 16, 12)

    def opened(depth: float, half: float) -> np.ndarray:
        shape = [(283 - half, 163), (283, 162), (283 + half, 163), (283 + half * 0.6, 163 + depth),
                 (283, 164 + depth), (283 - half * 0.6, 163 + depth)]
        return _blob(img, shape, (92, 34, 36), line, 2.0, tongue=(208, 104, 108))

    closed_eyes = _fill_from_ring(img, _ellipse_mask(img.shape[:2], (244, 106), (10, 9)), ring=4, min_light=115)
    closed_eyes = _fill_from_ring(closed_eyes, _ellipse_mask(img.shape[:2], (296, 105), (6, 11)), min_light=40)
    closed_eyes = _closed_eye(closed_eyes, (244, 106), 10.0, 4.5, (16, 10, 8), 3.2)
    closed_eyes = _closed_eye(closed_eyes, (296, 107), 4.5, 3.0, (16, 10, 8), 2.6)
    return {
        "closed": img,
        "open_small": opened(3.0, 10),
        "open_mid": opened(6.0, 11),
        "open_wide": opened(9.5, 12),
        "round_o": opened(8.0, 7),
        "eyelid": closed_eyes,
    }


class Retouch:
    """Retoque em alta resolução numa janela da prancha; só os pixels tocados voltam, sem reamostrar o resto."""

    OUTLINE = (24, 12, 9)
    WHITE = (255, 255, 255)  # fundo da prancha: o recorte o descarta

    def __init__(self, sheet: np.ndarray, window: tuple[int, int, int, int], scale: int = 4):
        self.sheet, self.window, self.scale = sheet, window, scale
        x0, y0, x1, y1 = window
        self.patch = cv2.resize(sheet[y0:y1, x0:x1], None, fx=scale, fy=scale, interpolation=cv2.INTER_CUBIC)
        self.touched = np.zeros(self.patch.shape[:2], np.uint8)

    def _scaled(self, points: list[tuple[float, float]]) -> np.ndarray:
        return np.round((np.array(points, np.float64) - self.window[:2]) * self.scale).astype(np.int32)

    def area(self, points: list[tuple[float, float]]) -> np.ndarray:
        mask = np.zeros(self.patch.shape[:2], np.uint8)
        cv2.fillPoly(mask, [self._scaled(points)], 255, cv2.LINE_AA)
        return mask > 127

    def paint(self, mask: np.ndarray, color: tuple[int, int, int]) -> None:
        self.patch[mask] = color
        self.touched[mask] = 255

    def line(self, points: list[tuple[float, float]], width: float) -> None:
        for target, color in ((self.patch, self.OUTLINE), (self.touched, 255)):
            cv2.polylines(target, [self._scaled(points)], False, color, int(round(width * self.scale)), cv2.LINE_AA)

    def result(self) -> np.ndarray:
        x0, y0, x1, y1 = self.window
        size = (x1 - x0, y1 - y0)
        small = cv2.resize(self.patch, size, interpolation=cv2.INTER_AREA).astype(np.float32)
        weight = (cv2.resize(self.touched, size, interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0)[..., None]
        out = self.sheet.copy()
        blended = out[y0:y1, x0:x1].astype(np.float32) * (1.0 - weight) + small * weight
        out[y0:y1, x0:x1] = np.clip(np.round(blended), 0, 255).astype(np.uint8)
        return out


def remove_boi_udder(sheet: np.ndarray) -> np.ndarray:
    """A prancha desenhou um úbere no boi parado, mas é um boi: a barriga fecha e a perna de trás continua por baixo."""
    retouch = Retouch(sheet, (780, 655, 872, 720))
    udder = retouch.area([
        (813, 671), (822, 673.5), (834, 680), (846, 687), (850, 690.5), (846, 694), (838, 697), (837, 705),
        (832, 710), (827, 710), (815, 710), (809, 711), (805, 706), (803, 699), (802, 692), (802, 688),
        (805.5, 683), (809, 677)])
    belly_line = [(802.5, 688), (808, 690.5), (815, 692), (824, 692.5), (835, 692), (846, 690.8), (852, 690.8)]
    far_leg = [(823.5, 691), (826, 697), (829.5, 704), (833.5, 713), (836, 718)]
    above = retouch.area([(790, 660), (865, 660), (865, 690.8), *belly_line[::-1], (790, 688)])
    behind = retouch.area([*far_leg, (852, 718), (852, 690), (823.5, 690)])
    retouch.paint(udder & above, (62, 52, 47))  # sombra da barriga logo acima
    retouch.paint(udder & ~above, Retouch.WHITE)
    retouch.paint(udder & ~above & behind, (77, 68, 63))  # a perna que o úbere escondia
    retouch.line(belly_line, 3.2)
    retouch.line(far_leg, 3.2)
    return retouch.result()


def remove_saci_second_leg(sheet: np.ndarray) -> np.ndarray:
    """O Saci-Pererê tem uma perna só (como na figurinha e no minijogo); a prancha desenhou uma segunda, dobrada."""
    retouch = Retouch(sheet, (112, 645, 226, 725))
    hem = [(171.5, 667), (177, 670), (181, 668.5), (185, 673), (186.5, 677.5), (193, 677.5), (199, 675.5),
           (201, 681.5), (205, 685), (209, 685), (212, 681)]
    retouch.paint(retouch.area([
        (120, 650), (162, 652), *hem, (212.5, 690), (212, 700), (209, 710), (206, 719), (120, 719)]), Retouch.WHITE)
    retouch.line(hem, 2.4)
    return retouch.result()


# ─────────────────────────────── Especificação dos rigs ───────────────────────────────


@dataclass(frozen=True)
class Ellipse:
    """Região (no recorte, em px) que segue um osso, com transição suave até 1,6x o raio."""
    bone: str
    cx: float
    cy: float
    rx: float
    ry: float


@dataclass(frozen=True)
class Pose:
    name: str                       # "calm" ou "fest"
    sheet: str                      # prefixo do arquivo em docs/toons
    box: tuple[int, int, int, int]  # janela na prancha
    size: tuple[int, int]           # tamanho esperado do recorte (se mudar, revisar coordenadas)
    anchor_x: float                 # x dos pés no recorte
    method: str = "white"           # "white" (fundo branco) ou "outline" (contorno preto)
    cut_args: dict[str, Any] = field(default_factory=dict)
    fix: Callable[[np.ndarray], np.ndarray] | None = None  # retoque na prancha antes do recorte


@dataclass(frozen=True)
class HostSpec:
    id: str
    height: float                    # altura lógica da pose calma
    calm: Pose
    fest: Pose | None
    fest_expressions: tuple[str, ...]
    # Perfil vertical dos pesos: (v = y/altura do recorte, raiz, tronco, cabeça)
    profile: tuple[tuple[float, float, float, float], ...]
    pivots: dict[str, tuple[float, float]]   # ossos em px do recorte calmo
    regions: tuple[Ellipse, ...]
    face_box: tuple[int, int, int, int]      # cabeça (piscada)
    mouth_box: tuple[int, int, int, int]
    paint: Any
    poses: dict[str, dict[str, float]]
    motion_gesture: dict[str, float]


HOSTS: tuple[HostSpec, ...] = (
    HostSpec(
        id="host_caju",
        height=150.0,
        calm=Pose("calm", "anfitrioes_das_ilhas", (150, 500, 640, 1090), (429, 489), 200, "outline"),
        fest=None,
        fest_expressions=(),
        profile=((0.0, 0, 0, 1), (0.36, 0, 0, 1), (0.47, 0, 0.7, 0.3), (0.60, 0, 1, 0), (0.74, 0.45, 0.55, 0),
                 (0.87, 0.9, 0.1, 0), (1.0, 1, 0, 0)),
        pivots={"torso": (200, 330), "head": (205, 200), "arm": (278, 222), "flair": (205, 100)},
        regions=(Ellipse("arm", 392, 212, 62, 48),),
        face_box=(84, 0, 318, 170),
        mouth_box=(124, 76, 296, 172),
        paint=paint_caju,
        poses={"Speaking": {"arm": -9, "head": 2}, "Encouraging": {"arm": -16, "head": -4},
               "Victory": {"arm": -24, "head": -5, "torso": -2}, "GentleDoubt": {"head": 6},
               "ComicStartle": {"arm": -20, "head": -6, "torso": 3}},
        motion_gesture={"arm": 10},
    ),
    HostSpec(
        id="host_capivara",
        height=166.0,
        calm=Pose("calm", "Prancha C3 (Kit NPCs", (95, 415, 372, 780), (241, 343), 132),
        fest=Pose("fest", "Prancha C3 (Kit NPCs", (374, 415, 672, 780), (268, 346), 128),
        fest_expressions=("Victory", "ComicStartle"),
        profile=((0.0, 0, 0, 1), (0.34, 0, 0, 1), (0.45, 0, 0.75, 0.25), (0.62, 0.05, 0.95, 0),
                 (0.80, 0.5, 0.5, 0), (0.92, 0.95, 0.05, 0), (1.0, 1, 0, 0)),
        pivots={"torso": (135, 240), "head": (135, 118), "arm": (170, 165), "flair": (135, 60)},
        regions=(),
        face_box=(66, 6, 222, 122),
        mouth_box=(160, 90, 210, 124),
        paint=paint_capivara,
        poses={"Speaking": {"head": 2}, "Encouraging": {"head": -4}, "Victory": {"head": -5, "torso": -3},
               "GentleDoubt": {"head": 6}, "ComicStartle": {"head": -5, "torso": 3}},
        motion_gesture={"head": 3},
    ),
    HostSpec(
        id="host_pipoca",
        height=118.0,
        calm=Pose("calm", "Prancha C4 (Kit NPCs", (420, 480, 725, 773), (297, 221), 150, "white",
                  {"keep_frac": 0.0005}),
        fest=Pose("fest", "Prancha C4 (Kit NPCs", (90, 440, 420, 790), (308, 303), 135, "white",
                  {"keep_frac": 0.0005}),
        fest_expressions=("Victory", "ComicStartle"),
        profile=((0.0, 0, 0, 1), (0.46, 0, 0, 1), (0.60, 0, 0.8, 0.2), (0.70, 0.3, 0.7, 0),
                 (0.82, 1, 0, 0), (1.0, 1, 0, 0)),
        pivots={"torso": (155, 165), "head": (150, 100), "arm": (200, 150), "flair": (260, 100)},
        regions=(),
        face_box=(0, 0, 184, 110),
        mouth_box=(0, 36, 122, 100),
        paint=paint_pipoca,
        poses={"Speaking": {"head": -3}, "Encouraging": {"head": -6}, "Victory": {"torso": -4},
               "GentleDoubt": {"head": 6}, "ComicStartle": {"torso": 5}},
        motion_gesture={"head": 4},
    ),
    HostSpec(
        id="host_saci",
        height=170.0,
        calm=Pose("calm", "Prancha C5 (Kit NPCs", (100, 395, 350, 800), (224, 372), 115, "white",
                  {"keep_frac": 0.02, "holes": ((85, 206),)}, remove_saci_second_leg),
        fest=None,
        fest_expressions=(),
        profile=((0.0, 0, 0, 1), (0.34, 0, 0, 1), (0.43, 0, 0.8, 0.2), (0.60, 0.05, 0.95, 0),
                 (0.75, 0.6, 0.4, 0), (0.86, 1, 0, 0), (1.0, 1, 0, 0)),
        pivots={"torso": (112, 230), "head": (112, 135), "arm": (150, 148), "flair": (78, 40)},
        regions=(Ellipse("arm", 196, 100, 30, 48), Ellipse("flair", 30, 68, 30, 30)),
        face_box=(34, 0, 166, 134),
        mouth_box=(84, 96, 138, 128),
        paint=paint_saci,
        poses={"Speaking": {"arm": -8, "head": 2, "flair": 6}, "Encouraging": {"arm": -16, "head": -4, "flair": -10},
               "Victory": {"arm": -22, "head": -5, "torso": -3, "flair": -14}, "GentleDoubt": {"head": 7, "flair": 8},
               "ComicStartle": {"arm": -20, "head": -6, "flair": -18}},
        motion_gesture={"arm": 12, "flair": 8},
    ),
    HostSpec(
        id="host_boibumba",
        height=150.0,
        calm=Pose("calm", "Prancha C5 (Kit NPCs", (705, 395, 1040, 800), (332, 335), 180, "white",
                  {"shadow_from": 0.68}, remove_boi_udder),
        fest=Pose("fest", "Prancha C5 (Kit NPCs", (1045, 395, 1345, 800), (264, 368), 140),
        fest_expressions=("Encouraging", "Victory", "ComicStartle"),
        profile=((0.0, 0, 1, 0), (0.55, 0, 1, 0), (0.70, 0.45, 0.55, 0), (0.82, 1, 0, 0), (1.0, 1, 0, 0)),
        pivots={"torso": (170, 215), "head": (232, 150), "arm": (250, 250), "flair": (210, 50)},
        regions=(Ellipse("head", 262, 108, 66, 72),),
        face_box=(196, 40, 328, 186),
        mouth_box=(258, 154, 310, 184),
        paint=paint_boi,
        poses={"Speaking": {"head": -4}, "Encouraging": {"head": -5}, "Victory": {"head": -6, "torso": -3},
               "GentleDoubt": {"head": 6}, "ComicStartle": {"head": -8}},
        motion_gesture={"head": 4},
    ),
)


# ─────────────────────────────── Malhas e pesos ───────────────────────────────

BONE_ORDER = ("root", "torso", "head", "arm", "flair")
BONE_PARENT = {"root": -1, "torso": 0, "head": 1, "arm": 1, "flair": 2}


def _profile_weights(spec: HostSpec, v: float) -> dict[str, float]:
    keys = [p[0] for p in spec.profile]
    return {name: float(np.interp(v, keys, [p[i] for p in spec.profile]))
            for i, name in ((1, "root"), (2, "torso"), (3, "head"))}


def vertex_weights(spec: HostSpec, pose: Pose, cx: float, cy: float) -> list[list[float]]:
    """Pesos de um vértice na posição (cx, cy) do recorte da pose (no máximo 4 ossos)."""
    if pose.name == "calm":
        fx1, fy1, fx2, fy2 = spec.face_box
        if fx1 - 1 <= cx <= fx2 + 1 and fy1 - 1 <= cy <= fy2 + 1:
            return [[BONE_ORDER.index("head"), 1.0]]
    w = _profile_weights(spec, cy / pose.size[1])
    if pose.name == "calm":
        for region in spec.regions:
            r = math.hypot((cx - region.cx) / region.rx, (cy - region.cy) / region.ry)
            m = 1.0 if r <= 1.0 else max(0.0, 1.0 - (r - 1.0) / 0.6)
            if m > 0:
                w = {k: value * (1 - m) for k, value in w.items()}
                w[region.bone] = w.get(region.bone, 0.0) + m
    elif spec.id == "host_boibumba":
        # Na pose em pé o boi balança inteiro: tronco em cima, pés no chão
        v = cy / pose.size[1]
        head = float(np.interp(v, [0.0, 0.45, 0.58], [1.0, 1.0, 0.0]))
        root = float(np.interp(v, [0.66, 0.90], [0.0, 1.0]))
        w = {"root": root, "torso": max(0.0, 1.0 - head - root), "head": head}
    items = sorted(((BONE_ORDER.index(k), value) for k, value in w.items() if value > 0.001),
                   key=lambda kv: -kv[1])[:4]
    total = sum(value for _, value in items)
    return [[bone, round(value / total, 4)] for bone, value in sorted(items)]


@dataclass(frozen=True)
class Placement:
    """Onde o recorte cai no mundo lógico do rig (pés em (0, 0), y para cima é negativo)."""
    x0: int
    y0: int
    w: int
    h: int
    k: float          # unidades lógicas por px do recorte
    off_x: float      # px do master onde começa o recorte
    off_y: float

    def to_logical(self, cx: float, cy: float) -> tuple[float, float]:
        return (self.x0 + (self.off_x + cx * self.k * MASTER_SCALE) / MASTER_SCALE,
                self.y0 + (self.off_y + cy * self.k * MASTER_SCALE) / MASTER_SCALE)

    def to_cut(self, x: float, y: float) -> tuple[float, float]:
        return (((x - self.x0) * MASTER_SCALE - self.off_x) / (self.k * MASTER_SCALE),
                ((y - self.y0) * MASTER_SCALE - self.off_y) / (self.k * MASTER_SCALE))


def place(pose: Pose, k: float) -> Placement:
    cw, ch = pose.size
    x0 = -int(math.ceil(pose.anchor_x * k)) - 1
    w = int(math.ceil((cw - pose.anchor_x) * k)) + 1 - x0
    h = int(math.ceil(ch * k)) + 2
    w += w % 2
    h += h % 2
    off_x = (-x0 - pose.anchor_x * k) * MASTER_SCALE
    off_y = h * MASTER_SCALE - ch * k * MASTER_SCALE  # base do recorte = base da caixa (pés no chão)
    return Placement(x0, -h, w, h, k, off_x, off_y)


def render_master(img: np.ndarray, pl: Placement) -> np.ndarray:
    """Reamostra o recorte para o master 2x (alfa pré-multiplicado, sem halos)."""
    scale = pl.k * MASTER_SCALE
    rgba = img.astype(np.float32)
    alpha = rgba[:, :, 3:4] / 255.0
    premult = np.dstack([rgba[:, :, :3] * alpha, rgba[:, :, 3:4]])
    matrix = np.array([[scale, 0, pl.off_x + 0.5 * scale - 0.5], [0, scale, pl.off_y + 0.5 * scale - 0.5]],
                      dtype=np.float32)
    if scale < 0.8:  # reduzindo muito: filtra antes para não serrilhar
        premult = cv2.GaussianBlur(premult, (0, 0), 0.35 / scale)
    out = cv2.warpAffine(premult, matrix, (pl.w * MASTER_SCALE, pl.h * MASTER_SCALE),
                         flags=cv2.INTER_CUBIC, borderMode=cv2.BORDER_CONSTANT, borderValue=(0, 0, 0, 0))
    a = np.clip(out[:, :, 3:4], 0, 255)
    rgb = np.where(a > 0.5, out[:, :, :3] * 255.0 / np.maximum(a, 0.5), 0)
    result = np.dstack([np.clip(rgb, 0, 255), a[:, :, 0]])
    result = np.rint(result).astype(np.uint8)
    result[result[:, :, 3] < 3] = 0
    return result


def _snap(values: list[float], targets: list[float]) -> list[float]:
    """Move a linha interna mais próxima para cada alvo (as bordas do rosto viram linhas da malha)."""
    out = list(values)
    taken: set[int] = set()
    for target in targets:
        if not out[0] < target < out[-1]:
            continue
        free = [i for i in range(1, len(out) - 1) if i not in taken]
        if not free:
            break
        best = min(free, key=lambda i: abs(out[i] - target))
        out[best] = target
        taken.add(best)
    return sorted(out)


def grid_mesh(spec: HostSpec, pose: Pose, pl: Placement, mesh_id: str, region: str,
              cols: int, rows_v: list[float]) -> dict[str, Any]:
    verts: list[float] = []
    uvs: list[float] = []
    weights: list[list[list[float]]] = []
    ch = pose.size[1]
    ys = []
    for v in rows_v:
        if v <= 0.0:
            ys.append(float(pl.y0))
        elif v >= 1.0:
            ys.append(0.0)
        else:
            ys.append(pl.to_logical(0, v * ch)[1])
    xs = [pl.x0 + pl.w * c / cols for c in range(cols + 1)]
    if pose.name == "calm":
        fx1, fy1, fx2, fy2 = spec.face_box
        xs = _snap(xs, [pl.to_logical(fx1, 0)[0], pl.to_logical(fx2, 0)[0]])
        ys = _snap(ys, [pl.to_logical(0, fy2)[1]])
    for y in ys:
        for x in xs:
            u = (x - pl.x0) / pl.w
            verts.extend([round(x, 3), round(y, 3)])
            uvs.extend([round(u, 4), round((y - pl.y0) / pl.h, 4)])
            cx, cy = pl.to_cut(x, y)
            weights.append(vertex_weights(spec, pose, cx, min(max(cy, 0.0), float(ch))))
    tris: list[int] = []
    stride = cols + 1
    for r in range(len(rows_v) - 1):
        for c in range(cols):
            i0 = r * stride + c
            tris.extend([i0, i0 + 1, i0 + stride, i0 + 1, i0 + stride + 1, i0 + stride])
    return {"id": mesh_id, "regionId": region, "vertices": verts, "uvs": uvs, "triangles": tris, "weights": weights}


def patch_mesh(mesh_id: str, region: str, rect: tuple[float, float, float, float], bone: int) -> dict[str, Any]:
    x1, y1, x2, y2 = rect
    return {
        "id": mesh_id, "regionId": region,
        "vertices": [x1, y1, x2, y1, x1, y2, x2, y2],
        "uvs": [0.0, 0.0, 1.0, 0.0, 0.0, 1.0, 1.0, 1.0],
        "triangles": [0, 1, 2, 1, 3, 2],
        "weights": [[[bone, 1.0]]] * 4,
    }


def patch_crop(pl: Placement, box: tuple[int, int, int, int]) -> tuple[tuple[int, int, int, int], tuple[float, ...]]:
    """Janela do recorte -> (janela em px do master, retângulo lógico), alinhada em px pares."""
    x1, y1, x2, y2 = box
    scale = pl.k * MASTER_SCALE
    mx0 = max(0, int(math.floor((pl.off_x + x1 * scale) / 4.0)) * 4)
    my0 = max(0, int(math.floor((pl.off_y + y1 * scale) / 4.0)) * 4)
    mx1 = min(pl.w * MASTER_SCALE, int(math.ceil((pl.off_x + x2 * scale) / 4.0)) * 4)
    my1 = min(pl.h * MASTER_SCALE, int(math.ceil((pl.off_y + y2 * scale) / 4.0)) * 4)
    rect = (pl.x0 + mx0 / MASTER_SCALE, pl.y0 + my0 / MASTER_SCALE,
            pl.x0 + mx1 / MASTER_SCALE, pl.y0 + my1 / MASTER_SCALE)
    return (mx0, my0, mx1, my1), rect


def patch_image(master: np.ndarray, base: np.ndarray, window: tuple[int, int, int, int], *,
                only_changes: bool = False) -> np.ndarray:
    """Retalho só com o que é opaco no corpo ou mudou na pintura (evita escurecer a borda desenhada 2x).

    Com ``only_changes`` guarda apenas o que a pintura alterou: a pálpebra é desenhada por cima da boca.
    """
    mx0, my0, mx1, my1 = window
    part = master[my0:my1, mx0:mx1].copy()
    under = base[my0:my1, mx0:mx1]
    changed = np.abs(part.astype(np.int16) - under.astype(np.int16)).max(axis=2) > 6
    if only_changes:
        changed = ndimage.binary_dilation(changed, iterations=2)
        keep = changed & (part[:, :, 3] > 0)
    else:
        keep = (under[:, :, 3] >= 250) | (changed & (part[:, :, 3] > 0))
    part[~keep] = 0
    return part


def rows_for(spec: HostSpec, count: int) -> list[float]:
    """Linhas da malha: as fronteiras do perfil de pesos e subdivisões nas faixas mais largas."""
    rows = sorted({p[0] for p in spec.profile})
    while len(rows) < count:
        gaps = [(rows[i + 1] - rows[i], i) for i in range(len(rows) - 1)]
        _, i = max(gaps)
        rows.insert(i + 1, round((rows[i] + rows[i + 1]) / 2, 4))
    return rows


def lite_rows_for(spec: HostSpec) -> list[float]:
    keys = [p[0] for p in spec.profile]
    return sorted({0.0, keys[1], keys[len(keys) // 2 + 1], 1.0})


# ─────────────────────────────── Construção ───────────────────────────────


def build_host(spec: HostSpec) -> tuple[dict[str, Any], dict[str, np.ndarray], dict[str, Any]]:
    atlas_context = f"{spec.id}_rig"
    art_dir = REPO_ROOT / "assets" / "art" / "characters" / spec.id / "rig"
    export_dir = REPO_ROOT / "art" / f"export_{atlas_context}" / "2x"
    job_path = REPO_ROOT / "art" / "jobs" / f"{atlas_context}.job.json"
    ensure_safe_dir(art_dir, REPO_ROOT)
    ensure_safe_dir(export_dir, REPO_ROOT)

    poses = [spec.calm] + ([spec.fest] if spec.fest else [])
    cuts: dict[str, np.ndarray] = {}
    sources: dict[str, str] = {}
    for pose in poses:
        path = find_sheet(pose.sheet)
        sheet, sha = decode_sheet_rgb(path)
        sources[path.relative_to(REPO_ROOT).as_posix()] = sha
        if pose.fix is not None:
            sheet = pose.fix(sheet)
        cut = cut_outline(sheet, pose.box) if pose.method == "outline" else cut_white(sheet, pose.box, **pose.cut_args)
        size = (cut.shape[1], cut.shape[0])
        if size != pose.size:
            raise HostRigError(f"{spec.id}/{pose.name}: recorte {size} difere do esperado {pose.size}; revise o rosto.")
        cuts[pose.name] = cut

    k = spec.height / spec.calm.size[1]
    placements = {pose.name: place(pose, k) for pose in poses}
    pl = placements["calm"]
    base = render_master(cuts["calm"], pl)
    painted = spec.paint(cuts["calm"])

    images: dict[str, np.ndarray] = {f"chr_{spec.id}_calm": base}
    if spec.fest:
        images[f"chr_{spec.id}_fest"] = render_master(cuts["fest"], placements["fest"])

    face_window, face_rect = patch_crop(pl, spec.face_box)
    mouth_window, mouth_rect = patch_crop(pl, spec.mouth_box)
    images[f"chr_{spec.id}_face"] = patch_image(base, base, face_window)
    images[f"chr_{spec.id}_eyelid"] = patch_image(render_master(painted["eyelid"], pl), base, face_window,
                                                  only_changes=True)
    for level in LIP_LEVELS:
        images[f"chr_{spec.id}_mouth_{level}"] = patch_image(render_master(painted[level], pl), base, mouth_window)

    bones = []
    for name in BONE_ORDER:
        if name == "root":
            bind = (0.0, 0.0)
        else:
            bind = pl.to_logical(*spec.pivots[name])
        bones.append({"id": name, "parent": BONE_PARENT[name], "bind": [round(bind[0], 2), round(bind[1], 2)]})
    head = BONE_ORDER.index("head")

    two_poses = spec.fest is not None
    cols, row_count = (7, 10) if two_poses else (8, 11)
    meshes = [
        grid_mesh(spec, spec.calm, pl, "body", f"chr_{spec.id}_calm", cols, rows_for(spec, row_count)),
        grid_mesh(spec, spec.calm, pl, "body_q", f"chr_{spec.id}_calm", 3, lite_rows_for(spec)),
    ]
    if spec.fest:
        fest_pl = placements["fest"]
        meshes += [
            grid_mesh(spec, spec.fest, fest_pl, "fest", f"chr_{spec.id}_fest", cols, rows_for(spec, row_count)),
            grid_mesh(spec, spec.fest, fest_pl, "fest_q", f"chr_{spec.id}_fest", 3, lite_rows_for(spec)),
        ]
    meshes += [
        patch_mesh("face", f"chr_{spec.id}_face", face_rect, head),
        patch_mesh("mouth", f"chr_{spec.id}_mouth_closed", mouth_rect, head),
    ]

    torso_attachments = {"calm": {"mesh": "body", "liteMesh": "body_q", "region": f"chr_{spec.id}_calm"}}
    if spec.fest:
        torso_attachments["fest"] = {"mesh": "fest", "liteMesh": "fest_q", "region": f"chr_{spec.id}_fest"}
    slots = [
        {"id": "torso", "order": 10, "attachments": torso_attachments},
        {"id": "head", "order": 20, "attachments": {"calm": {"mesh": "face", "region": f"chr_{spec.id}_face"}}},
        {"id": "mouth", "order": 30, "attachments": {
            level: {"mesh": "mouth", "region": f"chr_{spec.id}_mouth_{level}"} for level in LIP_LEVELS}},
        {"id": "eyelid", "order": 40, "attachments": {"closed": {"mesh": "face", "region": f"chr_{spec.id}_eyelid"}}},
    ]

    states: dict[str, dict[str, str]] = {}
    for expression in EXPRESSIONS:
        if expression in spec.fest_expressions:
            states[expression] = {"torso": "fest"}
            continue
        mouth = "lip"
        if expression == "Victory":
            mouth = "lip:open_wide"
        elif expression == "ComicStartle":
            mouth = "lip:round_o"
        states[expression] = {"torso": "calm", "head": "calm", "mouth": mouth}

    rig_doc = {
        "schemaVersion": 1,
        "rigId": spec.id,
        "driver": "poses",
        "atlasContext": atlas_context,
        "boneCount": len(bones),
        "bones": bones,
        "roles": {"root": "root", "chest": "torso", "head": "head"},
        "motion": {
            "breath": ["torso"],
            "breathLite": ["torso"],
            "breathScale": 2.0,
            "hopScale": 3.6,
            "chestLeanGain": 0.45,
            "headTiltGain": 0.7,
            "gesture": spec.motion_gesture,
            "gestureFrequency": 7.0,
            "poseHalfLifeSeconds": 0.11,
        },
        "lipSync": {
            "slot": "mouth",
            "levels": [
                {"attachment": "closed"},
                {"attachment": "open_small", "open": 0.14, "close": 0.08},
                {"attachment": "open_mid", "open": 0.34, "close": 0.24},
                {"attachment": "open_wide", "open": 0.56, "close": 0.44},
                {"attachment": "round_o", "open": 0.80, "close": 0.68},
            ],
        },
        "blink": {"slot": "eyelid", "attachment": "closed", "whenHead": ["calm"]},
        "poses": spec.poses,
        "hitSlots": ["torso"],
        "tierVertexBudget": TIER_VERTEX_BUDGET,
        "slots": slots,
        "states": states,
        "clips": [
            {"id": "idle", "expression": "Neutral", "loop": True},
            {"id": "greet", "expression": "Encouraging", "trigger": "manual", "durationSeconds": 2.2},
            {"id": "speak", "expression": "Speaking", "trigger": "manual", "whileSpeaking": True, "maxSeconds": 8.0},
            {"id": "react", "expression": "ComicStartle", "trigger": "tap", "durationSeconds": 1.3},
            {"id": "celebrate", "expression": "Victory", "trigger": "manual", "durationSeconds": 1.8},
        ],
        "meshes": meshes,
    }

    total_verts = sum(len(m["vertices"]) // 2 for m in meshes)
    if total_verts > MAX_RIG_VERTICES:
        raise HostRigError(f"Rig '{spec.id}' excede {MAX_RIG_VERTICES} vértices: {total_verts}.")

    drawings: list[dict[str, Any]] = []
    masters: list[dict[str, Any]] = []
    for region_id, image in images.items():
        logical_w, logical_h = image.shape[1] // MASTER_SCALE, image.shape[0] // MASTER_SCALE
        master_file = art_dir / f"{region_id}.png"
        sha = save_png_atomic(master_file, image)
        save_png_atomic(export_dir / f"{region_id}@2x.png", image)
        drawings.append({"id": region_id, "width": logical_w, "height": logical_h,
                         "pivot_x": round(logical_w / 2.0, 2), "pivot_y": round(logical_h / 2.0, 2),
                         "sockets": [], "rects": []})
        masters.append({"regionId": region_id, "masterPath": master_file.relative_to(REPO_ROOT).as_posix(),
                        "logicalSize": [logical_w, logical_h], "masterSize": [image.shape[1], image.shape[0]],
                        "sha256": sha})

    # Remove sobras de construções anteriores (peças do boneco antigo) para não confundir o empacotador
    for folder, suffix in ((art_dir, ".png"), (export_dir, "@2x.png")):
        for old in folder.glob(f"chr_{spec.id}_*{suffix}"):
            if old.name[: -len(suffix)] not in images:
                check_no_symlink_chain(old, REPO_ROOT)
                old.unlink()

    rig_path = art_dir / f"{spec.id}.rig.json"
    rig_text = json.dumps(rig_doc, indent=1, ensure_ascii=False) + "\n"
    atomic_write_text(rig_path, rig_text)
    atomic_write_text(job_path, json.dumps(
        {"schema_version": 1, "context": atlas_context, "variants": [], "drawings": drawings, "clips": []},
        indent=2, ensure_ascii=False) + "\n")

    first_source = next(iter(sources))
    provenance = {
        "hostId": spec.id,
        "atlasContext": atlas_context,
        "sourceRelPath": first_source,
        "sourceSha256": sources[first_source],
        "sources": sources,
        "rigPath": rig_path.relative_to(REPO_ROOT).as_posix(),
        "rigSha256": sha256_bytes(rig_text.encode("utf-8")),
        "jobPath": job_path.relative_to(REPO_ROOT).as_posix(),
        "boneCount": len(bones),
        "totalVertices": total_verts,
        "regionCount": len(drawings),
        "masters": masters,
    }
    return provenance, images, rig_doc


# ─────────────────────────────── Prancha de contato ───────────────────────────────


def render_preview(rig: dict[str, Any], images: dict[str, np.ndarray], state: str, *, mouth: str | None = None,
                   blink: bool = False) -> np.ndarray:
    """Montagem estática em 2x do estado (sem deformação), para inspeção."""
    canvas = np.zeros((440, 460, 4), dtype=np.uint8)
    canvas[:, :, :3] = (244, 240, 232)
    canvas[:, :, 3] = 255
    meshes = {m["id"]: m for m in rig["meshes"]}
    chosen = rig["states"][state]
    for slot in sorted(rig["slots"], key=lambda s: s["order"]):
        sid = slot["id"]
        if sid == "eyelid":
            if not blink or "head" not in chosen:
                continue
            name = "closed"
        else:
            name = chosen.get(sid)
            if not name:
                continue
            if name == "lip":
                name = mouth or "closed"
            elif name.startswith("lip:"):
                name = mouth or name[4:]
        att = slot["attachments"][name]
        mesh = meshes[att["mesh"]]
        x, y = mesh["vertices"][0], mesh["vertices"][1]
        img = images[att["region"]]
        ox, oy = int(round(230 + x * MASTER_SCALE)), int(round(420 + y * MASTER_SCALE))
        x0, y0 = max(0, ox), max(0, oy)
        x1, y1 = min(460, ox + img.shape[1]), min(440, oy + img.shape[0])
        part = img[y0 - oy:y1 - oy, x0 - ox:x1 - ox].astype(np.float32)
        a = part[:, :, 3:4] / 255.0
        region = canvas[y0:y1, x0:x1, :3].astype(np.float32)
        canvas[y0:y1, x0:x1, :3] = np.clip(part[:, :, :3] * a + region * (1 - a), 0, 255).astype(np.uint8)
    canvas[420:422, :, :3] = (200, 80, 80)  # linha do chão
    return canvas


def pack_host_atlas(host_id: str) -> int:
    atlas_context = f"{host_id}_rig"
    cmd = ["dotnet", str(ATLAS_PACKER_DLL), "pack",
           "--job", str(REPO_ROOT / "art" / "jobs" / f"{atlas_context}.job.json"),
           "--exports", str(REPO_ROOT / "art" / f"export_{atlas_context}"),
           "--out", str(ATLAS_OUT_DIR), "--scales", "0.5,1,1.5,2", "--single-master-scale", "2"]
    # NUNCA passar --palette em rigs
    res = subprocess.run(cmd, cwd=str(REPO_ROOT), capture_output=True, text=True)
    if res.returncode != 0:
        raise HostRigError(f"AtlasPacker pack falhou para {atlas_context}:\n{res.stdout}\n{res.stderr}")
    val = subprocess.run(
        ["dotnet", str(ATLAS_PACKER_DLL), "validate", "--atlas", str(ATLAS_OUT_DIR / f"{atlas_context}.atlas.json"),
         "--deep"], cwd=str(REPO_ROOT), capture_output=True, text=True)
    if val.returncode != 0:
        raise HostRigError(f"AtlasPacker validate --deep falhou para {atlas_context}:\n{val.stdout}\n{val.stderr}")
    png_path = ATLAS_OUT_DIR / f"{atlas_context}@2x_0.png"
    return png_path.stat().st_size if png_path.exists() else 0


def main() -> int:
    parser = argparse.ArgumentParser(description="Constrói e empacota os rigs dos anfitriões das Ilhas 2–5.")
    parser.add_argument("--pack", action="store_true", help="Empacota em mestra única 2x truecolor e valida --deep.")
    parser.add_argument("--contact-sheet", action="store_true", help="Gera a prancha de contato dos estados.")
    args = parser.parse_args()

    records: list[dict[str, Any]] = []
    rows: list[np.ndarray] = []
    total_bytes = 0
    for spec in HOSTS:
        provenance, images, rig = build_host(spec)
        line = (f"[OK] {spec.id}: {provenance['regionCount']} regiões, {provenance['totalVertices']} vértices")
        if args.pack:
            size = pack_host_atlas(spec.id)
            provenance["packedAtlasBytes"] = size
            total_bytes += size
            line += f", atlas={size / 1024:.1f} KB"
        print(line)
        records.append(provenance)
        if args.contact_sheet:
            tiles = [render_preview(rig, images, "Neutral"),
                     render_preview(rig, images, "Neutral", blink=True),
                     render_preview(rig, images, "Speaking", mouth="open_small"),
                     render_preview(rig, images, "Speaking", mouth="open_wide"),
                     render_preview(rig, images, "ComicStartle"),
                     render_preview(rig, images, "Victory")]
            rows.append(np.concatenate(tiles, axis=1))

    atomic_write_text(PROVENANCE_PATH, json.dumps(
        {"schemaVersion": 1, "stage": "v0.4.0-alpha.7", "scope": "lote7_island_hosts_2_to_5",
         "paletteAllowed": False, "singleMasterScale": 2, "hosts": records},
        indent=2, ensure_ascii=False) + "\n")
    if rows:
        save_png_atomic(CONTACT_SHEET_PATH, np.concatenate(rows, axis=0))
        print(f"[CONTATO] {CONTACT_SHEET_PATH.relative_to(REPO_ROOT).as_posix()}")
    if args.pack:
        print(f"[TOTAL] 5 rigs truecolor @2x empacotados e validados --deep: {total_bytes / (1024 * 1024):.2f} MB")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except HostRigError as exc:
        print(f"[ERRO] {exc}", file=sys.stderr)
        sys.exit(2)
