#!/usr/bin/env python3
"""Lote 7/8 Pré-v1.0: Álbum de Figurinhas Completo (48 figurinhas + livro animado/VFX/medalhões)
e 8 Avatares Infantis + Selos de Coleção (PR-UI-04).

Lê exclusivamente fontes pré-v1.0 em assets/art/_inbox_raw/ (com confinamento de caminhos CWE-22,
recusa de links simbólicos e junções CWE-59, tetos de bytes e pixels CWE-400 e gravação atômica) e gera:

    assets/art/ui/album/                peças da casca do álbum, botões, livro, virada 6q e medalhões
    assets/art/vfx/album/               flipbooks de confete (12q), poeira dourada (6q), holo (6q) e brilhos
    assets/art/ui/stickers/             48 figurinhas colecionáveis recortadas (Nº 01 a Nº 48)
    assets/art/ui/avatars/              8 medalhões de avatar infantil, anel de seleção, bloqueado e 6 selos
    art/export_<ctx>/2x/<id>@2x.png     mestras únicas @2x para o AlphaKids.AtlasPacker
    art/jobs/<ctx>.job.json             jobs dos atlas: album_ui, album_vfx, album_stickers_p1..p4, avatars_ui
    src/AlphaKids.Game/Assets/Toon/atlas/album_ui.9slice.json
    art/manifest/lote7_album_profiles_provenance.json

Proibido ler ou promover qualquer ativo reservado para pós-v1.0 (chefes ou phase building).

Uso (na raiz do repositório):
    python -B tools/art_pipeline/promote_lote7_album_and_profiles.py
    python -B tools/art_pipeline/promote_lote7_album_and_profiles.py --contact-sheets
"""
from __future__ import annotations

import argparse
import hashlib
import io
import json
import math
import os
import stat
import sys
import tempfile
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

from album_art_fixes import compose_album_desk, peel_light_rim

cv2.setNumThreads(1)
if hasattr(cv2, "ocl"):
    cv2.ocl.setUseOpenCL(False)

REPO_ROOT = Path(__file__).resolve().parents[2]
INBOX_ROOT = "assets/art/_inbox_raw"
ALBUM_RAW = INBOX_ROOT + "/lote8_acervo_album_figurinhas_e_chefes_ilhas4a6/01_album_de_figurinhas_repaginacao_pre_v1"
ALBUM_UI_RAW = ALBUM_RAW + "/ui_livro_mesa_botoes_e_vfx"
ALBUM_MED_RAW = ALBUM_RAW + "/medalhoes_expressoes_protagonistas"
ALBUM_FIG_RAW = ALBUM_RAW + "/figurinhas_colecionaveis_01_a_48"
PR_UI_04A_RAW = (
    INBOX_ROOT
    + "/lote7_acervo_toons_fases_chefes_rigs_ui/03_ui_universal_9slice_botoes_album_avatares"
    + "/pr_ui_04_album_8_avatares_bau/pr_ui_04a_8_avatares_infantis_e_selos_colecao__b6fdb218730e2a67.jpeg"
)

# Pastas estritamente reservadas para pós-v1.0: nunca podem ser lidas por este script
FORBIDDEN_FRAGMENTS = (
    "07_chefes_de_ilha_rigs_veiculos_vfx",
    "02_chefes_ilhas_04_a_06_pos_v1_jogos_eletronicos",
    "06_phase_building_ilha01_praia",
)

MAX_SOURCE_BYTES = 48 * 1024 * 1024
MAX_OUTPUT_BYTES = 32 * 1024 * 1024
Image.MAX_IMAGE_PIXELS = 25_000_000

LOTE_ID = "lote7_album_profiles"
PROVENANCE_REL = "art/manifest/lote7_album_profiles_provenance.json"
ATLAS_REL = "src/AlphaKids.Game/Assets/Toon/atlas"

# Mapeamento canônico das 48 figurinhas (Nº 01–24 preservam 100% as chaves existentes do StickerCatalog)
STICKER_SPECS: list[tuple[int, str, str, str]] = [
    (1, "fig_arara_azul", "ui_sticker_01_arara_azul.png", "fig_01_arara_azul__b6394bb193b5e213.jpeg"),
    (2, "fig_tucano", "ui_sticker_02_tucano.png", "fig_02_tucano__c6a228c3c1c259bc.jpeg"),
    (3, "fig_onca_pintada", "ui_sticker_03_onca_pintada.png", "fig_03_onca_pintada__a6661b035987d2fc.jpeg"),
    (4, "fig_mico_leao", "ui_sticker_04_mico_leao.png", "fig_04_mico_leao_dourado__9bb0f7f26ec5b788.jpeg"),
    (5, "fig_boto", "ui_sticker_05_boto.png", "fig_05_boto_cor_de_rosa__c3677f3903fa79bc.jpeg"),
    (6, "fig_tatu_bola", "ui_sticker_06_tatu_bola.png", "fig_06_tatu_bola__c124bb634f0eeaed.jpeg"),
    (7, "fig_capivara", "ui_sticker_07_capivara.png", "fig_07_capivara__e0f8846ffb2a7bed.jpeg"),
    (8, "fig_jabuti", "ui_sticker_08_jabuti.png", "fig_08_jabuti__c011681b0a588666.jpeg"),
    (9, "fig_peixe_boi", "ui_sticker_09_peixe_boi.png", "fig_09_peixe_boi__b8133d28de1c830a.jpeg"),
    (10, "fig_tamandua", "ui_sticker_10_tamandua.png", "fig_10_tamandua_bandeira__9205ba2058c30ba5.jpeg"),
    (11, "fig_lobo_guara", "ui_sticker_11_lobo_guara.png", "fig_11_lobo_guara__9b1f2fcae3d84125.jpeg"),
    (12, "fig_preguica", "ui_sticker_12_preguica.png", "fig_12_bicho_preguica__fbb1b0a6d017fc9f.jpeg"),
    (13, "fig_saci", "ui_sticker_13_saci.png", "fig_13_saci_perere__6fb1eacf853d9630.jpeg"),
    (14, "fig_curupira", "ui_sticker_14_curupira.png", "fig_14_curupira__c6c2a8d180a0d68b.jpeg"),
    (15, "fig_iara", "ui_sticker_15_iara.png", "fig_15_iara__e9519b4e17652be4.jpeg"),
    (16, "fig_boitata", "ui_sticker_16_boitata.png", "fig_16_boitata__8c6a304cdb4e411d.jpeg"),
    (17, "fig_boi_bumba", "ui_sticker_17_boi_bumba.png", "fig_17_boi_bumba__10922597da4853b4.jpeg"),
    (18, "fig_caju", "ui_sticker_18_caju.png", "fig_18_caju__72471ba878b49959.jpeg"),
    (19, "fig_acai", "ui_sticker_19_acai.png", "fig_19_acai__ec97e654c18fc8c7.jpeg"),
    (20, "fig_pipa", "ui_sticker_20_pipa.png", "fig_20_pipa__1ef44ec555f1e24e.jpeg"),
    (21, "fig_peteca", "ui_sticker_21_peteca.png", "fig_21_peteca__31d902af8894ec37.jpeg"),
    (22, "fig_fogueira", "ui_sticker_22_fogueira.png", "fig_22_fogueira_junina__f371822c1dadb1b9.jpeg"),
    (23, "fig_sanfona", "ui_sticker_23_sanfona.png", "fig_23_sanfona__c7111e9b5b9813b0.jpeg"),
    (24, "fig_pao_de_queijo", "ui_sticker_24_pao_de_queijo.png", "fig_24_pao_de_queijo__ca562928e850f882.jpeg"),
    (25, "fig_cuica_de_couro", "ui_sticker_25_cuica_de_couro.png", "fig_25_cuica_de_couro__38991db9ed8d73a9.jpeg"),
    (26, "fig_maraca", "ui_sticker_26_maraca.png", "fig_26_maraca__8c07434b1d916313.jpeg"),
    (27, "fig_rabeca_do_sertao", "ui_sticker_27_rabeca_do_sertao.png", "fig_27_rabeca_do_sertao__26f41c0e7538656e.jpeg"),
    (28, "fig_coroa_do_fandango", "ui_sticker_28_coroa_do_fandango.png", "fig_28_coroa_do_fandango__a7cf59d6e1d15a0b.jpeg"),
    (29, "fig_lobo_guara_e_lobeira", "ui_sticker_29_lobo_guara_e_lobeira.png", "fig_29_lobo_guara_e_lobeira__f958cab91d2ac0ad.jpeg"),
    (30, "fig_chuveirinho_do_cerrado", "ui_sticker_30_chuveirinho_do_cerrado.png", "fig_30_chuveirinho_do_cerrado__02498bd0d874445e.jpeg"),
    (31, "fig_cacho_de_buriti", "ui_sticker_31_cacho_de_buriti.png", "fig_31_cacho_de_buriti__aa665a716093dcb2.jpeg"),
    (32, "fig_olho_dagua_do_sumidouro", "ui_sticker_32_olho_dagua_do_sumidouro.png", "fig_32_olho_dagua_do_sumidouro__5fb5af0862bfed11.jpeg"),
    (33, "fig_guara_vermelho", "ui_sticker_33_guara_vermelho.png", "fig_33_guara_vermelho__8b4dca3175f9c20e.jpeg"),
    (34, "fig_aratu_das_raizes", "ui_sticker_34_aratu_das_raizes.png", "fig_34_aratu_das_raizes__b341f242d3b48a17.jpeg"),
    (35, "fig_raizes_escora", "ui_sticker_35_raizes_escora.png", "fig_35_raizes_escora__84ec825f3be4822e.jpeg"),
    (36, "fig_tambor_da_mare_cheia", "ui_sticker_36_tambor_da_mare_cheia.png", "fig_36_tambor_da_mare_cheia__ee280d139be11ca5.jpeg"),
    (37, "fig_xique_xique_em_flor", "ui_sticker_37_xique_xique_em_flor.png", "fig_37_xique_xique_em_flor__a7ed2061283bb67e.jpeg"),
    (38, "fig_calango_do_lajedo", "ui_sticker_38_calango_do_lajedo.png", "fig_38_calango_do_lajedo__53dff63b945a4ccf.jpeg"),
    (39, "fig_cumbuca_de_alua", "ui_sticker_39_cumbuca_de_alua.png", "fig_39_cumbuca_de_alua__18c9b63cf28ac83a.jpeg"),
    (40, "fig_pedra_do_letreiro", "ui_sticker_40_pedra_do_letreiro.png", "fig_40_pedra_do_letreiro__7e1fcae536c5a617.jpeg"),
    (41, "fig_uirapuru_do_sub_bosque", "ui_sticker_41_uirapuru_do_sub_bosque.png", "fig_41_uirapuru_do_sub_bosque__79ce07c65e389c4b.jpeg"),
    (42, "fig_cipo_escada", "ui_sticker_42_cipo_escada.png", "fig_42_cipo_escada__6489f620336974a7.jpeg"),
    (43, "fig_beiju_na_folha", "ui_sticker_43_beiju_na_folha.png", "fig_43_beiju_na_folha__c62976d4cf6f9563.jpeg"),
    (44, "fig_eco_da_mata_fechada", "ui_sticker_44_eco_da_mata_fechada.png", "fig_44_eco_da_mata_fechada__ffec0f4c8b2d43eb.jpeg"),
    (45, "fig_quero_quero_sentinela", "ui_sticker_45_quero_quero_sentinela.png", "fig_45_quero_quero_sentinela__4d3369f794165fc2.jpeg"),
    (46, "fig_butiazal_rasteiro", "ui_sticker_46_butiazal_rasteiro.png", "fig_46_butiazal_rasteiro__61e117a2346140a3.jpeg"),
    (47, "fig_panela_de_ferro", "ui_sticker_47_panela_de_ferro.png", "fig_47_panela_de_ferro__6730cc9b5bd8b205.jpeg"),
    (48, "fig_centelha_do_pampa", "ui_sticker_48_centelha_do_pampa.png", "fig_48_centelha_do_pampa__ecf7b0713b6d86fb.jpeg"),
]

# 9-slice (em coordenadas lógicas 1x) para peças elásticas de album_ui
ALBUM_UI_SLICES: dict[str, dict[str, int]] = {
    "album_progress_track": {"left": 24, "right": 24, "top": 8, "bottom": 8},
    "album_progress_fill": {"left": 20, "right": 20, "top": 8, "bottom": 8},
    "album_plaque_title": {"left": 74, "right": 38, "top": 20, "bottom": 20},
    "album_plaque_category": {"left": 60, "right": 74, "top": 18, "bottom": 18},
    "album_hint_balloon": {"left": 52, "right": 36, "top": 40, "bottom": 44},
    "album_btn_page_idle": {"left": 44, "right": 24, "top": 14, "bottom": 14},
    "album_btn_page_hover": {"left": 44, "right": 24, "top": 14, "bottom": 14},
    "album_btn_page_pressed": {"left": 44, "right": 24, "top": 14, "bottom": 14},
    "album_btn_page_disabled": {"left": 44, "right": 24, "top": 14, "bottom": 14},
}


class PipelineError(RuntimeError):
    pass


# ─────────────────────────── Disco seguro (CWE-22 / CWE-59 / CWE-400) ───────────────────────────


def _is_reparse_or_link(path: Path) -> bool:
    info = os.lstat(path)
    reparse = getattr(info, "st_file_attributes", 0) & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0x400)
    return stat.S_ISLNK(info.st_mode) or bool(reparse)


def safe_path(rel: str) -> Path:
    rel_low = rel.replace("\\", "/").lower()
    for forbidden in FORBIDDEN_FRAGMENTS:
        if forbidden in rel_low:
            raise PipelineError(f"acesso negado a ativo reservado pós-v1.0: {rel}")
    relativo = Path(rel)
    if relativo.is_absolute() or relativo.drive or any(p in ("..", "") for p in relativo.parts):
        raise PipelineError(f"caminho recusado (CWE-22): {rel}")
    atual = REPO_ROOT
    for parte in relativo.parts:
        atual = atual / parte
        if os.path.lexists(atual) and _is_reparse_or_link(atual):
            raise PipelineError(f"link simbólico ou junção recusado (CWE-59): {rel}")
    resolved = (REPO_ROOT / relativo).resolve()
    if not resolved.is_relative_to(REPO_ROOT.resolve()):
        raise PipelineError(f"caminho escapou da raiz (CWE-22): {rel}")
    resolved_low = resolved.as_posix().lower()
    for forbidden in FORBIDDEN_FRAGMENTS:
        if forbidden in resolved_low:
            raise PipelineError(f"acesso negado a ativo reservado pós-v1.0: {rel}")
    return REPO_ROOT / relativo


def read_bounded(rel: str, limit: int = MAX_SOURCE_BYTES) -> bytes:
    path = safe_path(rel)
    if not path.is_file():
        raise PipelineError(f"arquivo ausente: {rel}")
    with path.open("rb") as handle:
        data = handle.read(limit + 1)
    if len(data) > limit:
        raise PipelineError(f"arquivo excede limite de {limit} bytes (CWE-400): {rel}")
    return data


def write_atomic(rel: str, data: bytes) -> None:
    if len(data) > MAX_OUTPUT_BYTES:
        raise PipelineError(f"saída excede teto de {MAX_OUTPUT_BYTES} bytes: {rel}")
    path = safe_path(rel)
    if path.is_file() and path.stat().st_size == len(data) and path.read_bytes() == data:
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    # Revalida a cadeia após mkdir para impedir corrida ou destino symlink/junção (CWE-59)
    path = safe_path(rel)
    fd, tmp_name = tempfile.mkstemp(prefix=".tmp_", suffix=".part", dir=str(path.parent))
    try:
        with os.fdopen(fd, "wb") as handle:
            handle.write(data)
            handle.flush()
            os.fsync(handle.fileno())
        os.replace(tmp_name, path)
    except Exception:
        if os.path.exists(tmp_name):
            os.unlink(tmp_name)
        raise


def sha256_hex(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def png_bytes(rgba: np.ndarray) -> bytes:
    buf = io.BytesIO()
    mode = "RGBA" if rgba.shape[2] == 4 else "RGB"
    Image.fromarray(rgba, mode).save(buf, "PNG", optimize=False, compress_level=9)
    return buf.getvalue()


def json_bytes(obj: object) -> bytes:
    return (json.dumps(obj, ensure_ascii=False, indent=2) + "\n").encode("utf-8")


# ─────────────────────────── Processamento de imagem (PMA + sangria) ───────────────────────────


class SourceCache:
    """Lê cada fonte uma única vez e guarda seu SHA-256 para o manifesto de proveniência."""

    def __init__(self) -> None:
        self.digests: dict[str, str] = {}
        self._images: dict[str, np.ndarray] = {}

    def open_rgba(self, rel: str) -> np.ndarray:
        if rel not in self._images:
            raw = read_bounded(rel)
            self.digests[rel] = sha256_hex(raw)
            with Image.open(io.BytesIO(raw)) as img:
                self._images[rel] = np.asarray(img.convert("RGBA"), dtype=np.uint8)
        return self._images[rel].copy()


def denoise_rgb(rgba: np.ndarray, sigma_color: float = 18.0, sigma_space: float = 2.5) -> np.ndarray:
    """Filtro bilateral suave só em RGB: remove granulação de JPEG (que infla o PNG) preservando os traços."""
    out = rgba.copy()
    out[..., :3] = cv2.bilateralFilter(rgba[..., :3], 5, sigma_color, sigma_space)
    return bleed_rgb(out)


def bleed_rgb(rgba: np.ndarray) -> np.ndarray:
    """Propaga cor opaca para pixels transparentes (sangria Voronoi) evitando franja em filtragem bilinear."""
    out = rgba.copy()
    alpha = out[..., 3]
    opaque = alpha > 12
    if opaque.all() or not opaque.any():
        return out
    _, (iy, ix) = ndi.distance_transform_edt(~opaque, return_indices=True)
    transparent = alpha == 0
    out[transparent, :3] = out[iy[transparent], ix[transparent], :3]
    return out


def resize_pma(rgba: np.ndarray, width: int, height: int) -> np.ndarray:
    """Redimensionamento Lanczos em cor pré-multiplicada com sangria RGB no canal transparente."""
    if rgba.shape[1] == width and rgba.shape[0] == height:
        return bleed_rgb(rgba)
    f = rgba.astype(np.float32)
    a = f[..., 3] / 255.0
    planes = [f[..., c] * a for c in range(3)] + [f[..., 3]]
    resized = np.dstack([
        np.asarray(Image.fromarray(p.astype(np.float32)).resize((width, height), Image.LANCZOS))
        for p in planes
    ])
    raw_a = resized[..., 3]
    rgb = resized[..., :3] / np.maximum(raw_a[..., None] / 255.0, 1e-6)
    alpha = np.clip(raw_a, 0.0, 255.0)
    alpha[alpha < 2.0] = 0.0
    rgb = np.where(alpha[..., None] > 0.0, np.clip(rgb, 0.0, 255.0), 0.0)
    out = np.dstack([np.round(rgb), np.round(alpha)]).astype(np.uint8)
    return bleed_rgb(out)


def fit_canvas(rgba: np.ndarray, target_w: int, target_h: int, pad: int = 2) -> np.ndarray:
    """Centraliza mantendo proporção exata dentro de (target_w, target_h) com margem segura."""
    h, w = rgba.shape[:2]
    avail_w = max(2, target_w - 2 * pad)
    avail_h = max(2, target_h - 2 * pad)
    scale = min(avail_w / max(w, 1), avail_h / max(h, 1))
    nw = max(2, int(round(w * scale)))
    nh = max(2, int(round(h * scale)))
    scaled = resize_pma(rgba, nw, nh)
    canvas = np.zeros((target_h, target_w, 4), dtype=np.uint8)
    ox = (target_w - nw) // 2
    oy = (target_h - nh) // 2
    canvas[oy:oy + nh, ox:ox + nw] = scaled
    return bleed_rgb(canvas)


def trim_alpha(rgba: np.ndarray, threshold: int = 8, margin: int = 2) -> np.ndarray:
    ys, xs = np.nonzero(rgba[..., 3] > threshold)
    if len(xs) == 0:
        raise PipelineError("recorte vazio após trim de transparência")
    h, w = rgba.shape[:2]
    x0 = max(0, int(xs.min()) - margin)
    y0 = max(0, int(ys.min()) - margin)
    x1 = min(w, int(xs.max()) + 1 + margin)
    y1 = min(h, int(ys.max()) + 1 + margin)
    return rgba[y0:y1, x0:x1].copy()


def remove_outer_bg(
    rgba: np.ndarray,
    bg_rgb: tuple[float, float, float] | None = None,
    hard_tol: float = 22.0,
    soft_tol: float = 52.0,
    feather_px: int = 2,
) -> np.ndarray:
    """Remove fundo externo conexo às bordas (flood-fill a partir do perímetro) com descontaminação de borda."""
    rgb = rgba[..., :3].astype(np.float32)
    h, w = rgb.shape[:2]
    if bg_rgb is None:
        corners = np.concatenate([
            rgb[:12, :12].reshape(-1, 3),
            rgb[:12, -12:].reshape(-1, 3),
            rgb[-12:, :12].reshape(-1, 3),
            rgb[-12:, -12:].reshape(-1, 3),
        ])
        bg = np.median(corners, axis=0).astype(np.float32)
    else:
        bg = np.array(bg_rgb, dtype=np.float32)

    dist_color = np.linalg.norm(rgb - bg, axis=2)
    seed = np.zeros((h, w), dtype=bool)
    seed[0, :] = dist_color[0, :] <= soft_tol
    seed[-1, :] = dist_color[-1, :] <= soft_tol
    seed[:, 0] = dist_color[:, 0] <= soft_tol
    seed[:, -1] = dist_color[:, -1] <= soft_tol

    bg_mask = ndi.binary_propagation(seed, mask=(dist_color <= hard_tol) | seed)
    # Remove ilhas minúsculas de fundo desconectadas perto da borda
    soft_band = ndi.binary_dilation(bg_mask, iterations=feather_px) & ~bg_mask

    alpha = np.where(bg_mask, 0.0, rgba[..., 3].astype(np.float32) / 255.0)
    if soft_band.any():
        edge_a = np.clip((dist_color - hard_tol * 0.65) / max(soft_tol - hard_tol * 0.65, 1.0), 0.0, 1.0)
        alpha = np.where(soft_band, np.minimum(alpha, edge_a), alpha)

    # Descontamina a cor na faixa semitransparente contra a cor de fundo
    a_safe = np.maximum(alpha, 1e-3)[..., None]
    decont = np.clip((rgb - (1.0 - a_safe) * bg) / a_safe, 0.0, 255.0)
    out_rgb = np.where(soft_band[..., None], decont, rgb)
    alpha[alpha < 0.02] = 0.0

    # Descarta ciscos soltos minúsculos fora do componente principal
    lbl, n = ndi.label(alpha > 0.05)
    if n > 1:
        areas = np.bincount(lbl.ravel(), minlength=n + 1)
        largest = int(areas[1:].max())
        keep = (lbl > 0) & (areas[lbl] >= max(64, int(largest * 0.002)))
        alpha = np.where(keep, alpha, 0.0)

    out = np.dstack([np.round(out_rgb), np.round(alpha * 255.0)]).astype(np.uint8)
    return bleed_rgb(out)


def clean_parchment_region(rgba: np.ndarray, x0: int, y0: int, x1: int, y1: int, dark_delta: float = 28.0) -> np.ndarray:
    """Apaga texto pintado em área de pergaminho/papel creme usando a mediana local e inpainting suave."""
    out = rgba.copy()
    patch = out[y0:y1, x0:x1]
    rgb = patch[..., :3].astype(np.float32)
    lum = rgb[..., 0] * 0.299 + rgb[..., 1] * 0.587 + rgb[..., 2] * 0.114
    paper_luma = float(np.percentile(lum[patch[..., 3] > 200], 82)) if (patch[..., 3] > 200).any() else 235.0
    ink = ((paper_luma - lum) > dark_delta) & (patch[..., 3] > 180)
    if not ink.any():
        return out
    mask = cv2.dilate(ink.astype(np.uint8) * 255, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9)))
    repaired = cv2.inpaint(patch[..., :3], mask, 9, cv2.INPAINT_TELEA)
    repaired = cv2.GaussianBlur(repaired, (5, 5), 0.9)
    blend = cv2.GaussianBlur(mask.astype(np.float32) / 255.0, (7, 7), 1.5)[..., None]
    out[y0:y1, x0:x1, :3] = np.round(repaired * blend + patch[..., :3] * (1.0 - blend)).astype(np.uint8)
    return out


def clean_wood_text_region(rgba: np.ndarray, x0: int, y0: int, x1: int, y1: int) -> np.ndarray:
    """Apaga texto escuro gravado em madeira (botão Voltar) preservando a textura da madeira em volta."""
    out = rgba.copy()
    patch = out[y0:y1, x0:x1]
    rgb = patch[..., :3].astype(np.float32)
    lum = rgb[..., 0] * 0.299 + rgb[..., 1] * 0.587 + rgb[..., 2] * 0.114
    valid = patch[..., 3] > 220
    if not valid.any():
        return out
    wood_luma = float(np.percentile(lum[valid], 65))
    ink = ((wood_luma - lum) > 22.0) & valid
    if not ink.any():
        return out
    mask = cv2.dilate(ink.astype(np.uint8) * 255, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (7, 7)))
    repaired = cv2.inpaint(patch[..., :3], mask, 7, cv2.INPAINT_TELEA)
    out[y0:y1, x0:x1, :3] = repaired
    return out


def adjust_tone(rgba: np.ndarray, gain: float, sat_gain: float = 1.0) -> np.ndarray:
    """Ajuste sutil de brilho/saturação para derivar estado Idle limpo a partir do Hover."""
    out = rgba.copy()
    rgb = out[..., :3].astype(np.float32)
    gray = (rgb[..., 0] * 0.299 + rgb[..., 1] * 0.587 + rgb[..., 2] * 0.114)[..., None]
    rgb = gray + (rgb - gray) * sat_gain
    rgb = np.clip(rgb * gain, 0.0, 255.0)
    out[..., :3] = np.round(rgb).astype(np.uint8)
    return out


# ─────────────────────────── Registro de ativos e jobs ───────────────────────────


class BatchCollector:
    def __init__(self) -> None:
        self.assets: list[dict] = []
        self.contexts: dict[str, list[dict]] = {}
        self.clips: dict[str, list[dict]] = {}
        self.previews: dict[str, list[tuple[str, np.ndarray]]] = {}

    def emit(
        self,
        context: str,
        drawing_id: str,
        master_rgba: np.ndarray,
        library_rel: str,
        source_rel: str,
        pivot_logical: tuple[float, float] | None = None,
        slice_logical: dict[str, int] | None = None,
    ) -> None:
        h, w = master_rgba.shape[:2]
        if w % 2 != 0 or h % 2 != 0:
            raise PipelineError(f"{drawing_id}: mestra 2x precisa ter dimensões pares ({w}x{h})")
        lw, lh = w // 2, h // 2
        if pivot_logical is None:
            px, py = lw / 2.0, lh / 2.0
        else:
            px, py = pivot_logical

        raw_png = png_bytes(master_rgba)
        digest = sha256_hex(raw_png)

        write_atomic(library_rel, raw_png)
        write_atomic(f"art/export_{context}/2x/{drawing_id}@2x.png", raw_png)

        if slice_logical is not None:
            sidecar_rel = library_rel[:-4] + ".9slice.json"
            sidecar = {
                "schema_version": 1,
                "left": slice_logical["left"] * 2,
                "top": slice_logical["top"] * 2,
                "right": slice_logical["right"] * 2,
                "bottom": slice_logical["bottom"] * 2,
                "logical_width": lw,
                "logical_height": lh,
                "logical_left": slice_logical["left"],
                "logical_top": slice_logical["top"],
                "logical_right": slice_logical["right"],
                "logical_bottom": slice_logical["bottom"],
            }
            write_atomic(sidecar_rel, json_bytes(sidecar))

        self.contexts.setdefault(context, []).append({
            "id": drawing_id,
            "width": lw,
            "height": lh,
            "pivot_x": round(float(px), 2),
            "pivot_y": round(float(py), 2),
            "sockets": [],
            "rects": [],
        })
        self.assets.append({
            "id": drawing_id,
            "atlas": context,
            "file": library_rel,
            "source": source_rel,
            "size": [w, h],
            "sha256": digest,
        })
        self.previews.setdefault(context, []).append((drawing_id, master_rgba))

    def add_clip(self, context: str, clip_id: str, fps: int, loop: str, frames: list[str]) -> None:
        self.clips.setdefault(context, []).append({
            "id": clip_id,
            "fps": fps,
            "loop": loop,
            "cadence": "effect",
            "frames": frames,
        })

    def write_jobs_and_manifest(self, sources: SourceCache) -> None:
        for context, drawings in sorted(self.contexts.items()):
            job = {
                "schema_version": 1,
                "context": context,
                "variants": [],
                "drawings": sorted(drawings, key=lambda d: d["id"]),
                "clips": self.clips.get(context, []),
            }
            write_atomic(f"art/jobs/{context}.job.json", json_bytes(job))

        # Sidecar 9-slice do atlas album_ui
        album_slices = {
            "schema_version": 1,
            "context": "album_ui",
            "slices": {k: ALBUM_UI_SLICES[k] for k in sorted(ALBUM_UI_SLICES)},
        }
        write_atomic(f"{ATLAS_REL}/album_ui.9slice.json", json_bytes(album_slices))

        manifest = {
            "schema_version": 1,
            "lote": LOTE_ID,
            "sources": [
                {"path": path, "sha256": digest}
                for path, digest in sorted(sources.digests.items())
            ],
            "atlases": sorted(self.contexts.keys()),
            "assets": sorted(self.assets, key=lambda a: (a["atlas"], a["id"])),
        }
        write_atomic(PROVENANCE_REL, json_bytes(manifest))


# ─────────────────────────── Etapa A: Casca do Álbum (album_ui) ───────────────────────────


def promote_album_ui(sources: SourceCache, batch: BatchCollector) -> None:
    ctx = "album_ui"
    out_dir = "assets/art/ui/album"

    # 1. Mesa de madeira rústica (mestra 1440x810 -> lógico 720x405, escalado 16/9 na tela 1280x720)
    src = f"{ALBUM_UI_RAW}/album_bg_mesa_madeira_rustica_lupa_xicara__58b320e7e74bbb43.jpeg"
    # Objetos da mesa levados para as bordas, fora da área do caderno.
    desk = denoise_rgb(resize_pma(compose_album_desk(sources.open_rgba(src)), 1440, 810), 22.0, 3.0)
    desk[..., 3] = 255
    batch.emit(ctx, "album_bg_desk", desk, f"{out_dir}/ui_album_bg_desk.png", src, (0.0, 0.0))

    # 2. Livro aberto em página dupla creme (remove fundo branco externo + apaga "Pág. 02" e "Pág. 03")
    src = f"{ALBUM_UI_RAW}/album_ui_livro_aberto_paginas_creme_duplas__9cebe9edea025a4c.jpeg"
    book = remove_outer_bg(sources.open_rgba(src), bg_rgb=(255.0, 255.0, 255.0), hard_tol=18.0, soft_tol=44.0)
    # Limpa "Pág. 02" (canto inf. esq.) e "Pág. 03" (canto inf. dir.) antes de redimensionar
    book = clean_parchment_region(book, 290, 1210, 460, 1280, dark_delta=20.0)
    book = clean_parchment_region(book, 2225, 1210, 2395, 1280, dark_delta=20.0)
    book = trim_alpha(peel_light_rim(book), threshold=10, margin=4)
    book = denoise_rgb(fit_canvas(book, 1440, 840, pad=4), 20.0, 3.0)
    batch.emit(ctx, "album_book_open", book, f"{out_dir}/ui_album_book_open.png", src)

    # 3. Capa fechada em couro dourado (remove fundo creme externo)
    src = f"{ALBUM_UI_RAW}/album_ui_capa_fechada_couro_dourado__c291856f6c7d847f.jpeg"
    cover = remove_outer_bg(sources.open_rgba(src), hard_tol=20.0, soft_tol=46.0)
    cover = trim_alpha(peel_light_rim(cover), threshold=10, margin=4)
    cover = denoise_rgb(fit_canvas(cover, 800, 532, pad=4), 20.0, 2.5)
    batch.emit(ctx, "album_book_cover", cover, f"{out_dir}/ui_album_book_cover.png", src)

    # 4. Lombada central em couro vertical
    src = f"{ALBUM_UI_RAW}/album_ui_lombada_central_couro_vertical__074c5b13c85429b4.png"
    spine = trim_alpha(sources.open_rgba(src), threshold=12, margin=2)
    spine = resize_pma(spine, 80, 640)
    batch.emit(ctx, "album_spine_leather", spine, f"{out_dir}/ui_album_spine_leather.png", src)

    # 5. Fita adesiva decorativa washi-tape com folhinhas
    src = f"{ALBUM_UI_RAW}/album_ui_fita_adesiva_decorativa_folhas__173fce10a5ddcf61.png"
    tape = trim_alpha(sources.open_rgba(src), threshold=12, margin=4)
    tape = fit_canvas(tape, 192, 64, pad=2)
    batch.emit(ctx, "album_washi_tape", tape, f"{out_dir}/ui_album_washi_tape.png", src)

    # 6. Slot vazio bloqueado '?'
    src = f"{ALBUM_UI_RAW}/album_ui_slot_vazio_figurinha_bloqueada__dd1da0ccc0895c2d.png"
    slot = trim_alpha(sources.open_rgba(src), threshold=10, margin=4)
    slot = fit_canvas(slot, 272, 364, pad=2)
    batch.emit(ctx, "album_slot_locked", slot, f"{out_dir}/ui_album_slot_locked.png", src)

    # 7. Selo vermelho e dourado 'NOVA!'
    src = f"{ALBUM_UI_RAW}/album_ui_selo_vermelho_nova_figurinha__b2f31c8f748dcffa.png"
    nova = trim_alpha(sources.open_rgba(src), threshold=12, margin=4)
    nova = fit_canvas(nova, 144, 144, pad=2)
    batch.emit(ctx, "album_seal_nova", nova, f"{out_dir}/ui_album_seal_nova.png", src)

    # 8. Estrela dourada de conquista
    src = f"{ALBUM_UI_RAW}/album_ui_estrela_dourada_conquista__914e9305631c44d0.png"
    star = trim_alpha(sources.open_rgba(src), threshold=12, margin=4)
    star = fit_canvas(star, 96, 96, pad=2)
    batch.emit(ctx, "album_star_gold", star, f"{out_dir}/ui_album_star_gold.png", src)

    # 9. Barra de progresso (trilha de madeira + preenchimento âmbar)
    src = f"{ALBUM_UI_RAW}/album_ui_barra_progresso_trilha_e_preenchimento__00c8b56751741eec.png"
    bars = sources.open_rgba(src)
    track = trim_alpha(bars[140:510, 780:3960], threshold=14, margin=2)
    track = resize_pma(track, 512, 56)
    batch.emit(
        ctx, "album_progress_track", track, f"{out_dir}/ui_album_progress_track.png", src,
        slice_logical=ALBUM_UI_SLICES["album_progress_track"],
    )
    fill = trim_alpha(bars[570:930, 780:3960], threshold=14, margin=2)
    fill = resize_pma(fill, 512, 52)
    batch.emit(
        ctx, "album_progress_fill", fill, f"{out_dir}/ui_album_progress_fill.png", src,
        slice_logical=ALBUM_UI_SLICES["album_progress_fill"],
    )

    # 10. Placa de título (limpa texto interno preservando medalhão da ilha e folhinhas)
    src = f"{ALBUM_UI_RAW}/album_ui_placa_titulo_ilha_pindorama_sonora__7d18c10737f39ffd.png"
    plaque_t = sources.open_rgba(src)
    plaque_t = clean_parchment_region(plaque_t, 860, 410, 2970, 720, dark_delta=24.0)
    plaque_t = trim_alpha(plaque_t, threshold=14, margin=4)
    plaque_t = resize_pma(plaque_t, 576, 160)
    batch.emit(
        ctx, "album_plaque_title", plaque_t, f"{out_dir}/ui_album_plaque_title.png", src,
        slice_logical=ALBUM_UI_SLICES["album_plaque_title"],
    )

    # 11. Placa seletora de categoria (limpa texto mantendo pata à esquerda e nicho contador à direita)
    src = f"{ALBUM_UI_RAW}/album_ui_placa_seletora_categoria_figurinhas__c7458ae721808afb.png"
    plaque_c = sources.open_rgba(src)
    plaque_c = clean_parchment_region(plaque_c, 980, 410, 2110, 740, dark_delta=24.0)
    plaque_c = trim_alpha(plaque_c, threshold=14, margin=4)
    plaque_c = resize_pma(plaque_c, 512, 140)
    batch.emit(
        ctx, "album_plaque_category", plaque_c, f"{out_dir}/ui_album_plaque_category.png", src,
        slice_logical=ALBUM_UI_SLICES["album_plaque_category"],
    )

    # 12. Balão de dica em pergaminho (limpa texto interno preservando lupa, folhinhas e ponteira)
    src = f"{ALBUM_UI_RAW}/album_ui_balao_dica_pergaminho_figurinha__9420f0feb34a760d.png"
    hint = sources.open_rgba(src)
    hint = clean_parchment_region(hint, 595, 515, 1980, 680, dark_delta=22.0)
    hint = clean_parchment_region(hint, 450, 675, 2050, 1075, dark_delta=22.0)
    hint = trim_alpha(hint, threshold=12, margin=4)
    hint = resize_pma(hint, 576, 364)
    batch.emit(
        ctx, "album_hint_balloon", hint, f"{out_dir}/ui_album_hint_balloon.png", src,
        slice_logical=ALBUM_UI_SLICES["album_hint_balloon"],
    )

    # 13. Botões circulares Idle (Voltar, Áudio Ativo, Áudio Mudo, Fechar)
    src_round = f"{ALBUM_UI_RAW}/album_ui_botoes_redondos_voltar_audio_fechar__c055705b4ce85aa1.png"
    rounds = sources.open_rgba(src_round)
    round_crops = [
        ("album_btn_round_back_idle", "ui_album_btn_round_back__idle.png", (120, 60, 904, 840)),
        ("album_btn_round_audio_on_idle", "ui_album_btn_round_audio_on__idle.png", (1144, 60, 1928, 840)),
        ("album_btn_round_audio_mute_idle", "ui_album_btn_round_audio_mute__idle.png", (2168, 60, 2952, 840)),
        ("album_btn_round_close_idle", "ui_album_btn_round_close__idle.png", (3192, 60, 3976, 840)),
    ]
    for bid, fname, (x0, y0, x1, y1) in round_crops:
        sub = trim_alpha(rounds[y0:y1, x0:x1], threshold=14, margin=2)
        sub = fit_canvas(sub, 128, 128, pad=2)
        batch.emit(ctx, bid, sub, f"{out_dir}/{fname}", src_round)

    # 14. Folha de botões nos estados Hover / Pressed / Disabled (+ Idle derivado limpo)
    src_nav = f"{ALBUM_UI_RAW}/album_ui_botoes_navegacao_paginas_estados__447f3db66ff09723.png"
    nav_img = sources.open_rgba(src_nav)

    # Botão Voltar (curvo de madeira — limpa o texto 'VOLTAR' mantendo a seta gravada)
    back_boxes = {
        "hover": (525, 225, 1142, 447),
        "pressed": (1226, 231, 1824, 431),
        "disabled": (1917, 231, 2515, 431),
    }
    back_states: dict[str, np.ndarray] = {}
    for st, (x0, y0, x1, y1) in back_boxes.items():
        sub = remove_outer_bg(nav_img[y0:y1, x0:x1], bg_rgb=(255.0, 255.0, 254.0), hard_tol=18.0, soft_tol=46.0)
        sub = trim_alpha(peel_light_rim(sub), threshold=12, margin=2)
        sh, sw = sub.shape[:2]
        sub = clean_wood_text_region(sub, int(sw * 0.36), int(sh * 0.24), int(sw * 0.84), int(sh * 0.72))
        back_states[st] = fit_canvas(sub, 340, 112, pad=2)
    back_states["idle"] = adjust_tone(back_states["hover"], gain=0.94, sat_gain=0.92)
    for st in ("idle", "hover", "pressed", "disabled"):
        batch.emit(ctx, f"album_btn_back_{st}", back_states[st], f"{out_dir}/ui_album_btn_back__{st}.png", src_nav)

    # Botão Página (moldura creme + corda + ícone de páginas à esquerda — limpa o texto 'PÁGINAS 1–2')
    page_boxes = {
        "hover": (519, 473, 1148, 691),
        "pressed": (1222, 479, 1829, 674),
        "disabled": (1914, 481, 2519, 672),
    }
    page_states: dict[str, np.ndarray] = {}
    for st, (x0, y0, x1, y1) in page_boxes.items():
        sub = remove_outer_bg(nav_img[y0:y1, x0:x1], bg_rgb=(255.0, 255.0, 254.0), hard_tol=18.0, soft_tol=46.0)
        sub = trim_alpha(peel_light_rim(sub), threshold=12, margin=2)
        sh, sw = sub.shape[:2]
        sub = clean_parchment_region(sub, int(sw * 0.24), int(sh * 0.22), int(sw * 0.90), int(sh * 0.78), dark_delta=20.0)
        page_states[st] = resize_pma(sub, 360, 112)
    page_states["idle"] = adjust_tone(page_states["hover"], gain=0.96, sat_gain=0.90)
    for st in ("idle", "hover", "pressed", "disabled"):
        batch.emit(
            ctx, f"album_btn_page_{st}", page_states[st], f"{out_dir}/ui_album_btn_page__{st}.png", src_nav,
            slice_logical=ALBUM_UI_SLICES[f"album_btn_page_{st}"],
        )

    # Botões redondos Fechar & Áudio nos estados Hover / Pressed / Disabled
    close_boxes = {
        "hover": (716, 950, 953, 1192),
        "pressed": (1417, 957, 1634, 1176),
        "disabled": (2107, 957, 2325, 1176),
    }
    for st, (x0, y0, x1, y1) in close_boxes.items():
        sub = remove_outer_bg(nav_img[y0:y1, x0:x1], bg_rgb=(255.0, 255.0, 254.0), hard_tol=18.0, soft_tol=46.0)
        sub = fit_canvas(trim_alpha(peel_light_rim(sub), threshold=12, margin=2), 128, 128, pad=2)
        batch.emit(ctx, f"album_btn_close_{st}", sub, f"{out_dir}/ui_album_btn_close__{st}.png", src_nav)

    audio_boxes = {
        "hover": (716, 1204, 953, 1443),
        "pressed": (1417, 1208, 1634, 1427),
        "disabled": (2107, 1208, 2325, 1427),
    }
    for st, (x0, y0, x1, y1) in audio_boxes.items():
        sub = remove_outer_bg(nav_img[y0:y1, x0:x1], bg_rgb=(255.0, 255.0, 254.0), hard_tol=18.0, soft_tol=46.0)
        sub = fit_canvas(trim_alpha(peel_light_rim(sub), threshold=12, margin=2), 128, 128, pad=2)
        batch.emit(ctx, f"album_btn_audio_{st}", sub, f"{out_dir}/ui_album_btn_audio__{st}.png", src_nav)

    # 15. Flipbook de virada de página em 6 quadros (grade 3x2 — recorte exato sem os números 01..06)
    src_flip = f"{ALBUM_UI_RAW}/album_vfx_flipbook_virada_de_pagina_6q__f984910f136356f9.png"
    flip_sheet = sources.open_rgba(src_flip)
    flip_cells = [
        (90, 155, 880, 720),
        (948, 115, 1740, 720),
        (1808, 82, 2600, 720),
        (90, 785, 880, 1412),
        (948, 812, 1740, 1412),
        (1808, 855, 2600, 1412),
    ]
    flip_frames: list[str] = []
    # Alinha pela base do livro em todos os 6 quadros para a virada não pular verticalmente
    for idx, (x0, y0, x1, y1) in enumerate(flip_cells, start=1):
        cell = flip_sheet[y0:y1, x0:x1].copy()
        # Mantém apenas o componente do livro (descarta eventual cisco)
        cell = trim_alpha(cell, threshold=10, margin=2)
        # Escala fixa pela largura comum do livro (~770 px -> 616 px em mestra 640x472)
        scale = 616.0 / 770.0
        nw = max(2, int(round(cell.shape[1] * scale)))
        nh = max(2, int(round(cell.shape[0] * scale)))
        if nh > 466:
            scale = 466.0 / cell.shape[0]
            nw = max(2, int(round(cell.shape[1] * scale)))
            nh = 466
        scaled = resize_pma(cell, nw, nh)
        canvas = np.zeros((472, 640, 4), dtype=np.uint8)
        ox = (640 - nw) // 2
        oy = 468 - nh  # ancora pela base da capa
        canvas[oy:oy + nh, ox:ox + nw] = scaled
        canvas = denoise_rgb(canvas, 18.0, 2.5)
        fid = f"album_flip_{idx:02d}"
        flip_frames.append(fid)
        batch.emit(ctx, fid, canvas, f"{out_dir}/ui_album_flip__f{idx:02d}.png", src_flip)
    batch.add_clip(ctx, "album_page_turn", fps=12, loop="once", frames=flip_frames)

    # 16. Tiras de 6 medalhões expressivos (Bia, Lucas, Lalá e Tico)
    med_specs = [
        ("bia", f"{ALBUM_MED_RAW}/album_medalhoes_bia_6_expressoes__09d7c9b2f28383d1.jpeg", True, False),
        ("lucas", f"{ALBUM_MED_RAW}/album_medalhoes_lucas_6_expressoes__39e24ff30f737d80.png", False, False),
        ("lala", f"{ALBUM_MED_RAW}/album_medalhoes_lala_6_expressoes__a63f50aec9d1f543.png", False, True),
        ("tico", f"{ALBUM_MED_RAW}/album_medalhoes_tico_6_expressoes__f738cba580dd01c1.png", False, False),
    ]
    for char, msrc, is_jpeg, has_boxes in med_specs:
        sheet = sources.open_rgba(msrc)
        if is_jpeg:
            mask = ((255 - sheet[..., :3]).max(axis=2) > 22).astype(np.uint8)
        else:
            mask = (sheet[..., 3] > 20).astype(np.uint8)
        if has_boxes:
            # Em Lalá há caixas pretas finas com números 01..06: busca só na faixa central onde estão os círculos
            band = np.zeros_like(mask)
            band[460:880, :] = mask[460:880, :]
            mask = band
        n_cc, _, stats, _ = cv2.connectedComponentsWithStats(mask)
        boxes = [
            (int(stats[i, cv2.CC_STAT_LEFT]), int(stats[i, cv2.CC_STAT_TOP]),
             int(stats[i, cv2.CC_STAT_WIDTH]), int(stats[i, cv2.CC_STAT_HEIGHT]))
            for i in range(1, n_cc)
            if stats[i, cv2.CC_STAT_AREA] >= 50000
        ]
        boxes.sort(key=lambda b: b[0])
        if len(boxes) != 6:
            raise PipelineError(f"medalhões {char}: esperado 6 componentes, encontrado {len(boxes)}")
        for idx, (x, y, w, h) in enumerate(boxes, start=1):
            pad = 6
            sub = sheet[max(0, y - pad):min(sheet.shape[0], y + h + pad),
                        max(0, x - pad):min(sheet.shape[1], x + w + pad)].copy()
            if is_jpeg:
                sub = remove_outer_bg(sub, bg_rgb=(255.0, 255.0, 255.0), hard_tol=18.0, soft_tol=46.0)
            sub = fit_canvas(trim_alpha(sub, threshold=10, margin=2), 120, 120, pad=2)
            mid = f"album_medallion_{char}_{idx:02d}"
            batch.emit(ctx, mid, sub, f"{out_dir}/ui_album_medallion_{char}__f{idx:02d}.png", msrc)


# ─────────────────────────── Etapa B: VFX do Álbum (album_vfx) ───────────────────────────


def promote_album_vfx(sources: SourceCache, batch: BatchCollector) -> None:
    ctx = "album_vfx"
    out_dir = "assets/art/vfx/album"

    # 1. Confete 12q (grade 4x3 em 2688x1512 -> célula 672x504; apara bordas e rótulo 01..12 no topo esquerdo)
    src = f"{ALBUM_UI_RAW}/album_vfx_flipbook_confete_colagem_12q__33005404b28b61ec.png"
    sheet = sources.open_rgba(src)
    cw, ch = sheet.shape[1] // 4, sheet.shape[0] // 3
    conf_frames: list[str] = []
    for idx in range(12):
        r, c = divmod(idx, 4)
        cell = sheet[r * ch + 14:(r + 1) * ch - 14, c * cw + 14:(c + 1) * cw - 14].copy()
        cell[:58, :74] = 0  # remove o número 01..12 do canto superior esquerdo
        # Redimensiona o miolo preservando posição relativa de expansão
        side = min(cell.shape[0], cell.shape[1])
        ox = (cell.shape[1] - side) // 2
        oy = (cell.shape[0] - side) // 2
        sq = cell[oy:oy + side, ox:ox + side]
        if int(sq[..., 3].max()) < 16:
            # Quadro 12 quase dissipado: garante ao menos um brilho suave para nunca falhar no empacotador
            sq[side // 2 - 4:side // 2 + 4, side // 2 - 4:side // 2 + 4] = [255, 232, 140, 120]
        frame = resize_pma(sq, 208, 208)
        fid = f"album_confetti_{idx + 1:02d}"
        conf_frames.append(fid)
        batch.emit(ctx, fid, frame, f"{out_dir}/vfx_album_confetti__f{idx + 1:02d}.png", src)
    batch.add_clip(ctx, "album_confetti", fps=24, loop="once", frames=conf_frames)

    # 2. Poeira dourada 6q (grade 3x2 em 2688x1512; cada quadro dentro de caixa preta fina)
    src = f"{ALBUM_UI_RAW}/album_vfx_flipbook_impacto_poeira_dourada_6q__d7cc6b60ccb930df.png"
    sheet = sources.open_rgba(src)
    cw, ch = sheet.shape[1] // 3, sheet.shape[0] // 2
    dust_frames: list[str] = []
    for idx in range(6):
        r, c = divmod(idx, 3)
        # Margem interna de 48 px elimina 100% da moldura fina preta de cada célula
        cell = sheet[r * ch + 52:(r + 1) * ch - 52, c * cw + 46:(c + 1) * cw - 46].copy()
        cell[:68, :86] = 0  # remove número 01..06
        cell[:26, :] = cell[-26:, :] = 0  # sobra da moldura fina entre as células
        cell[:, :26] = cell[:, -26:] = 0
        side = min(cell.shape[0], cell.shape[1])
        ox = (cell.shape[1] - side) // 2
        oy = (cell.shape[0] - side) // 2
        sq = cell[oy:oy + side, ox:ox + side]
        frame = resize_pma(sq, 208, 208)
        fid = f"album_gold_dust_{idx + 1:02d}"
        dust_frames.append(fid)
        batch.emit(ctx, fid, frame, f"{out_dir}/vfx_album_gold_dust__f{idx + 1:02d}.png", src)
    batch.add_clip(ctx, "album_gold_dust", fps=12, loop="once", frames=dust_frames)

    # 3. Máscara holográfica furta-cor (grade 3x3 em 1728x2304 -> usa quadros 2..7 onde o brilho cruza o cartão)
    src = f"{ALBUM_UI_RAW}/album_vfx_mascara_holografica_furtacor_rara__f5e32c0d395a5d9f.png"
    sheet = sources.open_rgba(src)
    cw, ch = sheet.shape[1] // 3, sheet.shape[0] // 3
    holo_frames: list[str] = []
    selected_cells = [(0, 1), (0, 2), (1, 0), (1, 1), (1, 2), (2, 0)]
    for idx, (r, c) in enumerate(selected_cells, start=1):
        cell = sheet[r * ch + 6:(r + 1) * ch - 6, c * cw + 6:(c + 1) * cw - 6].copy()
        # Suaviza opacidade para sobrepor como brilho sutil furta-cor sem lavar a ilustração da figurinha
        cell[..., 3] = np.clip(np.round(cell[..., 3].astype(np.float32) * 0.72), 0, 255).astype(np.uint8)
        frame = resize_pma(cell, 168, 224)
        fid = f"album_holo_{idx:02d}"
        holo_frames.append(fid)
        batch.emit(ctx, fid, frame, f"{out_dir}/vfx_album_holo__f{idx:02d}.png", src)
    batch.add_clip(ctx, "album_holo_sheen", fps=8, loop="loop", frames=holo_frames)

    # 4. Brilho estrela 4 pontas e raios solares dourados
    src = f"{ALBUM_UI_RAW}/album_vfx_brilho_estrela_quatro_pontas__a9e78c7fece999ae.png"
    flare = fit_canvas(trim_alpha(sources.open_rgba(src), threshold=8, margin=4), 144, 144, pad=2)
    batch.emit(ctx, "album_star_flare", flare, f"{out_dir}/vfx_album_star_flare.png", src)

    src = f"{ALBUM_UI_RAW}/album_vfx_raios_solares_dourados_radial__b3af3a0a394ee53b.png"
    rays = fit_canvas(trim_alpha(sources.open_rgba(src), threshold=6, margin=4), 256, 256, pad=2)
    batch.emit(ctx, "album_sunburst", rays, f"{out_dir}/vfx_album_sunburst.png", src)


# ─────────────────────────── Etapa C: 48 Figurinhas Paginadas (p1..p4) ───────────────────────────


def promote_stickers(sources: SourceCache, batch: BatchCollector) -> None:
    out_dir = "assets/art/ui/stickers"
    for num, key, out_name, raw_name in STICKER_SPECS:
        page_idx = (num - 1) // 12 + 1  # 1..4 (12 figurinhas por página dupla / atlas)
        ctx = f"album_stickers_p{page_idx}"
        src = f"{ALBUM_FIG_RAW}/{raw_name}"
        raw = sources.open_rgba(src)
        cut = remove_outer_bg(raw, bg_rgb=(255.0, 255.0, 255.0), hard_tol=14.0, soft_tol=38.0, feather_px=2)
        cut = trim_alpha(cut, threshold=10, margin=4)
        # Mestra 2x: 344x460 (lógico 172x230, proporção exata 3:4 -> 12 cartões em página compacta 2048x1024)
        card = denoise_rgb(fit_canvas(cut, 344, 460, pad=2), 20.0, 2.5)
        batch.emit(ctx, key, card, f"{out_dir}/{out_name}", src)


# ─────────────────────────── Etapa D: 8 Avatares Infantis + Selos (avatars_ui) ───────────────────────────


def extract_circular_medallion(
    sheet: np.ndarray,
    cx: float,
    cy: float,
    radius: float,
    bg_rgb: tuple[float, float, float],
) -> np.ndarray:
    """Recorta um medalhão circular com máscara radial limpa eliminando 100% das cotas técnicas externas."""
    pad = int(math.ceil(radius + 16))
    x0 = max(0, int(round(cx - pad)))
    y0 = max(0, int(round(cy - pad)))
    x1 = min(sheet.shape[1], int(round(cx + pad)))
    y1 = min(sheet.shape[0], int(round(cy + pad)))
    crop = sheet[y0:y1, x0:x1].copy()

    # Descarta tudo que estiver fora do raio máximo do medalhão (remove as setas brancas de dimensão)
    yy, xx = np.mgrid[0:crop.shape[0], 0:crop.shape[1]].astype(np.float32)
    dist = np.hypot(xx - (cx - x0), yy - (cy - y0))
    crop[dist > radius + 6.0, :3] = np.round(bg_rgb).astype(np.uint8)
    cut = remove_outer_bg(crop, bg_rgb=bg_rgb, hard_tol=26.0, soft_tol=54.0, feather_px=2)
    # Suaviza limite radial externo para cortar eventuais pontas de linha de cota que encostem no aro
    fade = np.clip((radius + 4.5 - dist) / 3.0, 0.0, 1.0)
    cut[..., 3] = np.round(cut[..., 3].astype(np.float32) * fade).astype(np.uint8)
    return trim_alpha(cut, threshold=10, margin=2)


def promote_avatars_and_seals(sources: SourceCache, batch: BatchCollector) -> None:
    ctx = "avatars_ui"
    out_dir = "assets/art/ui/avatars"
    sheet = sources.open_rgba(PR_UI_04A_RAW)
    bg_sample = sheet[160:1450, 10:80, :3].reshape(-1, 3)
    bg_rgb = tuple(float(v) for v in np.median(bg_sample, axis=0))

    # 8 medalhões de avatar infantil (PR-UI-04: Caio, Bia, Lucas, Tainá, Pedro, Mariana, Yumi, Léo)
    avatar_specs = [
        ("avatar_01_caio", "ui_avatar_01_caio.png", 693.0, 344.5),
        ("avatar_02_bia", "ui_avatar_02_bia.png", 1199.0, 344.5),
        ("avatar_03_lucas", "ui_avatar_03_lucas.png", 1707.0, 344.5),
        ("avatar_04_taina", "ui_avatar_04_taina.png", 2221.5, 344.5),
        ("avatar_05_pedro", "ui_avatar_05_pedro.png", 692.5, 684.0),
        ("avatar_06_mariana", "ui_avatar_06_mariana.png", 1199.5, 684.0),
        ("avatar_07_yumi", "ui_avatar_07_yumi.png", 1707.5, 684.5),
        ("avatar_08_leo", "ui_avatar_08_leo.png", 2221.5, 684.0),
    ]
    for aid, fname, cx, cy in avatar_specs:
        med = extract_circular_medallion(sheet, cx, cy, radius=136.0, bg_rgb=bg_rgb)
        med = denoise_rgb(fit_canvas(med, 192, 192, pad=2), 16.0, 2.0)
        batch.emit(ctx, aid, med, f"{out_dir}/{fname}", PR_UI_04A_RAW)

    # Anel dourado luminoso de seleção/hover (Row 3 Col 2 — corta acima do rótulo 'SELECTED / HOVER' em y=1170)
    sel_crop = sheet[856:1166, 1028:1368].copy()
    sel = remove_outer_bg(sel_crop, bg_rgb=bg_rgb, hard_tol=26.0, soft_tol=56.0, feather_px=2)
    yy, xx = np.mgrid[0:sel.shape[0], 0:sel.shape[1]].astype(np.float32)
    dist = np.hypot(xx - (1198.5 - 1028.0), yy - (1026.5 - 856.0))
    # Mantém o halo dourado + estrelinhas externas e deixa transparente o miolo do rosto (r < 118)
    inner_mask = np.clip((dist - 116.0) / 10.0, 0.0, 1.0)
    outer_mask = np.clip((164.0 - dist) / 4.0, 0.0, 1.0)
    sel[..., 3] = np.round(sel[..., 3].astype(np.float32) * inner_mask * outer_mask).astype(np.uint8)
    sel = fit_canvas(trim_alpha(sel, threshold=8, margin=2), 236, 236, pad=2)
    batch.emit(ctx, "avatar_ring_selected", sel, f"{out_dir}/ui_avatar_ring_selected.png", PR_UI_04A_RAW)

    # Estado bloqueado com cadeado (Row 3 Col 3 — raio maior para preservar toda a base do cadeado)
    locked = extract_circular_medallion(sheet, 1706.0, 1025.5, radius=146.0, bg_rgb=bg_rgb)
    locked = denoise_rgb(fit_canvas(locked, 192, 192, pad=2), 16.0, 2.0)
    batch.emit(ctx, "avatar_slot_locked", locked, f"{out_dir}/ui_avatar_slot_locked.png", PR_UI_04A_RAW)

    # 6 selos de coleção (Row 4)
    seal_specs = [
        ("seal_fauna", "ui_seal_fauna.png", 680.5, 1338.0, 108.0),
        ("seal_folclore", "ui_seal_folclore.png", 1025.0, 1338.5, 108.0),
        ("seal_festas", "ui_seal_festas.png", 1371.0, 1339.0, 108.0),
        ("seal_flora", "ui_seal_flora.png", 1715.5, 1338.0, 108.0),
        ("seal_mitos", "ui_seal_mitos.png", 2061.0, 1338.5, 108.0),
        ("seal_colecao_completa", "ui_seal_colecao_completa.png", 2404.5, 1336.5, 110.0),
    ]
    for sid, fname, cx, cy, rad in seal_specs:
        seal = extract_circular_medallion(sheet, cx, cy, radius=rad, bg_rgb=bg_rgb)
        seal = denoise_rgb(fit_canvas(seal, 152, 152, pad=2), 16.0, 2.0)
        batch.emit(ctx, sid, seal, f"{out_dir}/{fname}", PR_UI_04A_RAW)


# ─────────────────────────── Folhas de contato para revisão visual ───────────────────────────


def write_contact_sheets(batch: BatchCollector) -> None:
    for ctx, items in sorted(batch.previews.items()):
        cols = 6 if len(items) > 12 else 4
        rows = math.ceil(len(items) / cols)
        cell_w, cell_h = 260, 280
        board = Image.new("RGB", (cols * cell_w, rows * cell_h), (42, 48, 56))
        draw = ImageDraw.Draw(board)
        for idx, (name, rgba) in enumerate(items):
            r, c = divmod(idx, cols)
            x0, y0 = c * cell_w, r * cell_h
            # Fundo xadrez sutil para inspecionar transparência
            for by in range(y0 + 8, y0 + cell_h - 32, 16):
                for bx in range(x0 + 8, x0 + cell_w - 8, 16):
                    shade = 64 if ((bx // 16) + (by // 16)) % 2 == 0 else 52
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
        write_atomic(f"art/relatorios/capturas_alpha4/contato_{ctx}.png", buf.getvalue())


def main() -> int:
    parser = argparse.ArgumentParser(description="Promove Lote 7/8 Pré-v1.0 (Álbum 48 figurinhas + 8 avatares).")
    parser.add_argument("--contact-sheets", action="store_true", help="Gera folhas de contato para revisão visual.")
    args = parser.parse_args()

    sources = SourceCache()
    batch = BatchCollector()

    promote_album_ui(sources, batch)
    promote_album_vfx(sources, batch)
    promote_stickers(sources, batch)
    promote_avatars_and_seals(sources, batch)
    batch.write_jobs_and_manifest(sources)

    if args.contact_sheets:
        write_contact_sheets(batch)

    print(
        f"Promovidos {len(batch.assets)} ativos de {len(sources.digests)} fontes em "
        f"{len(batch.contexts)} contextos: {', '.join(sorted(batch.contexts))}"
    )
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except PipelineError as exc:
        print(f"ERRO: {exc}", file=sys.stderr)
        sys.exit(2)
