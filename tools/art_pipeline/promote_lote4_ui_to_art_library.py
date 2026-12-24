#!/usr/bin/env python3
"""
Lote 4 — casca do app: promove o kit de interface para a biblioteca visual e prepara o atlas "ui_universal".

Entrada (somente leitura):
  assets/art/_inbox_raw/lote4_ui_krita_review/   peças sem texto e as margens 9-slice (o retoque do artista vale)
  docs/toons/…TELA DE PRÊMIO DO BAÚ.jpeg          de onde saem o baú, as moedas e a estrela

Saídas (determinísticas: mesmas entradas => mesmos bytes):
  assets/art/ui/<grupo>/<id>.png (+ .9slice.json)   masters na resolução da prancha
  art/export_ui_universal/<e>x/<id>@<e>x.png        exportações em 0,5x, 1x, 1,5x e 2x
  art/jobs/ui_universal.job.json                    job do AlphaKids.AtlasPacker
  art/manifest/lote4_ui_provenance.json             origem, SHA-256, tamanho lógico, margens e o que foi derivado
  src/AlphaKids.Game/Assets/Toon/atlas/ui_universal.9slice.json   margens lógicas (1x) por região, para o jogo
  art/relatorios/capturas_alpha2/lote4_*.png        conferência: contato, teste de esticar, baú e retoques

Uso (na raiz do repositório):
  python -B tools/art_pipeline/promote_lote4_ui_to_art_library.py
  dotnet tools/AlphaKids.AtlasPacker/bin/Release/net9.0/AlphaKids.AtlasPacker.dll pack
      --job art/jobs/ui_universal.job.json --exports art/export_ui_universal
      --out src/AlphaKids.Game/Assets/Toon/atlas --scales 0.5,1,1.5,2

Retoques derivados (feitos em memória; o kit não é regravado). Só entram quando o PNG do kit ainda é o que o extrator
gravou: peça retocada à mão segue como o artista deixou.
  ui_banner_ribbon_gold       miolo refeito sem as emendas retangulares, grão de papel e rebarbas claras do contorno
  ui_btn_rope_orange__idle    veio da madeira devolvido ao miolo, copiado das faixas sem texto do próprio botão
  ui_icon_scroll_quill        três rebarbas claras no contorno, no cruzamento da pena com o pergaminho

O que não existe na prancha do baú é derivado e fica marcado no manifesto ("derived"):
  ui_treasure_chest__closed     corpo do quadro 3 (sem luz) com a tampa do quadro 1 assentada sobre a borda
  ui_treasure_chest__open_glow  baú do quadro 2 com um halo dourado sintetizado atrás
  ui_treasure_rays              leque radial reconstruído a partir do perfil angular dos raios do quadro 2
Requer numpy, scipy, opencv-python e Pillow (os mesmos do extrator).
"""
from __future__ import annotations

import hashlib
import io
import json
import math
import re
import sys
from dataclasses import dataclass, field
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

from build_lala_rig import lanczos_resize, premultiply, scale_text, scaled_size, to_straight_u8
from extract_lote4_ui_shell import (SS, arco_fita, bleed, board_path, decontaminate, lum, mask_of, png_bytes,
                                    silhouette)

REPO_ROOT = Path(__file__).resolve().parents[2]
KIT_DIR = REPO_ROOT / "assets" / "art" / "_inbox_raw" / "lote4_ui_krita_review"
KIT_GUIDES = KIT_DIR / "00_GUIAS_E_PROJETOS_KRITA"
KIT_PIECE_FOLDERS = ("01_molduras_9slice_sem_texto", "02_botoes_e_icones")
KIT_RAW_FOLDER = "03_recortes_brutos_com_margem"
UI_DIR = REPO_ROOT / "assets" / "art" / "ui"
EXPORT_DIR = REPO_ROOT / "art" / "export_ui_universal"
JOB_PATH = REPO_ROOT / "art" / "jobs" / "ui_universal.job.json"
MANIFEST_PATH = REPO_ROOT / "art" / "manifest" / "lote4_ui_provenance.json"
ATLAS_DIR = REPO_ROOT / "src" / "AlphaKids.Game" / "Assets" / "Toon" / "atlas"
SLICES_PATH = ATLAS_DIR / "ui_universal.9slice.json"
PREVIEW_DIR = REPO_ROOT / "art" / "relatorios" / "capturas_alpha2"

CONTEXT = "ui_universal"
SCALES = (0.5, 1.0, 1.5, 2.0)
VIRTUAL_WIDTH = 1280
PIECE_NAME = re.compile(r"^ui_[a-z0-9_]{1,80}\.png$")

MAX_JSON_BYTES = 1 << 20
MAX_PNG_BYTES = 8 << 20
MAX_BOARD_BYTES = 32 << 20
MAX_PNG_SIDE = 4096
MAX_BOARD_SIDE = 8192

# Prancha do baú: os itens da cena principal seguem a mesma escala do resto do kit (prancha inteira = 1280). O baú sai
# dos quadros de animação, menores; o fator abaixo o iguala ao baú da cena principal (370 px de base contra 204).
REWARD_BOARD_WIDTH = 2720
REWARD_SCALE = VIRTUAL_WIDTH / REWARD_BOARD_WIDTH
CHEST_SCALE = (370 / 204) * REWARD_SCALE


class PromotionError(SystemExit):
    pass


# ───────────────────────────── Leitura protegida ─────────────────────────────

def relative(path: Path) -> str:
    return path.relative_to(REPO_ROOT).as_posix()


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def read_bounded(path: Path, root: Path, limit: int) -> bytes:
    """Lê um arquivo que precisa estar dentro de `root` (CWE-22) e não passar de `limit` bytes (CWE-400)."""
    resolved = path.resolve()
    if not resolved.is_relative_to(root.resolve()):
        raise PromotionError(f"caminho fora de {relative(root)}: {path.name}")
    if not resolved.is_file():
        raise PromotionError(f"arquivo ausente: {relative(path)}")
    with resolved.open("rb") as handle:
        data = handle.read(limit + 1)
    if len(data) > limit:
        raise PromotionError(f"{relative(path)} passa de {limit} bytes")
    return data


def read_json(path: Path, root: Path) -> dict:
    content = json.loads(read_bounded(path, root, MAX_JSON_BYTES).decode("utf-8"))
    if not isinstance(content, dict):
        raise PromotionError(f"{relative(path)}: esperado um objeto JSON")
    return content


def decode_image(data: bytes, label: str, max_side: int, mode: str) -> np.ndarray:
    with Image.open(io.BytesIO(data)) as image:    # o tamanho vem do cabeçalho, antes de decodificar
        if not (0 < image.width <= max_side and 0 < image.height <= max_side):
            raise PromotionError(f"{label}: {image.width}x{image.height} fora do limite de {max_side} px")
        return np.array(image.convert(mode), dtype=np.uint8)


# ───────────────────────────── Peça ─────────────────────────────

@dataclass
class Sprite:
    name: str
    folder: str                          # pasta dentro de assets/art/ui
    rgba: np.ndarray                     # master (uint8, alfa direto)
    factor: float                        # px lógicos por px do master
    source: dict
    cut: dict | None = None              # margens 9-slice em px do master
    pivot: tuple | None = None           # em px do master; None = centro
    derived: list = field(default_factory=list)
    reference: str = ""                  # o elemento das telas que a peça reproduz

    @property
    def region_id(self) -> str:
        """Id no atlas: o "__estado" do nome de arquivo vira "_estado" (o empacotador só aceita snake_case simples)."""
        return self.name.replace("__", "_")

    @property
    def logical(self) -> tuple[int, int]:
        height, width = self.rgba.shape[:2]
        return max(1, int(width * self.factor + 0.5)), max(1, int(height * self.factor + 0.5))

    @property
    def logical_pivot(self) -> tuple[float, float]:
        width, height = self.logical
        if self.pivot is None:
            return width / 2.0, height / 2.0
        mh, mw = self.rgba.shape[:2]
        return round(self.pivot[0] * width / mw * 8) / 8, round(self.pivot[1] * height / mh * 8) / 8

    def logical_cut(self) -> dict | None:
        """Margens em px lógicos, arredondadas para cima: o enfeite nunca cai no trecho que estica."""
        if self.cut is None:
            return None
        width, height = self.logical
        mh, mw = self.rgba.shape[:2]
        ratio = {"left": width / mw, "right": width / mw, "top": height / mh, "bottom": height / mh}
        out = {side: int(math.ceil(self.cut[side] * ratio[side] - 1e-9)) for side in ratio}
        for a, b, size in (("left", "right", width), ("top", "bottom", height)):
            while out[a] + out[b] >= size:
                out[a if out[a] >= out[b] else b] -= 1
        return out


def ui_folder(name: str, sliced: bool) -> str:
    if name.startswith(("ui_frame_", "ui_banner_ribbon_green", "ui_balloon_speech_body", "ui_pill_counter")):
        return "frames_9slice"
    if name.startswith("ui_btn_round_"):
        return "buttons_round"
    if name.startswith("ui_icon_"):
        return "hud_icons"
    return "buttons_9slice" if sliced else "panels_special"


REFERENCES = {
    "ui_balloon_speech_body_kit3": "Kit universal: corpo do balão de fala",
    "ui_balloon_speech_tail_kit3": "Kit universal: rabicho do balão (sobre a borda de baixo)",
    "ui_banner_ribbon_gold": "Prêmio do baú: fita 'SUBIU DE NÍVEL' acima do baú",
    "ui_banner_ribbon_green": "Configurações: faixa 'Proteção 60 FPS: ATIVA'",
    "ui_btn_chip_teal__active": "Configurações: cenário favorito escolhido (Praia)",
    "ui_btn_chip_wood__idle": "Configurações: demais cenários favoritos (Floresta, Arraial, Rio, Folclore)",
    "ui_btn_flat_blue__idle": "Educador Sistema: 'Verificar Atualização'",
    "ui_btn_flat_purple__idle": "Educador Sistema: 'Executar Teste Golden Frame'",
    "ui_btn_framed_blue__idle": "Educador Sistema: 'Reverificar'",
    "ui_btn_framed_orange__idle": "Educador Sistema: 'Abrir Pasta'",
    "ui_btn_option_teal__active": "Configurações: perfil gráfico escolhido (Automático)",
    "ui_btn_option_wood__idle": "Configurações: demais perfis gráficos (Baixo, Médio, Alto, Ultra)",
    "ui_btn_parchment_wood__idle": "Educador (todas as abas): 'Termos Legais'",
    "ui_btn_rope_green__idle": "Educador: 'Exportar HTML'; também o 'Gemma 3 Local: ATIVADO' da aba Sistema",
    "ui_btn_rope_green_wide__idle": "Configurações: 'Salvar e Voltar'",
    "ui_btn_rope_orange__idle": "Educador: 'Refazer Avaliação'",
    "ui_btn_round_green__idle": "Kit universal: botão redondo verde (sem ícone)",
    "ui_btn_round_rope__idle": "Configurações e Educador: botão redondo de corda (sem a seta)",
    "ui_btn_round_rope_back__idle": "Configurações e Educador: voltar (com a seta)",
    "ui_btn_round_speaker_blue__idle": "Prêmio do baú: alto-falante no canto do painel",
    "ui_btn_round_teal__idle": "Kit universal: botão redondo turquesa (sem ícone)",
    "ui_btn_round_wood__idle": "Kit universal: botão redondo de madeira (sem ícone)",
    "ui_btn_wood_blue__idle": "Prêmio do baú: 'Voltar ao Mapa'",
    "ui_btn_wood_green__idle": "Prêmio do baú: 'Jogar de Novo'",
    "ui_btn_wood_orange__idle": "Prêmio do baú: 'Ver Álbum'",
    "ui_frame_card_inset_blue": "Educador Resumo: cartão 'Síntese Inteligente'",
    "ui_frame_card_inset_cream": "Educador Sistema: cartões 'Versão instalada' e 'Armazenamento'; "
                                 "Resumo: recomendações",
    "ui_frame_card_inset_green": "Configurações: cartão 'Proteção automática de 60 FPS'",
    "ui_frame_card_inset_purple": "Educador Sistema: cartão 'Replay Determinístico'",
    "ui_frame_card_rope_blue": "Educador Sistema: pacote Gemma 3 270M (azul)",
    "ui_frame_card_rope_green": "Educador Sistema: pacote de voz neural (verde)",
    "ui_frame_card_rope_orange": "Educador Sistema: pacote Gemma 3 1B (laranja)",
    "ui_frame_card_sticker_ornate": "Prêmio do baú: cartão 'Nova Figurinha no Álbum'",
    "ui_frame_card_success_leaves": "Educador Resumo: 'Nenhum padrão crítico detectado'",
    "ui_frame_panel_parchment_reward": "Prêmio do baú: painel de recompensa",
    "ui_frame_panel_parchment_rope": "Configurações e Educador: os dois painéis grandes de cada aba",
    "ui_frame_plaque_rope_leaves": "Configurações: placa 'GPU / Perfil ativo'",
    "ui_frame_row_option__active": "Configurações: linha do perfil escolhido",
    "ui_frame_row_option__idle": "Configurações: linhas dos outros perfis",
    "ui_frame_stat_card_blue": "Educador Resumo: indicador 'Nível Atual'",
    "ui_frame_stat_card_purple": "Educador Resumo: indicador 'Avaliação Inicial'",
    "ui_frame_stat_card_teal": "Educador Resumo: indicador 'Sessões e Tempo'",
    "ui_frame_stat_card_green": "Educador Resumo: indicador 'Precisão Recente'",
    "ui_frame_tabbar_wood": "Educador: bandeja de madeira atrás das três abas",
    "ui_frame_topbar_parchment": "Configurações e Educador: faixa de pergaminho do topo",
    "ui_icon_arrow_back": "Educador/Configurações: seta de voltar avulsa",
    "ui_icon_arrow_left": "Kit universal: seta esquerda",
    "ui_icon_arrow_right": "Kit universal: seta direita",
    "ui_icon_arrow_up": "Kit universal: seta para cima",
    "ui_icon_blocks_stack": "Educador Resumo: blocos do 'Nível Atual'",
    "ui_icon_check_badge_green": "Educador Resumo: selo do cartão de sucesso",
    "ui_icon_check_light": "Educador Sistema: visto do botão 'ATIVADO'",
    "ui_icon_chip_blue": "Educador Sistema: chip do pacote 270M",
    "ui_icon_clock_hourglass": "Educador Resumo: relógio de 'Sessões e Tempo'",
    "ui_icon_download": "Educador: ícone de 'Exportar HTML'",
    "ui_icon_folder": "Educador Sistema: ícone de 'Abrir Pasta'",
    "ui_icon_music_note": "Kit universal: nota musical",
    "ui_icon_padlock_gold": "Prêmio do baú: cadeado da pílula 'Nova ilha aberta'",
    "ui_icon_pause": "Kit universal: pausa",
    "ui_icon_refresh": "Educador Sistema: ícone de 'Reverificar' e 'Verificar Atualização'",
    "ui_icon_scroll_quill": "Educador Resumo: pergaminho de 'Avaliação Inicial'",
    "ui_icon_speaker": "Kit universal: alto-falante",
    "ui_icon_speaker_green": "Educador Sistema: alto-falante do pacote de voz",
    "ui_icon_target_star": "Educador Resumo: alvo de 'Precisão Recente'",
    "ui_icon_warning": "Educador Sistema: alerta do pacote 1B",
    "ui_pill_counter_slot": "Kit universal: cápsula do contador",
    "ui_pill_reward_green": "Prêmio do baú: pílula '1 nova habilidade dominada'",
    "ui_pill_reward_orange": "Prêmio do baú: pílula '+3 estrelas'",
    "ui_pill_reward_teal": "Prêmio do baú: pílula 'Nova ilha aberta no mapa'",
    "ui_tab_blue_leaves__active": "Educador: aba selecionada (Resumo, Habilidades ou Sistema & IA)",
    "ui_tab_cream__idle": "Educador: abas não selecionadas",
    "ui_tab_teal_leaves__active": "Configurações: aba selecionada",
    "ui_tab_wood__idle": "Configurações: aba não selecionada",
    "ui_toggle_knob": "Configurações: pino do interruptor (animar sobre o trilho)",
    "ui_toggle_switch__active": "Configurações: interruptor ligado (peça inteira)",
    "ui_toggle_switch__idle": "Configurações: interruptor desligado (peça inteira)",
    "ui_toggle_track__active": "Configurações: trilho ligado, sem o pino",
    "ui_toggle_track__idle": "Configurações: trilho desligado, sem o pino",
    "ui_treasure_chest__closed": "Prêmio do baú: baú fechado, antes do tremor",
    "ui_treasure_chest__cracking": "Prêmio do baú, etapa 1: tampa entreaberta com luz na fresta",
    "ui_treasure_chest__open_glow": "Prêmio do baú, etapa 2: baú aberto com a luz",
    "ui_treasure_rays": "Prêmio do baú, etapa 2: raios dourados (atrás do baú, pode girar)",
    "ui_treasure_coins_pile": "Prêmio do baú, cena final: monte de moedas dentro do baú",
    "ui_treasure_coin_1": "Prêmio do baú: moeda solta sobre o pedestal",
    "ui_treasure_coin_2": "Prêmio do baú: segunda moeda solta",
    "ui_treasure_star": "Prêmio do baú: estrela que salta do baú",
}


# ───────────────────────────── Retoques derivados ─────────────────────────────

def seeded(name: str) -> np.random.Generator:
    return np.random.default_rng(int.from_bytes(hashlib.sha256(name.encode("utf-8")).digest()[:8], "little"))


def dehalo(rgba: np.ndarray, bright: float = 30.0) -> np.ndarray:
    """Pixel da borda bem mais claro que o traço vizinho é sobra do fundo: recebe a cor do traço."""
    alpha = rgba[:, :, 3]
    rgb = rgba[:, :, :3].astype(np.float32)
    light = lum(rgb)
    edge = (alpha > 0) & (ndimage.distance_transform_edt(alpha > 16) <= 1.8)
    dark = np.where(alpha > 160, light, 1e4)
    nearby = ndimage.minimum_filter(dark, 5)
    out = rgba.copy()
    height, width = alpha.shape
    for y, x in zip(*np.nonzero(edge & (light > nearby + bright) & (nearby < 150))):
        y0, x0 = max(y - 2, 0), max(x - 2, 0)
        window = dark[y0:min(y + 3, height), x0:min(x + 3, width)]
        wy, wx = np.unravel_index(int(np.argmin(window)), window.shape)
        out[y, x, :3] = rgba[y0 + wy, x0 + wx, :3]
    return out


def soften_edge(rgba: np.ndarray, sigma: float = 0.55) -> np.ndarray:
    """Tira o serrilhado: suaviza só o alfa da borda, sem engordar a peça."""
    alpha = rgba[:, :, 3].astype(np.float32)
    padded = np.pad(alpha, 3)
    smooth = cv2.GaussianBlur(padded, (0, 0), sigma)[3:-3, 3:-3]
    edge = (ndimage.maximum_filter(alpha, 3) - ndimage.minimum_filter(alpha, 3)) > 24
    out = rgba.copy()
    out[:, :, 3] = np.where(edge, np.clip(np.minimum(smooth, ndimage.maximum_filter(alpha, 3)) + 0.5, 0, 255),
                            alpha).astype(np.uint8)
    return out


def retouch_banner(rgba: np.ndarray, offset: list[int], raw: np.ndarray) -> np.ndarray:
    """Miolo da fita: um degradê único ajustado no sistema do arco substitui as faixas reconstruídas por partes."""
    height, width = rgba.shape[:2]
    ox, oy = offset
    ys, xs = np.mgrid[0:height, 0:width]
    board_x = ox + xs + 0.5
    v = (oy + ys + 0.5) - arco_fita(board_x)
    rgb = rgba[:, :, :3].astype(np.float64)
    # vão entre as estrelinhas (x da prancha) e entre os dois filetes (v abaixo do topo do arco)
    wx = np.clip((board_x - 737) / 22, 0, 1) * np.clip((1113 - board_x) / 22, 0, 1)
    wv = np.clip((v - 13) / 8, 0, 1) * np.clip((111 - v) / 8, 0, 1)
    weight = wx * wv * (rgba[:, :, 3] == 255)
    blue = rgb[:, :, 2]
    sample = (board_x > 726) & (board_x < 1124) & (v > 15) & (v < 109) & (rgba[:, :, 3] == 255)
    sample &= np.abs(blue - ndimage.median_filter(blue, 15)) < 22          # fora brilhos e riscos
    nx, nv = (board_x - 925) / 200, (v - 62) / 50
    columns = np.stack([nx ** i * nv ** j for i in range(5) for j in range(5) if i + j <= 5], axis=-1)
    matrix, values = columns[sample], rgb[sample]
    keep = np.ones(len(values), bool)
    for _ in range(4):
        coef = np.linalg.lstsq(matrix[keep], values[keep], rcond=None)[0]
        resid = (values - matrix @ coef) @ np.array([0.299, 0.587, 0.114])
        keep = np.abs(resid) < 2.0 * resid[keep].std() + 0.5
    painted = columns @ coef
    rng = seeded("ui_banner_ribbon_gold")
    fine = cv2.GaussianBlur(rng.standard_normal((height, width)).astype(np.float32), (0, 0), 0.8)
    broad = cv2.GaussianBlur(rng.standard_normal((height, width)).astype(np.float32), (0, 0), 6.0)
    painted += (fine / fine.std() * 1.5 + broad / broad.std() * 0.8)[:, :, None]
    out = rgba.copy()
    out[:, :, :3] = np.clip(np.round(rgb * (1 - weight[:, :, None]) + painted * weight[:, :, None]), 0, 255)
    return soften_edge(dehalo(out))


def retouch_orange(rgba: np.ndarray, offset: list[int], raw: np.ndarray) -> np.ndarray:
    """Veio horizontal: o detalhe das faixas sem texto (acima e abaixo das letras) é repetido no miolo liso."""
    height, width = rgba.shape[:2]
    mx, my = min(offset[0], 16), min(offset[1], 16)        # margem do recorte bruto em volta da peça
    crop = lum(raw[my:my + height, mx:mx + width].astype(np.float32))
    if crop.shape != (height, width):
        raise PromotionError("recorte bruto do botão laranja não bate com a peça")
    detail = np.clip(crop - ndimage.gaussian_filter1d(crop, 2.5, axis=0), -22, 22)
    detail = ndimage.uniform_filter1d(detail, 5, axis=1)
    top, bottom = (31, 44), (89, 100)                        # linhas do botão sem letras
    clean = [np.arange(*top), np.arange(*bottom)]
    out = rgba[:, :, :3].astype(np.float32)
    grain = np.zeros((height, width), np.float32)
    cursor, band = top[0], 0
    while cursor < bottom[1]:
        rows = clean[band % 2]
        shift = (band * 83) % 270
        for i, row in enumerate(rows[::-1] if band % 4 >= 2 else rows):
            if cursor + i >= height:
                break
            strip = detail[row, 66:336]
            strip = np.concatenate([strip, strip[::-1]])             # ida e volta: emenda sem degrau
            grain[cursor + i, 66:336] = strip[shift:shift + 270]
        cursor += len(rows)
        band += 1
    ys, xs = np.mgrid[0:height, 0:width]
    weight = (np.clip((xs - 62) / 30, 0, 1) * np.clip((340 - xs) / 30, 0, 1)
              * np.clip((ys - 30) / 5, 0, 1) * np.clip((100 - ys) / 5, 0, 1))
    out += (grain * weight * 0.85)[:, :, None] * np.array([1.0, 0.85, 0.7], np.float32)
    result = rgba.copy()
    result[:, :, :3] = np.clip(np.round(out), 0, 255)
    return result


def retouch_scroll(rgba: np.ndarray, offset: list[int], raw: np.ndarray) -> np.ndarray:
    """Três pontos em que o papel claro escapa do traço, onde a pena cruza o pergaminho (coordenadas da peça)."""
    alpha = rgba[:, :, 3]
    light = lum(rgba[:, :, :3].astype(np.float32))
    edge = (alpha > 0) & (ndimage.distance_transform_edt(alpha > 16) <= 1.8)
    ys, xs = np.mgrid[0:alpha.shape[0], 0:alpha.shape[1]]
    out = rgba.copy()
    for cx, cy, keep in ((62, 18, 0.1), (74, 27, 0.1), (63, 44, 1.0)):
        spot = edge & (light > 150) & (np.hypot(xs - cx, ys - cy) <= 3.0)
        for y, x in zip(*np.nonzero(spot)):
            window = np.where(alpha[y - 2:y + 3, x - 2:x + 3] > 160, light[y - 2:y + 3, x - 2:x + 3], 1e4)
            wy, wx = np.unravel_index(int(np.argmin(window)), window.shape)
            out[y, x, :3] = rgba[y - 2 + wy, x - 2 + wx, :3]
            out[y, x, 3] = int(alpha[y, x] * keep + 0.5)
    return out


RETOUCHES = {
    "ui_banner_ribbon_gold": (retouch_banner, "miolo refeito num degradê único, grão de papel e contorno sem rebarbas"),
    "ui_btn_rope_orange__idle": (retouch_orange, "veio da madeira copiado das faixas sem texto para o miolo"),
    "ui_icon_scroll_quill": (retouch_scroll, "três rebarbas claras no contorno, no cruzamento da pena com o pergaminho"),
}


# ───────────────────────────── Peças do kit ─────────────────────────────

def load_kit() -> list[Sprite]:
    index = read_json(KIT_GUIDES / "lote4_ui_pieces.json", KIT_DIR)
    generated = read_json(KIT_GUIDES / "lote4_hashes_gerados.json", KIT_DIR)
    boards = index["boards"]
    sprites = []
    for record in index["pieces"]:
        file_name, folder = str(record["file"]), str(record["folder"])
        if not PIECE_NAME.match(file_name) or folder not in KIT_PIECE_FOLDERS:
            raise PromotionError(f"entrada inválida no índice do kit: {folder}/{file_name}")
        name = file_name[:-4]
        path = KIT_DIR / folder / file_name
        data = read_bounded(path, KIT_DIR, MAX_PNG_BYTES)
        rgba = decode_image(data, file_name, MAX_PNG_SIDE, "RGBA")
        retouched_by_hand = generated.get(f"{folder}/{file_name}") != sha256(data)
        factor = VIRTUAL_WIDTH / float(boards[record["source_board"]]["width"])
        derived = []
        if name in RETOUCHES:
            if retouched_by_hand:
                print(f"{name}: retocada à mão no kit; segue como está (sem retoque derivado).")
            else:
                raw = decode_image(read_bounded(KIT_DIR / KIT_RAW_FOLDER / f"{name}__raw_crop.png", KIT_DIR,
                                                MAX_PNG_BYTES), name, MAX_PNG_SIDE, "RGB")
                touch, note = RETOUCHES[name]
                rgba = bleed(touch(rgba, record["offset"], raw))
                derived.append(note)
        cut = None
        sidecar = path.with_name(f"{name}.9slice.json")
        if sidecar.exists():
            meta = read_json(sidecar, KIT_DIR)
            cut = {side: int(meta[side]) for side in ("left", "top", "right", "bottom")}
            height, width = rgba.shape[:2]
            if min(cut.values()) < 0 or cut["left"] + cut["right"] >= width or cut["top"] + cut["bottom"] >= height:
                raise PromotionError(f"{name}: margens 9-slice inválidas {cut}")
        sprites.append(Sprite(
            name=name, folder=ui_folder(name, cut is not None), rgba=rgba, factor=factor, cut=cut, derived=derived,
            source={"path": relative(path), "sha256": sha256(data), "board": record["source_board"],
                    "retouched_by_hand": retouched_by_hand}))
    return sprites


# ───────────────────────────── Baú, raios, moedas e estrela ─────────────────────────────

def zoomed(x0: float, y0: float, factor: float, points) -> list[tuple[float, float]]:
    """Pontos traçados sobre uma ampliação da prancha -> pixels da prancha."""
    return [(x0 + px / factor, y0 + py / factor) for px, py in points]


def P(points) -> np.ndarray:
    return np.array(points, np.float64)


# Coordenadas "p1" = pixels da prancha no quadro 1 (chegada e tremor). Os outros quadros são levados a elas.
def _g1a(points):
    return zoomed(285, 1222, 12, points)


def _g1b(points):
    return zoomed(395, 1222, 12, points)


LID_TOP = (
    _g1a([(100, 705), (108, 695), (132, 697), (140, 600), (160, 520), (200, 430), (250, 360), (320, 300), (400, 262),
          (500, 240), (600, 228), (700, 233), (760, 243), (900, 232), (1150, 208), (1185, 180), (1250, 162),
          (1350, 148), (1440, 142)])
    + _g1b([(60, 143), (130, 145), (230, 175), (390, 162), (540, 142), (590, 108), (700, 95), (800, 95), (900, 128)])
    + [(474.0, 1235.0), (481.0, 1240.0), (487.0, 1246.4), (491.3, 1252.4), (495.3, 1260.0), (498.0, 1267.5),
       (499.5, 1273.5), (500.4, 1277.6), (502.4, 1279.8), (503.4, 1284.0), (503.6, 1294.0), (502.4, 1297.6)]
)
LID_BOTTOM = (
    _g1b([(1100, 935), (690, 992), (680, 1000), (672, 1030), (655, 1042), (520, 1060), (350, 1080), (300, 1078),
          (285, 1055), (200, 1065), (0, 1095)])
    + _g1a([(1150, 1120), (960, 1155), (930, 1152), (760, 1095), (500, 1020), (230, 955), (140, 940), (105, 912),
            (98, 870)])
)
CRACK_RIGHT_AND_BOTTOM = (
    _g1b([(1300, 1040), (1285, 1180), (1270, 1250), (1255, 1262)])
    + zoomed(395, 1322, 12, [(1258, 60), (1245, 240), (1232, 450), (1260, 460), (1268, 600), (1255, 742),
                             (1215, 762), (1010, 802), (985, 798), (975, 790), (700, 850), (300, 930), (0, 972)])
    + zoomed(285, 1322, 12, [(1440, 968), (1250, 1000), (1245, 1020), (1100, 1050), (970, 1083), (940, 1080),
                             (760, 980), (745, 950), (600, 890), (380, 792), (360, 803), (330, 795), (200, 735),
                             (175, 715), (165, 600), (160, 470), (180, 440), (180, 300), (170, 90)])
    + _g1a([(130, 1300), (122, 1050), (120, 990), (105, 912), (98, 870)])
)
# Corpo sem luz (quadro 3, coordenadas do próprio quadro); o topo fica escondido pela tampa.
BODY_P3 = (
    zoomed(1570, 1302, 12, [(100, 175), (500, 260), (920, 390)])
    + zoomed(1680, 1302, 12, [(500, 290), (1180, 185), (1205, 200), (1190, 420), (1165, 430), (1155, 600),
                              (1140, 810), (1172, 830), (1165, 1085), (1150, 1095), (940, 1132), (915, 1125),
                              (905, 1120), (600, 1180), (300, 1240), (0, 1295)])
    + zoomed(1570, 1302, 12, [(1440, 1295), (1185, 1330), (1180, 1345), (1050, 1385), (910, 1405), (890, 1400),
                              (720, 1310), (710, 1280), (600, 1230), (345, 1135), (330, 1160), (300, 1155),
                              (160, 1095), (140, 1070), (135, 830), (150, 810), (160, 800), (150, 600),
                              (135, 430), (115, 405), (100, 200)])
)
# Baú aberto com a luz (quadro 2, coordenadas do próprio quadro).
OPEN_P2 = (
    zoomed(920, 1190, 8, [(0, 500), (10, 420), (40, 370), (80, 320), (140, 270), (200, 238), (260, 224), (330, 217),
                          (400, 224), (430, 236), (690, 214), (720, 195), (760, 184), (840, 174), (920, 182),
                          (965, 200), (1150, 176), (1200, 160), (1260, 153), (1310, 157), (1380, 190), (1440, 238),
                          (1455, 265), (1447, 300)])
    + zoomed(1036, 1222, 12, [(760, 40), (700, 215), (640, 380), (560, 560), (480, 765), (445, 850), (465, 870),
                              (660, 918), (900, 990), (1150, 1060), (1245, 1090), (1255, 1100), (1250, 1300)])
    + zoomed(1036, 1322, 12, [(1255, 60), (1245, 130), (1215, 150), (1198, 380), (1195, 530), (1222, 540),
                              (1222, 600), (1215, 810), (1180, 825), (975, 862), (950, 855), (600, 920),
                              (300, 975), (0, 1030)])
    + zoomed(926, 1322, 12, [(1440, 1030), (1240, 1052), (1230, 1085), (1100, 1115), (945, 1140), (920, 1135),
                             (750, 1045), (745, 1010), (600, 955), (380, 860), (360, 885), (330, 875), (180, 800),
                             (165, 775), (165, 545), (180, 525), (195, 510), (185, 350), (170, 130), (135, 110),
                             (122, 30), (120, 0)])
    + zoomed(926, 1222, 12, [(135, 1310), (125, 1080), (140, 1060), (110, 1025), (40, 960), (0, 890)])
    + [(921.0, 1283.0), (920.0, 1268.0)]
)
P2_OFFSET = (639.4, 5.6)        # quadro 2 = p1 + deslocamento (medido nos quatro pés do baú)
P3_OFFSET = (1279.5, 8.5)
LID_DROP = 11.0                 # quanto a tampa do quadro 1 desce até assentar na borda
CANVAS_P1 = (250, 1180, 556, 1432)
PIVOT_P1 = (401.0, 1412.0)      # pé dianteiro, no eixo do baú: ponto de apoio comum aos três estados

COINS_PILE = (
    zoomed(785, 630, 10, [(60, 745), (62, 700), (75, 650), (110, 615), (180, 560), (270, 505), (360, 488),
                          (420, 505), (445, 548), (456, 500), (470, 460), (510, 420), (575, 378), (650, 355),
                          (730, 346), (768, 357), (772, 325), (800, 288), (860, 238), (950, 188), (1040, 166),
                          (1110, 170), (1170, 208), (1200, 258), (1222, 298), (1245, 308), (1300, 312),
                          (1380, 325), (1455, 300), (1462, 210), (1478, 152)])
    + zoomed(935, 630, 10, [(0, 132), (60, 100), (150, 90), (250, 100), (340, 130), (395, 175), (412, 225),
                            (440, 213), (510, 208), (590, 222), (690, 265), (770, 328), (812, 385), (815, 420),
                            (850, 400), (920, 395), (1000, 410), (1090, 458), (1160, 528), (1180, 548),
                            (1190, 515), (1260, 515), (1340, 553), (1400, 620), (1420, 668), (1405, 716),
                            (1300, 743), (1150, 763), (960, 786), (800, 808), (600, 831), (430, 857), (200, 889),
                            (0, 917)])
    + zoomed(785, 630, 10, [(1400, 982), (1150, 998), (960, 1012), (850, 1004), (750, 984), (700, 951),
                            (600, 914), (500, 881), (420, 851), (330, 824), (200, 799), (100, 771)])
)
COIN_1 = zoomed(1035, 830, 12, [(85, 420), (100, 380), (150, 335), (230, 305), (330, 290), (420, 292), (520, 310),
                                (600, 345), (655, 390), (678, 440), (680, 490), (665, 530), (620, 565), (540, 595),
                                (440, 610), (340, 605), (240, 585), (160, 555), (105, 520), (86, 480)])
COIN_2 = zoomed(1035, 830, 12, [(750, 215), (775, 170), (830, 130), (920, 103), (1020, 95), (1120, 105),
                                (1220, 135), (1290, 180), (1325, 230), (1328, 300), (1310, 340), (1260, 375),
                                (1180, 400), (1060, 412), (960, 405), (870, 385), (800, 350), (760, 310),
                                (748, 260)])
STAR = zoomed(882, 455, 9, [(520, 55), (545, 57), (565, 68), (585, 95), (705, 325), (960, 368), (990, 385),
                            (1000, 405), (995, 435), (975, 460), (805, 640), (845, 920), (842, 945), (825, 968),
                            (800, 970), (775, 962), (540, 845), (285, 970), (255, 970), (232, 955), (225, 925),
                            (255, 640), (80, 450), (65, 425), (68, 395), (85, 378), (110, 365), (360, 322),
                            (480, 95), (500, 70)])


def cut_layer(board: np.ndarray, polygon, snap: float) -> tuple[np.ndarray, tuple[int, int]]:
    """Recorta um polígono da prancha: camada pré-multiplicada (float) e a origem dela na prancha."""
    poly = P(polygon)
    x0, y0 = (int(v) - 12 for v in poly.min(axis=0))
    x1, y1 = (int(math.ceil(v)) + 12 for v in poly.max(axis=0))
    work = board[y0:y1, x0:x1].astype(np.float32)
    mask = mask_of(poly, (x0, y0), work.shape[:2], SS)
    alpha = silhouette(lum(work), mask, snap, None)
    rgb = decontaminate(work, alpha)
    rgba = np.dstack([rgb, alpha * 255.0]).astype(np.float32)
    rgba[:, :, :3] *= alpha[:, :, None]
    return rgba, (x0, y0)


def place(canvas: np.ndarray, layer: np.ndarray, x: float, y: float) -> None:
    """Compõe (source-over, pré-multiplicado) uma camada no canvas, com deslocamento de fração de pixel."""
    matrix = np.float32([[1, 0, x], [0, 1, y]])
    moved = cv2.warpAffine(layer, matrix, (canvas.shape[1], canvas.shape[0]), flags=cv2.INTER_CUBIC,
                           borderMode=cv2.BORDER_CONSTANT, borderValue=0)
    moved[:, :, 3] = np.clip(moved[:, :, 3], 0, 255)
    moved[:, :, :3] = np.clip(moved[:, :, :3], 0, moved[:, :, 3:4])
    canvas *= 1.0 - moved[:, :, 3:4] / 255.0
    canvas += moved


def flat_layer(alpha: np.ndarray, colour) -> np.ndarray:
    rgb = np.broadcast_to(np.array(colour, np.float32), alpha.shape + (3,))
    return np.dstack([rgb * alpha[:, :, None], alpha * 255.0]).astype(np.float32)


def seam_spikes(board: np.ndarray) -> np.ndarray:
    """As pontas de luz que passam dos lados do baú: o que é fino e mais claro que o fundo em volta."""
    x0, y0, x1, y1 = CANVAS_P1
    light = lum(board[y0:y1, x0:x1].astype(np.float32)).astype(np.float32)
    disk = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (13, 13))
    background = cv2.morphologyEx(light, cv2.MORPH_OPEN, disk)
    alpha = np.clip((light - background - 6) / np.maximum(246 - background, 25), 0, 1)
    regions = [P([(262, 1290), (304, 1297), (304, 1344), (262, 1346)]),
               P([(497, 1284), (534, 1284), (534, 1340), (497, 1342)])]
    window = cv2.GaussianBlur(mask_of(regions, (x0, y0), light.shape).astype(np.float32) / 255.0, (0, 0), 2.0)
    return flat_layer(np.clip(alpha * window * 1.15, 0, 1).astype(np.float32), (255, 240, 160))


def chest_states(board: np.ndarray) -> dict[str, np.ndarray]:
    x0, y0, x1, y1 = CANVAS_P1
    size = (y1 - y0, x1 - x0, 4)
    states = {}

    closed = np.zeros(size, np.float32)
    body, (bx, by) = cut_layer(board, BODY_P3, 1.2)
    place(closed, body, bx - P3_OFFSET[0] - x0, by - P3_OFFSET[1] - y0)
    lid, (lx, ly) = cut_layer(board, LID_TOP + LID_BOTTOM, 1.2)
    place(closed, lid, lx - x0, ly + LID_DROP - y0)
    # traço da junção: sem a luz, a borda de baixo da tampa precisa do mesmo contorno escuro do resto do baú
    seam = (P(LID_BOTTOM) + (-x0, LID_DROP - 0.4 - y0)) * SS
    line = np.zeros((size[0] * SS, size[1] * SS), np.uint8)
    cv2.polylines(line, [np.round(seam).astype(np.int32)], False, 255, 2 * SS, cv2.LINE_AA)
    stroke = cv2.resize(line, (size[1], size[0]), interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0
    place(closed, flat_layer(stroke * (closed[:, :, 3] / 255.0) * 0.82, (84, 42, 14)), 0, 0)
    states["closed"] = closed

    cracking = seam_spikes(board)
    whole, (wx, wy) = cut_layer(board, LID_TOP + CRACK_RIGHT_AND_BOTTOM, 1.2)
    place(cracking, whole, wx - x0, wy - y0)
    states["cracking"] = cracking

    opened = np.zeros(size, np.float32)
    layer, (ox, oy) = cut_layer(board, OPEN_P2, 1.2)
    chest = np.zeros(size, np.float32)
    place(chest, layer, ox - P2_OFFSET[0] - x0, oy - P2_OFFSET[1] - y0)
    rows = y0 + np.arange(size[0], dtype=np.float32)[:, None]
    upper = (chest[:, :, 3] / 255.0) * np.clip((1345 - rows) / 40, 0, 1)
    disk = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (15, 15))
    halo = np.clip(cv2.GaussianBlur(cv2.dilate(upper.astype(np.float32), disk), (0, 0), 8.0) * 0.85, 0, 1)
    opened += flat_layer(halo.astype(np.float32), (255, 220, 120))
    place(opened, chest, 0, 0)
    states["open_glow"] = opened
    return states


def rays_burst(board: np.ndarray) -> np.ndarray:
    """Leque radial limpo, com os ângulos e as larguras dos raios medidos em volta do baú aberto (quadro 2)."""
    light = lum(board.astype(np.float32)).astype(np.float32)
    cx, cy = 1038.0, 1322.0
    background = np.median(np.concatenate([light[:, 752:775], light[:, 1312:1330]], axis=1), axis=1)
    background = ndimage.uniform_filter1d(background, 9)
    angles = np.linspace(0, 180, 721)
    radii = np.arange(118, 180, 2, dtype=np.float64)
    profile = np.full(len(angles), np.nan)
    for i, angle in enumerate(angles):
        xs = cx + radii * math.cos(math.radians(angle))
        ys = cy - radii * math.sin(math.radians(angle))
        ok = (ys > 1128) & (xs > 750) & (xs < 1140) & (ys < 1340)
        if ok.sum() >= 6:
            values = ndimage.map_coordinates(light, [ys[ok], xs[ok]], order=1)
            profile[i] = np.median(values - ndimage.map_coordinates(background, [ys[ok]], order=1))
    # à direita o periquito e a borda do quadro tapam os raios: abaixo de 58 graus vale o lado oposto espelhado
    low = angles < 58
    profile[low] = profile[::-1][low]
    profile = np.nan_to_num(profile, nan=float(np.nanpercentile(profile, 25)))
    profile = ndimage.median_filter(profile, 9)
    base, top = np.percentile(profile, 22), np.percentile(profile, 93)
    profile = np.clip((profile - base) / max(top - base, 1.0), 0, 1)
    profile = ndimage.gaussian_filter1d(profile, 2.0)

    radius = 172
    size = 2 * radius + 8
    ys, xs = np.mgrid[0:size, 0:size].astype(np.float64)
    dx, dy = xs + 0.5 - size / 2, ys + 0.5 - size / 2
    r = np.hypot(dx, dy)
    theta = np.degrees(np.arctan2(np.abs(dy), dx))          # metade de baixo = espelho da de cima
    shape = np.interp(theta, angles, profile)

    def smooth(a, b, v):
        t = np.clip((v - a) / (b - a), 0, 1)
        return t * t * (3 - 2 * t)

    fade = 1 - smooth(0.38 * radius, radius, r)
    alpha = 0.78 * shape * fade * smooth(4, 34, r) + 0.85 * np.exp(-(r / 52.0) ** 2)
    alpha = np.clip(alpha + 0.16 * fade ** 2, 0, 1) * smooth(0, 6, radius - r)
    mix = np.clip(r / radius, 0, 1)[:, :, None]
    rgb = np.array([255, 250, 214], np.float64) * (1 - mix) + np.array([255, 218, 112], np.float64) * mix
    return np.dstack([rgb * alpha[:, :, None], alpha * 255.0]).astype(np.float32)


def crop_box(alpha: np.ndarray, pad: int) -> tuple[int, int, int, int]:
    ys, xs = np.nonzero(alpha > 1)
    return (max(int(xs.min()) - pad, 0), max(int(ys.min()) - pad, 0),
            min(int(xs.max()) + 1 + pad, alpha.shape[1]), min(int(ys.max()) + 1 + pad, alpha.shape[0]))


def master_from(premul: np.ndarray, box: tuple[int, int, int, int]) -> np.ndarray:
    x0, y0, x1, y1 = box
    return bleed(to_straight_u8(premul[y0:y1, x0:x1]))


def reward_sprites() -> list[Sprite]:
    path = board_path("premio_bau")
    data = read_bounded(path, REPO_ROOT / "docs" / "toons", MAX_BOARD_BYTES)
    board = decode_image(data, path.name, MAX_BOARD_SIDE, "RGB")
    if board.shape[:2] != (1530, REWARD_BOARD_WIDTH):
        raise PromotionError("a prancha do baú mudou de tamanho: os traçados precisam ser refeitos")
    source = {"path": relative(path), "sha256": sha256(data), "board": path.name, "c2pa": b"caBX" in data}
    sprites = []

    def add(name, premul, factor, box=None, pivot=None, derived=()):
        box = box or crop_box(premul[:, :, 3], 3)
        sprites.append(Sprite(name=name, folder="panels_special", rgba=master_from(premul, box), factor=factor,
                              source=source, pivot=pivot, derived=list(derived)))

    states = chest_states(board)
    union = np.max([layer[:, :, 3] for layer in states.values()], axis=0)
    box = crop_box(union, 3)            # o mesmo quadro para os três estados: trocam de lugar sem pular
    pivot = (PIVOT_P1[0] - CANVAS_P1[0] - box[0], PIVOT_P1[1] - CANVAS_P1[1] - box[1])
    notes = {
        "closed": ("estado que a prancha não desenha: corpo do quadro 3 + tampa do quadro 1 descida 11 px",),
        "cracking": ("quadro 1 sem as nuvens de poeira e os riscos de movimento; pontas de luz separadas pelo fundo",),
        "open_glow": ("quadro 2 sem confetes, notas e feixes de fora; halo dourado sintetizado atrás",),
    }
    for state, layer in states.items():
        add(f"ui_treasure_chest__{state}", layer, CHEST_SCALE, box=box, pivot=pivot, derived=notes[state])

    rays = rays_burst(board)
    add("ui_treasure_rays", rays, CHEST_SCALE, box=(0, 0, rays.shape[1], rays.shape[0]),
        derived=("leque radial sintetizado a partir do perfil angular dos raios do quadro 2",))

    for name, polygon in (("ui_treasure_coins_pile", COINS_PILE), ("ui_treasure_coin_1", COIN_1),
                          ("ui_treasure_coin_2", COIN_2), ("ui_treasure_star", STAR)):
        layer, _ = cut_layer(board, polygon, 1.5)
        add(name, layer, REWARD_SCALE)
    return sprites


# ───────────────────────────── Exportações ─────────────────────────────

def export_image(sprite: Sprite, scale: float) -> np.ndarray:
    width, height = sprite.logical
    target = (scaled_size(width, scale), scaled_size(height, scale))
    source_height, source_width = sprite.rgba.shape[:2]
    premul = premultiply(sprite.rgba)
    if target != (source_width, source_height):
        premul = lanczos_resize(premul, target)
        if target[0] > 1.15 * source_width:        # ampliado: devolve um pouco da nitidez do traço
            blurred = cv2.GaussianBlur(premul, (0, 0), 1.0)
            premul[:, :, :3] = np.clip(premul[:, :, :3] + 0.45 * (premul[:, :, :3] - blurred[:, :, :3]), 0,
                                       premul[:, :, 3:4])
    return to_straight_u8(premul)


# ───────────────────────────── Conferência visual ─────────────────────────────

def checker(width: int, height: int, a=(70, 74, 92), b=(88, 92, 112)) -> Image.Image:
    ys, xs = np.mgrid[0:height, 0:width]
    pick = ((xs // 12) + (ys // 12)) % 2
    return Image.fromarray(np.where(pick[:, :, None] == 0, np.array(a, np.uint8), np.array(b, np.uint8)), "RGB") \
        .convert("RGBA")


def nine_slice(image: Image.Image, cut: dict, scale: float, size: tuple[int, int]) -> Image.Image:
    """Mesmo desenho de NineSliceSprite.Draw: cantos no tamanho lógico (aqui ampliados por `scale`), miolo esticado."""
    src = {side: int(cut[side] * scale + 0.5) for side in cut}
    src["right"] = min(src["right"], max(image.width - src["left"] - 1, 0))
    src["bottom"] = min(src["bottom"], max(image.height - src["top"] - 1, 0))
    dst = {side: int(cut[side] * scale + 0.5) for side in cut}
    width = max(size[0], dst["left"] + dst["right"] + 4)
    height = max(size[1], dst["top"] + dst["bottom"] + 4)
    sx = (0, src["left"], image.width - src["right"], image.width)
    sy = (0, src["top"], image.height - src["bottom"], image.height)
    dx = (0, dst["left"], width - dst["right"], width)
    dy = (0, dst["top"], height - dst["bottom"], height)
    out = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    for row in range(3):
        for col in range(3):
            w, h = dx[col + 1] - dx[col], dy[row + 1] - dy[row]
            if w > 0 and h > 0 and sx[col + 1] > sx[col] and sy[row + 1] > sy[row]:
                part = image.crop((sx[col], sy[row], sx[col + 1], sy[row + 1]))
                out.paste(part.resize((w, h), Image.Resampling.BILINEAR), (dx[col], dy[row]))
    return out


def shelf(items: list[tuple[str, Image.Image]], width: int) -> Image.Image:
    """Prateleiras com o nome em cima de cada imagem."""
    x = y = row = 0
    placed = []
    for name, image in items:
        cell = max(image.width, len(name) * 6)
        if x + cell + 12 > width and x:
            x, y, row = 0, y + row + 24, 0
        placed.append((name, image, x + 6, y + 18))
        x += cell + 14
        row = max(row, image.height)
    sheet = checker(width, y + row + 30)
    brush = ImageDraw.Draw(sheet)
    for name, image, px, py in placed:
        sheet.alpha_composite(image, (px, py))
        brush.text((px, py - 14), name, fill=(255, 255, 255, 255))
    return sheet.convert("RGB")


def previews(sprites: list[Sprite], exports: dict) -> dict[Path, bytes]:
    out: dict[Path, bytes] = {}
    by_name = {s.name: s for s in sprites}

    def image(name, scale):
        return Image.fromarray(exports[name, scale], "RGBA")

    out[PREVIEW_DIR / "lote4_contato_1x.png"] = png_bytes(shelf([(s.name, image(s.name, 1.0)) for s in sprites], 1600))

    stretched = []
    for sprite in sprites:
        cut = sprite.logical_cut()
        if cut is None:
            continue
        width, height = sprite.logical
        very_wide = nine_slice(image(sprite.name, 2.0), cut, 2.0, (2 * int(width * 2.2), 2 * height))
        very_tall = nine_slice(image(sprite.name, 2.0), cut, 2.0,
                               (2 * max(int(width * 0.55), cut["left"] + cut["right"] + 24), 2 * int(height * 2.6)))
        for suffix, result in (("largo", very_wide), ("alto", very_tall)):
            result = result.resize((result.width // 2, result.height // 2), Image.Resampling.LANCZOS)
            stretched.append((f"{sprite.name} [{suffix}]", result))
    frames = [item for item in stretched if item[0].startswith(("ui_frame", "ui_banner", "ui_balloon"))]
    others = [item for item in stretched if item not in frames]
    out[PREVIEW_DIR / "lote4_estica_molduras.png"] = png_bytes(shelf(frames, 2000))
    out[PREVIEW_DIR / "lote4_estica_botoes.png"] = png_bytes(shelf(others, 1800))

    states = [f"ui_treasure_chest__{s}" for s in ("closed", "cracking", "open_glow")]
    pivot = by_name[states[0]].logical_pivot
    rays = image("ui_treasure_rays", 2.0)
    pile = image("ui_treasure_coins_pile", 2.0)
    cell_w, cell_h = 720, 640
    board = Image.new("RGBA", (cell_w * 4, cell_h * 2), (0, 0, 0, 255))
    for row, colour in enumerate(((54, 40, 74, 255), (236, 214, 170, 255))):
        for col in range(4):
            cell = Image.new("RGBA", (cell_w, cell_h), colour)
            anchor = (cell_w // 2, cell_h - 90)
            origin = (anchor[0] - int(pivot[0] * 2), anchor[1] - int(pivot[1] * 2))
            if col >= 2:
                cell.alpha_composite(rays, (anchor[0] - rays.width // 2,
                                            max(anchor[1] - 150 - rays.height // 2, 0)))
            cell.alpha_composite(image(states[min(col, 2)], 2.0), origin)
            if col == 3:   # cena final: monte de moedas sobre a boca do baú
                cell.alpha_composite(pile, (anchor[0] - pile.width // 2, anchor[1] - 2 * 73 - pile.height + 14))
                for index, (name, dx) in enumerate((("ui_treasure_coin_1", 120), ("ui_treasure_coin_2", 185))):
                    coin = image(name, 2.0)
                    cell.alpha_composite(coin, (anchor[0] + dx, anchor[1] - 20 - 18 * index))
                star = image("ui_treasure_star", 2.0)
                for dx, dy in ((-150, -370), (0, -430), (150, -370)):
                    cell.alpha_composite(star, (anchor[0] + dx - star.width // 2, anchor[1] + dy - star.height // 2))
            ImageDraw.Draw(cell).text((8, 8), ("closed", "cracking", "open_glow + raios", "cena final")[col],
                                      fill=(255, 255, 255, 255) if row == 0 else (60, 40, 20, 255))
            board.paste(cell, (col * cell_w, row * cell_h))
    out[PREVIEW_DIR / "lote4_bau_estados_2x.png"] = png_bytes(board.convert("RGB"))

    pairs = []
    for name in RETOUCHES:
        sprite = by_name[name]
        kit_data = read_bounded(REPO_ROOT / sprite.source["path"], KIT_DIR, MAX_PNG_BYTES)
        before = Image.fromarray(decode_image(kit_data, name, MAX_PNG_SIDE, "RGBA"), "RGBA")
        after = Image.fromarray(sprite.rgba, "RGBA")
        zoom = 2 if before.width > 300 else 8
        for label, picture in (("antes", before), ("depois", after)):
            pairs.append((f"{name} [{label}]", picture.resize((picture.width * zoom, picture.height * zoom),
                                                              Image.Resampling.BICUBIC)))
    out[PREVIEW_DIR / "lote4_retoques_antes_depois.png"] = png_bytes(shelf(pairs, 1500))
    return out


# ───────────────────────────── Principal ─────────────────────────────

def json_bytes(content: dict) -> bytes:
    return (json.dumps(content, ensure_ascii=False, indent=2) + "\n").encode("utf-8")


def protect_masters(outputs: dict[Path, bytes]) -> None:
    """Um master que já existe e não é o que a última promoção gravou é trabalho de alguém: nada é alterado."""
    previous = {}
    if MANIFEST_PATH.exists():
        content = read_json(MANIFEST_PATH, REPO_ROOT / "art")
        previous = {path: digest for region in content["regions"] for path, digest in region["masters"].items()}
    changed = []
    for path, data in outputs.items():
        if path.is_relative_to(UI_DIR) and path.exists():
            current = path.read_bytes()
            if current != data and sha256(current) != previous.get(relative(path)):
                changed.append(relative(path))
    if changed:
        raise PromotionError("Nada foi gravado. Mudaram na biblioteca desde a última promoção (guarde-os em outro "
                             "lugar):\n  " + "\n  ".join(changed))


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    cv2.setNumThreads(1)
    sprites = sorted(load_kit() + reward_sprites(), key=lambda s: s.name)
    names = [s.region_id for s in sprites]
    if len(names) != len(set(names)):
        raise PromotionError("há ids repetidos")

    outputs: dict[Path, bytes] = {}
    exports: dict[tuple[str, float], np.ndarray] = {}
    regions, drawings, slices = [], [], {}
    for sprite in sprites:
        master = UI_DIR / sprite.folder / f"{sprite.name}.png"
        outputs[master] = png_bytes(Image.fromarray(sprite.rgba, "RGBA"), optimize=True)
        masters = {relative(master): sha256(outputs[master])}
        width, height = sprite.logical
        cut = sprite.logical_cut()
        if cut is not None:
            sidecar = master.with_name(f"{sprite.name}.9slice.json")
            outputs[sidecar] = json_bytes({
                "schema_version": 1, **sprite.cut, "logical_width": width, "logical_height": height,
                **{f"logical_{side}": value for side, value in cut.items()}})
            masters[relative(sidecar)] = sha256(outputs[sidecar])
            slices[sprite.region_id] = cut
        for scale in SCALES:
            exports[sprite.name, scale] = export_image(sprite, scale)
            text = scale_text(scale)
            outputs[EXPORT_DIR / f"{text}x" / f"{sprite.region_id}@{text}x.png"] = png_bytes(
                Image.fromarray(exports[sprite.name, scale], "RGBA"))
        pivot_x, pivot_y = sprite.logical_pivot
        drawings.append({"id": sprite.region_id, "width": width, "height": height, "pivot_x": pivot_x,
                         "pivot_y": pivot_y, "sockets": [], "rects": []})
        regions.append({
            "id": sprite.region_id, "library_name": sprite.name, "logical_size": [width, height],
            "logical_pivot": [pivot_x, pivot_y],
            "slice": cut, "reference": REFERENCES.get(sprite.name, ""), "derived": sprite.derived,
            "masters": masters, "source": sprite.source,
        })

    missing = [r["id"] for r in regions if not r["reference"]]
    if missing:
        raise PromotionError("peças sem descrição de referência: " + ", ".join(missing))

    outputs[JOB_PATH] = json_bytes({"schema_version": 1, "context": CONTEXT, "variants": [], "drawings": drawings,
                                    "clips": []})
    outputs[MANIFEST_PATH] = json_bytes({
        "schema_version": 1, "lote": "lote4_ui_shell",
        "notes": "Telas próprias do projeto em docs/toons (fora do git). Tamanhos e margens em px lógicos da tela "
                 "virtual 1280x720; 'derived' lista o que não está assim na prancha.",
        "regions": regions})
    outputs[SLICES_PATH] = json_bytes({"schema_version": 1, "context": CONTEXT, "slices": slices})
    outputs.update(previews(sprites, exports))

    protect_masters(outputs)
    for stale in sorted(EXPORT_DIR.glob("*x/ui_*.png")):       # exportação de peça que saiu ou mudou de nome
        if stale not in outputs and stale.resolve().is_relative_to(EXPORT_DIR.resolve()):
            stale.unlink()
    for path, data in outputs.items():
        if not path.resolve().is_relative_to(REPO_ROOT):
            raise PromotionError(f"destino fora do repositório: {path}")
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)

    digest = hashlib.sha256()
    for path in sorted(outputs, key=relative):
        digest.update(relative(path).encode("utf-8") + b"\0" + hashlib.sha256(outputs[path]).digest())
    print(f"{len(sprites)} regiões ({len(slices)} com 9-slice), {len(outputs)} arquivos gravados.")
    print(f"SHA-256 do conjunto das saídas: {digest.hexdigest()}")
    print(f"Job: {relative(JOB_PATH)}   exportações: {relative(EXPORT_DIR)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
