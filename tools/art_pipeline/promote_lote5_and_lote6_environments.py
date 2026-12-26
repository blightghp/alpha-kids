#!/usr/bin/env python3
"""Lote 5: ambientes (parallax das ilhas 2–5 e da biblioteca, mapas internos, peças de mapa e logo pintado).

Lê, sem alterar, as camadas e pranchas da caixa de entrada (assets/art/_inbox_raw) e alguns exports já limpos do
lote 6 (art/export_mg_*), e gera:

    art/export_<contexto>/2x/<id>@2x.png               mestras únicas @2x dos atlas
    art/jobs/<contexto>.job.json                       jobs do empacotador
    assets/art/environments/wallpapers_parallax/       camadas promovidas (iguais aos exports)
    assets/art/environments/minigame_stages/           fundos compostos 1920x1080 (só biblioteca de arte)
    assets/art/maps/island_maps/                       fundos, chefes, medalhões e anfitriões dos mapas
    assets/art/ui/map/ e assets/art/ui/logo/           peças comuns dos mapas e o logo
    src/AlphaKids.Game/Assets/Toon/atlas/<ctx>.layout.json
    art/manifest/lote5_provenance.json
    art/relatorios/capturas_alpha3/lote5_*.png         (--capturas)

Uso (na raiz do repositório):
    python -B tools/art_pipeline/promote_lote5_and_lote6_environments.py
    python -B tools/art_pipeline/promote_lote5_and_lote6_environments.py --etapas parallax
    python -B tools/art_pipeline/promote_lote5_and_lote6_environments.py --capturas

O empacotamento dos atlas é feito à parte (empacotador do repositório, com --palette nos contextos de cenário).
A geometria está em pixels das próprias pranchas; o script não carrega arte nenhuma.
"""
from __future__ import annotations

import argparse
import hashlib
import io
import json
import math
import os
import re
import stat
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi
from scipy.sparse import csc_matrix, csr_matrix
from scipy.sparse.csgraph import breadth_first_order, maximum_flow
from scipy.sparse.linalg import splu
from scipy.spatial import cKDTree

cv2.setNumThreads(1)
if hasattr(cv2, "ocl"):
    cv2.ocl.setUseOpenCL(False)

REPO_ROOT = Path(__file__).resolve().parents[2]
INBOX = "assets/art/_inbox_raw"
LOTE7 = INBOX + "/lote7_acervo_toons_fases_chefes_rigs_ui/01_camadas_parallax_hd_6_biomas"
LOTE6 = INBOX + "/lote6_acervo_minijogos_vfx_rigs"
ATLAS_REL = "src/AlphaKids.Game/Assets/Toon/atlas"
CAMADAS_REL = "assets/art/environments/wallpapers_parallax"
PALCOS_REL = "assets/art/environments/minigame_stages"
ANFITRIOES_REL = "assets/art/characters/hosts"
LOTE = "lote5"

MAX_SOURCE_BYTES = 48 * 1024 * 1024
MAX_OUTPUT_BYTES = 32 * 1024 * 1024
MAX_JSON_BYTES = 4 * 1024 * 1024
Image.MAX_IMAGE_PIXELS = 16_000_000

LUMA = np.array([0.299, 0.587, 0.114], np.float32)

# Tela virtual do jogo e a mestra de uma camada cheia: lógico 1008x567 (0,75x a tela com folga), mestra 2x, escala 4/3
TELA = (1280, 720)
FONTE_PARALLAX = (2688, 1512)
MESTRA_CHEIA = (2016, 1134)
CANTO = (-32.0, -18.0)
ESCALA_CAMADA = 1.333333
PARALLAX = (0.08, 0.25, 0.55, 1.0)
DESLOCAMENTO_MAXIMO = (32.0, 10.0)      # px de tela que o fator 1.0 anda (SplashParallaxStage.Update)
PASSO_CORTE = 6                         # caixas de corte em múltiplos de 6 px da mestra

FONTES_PARALLAX = {
    "splash_ilha2": ("env_isl02", "ilha_02_floresta", (
        "pr_bg_02_floresta_L1_dossel_dourado_nevoa.jpeg",
        "pr_bg_02_floresta_L2_troncos_samaumas_silhueta.png",
        "pr_bg_02_floresta_L3_clareira_lagoa_vitorias_regias.png",
        "pr_bg_02_floresta_L4_samambaias_bromelias_godrays.jpeg")),
    "splash_ilha3": ("env_isl03", "ilha_03_arraial", (
        "pr_bg_03_arraial_L1_ceu_noturno_estrelado_lua.jpeg",
        "pr_bg_03_arraial_L2_morros_igrejinha_casario.png",
        "pr_bg_03_arraial_L3_terreiro_mastros_barracas_fogueira.png",
        "pr_bg_03_arraial_L4_cordoes_bandeirolas_lanternas.jpeg")),
    "splash_ilha4": ("env_isl04", "ilha_04_rio_dos_botos", (
        "pr_bg_04_rio_L1_ceu_aurora_rosada_dourada.jpeg",
        "pr_bg_04_rio_L2_margem_ipes_rosa_mata_ciliar.png",
        "pr_bg_04_rio_L3_espelho_dagua_palafitas_ponte.png",
        "pr_bg_04_rio_L4_juncos_aguapes_pedras_margem.jpeg")),
    "splash_ilha5": ("env_isl05", "ilha_05_sitio_folclore", (
        "pr_bg_05_folclore_L1_ceu_crepuscular_luar.jpeg",
        "pr_bg_05_folclore_L2_colinas_bambuzal_ipe_amarelo.png",
        "pr_bg_05_folclore_L3_casarao_cerca_roda_dagua.png",
        "pr_bg_05_folclore_L4_troncos_ocos_cogumelos_luminosos.jpeg")),
    "mg_biblioteca": ("env_lib", "ilha_06_torre_biblioteca", (
        "pr_bg_06_torre_biblioteca_L1_abobada_celeste_vitrais.jpeg",
        "pr_bg_06_torre_biblioteca_L2_estantes_escadarias.png",
        "pr_bg_06_torre_biblioteca_L3_bancadas_globos_atris.png",
        "pr_bg_06_torre_biblioteca_L4_arcos_cortinas_luminarias.jpeg")),
}

# Anfitriões pintados da tela inicial: (contexto, id, export limpo do lote 6, prancha de origem, x, y dos pés, altura na tela)
PRANCHA_MG04 = LOTE6 + "/03_minijogos_15_kits/mg04_sapo_da_lagoa_RhymeMatch_InitialSound__917ba6b397846432.jpeg"
PRANCHA_MG10 = LOTE6 + "/03_minijogos_15_kits/mg10_fabrica_de_sons_capivara_SoundBlend__351b5c46c45e6d50.jpeg"
PRANCHA_MG13 = LOTE6 + "/03_minijogos_15_kits/mg13_adivinha_do_saci_RiddleRead__969016b4793c8c9b.jpeg"
ANFITRIOES = {
    "splash_ilha3": ("host_isl03_capivara", "art/export_mg_10/2x/mg_10_pose_capivara_listen@2x.png", PRANCHA_MG10,
                     1088.0, 566.0, 180.0),
    "splash_ilha5": ("host_isl05_saci", "art/export_mg_13/2x/mg_13_pose_saci_tip_hat@2x.png", PRANCHA_MG13,
                     1096.0, 566.0, 184.0),
}


class Lote5Error(RuntimeError):
    pass


# ─────────────────────────── Disco (CWE-22 / CWE-59 / CWE-400) ───────────────────────────

def _e_link(path: Path) -> bool:
    info = os.lstat(path)
    reparse = getattr(info, "st_file_attributes", 0) & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0x400)
    return stat.S_ISLNK(info.st_mode) or bool(reparse)


def caminho(rel: str) -> Path:
    """Caminho dentro do repositório, sem link simbólico nem junção em nenhum componente existente."""
    relativo = Path(rel)
    if relativo.is_absolute() or relativo.drive or any(p in ("..", "") for p in relativo.parts):
        raise Lote5Error(f"caminho recusado: {rel}")
    atual = REPO_ROOT
    for parte in relativo.parts:
        atual = atual / parte
        if os.path.lexists(atual) and _e_link(atual):
            raise Lote5Error(f"link simbólico ou junção no caminho: {rel}")
    if not (REPO_ROOT / relativo).resolve().is_relative_to(REPO_ROOT):
        raise Lote5Error(f"caminho fora do repositório: {rel}")
    return REPO_ROOT / relativo


def ler(rel: str, limite: int = MAX_SOURCE_BYTES) -> bytes:
    path = caminho(rel)
    if not path.is_file():
        raise Lote5Error(f"arquivo ausente: {rel}")
    with path.open("rb") as handle:
        dados = handle.read(limite + 1)
    if len(dados) > limite:
        raise Lote5Error(f"{rel} passa de {limite} bytes")
    return dados


def gravar(rel: str, dados: bytes) -> None:
    """Grava só quando o conteúdo muda (idempotente) e troca o arquivo de uma vez."""
    if len(dados) > MAX_OUTPUT_BYTES:
        raise Lote5Error(f"{rel}: saída maior que o teto")
    path = caminho(rel)
    if path.is_file() and path.stat().st_size == len(dados) and path.read_bytes() == dados:
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    temporario = caminho(rel + ".tmp")
    temporario.write_bytes(dados)
    os.replace(temporario, path)


def sha256(dados: bytes) -> str:
    return hashlib.sha256(dados).hexdigest()


def abrir(rel: str, modo: str = "RGBA") -> np.ndarray:
    """Imagem decodificada no modo pedido (o teto de pixels do Pillow recusa imagens enormes)."""
    with Image.open(io.BytesIO(ler(rel))) as imagem:
        return np.array(imagem.convert(modo))


def png_bytes(img: np.ndarray) -> bytes:
    """PNG sem metadados e determinístico."""
    buffer = io.BytesIO()
    modo = "RGBA" if img.shape[2] == 4 else "RGB"
    Image.fromarray(img, modo).save(buffer, "PNG", optimize=False, compress_level=9)
    return buffer.getvalue()


def json_bytes(obj: object) -> bytes:
    return (json.dumps(obj, ensure_ascii=False, indent=2) + "\n").encode("utf-8")


# ─────────────────────────── Imagem ───────────────────────────

def u8(a: np.ndarray) -> np.ndarray:
    return np.clip(a + 0.5, 0, 255).astype(np.uint8)


def redimensionar(a: np.ndarray, w: int, h: int) -> np.ndarray:
    """Lanczos sobre cor pré-multiplicada (sem franja); entrada e saída RGBA diretas em float32."""
    f = a.astype(np.float32)
    al = f[..., 3] / 255.0
    planos = [f[..., c] * al for c in range(3)] + [f[..., 3]]
    saida = np.dstack([np.asarray(Image.fromarray(p.astype(np.float32)).resize((w, h), Image.LANCZOS)) for p in planos])
    # a cor divide pelo alfa ANTES do corte em 255: o excesso do Lanczos se cancela (senão nasce um fio claro)
    bruto = saida[..., 3]
    cor = saida[..., :3] / np.maximum(bruto[..., None] / 255.0, 1e-6)
    alfa = np.clip(bruto, 0, 255)
    alfa[alfa < 2.0] = 0
    cor = np.where(alfa[..., None] > 0, cor, 0)
    return np.dstack([np.clip(cor, 0, 255), alfa]).astype(np.float32)


def sobre(base: np.ndarray, camada: np.ndarray, x: int = 0, y: int = 0) -> None:
    """Alpha-over de uma camada RGBA (uint8 ou float) sobre base RGB float32, no lugar."""
    h, w = camada.shape[:2]
    bh, bw = base.shape[:2]
    x0, y0, x1, y1 = max(x, 0), max(y, 0), min(x + w, bw), min(y + h, bh)
    if x1 <= x0 or y1 <= y0:
        return
    parte = camada[y0 - y:y1 - y, x0 - x:x1 - x].astype(np.float32)
    a = parte[..., 3:4] / 255.0
    base[y0:y1, x0:x1] = parte[..., :3] * a + base[y0:y1, x0:x1] * (1 - a)


def empilhar(base: np.ndarray, camada: np.ndarray, x: int = 0, y: int = 0) -> None:
    """Alpha-over de RGBA sobre uma base RGBA float32 (sem premultiplicar), no lugar."""
    h, w = camada.shape[:2]
    bh, bw = base.shape[:2]
    x0, y0, x1, y1 = max(x, 0), max(y, 0), min(x + w, bw), min(y + h, bh)
    if x1 <= x0 or y1 <= y0:
        return
    cima = camada[y0 - y:y1 - y, x0 - x:x1 - x].astype(np.float32)
    baixo = base[y0:y1, x0:x1]
    ac = cima[..., 3:4] / 255.0
    ab = baixo[..., 3:4] / 255.0
    a = ac + ab * (1 - ac)
    cor = (cima[..., :3] * ac + baixo[..., :3] * ab * (1 - ac)) / np.maximum(a, 1e-6)
    base[y0:y1, x0:x1] = np.dstack([cor, a * 255.0])


def ciscos(alfa: np.ndarray, area_minima: int, limiar: float = 0.02) -> np.ndarray:
    """Zera manchas soltas menores que area_minima (ruído de JPEG no vazio)."""
    rotulos, n = ndi.label(alfa > limiar, structure=np.ones((3, 3)))
    if n:
        areas = np.bincount(rotulos.ravel(), minlength=n + 1)
        alfa = np.where((rotulos > 0) & (areas[rotulos] < area_minima), 0.0, alfa)
    return alfa


# ─────────────────────────── Fundo branco das camadas L4 ───────────────────────────

def remover_branco(rgb: np.ndarray, t0: float = 16.0, area_min: int = 3, claro: float = 36.0,
                   brilho_max: float = 80.0, grad_max: float = 9.0, faixa: int = 3, piso: float = 6.0,
                   palido: float = 0.0) -> np.ndarray:
    """Recorte do fundo branco com descontaminação (unpremultiply contra o branco); devolve RGBA float32.

    O fundo é o quase-branco conexo; dele a transparência se propaga por tons claros e lisos (névoa, brilhos) e uma
    faixa fina junto aos traços ganha alfa proporcional à distância do branco, sem halo.
    """
    d = (255.0 - rgb).max(axis=2)
    quase = d <= t0
    rot, n = ndi.label(quase, structure=np.ones((3, 3)))
    if n:
        areas = np.bincount(rot.ravel(), minlength=n + 1)
        fundo = quase & (areas[rot] >= area_min)
    else:
        fundo = quase
    liso = ndi.gaussian_filter(d, 1.0)
    gy, gx = np.gradient(liso)
    grad = np.hypot(gx, gy)
    candidato = (d <= claro) | ((d <= brilho_max) & (grad <= grad_max))
    suave = ndi.binary_propagation(fundo, mask=candidato | fundo)
    # frestas claras e sem cor cercadas por traços (folhagem em névoa) perto do fundo também vazam
    mx, mn = rgb.max(axis=2), rgb.min(axis=2)
    sat = (mx - mn) / np.maximum(mx, 1.0)
    acinz = ((d <= 45.0) & (sat <= 0.08)) | ((d <= 32.0) & (sat <= 0.13))
    perto = ndi.distance_transform_edt(~fundo) <= 60
    rot2, n2 = ndi.label(acinz & perto & ~suave)
    if n2:
        areas2 = np.bincount(rot2.ravel(), minlength=n2 + 1)
        suave |= (rot2 > 0) & (areas2[rot2] >= 4)
    creme = (d <= 48.0) & (sat <= 0.13)
    suave = ndi.binary_propagation(suave, mask=suave | (creme & perto))
    if palido > 0:
        # ramos e neblina pálidos e sem cor do fundo distante viram véu translúcido
        palidos = (d <= 95.0) & (sat <= palido) & (ndi.distance_transform_edt(~fundo) <= 140)
        suave = ndi.binary_propagation(suave, mask=suave | palidos)
    dist = ndi.distance_transform_edt(~suave)
    borda = (dist > 0) & (dist <= faixa)

    alfa = np.ones(d.shape, np.float32)
    cor = rgb.copy()
    a_suave = np.clip((d - piso) / (255.0 - piso), 0.0, 1.0)
    alfa[suave] = a_suave[suave]
    d_obj = np.where(suave, 0.0, d)
    dref = ndi.maximum_filter(d_obj, size=2 * faixa + 1)
    a_borda = np.clip((d - piso) / np.maximum(dref - piso, 1.0), 0.0, 1.0)
    alfa[borda] = a_borda[borda]
    misto = suave | borda
    a = np.clip(alfa, 1e-3, 1.0)[..., None]
    desc = np.clip((rgb - (1.0 - a) * 255.0) / a, 0.0, 255.0)
    cor[misto] = desc[misto]
    alfa[alfa < 1.5 / 255.0] = 0.0
    alfa = ciscos(alfa, 40).astype(np.float32)
    return np.dstack([cor, alfa * 255.0]).astype(np.float32)


def ajustar_margens(rgb: np.ndarray, margem_x: int, margem_y: int, sx: float, sy: float) -> np.ndarray:
    """Tira a moldura branca pintada de uma L4 e amplia o miolo até cobrir a tela de novo (excesso no centro)."""
    h, w = rgb.shape[:2]
    miolo = Image.fromarray(u8(rgb[margem_y:h - margem_y, margem_x:w - margem_x]), "RGB")
    nw, nh = round(miolo.width * sx), round(miolo.height * sy)
    grande = miolo.resize((nw, nh), Image.LANCZOS)
    x0, y0 = (nw - w) // 2, (nh - h) // 2
    return np.asarray(grande.crop((x0, y0, x0 + w, y0 + h))).astype(np.float32)


# ─────────────────────────── Copa da floresta (L2/L3 cortadas em linha reta) ───────────────────────────

CORTE_FLORESTA = 755
TEXTURA_COPA = (712, 760, 968, 884)         # folhagem densa da própria L2 (pixels da camada)
TRACO_COPA = np.array([40.0, 54.0, 30.0], np.float32)


def _folhagem(a: np.ndarray) -> np.ndarray:
    """Folhas e troncos (opacos, escuros ou esverdeados), em oposição à névoa clara do fundo da camada."""
    r, g, b, al = a[..., 0], a[..., 1], a[..., 2], a[..., 3]
    lum = r * 0.299 + g * 0.587 + b * 0.114
    return (al > 200) & (lum < 150) & (g >= b * 0.98)


def _tufo(textura: np.ndarray, raio: float, rng: np.random.Generator, tom: float) -> np.ndarray:
    """Tufo de folhas em forma de nuvem (bordo recortado), com a textura da copa, luz por cima e traço."""
    lado = int(math.ceil(raio * 2.3)) | 1
    centro = lado / 2.0
    sup = 3
    yy, xx = (np.mgrid[0:lado * sup, 0:lado * sup].astype(np.float32) + 0.5) / sup - centro
    mascara = xx ** 2 + yy ** 2 <= (raio * 0.80) ** 2
    bolhas = int(rng.integers(13, 18))
    fase = rng.uniform(0, 2 * math.pi)
    for k in range(bolhas):
        ang = fase + 2 * math.pi * k / bolhas + rng.uniform(-0.12, 0.12)
        dist = raio * rng.uniform(0.72, 0.84)
        r = raio * rng.uniform(0.24, 0.34)
        mascara |= (xx - dist * math.cos(ang)) ** 2 + (yy - dist * math.sin(ang)) ** 2 <= r * r
    alfa = cv2.resize(mascara.astype(np.float32), (lado, lado), interpolation=cv2.INTER_AREA)
    th, tw = textura.shape[:2]
    ladrilho = textura if rng.random() < 0.5 else textura[:, ::-1]
    ladrilho = np.pad(ladrilho, ((0, 2 * th), (0, 2 * tw), (0, 0)), mode="reflect")   # sem emenda entre repetições
    oy, ox = int(rng.integers(0, ladrilho.shape[0] - lado)), int(rng.integers(0, ladrilho.shape[1] - lado))
    cor = ladrilho[oy:oy + lado, ox:ox + lado, :3].astype(np.float32)
    luz = 1.12 - 0.26 * np.clip((np.arange(lado, dtype=np.float32) - (centro - raio)) / (2 * raio), 0, 1)
    cor = np.clip(cor * (luz * tom)[:, None, None], 0, 255)
    dura = alfa > 0.5
    contorno = dura & ~ndi.binary_erosion(dura, iterations=2)
    cor[contorno] = cor[contorno] * 0.30 + TRACO_COPA * 0.70
    return np.dstack([cor, alfa * 255.0]).astype(np.float32)


def _colar(base: np.ndarray, sprite: np.ndarray, cx: float, cy: float) -> None:
    """Alpha-over (RGBA direto sobre RGBA direto) de um sprite centrado em (cx, cy)."""
    h, w = sprite.shape[:2]
    x0, y0 = int(round(cx - w / 2)), int(round(cy - h / 2))
    bx0, by0 = max(x0, 0), max(y0, 0)
    bx1, by1 = min(x0 + w, base.shape[1]), min(y0 + h, base.shape[0])
    if bx1 <= bx0 or by1 <= by0:
        return
    s = sprite[by0 - y0:by1 - y0, bx0 - x0:bx1 - x0]
    d = base[by0:by1, bx0:bx1]
    sa = s[..., 3:4] / 255.0
    da = d[..., 3:4] / 255.0
    oa = sa + da * (1 - sa)
    cor = (s[..., :3] * sa + d[..., :3] * da * (1 - sa)) / np.maximum(oa, 1e-6)
    base[by0:by1, bx0:bx1] = np.concatenate([cor, oa * 255.0], axis=2)


def coroar(a: np.ndarray, semente: int) -> np.ndarray:
    """Fecha com tufos de folhas as copas que a camada corta em linha reta no alto."""
    w = a.shape[1]
    a = a.copy()
    rng = np.random.default_rng(semente)
    x0t, y0t, x1t, y1t = TEXTURA_COPA
    textura = a[y0t:y1t, x0t:x1t].copy()
    lum = textura[..., 0] * 0.299 + textura[..., 1] * 0.587 + textura[..., 2] * 0.114
    boas = _folhagem(textura) & (lum > 62)          # sem o traço escuro: ele vira "carinhas" quando repetido
    _, (iy, ix) = ndi.distance_transform_edt(~boas, return_indices=True)
    textura = np.where(boas[..., None], textura, textura[iy, ix])
    textura[..., :3] = cv2.medianBlur(u8(textura[..., :3]), 5).astype(np.float32)
    faixa = _folhagem(a[CORTE_FLORESTA + 2:CORTE_FLORESTA + 46])
    ocupado = ndi.binary_opening(ndi.binary_closing(faixa.mean(axis=0) > 0.45, structure=np.ones(41)),
                                 structure=np.ones(31))
    rotulos, n = ndi.label(ocupado)
    fundos, frentes, beiradas = [], [], []
    domos = []
    for k in range(1, n + 1):
        cols = np.flatnonzero(rotulos == k)
        x0, x1 = float(cols[0]), float(cols[-1])
        if x1 - x0 < 70:
            continue
        partes = max(1, int(round((x1 - x0) / 270.0)))    # trechos largos viram várias copas
        passo = (x1 - x0) / partes
        domos += [(x0 + i * passo - (18 if i else 0), x0 + (i + 1) * passo + (18 if i < partes - 1 else 0))
                  for i in range(partes)]
        cx = x0 - 6
        while cx < x1 + 6:                                  # tufos em cima da linha do corte
            raio = rng.uniform(30.0, 44.0)
            beiradas.append((cx, CORTE_FLORESTA + rng.uniform(-8.0, 9.0), raio, rng.uniform(0.90, 1.0)))
            cx += rng.uniform(30.0, 42.0)
    for x0, x1 in domos:
        altura = min(146.0, 40.0 + 0.34 * (x1 - x0)) * rng.uniform(0.82, 1.08)

        def arco(x: float) -> float:
            rel = min(max((x - x0) / max(x1 - x0, 1.0), 0.03), 0.97)
            return math.sin(math.pi * rel) ** 0.8

        cx = x0 + 24
        while cx < x1 - 12:
            raio = rng.uniform(40.0, 66.0) * (0.7 + 0.3 * arco(cx))
            cy = CORTE_FLORESTA - altura * arco(cx) * rng.uniform(0.82, 1.0) + raio * 0.6
            fundos.append((cx, min(cy, CORTE_FLORESTA - 8.0), raio, rng.uniform(0.78, 0.94)))
            cx += rng.uniform(36.0, 60.0)
        cx = x0 + 10
        while cx < x1 - 6:
            raio = rng.uniform(28.0, 48.0)
            cy = CORTE_FLORESTA - altura * 0.42 * arco(cx) + rng.uniform(-8.0, 10.0)
            frentes.append((cx, cy, raio, rng.uniform(0.90, 1.06)))
            cx += rng.uniform(34.0, 54.0)
    for cx, cy, raio, tom in fundos + frentes + beiradas:
        _colar(a, _tufo(textura, raio, rng, tom), cx, cy)
    return a


def esmaecer_nevoa(a: np.ndarray, corte: int, fundo_ate: int = 150) -> np.ndarray:
    """Na névoa clara o corte reto some num degradê; a folhagem fica como está."""
    h = a.shape[0]
    a = a.copy()
    cheio = (a[..., 3] > 128).astype(np.float32)
    lum = (a[..., 0] * 0.299 + a[..., 1] * 0.587 + a[..., 2] * 0.114) * cheio
    # média só dos pixels opacos: o vazio acima do corte não escurece a névoa
    media = ndi.gaussian_filter(lum, 3.0) / np.maximum(ndi.gaussian_filter(cheio, 3.0), 1e-3)
    mx = a[..., :3].max(axis=2)
    saturacao = (mx - a[..., :3].min(axis=2)) / np.maximum(mx, 1.0)
    nevoa = np.clip((media - 160.0) / 22.0, 0, 1) * np.clip((0.42 - saturacao) / 0.14, 0, 1)
    yy = np.arange(h, dtype=np.float32)[:, None]
    t = np.clip((yy - (corte + 4.0)) / fundo_ate, 0, 1)
    suave = t * t * (3 - 2 * t)
    a[..., 3] = a[..., 3] * ((1 - nevoa) + suave * nevoa)
    # bordo exato do corte: na névoa (mesmo parcial) nada de linha clara nas primeiras fileiras
    inicio = np.clip((yy - (corte + 2.0)) / 14.0, 0, 1)
    a[..., 3] *= np.where(nevoa > 0.08, inicio, 1.0)
    return a


def esmaecer_topo(a: np.ndarray, corte: int, semente: int, alcance: int = 230) -> np.ndarray:
    """Troncos e copas cortados somem aos poucos na névoa (bordo irregular, sem linha reta)."""
    h, w = a.shape[:2]
    a = a.copy()
    rng = np.random.default_rng(semente)
    onda = ndi.gaussian_filter1d(rng.standard_normal(w), 24.0)
    onda = onda / max(float(onda.std()), 1e-6) * 30.0
    yy = np.arange(h, dtype=np.float32)[:, None]
    t = np.clip((yy - (corte + 30.0 + onda[None, :].astype(np.float32))) / alcance, 0, 1)
    a[..., 3] *= t * t * (3 - 2 * t)
    return a


# ─────────────────────────── Camadas de parallax ───────────────────────────

def carregar_camada(contexto: str, indice: int) -> np.ndarray:
    """Camada indice (1..4) já recortada e corrigida, RGBA float32 na mestra cheia 2016x1134."""
    _, pasta, nomes = FONTES_PARALLAX[contexto]
    rel = f"{LOTE7}/{pasta}/{nomes[indice - 1]}"
    if indice == 4:
        rgb = abrir(rel, "RGB").astype(np.float32)
        opcoes: dict[str, float] = {}
        if contexto == "splash_ilha2":
            rgb = ajustar_margens(rgb, 53, 75, 1.07, 1.112)
            opcoes = {"piso": 26.0, "palido": 0.16}
        elif contexto == "splash_ilha4":
            rgb = ajustar_margens(rgb, 54, 75, 1.07, 1.112)
        rgba = remover_branco(rgb, **opcoes)
    else:
        rgba = abrir(rel, "RGBA").astype(np.float32)
        if indice == 1:
            rgba[..., 3] = 255.0
    if (rgba.shape[1], rgba.shape[0]) != FONTE_PARALLAX:
        raise Lote5Error(f"{rel}: tamanho inesperado {rgba.shape[1]}x{rgba.shape[0]}")
    if contexto == "splash_ilha2" and indice == 2:
        rgba = esmaecer_nevoa(coroar(rgba, 22), CORTE_FLORESTA)
    if contexto == "splash_ilha2" and indice == 3:
        rgba = esmaecer_topo(rgba, CORTE_FLORESTA, 23)
    pequena = redimensionar(rgba, *MESTRA_CHEIA)
    if indice == 1:
        pequena[..., 3] = 255.0
    return pequena


def alisar_cor(a: np.ndarray, sigma_cor: float, sigma_espaco: float) -> np.ndarray:
    """Filtro bilateral só na cor: tira o ruído de JPEG (que pesa no PNG) sem borrar traços."""
    rgb = u8(a[..., :3])
    liso = cv2.bilateralFilter(rgb, 5, sigma_cor, sigma_espaco)
    saida = a.copy()
    saida[..., :3] = liso
    return saida


def esconder_cobertos(camadas: list[np.ndarray]) -> list[np.ndarray]:
    """Zera o que as camadas de cima cobrem de vez, mesmo com o deslocamento máximo do parallax (folga incluída)."""
    opacas = [(c[..., 3] >= 254.0).astype(np.uint8) for c in camadas]
    saida = []
    for i, camada in enumerate(camadas):
        escondido = np.zeros(camada.shape[:2], bool)
        for j in range(i + 1, len(camadas)):
            diferenca = PARALLAX[j] - PARALLAX[i]
            mx = int(math.ceil(diferenca * DESLOCAMENTO_MAXIMO[0] * 1.5)) + 6
            my = int(math.ceil(diferenca * DESLOCAMENTO_MAXIMO[1] * 1.5)) + 6
            nucleo = np.ones((2 * my + 1, 2 * mx + 1), np.uint8)
            escondido |= cv2.erode(opacas[j], nucleo, borderType=cv2.BORDER_CONSTANT, borderValue=0) > 0
        nova = camada.copy()
        nova[escondido] = 0
        saida.append(nova)
    return saida


def assentar_degrades(camadas: list[np.ndarray], indice: int, linha0: int, linha1: int) -> None:
    """Grava por cima do que está atrás os degradês de uma camada (ficam opacos: sem faixas na paleta)."""
    fundo = np.zeros(camadas[0].shape[:2] + (3,), np.float32)
    for camada in camadas[:indice]:
        sobre(fundo, camada)
    trecho = camadas[indice][linha0:linha1]
    a = trecho[..., 3]
    meio = (a > 3) & (a < 250)
    alfa = (a[meio] / 255.0)[:, None]
    trecho[..., :3][meio] = trecho[..., :3][meio] * alfa + fundo[linha0:linha1][meio] * (1 - alfa)
    trecho[..., 3][meio] = 255.0


def caixa_visivel(a: np.ndarray, passo: int = PASSO_CORTE) -> tuple[int, int, int, int]:
    ys, xs = np.nonzero(a[..., 3] > 2)
    if not len(xs):
        raise Lote5Error("camada vazia")
    h, w = a.shape[:2]
    x0, y0 = (int(xs.min()) // passo) * passo, (int(ys.min()) // passo) * passo
    x1 = min(w, ((int(xs.max()) // passo) + 1) * passo)
    y1 = min(h, ((int(ys.max()) // passo) + 1) * passo)
    return x0, y0, x1, y1


# ─────────────────────────── Paleta própria (o empacotador guarda sem perda) ───────────────────────────

BAYER8 = (np.array([
    [0, 32, 8, 40, 2, 34, 10, 42], [48, 16, 56, 24, 50, 18, 58, 26], [12, 44, 4, 36, 14, 46, 6, 38],
    [60, 28, 52, 20, 62, 30, 54, 22], [3, 35, 11, 43, 1, 33, 9, 41], [51, 19, 59, 27, 49, 17, 57, 25],
    [15, 47, 7, 39, 13, 45, 5, 37], [63, 31, 55, 23, 61, 29, 53, 21]], np.float32) + 0.5) / 64.0 - 0.5

PESOS_COR = np.sqrt(np.array([2.0, 4.0, 3.0], np.float32))


def mapa_liso(rgb: np.ndarray) -> np.ndarray:
    """1 onde há degradê liso (céu, névoa), 0 onde há textura ou traço."""
    g = cv2.cvtColor(u8(rgb), cv2.COLOR_RGB2GRAY).astype(np.float32)
    g = cv2.GaussianBlur(g, (0, 0), 1.2)
    m = np.sqrt(cv2.Sobel(g, cv2.CV_32F, 1, 0) ** 2 + cv2.Sobel(g, cv2.CV_32F, 0, 1) ** 2) / 8
    m = cv2.GaussianBlur(cv2.dilate(m, np.ones((5, 5), np.uint8)), (0, 0), 3)
    return np.clip((4.0 - m) / 2.5, 0, 1)


def kmeans(x: np.ndarray, pesos: np.ndarray, k: int, semente: int, voltas: int = 14) -> np.ndarray:
    """K-médias ponderado e determinístico (semeadura k-means++)."""
    x = x.astype(np.float64)
    pesos = pesos.astype(np.float64)
    rng = np.random.default_rng(semente)
    unicos = np.unique(x, axis=0)
    if len(unicos) <= k:
        return unicos
    centros = np.empty((k, x.shape[1]))
    centros[0] = x[rng.choice(len(x), p=pesos / pesos.sum())]
    d2 = ((x - centros[0]) ** 2).sum(axis=1)
    for c in range(1, k):
        p = d2 * pesos
        total = p.sum()
        if total <= 0:
            centros[c:] = unicos[rng.choice(len(unicos), k - c)]
            break
        centros[c] = x[rng.choice(len(x), p=p / total)]
        d2 = np.minimum(d2, ((x - centros[c]) ** 2).sum(axis=1))
    for _ in range(voltas):
        _, rot = cKDTree(centros).query(x)
        soma_p = np.bincount(rot, weights=pesos, minlength=k)
        usados = soma_p > 0
        for d in range(x.shape[1]):
            soma = np.bincount(rot, weights=pesos * x[:, d], minlength=k)
            centros[usados, d] = soma[usados] / soma_p[usados]
    return centros


def quantizar(pecas: list[np.ndarray], cores: int = 224, semi: int = 44, ruido: float = 7.0,
              semente: int = 5, reforco_liso: float = 4.0, pesos_pecas: tuple = (),
              raro: float = 0.0) -> list[np.ndarray]:
    """Uma paleta para todas as peças (uint8 RGBA): no máximo `cores` cores visíveis, pontilhado só no liso."""
    rng = np.random.default_rng(semente)
    lisos, opacos, pesos, meios = [], [], [], []
    for i, peca in enumerate(pecas):
        a = peca[..., 3]
        liso = mapa_liso(peca[..., :3])
        lisos.append(liso)
        cheios = a > 247
        opacos.append(peca[..., :3][cheios])
        peso_peca = pesos_pecas[i] if i < len(pesos_pecas) else 1.0      # peças pequenas pesam mais
        pesos.append((1.0 + reforco_liso * liso[cheios]) * peso_peca)
        meio = (a >= 8) & (a <= 247)
        meios.append(peca[meio])
    pix = np.concatenate(opacos).astype(np.float32)
    peso = np.concatenate(pesos)
    if raro:                                    # cores raras (flores, frutas) não se perdem na paleta menor
        caixa = (pix // 24).astype(np.int64)
        caixa = caixa[:, 0] * 144 + caixa[:, 1] * 12 + caixa[:, 2]
        peso = peso * (len(pix) / np.bincount(caixa)[caixa]) ** raro
    meio_pix = np.concatenate(meios).astype(np.float32) if meios else np.zeros((0, 4), np.float32)
    n_semi = min(semi, len(np.unique(meio_pix, axis=0))) if len(meio_pix) else 0

    amostra = rng.choice(len(pix), min(len(pix), 70000), replace=False, p=peso / peso.sum())
    cheias = kmeans(pix[amostra] * PESOS_COR, np.ones(len(amostra)), cores - n_semi, semente) / PESOS_COR
    paleta = np.round(np.clip(cheias, 0, 255)).astype(np.float32)
    arvore = cKDTree(paleta * PESOS_COR)

    meias = np.zeros((0, 4), np.float32)
    arvore_meia = None
    if n_semi:
        premult = meio_pix.copy()
        premult[:, :3] *= premult[:, 3:4] / 255.0
        pesos4 = np.array([*PESOS_COR, 2.0], np.float32)
        escolha = rng.choice(len(premult), min(len(premult), 30000), replace=False)
        centros = kmeans(premult[escolha] * pesos4, np.ones(len(escolha)), n_semi, semente + 1) / pesos4
        alfa = np.clip(np.round(centros[:, 3]), 8, 247)
        cor = np.clip(np.round(centros[:, :3] * 255.0 / alfa[:, None]), 0, 255)
        meias = np.concatenate([cor, alfa[:, None]], axis=1).astype(np.float32)
        pm = meias.copy()
        pm[:, :3] *= pm[:, 3:4] / 255.0
        arvore_meia = cKDTree(pm * pesos4)

    saida = []
    for peca, liso in zip(pecas, lisos):
        a = peca[..., 3]
        novo = np.zeros_like(peca)
        cheios = a > 247
        if cheios.any():
            h, w = a.shape
            padrao = np.tile(BAYER8, (h // 8 + 1, w // 8 + 1))[:h, :w]
            valor = peca[..., :3].astype(np.float32) + (padrao * ruido * liso)[..., None]
            _, idx = arvore.query(np.clip(valor[cheios], 0, 255) * PESOS_COR)
            novo[cheios] = np.concatenate([paleta[idx], np.full((len(idx), 1), 255, np.float32)], axis=1).astype(np.uint8)
        meio = (a >= 8) & (a <= 247)
        if meio.any():
            pesos4 = np.array([*PESOS_COR, 2.0], np.float32)
            premult = peca[meio].astype(np.float32)
            premult[:, :3] *= premult[:, 3:4] / 255.0
            _, idx = arvore_meia.query(premult * pesos4)
            novo[meio] = meias[idx].astype(np.uint8)
        saida.append(novo)
    return saida


# ─────────────────────────── Jobs, disposições e exports ───────────────────────────

def desenho(ident: str, mestra: np.ndarray, pivo: tuple[float, float]) -> dict:
    h, w = mestra.shape[:2]
    if w % 2 or h % 2:
        raise Lote5Error(f"{ident}: mestra ímpar {w}x{h}")
    return {"id": ident, "width": w // 2, "height": h // 2, "pivot_x": float(pivo[0]), "pivot_y": float(pivo[1]),
            "sockets": [], "rects": []}


def gravar_contexto(contexto: str, desenhos: list[tuple[str, np.ndarray, tuple[float, float], str]]) -> None:
    """desenhos: (id, mestra 2x uint8, pivô lógico, destino na biblioteca). Grava exports, cópias e job."""
    for ident, mestra, _, destino in desenhos:
        dados = png_bytes(mestra)
        gravar(f"art/export_{contexto}/2x/{ident}@2x.png", dados)
        gravar(destino, dados)
    job = {"schema_version": 1, "context": contexto, "variants": [],
           "drawings": sorted((desenho(i, m, p) for i, m, p, _ in desenhos), key=lambda d: d["id"]), "clips": []}
    gravar(f"art/jobs/{contexto}.job.json", json_bytes(job))


def arredondar(v: float) -> float:
    return round(float(v), 3)


def anfitriao_mestra(origem: str, altura_tela: float) -> np.ndarray:
    """Anfitrião do lote 6 na altura pedida (lógico = tela / escala das camadas; mestra = 2x)."""
    a = abrir(origem).astype(np.float32)
    alto = int(round(altura_tela / ESCALA_CAMADA)) * 2
    largo = max(2, int(round(a.shape[1] * alto / a.shape[0] / 2.0)) * 2)
    return u8(redimensionar(a, largo, alto))


def etapa_parallax(contextos: list[str]) -> None:
    for contexto in contextos:
        prefixo, _, _ = FONTES_PARALLAX[contexto]
        cheias = [carregar_camada(contexto, i) for i in range(1, 5)]
        cheias = [alisar_cor(c, *ALISAR.get((contexto, i), ALISAR_PADRAO[i])) for i, c in enumerate(cheias)]
        if contexto == "splash_ilha2":
            # a névoa que some no corte das camadas 2 e 3 vira cor sobre o que está atrás
            linha = int(CORTE_FLORESTA * 0.75)
            assentar_degrades(cheias, 1, linha - 4, linha + 130)
            assentar_degrades(cheias, 2, linha, linha + 230)
        palco = np.zeros((MESTRA_CHEIA[1], MESTRA_CHEIA[0], 3), np.float32)
        for camada in cheias:
            sobre(palco, camada)
        nome_palco = prefixo.split("_")[1] if prefixo != "env_lib" else "biblioteca"
        gravar(f"{PALCOS_REL}/env_stage_{nome_palco}_backdrop.png", png_bytes(u8(palco[27:27 + 1080, 48:48 + 1920])))

        visiveis = esconder_cobertos(cheias)
        caixas = [caixa_visivel(c) for c in visiveis]
        cortes = [u8(c[y0:y1, x0:x1]) for c, (x0, y0, x1, y1) in zip(visiveis, caixas)]
        desenhos, camadas_layout = [], []
        hospede = ANFITRIOES.get(contexto)
        if hospede:
            ident, origem, _, x_tela, y_tela, altura = hospede
            cortes.append(anfitriao_mestra(origem, altura))
        cortes = quantizar(cortes, **{**PALETA_PADRAO, **PALETA.get(contexto, {})})
        for i, ((x0, y0, _, _), corte) in enumerate(zip(caixas, cortes)):
            ident = f"{prefixo}_l{i + 1}"
            desenhos.append((ident, corte, (0.0, 0.0), f"{CAMADAS_REL}/{ident}.png"))
            camadas_layout.append({"id": ident, "x": arredondar(CANTO[0] + x0 / 2 * ESCALA_CAMADA),
                                   "y": arredondar(CANTO[1] + y0 / 2 * ESCALA_CAMADA), "scale": ESCALA_CAMADA,
                                   "parallax": PARALLAX[i]})
        if hospede:
            ident, _, _, x_tela, y_tela, _ = hospede
            mestra = cortes[-1]
            pivo = (mestra.shape[1] / 4, mestra.shape[0] / 2 - 1)
            desenhos.append((ident, mestra, pivo, f"{ANFITRIOES_REL}/chr_{ident}.png"))
            camadas_layout.append({"id": ident, "x": x_tela, "y": y_tela, "scale": ESCALA_CAMADA, "parallax": 1.0})
        gravar_contexto(contexto, desenhos)
        gravar(f"{ATLAS_REL}/{contexto}.layout.json",
               json_bytes({"schema_version": 1, "context": contexto, "layers": camadas_layout}))
        area = sum(c.shape[0] * c.shape[1] for c in cortes)
        print(f"{contexto}: {len(desenhos)} desenhos, {area / 1e6:.2f} MP  " +
              "  ".join(f"{d[0].split('_')[-1]}={d[1].shape[1]}x{d[1].shape[0]}" for d in desenhos))


# Ajustes por camada: alisamento (sigma da cor, sigma do espaço) e paleta por contexto. O alisamento tira o ruído de
# JPEG que pesa no PNG (os traços ficam) e "raro" guarda as cores pouco frequentes; é o que mantém o orçamento.
ALISAR_PADRAO = ((26.0, 3.0), (22.0, 3.0), (20.0, 2.5), (20.0, 2.5))
ALISAR: dict[tuple[str, int], tuple[float, float]] = {}
PALETA_PADRAO = {"cores": 192, "ruido": 3.0, "raro": 0.4}
PALETA: dict[str, dict] = {contexto: {"pesos_pecas": (1.0, 1.0, 1.0, 1.0, 6.0)} for contexto in ANFITRIOES}
ALISAR_MAPA = (28.0, 4.0)
PALETA_MAPA = {"cores": 176, "ruido": 2.5, "raro": 0.45, "pesos_pecas": (1.0, 6.0, 6.0)}


# ─────────────────────────── Preenchimentos (limpeza de pinturas), determinísticos ───────────────────────────

def circulo(x: float, y: float, r: float) -> tuple:
    return ("e", x, y, r, r)


def elipse(x: float, y: float, rx: float, ry: float) -> tuple:
    return ("e", x, y, rx, ry)


def retangulo(x0: float, y0: float, x1: float, y1: float) -> tuple:
    return ("r", x0, y0, x1, y1)


def poligono(*pontos: tuple) -> tuple:
    return ("p", pontos)


def mascara(formas: list[tuple], tamanho: tuple[int, int], dilata: int = 3) -> np.ndarray:
    """Máscara booleana (altura x largura) das formas, engordada de `dilata` pixels."""
    w, h = tamanho
    m = np.zeros((h, w), np.uint8)
    for f in formas:
        if f[0] == "e":
            _, x, y, rx, ry = f
            cv2.ellipse(m, (int(x), int(y)), (int(rx), int(ry)), 0, 0, 360, 1, -1)
        elif f[0] == "r":
            _, x0, y0, x1, y1 = f
            cv2.rectangle(m, (int(x0), int(y0)), (int(x1), int(y1)), 1, -1)
        else:
            cv2.fillPoly(m, [np.array(f[1], np.int32)], 1)
    if dilata:
        m = cv2.dilate(m, np.ones((2 * dilata + 1, 2 * dilata + 1), np.uint8))
    return m > 0


def empurra_puxa(valores: np.ndarray, peso: np.ndarray) -> np.ndarray:
    """Interpolação suave em pirâmide: onde o peso é zero, vale a média dos vizinhos conhecidos."""
    niveis = [((valores * peso[..., None]).astype(np.float32), peso.astype(np.float32))]
    while min(niveis[-1][1].shape) > 1:
        v, w = niveis[-1]
        novo = (max(1, w.shape[1] // 2), max(1, w.shape[0] // 2))
        niveis.append((cv2.resize(v, novo, interpolation=cv2.INTER_AREA).reshape(novo[1], novo[0], -1),
                       cv2.resize(w, novo, interpolation=cv2.INTER_AREA).reshape(novo[1], novo[0])))
    v, w = niveis[-1]
    base = v / np.maximum(w[..., None], 1e-6)
    for v, w in reversed(niveis[:-1]):
        cima = cv2.resize(base, (w.shape[1], w.shape[0]), interpolation=cv2.INTER_LINEAR).reshape(v.shape)
        confianca = np.clip(w * 2.0, 0, 1)[..., None]
        base = v / np.maximum(w[..., None], 1e-6) * confianca + cima * (1 - confianca)
    return base


def semear_grao(grao: np.ndarray, forma: tuple[int, int], semente: int, lado: int = 56, passo: int = 28) -> np.ndarray:
    """Espalha pedaços (média zero) do grão do terreno, sem emendas, mantendo o contraste."""
    rng = np.random.default_rng(semente)
    altura, largura = forma
    lado = min(lado, grao.shape[0], grao.shape[1])
    janela = np.hanning(lado + 2)[1:-1].astype(np.float32)
    janela = np.outer(janela, janela)
    soma = np.zeros((altura + 2 * lado, largura + 2 * lado, 3), np.float32)
    norma = np.zeros((altura + 2 * lado, largura + 2 * lado), np.float32)
    for y in range(0, altura + lado, passo):
        for x in range(0, largura + lado, passo):
            py = int(rng.integers(grao.shape[0] - lado + 1))
            px = int(rng.integers(grao.shape[1] - lado + 1))
            pedaco = grao[py:py + lado, px:px + lado]
            if rng.random() < 0.5:
                pedaco = pedaco[:, ::-1]
            soma[y:y + lado, x:x + lado] += pedaco * janela[..., None]
            norma[y:y + lado, x:x + lado] += janela ** 2
    meio = lado // 2
    textura = soma / np.sqrt(np.maximum(norma, 1e-6))[..., None]
    return textura[meio:meio + altura, meio:meio + largura]


def recortar_enfeite(original: np.ndarray, ret: tuple, t0: float = 14.0, t1: float = 34.0) -> np.ndarray:
    """Recorta um objeto pequeno de um terreno liso (RGBA, cor descontaminada do fundo)."""
    x0, y0, x1, y1 = ret
    p = original[y0:y1, x0:x1].astype(np.float32)
    fundo = np.median(np.concatenate([p[0], p[-1], p[:, 0], p[:, -1]]), axis=0)
    alfa = np.clip((np.linalg.norm(p - fundo, axis=2) - t0) / (t1 - t0), 0, 1)
    forte = ndi.binary_fill_holes(ndi.binary_closing(alfa > 0.5, iterations=2))
    rotulos, n = ndi.label(forte)
    if n:
        areas = ndi.sum_labels(forte, rotulos, range(1, n + 1))
        forte = np.isin(rotulos, 1 + np.flatnonzero(areas >= 0.25 * areas.max()))
    perto = cv2.dilate(forte.astype(np.uint8), np.ones((5, 5), np.uint8)) > 0
    alfa = np.where(forte, 1.0, np.where(perto, alfa, 0.0))
    yy, xx = np.mgrid[0:alfa.shape[0], 0:alfa.shape[1]].astype(np.float32)
    borda = np.minimum(np.minimum(xx, alfa.shape[1] - 1 - xx), np.minimum(yy, alfa.shape[0] - 1 - yy))
    alfa = alfa * np.clip(borda / 4.0, 0, 1)
    cor = (p - (1 - alfa[..., None]) * fundo) / np.maximum(alfa[..., None], 0.05)
    return np.dstack([np.clip(cor, 0, 255), alfa * 255.0]).astype(np.float32)


def colar_enfeite(img: np.ndarray, sprite: np.ndarray, cx: float, baixo: float, escala: float = 1.0,
                  espelha: bool = False) -> None:
    if espelha:
        sprite = sprite[:, ::-1]
    if escala != 1.0:
        sprite = redimensionar(sprite, round(sprite.shape[1] * escala), round(sprite.shape[0] * escala))
    sobre(img, sprite, round(cx - sprite.shape[1] / 2), round(baixo - sprite.shape[0]))


# ─────────────────────────── Mapas internos ───────────────────────────
# Coordenadas no recorte 2580x1010 da área do mapa (kit do lote 5).

MAPA_FONTE = "assets/art/_inbox_raw/lote5_krita_review/03_mapas_internos/map_isl0{}_area_do_mapa__raw_crop.png"
TAM_MAPA = (2580, 1010)
MESTRA_MAPA = (2304, 888)
CORTE_Y = 8                             # linhas cortadas em cima e embaixo (aspecto 1152x444)
MIOLO = (48, 46, 2530, 972)             # área útil dentro da moldura de pergaminho
MAPAS_REL = "assets/art/maps/island_maps"
UI_MAPA_REL = "assets/art/ui/map"
LOGO_REL = "assets/art/ui/logo"


def _estrelas(*centros: tuple, rx: int = 62, ry: int = 30) -> list:
    return [[elipse(x, y, rx, ry)] for x, y in centros]


def _placas(*caixas: tuple) -> list:
    return [[retangulo(*c)] for c in caixas]


def _medalhoes(*centros: tuple, r: int = 68) -> list:
    return [[circulo(x, y, r)] for x, y in centros]


# trilha pontilhada comum ao modelo das ilhas 2, 4 e 6 (e, em parte, 1)
PONTOS_A = [(412, 505), (454, 479), (497, 457), (542, 438), (588, 423), (635, 411)]
PONTOS_B = [(815, 413), (861, 427), (903, 447), (945, 472), (987, 497), (1031, 519), (1077, 533)]
PONTOS_C = [(1251, 512), (1290, 486), (1324, 455), (1359, 420), (1402, 387)]
PONTOS_D = [(1552, 294), (1587, 267), (1626, 244), (1668, 228), (1711, 217)]
PONTOS_E = [(1572, 362), (1615, 377), (1655, 400), (1692, 427), (1730, 455), (1769, 474), (1811, 490)]

_PLACA_2 = [(580, 473, 874, 527)]
_GALHO_1 = poligono((970, 805), (1010, 795), (1100, 815), (1190, 790), (1300, 768), (1305, 800), (1230, 822),
                    (1112, 866), (1040, 852), (975, 832))
_GALHO_2 = poligono((1555, 730), (1640, 710), (1702, 718), (1772, 744), (1842, 770), (1836, 802), (1760, 786),
                    (1690, 756), (1610, 746), (1560, 764))
_GALHO_3 = poligono((2170, 770), (2215, 735), (2258, 700), (2266, 660), (2226, 652), (2230, 612), (2280, 592),
                    (2322, 592), (2330, 538), (2368, 528), (2368, 590), (2342, 620), (2374, 640), (2372, 672),
                    (2322, 682), (2314, 722), (2270, 762), (2182, 812))
_PLACA_BONUS_3 = [retangulo(1788, 872, 2212, 930), retangulo(1858, 924, 2140, 972)]
_PLACA_BONUS_2 = [retangulo(1180, 854, 1686, 910), retangulo(1288, 904, 1572, 950)]
_PLACA_BONUS_1 = [retangulo(518, 872, 1026, 930), retangulo(630, 924, 914, 972)]
_CARTAZ = poligono((80, 775), (262, 718), (308, 720), (536, 764), (540, 822), (502, 862), (500, 922), (390, 920),
                   (342, 975), (248, 975), (242, 900), (96, 890))
# placa "minijogos bônus", nomes e selos das barracas e os fios de luz que levam a elas
_LETREIROS = [[_CARTAZ], _PLACA_BONUS_1, _PLACA_BONUS_2, _PLACA_BONUS_3, [_GALHO_1], [_GALHO_2], [_GALHO_3]]

MAPAS: dict[int, dict] = {
    1: {
        "pontos": [(412, 505), (454, 479), (497, 457), (542, 438), (588, 423), (635, 411), (815, 413), (861, 427),
                   (903, 447), (945, 472), (987, 497), (1031, 518), (1076, 532), (1251, 512), (1289, 485),
                   (1324, 455), (1359, 420), (1402, 387), *PONTOS_D, (1572, 362), (1615, 377), (1655, 400),
                   (1692, 427), (1730, 454), (1769, 474), (1811, 490)],
        "brilho": PONTOS_D,
        "pecas": [
            *_estrelas((334, 468), (726, 322), (1167, 460), (1485, 262), (1900, 413)),
            [elipse(2270, 272, 86, 38)],
            *_placas((208, 616, 462, 682), (576, 466, 876, 532), (1028, 606, 1304, 672), (1362, 408, 1608, 470),
                     (1742, 560, 2058, 622), (1650, 272, 1958, 338), (2100, 466, 2466, 530)),
            [poligono((1955, 470), (2040, 478), (2088, 462), (2148, 432), (2196, 406), (2218, 450), (2166, 486),
                      (2086, 516), (1956, 526))],
            *_medalhoes((334, 552), (726, 403), (1167, 542), (1485, 345), (1900, 495)),
            [circulo(1805, 200, 150), poligono((1760, 90), (1795, 30), (1852, 28), (1872, 72), (1874, 112),
                                              (1862, 205), (1800, 248), (1730, 252), (1724, 214), (1758, 150))],
            [circulo(2270, 383, 150)],
        ],
        "faixa": [[poligono((66, 762), (250, 716), (520, 696), (588, 618), (1002, 618), (1002, 744),
                            (1286, 744), (1286, 590), (1626, 590), (1642, 698), (1790, 634), (2198, 634),
                            (2242, 720), (2234, 650), (2258, 596), (2298, 538), (2374, 538),
                            (2374, 702), (2322, 798), (2242, 824), (2212, 974), (66, 974))]],
        "enfeites": [((88, 656, 186, 736), 640, 896, 1.0, False), ((2393, 585, 2470, 640), 1420, 860, 1.0, True),
                     ((2362, 672, 2432, 738), 1110, 760, 1.0, False), ((2274, 852, 2334, 904), 1840, 790, 1.1, True),
                     ((136, 552, 200, 596), 2040, 900, 1.0, False)],
    },
    2: {
        "pontos": PONTOS_A + PONTOS_B + PONTOS_C + PONTOS_D + PONTOS_E,
        "pecas": [
            *_estrelas((335, 470), (726, 322), (1167, 462), (1485, 264), (1900, 413)),
            [elipse(2270, 272, 86, 38)],
            *_placas((210, 622, 460, 678), *_PLACA_2, (970, 281, 1230, 334), (1030, 611, 1302, 667),
                     (1655, 279, 1950, 333), (1346, 413, 1624, 469), (1770, 562, 2034, 620), (2104, 470, 2464, 528)),
            [retangulo(1058, 158, 1142, 264)], [retangulo(1760, 154, 1844, 260)],
            [poligono((458, 300), (470, 268), (505, 256), (562, 262), (578, 300), (562, 332), (582, 380),
                      (566, 398), (450, 398), (434, 372), (452, 330), (470, 312))],
            *_medalhoes((726, 403), (1167, 542), (1485, 343), (1900, 495)),
            [circulo(2270, 381, 126)],
            [circulo(336, 550, 80), poligono((268, 290), (290, 243), (345, 236), (398, 268), (408, 300),
                                              (388, 332), (388, 400), (374, 444), (360, 470), (392, 520),
                                              (300, 522), (262, 560), (232, 604), (192, 638), (174, 624),
                                              (196, 520), (212, 466), (236, 418), (256, 340))],
        ],
        "faixa": _LETREIROS,
        "blocos": True,
        # objetos inconfundíveis: ficam na arte, mas nunca são copiados nem cobertos
        "nao_copiar": [retangulo(590, 610, 830, 820), retangulo(1275, 585, 1605, 850), retangulo(1800, 625, 2200, 875),
                       retangulo(1420, 400, 1620, 580), retangulo(780, 90, 1100, 340), retangulo(850, 400, 1010, 520),
                       retangulo(1940, 380, 2170, 520), retangulo(2270, 640, 2350, 700), retangulo(640, 360, 720, 420),
                       retangulo(2270, 876, 2330, 920), retangulo(2460, 440, 2520, 500)],
        "areia": (439, 506, 459, 520),
        "letreiro": {"matiz": (28, 80), "saturacao": 60, "de_y": 620, "ate_x": 2580, "fecho": 9, "bloco": 96},
    },
    3: {
        "pontos": [(410, 606), (450, 576), (492, 547), (537, 522), (582, 500), (630, 480), (677, 466), (855, 382),
                   (894, 351), (933, 320), (976, 294), (1021, 269), (1218, 268), (1262, 290), (1303, 317),
                   (1342, 349), (1381, 381), (1422, 413), (1464, 441), (1510, 463), (1558, 478), (1608, 483),
                   (1758, 388), (1780, 348), (1810, 298), (1968, 245), (2013, 263), (2055, 290), (2090, 322),
                   (2120, 360), (2142, 403), (2168, 443), (2193, 482)],
        "pecas": [
            *_estrelas((335, 581), (775, 355), (1705, 393), (1877, 128), (2270, 453), rx=60, ry=26),
            *_placas((200, 750, 472, 800), (606, 526, 948, 572), (970, 326, 1266, 398), (1592, 564, 1820, 608),
                     (1756, 300, 1998, 345), (2100, 653, 2438, 699)),
            *_medalhoes((335, 673), (775, 447), (1705, 484), (1877, 220)),
            [elipse(1118, 270, 150, 118), poligono((1060, 75), (1098, 42), (1170, 48), (1176, 80), (1166, 96),
                                              (1168, 130), (1152, 170), (1150, 202), (1122, 218), (1062, 248),
                                              (1042, 244), (1068, 180), (1070, 130), (1068, 100))],
            [circulo(2270, 560, 100), elipse(2270, 522, 94, 84)],
            [retangulo(1030, 30, 1206, 168)],        # bandeirinhas atrás do papagaio
        ],
        "bandeirinhas": [
            ([(1064, 107), (1130, 96), (1214, 71)],
             [(1108, (458, 118, 536, 172)), (1176, (782, 126, 860, 180))]),
            ([(1792, 129), (1868, 137), (1946, 133)], [(1868, (670, 128, 750, 182))]),
        ],
        "faixa": [
            [poligono((196, 838), (262, 820), (382, 826), (418, 662), (470, 650), (762, 640), (1012, 640),
                      (1244, 598), (1508, 598), (1508, 660), (1772, 640), (2022, 640), (2062, 706),
                      (2242, 700), (2242, 790), (2152, 832), (2112, 882), (2112, 975), (212, 975))],
            [poligono((1938, 438), (1996, 432), (2052, 450), (2062, 500), (2012, 522), (1992, 560),
                      (2012, 590), (2100, 584), (2168, 558), (2184, 612), (2122, 627), (1990, 627),
                      (1938, 592), (1932, 530)),
             circulo(1956, 525, 22), circulo(2032, 592, 20), circulo(2215, 762, 22)],
        ],
        "enfeites": [((136, 588, 184, 622), 560, 905, 1.3, False), ((1436, 228, 1650, 384), 1180, 952, 0.75, False),
                     ((136, 588, 184, 622), 1720, 870, 1.2, True), ((184, 540, 220, 580), 900, 800, 1.2, False)],
    },
    4: {
        "pontos": PONTOS_A + PONTOS_B + PONTOS_C + PONTOS_D + PONTOS_E,
        "pecas": [
            *_estrelas((334, 470), (726, 322), (1167, 462), (1485, 264), (1900, 413)),
            [elipse(1800, 135, 70, 30)], [elipse(2270, 272, 86, 38)],
            *_placas((188, 621, 482, 678), (580, 469, 872, 527), (1008, 609, 1314, 667), (1318, 411, 1652, 499),
                     (1658, 277, 1944, 334), (1722, 563, 2080, 619), (2086, 469, 2464, 528)),
            [poligono((278, 300), (330, 286), (370, 246), (420, 232), (472, 244), (498, 268), (492, 288),
                      (446, 292), (492, 300), (474, 322), (434, 320), (432, 346), (466, 380), (452, 394),
                      (414, 376), (382, 398), (340, 422), (296, 412), (292, 372), (302, 322), (282, 318)),
             elipse(378, 396, 142, 36)],
            *_medalhoes((334, 552), (726, 403), (1167, 542), (1900, 495)),
            [circulo(1800, 213, 74)],
            [circulo(2270, 381, 126)],
            [circulo(1485, 345, 80), poligono((1468, 150), (1498, 104), (1562, 104), (1584, 150), (1584, 176),
                                              (1622, 198), (1652, 258), (1664, 330), (1664, 362), (1674, 458),
                                              (1638, 458), (1588, 392), (1556, 362), (1536, 330), (1536, 302),
                                              (1506, 292), (1492, 252), (1486, 200), (1464, 180))],
        ],
        "faixa": [*_LETREIROS,       # e os botos saltando pelas argolas
                  [poligono((1792, 668), (1870, 636), (2030, 640), (2150, 690), (2160, 830), (2100, 862),
                            (1800, 862), (1776, 760))]],
        "blocos": True,
        # palafitas, casas, pontes, cachoeira, flores e vitórias-régias: nunca são copiadas
        "nao_copiar": [retangulo(590, 610, 1005, 885), retangulo(1270, 585, 1610, 850), retangulo(500, 150, 610, 280),
                       retangulo(730, 150, 880, 280), retangulo(780, 90, 1100, 340), retangulo(850, 400, 1010, 520),
                       retangulo(1060, 190, 1520, 480), retangulo(1940, 380, 2170, 520),
                       retangulo(1400, 500, 1480, 560), retangulo(480, 300, 610, 380), retangulo(700, 290, 790, 350),
                       retangulo(1140, 500, 1200, 560), retangulo(1520, 500, 1720, 620),
                       retangulo(1620, 540, 1720, 600), retangulo(840, 560, 1070, 640),
                       retangulo(1010, 530, 1110, 580)],
        "areia": (439, 506, 459, 520),
        "letreiro": {"matiz": (80, 112), "saturacao": 45, "de_y": 520, "ate_x": 2580, "fecho": 9, "bloco": 96},
    },
    5: {
        "pontos": [(435, 467), (474, 443), (516, 421), (557, 402), (602, 382), (648, 369), (828, 351), (877, 353),
                   (924, 360), (971, 371), (1018, 383), (1213, 434), (1260, 443), (1303, 449), (1353, 450),
                   (1400, 447), (1447, 440), (1602, 373), (1635, 342), (1669, 313), (1706, 287), (1745, 264),
                   (1916, 250), (1961, 265), (2005, 285), (2048, 310), (2085, 337), (2121, 369), (2154, 404)],
        "raio_ponto": 25,
        "pecas": [
            *_estrelas((358, 413), (737, 257), (1535, 334), (1828, 133), rx=60, ry=26),
            [elipse(2246, 326, 94, 40)],
            [retangulo(790, 242, 860, 325)],
            *_placas((218, 579, 499, 643), (618, 421, 859, 485), (989, 481, 1260, 575), (1388, 498, 1682, 561),
                     (1716, 300, 1942, 400), (2066, 570, 2426, 635)),
            *_medalhoes((737, 350), (1535, 427)),
            [circulo(1828, 229, 80)],
            [circulo(358, 510, 76), retangulo(264, 424, 366, 506), retangulo(390, 496, 456, 582)],
            [circulo(1123, 411, 130), poligono((1084, 230), (1136, 216), (1176, 232), (1182, 264), (1172, 272),
                                              (1170, 302), (1154, 352), (1154, 374), (1122, 384), (1094, 374),
                                              (1060, 402), (1044, 398), (1068, 340), (1078, 300), (1082, 268),
                                              (1078, 250))],
            [circulo(2245, 485, 136), retangulo(2174, 344, 2316, 430)],
        ],
        "faixa": [
            [poligono((130, 788), (276, 750), (342, 754), (522, 800), (522, 822), (600, 826), (612, 640),
                      (642, 592), (762, 582), (946, 620), (952, 700), (1040, 718), (1166, 740),
                      (1166, 608), (1302, 598), (1492, 604), (1502, 700), (1692, 718), (1696, 590),
                      (1792, 578), (2052, 598), (2052, 720), (2100, 640), (2202, 700), (2292, 820),
                      (2286, 880), (2060, 890), (2040, 1010), (140, 1010))],
            [poligono((376, 646), (422, 636), (474, 690), (532, 738), (606, 752), (604, 802), (518, 788),
                      (436, 732), (386, 690))],
            [retangulo(492, 878, 618, 1002), retangulo(1162, 958, 1482, 1000)],
        ],
    },
    6: {
        "pontos": PONTOS_B + PONTOS_C + PONTOS_D + PONTOS_E,
        "pecas": [
            *_estrelas((334, 470), (726, 322), (1167, 462), (1485, 264), (1900, 413)),
            [elipse(1800, 135, 70, 30)], [elipse(2270, 272, 86, 38)],
            *_placas((162, 620, 510, 678), (606, 470, 848, 528), (1006, 609, 1330, 667), (1343, 414, 1627, 473),
                     (1666, 276, 1934, 335), (1731, 561, 2068, 621), (2088, 469, 2462, 528)),
            *_medalhoes((334, 552), (726, 403), (1485, 345), (1900, 495)),
            [circulo(1800, 213, 74)],
            [circulo(2270, 383, 122)],
            [circulo(1167, 542, 80), poligono((1138, 330), (1152, 302), (1178, 286), (1218, 284), (1252, 296),
                                              (1272, 340), (1300, 388), (1336, 438), (1350, 520), (1358, 600),
                                              (1350, 678), (1324, 696), (1288, 602), (1248, 542), (1224, 502),
                                              (1214, 524), (1178, 524), (1178, 490), (1200, 468), (1178, 420),
                                              (1150, 392), (1136, 364))],
        ],
        "faixa": _LETREIROS,
        "blocos": True,
        # menino e onça, bancada, gramofone, torre, lanternas, casas e pontes: nunca são copiados
        "nao_copiar": [retangulo(170, 230, 690, 580), retangulo(620, 600, 960, 900), retangulo(1780, 640, 2110, 890),
                       retangulo(1890, 40, 2210, 540), retangulo(1540, 450, 1720, 720),
                       retangulo(1600, 560, 1960, 760), retangulo(2370, 230, 2450, 320), retangulo(60, 200, 220, 330),
                       retangulo(190, 310, 310, 470), retangulo(500, 150, 880, 290), retangulo(780, 90, 1100, 340),
                       retangulo(1070, 190, 1500, 490), retangulo(40, 620, 210, 780), retangulo(1060, 580, 1500, 860),
                       retangulo(430, 520, 700, 790), retangulo(850, 400, 1010, 520)],
        "areia": (781, 363, 801, 377),
        "letreiro": {"matiz": (22, 85), "saturacao": 70, "de_y": 420, "ate_x": 1700, "fecho": 25, "bloco": 64},
    },
}


def refazer_bandeirinhas(img: np.ndarray, original: np.ndarray, corda: list, bandeiras: list) -> None:
    """Redesenha a corda (polilinha) e pendura bandeirinhas recortadas do próprio mapa."""
    tela = u8(img)
    cv2.polylines(tela, [np.array(corda, np.int32)], False, (133, 88, 52), 4, cv2.LINE_AA)
    img[...] = tela.astype(np.float32)
    xs, ys = [p[0] for p in corda], [p[1] for p in corda]
    for x, ret in bandeiras:
        y = float(np.interp(x, xs, ys))
        inclinacao = float(np.interp(x + 30, xs, ys) - np.interp(x - 30, xs, ys)) / 60.0
        bandeira = recortar_enfeite(original, ret, 24.0, 48.0)
        h, w = bandeira.shape[:2]
        giro = cv2.getRotationMatrix2D((w / 2, 5.0), -math.degrees(math.atan(inclinacao)), 1.0)
        giro[0, 2] += 8
        giro[1, 2] += 8
        premult = bandeira.copy()
        premult[..., :3] *= premult[..., 3:4] / 255.0
        girada = cv2.warpAffine(premult, giro, (w + 16, h + 16), flags=cv2.INTER_LINEAR)
        girada[..., :3] /= np.maximum(girada[..., 3:4] / 255.0, 1e-6)
        sobre(img, np.clip(girada, 0, 255), int(round(x - w / 2 - 8)), int(round(y - 5 - 8)))


# ─────────────────────────── Remendo por blocos (mata e água: mapas 2, 4 e 6) ───────────────────────────
#
# Cada buraco é coberto, da borda para dentro, por blocos grandes copiados da própria arte intacta. O bloco é
# escolhido pelo que já se conhece em volta; a emenda passa pelo corte mínimo (onde as duas imagens mais se
# parecem) e, no fim, os gradientes dos blocos são reintegrados (Poisson), para não sobrar degrau de cor.

BLOCO = 96
BUSCA = (700, 160)              # alcance (x, y) da primeira procura; sem bloco livre, dobra e depois abrange tudo
PESO_BUSCA = (0.004, 0.12)      # custo por pixel de distância: o mesmo nível do terreno vale mais
PENA_REPETICAO = 14.0           # custo de voltar a copiar o mesmo trecho
LIMITE_TOM = 28.0               # maior correção de cor aplicada na emenda
ANCORA_POISSON = 0.0015         # prende a reintegração à cor composta (sem deriva)
CORTE_INFINITO = 10 ** 7
# ponte de troncos (igual nos mapas 2, 4 e 6): contorno do tabuleiro e direção das frestas entre as tábuas
TABULEIRO = ((849, 450), (870, 441), (900, 428), (910, 427), (935, 437), (965, 452), (1006, 481), (1000, 490),
             (956, 503), (928, 482), (903, 468), (884, 459), (860, 452))
DIRECAO_TABUAS = (0.86, -0.51)
LETREIRO = (46, 690, 560, 975)  # onde ficavam a placa "minijogos bônus" e a seta


def _gradiente(img: np.ndarray) -> np.ndarray:
    cinza = img @ LUMA
    gx = cv2.Sobel(cinza, cv2.CV_32F, 1, 0, ksize=3)
    gy = cv2.Sobel(cinza, cv2.CV_32F, 0, 1, ksize=3)
    return np.hypot(gx, gy) / 4.0


class Acervo:
    """De onde os blocos podem sair: a imagem e a espelhada (cheias e a meia resolução) e o que é proibido."""

    def __init__(self, img: np.ndarray, proibido: np.ndarray) -> None:
        self.cor = [img.copy(), img[:, ::-1].copy()]
        self.traco = [_gradiente(c) for c in self.cor]
        self.meia = [cv2.resize(c, None, fx=0.5, fy=0.5, interpolation=cv2.INTER_AREA) for c in self.cor]
        self.meia_traco = [_gradiente(c) for c in self.meia]
        sujo = proibido.astype(np.uint8)
        self.soma = [cv2.integral(sujo), cv2.integral(sujo[:, ::-1].copy())]
        self.uso = np.zeros(proibido.shape, np.float32)


def _livre(soma: np.ndarray, y, x, alto: int, largo: int):
    return (soma[y + alto, x + largo] - soma[y, x + largo] - soma[y + alto, x] + soma[y, x]) == 0


def escolher_bloco(acervo: Acervo, tela: np.ndarray, conhecido: np.ndarray, x0: int, y0: int, lado: int,
                   alcance: tuple, quantos: int = 24) -> tuple:
    """(custo, x, y, espelhado) do melhor bloco para o canto (x0, y0): procura a meia resolução e refina."""
    altura, largura = conhecido.shape
    molde = tela[y0:y0 + lado, x0:x0 + lado].astype(np.float32)
    peso = conhecido[y0:y0 + lado, x0:x0 + lado].astype(np.float32)
    total = max(float(peso.sum()), 1.0)
    traco = _gradiente(molde)
    meio = lado // 2
    molde_m = cv2.resize(molde, (meio, meio), interpolation=cv2.INTER_AREA)
    peso_m = (cv2.resize(peso, (meio, meio), interpolation=cv2.INTER_AREA) > 0.99).astype(np.float32)
    traco_m = _gradiente(molde_m)
    total_m = max(float(peso_m.sum()), 1.0)
    uso = cv2.boxFilter(acervo.uso, -1, (lado, lado), anchor=(0, 0), borderType=cv2.BORDER_CONSTANT)
    melhor = (math.inf, 0, 0, False)
    for espelhado in (False, True):
        k = int(espelhado)
        sx0, sx1 = max(0, x0 - alcance[0]), min(largura - lado, x0 + alcance[0])
        sy0, sy1 = max(0, y0 - alcance[1]), min(altura - lado, y0 + alcance[1])
        if espelhado:
            sx0, sx1 = largura - lado - sx1, largura - lado - sx0
        hx0, hx1, hy0, hy1 = sx0 // 2, sx1 // 2, sy0 // 2, sy1 // 2
        if hx1 < hx0 or hy1 < hy0:
            continue
        regiao = (slice(hy0, hy1 + meio), slice(hx0, hx1 + meio))
        erro = cv2.matchTemplate(acervo.meia[k][regiao], molde_m, cv2.TM_SQDIFF,
                                 mask=np.repeat(peso_m[..., None], 3, axis=2))
        erro = erro + 2.0 * cv2.matchTemplate(acervo.meia_traco[k][regiao], traco_m, cv2.TM_SQDIFF, mask=peso_m)
        v, u = np.mgrid[hy0:hy1 + 1, hx0:hx1 + 1]
        fy, fx = np.minimum(2 * v, altura - lado), np.minimum(2 * u, largura - lado)
        real_x = largura - lado - fx if espelhado else fx
        custo = (np.sqrt(np.maximum(erro, 0) / total_m) + PESO_BUSCA[0] * np.abs(real_x - x0)
                 + PESO_BUSCA[1] * np.abs(fy - y0) + PENA_REPETICAO * uso[fy, real_x])
        custo = np.where(_livre(acervo.soma[k], fy, fx, lado, lado), custo, np.inf)
        for i in np.argsort(custo, axis=None, kind="stable")[:quantos]:
            iv, iu = np.unravel_index(int(i), custo.shape)
            if not np.isfinite(custo[iv, iu]):
                break
            cy, cx = int(fy[iv, iu]), int(fx[iv, iu])
            for sy in range(max(0, cy - 1), min(altura - lado, cy + 1) + 1):
                for sx in range(max(0, cx - 1), min(largura - lado, cx + 1) + 1):
                    if not _livre(acervo.soma[k], sy, sx, lado, lado):
                        continue
                    d = acervo.cor[k][sy:sy + lado, sx:sx + lado] - molde
                    g = acervo.traco[k][sy:sy + lado, sx:sx + lado] - traco
                    e = float(np.einsum("ijk,ijk,ij->", d, d, peso) + 2.0 * np.einsum("ij,ij,ij->", g, g, peso))
                    rx = largura - lado - sx if espelhado else sx
                    c = ((e / total) ** 0.5 + PESO_BUSCA[0] * abs(rx - x0) + PESO_BUSCA[1] * abs(sy - y0)
                         + PENA_REPETICAO * float(uso[sy, rx]))
                    if c < melhor[0]:
                        melhor = (c, sx, sy, espelhado)
    return melhor


def corte_minimo(tela: np.ndarray, bloco: np.ndarray, novo: np.ndarray, obrig: np.ndarray,
                 fixo: np.ndarray) -> np.ndarray:
    """True = o pixel vem do bloco. Corte mínimo entre os pixels obrigatórios do bloco e os que ficam."""
    h, w = novo.shape
    n = h * w
    if not fixo.any():
        return np.ones((h, w), bool)
    idx = np.arange(n, dtype=np.int32).reshape(h, w)
    dif = np.sqrt(((tela - bloco) ** 2).sum(axis=2))
    dif[novo] = 0.0
    traco = _gradiente(tela) + _gradiente(bloco)
    traco[novo] = _gradiente(bloco)[novo] * 2
    linhas, colunas, capacidades = [], [], []
    for a, b, fa, fb, ta, tb in (
            (idx[:, :-1], idx[:, 1:], dif[:, :-1], dif[:, 1:], traco[:, :-1], traco[:, 1:]),
            (idx[:-1], idx[1:], dif[:-1], dif[1:], traco[:-1], traco[1:])):
        c = ((fa + fb) / (1.0 + 0.06 * (ta + tb)) * 16.0 + 1.0).astype(np.int32).ravel()
        a, b = a.ravel(), b.ravel()
        linhas += [a, b]
        colunas += [b, a]
        capacidades += [c, c]
    origem, destino = n, n + 1
    p, q = idx[obrig].ravel(), idx[fixo].ravel()
    linhas += [np.full(p.size, origem, np.int32), q]
    colunas += [p, np.full(q.size, destino, np.int32)]
    capacidades += [np.full(p.size, CORTE_INFINITO, np.int32), np.full(q.size, CORTE_INFINITO, np.int32)]
    grafo = csr_matrix((np.concatenate(capacidades), (np.concatenate(linhas), np.concatenate(colunas))),
                       shape=(n + 2, n + 2), dtype=np.int32)
    resto = (grafo - maximum_flow(grafo, origem, destino, method="dinic").flow).tocsr()
    resto.data = np.maximum(resto.data, 0)
    resto.eliminate_zeros()
    lado = np.zeros(n + 2, bool)
    lado[breadth_first_order(resto, origem, directed=True, return_predecessors=False)] = True
    return lado[:n].reshape(h, w) | obrig


def corrigir_emenda(tela: np.ndarray, bloco: np.ndarray, usar: np.ndarray, novo: np.ndarray) -> np.ndarray:
    """Correção suave de tom: a diferença medida na emenda é espalhada para dentro do bloco."""
    beira = ~usar & ~novo & (cv2.dilate(usar.astype(np.uint8), np.ones((3, 3), np.uint8)) > 0)
    if not beira.any():
        return np.zeros(tela.shape, np.float32)
    dif = np.where(beira[..., None], np.clip(tela - bloco, -LIMITE_TOM, LIMITE_TOM), 0).astype(np.float32)
    campo = empurra_puxa(dif, beira.astype(np.float32)).astype(np.float32)
    return cv2.GaussianBlur(campo, (0, 0), 3)


def anotar_gradientes(gx: np.ndarray, gy: np.ndarray, mudou: np.ndarray, fonte_cor: np.ndarray, origem: tuple,
                      destino: tuple, usar: np.ndarray) -> None:
    """Guarda o gradiente do bloco em toda aresta que toca um pixel vindo dele (inclusive na borda)."""
    (sy, sx), (y0, x0) = origem, destino
    lado = usar.shape[0]
    altura, largura = mudou.shape
    topo, esq = max(0, y0 - 1), max(0, x0 - 1)
    baixo, direita = min(altura, y0 + lado + 1), min(largura, x0 + lado + 1)
    u = np.zeros((baixo - topo, direita - esq), bool)
    u[y0 - topo:y0 - topo + lado, x0 - esq:x0 - esq + lado] = usar
    linhas = np.clip(np.arange(topo, baixo) - y0 + sy, 0, altura - 1)
    colunas = np.clip(np.arange(esq, direita) - x0 + sx, 0, largura - 1)
    p = fonte_cor[np.ix_(linhas, colunas)]
    aresta = u[:, :-1] | u[:, 1:]
    gx[topo:baixo, esq:direita - 1][aresta] = (p[:, 1:] - p[:, :-1])[aresta]
    aresta = u[:-1] | u[1:]
    gy[topo:baixo - 1, esq:direita][aresta] = (p[1:] - p[:-1])[aresta]
    mudou[y0:y0 + lado, x0:x0 + lado] |= usar


def integrar_gradientes(img: np.ndarray, gx: np.ndarray, gy: np.ndarray, mudou: np.ndarray) -> None:
    """Poisson (ancorado): cores dentro de `mudou` que seguem os gradientes guardados; o resto fica igual."""
    altura, largura = mudou.shape
    rotulos, _ = ndi.label(mudou)
    for k, (ys, xs) in enumerate(ndi.find_objects(rotulos), 1):
        y0, y1 = max(0, ys.start - 1), min(altura, ys.stop + 1)
        x0, x1 = max(0, xs.start - 1), min(largura, xs.stop + 1)
        janela = (slice(y0, y1), slice(x0, x1))
        dentro = rotulos[janela] == k
        n = int(dentro.sum())
        ident = np.full(dentro.shape, -1, np.int64)
        ident[dentro] = np.arange(n)
        cores = img[janela].astype(np.float64)
        b = ANCORA_POISSON * cores[dentro]
        diagonal = np.full(n, ANCORA_POISSON)
        linhas, colunas = [], []
        for a_id, b_id, g, ca, cb in (
                (ident[:, :-1], ident[:, 1:], gx[y0:y1, x0:x1 - 1], cores[:, :-1], cores[:, 1:]),
                (ident[:-1], ident[1:], gy[y0:y1 - 1, x0:x1], cores[:-1], cores[1:])):
            a, c = a_id.ravel(), b_id.ravel()
            g = g.astype(np.float64).reshape(-1, 3)
            ca, cb = ca.reshape(-1, 3), cb.reshape(-1, 3)
            for eu, outro, sinal, cor_outro in ((a, c, -1.0, cb), (c, a, 1.0, ca)):
                meus = eu >= 0
                np.add.at(diagonal, eu[meus], 1.0)
                np.add.at(b, eu[meus], sinal * g[meus])
                dentro_tambem = meus & (outro >= 0)
                linhas.append(eu[dentro_tambem])
                colunas.append(outro[dentro_tambem])
                borda = meus & (outro < 0)
                np.add.at(b, eu[borda], cor_outro[borda])
        linhas, colunas = np.concatenate(linhas), np.concatenate(colunas)
        matriz = csc_matrix((np.concatenate([np.full(linhas.size, -1.0), diagonal]),
                             (np.concatenate([linhas, np.arange(n)]), np.concatenate([colunas, np.arange(n)]))),
                            shape=(n, n))
        saida = img[janela]
        saida[dentro] = np.clip(splu(matriz).solve(b), 0, 255)


def preencher_blocos(img: np.ndarray, furo: np.ndarray, acervo: Acervo, preso: np.ndarray, lado: int = BLOCO,
                     rotulo: str = "") -> int:
    """Preenche `furo` com blocos do acervo, sem tocar em `preso`; devolve quantos blocos usou."""
    altura, largura = furo.shape
    x0m, y0m, x1m, y1m = MIOLO
    fora = np.ones(furo.shape, bool)
    fora[y0m:y1m, x0m:x1m] = False
    preso = preso | fora
    furo = furo.copy()
    conhecido = ~furo
    base = img.astype(np.float32)
    gx, gy = base[:, 1:] - base[:, :-1], base[1:] - base[:-1]
    gx[furo[:, 1:] | furo[:, :-1]] = 0
    gy[furo[1:] | furo[:-1]] = 0
    mudou = np.zeros(furo.shape, bool)
    blocos = 0
    while furo.any():
        borda = furo & (cv2.dilate(conhecido.astype(np.uint8), np.ones((3, 3), np.uint8)) > 0)
        if not borda.any():
            borda = furo
        confianca = cv2.boxFilter((conhecido & ~fora).astype(np.float32), -1, (lado, lado))
        py, px = np.unravel_index(int(np.argmax(np.where(borda, confianca, -1.0))), furo.shape)
        y0 = int(np.clip(py - lado // 2, 0, altura - lado))
        x0 = int(np.clip(px - lado // 2, 0, largura - lado))
        janela = (slice(y0, y0 + lado), slice(x0, x0 + lado))
        for alcance in (BUSCA, (BUSCA[0] * 2, BUSCA[1] * 2), (largura, altura)):
            custo, sx, sy, espelhado = escolher_bloco(acervo, img, conhecido & ~fora, x0, y0, lado, alcance)
            if math.isfinite(custo):
                break
        else:
            raise Lote5Error(f"{rotulo}: sem bloco livre para ({x0}, {y0})")
        cor = acervo.cor[int(espelhado)]
        bloco = cor[sy:sy + lado, sx:sx + lado].astype(np.float32)
        novo = furo[janela].copy()
        beirada = np.zeros(novo.shape, bool)
        beirada[0], beirada[-1], beirada[:, 0], beirada[:, -1] = True, True, True, True
        travado = preso[janela]
        # a emenda passa sempre pelo trecho sobreposto, nunca na divisa do buraco (4 px de margem)
        obrig = novo | ((cv2.dilate(novo.astype(np.uint8), np.ones((9, 9), np.uint8)) > 0) & ~travado)
        tela = img[janela].astype(np.float32)
        usar = corte_minimo(tela, bloco, novo, obrig, ~obrig & (beirada | travado)) & (~travado | novo)
        img[janela][usar] = np.clip(bloco + corrigir_emenda(tela, bloco, usar, novo), 0, 255)[usar]
        anotar_gradientes(gx, gy, mudou, cor, (sy, sx), (y0, x0), usar)
        u = largura - lado - sx if espelhado else sx
        acervo.uso[sy:sy + lado, u:u + lado][usar[:, ::-1] if espelhado else usar] += 1.0
        furo[janela] = False
        conhecido[janela] = True
        blocos += 1
    integrar_gradientes(img, gx, gy, mudou)
    return blocos


def interpolar_ao_longo(img: np.ndarray, furo: np.ndarray, direcao: tuple, valido: np.ndarray,
                        alcance: int = 90) -> None:
    """Preenche `furo` interpolando, ao longo de `direcao`, os primeiros pixels válidos dos dois lados."""
    d = np.array(direcao, np.float32) / math.hypot(*direcao)
    ys, xs = np.nonzero(furo)
    altura, largura = furo.shape
    fechado = furo | ~valido
    valores, pesos = [], []
    for sinal in (1.0, -1.0):
        passo = np.zeros(len(ys), np.float32)
        achou = np.zeros(len(ys), bool)
        cor = np.zeros((len(ys), 3), np.float32)
        for k in range(1, alcance):
            qx = np.clip(np.rint(xs + sinal * d[0] * k).astype(int), 0, largura - 1)
            qy = np.clip(np.rint(ys + sinal * d[1] * k).astype(int), 0, altura - 1)
            novo = ~achou & ~fechado[qy, qx]
            if novo.any():
                for extra in (2, 3, 4):              # um pouco além da borda, para não levar o aro do ponto
                    rx = np.clip(np.rint(xs[novo] + sinal * d[0] * (k + extra)).astype(int), 0, largura - 1)
                    ry = np.clip(np.rint(ys[novo] + sinal * d[1] * (k + extra)).astype(int), 0, altura - 1)
                    ok = ~fechado[ry, rx]
                    rx, ry = np.where(ok, rx, qx[novo]), np.where(ok, ry, qy[novo])
                    cor[novo] += img[ry, rx] / 3.0
                passo[novo] = k
                achou |= novo
            if achou.all():
                break
        valores.append(cor)
        pesos.append(np.where(achou, 1.0 / np.maximum(passo, 1.0), 0.0))
    total = np.maximum(pesos[0] + pesos[1], 1e-6)
    img[ys, xs] = (valores[0] * pesos[0][:, None] + valores[1] * pesos[1][:, None]) / total[:, None]


def separar_pontos(original: np.ndarray, pontos: np.ndarray, furo: np.ndarray, doador: tuple) -> tuple:
    """Cada ponto da trilha: sobre a areia (repintado) ou sobre a mata e a água (vira buraco de bloco)."""
    x0, y0, x1, y1 = doador
    media = np.median(original[y0:y1, x0:x1].reshape(-1, 3), axis=0)
    parecido = np.linalg.norm(original - media, axis=2) < 48.0
    rotulos, _ = ndi.label(pontos)
    areia, mata = np.zeros(pontos.shape, bool), np.zeros(pontos.shape, bool)
    for k, caixa in enumerate(ndi.find_objects(rotulos), 1):
        janela = tuple(slice(max(0, c.start - 14), c.stop + 14) for c in caixa)
        comp = rotulos[janela] == k
        anel = (cv2.dilate(comp.astype(np.uint8), np.ones((17, 17), np.uint8)) > 0) & ~comp & ~furo[janela]
        na_areia = anel.any() and float(parecido[janela][anel].mean()) >= 0.45
        (areia if na_areia else mata)[janela] |= comp
    return areia, mata


def repintar_areia(img: np.ndarray, furo: np.ndarray, ocupado: np.ndarray, doador: tuple, semente: int,
                   tolerancia: float = 48.0) -> None:
    """Apaga os pontos da trilha: cor suave puxada só da areia em volta, com o grão da própria areia."""
    x0, y0, x1, y1 = doador
    amostra = img[y0:y1, x0:x1].astype(np.float32)
    media = np.median(amostra.reshape(-1, 3), axis=0)
    terreno = ~furo & ~ocupado & (np.linalg.norm(img - media, axis=2) < tolerancia)
    base = cv2.GaussianBlur(empurra_puxa(img, terreno.astype(np.float32)).astype(np.float32), (0, 0), 3)
    grao = amostra - cv2.GaussianBlur(amostra, (0, 0), 4)
    lado = min(grao.shape[:2])
    novo = np.clip(base + semear_grao(grao, furo.shape, semente, lado, lado // 2), 0, 255)
    distancia = cv2.distanceTransform((~furo).astype(np.uint8), cv2.DIST_L2, 5)
    alfa = np.where(furo, 1.0, np.clip(1 - distancia / 5.0, 0, 1) * terreno)[..., None]
    img[...] = img * (1 - alfa) + novo * alfa


def doadores_do_letreiro(img: np.ndarray, regra: dict) -> np.ndarray:
    """Onde o buraco da placa "minijogos bônus" pode buscar blocos: água, folhagem ou mato, conforme o mapa."""
    hsv = cv2.cvtColor(u8(img), cv2.COLOR_RGB2HSV)
    matiz, saturacao = hsv[..., 0].astype(int), hsv[..., 1].astype(int)
    m = (matiz >= regra["matiz"][0]) & (matiz <= regra["matiz"][1]) & (saturacao >= regra["saturacao"])
    fecho = np.ones((regra["fecho"], regra["fecho"]), np.uint8)
    m = cv2.morphologyEx(m.astype(np.uint8), cv2.MORPH_CLOSE, fecho) > 0
    m[:regra["de_y"]] = False
    m[:, regra["ate_x"]:] = False
    return m


def limpar_com_blocos(ilha: int, original: np.ndarray, trilha: np.ndarray) -> np.ndarray:
    """Mapas de mata e água (2, 4 e 6): tábuas da ponte, areia da trilha e o resto por blocos."""
    dados = MAPAS[ilha]
    img = original.copy()
    furo = np.zeros(trilha.shape, bool)
    for formas in dados["pecas"]:
        furo |= mascara(formas, TAM_MAPA, 7)              # as placas têm sombra: folga maior que nos outros
    for grupo in dados["faixa"]:
        furo |= mascara(grupo, TAM_MAPA, 5)
    x0, y0, x1, y1 = MIOLO
    miolo = np.zeros(furo.shape, bool)
    miolo[y0:y1, x0:x1] = True
    nao = mascara(dados["nao_copiar"], TAM_MAPA, 0)
    proibido = (cv2.dilate((furo | trilha).astype(np.uint8), np.ones((5, 5), np.uint8)) > 0) | nao | ~miolo
    tabuleiro = mascara([poligono(*TABULEIRO)], TAM_MAPA, 0)
    areia, mata = separar_pontos(original, trilha & ~furo, furo, dados["areia"])
    areia, mata, ponte = areia & ~tabuleiro, mata & ~tabuleiro, trilha & tabuleiro
    interpolar_ao_longo(img, ponte, DIRECAO_TABUAS, tabuleiro)
    repintar_areia(img, areia, furo | mata | ~miolo, dados["areia"], 100 * ilha)
    alvo = (furo | mata) & miolo
    geral = Acervo(img, proibido)                     # as marcas apagadas continuam fora do acervo geral
    letreiro = alvo & mascara([retangulo(*LETREIRO)], TAM_MAPA, 0)
    regra = dados["letreiro"]
    restrito = (proibido & ~areia & ~ponte) | alvo | ~doadores_do_letreiro(img, regra)
    preencher_blocos(img, letreiro, Acervo(img, restrito), (nao | ponte | alvo) & ~letreiro, regra["bloco"],
                     f"mapa {ilha}, placa")
    preencher_blocos(img, alvo & ~letreiro, geral, (nao | ponte) & ~furo, rotulo=f"mapa {ilha}")
    return img


# ─────────────────────────── Repintura (mapas 1, 3 e 5) e retoques (2, 4 e 6) ───────────────────────────
#
# Nos mapas de terreno liso o que sai é repintado: uma base harmônica (Laplace), presa à borda conhecida, recebe só
# o grão (média zero) de um trecho limpo; traços e objetos não servem de borda. Detalhes do próprio mapa (tufos,
# moitas, vitórias-régias, espuma, vaga-lumes) são recolados por cima. Os mapas de mata e água usam o remendo por
# blocos e recebem retoques pontuais.

def marcas_do_mapa(ilha: int) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Máscaras do que sai do recorte: trilha pontilhada, peças (medalhões, placas, estrelas) e faixa de bônus."""
    dados = MAPAS[ilha]
    trilha = mascara([circulo(x, y, dados.get("raio_ponto", 30 if (x, y) in dados.get("brilho", ()) else 20))
                      for x, y in dados["pontos"]], TAM_MAPA, 2)
    pecas = np.zeros(trilha.shape, bool)
    for formas in dados["pecas"]:
        pecas |= mascara(formas, TAM_MAPA, 5)
    faixa = np.zeros(trilha.shape, bool)
    for formas in dados["faixa"]:
        faixa |= mascara(formas, TAM_MAPA, 4)
    return trilha, pecas, faixa


def crescer_para_baixo(m: np.ndarray, cima: int, baixo: int, lado: int) -> np.ndarray:
    """Engorda a máscara mais para baixo, onde caem as sombras das placas."""
    nucleo = np.ones((cima + baixo + 1, 2 * lado + 1), np.uint8)
    return cv2.dilate(m.astype(np.uint8), nucleo, anchor=(lado, baixo)) > 0


def relaxar(u: np.ndarray, conhecido: np.ndarray, furo: np.ndarray, peso_vertical: float, voltas: int,
            sor: float = 1.6) -> np.ndarray:
    """Gauss-Seidel xadrez com sobre-relaxação, na caixa do furo."""
    ys, xs = np.nonzero(furo)
    a, b = max(0, ys.min() - 1), min(furo.shape[0], ys.max() + 2)
    c, d = max(0, xs.min() - 1), min(furo.shape[1], xs.max() + 2)
    w = np.pad(u[a:b, c:d].astype(np.float32), ((1, 1), (1, 1), (0, 0)))
    f = np.pad(furo[a:b, c:d], 1)
    ativo = (f | np.pad(conhecido[a:b, c:d], 1)).astype(np.float32)
    wv = np.float32(peso_vertical)
    diagonal = ativo[1:-1, :-2] + ativo[1:-1, 2:] + wv * (ativo[:-2, 1:-1] + ativo[2:, 1:-1])
    diagonal = np.maximum(diagonal, 1e-6)[..., None]
    yy, xx = np.mgrid[0:f.shape[0] - 2, 0:f.shape[1] - 2]
    casas = [(f[1:-1, 1:-1] & (((yy + xx) & 1) == k))[..., None] for k in (0, 1)]
    peso = ativo[..., None]
    for _ in range(voltas):
        for casa in casas:
            v = w * peso
            soma = v[1:-1, :-2] + v[1:-1, 2:]
            soma += wv * (v[:-2, 1:-1] + v[2:, 1:-1])
            miolo = w[1:-1, 1:-1]
            np.copyto(miolo, miolo * np.float32(1 - sor) + np.float32(sor) * soma / diagonal, where=casa)
    saida = u.copy()
    saida[a:b, c:d] = np.where(furo[a:b, c:d][..., None], w[1:-1, 1:-1], u[a:b, c:d])
    return saida


def harmonica_direta(valores: np.ndarray, conhecido: np.ndarray, furo: np.ndarray,
                     peso_vertical: float) -> np.ndarray:
    """Sistema esparso do Laplace dentro do furo, preso aos vizinhos conhecidos."""
    h, w = furo.shape
    indice = -np.ones((h, w), np.int64)
    ys, xs = np.nonzero(furo)
    n = len(ys)
    indice[ys, xs] = np.arange(n)
    linhas, colunas, dados = [], [], []
    diagonal = np.zeros(n)
    b = np.zeros((n, 3))
    for dy, dx, peso in ((0, 1, 1.0), (0, -1, 1.0), (1, 0, peso_vertical), (-1, 0, peso_vertical)):
        qy, qx = ys + dy, xs + dx
        dentro = (qy >= 0) & (qy < h) & (qx >= 0) & (qx < w)
        qy, qx = np.where(dentro, qy, 0), np.where(dentro, qx, 0)
        no_furo = dentro & furo[qy, qx]
        na_borda = dentro & ~furo[qy, qx] & conhecido[qy, qx]
        p = np.nonzero(no_furo)[0]
        linhas.append(p)
        colunas.append(indice[qy[p], qx[p]])
        dados.append(np.full(len(p), -peso))
        diagonal[no_furo | na_borda] += peso
        q = np.nonzero(na_borda)[0]
        b[q] += peso * valores[qy[q], qx[q]]
    media = valores[conhecido & ~furo].mean(axis=0)
    isolado = diagonal == 0
    diagonal[isolado] = 1.0
    b[isolado] = media
    diagonal += 1e-7
    b += 1e-7 * media
    linhas.append(np.arange(n))
    colunas.append(np.arange(n))
    dados.append(diagonal)
    matriz = csc_matrix((np.concatenate(dados), (np.concatenate(linhas), np.concatenate(colunas))), shape=(n, n))
    saida = valores.copy()
    saida[ys, xs] = splu(matriz, permc_spec="MMD_AT_PLUS_A", options={"SymmetricMode": True}).solve(b)
    return saida


def base_harmonica(valores: np.ndarray, conhecido: np.ndarray, furo: np.ndarray,
                   peso_vertical: float = 1.0) -> np.ndarray:
    """Superfície suave dentro do furo; um furo grande desce por uma pirâmide e é só refinado em cada nível."""
    if int(furo.sum()) <= 90_000:
        return harmonica_direta(valores, conhecido, furo, peso_vertical)
    h, w = furo.shape
    nh, nw = (h + 1) // 2, (w + 1) // 2
    k = (conhecido & ~furo).astype(np.float32)
    kk = np.pad(k, ((0, nh * 2 - h), (0, nw * 2 - w)))
    vv = np.pad(valores * k[..., None], ((0, nh * 2 - h), (0, nw * 2 - w), (0, 0)))
    ff = np.pad(furo, ((0, nh * 2 - h), (0, nw * 2 - w)))
    soma_k = kk.reshape(nh, 2, nw, 2).sum(axis=(1, 3))
    soma_v = vv.reshape(nh, 2, nw, 2, 3).sum(axis=(1, 3))
    furo_p = ff.reshape(nh, 2, nw, 2).any(axis=(1, 3)) & (soma_k == 0)
    conhecido_p = soma_k > 0
    valores_p = soma_v / np.maximum(soma_k, 1)[..., None]
    grosso = base_harmonica(valores_p, conhecido_p, furo_p, peso_vertical)
    cheio = np.where((furo_p | conhecido_p)[..., None], grosso, valores_p)
    inicial = cv2.resize(cheio.astype(np.float32), (nw * 2, nh * 2), interpolation=cv2.INTER_LINEAR)[:h, :w]
    u = np.where(furo[..., None], inicial, valores)
    return relaxar(u, conhecido & ~furo, furo, peso_vertical, 10).astype(np.float32)


def grao_do_trecho(trecho: np.ndarray, forma: tuple[int, int], semente: int, lado: int,
                   sigma: float) -> np.ndarray:
    """Só o detalhe (média zero) de um trecho limpo, espalhado por blocos sobrepostos."""
    lado = min(lado, trecho.shape[0], trecho.shape[1])
    return semear_grao(trecho - cv2.GaussianBlur(trecho, (0, 0), sigma), forma, semente, lado, lado // 2)


def base_sem_tracos(img: np.ndarray, furo: np.ndarray, proibido: np.ndarray, peso_vertical: float) -> np.ndarray:
    """Base harmônica da mediana da borda; pixels longe da mediana (traços, enfeites) não servem de borda."""
    mediana = cv2.medianBlur(u8(img), 9).astype(np.float32)
    traco = np.linalg.norm(img - mediana, axis=2) > 22
    conhecido = ~furo & ~proibido & ~(cv2.dilate(traco.astype(np.uint8), np.ones((5, 5), np.uint8)) > 0)
    return base_harmonica(cv2.GaussianBlur(mediana, (0, 0), 2), conhecido, furo, peso_vertical)


def alfa_para_fora(furo: np.ndarray, proibido: np.ndarray, pena: float) -> np.ndarray:
    """Alfa 1 dentro do furo, caindo para fora em `pena` pixels, sem cobrir o que é proibido."""
    distancia = cv2.distanceTransform((~furo).astype(np.uint8), cv2.DIST_L2, 5)
    return np.where(furo, 1.0, np.where(proibido, 0.0, np.clip(1 - distancia / pena, 0, 1)))[..., None]


def caixa_do_furo(furo: np.ndarray, margem: int) -> tuple[slice, slice]:
    ys, xs = np.nonzero(furo)
    return (slice(max(0, ys.min() - margem), min(furo.shape[0], ys.max() + margem + 1)),
            slice(max(0, xs.min() - margem), min(furo.shape[1], xs.max() + margem + 1)))


def repintar(img: np.ndarray, furo: np.ndarray, proibido: np.ndarray, doador: tuple, semente: int,
             peso_vertical: float = 1.0, pena: float = 3.0, lado: int = 72) -> None:
    """Um só terreno: base harmônica mais o grão do trecho doador (x0, y0, x1, y1)."""
    x0, y0, x1, y1 = doador
    trecho = img[y0:y1, x0:x1].astype(np.float32)
    caixa = caixa_do_furo(furo, 16)
    sub, f, p = img[caixa], furo[caixa], proibido[caixa]
    base = base_sem_tracos(sub, f, p, peso_vertical)
    novo = np.clip(base + grao_do_trecho(trecho, f.shape, semente, lado, 6.0), 0, 255)
    alfa = alfa_para_fora(f, p, pena)
    sub[...] = sub * (1 - alfa) + novo * alfa


def repintar_terrenos(img: np.ndarray, furo: np.ndarray, terrenos: list[tuple], proibido: np.ndarray,
                      pena: float = 10.0, borda: float = 3.0, sigma_grao: float = 14.0) -> None:
    """Vários terrenos (máscara, doador, semente, peso vertical, lado do bloco): cada um se completa só com o que é
    seu, e a passagem de um para o outro é suave."""
    caixa = caixa_do_furo(furo, 40)
    sub, f, p = img[caixa].copy(), furo[caixa], proibido[caixa]
    camadas, pesos = [], []
    for terreno, doador, semente, peso_vertical, lado in terrenos:
        x0, y0, x1, y1 = doador
        dentro = terreno[caixa]
        interior = cv2.erode(dentro.astype(np.uint8), np.ones((9, 9), np.uint8)) > 0
        if int((interior & ~f & ~p).sum()) < 200:            # sem amostra conhecida: fica com os vizinhos
            continue
        base = base_sem_tracos(sub, f, p | ~interior, peso_vertical)
        grao = grao_do_trecho(img[y0:y1, x0:x1].astype(np.float32), f.shape, semente, lado, sigma_grao)
        camadas.append(np.clip(base + grao, 0, 255))
        pesos.append(cv2.GaussianBlur(dentro.astype(np.float32), (0, 0), borda))
    total = np.maximum(sum(pesos), 1e-6)
    novo = sum(camada * (peso / total)[..., None] for camada, peso in zip(camadas, pesos))
    alfa = alfa_para_fora(f, p, pena)
    img[caixa] = sub * (1 - alfa) + novo * alfa


def borda_irregular(formas: list[tuple], semente: int, amplitude: float = 5.0, periodo: float = 42.0) -> np.ndarray:
    """Máscara das formas com borda de pintura (deslocada por ruído suave)."""
    m = mascara(formas, TAM_MAPA, 0).astype(np.float32)
    h, w = m.shape
    rng = np.random.default_rng(semente)
    ruido = rng.normal(0, 1, (int(h / periodo) + 2, int(w / periodo) + 2, 2)).astype(np.float32)
    campo = cv2.resize(ruido, (w, h), interpolation=cv2.INTER_CUBIC) * amplitude
    gy, gx = np.mgrid[0:h, 0:w].astype(np.float32)
    return cv2.remap(m, gx + campo[..., 0], gy + campo[..., 1], cv2.INTER_LINEAR,
                     borderMode=cv2.BORDER_REPLICATE) > 0.5


def recortar_detalhe(original: np.ndarray, ret: tuple, limiar: tuple = (10.0, 26.0)) -> tuple:
    """Detalhe pequeno (tufo, onda, vaga-lume) como diferença de cor contra a mediana em volta."""
    x0, y0, x1, y1 = ret
    pedaco = original[y0:y1, x0:x1]
    fundo = cv2.medianBlur(u8(original[y0 - 20:y1 + 20, x0 - 20:x1 + 20]), 31).astype(np.float32)[20:-20, 20:-20]
    alfa = np.clip((np.linalg.norm(pedaco - fundo, axis=2) - limiar[0]) / (limiar[1] - limiar[0]), 0, 1)
    miolo = np.zeros(alfa.shape, np.float32)
    miolo[2:-2, 2:-2] = 1
    return pedaco - fundo, alfa * cv2.GaussianBlur(miolo, (0, 0), 1.5)


def somar_detalhe(img: np.ndarray, detalhe: tuple, cx: int, baixo: int, escala: float = 1.0,
                  espelha: bool = False, forca: float = 1.0) -> None:
    """Soma a diferença do detalhe sobre o fundo atual, mantendo a luz do lugar."""
    delta, alfa = detalhe
    if espelha:
        delta, alfa = delta[:, ::-1], alfa[:, ::-1]
    h, w = alfa.shape
    nw, nh = max(2, int(round(w * escala))), max(2, int(round(h * escala)))
    delta = cv2.resize(delta, (nw, nh), interpolation=cv2.INTER_LINEAR)
    alfa = cv2.resize(alfa, (nw, nh), interpolation=cv2.INTER_LINEAR)
    x, y = int(cx - nw / 2), int(baixo - nh)
    if x < 0 or y < 0 or x + nw > img.shape[1] or y + nh > img.shape[0]:
        return
    sub = img[y:y + nh, x:x + nw]
    sub[...] = np.clip(sub + delta * alfa[..., None] * forca, 0, 255)


def colar_recorte(img: np.ndarray, original: np.ndarray, contorno: list, dx: int = 0, dy: int = 0,
                  escala: float = 1.0, espelha: bool = False, pena: float = 1.2) -> None:
    """Cola, opaco e de borda suave, um recorte do original delimitado por um polígono."""
    pts = np.array(contorno, np.int32)
    x0, y0 = pts.min(axis=0) - 3
    x1, y1 = pts.max(axis=0) + 4
    m = np.zeros((y1 - y0, x1 - x0), np.uint8)
    cv2.fillPoly(m, [pts - (x0, y0)], 1)
    alfa = cv2.GaussianBlur(m.astype(np.float32), (0, 0), pena)
    pedaco = original[y0:y1, x0:x1].astype(np.float32)
    if espelha:
        pedaco, alfa = pedaco[:, ::-1], alfa[:, ::-1]
    if escala != 1.0:
        tam = (max(2, int(round(pedaco.shape[1] * escala))), max(2, int(round(pedaco.shape[0] * escala))))
        modo = cv2.INTER_AREA if escala < 1 else cv2.INTER_LINEAR
        pedaco, alfa = cv2.resize(pedaco, tam, interpolation=modo), cv2.resize(alfa, tam, interpolation=modo)
    h, w = alfa.shape
    ox, oy = int(x0 + dx), int(y0 + dy)
    sx0, sy0 = max(0, -ox), max(0, -oy)
    sx1, sy1 = min(w, img.shape[1] - ox), min(h, img.shape[0] - oy)
    if sx1 <= sx0 or sy1 <= sy0:
        return
    alvo = img[oy + sy0:oy + sy1, ox + sx0:ox + sx1]
    a = alfa[sy0:sy1, sx0:sx1][..., None]
    alvo[...] = alvo * (1 - a) + pedaco[sy0:sy1, sx0:sx1] * a


def colar_no_centro(img: np.ndarray, original: np.ndarray, contorno: list, cx: float, cy: float,
                    escala: float = 1.0, espelha: bool = False, pena: float = 1.2) -> None:
    pts = np.array(contorno)
    meio = (pts.min(axis=0) + pts.max(axis=0)) / 2
    x0, y0 = pts.min(axis=0) - 3
    w, h = pts.max(axis=0) + 4 - (x0, y0)
    dx = cx - meio[0] + (w - w * escala) / 2
    dy = cy - meio[1] + (h - h * escala) / 2
    colar_recorte(img, original, [(int(x), int(y)) for x, y in contorno], int(dx), int(dy), escala, espelha, pena)


def faixa_de_cor(img: np.ndarray, matiz: tuple, saturacao: tuple = (0, 255), valor: tuple = (0, 255)) -> np.ndarray:
    hsv = cv2.cvtColor(u8(img), cv2.COLOR_RGB2HSV).astype(int)
    h, s, v = hsv[..., 0], hsv[..., 1], hsv[..., 2]
    return ((h >= matiz[0]) & (h <= matiz[1]) & (s >= saturacao[0]) & (s <= saturacao[1])
            & (v >= valor[0]) & (v <= valor[1]))


def clonar_com_membrana(img: np.ndarray, furo: np.ndarray, dx: int, dy: int, proibido: np.ndarray,
                        pena: float = 4.0, membranar: bool = True) -> None:
    """Cópia deslocada (fonte = destino + (dx, dy)); a membrana leva a diferença da borda para não haver degrau."""
    caixa_y, caixa_x = caixa_do_furo(furo, 24)
    fonte = img[caixa_y.start + dy:caixa_y.stop + dy, caixa_x.start + dx:caixa_x.stop + dx].copy()
    sub, f, p = img[caixa_y, caixa_x], furo[caixa_y, caixa_x], proibido[caixa_y, caixa_x]
    membrana = 0.0
    if membranar:
        diferenca = cv2.GaussianBlur(sub, (0, 0), 3) - cv2.GaussianBlur(fonte, (0, 0), 3)
        membrana = base_harmonica(np.clip(diferenca, -60, 60), ~f & ~p, f)
    novo = np.clip(fonte + membrana, 0, 255)
    alfa = alfa_para_fora(f, p, pena)
    sub[...] = sub * (1 - alfa) + novo * alfa


def nivelar_colunas(img: np.ndarray, linha: list, y0: int = 230, y1: int = 330) -> tuple:
    """Desloca colunas para a linha da rebentação virar reta; devolve a imagem nivelada e as funções de volta e ida."""
    h, w = img.shape[:2]
    cx, cy = zip(*linha)
    desvio = (np.interp(np.arange(w), cx, cy) - 385.0).astype(np.float32)
    gy, gx = np.mgrid[0:h, 0:w].astype(np.float32)

    def rampa(y):
        return np.clip((y - y0) / (y1 - y0), 0, 1)

    ida_y = gy + rampa(gy) * desvio[None, :]                  # nivelada[y] = img[ida_y]
    volta_y = gy.copy()
    for _ in range(25):
        volta_y = gy - rampa(volta_y) * desvio[None, :]       # img[y] = nivelada[volta_y]

    def mapear(a, my):
        return cv2.remap(a, gx, my.astype(np.float32), cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)

    return mapear(img, ida_y), (lambda a: mapear(a, volta_y)), (lambda a: mapear(a, ida_y))


def media_na_linha(img: np.ndarray, conhecido: np.ndarray, largura: int = 21) -> np.ndarray:
    k = conhecido.astype(np.float32)
    soma = cv2.blur(img * k[..., None], (largura, 1))
    peso = cv2.blur(k, (largura, 1))
    return np.where((peso > 1e-3)[..., None], soma / np.maximum(peso, 1e-3)[..., None], img)


def por_linha(valores: np.ndarray, largura: int) -> np.ndarray:
    return np.repeat(valores[:, None], largura, axis=1)


COSTA_1 = [(0, 330), (1000, 352), (1100, 368), (1200, 384), (1300, 392), (1400, 380), (1500, 378), (1600, 388),
           (1700, 398), (1800, 400), (1900, 396), (2000, 386), (2100, 376), (2200, 362), (2300, 350), (2400, 336),
           (2450, 318), (2580, 300)]


def repintar_mapa1(original: np.ndarray) -> np.ndarray:
    """Praia: mar e rebentação ao longo da linha da espuma, céu por cópia, areia repintada e o canto do cais."""
    img = original.copy()
    trilha, pecas, faixa = marcas_do_mapa(1)
    furo = (crescer_para_baixo(trilha, 3, 6, 3) | crescer_para_baixo(pecas, 8, 20, 8)
            | crescer_para_baixo(faixa, 4, 10, 4))
    dentro = mascara([retangulo(52, 46, 2527, 971)], TAM_MAPA, 0)
    furo &= dentro & ~mascara([elipse(2401, 705, 42, 32)], TAM_MAPA, 0)        # a concha pintada na areia fica
    chapeu = mascara([retangulo(1762, 30, 1876, 47)], TAM_MAPA, 0)             # chapéu por cima da moldura
    # coqueiro da direita (tronco, moita e folhas) e o píer: fora das amostras
    obj = mascara([poligono((2455, 180), (2525, 180), (2525, 440), (2488, 440), (2455, 300)),
                   retangulo(760, 230, 1060, 360)], TAM_MAPA, 0)
    verde = faixa_de_cor(original, (34, 85), (60, 255)) | faixa_de_cor(original, (0, 179), (0, 255), (0, 120))
    altura, largura = furo.shape
    linhas = np.arange(altura, dtype=np.float32)

    plano, voltar, ir = nivelar_colunas(img, COSTA_1)
    furo_plano = ir(furo.astype(np.float32)) > 0.02
    faixa_mar = np.zeros(furo.shape, bool)
    faixa_mar[187:440] = True
    alvo = furo_plano & faixa_mar
    alvo[:, :1000] = False
    conhecido = ~furo_plano & faixa_mar & ~(ir((obj | verde).astype(np.float32)) > 0.1)
    base = base_harmonica(media_na_linha(plano, conhecido), conhecido, alvo, 0.015)
    detalhe = grao_do_trecho(plano[196:336, 1990:2140], furo.shape, 11, 56, 8.0)
    # espuma: o detalhe da rebentação limpa, repetido ao longo da linha (espelhado para emendar)
    trecho = plano[336:440, 1962:2108]
    residuo = trecho - cv2.GaussianBlur(trecho, (0, 0), 9)
    ladrilho = np.concatenate([residuo, residuo[:, ::-1]], axis=1)
    espuma = ladrilho[:, (np.arange(largura) - 2108 + 146) % ladrilho.shape[1]]
    peso = np.zeros(furo.shape, np.float32)
    peso[336:418] = 1
    peso = cv2.GaussianBlur(peso, (0, 0), 6)[336:418, :, None]
    detalhe[336:418] = detalhe[336:418] * (1 - peso) + espuma[:82] * peso
    novo = plano.copy()
    novo[alvo] = np.clip(base + detalhe, 0, 255)[alvo]
    cheio = voltar(novo)
    mar = furo & (voltar(alvo.astype(np.float32)) > 0.5)
    mar &= voltar(por_linha(np.clip((424 - linhas) / 24, 0, 1), largura)) > 0.5
    alfa = alfa_para_fora(mar, obj | verde, 12.0)
    img = img * (1 - alfa) + cheio * alfa

    ceu = furo.copy()
    ceu[187:] = False
    abaixo = np.zeros(furo.shape, bool)
    abaixo[185:] = True
    clonar_com_membrana(img, ceu, -330, 0, obj | abaixo | (furo & ~ceu) | ~dentro, pena=4.0)
    img[chapeu] = np.roll(img, 150, axis=1)[chapeu]

    funda = voltar(por_linha(np.clip((linhas - 398) / 26, 0, 1), largura))
    antes = img.copy()
    areia = furo & ~ceu & ((funda > 0.02) | ~mar)
    repintar_terrenos(img, areia, [(np.ones(furo.shape, bool), (560, 540, 980, 608), 13, 1.0, 64)],
                      obj | (cv2.dilate(verde.astype(np.uint8), np.ones((7, 7), np.uint8)) > 0) | (furo & ~areia),
                      pena=14.0, sigma_grao=12.0)
    acima = (funda < 0.98) & mar
    img[acima] = antes[acima] * (1 - funda[acima, None]) + img[acima] * funda[acima, None]

    # canto do cais, escondido pela estrela: tábuas e beira copiadas de perto, mais o contorno
    cais = furo & mascara([poligono((750, 313), (786, 296), (802, 294), (802, 343), (779, 332))], TAM_MAPA, 0)
    clonar_com_membrana(img, cais, 46, -17, obj | (furo & ~cais), pena=1.5, membranar=False)
    beira = furo & ~cais & mascara([retangulo(640, 236, 796, 346)], TAM_MAPA, 0)
    clonar_com_membrana(img, beira, -106, -34, obj | verde | (furo & ~beira), pena=6.0)
    contorno = np.zeros(furo.shape, np.uint8)
    cv2.line(contorno, (749, 313), (780, 333), 255, 4, cv2.LINE_AA)
    a = (contorno.astype(np.float32) / 255.0)[..., None]
    img = img * (1 - a) + np.array([108.0, 70.0, 44.0], np.float32) * a
    # as folhas da moita do coqueiro que o medalhão encostava voltam por cima da areia
    moita = furo & verde & mascara([retangulo(2355, 352, 2480, 470)], TAM_MAPA, 0)
    a = cv2.GaussianBlur(moita.astype(np.float32), (0, 0), 1.0)[..., None]
    img = img * (1 - a) + original * a
    for ret, cx, baixo, escala, espelha in MAPAS[1]["enfeites"]:
        colar_enfeite(img, recortar_enfeite(original, ret), cx, baixo, escala, espelha)
    return img


# Lab: pergaminho, trilha e capim do mapa 3; trechos da trilha que passam por baixo do que foi apagado
TERRENOS_3 = np.array([[236, 128, 146], [208, 134, 156], [199, 122, 164]], np.float32)
PONTES_3 = [[(935, 366), (1000, 330), (1062, 300), (1104, 291)],
            [(150, 702), (260, 688), (330, 650), (420, 605), (500, 575)],
            [(700, 478), (775, 450), (862, 412), (940, 362)],
            [(1040, 335), (1100, 292), (1180, 282), (1260, 305), (1330, 352)],
            [(1600, 505), (1705, 500), (1800, 470)],
            [(2080, 478), (2160, 505), (2250, 545), (2330, 590), (2400, 618)]]


def repintar_mapa3(original: np.ndarray) -> np.ndarray:
    """Arraial: pergaminho, trilha e capim repintados por classe de cor e bandeirinhas redesenhadas."""
    img = original.copy()
    trilha, pecas, faixa = marcas_do_mapa(3)
    furo = (crescer_para_baixo(trilha, 3, 5, 3) | crescer_para_baixo(pecas, 6, 14, 6)
            | crescer_para_baixo(faixa, 4, 8, 4))
    furo &= mascara([retangulo(40, 30, 2529, 1003)], TAM_MAPA, 0)
    furo &= ~mascara([poligono((994, 110), (1070, 103), (1072, 120), (1041, 162))], TAM_MAPA, 1)   # bandeira verde
    furo |= mascara([elipse(1118, 292, 182, 128), retangulo(372, 955, 470, 1006), elipse(2266, 440, 44, 62)],
                    TAM_MAPA, 0)

    lab = cv2.cvtColor(cv2.medianBlur(u8(img), 9), cv2.COLOR_RGB2LAB).astype(np.float32)
    distancia = np.linalg.norm(lab[:, :, None, :] - TERRENOS_3[None, None], axis=3)
    classe = distancia.argmin(axis=2)
    conhecido = ~furo & (distancia.min(axis=2) < 22.0)
    yy, xx = np.mgrid[0:lab.shape[0], 0:lab.shape[1]]
    conhecido &= ~(((xx - 1118) ** 2 + (yy - 243) ** 2 < 260 ** 2) & (lab[..., 2] > 154) & (lab[..., 0] > 215))
    prob = []
    for k in range(3):
        indicador = np.repeat((classe == k).astype(np.float32)[..., None] * 255, 3, axis=2)
        cheio = base_harmonica(indicador, conhecido, furo)
        prob.append(np.where(furo, cheio[..., 0], indicador[..., 0]))
    prob = np.stack(prob, axis=2)
    perto_capim = cv2.dilate((conhecido & (classe == 2)).astype(np.uint8), np.ones((25, 25), np.uint8)) > 0
    prob[..., 2] = np.where(furo & ~perto_capim, 0, prob[..., 2])
    prob[:220, :, 1:] = np.where(furo[:220, :, None], 0, prob[:220, :, 1:])              # no alto, só pergaminho
    conhecido[:220] &= classe[:220] == 0
    escolha = prob.argmax(axis=2)
    creme, caminho_t, capim = (escolha == 0), (escolha == 1), (escolha == 2)
    ponte = np.zeros(furo.shape, np.uint8)
    for linha in PONTES_3:
        cv2.polylines(ponte, [np.array(linha, np.int32)], False, 1, 62, cv2.LINE_8)
    ponte = (cv2.GaussianBlur((ponte > 0).astype(np.float32), (0, 0), 3) > 0.5) & furo
    pe = borda_irregular([elipse(350, 1008, 250, 66)], 9, 7.0, 36.0) & furo              # capim no pé da placa
    capim = (capim | pe) & ~ponte
    creme = creme & ~pe & ~ponte
    caminho_t = caminho_t | ponte
    doador = (1640, 620, 1740, 680)
    repintar_terrenos(img, furo, [(creme, doador, 31, 1.0, 48), (caminho_t, doador, 32, 1.0, 48),
                                  (capim, doador, 33, 1.0, 48)], ~conhecido & ~furo,
                      pena=6.0, borda=2.5, sigma_grao=10.0)
    for corda, bandeiras in MAPAS[3]["bandeirinhas"]:
        refazer_bandeirinhas(img, original, corda, bandeiras)
    for ret, cx, baixo, escala, espelha in MAPAS[3]["enfeites"]:
        colar_enfeite(img, recortar_enfeite(original, ret), cx, baixo, escala, espelha)
    return img


TRILHA_5 = [(250, 372), (400, 356), (530, 338), (670, 310), (850, 300), (1000, 308), (1130, 333), (1250, 358),
            (1400, 355), (1500, 358), (1600, 338), (1670, 300), (1740, 268), (1800, 300), (1800, 355), (1730, 410),
            (1600, 470), (1450, 500), (1300, 505), (1150, 490), (1000, 470), (850, 437), (750, 430), (600, 450),
            (450, 475), (280, 478), (250, 440)]
TUFOS_5 = [(330, 560), (560, 620), (420, 720), (780, 700), (1000, 760), (1240, 690), (1180, 860), (700, 880),
           (360, 900), (1420, 780), (1600, 900), (1850, 700), (2020, 800), (1900, 930), (1650, 610), (2150, 640),
           (880, 560), (1360, 560), (520, 820), (1330, 930), (1760, 820), (250, 640), (2100, 480), (1960, 380),
           (640, 520), (1100, 540)]
VAGALUMES_5 = ((760, 860, 0.9, False), (1500, 700, 0.8, True), (330, 700, 0.7, True), (1920, 790, 0.8, False))
CACHO_5 = [(122, 792), (127, 776), (140, 768), (150, 770), (158, 763), (175, 764), (187, 760), (201, 762),
           (213, 770), (223, 779), (222, 790), (214, 796), (200, 799), (180, 801), (160, 804), (140, 806), (128, 801)]


def repintar_mapa5(original: np.ndarray) -> np.ndarray:
    """Sítio à noite: grama e trilha repintadas, tufos, vaga-lumes e o cacho de folhas sobre o galho cortado."""
    img = original.copy()
    trilha, pecas, faixa = marcas_do_mapa(5)
    furo = (crescer_para_baixo(trilha, 3, 5, 3) | crescer_para_baixo(pecas, 8, 22, 10)
            | crescer_para_baixo(faixa, 6, 16, 8))
    x0, y0, x1, _ = MIOLO
    furo &= mascara([retangulo(x0, y0, x1 - 1, TAM_MAPA[1] - 1)], TAM_MAPA, 0)
    furo &= ~mascara([poligono((0, 700), (128, 700), (131, 806), (130, 930), (146, 968), (262, 958), (240, 1010),
                               (0, 1010))], TAM_MAPA, 0)
    alto = furo & mascara([retangulo(1690, 60, 1980, 222)], TAM_MAPA, 0)
    caminho_t = borda_irregular([poligono(*TRILHA_5)], 5, 5.0)
    obj = mascara([retangulo(0, 0, 420, 455), retangulo(0, 450, 240, 600), retangulo(2120, 915, 2580, 1010),
                   retangulo(2180, 860, 2330, 990), retangulo(2400, 0, 2580, 330), elipse(2362, 765, 100, 125),
                   elipse(105, 760, 90, 105)], TAM_MAPA, 0)
    grama = (900, 562, 1000, 640)
    repintar(img, alto, furo & ~alto, grama, 51, peso_vertical=0.02, lado=48)
    repintar_terrenos(img, furo & ~alto, [(~caminho_t, grama, 52, 1.0, 56), (caminho_t, (880, 396, 980, 428), 53,
                                                                            1.0, 40)],
                      obj, pena=10.0, borda=4.0, sigma_grao=16.0)
    tufos = [recortar_detalhe(original, r) for r in ((990, 918, 1082, 962), (970, 862, 1026, 896),
                                                     (1520, 620, 1600, 650))]
    rng = np.random.default_rng(505)
    for n, (x, y) in enumerate(TUFOS_5):
        somar_detalhe(img, tufos[n % 3], x + rng.integers(-12, 13), y + rng.integers(-8, 9),
                      float(rng.uniform(0.75, 1.1)), bool(rng.integers(0, 2)), 0.9)
    vagalume = recortar_detalhe(original, (150, 540, 200, 588), (12.0, 30.0))
    for x, y, escala, espelha in VAGALUMES_5:
        somar_detalhe(img, vagalume, x, y, escala, espelha)
    colar_recorte(img, original, CACHO_5)
    colar_recorte(img, original, CACHO_5, dx=-26, dy=55, escala=0.72, espelha=True)
    return img


def ponte_pequena(img: np.ndarray) -> None:
    """Ponta da ponte pequena (metade esquerda comum às ilhas 2, 4 e 6): o ponto apagado ali virava borrão."""
    nada = np.zeros(img.shape[:2], bool)
    tabua = mascara([poligono((973, 498), (1008, 476), (1014, 488), (990, 506))], TAM_MAPA, 0)
    chao = mascara([poligono((966, 512), (1012, 482), (1024, 490), (1024, 532), (976, 534))], TAM_MAPA, 0) & ~tabua
    clonar_com_membrana(img, chao, 36, 8, tabua, pena=3.0)
    clonar_com_membrana(img, tabua, -27, -18, nada, pena=1.2, membranar=False)
    cv2.line(img, (966, 519), (1011, 483), (112.0, 74.0, 48.0), 2, cv2.LINE_AA)


MOITA_2 = [(1583, 540), (1584, 526), (1590, 514), (1598, 508), (1610, 505), (1611, 497), (1617, 492), (1619, 484),
           (1628, 480), (1634, 484), (1638, 478), (1646, 474), (1652, 477), (1658, 470), (1667, 471), (1672, 476),
           (1678, 482), (1685, 487), (1694, 490), (1697, 498), (1705, 500), (1712, 503), (1716, 512), (1718, 545),
           (1705, 560), (1690, 563), (1672, 566), (1655, 562), (1640, 568), (1622, 560), (1608, 566), (1595, 558),
           (1583, 555)]


def retocar_mapa2(img: np.ndarray, original: np.ndarray) -> None:
    ponte_pequena(img)
    # folhagem borrada sobre o deque do toco: uma moita inteira por cima
    colar_no_centro(img, original, MOITA_2, 1476, 434, 0.82, True, 0.9)
    colar_no_centro(img, original, MOITA_2, 1540, 440, 0.74, False, 0.9)


# contornos (no recorte do mapa 4) de uma vitória-régia e de uma moita da margem direita
VITORIA_4 = [(x / 5 + 1570, y / 5 + 555) for x, y in (
    (48, 120), (80, 80), (170, 50), (250, 40), (300, 40), (320, 100), (370, 50), (450, 60), (515, 100), (522, 140),
    (510, 185), (440, 225), (330, 250), (180, 248), (90, 215), (50, 165))]
MOITA_4 = [(x / 2.2 + 1930, y / 2.2 + 60) for x, y in (
    (1045, 790), (1075, 760), (1100, 745), (1095, 700), (1110, 665), (1140, 690), (1165, 720), (1175, 690),
    (1215, 665), (1230, 700), (1235, 730), (1250, 740), (1250, 830), (1220, 845), (1185, 830), (1150, 840),
    (1120, 815), (1080, 805))]


# orla (margem de areia e pedra) do rio à direita do mapa 4, faixas da corredeira (Bézier), sombras e marolas
ORLA_4 = [(1380, 478), (1450, 468), (1520, 462), (1580, 458), (1640, 462), (1692, 480), (1722, 498), (1790, 516),
          (1860, 526), (1905, 516), (1948, 508), (1978, 522), (2080, 528), (2112, 562), (2162, 602), (2222, 650),
          (2290, 690), (2330, 716)]
CORREDEIRA_4 = ((1890, 540), (2360, 800))                    # de onde a água desce da ponte até onde some
SOMBRAS_4 = ((1800, 655, 130, 13, 105), (1880, 678, 170, 9, 90), (2050, 850, 150, 11, 80), (1790, 902, 120, 9, 70),
             (2170, 903, 110, 8, 70))                                   # x, y, comprimento, largura, alfa
MAROLAS_4 = ((1745, 620, 44, 170), (1700, 648, 26, 130), (1900, 720, 52, 150), (1870, 742, 30, 120),
             (2010, 790, 46, 135), (1810, 832, 58, 165), (1842, 852, 34, 130), (1690, 900, 40, 140),
             (1960, 940, 62, 150), (2110, 876, 36, 120), (2190, 952, 44, 130), (1760, 950, 30, 110),
             (1560, 520, 40, 150), (1610, 486, 34, 140))                # x, y, comprimento, alfa
# vitórias-régias e vaga-lumes que ficam como estão (elipses: x, y, raio x, raio y)
GUARDADOS_4 = ((1515, 560, 47, 27), (1589, 534, 47, 27), (1684, 541, 52, 30), (1682, 524, 30, 20),
               (1628, 586, 55, 31), (1752, 700, 30, 28), (1677, 791, 28, 28))


def curva_de_pintura(pontos: tuple, n: int = 80, onda: float = 3.0) -> np.ndarray:
    """Bézier cúbica ondulada, para pinceladas de água."""
    p = np.array(pontos, float)
    t = np.linspace(0, 1, n)[:, None]
    q = (1 - t) ** 3 * p[0] + 3 * (1 - t) ** 2 * t * p[1] + 3 * (1 - t) * t ** 2 * p[2] + t ** 3 * p[3]
    q[:, 1] += np.sin(np.linspace(0, 5 * np.pi, n)) * onda
    return q


def pincelada(desenho: ImageDraw.ImageDraw, pontos: np.ndarray, largura: float, cor: tuple, alfa: int,
              origem: tuple, fator: int, afina: float = 1.3) -> None:
    """Traço que afina e some nas pontas, desenhado em tamanho `fator` vezes."""
    for i in range(len(pontos) - 1):
        t = i / (len(pontos) - 1)
        w = largura * float(np.clip(np.sin(np.pi * min(max(t, 0.04), 0.96)) * afina, 0.15, 1.0))
        tinta = cor + (int(alfa * float(np.clip(np.sin(np.pi * t) * 2.2, 0, 1))),)
        p1 = tuple(((pontos[i] - origem) * fator).tolist())
        p2 = tuple(((pontos[i + 1] - origem) * fator).tolist())
        desenho.line([p1, p2], fill=tinta, width=max(1, int(w * fator)))
        r = w * fator / 2
        desenho.ellipse([p2[0] - r, p2[1] - r, p2[0] + r, p2[1] + r], fill=tinta)


def correnteza(de: tuple, ate: tuple, semente: int):
    """Pinceladas curtas e onduladas, lado a lado, descendo de `de` para `ate`: (pontos, largura, alfa, alfa da
    crista clara ou zero)."""
    rng = np.random.default_rng(semente)
    eixo = np.subtract(ate, de).astype(float)
    total = float(np.linalg.norm(eixo))
    ao_longo = eixo / total
    de_lado = np.array((-ao_longo[1], ao_longo[0]))
    for faixa in range(7):
        s = float(rng.uniform(0, 70))
        while s < total - 40:
            comprimento = float(rng.uniform(70, 165))
            passo = s + np.linspace(0, 1, 48) * comprimento
            onda = np.sin(passo / rng.uniform(14.0, 30.0) + rng.uniform(0.0, 2 * np.pi)) * rng.uniform(3.0, 8.0)
            desvio = faixa * 27.0 - 34.0 + rng.uniform(-11.0, 11.0)
            q = np.asarray(de) + np.outer(passo, ao_longo) + np.outer(desvio + onda, de_lado)
            q[:, 1] += 46.0 * (passo / total) ** 2                 # o rio vira para baixo mais adiante
            crista = int(rng.uniform(150, 215)) if rng.random() < 0.6 else 0
            yield q, float(rng.uniform(5.5, 12.5)), int(rng.uniform(150, 215)), crista
            s += comprimento + float(rng.uniform(24, 70))


def rio_do_mapa4(img: np.ndarray, original: np.ndarray) -> None:
    """O rio à direita, onde ficavam o salto dos botos, placas e cordões: água lisa presa à água limpa em volta,
    a corredeira que desce da ponte, sombras, marolas e a espuma junto da margem."""
    trilha, pecas, faixa = marcas_do_mapa(4)
    furo = (crescer_para_baixo(trilha, 3, 5, 3) | crescer_para_baixo(pecas, 6, 14, 6)
            | crescer_para_baixo(faixa, 5, 10, 5))
    agua = mascara([poligono(*ORLA_4, (2310, 760), (2300, 1000), (1545, 1000), (1545, 850), (1590, 836), (1590, 620),
                             (1600, 600), (1380, 560))], TAM_MAPA, 0)
    sujo = mascara([poligono((1380, 440), (1700, 470), (2110, 510), (2180, 640), (2100, 700), (1700, 650),
                             (1650, 520), (1380, 520)), ("e", 2194, 690, 26, 22)], TAM_MAPA, 0)
    guardado = mascara([("e", x, y, rx, ry) for x, y, rx, ry in GUARDADOS_4], TAM_MAPA, 0)
    perto = cv2.dilate((furo | sujo).astype(np.uint8), np.ones((41, 41), np.uint8)) > 0
    alvo = agua & perto & ~guardado
    alvo[972:] = False                                                           # a moldura fica
    # nas pontas a água nova some aos poucos na antiga
    suave = mascara([poligono((1596, 600), (1700, 600), (1700, 1000), (1490, 1000), (1490, 850), (1596, 836)),
                     retangulo(1310, 462, 1440, 580), retangulo(2230, 700, 2370, 960)], TAM_MAPA, 0)
    largo = alvo | (suave & (cv2.dilate(alvo.astype(np.uint8), np.ones((97, 97), np.uint8)) > 0) & ~guardado)
    largo[972:] = False
    limpa = faixa_de_cor(original, (82, 125), (40, 255)) & ~furo & ~sujo
    caixa = caixa_do_furo(largo, 24)
    base = base_sem_tracos(img[caixa], largo[caixa], ~limpa[caixa], 0.45)
    grao = grao_do_trecho(img[706:770, 978:1042].astype(np.float32), largo[caixa].shape, 71, 48, 6.0)
    novo = img.copy()
    novo[caixa] = np.where(largo[caixa][..., None], np.clip(base + grao, 0, 255), img[caixa])
    alfa = np.maximum(alfa_para_fora(alvo, ~agua | guardado, 12.0), alfa_para_fora(alvo, ~suave | guardado, 56.0))
    alfa[~largo] = 0
    img[:] = img * (1 - alfa) + novo * alfa

    fator, x0, y0, x1, y1 = 4, 1360, 440, 2420, 1000
    tela = Image.new("RGBA", ((x1 - x0) * fator, (y1 - y0) * fator), (0, 0, 0, 0))
    d = ImageDraw.Draw(tela)
    canto = (x0, y0)
    for x, y, comprimento, largura, opaco in SOMBRAS_4:
        q = curva_de_pintura(((x - comprimento / 2, y), (x - comprimento / 6, y - 4), (x + comprimento / 6, y + 5),
                              (x + comprimento / 2, y + 1)), 40, 1.6)
        pincelada(d, q, largura, (52, 92, 108), opaco, canto, fator, 1.0)
    for q, largura, opaco, crista in correnteza(*CORREDEIRA_4, semente=404):
        pincelada(d, q, largura, (50, 72, 86), opaco, canto, fator)
        if crista:
            pincelada(d, q + (-2, -8), 3.4, (160, 191, 199), crista, canto, fator)
    pontos = np.array(ORLA_4[:12], float)
    margem = np.concatenate([np.linspace(pontos[i], pontos[i + 1], 20, endpoint=False) for i in range(len(pontos) - 1)])
    margem[:, 1] += np.sin(np.arange(len(margem)) / 5.0) * 1.6
    pincelada(d, margem + (0, 9), 7.0, (62, 118, 130), 150, canto, fator, 4.0)
    pincelada(d, margem + (0, 2), 4.5, (206, 232, 228), 225, canto, fator, 4.0)
    for x, y, comprimento, opaco in MAROLAS_4:
        q = curva_de_pintura(((x - comprimento / 2, y), (x - comprimento / 6, y - 7), (x + comprimento / 6, y + 6),
                              (x + comprimento / 2, y - 1)), 30, 0.0)
        pincelada(d, q, 4.0, (176, 214, 216), opaco, canto, fator)
    camada = np.asarray(tela.resize((x1 - x0, y1 - y0), Image.LANCZOS)).astype(np.float32)
    dentro = cv2.dilate(agua.astype(np.uint8), np.ones((5, 5), np.uint8)) > 0
    dentro = (dentro | mascara([retangulo(2270, 690, 2390, 800)], TAM_MAPA, 0)) & ~guardado   # as faixas somem sozinhas
    a = camada[..., 3:] / 255.0 * dentro[y0:y1, x0:x1, None]
    img[y0:y1, x0:x1] = img[y0:y1, x0:x1] * (1 - a) + camada[..., :3] * a


def retocar_mapa4(img: np.ndarray, original: np.ndarray) -> None:
    """Rio à direita repintado (a cópia por blocos deixava remendos), mata ao longe, moitas no chefe e a ponte."""
    rio_do_mapa4(img, original)
    # um ramo solto que a cópia por blocos deixou na água escura junto da margem
    clonar_com_membrana(img, mascara([("e", 2316, 670, 42, 56)], TAM_MAPA, 0), -6, 122,
                        np.zeros(img.shape[:2], bool), pena=8.0)
    # no lugar do borrão onde ficavam a arara e a placa do meio, a mata na névoa copiada do alto à direita
    longe = borda_irregular([poligono((1400, 310), (1470, 250), (1560, 228), (1640, 250), (1700, 300), (1690, 380),
                                      (1590, 420), (1480, 410), (1410, 380))], 23, 9.0, 30.0)
    clonar_com_membrana(img, longe, 262, -92, np.zeros(img.shape[:2], bool), pena=18.0)
    colar_no_centro(img, original, VITORIA_4, 1880, 770, 1.0, True)
    colar_no_centro(img, original, VITORIA_4, 2010, 840, 0.75)
    colar_no_centro(img, original, MOITA_4, 2200, 430, 1.25, True)               # troncos partidos junto ao chefe
    colar_no_centro(img, original, MOITA_4, 2270, 380, 1.4)
    colar_no_centro(img, original, MOITA_4, 2190, 340, 1.1)
    colar_no_centro(img, original, MOITA_4, 2320, 470, 1.0, True)
    ponte_pequena(img)


def retocar_mapa6(img: np.ndarray, original: np.ndarray) -> None:
    ponte_pequena(img)


REPINTURAS = {1: repintar_mapa1, 3: repintar_mapa3, 5: repintar_mapa5}
RETOQUES = {2: retocar_mapa2, 4: retocar_mapa4, 6: retocar_mapa6}


def limpar_mapa(ilha: int) -> np.ndarray:
    """Apaga textos, números, medalhões, trilha pontilhada e a faixa de minijogos do recorte do mapa."""
    original = abrir(MAPA_FONTE.format(ilha), "RGB").astype(np.float32)
    if (original.shape[1], original.shape[0]) != TAM_MAPA:
        raise Lote5Error(f"mapa {ilha}: recorte com tamanho inesperado")
    if not MAPAS[ilha].get("blocos"):
        return REPINTURAS[ilha](original)
    img = limpar_com_blocos(ilha, original, marcas_do_mapa(ilha)[0])     # mata e água (mapas 2, 4 e 6)
    RETOQUES[ilha](img, original)
    return img


def mestra_mapa(img: np.ndarray) -> np.ndarray:
    corte = u8(img[CORTE_Y:TAM_MAPA[1] - CORTE_Y])
    reduzida = np.asarray(Image.fromarray(corte, "RGB").resize(MESTRA_MAPA, Image.LANCZOS))
    return np.dstack([reduzida, np.full(reduzida.shape[:2], 255, np.uint8)])


def ponto_tela(x: float, y: float) -> tuple[float, float]:
    """Pixel do recorte do mapa para a tela virtual (o mapa ocupa 64,108,1152x444)."""
    escala = MESTRA_MAPA[0] / TAM_MAPA[0] / 2.0
    return 64 + x * escala, 108 + (y - CORTE_Y) * escala


# ─────────────────────────── Mapas internos: atlas, disposições, anfitriões ───────────────────────────

# Centro de cada medalhão pintado (pixels do recorte): o nó do jogo fica em cima dele
# Nós de topo respeitam y >= 226 para as 3 estrelas ficarem inteiras dentro da moldura interna de pergaminho (y >= 125 na tela)
NOS: dict[int, dict[str, tuple[int, int]]] = {
    1: {"p1_rimas": (334, 552), "p2_silabas": (726, 403), "p3_som_inicial": (1167, 542), "p4_vogais_ae": (1485, 345),
        "p5_vogais_iou": (1899, 588), "p_bonus_estrelas": (1805, 226), "p_boss_farol": (2270, 383)},
    2: {"f1_labiais": (335, 550), "f2_liquidas": (726, 403), "f3_oclusivas": (1162, 608),
        "f4_remed_espelho": (1097, 226), "f5_velares": (1485, 343), "f6_familias": (1897, 588),
        "f_bonus_araras": (1798, 226), "f_boss_samauma": (2270, 381)},
    3: {"a1_cvcv": (335, 672), "a2_cvcvcv": (775, 447), "a3_remed_espelho": (1118, 243),
        "a4_remed_vozeamento": (1264, 727), "a5_leitura": (1668, 503), "a_bonus_baloes": (1935, 226),
        "a_boss_fogueira": (2270, 560)},
    4: {"r1_ch_lh": (334, 552), "r2_nh_rr": (726, 403), "r3_ss_qu": (1156, 541), "r4_nasais": (1496, 344),
        "r5_encontros": (1899, 588), "r_bonus_botos": (1801, 226), "r_boss_encontro": (2270, 381)},
    5: {"s1_frases_curtas": (358, 508), "s2_frases_vivas": (737, 350), "s3_remed_fluencia": (1123, 680),
        "s4_compreensao": (1535, 427), "s_bonus_vagalumes": (1828, 229), "s_boss_coroa": (2245, 475)},
}
TAMANHO_NO = 96
# Anfitriões vindos do lote 6 (o boto da ilha 4 é recortado do próprio mapa)
KITS_LOTE6 = LOTE6 + "/03_minijogos_15_kits"
ANFITRIOES_MAPA = {
    2: ("art/export_mg_04/2x/mg_04_host_frog_lilypad@2x.png",
        KITS_LOTE6 + "/mg04_sapo_da_lagoa_RhymeMatch_InitialSound__917ba6b397846432.jpeg"),
    3: ("art/export_mg_10/2x/mg_10_pose_capivara_listen@2x.png",
        KITS_LOTE6 + "/mg10_fabrica_de_sons_capivara_SoundBlend__351b5c46c45e6d50.jpeg"),
    5: ("art/export_mg_13/2x/mg_13_pose_saci_tip_hat@2x.png",
        KITS_LOTE6 + "/mg13_adivinha_do_saci_RiddleRead__969016b4793c8c9b.jpeg"),
}
# Medalhão pintado do chefe de cada ilha: centro, raio e o que sobra acima dele (a coroa da ilha 5)
CHEFES = {1: (2270, 383, 80, ()), 2: (2270, 381, 80, ()), 3: (2269, 556, 77, ()), 4: (2270, 381, 79, ()),
          5: (2245, 484, 82, ((2194, 380), (2208, 392), (2219, 396), (2245, 376), (2268, 396), (2282, 390),
                               (2295, 380), (2291, 408), (2283, 420), (2208, 420), (2199, 406)))}


def recortar_forma(img: np.ndarray, cx: float, cy: float, meio, formas: list[tuple],
                   borda: float = 1.0) -> np.ndarray:
    """RGBA float: recorte de meio-lado `meio` (ou (meio_x, meio_y)) em volta de (cx, cy), opaco nas formas."""
    mx, my = meio if isinstance(meio, tuple) else (meio, meio)
    x0, y0, largo, alto = int(cx) - mx, int(cy) - my, 2 * mx, 2 * my
    fator = 4
    grande = np.zeros((alto * fator, largo * fator), np.uint8)
    for f in formas:
        if f[0] == "e":
            _, x, y, rx, ry = f
            cv2.ellipse(grande, (int(round((x - x0) * fator)), int(round((y - y0) * fator))),
                        (int(rx * fator), int(ry * fator)), 0, 0, 360, 255, -1)
        else:
            pontos = f[1] if f[0] == "p" else ((f[1], f[2]), (f[3], f[2]), (f[3], f[4]), (f[1], f[4]))
            cv2.fillPoly(grande, [np.array([((px - x0) * fator, (py - y0) * fator) for px, py in pontos], np.int32)],
                         255)
    alfa = cv2.resize(grande, (largo, alto), interpolation=cv2.INTER_AREA).astype(np.float32)
    if borda:
        alfa = cv2.GaussianBlur(alfa, (0, 0), borda * 0.6)
    return np.dstack([img[y0:y0 + alto, x0:x0 + largo, :3].astype(np.float32), alfa])


def medir_caixa(a: np.ndarray, limiar: float = 8.0) -> tuple[int, int, int, int]:
    ys, xs = np.nonzero(a[..., 3] > limiar)
    return int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1


def por_altura(a: np.ndarray, alto: int) -> np.ndarray:
    """Apara o transparente e põe na altura pedida (largura par, 1 px de folga)."""
    x0, y0, x1, y1 = medir_caixa(a)
    a = a[y0:y1, x0:x1]
    largo = max(2, int(round(a.shape[1] * (alto - 2) / a.shape[0])))
    miolo = redimensionar(a, largo, alto - 2)
    tela = np.zeros((alto, largo + 2 + largo % 2, 4), np.float32)
    tela[1:alto - 1, 1:largo + 1] = miolo
    return tela


def cortar_boto() -> np.ndarray:
    """O boto Pipoca pintado no mapa da ilha 4, com o lago em volta (GrabCut a partir de um contorno)."""
    img = abrir(MAPA_FONTE.format(4), "RGB")
    x0, y0 = 224, 220
    rec = np.ascontiguousarray(img[y0:460, x0:540])
    corpo = [(332, 290), (355, 266), (382, 246), (410, 238), (430, 239), (446, 246), (457, 260), (466, 264),
             (486, 263), (494, 272), (484, 281), (489, 300), (488, 308), (473, 318), (437, 326), (433, 347),
             (448, 360), (459, 380), (456, 388), (447, 388), (430, 371), (421, 371), (414, 394), (390, 402),
             (350, 402), (324, 416), (319, 410), (327, 392), (340, 372), (318, 386), (294, 391), (297, 367),
             (303, 336), (308, 328), (299, 327), (281, 314), (284, 303), (297, 298), (330, 291)]
    lago = [(241, 381), (262, 366), (298, 362), (440, 340), (474, 346), (494, 359), (516, 384), (494, 394),
            (452, 411), (426, 431), (380, 438), (322, 436), (282, 424), (250, 408), (241, 394)]
    local = lambda pts: np.array([(px - x0, py - y0) for px, py in pts], np.int32)
    dentro = np.zeros(rec.shape[:2], np.uint8)
    cv2.fillPoly(dentro, [local(corpo)], 1)
    agua = np.zeros_like(dentro)
    cv2.fillPoly(agua, [local(lago)], 1)
    uniao = dentro | agua
    mascara_gc = np.full(rec.shape[:2], cv2.GC_BGD, np.uint8)
    mascara_gc[cv2.dilate(uniao, np.ones((9, 9), np.uint8)) > 0] = cv2.GC_PR_BGD
    mascara_gc[uniao > 0] = cv2.GC_PR_FGD
    mascara_gc[cv2.erode(dentro, np.ones((7, 7), np.uint8)) > 0] = cv2.GC_FGD
    cv2.setRNGSeed(0)
    fundo, frente = np.zeros((1, 65)), np.zeros((1, 65))
    cv2.grabCut(cv2.cvtColor(rec, cv2.COLOR_RGB2BGR), mascara_gc, None, fundo, frente, 6, cv2.GC_INIT_WITH_MASK)
    solido = np.isin(mascara_gc, (cv2.GC_FGD, cv2.GC_PR_FGD)).astype(np.uint8)
    n, rotulos, info, _ = cv2.connectedComponentsWithStats(solido)
    solido = (rotulos == 1 + int(np.argmax(info[1:, cv2.CC_STAT_AREA]))).astype(np.uint8)
    solido = cv2.morphologyEx(solido, cv2.MORPH_CLOSE, np.ones((5, 5), np.uint8))
    vao = [(452, 290), (460, 289), (470, 286), (480, 283), (488, 278), (494, 272), (498, 284), (495, 299), (489, 303),
           (485, 302), (475, 301), (465, 298), (456, 294)]      # o rio aparece entre as duas mandíbulas
    cv2.fillPoly(solido, [local(vao)], 0)
    cor = rec.astype(np.float32)                              # sobra de grama, rio e pedra por fora do contorno
    fundo_claro = (cor @ np.array([0.299, 0.587, 0.114], np.float32) > 80) & (cor[..., 0] - cor[..., 1] < 8)
    aro = (solido > 0) & (cv2.erode(solido, np.ones((7, 7), np.uint8)) == 0)
    aro &= cv2.dilate(agua, np.ones((5, 5), np.uint8)) == 0      # a espuma da linha d'água fica
    solido = np.where(aro & fundo_claro, 0, solido).astype(np.uint8)
    alfa = cv2.GaussianBlur(solido.astype(np.float32) * 255.0, (0, 0), 0.8)
    miolo = cv2.erode(solido, np.ones((3, 3), np.uint8)) > 0
    _, (li, co) = ndi.distance_transform_edt(~miolo, return_indices=True)
    return np.dstack([np.where(miolo[..., None], cor, cor[li, co]), alfa])   # borda com a cor de dentro, sem halo


def anfitriao_do_mapa(ilha: int) -> np.ndarray | None:
    if ilha == 4:
        return por_altura(cortar_boto(), 248)
    if ilha in ANFITRIOES_MAPA:
        return por_altura(abrir(ANFITRIOES_MAPA[ilha][0]).astype(np.float32), 248)
    return None


def brilho_dourado(meio: tuple, raio: float, alcance: float, cor: tuple = (255, 214, 96)) -> np.ndarray:
    mx, my = meio
    yy, xx = np.mgrid[0:2 * my, 0:2 * mx].astype(np.float32) + 0.5
    d = np.hypot(xx - mx, yy - my)
    alfa = np.clip(1 - (d - raio) / alcance, 0, 1) ** 1.6 * 235.0
    alfa[d < raio - 4] = 0
    return np.dstack([np.full(d.shape, c, np.float32) for c in cor] + [alfa])


def no_do_chefe(ilha: int) -> np.ndarray:
    """O medalhão pintado do chefe com um halo dourado; 218 px de largura na mestra (109 lógicos = 96 x 1,14).

    A coroa da ilha 5 alonga o desenho por igual para cima e para baixo: o centro segue sobre o ponto do nó.
    """
    cx, cy, r, coroa = CHEFES[ilha]
    img = abrir(MAPA_FONTE.format(ilha), "RGB")
    meio = r + 10
    alto = max([meio] + [int(cy - py) + 4 for _, py in coroa])
    formas = [circulo(cx, cy, r)] + ([("p", coroa)] if coroa else [])
    disco = recortar_forma(img, cx, cy, (meio, alto), formas)
    tela = brilho_dourado((meio, alto), r, 11.0)
    empilhar(tela, disco)
    return redimensionar(tela, 218, 2 * int(round(109 * alto / meio)))


def etapa_mapas(ilhas: list[int]) -> None:
    for ilha in ilhas:
        contexto = f"island_map_isl0{ilha}"
        fundo = u8(alisar_cor(mestra_mapa(limpar_mapa(ilha)).astype(np.float32), *ALISAR_MAPA))
        pecas = [(f"map_isl0{ilha}_bg", fundo, (0.0, 0.0))]
        anfitriao = anfitriao_do_mapa(ilha)
        if anfitriao is not None:
            pecas.append((f"map_isl0{ilha}_host", u8(anfitriao), None))
        if ilha in CHEFES:
            pecas.append((f"map_isl0{ilha}_node_boss", u8(no_do_chefe(ilha)), "centro"))
        prontas = quantizar([m for _, m, _ in pecas], **PALETA_MAPA)
        desenhos = []
        for (ident, _, pivo), mestra in zip(pecas, prontas):
            h, w = mestra.shape[:2]
            if pivo is None:                                      # anfitrião: pés
                pivo = (w / 4, h / 2 - 0.5)
            elif pivo == "centro":
                pivo = (w / 4, h / 4)
            desenhos.append((ident, mestra, pivo, f"{MAPAS_REL}/{ident}.png"))
        gravar_contexto(contexto, desenhos)
        disposicao = {"schema_version": 1, "context": contexto,
                      "layers": [{"id": f"map_isl0{ilha}_bg", "x": 64, "y": 108, "scale": 1.0, "parallax": 0.0}]}
        if ilha in NOS:
            disposicao["nodes"] = [{"stage": fase, "x": arredondar(ponto_tela(*centro)[0]),
                                    "y": arredondar(ponto_tela(*centro)[1])} for fase, centro in NOS[ilha].items()]
            disposicao["node_size"] = TAMANHO_NO
        gravar(f"{ATLAS_REL}/{contexto}.layout.json", json_bytes(disposicao))
        print(f"{contexto}: " + "  ".join(f"{d[0].split('_', 2)[-1]}={d[1].shape[1]}x{d[1].shape[0]}" for d in desenhos))


# ─────────────────────────── Peças comuns dos mapas (island_map_ui) ───────────────────────────

def apagar_no_disco(img: np.ndarray, cx: int, cy: int, raio: int, limiar: float = 0.0) -> np.ndarray:
    """Tira o desenho do miolo do medalhão (número, estrela, cadeado), interpolando a cor do próprio disco."""
    meio = raio + 14
    rec = img[cy - meio:cy + meio, cx - meio:cx + meio, :3].astype(np.float32).copy()
    yy, xx = np.mgrid[0:2 * meio, 0:2 * meio].astype(np.float32) + 0.5 - meio
    d = np.hypot(xx, yy)
    luz = rec.mean(axis=2)
    anel = (d >= raio) & (d < raio + 8)
    marca = d < raio
    if limiar:
        marca &= np.abs(luz - float(np.median(luz[anel]))) > limiar
        marca = (cv2.dilate(marca.astype(np.uint8), np.ones((9, 9), np.uint8)) > 0) & (d < raio + 4)
    liso = empurra_puxa(rec, (~marca & (d < raio + 8)).astype(np.float32))
    liso = cv2.GaussianBlur(liso, (0, 0), 2.0)
    alfa = cv2.GaussianBlur(marca.astype(np.float32), (0, 0), 1.5)[..., None]
    saida = img[..., :3].astype(np.float32).copy()
    saida[cy - meio:cy + meio, cx - meio:cx + meio] = rec * (1 - alfa) + liso * alfa
    return saida


def apagar_algarismo(img: np.ndarray, caixa: tuple, limiar: float = 40.0) -> np.ndarray:
    """Tira um número escuro de um desenho claro (a estrela do bônus) e preenche com a cor clara em volta."""
    x0, y0, x1, y1 = caixa
    saida = img[..., :3].astype(np.float32).copy()
    rec = saida[y0 - 12:y1 + 12, x0 - 12:x1 + 12]
    luz = rec @ np.array([0.299, 0.587, 0.114], np.float32)
    clara = float(np.percentile(luz, 75))
    dentro = np.zeros(luz.shape, np.uint8)
    dentro[12:-12, 12:-12] = 1
    escuro = ((luz < clara - limiar) & (dentro > 0)).astype(np.uint8)
    janela = cv2.dilate(dentro, np.ones((3, 3), np.uint8)) > 0
    marca = (cv2.dilate(escuro, np.ones((5, 5), np.uint8)) > 0) & janela
    conhecido = (~marca & (luz > clara - 12)).astype(np.float32)
    liso = cv2.GaussianBlur(empurra_puxa(rec.copy(), conhecido), (0, 0), 1.2)
    alfa = cv2.GaussianBlur(marca.astype(np.float32), (0, 0), 0.7)[..., None]
    rec[...] = rec * (1 - alfa) + liso * alfa
    return saida


def no_redondo(img: np.ndarray, cx: int, cy: int, raio: int) -> np.ndarray:
    """Disco pintado em mestra 192x192 (nó de 96 px)."""
    return redimensionar(recortar_forma(img, cx, cy, raio + 3, [circulo(cx, cy, raio)]), 192, 192)


def mudar_matiz(a: np.ndarray, giro: int, saturacao: float = 1.0, valor: float = 1.0) -> np.ndarray:
    hsv = cv2.cvtColor(u8(a[..., :3]), cv2.COLOR_RGB2HSV).astype(np.float32)
    hsv[..., 0] = (hsv[..., 0] + giro) % 180
    hsv[..., 1] = np.clip(hsv[..., 1] * saturacao, 0, 255)
    hsv[..., 2] = np.clip(hsv[..., 2] * valor, 0, 255)
    rgb = cv2.cvtColor(u8(hsv), cv2.COLOR_HSV2RGB).astype(np.float32)
    return np.dstack([rgb, a[..., 3]])


def desenhar_vetor(lado: int, desenho_fn, fator: int = 4) -> np.ndarray:
    """Desenha em tamanho 4x com o PIL e reduz (bordas suaves, sem halo)."""
    tela = Image.new("RGBA", (lado * fator, lado * fator), (0, 0, 0, 0))
    desenho_fn(ImageDraw.Draw(tela), lado * fator)
    return redimensionar(np.asarray(tela).astype(np.float32), lado, lado)


def estrela_pintada(cheia: bool) -> np.ndarray:
    cima, baixo, linha = ((255, 214, 72), (246, 168, 30), (132, 82, 24)) if cheia else \
        ((214, 214, 210), (160, 160, 158), (92, 92, 90))

    def traco(d: ImageDraw.ImageDraw, n: int) -> None:
        c = n / 2
        pontos = [(c + math.sin(k * math.pi / 5) * (0.47 if k % 2 == 0 else 0.23) * n,
                   c * 1.06 - math.cos(k * math.pi / 5) * (0.47 if k % 2 == 0 else 0.23) * n) for k in range(10)]
        d.polygon(pontos, fill=linha + (255,))
        d.line(pontos + pontos[:2], fill=linha + (255,), width=n // 11, joint="curve")
        interno = [(c + (x - c) * 0.80, c * 1.06 + (y - c * 1.06) * 0.80) for x, y in pontos]
        d.polygon(interno, fill=baixo + (255,))
        alto = [(c + (x - c) * 0.62, c * 0.98 + (y - c * 1.06) * 0.62) for x, y in pontos]
        d.polygon(alto, fill=cima + (255,))
        d.ellipse([c - n * 0.13, c - n * 0.12, c - n * 0.03, c - n * 0.02], fill=(255, 250, 225, 230))

    return desenhar_vetor(64, traco)


def ponto_da_trilha() -> np.ndarray:
    def traco(d: ImageDraw.ImageDraw, n: int) -> None:
        d.ellipse([n * 0.04, n * 0.04, n * 0.96, n * 0.96], fill=(122, 86, 44, 255))
        d.ellipse([n * 0.14, n * 0.13, n * 0.86, n * 0.83], fill=(236, 204, 138, 255))
        d.ellipse([n * 0.20, n * 0.18, n * 0.80, n * 0.72], fill=(250, 226, 164, 255))
        d.ellipse([n * 0.28, n * 0.24, n * 0.50, n * 0.40], fill=(255, 247, 214, 255))

    return desenhar_vetor(32, traco)


def halo_suave() -> np.ndarray:
    lado = 272
    yy, xx = np.mgrid[0:lado, 0:lado].astype(np.float32) + 0.5 - lado / 2
    d = np.hypot(xx, yy) / (lado / 2)
    alfa = np.exp(-((d - 0.72) / 0.13) ** 2) * 235 + np.clip(1 - d / 0.72, 0, 1) * 70
    alfa *= np.clip((1.0 - d) / 0.06, 0, 1)
    return np.dstack([np.full((lado, lado), 255.0), np.full((lado, lado), 250.0), np.full((lado, lado), 232.0),
                      alfa]).astype(np.float32)


def cadeado_pintado() -> np.ndarray:
    """O cadeado do medalhão bloqueado da ilha 4, recortado do disco cinza."""
    img = abrir(MAPA_FONTE.format(4), "RGB")
    x0, y0 = 1750, 148
    rec = np.ascontiguousarray(img[y0:272, x0:1850])
    fora = [(1774, 205), (1774, 188), (1778, 173), (1789, 164), (1800, 162), (1812, 164), (1823, 173),
            (1827, 188), (1827, 205), (1837, 208), (1838, 254), (1832, 260), (1768, 260), (1763, 254),
            (1764, 208)]
    furo = [(1787, 203), (1787, 189), (1791, 180), (1800, 177), (1810, 180), (1814, 189), (1814, 203)]
    local = lambda pts: np.array([(px - x0, py - y0) for px, py in pts], np.int32)
    forma = np.zeros(rec.shape[:2], np.uint8)
    cv2.fillPoly(forma, [local(fora)], 1)
    cv2.fillPoly(forma, [local(furo)], 0)
    mascara_gc = np.full(rec.shape[:2], cv2.GC_BGD, np.uint8)
    mascara_gc[cv2.dilate(forma, np.ones((5, 5), np.uint8)) > 0] = cv2.GC_PR_BGD
    mascara_gc[forma > 0] = cv2.GC_PR_FGD
    mascara_gc[cv2.erode(forma, np.ones((7, 7), np.uint8)) > 0] = cv2.GC_FGD
    cv2.setRNGSeed(0)
    fundo, frente = np.zeros((1, 65)), np.zeros((1, 65))
    cv2.grabCut(cv2.cvtColor(rec, cv2.COLOR_RGB2BGR), mascara_gc, None, fundo, frente, 5, cv2.GC_INIT_WITH_MASK)
    solido = np.isin(mascara_gc, (cv2.GC_FGD, cv2.GC_PR_FGD)).astype(np.float32)
    alfa = cv2.GaussianBlur(solido * 255.0, (0, 0), 0.7)
    return np.dstack([rec.astype(np.float32), alfa])


def pecas_de_mapa() -> list[tuple[str, np.ndarray]]:
    um = abrir(MAPA_FONTE.format(1), "RGB")
    quatro = abrir(MAPA_FONTE.format(4), "RGB")
    cinco = abrir(MAPA_FONTE.format(5), "RGB")
    tres = abrir(MAPA_FONTE.format(3), "RGB")
    verde = no_redondo(apagar_no_disco(um, 334, 552, 40, 20.0), 334, 552, 60)
    bloqueado = no_redondo(apagar_no_disco(quatro, 1800, 214, 52), 1800, 214, 59)
    bonus = no_redondo(apagar_algarismo(cinco, (1816, 213, 1841, 249)), 1828, 229, 62)
    chefe = no_redondo(tres, 2269, 556, 77)
    cadeado = cadeado_pintado()
    cadeado = por_altura(cadeado, 110)
    return [("map_dot", ponto_da_trilha()), ("map_halo", halo_suave()), ("map_lock", cadeado),
            ("map_node_available", mudar_matiz(verde, 42, 1.1, 1.02)), ("map_node_bonus", bonus),
            ("map_node_boss", chefe), ("map_node_done", verde), ("map_node_locked", bloqueado),
            ("map_star_empty", estrela_pintada(False)), ("map_star_full", estrela_pintada(True))]


def etapa_ui() -> None:
    desenhos = []
    for ident, mestra in pecas_de_mapa():
        mestra = u8(mestra)
        h, w = mestra.shape[:2]
        desenhos.append((ident, mestra, (w / 4, h / 4), f"{UI_MAPA_REL}/{ident}.png"))
    gravar_contexto("island_map_ui", desenhos)
    print("island_map_ui: " + "  ".join(f"{d[0][4:]}={d[1].shape[1]}x{d[1].shape[0]}" for d in desenhos))


# ─────────────────────────── Logo "ALPHA KIDS" (letras de madeira penduradas) ───────────────────────────

ALFABETO = LOTE6 + "/05_tipografia_alfabetos_medalhoes/typo_alfabeto_algarismos_madeira_corda__8da2bee097b13b87.jpeg"
# caixas das letras na prancha 2688x1512
LETRAS = {"A": (96, 92, 356, 392), "D": (958, 92, 1214, 392), "H": (2098, 92, 2336, 392),
          "I": (2404, 92, 2568, 392), "K": (366, 440, 612, 740), "L": (652, 440, 868, 740),
          "P": (1810, 440, 2034, 740), "S": (96, 788, 306, 1082)}
LOGO_LOGICO = (760, 190)


def recortar_letra(prancha: np.ndarray, caixa: tuple) -> np.ndarray:
    """Letra sobre fundo branco (inclusive os vazados), com a borda descontaminada."""
    x0, y0, x1, y1 = caixa
    rgb = prancha[y0:y1, x0:x1].astype(np.float32)
    d = (255.0 - rgb).max(axis=2)
    rot, n = ndi.label(d <= 16.0, structure=np.ones((3, 3)))
    areas = np.bincount(rot.ravel(), minlength=n + 1)
    fundo = (rot > 0) & (areas[rot] >= 60)
    fundo = ndi.binary_propagation(fundo, mask=fundo | (d <= 36.0))
    borda = ndi.binary_dilation(fundo, iterations=2) & ~fundo
    referencia = ndi.maximum_filter(np.where(fundo, 0.0, d), size=7)
    alfa = np.where(fundo, 0.0, 1.0).astype(np.float32)
    alfa[borda] = np.clip((d[borda] - 6.0) / np.maximum(referencia[borda] - 6.0, 1.0), 0.0, 1.0)
    a = np.clip(alfa, 1e-3, 1.0)[..., None]
    cor = np.where(borda[..., None], np.clip((rgb - (1.0 - a) * 255.0) / a, 0.0, 255.0), rgb)
    solto = np.dstack([cor, alfa * 255.0]).astype(np.float32)
    # só a letra (o maior pedaço): vizinhos que encostem na caixa saem
    pedacos, m = ndi.label(alfa > 0.05, structure=np.ones((3, 3)))
    if m > 1:
        tam = np.bincount(pedacos.ravel(), minlength=m + 1)
        tam[0] = 0
        solto[pedacos != int(np.argmax(tam)), 3] = 0
    bx0, by0, bx1, by1 = medir_caixa(solto)
    return solto[by0:by1, bx0:bx1]


def girar(sprite: np.ndarray, graus: float) -> np.ndarray:
    h, w = sprite.shape[:2]
    folga = 16
    giro = cv2.getRotationMatrix2D((w / 2, 0.0), graus, 1.0)
    giro[0, 2] += folga
    giro[1, 2] += folga
    premult = sprite.copy()
    premult[..., :3] *= premult[..., 3:4] / 255.0
    saida = cv2.warpAffine(premult, giro, (w + 2 * folga, h + 2 * folga), flags=cv2.INTER_CUBIC)
    saida = np.clip(saida, 0, 255)
    saida[..., :3] = np.clip(saida[..., :3] / np.maximum(saida[..., 3:4] / 255.0, 1e-6), 0, 255)
    return saida


def corda(tela_w: int, tela_h: int, curva, espessura: int, x0: float, x1: float) -> np.ndarray:
    """Corda torcida ao longo de curva(x): contorno escuro, fio claro e gomos diagonais (desenho 4x)."""
    def traco(d: ImageDraw.ImageDraw, _n: int) -> None:
        f = 4
        xs = np.linspace(x0, x1, int((x1 - x0) / 2) + 2)
        pontos = [(float(x) * f, float(curva(x)) * f) for x in xs]
        r = espessura * f / 2
        for px, py in pontos:
            d.ellipse([px - r - f * 1.6, py - r - f * 1.6, px + r + f * 1.6, py + r + f * 1.6], fill=(96, 62, 30, 255))
        for px, py in pontos:
            d.ellipse([px - r, py - r, px + r, py + r], fill=(214, 170, 104, 255))
        passo = espessura * 0.95
        x = x0
        while x < x1:
            y = float(curva(x))
            d.line([((x - espessura * 0.30) * f, (y + espessura * 0.42) * f),
                    ((x + espessura * 0.34) * f, (y - espessura * 0.42) * f)], fill=(150, 104, 56, 255), width=2 * f)
            d.line([((x - espessura * 0.02) * f, (y + espessura * 0.34) * f),
                    ((x + espessura * 0.48) * f, (y - espessura * 0.22) * f)], fill=(244, 214, 150, 255), width=f)
            x += passo

    grande = Image.new("RGBA", (tela_w * 4, tela_h * 4), (0, 0, 0, 0))
    traco(ImageDraw.Draw(grande), 0)
    return redimensionar(np.asarray(grande).astype(np.float32), tela_w, tela_h)


def montar_logo() -> np.ndarray:
    prancha = abrir(ALFABETO, "RGB")
    largura, altura = 2 * LOGO_LOGICO[0], 2 * LOGO_LOGICO[1]
    alto_letra = 192                                  # 96 px na tela
    letras = []
    for nome in "ALPHA KIDS":
        if nome == " ":
            letras.append(None)
            continue
        solta = recortar_letra(prancha, LETRAS[nome])
        w = int(round(solta.shape[1] * alto_letra / solta.shape[0]))
        letras.append(redimensionar(solta, w, alto_letra))
    folga, espaco = 12, 74
    total = sum(espaco if a is None else a.shape[1] + folga for a in letras) - folga
    x = (largura - total) / 2
    meio = largura / 2

    def curva(px: float) -> float:                     # corda bamba: mais baixa no meio
        t = (px - meio) / (largura / 2 - 16)
        return 30.0 + 34.0 * (1 - t * t)

    tela = np.zeros((altura, largura, 4), np.float32)
    sombra = np.zeros((altura, largura), np.float32)
    pecas, cordoes = [], []
    rng = np.random.default_rng(3)
    for indice, a in enumerate(letras):
        if a is None:
            x += espaco
            continue
        cx = x + a.shape[1] / 2
        graus = float((-1) ** indice * (1.6 + 2.2 * rng.random()))
        topo = curva(cx) + 40.0 + float(rng.random()) * 10.0
        girada = girar(a, graus)
        gx, gy = int(round(cx - girada.shape[1] / 2)), int(round(topo - 16))
        pecas.append((girada, gx, gy))
        # os fios descem só onde a letra tem madeira em cima (o braço do L não tem)
        cheias = girada[..., 3] > 128
        primeira = np.where(cheias.any(axis=0), cheias.argmax(axis=0), girada.shape[0])
        colunas = np.flatnonzero(primeira <= primeira.min() + alto_letra // 5)
        for percentil in (18, 82):
            u = int(np.percentile(colunas, percentil))
            px = gx + u
            cordoes.append((px, curva(px), px, gy + float(primeira[u]) + 16))
        x += a.shape[1] + folga
    risco = Image.new("RGBA", (largura * 2, altura * 2), (0, 0, 0, 0))
    d = ImageDraw.Draw(risco)
    for px0, py0, px1, py1 in cordoes:                 # fios que seguram cada letra
        d.line([(px0 * 2, py0 * 2), (px1 * 2, py1 * 2)], fill=(96, 62, 30, 255), width=14)
    for px0, py0, px1, py1 in cordoes:
        d.line([(px0 * 2, py0 * 2), (px1 * 2, py1 * 2)], fill=(208, 164, 100, 255), width=7)
    empilhar(tela, redimensionar(np.asarray(risco).astype(np.float32), largura, altura))
    principal = corda(largura, altura, curva, 16, 18.0, largura - 18.0)
    empilhar(tela, principal)
    for px in (20.0, largura - 20.0):                  # nós das pontas
        no = corda(largura, altura, lambda u, a=px: curva(a) + (u - a) * 0.2, 30, px - 6, px + 6)
        empilhar(tela, no)
    for girada, gx, gy in pecas:
        h, w = girada.shape[:2]
        ax0, ay0 = max(gx + 8, 0), max(gy + 12, 0)
        ax1, ay1 = min(gx + 8 + w, largura), min(gy + 12 + h, altura)
        sombra[ay0:ay1, ax0:ax1] = np.maximum(sombra[ay0:ay1, ax0:ax1],
                                              girada[ay0 - gy - 12:ay1 - gy - 12, ax0 - gx - 8:ax1 - gx - 8, 3])
    sombra = cv2.GaussianBlur(sombra, (0, 0), 5) * 0.38
    escura = np.dstack([np.full_like(sombra, 40), np.full_like(sombra, 24), np.full_like(sombra, 16), sombra])
    base = escura.copy()
    empilhar(base, tela)
    for girada, gx, gy in pecas:
        h, w = girada.shape[:2]
        ax0, ay0, ax1, ay1 = max(gx, 0), max(gy, 0), min(gx + w, largura), min(gy + h, altura)
        empilhar(base, girada[ay0 - gy:ay1 - gy, ax0 - gx:ax1 - gx], ax0, ay0)
    return base


def etapa_logo() -> None:
    mestra = quantizar([u8(montar_logo())], cores=224, semi=80, ruido=3.0)[0]
    gravar_contexto("typo_logo", [("typo_logo_alpha_kids", mestra, (0.0, 0.0),
                                   f"{LOGO_REL}/ui_typo_logo_alpha_kids.png")])
    w, h = LOGO_LOGICO
    disposicao = {"schema_version": 1, "context": "typo_logo",
                  "layers": [{"id": "typo_logo_alpha_kids", "x": 640 - w // 2, "y": 178 - h // 2, "scale": 1.0,
                              "parallax": 0.0}]}
    gravar(f"{ATLAS_REL}/typo_logo.layout.json", json_bytes(disposicao))
    x0, y0, x1, y1 = medir_caixa(mestra.astype(np.float32))
    print(f"typo_logo: {mestra.shape[1]}x{mestra.shape[0]}, visível em x {640 - w / 2 + x0 / 2:.0f}..{640 - w / 2 + x1 / 2:.0f}"
          f" y {178 - h / 2 + y0 / 2:.0f}..{178 - h / 2 + y1 / 2:.0f}")


# ─────────────────────────── Capturas de conferência ───────────────────────────

CAPTURAS_REL = "art/relatorios/capturas_alpha3"


def ler_json(rel: str) -> dict:
    return json.loads(ler(rel, MAX_JSON_BYTES).decode("utf-8-sig"))


def mestras_do_job(contexto: str) -> dict[str, tuple[np.ndarray, dict]]:
    job = ler_json(f"art/jobs/{contexto}.job.json")
    return {d["id"]: (abrir(f"art/export_{contexto}/2x/{d['id']}@2x.png"), d) for d in job["drawings"]}


def compor_cena(contexto: str, deslocamento: tuple[float, float] = (0.0, 0.0), ocultar: tuple = ()) -> np.ndarray:
    """Cena 1280x720 como o jogo desenha: cada camada da disposição, no pivô, na escala e com o parallax."""
    layout = ler_json(f"{ATLAS_REL}/{contexto}.layout.json")
    mestras = mestras_do_job(contexto)
    tela = np.zeros((TELA[1], TELA[0], 3), np.float32)
    tela[:] = (255, 0, 255)
    for camada in layout["layers"]:
        if camada["id"].startswith(ocultar) if ocultar else False:
            continue
        mestra, info = mestras[camada["id"]]
        escala = camada["scale"]
        largo, alto = info["width"] * escala, info["height"] * escala
        sprite = redimensionar(mestra.astype(np.float32), max(1, round(largo)), max(1, round(alto)))
        x = camada["x"] - info["pivot_x"] * escala + deslocamento[0] * camada["parallax"]
        y = camada["y"] - info["pivot_y"] * escala + deslocamento[1] * camada["parallax"]
        sobre(tela, sprite, round(x), round(y))
    return tela


def fonte(tamanho: int) -> ImageFont.ImageFont:
    return ImageFont.load_default(size=tamanho)


def marcar_area(img: Image.Image, ret: tuple, cor: tuple, rotulo: str) -> None:
    d = ImageDraw.Draw(img, "RGBA")
    d.rectangle(ret, outline=cor + (255,), width=3)
    d.text((ret[0] + 6, ret[1] + 4), rotulo, fill=cor + (255,), font=fonte(16), stroke_width=2,
           stroke_fill=(0, 0, 0, 255))


def captura_cena(contexto: str, rotulo: str) -> None:
    img = Image.fromarray(u8(compor_cena(contexto)), "RGB")
    if contexto == "mg_biblioteca":
        marcar_area(img, (152, 182, 152 + 976, 182 + 412), (255, 235, 90), "livro aberto 976x412")
    else:
        marcar_area(img, (304, 70, 976, 560), (255, 235, 90), "logo, subtitulo e botoes")
        marcar_area(img, (80, 320, 300, 680), (120, 230, 255), "Lala no poleiro")
    saida = io.BytesIO()
    img.save(saida, "PNG", compress_level=9)
    gravar(f"{CAPTURAS_REL}/lote5_{rotulo}.png", saida.getvalue())


def etapa_capturas_parallax(contextos: list[str]) -> None:
    for contexto in contextos:
        rotulo = "biblioteca" if contexto == "mg_biblioteca" else contexto.replace("splash_ilha", "ilha")
        captura_cena(contexto, rotulo)


# ─────────────────────────── Manifesto de proveniência ───────────────────────────

MANIFESTO = "art/manifest/lote5_provenance.json"
CONTEXTOS_LOTE5 = [*FONTES_PARALLAX, *(f"island_map_isl0{i}" for i in range(1, 7)), "island_map_ui", "typo_logo"]
# Peça comum dos mapas -> ilha do recorte de onde saiu (as desenhadas pelo script citam a referência visual)
ORIGEM_UI = {"map_dot": 1, "map_halo": 1, "map_lock": 4, "map_node_available": 1, "map_node_bonus": 5,
             "map_node_boss": 3, "map_node_done": 1, "map_node_locked": 4, "map_star_empty": 1, "map_star_full": 1}
NOTAS = ("Lote 5 (ambientes): camadas de parallax das ilhas 2 a 5 e da biblioteca, palcos compostos (só biblioteca "
         "de arte), fundos dos mapas internos sem textos, números e selos pintados, peças comuns dos mapas, "
         "anfitriões e o logo. map_dot, map_halo, map_star_full e map_star_empty são desenhados pelo próprio script "
         "(a fonte citada é a referência visual).")


def biblioteca_e_fonte(contexto: str, ident: str) -> tuple[str, str]:
    """(cópia da peça na biblioteca de arte, prancha de origem em _inbox_raw)."""
    if contexto in FONTES_PARALLAX:
        if ident.startswith("host_"):
            return f"{ANFITRIOES_REL}/chr_{ident}.png", ANFITRIOES[contexto][2]
        _, pasta, arquivos = FONTES_PARALLAX[contexto]
        return f"{CAMADAS_REL}/{ident}.png", f"{LOTE7}/{pasta}/{arquivos[int(ident[-1]) - 1]}"
    if contexto.startswith("island_map_isl"):
        ilha = int(contexto[-2:])
        if ident.endswith("_host") and ilha in ANFITRIOES_MAPA:
            return f"{MAPAS_REL}/{ident}.png", ANFITRIOES_MAPA[ilha][1]
        return f"{MAPAS_REL}/{ident}.png", MAPA_FONTE.format(ilha)
    if contexto == "island_map_ui":
        return f"{UI_MAPA_REL}/{ident}.png", MAPA_FONTE.format(ORIGEM_UI[ident])
    return f"{LOGO_REL}/ui_typo_logo_alpha_kids.png", ALFABETO


def registro(ident: str, contexto: str | None, fonte_rel: str, arquivo: str) -> dict:
    dados = ler(arquivo, MAX_OUTPUT_BYTES)
    with Image.open(io.BytesIO(dados)) as imagem:
        largo, alto = imagem.size
    return {"id": ident, "atlas": contexto, "source": fonte_rel, "file": arquivo, "sha256": sha256(dados),
            "size": [largo, alto]}


def etapa_manifesto() -> None:
    pecas = []
    for contexto in CONTEXTOS_LOTE5:
        job = ler_json(f"art/jobs/{contexto}.job.json")
        for d in job["drawings"]:
            destino, origem = biblioteca_e_fonte(contexto, d["id"])
            if ler(destino, MAX_OUTPUT_BYTES) != ler(f"art/export_{contexto}/2x/{d['id']}@2x.png", MAX_OUTPUT_BYTES):
                raise Lote5Error(f"{destino} difere do export de {contexto}")
            pecas.append(registro(d["id"], contexto, origem, destino))
    for contexto, (prefixo, pasta, arquivos) in FONTES_PARALLAX.items():
        nome = "biblioteca" if prefixo == "env_lib" else prefixo.split("_")[1]
        pecas.append(registro(f"env_stage_{nome}_backdrop", None, f"{LOTE7}/{pasta}/{arquivos[0]}",
                              f"{PALCOS_REL}/env_stage_{nome}_backdrop.png"))
    fontes = sorted({p["source"] for p in pecas})
    manifesto = {"schema_version": 1, "lote": LOTE, "notes": NOTAS,
                 "sources": [{"path": f, "sha256": sha256(ler(f))} for f in fontes],
                 "atlases": CONTEXTOS_LOTE5, "assets": pecas}
    gravar(MANIFESTO, json_bytes(manifesto))
    print(f"manifesto: {len(pecas)} peças, {len(fontes)} fontes")


# ─────────────────────────── Capturas dos mapas e do logo ───────────────────────────

GRAFO = "src/AlphaKids.Domain/Worlds/IslandStageGraph.cs"
FONTE_JOGO = "src/AlphaKids.Game/Assets/Fonts/Lexend-{}.ttf"
TINTA = (43, 22, 8)
ARO_MADEIRA = (196, 147, 93)


def ler_grafo() -> tuple[dict, list]:
    """Fases (id, ordem, título, tipo, posição normalizada) e arestas com os pontos de controle do jogo."""
    texto = ler(GRAFO, MAX_JSON_BYTES).decode("utf-8-sig")
    nos: dict[int, list] = {}
    for ident, ilha, ordem, titulo, tipo, x, y in re.findall(
            r'new\("(\w+)",\s*(\d),\s*(\d+),\s*"([^"]*)",\s*"[^"]*",\s*StageNodeKind\.(\w+),\s*'
            r'V\(([\d.]+)f,\s*([\d.]+)f\)', texto):
        nos.setdefault(int(ilha), []).append({"id": ident, "ordem": ordem, "titulo": titulo, "tipo": tipo,
                                              "norm": np.array((float(x), float(y)))})
    arestas = [(de, para, np.array((float(a), float(b))), np.array((float(c), float(d))))
               for de, para, a, b, c, d in re.findall(
                   r'new\("(\w+)",\s*"(\w+)",\s*V\(([\d.]+)f,\s*([\d.]+)f\),\s*'
                   r'V\(([\d.]+)f,\s*([\d.]+)f\)', texto)]
    return nos, arestas


def trilha(nos: list, arestas: list, posicoes: list, tamanho: float) -> list:
    """As mesmas marcas da trilha que o jogo calcula (IslandMapArt.BuildTrail)."""
    mapa = np.array((1152.0, 444.0))
    indice = {n["id"]: i for i, n in enumerate(nos)}
    pontos = []
    for de, para, c1, c2 in arestas:
        if de not in indice or para not in indice:
            continue
        p0, p3 = posicoes[indice[de]], posicoes[indice[para]]
        n0, n3 = nos[indice[de]]["norm"], nos[indice[para]]["norm"]
        b1 = p0 + (p3 - p0) / 3 + (c1 - (n0 + (n3 - n0) / 3)) * mapa
        b2 = p0 + (p3 - p0) * 2 / 3 + (c2 - (n0 + (n3 - n0) * 2 / 3)) * mapa
        anterior, andado = p0, 12.0
        for i in range(1, 97):
            t = i / 96
            p = (1 - t) ** 3 * p0 + 3 * (1 - t) ** 2 * t * b1 + 3 * (1 - t) * t * t * b2 + t ** 3 * p3
            andado += float(np.linalg.norm(p - anterior))
            anterior = p
            if andado < 24.0:
                continue
            andado -= 24.0
            folga = tamanho * 0.5 + 6
            if np.linalg.norm(p - p0) > folga and np.linalg.norm(p - p3) > folga:
                pontos.append((p, para))
    return pontos


def colar(tela: Image.Image, sprite: np.ndarray, x: float, y: float, tinta: tuple = (255, 255, 255, 255)) -> None:
    s = sprite * (np.array(tinta, np.float32) / 255.0)
    peca = Image.fromarray(u8(s), "RGBA")
    tela.paste(peca, (int(round(x)), int(round(y))), peca)


def centrado(tela: Image.Image, mestra: np.ndarray, centro, largura: float, tinta: tuple = (255, 255, 255, 255)) -> None:
    h, w = mestra.shape[:2]
    s = redimensionar(mestra.astype(np.float32), max(1, round(largura)), max(1, round(largura * h / w)))
    colar(tela, s, centro[0] - s.shape[1] / 2, centro[1] - s.shape[0] / 2, tinta)


def letras(peso: str, tamanho: float) -> ImageFont.FreeTypeFont:
    """Lexend no tamanho do Raylib (altura da linha) em vez do corpo do PIL."""
    dados = ler(FONTE_JOGO.format(peso))
    subida, descida = ImageFont.truetype(io.BytesIO(dados), 1000).getmetrics()
    return ImageFont.truetype(io.BytesIO(dados), max(1, round(tamanho * 1000 / (subida + descida))))


def marca_no(d: ImageDraw.ImageDraw, texto: str, centro, tamanho: float) -> None:
    fnt = letras("SemiBold", tamanho)
    for dx, dy in ((-2, 0), (2, 0), (0, -2), (0, 2.5)):
        d.text((centro[0] + dx, centro[1] + dy), texto, font=fnt, fill=TINTA + (255,), anchor="mm")
    d.text((centro[0], centro[1]), texto, font=fnt, fill=(255, 255, 255, 255), anchor="mm")


def placa_do_no(titulo: str, pos, largura: float) -> tuple:
    largo = min(max(len(titulo) * 8.2 + 22, 112.0), 206.0)
    x, y = pos[0] - largo / 2, pos[1] + largura / 2 + 2
    return (x, y, x + largo, y + 26.0)


def ancora_do_anfitriao(anfitriao: np.ndarray, posicoes: list, tamanho: float) -> tuple:
    """A mesma escolha de IslandMapScene.ChoosePaintedHostAnchor."""
    h, w = anfitriao.shape[:2]
    largo = max(w * 124.0 / h, 96.0)

    def distancia(a: tuple, b: tuple) -> float:
        dx = max(0.0, max(a[0] - b[2], b[0] - a[2]))
        dy = max(0.0, max(a[1] - b[3], b[1] - a[3]))
        return math.hypot(dx, dy)

    melhor, folga_melhor = None, -1e9
    for c in ((140, 440), (1140, 440), (140, 250), (1140, 250), (140, 345), (1140, 345)):
        corpo = (c[0] - largo / 2, c[1] + 32 - 124, c[0] + largo / 2, c[1] + 32)
        folga = 1e9
        for p in posicoes:
            placa = (p[0] - 103, p[1] + tamanho / 2 + 2, p[0] + 103, p[1] + tamanho / 2 + 28)
            folga = min(folga, distancia(corpo, (p[0], p[1], p[0], p[1])) - tamanho / 2, distancia(corpo, placa))
        if folga > folga_melhor:
            melhor, folga_melhor = c, folga
    return melhor, folga_melhor


def captura_mapa(ilha: int) -> str:
    """Mapa pintado como o jogo desenha, com nós, placas e estrelas de teste; devolve as medidas conferidas."""
    contexto = f"island_map_isl0{ilha}"
    layout = ler_json(f"{ATLAS_REL}/{contexto}.layout.json")
    sprites = {i: m for i, (m, _) in mestras_do_job("island_map_ui").items()}
    sprites.update({i: m for i, (m, _) in mestras_do_job(contexto).items()})
    fundo = sprites[layout["layers"][0]["id"]].astype(np.float32)
    escala = max(TELA[0] / 1152, TELA[1] / 444)
    esticado = redimensionar(fundo, round(1152 * escala), round(444 * escala))[..., :3]
    ox, oy = (esticado.shape[1] - TELA[0]) // 2, (esticado.shape[0] - TELA[1]) // 2
    base = esticado[oy:oy + TELA[1], ox:ox + TELA[0]] * (np.array((128, 118, 136), np.float32) / 255.0)
    tela = Image.fromarray(u8(base), "RGB")
    colar(tela, redimensionar(fundo, 1152, 444), 64, 108)
    d = ImageDraw.Draw(tela, "RGBA")
    d.rounded_rectangle((61, 105, 61 + 1158, 105 + 450), radius=11, outline=TINTA + (255,), width=5)
    d.rounded_rectangle((62, 106, 62 + 1156, 106 + 448), radius=10, outline=ARO_MADEIRA + (255,), width=2)
    medidas = "sem nós"
    if "nodes" in layout:
        nos, arestas = ler_grafo()
        fases = nos[ilha]
        onde = {n["stage"]: np.array((n["x"], n["y"]), float) for n in layout["nodes"]}
        posicoes = [onde[f["id"]] for f in fases]
        tam = float(layout["node_size"])
        livres = [f["tipo"] != "Regular" or i <= 2 for i, f in enumerate(fases)]
        abertas = {f["id"] for f, livre in zip(fases, livres) if livre}
        for p, para in trilha(fases, arestas, posicoes, tam):
            acesa = para in abertas
            centrado(tela, sprites["map_dot"], p, 16 if acesa else 13, (255, 255, 255, 255) if acesa else (150, 140, 132, 170))
        for i, fase in enumerate(fases):
            pos, livre = posicoes[i], livres[i]
            chefe, bonus = fase["tipo"] == "BossGate", fase["tipo"] == "Bonus"
            estrelas = (3, 2)[i] if i < 2 else 0
            escolhido = i == 2
            largura = tam * (1.05 if escolhido else 1.0) * (1.14 if chefe else 1.0)
            if livre and (escolhido or bonus):
                cor = (255, 201, 60) if escolhido else (255, 140, 66)
                centrado(tela, sprites["map_halo"], pos, largura * 1.46, cor + (184,))
            if not livre:
                nome = "map_node_locked"
            elif chefe:
                proprio = f"map_isl0{ilha}_node_boss"
                nome = proprio if proprio in sprites else "map_node_boss"
            elif bonus:
                nome = "map_node_bonus"
            else:
                nome = "map_node_done" if estrelas else "map_node_available"
            centrado(tela, sprites[nome], pos, largura)
            d = ImageDraw.Draw(tela, "RGBA")
            if not livre:
                centrado(tela, sprites["map_lock"], (pos[0], pos[1] + largura * 0.04), largura * 0.44)
                d = ImageDraw.Draw(tela, "RGBA")
            elif fase["tipo"] == "Remediation":
                marca_no(d, "+", pos, 34)
            elif fase["tipo"] == "Regular":
                marca_no(d, fase["ordem"], pos, 30)
            if livre:
                for k in range(3):
                    centro = (pos[0] + (k - 1) * 24, pos[1] - largura / 2 - 8 - (6 if k == 1 else 0))
                    centrado(tela, sprites["map_star_full" if k < estrelas else "map_star_empty"], centro, 28 if k == 1 else 24)
                d = ImageDraw.Draw(tela, "RGBA")
            placa = placa_do_no(fase["titulo"], pos, largura)
            d.rounded_rectangle(placa, radius=6.5, fill=(255, 231, 167, 255) if escolhido else (255, 253, 247, 242),
                                outline=(255, 140, 66, 255) if escolhido else TINTA + (178,), width=2 if escolhido else 1)
            d.text(((placa[0] + placa[2]) / 2, (placa[1] + placa[3]) / 2), fase["titulo"],
                   font=letras("SemiBold" if escolhido or livre else "Regular", 13.5),
                   fill=(43, 43, 43, 255) if livre else (107, 107, 107, 255), anchor="mm")
        nome_host = f"map_isl0{ilha}_host"
        texto_host = ""
        if nome_host in sprites:
            h, w = sprites[nome_host].shape[:2]
            (ax, ay), folga = ancora_do_anfitriao(sprites[nome_host], posicoes, tam)
            alto = 124
            largo = max(1, round(w * alto / h))
            s = redimensionar(sprites[nome_host].astype(np.float32), largo, alto)
            colar(tela, s, ax - largo / 2, ay + 32 - alto)
            texto_host = f", anfitrião em ({ax},{ay}) folga {folga:.0f}"
        vao = min(float(np.linalg.norm(a - b)) - tam for i, a in enumerate(posicoes) for b in posicoes[i + 1:])
        placas = [placa_do_no(f["titulo"], p, tam * (1.14 if f["tipo"] == "BossGate" else 1.0))
                  for f, p in zip(fases, posicoes)]
        cruzam = sum(1 for i, a in enumerate(placas) for b in placas[i + 1:]
                     if a[0] < b[2] and b[0] < a[2] and a[1] < b[3] and b[1] < a[3])
        medidas = f"menor vão entre nós {vao:.0f} px, placas sobrepostas: {cruzam}{texto_host}"
    saida = io.BytesIO()
    tela.save(saida, "PNG", compress_level=9)
    gravar(f"{CAPTURAS_REL}/lote5_mapa_ilha{ilha}.png", saida.getvalue())
    return medidas


def captura_logo(cena: str, nome: str) -> None:
    img = Image.fromarray(u8(compor_cena(cena)), "RGB")
    layout = ler_json(f"{ATLAS_REL}/typo_logo.layout.json")["layers"][0]
    mestra, info = mestras_do_job("typo_logo")["typo_logo_alpha_kids"]
    s = redimensionar(mestra.astype(np.float32), info["width"], info["height"])
    colar(img, s, layout["x"], layout["y"])
    marcar_area(img, (260, 83, 1020, 273), (255, 235, 90), "caixa 760x190 (limite y=280)")
    saida = io.BytesIO()
    img.save(saida, "PNG", compress_level=9)
    gravar(f"{CAPTURAS_REL}/{nome}.png", saida.getvalue())


def etapa_capturas(contextos: list[str]) -> None:
    etapa_capturas_parallax(contextos)
    for ilha in range(1, 7):
        print(f"mapa da ilha {ilha}: {captura_mapa(ilha)}")
    captura_logo("splash_ilha4", "lote5_logo")
    captura_logo("splash_ilha3", "lote5_logo_noite")


# ─────────────────────────── Entrada ───────────────────────────

ETAPAS = ("parallax", "mapas", "ui", "logo", "manifesto", "capturas")


def main() -> None:
    parser = argparse.ArgumentParser(description="Lote 5: parallax, mapas, peças de mapa e logo.")
    parser.add_argument("--etapas", default=",".join(ETAPAS), help="lista separada por vírgula: " + ",".join(ETAPAS))
    parser.add_argument("--contextos", default="", help="limita o parallax a estes contextos")
    parser.add_argument("--ilhas", default="1,2,3,4,5,6", help="limita os mapas a estas ilhas")
    parser.add_argument("--capturas", action="store_true", help="só gera as capturas de conferência")
    args = parser.parse_args()
    etapas = [e for e in args.etapas.split(",") if e]
    if unknown := set(etapas) - set(ETAPAS):
        raise Lote5Error(f"etapas desconhecidas: {sorted(unknown)}")
    contextos = [c for c in args.contextos.split(",") if c] or list(FONTES_PARALLAX)
    if args.capturas:
        etapa_capturas(contextos)
        return
    if "parallax" in etapas:
        etapa_parallax(contextos)
    ilhas = [int(i) for i in args.ilhas.split(",") if i]
    if set(ilhas) - set(range(1, 7)):
        raise Lote5Error(f"ilhas desconhecidas: {ilhas}")
    if "mapas" in etapas:
        etapa_mapas(ilhas)
    if "ui" in etapas:
        etapa_ui()
    if "logo" in etapas:
        etapa_logo()
    if "manifesto" in etapas:
        etapa_manifesto()
    if "capturas" in etapas:
        etapa_capturas(contextos)


if __name__ == "__main__":
    main()
