#!/usr/bin/env python3
"""Lote 6: acervo dos 15 minijogos, VFX de atmosfera, bloco creme da Zona A e insígnias das ilhas.

Lê, sem alterar, as pranchas da caixa de entrada (assets/art/_inbox_raw/lote6_acervo_minijogos_vfx_rigs), recorta cada
peça com alfa limpo (sem halo claro), apaga o texto pintado dos alvos e gera:

    assets/art/minigames/mgNN/          todas as peças das 15 pranchas (catálogo) e as peças empacotadas
    assets/art/vfx/                     peças das quatro pranchas de VFX e as 20 partículas do atlas
    assets/art/ui/zona_a/               blocos creme (maiúsculas, minúsculas e acentos) e o bloco em branco
    assets/art/ui/medals/               letras brilhantes, medalhões com cadeado e as insígnias das ilhas
    art/export_<contexto>/2x/           exports @2x (mestra única; 1x lógico = metade dos pixels, sem reamostrar)
    art/jobs/<contexto>.job.json        jobs do empacotador
    art/manifest/lote6_catalog.json     índice para o programador (peças, pivôs, textos e composição sugerida)
    art/manifest/lote6_provenance.json  fontes e peças com sha256 e tamanho
    src/AlphaKids.Game/Assets/Toon/atlas/typo_zona_a.9slice.json

Uso (na raiz do repositório):
    python -B tools/art_pipeline/extract_and_promote_lote6_minigames_vfx.py
    python -B tools/art_pipeline/extract_and_promote_lote6_minigames_vfx.py --capturas   (depois de empacotar os atlas)

A geometria está em pixels das próprias pranchas; o script não carrega arte nenhuma.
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
import warnings
from dataclasses import dataclass, field
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi
from scipy import sparse
from scipy.sparse.linalg import splu

cv2.setNumThreads(1)
if hasattr(cv2, "ocl"):
    cv2.ocl.setUseOpenCL(False)

REPO_ROOT = Path(__file__).resolve().parents[2]
INBOX = "assets/art/_inbox_raw/lote6_acervo_minijogos_vfx_rigs"
ATLAS_REL = "src/AlphaKids.Game/Assets/Toon/atlas"
LOTE = "lote6"

BOARD_SIZE = (2688, 1512)
MAX_SOURCE_BYTES = 24 * 1024 * 1024
MAX_OUTPUT_BYTES = 32 * 1024 * 1024
Image.MAX_IMAGE_PIXELS = 16_000_000

LUMA = np.array([0.299, 0.587, 0.114])
CRUZ = np.array([[0, 1, 0], [1, 1, 1], [0, 1, 0]])
BLOCO8 = np.ones((3, 3))


class Lote6Error(RuntimeError):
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
        raise Lote6Error(f"caminho recusado: {rel}")
    atual = REPO_ROOT
    for parte in relativo.parts:
        atual = atual / parte
        if os.path.lexists(atual) and _e_link(atual):
            raise Lote6Error(f"link simbólico ou junção no caminho: {rel}")
    if not (REPO_ROOT / relativo).resolve().is_relative_to(REPO_ROOT):
        raise Lote6Error(f"caminho fora do repositório: {rel}")
    return REPO_ROOT / relativo


def ler(rel: str, limite: int) -> bytes:
    path = caminho(rel)
    if not path.is_file():
        raise Lote6Error(f"arquivo ausente: {rel}")
    with path.open("rb") as handle:
        dados = handle.read(limite + 1)
    if len(dados) > limite:
        raise Lote6Error(f"{rel} passa de {limite} bytes")
    return dados


def gravar(rel: str, dados: bytes) -> None:
    """Grava só quando o conteúdo muda (idempotente) e troca o arquivo de uma vez."""
    if len(dados) > MAX_OUTPUT_BYTES:
        raise Lote6Error(f"{rel}: saída maior que o teto")
    path = caminho(rel)
    if path.is_file() and path.stat().st_size == len(dados) and path.read_bytes() == dados:
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    temporario = caminho(rel + ".tmp")
    temporario.write_bytes(dados)
    os.replace(temporario, path)


def sha256(dados: bytes) -> str:
    return hashlib.sha256(dados).hexdigest()


def png_bytes(rgba: np.ndarray) -> bytes:
    buffer = io.BytesIO()
    Image.fromarray(rgba, "RGBA").save(buffer, "PNG", optimize=False, compress_level=9)
    return buffer.getvalue()


def json_bytes(obj: object) -> bytes:
    return (json.dumps(obj, ensure_ascii=False, indent=2) + "\n").encode("utf-8")


# ─────────────────────────── Fontes ───────────────────────────

FONTES = {
    'mg01': ('03_minijogos_15_kits/mg01_baloes_da_lala_SoundToLetter__43150395fb5a73c6.png',
            'd5fa965dfa7b48b23b0fe0c57c8858cc477249d243b61d6252a3fca92d611123'),
    'mg02': ('03_minijogos_15_kits/mg02_pomar_do_cajueiro_SyllableHunt__f9033a71316dd59d.jpeg',
            '15e54211c2f3ce83bf79949430198a8986427ec9920651340c8f6d0c00618a30'),
    'mg03': ('03_minijogos_15_kits/mg03_trem_das_silabas_WordBuild__b0aebc50b6f01e22.jpeg',
            '61cbb66571fef0cca11b4d202695711b8ba20bf7794dbd151dcdead3e17ceb15'),
    'mg04': ('03_minijogos_15_kits/mg04_sapo_da_lagoa_RhymeMatch_InitialSound__917ba6b397846432.jpeg',
            'efcb17b5290edd8afa0400cd8e946977d1c7c9de4fdff3b829020905a5cc1b65'),
    'mg05': ('03_minijogos_15_kits/mg05_tambor_do_boi_bumba_SyllableCount__20d2ec4ab763e015.jpeg',
            'a792320e8435dfc9542124665540908f769469106a8dc33a415f108c7baba694'),
    'mg06': ('03_minijogos_15_kits/mg06_lagoa_espelhada_MirrorLetters__b23339ac139fe307.jpeg',
            'cd436af0b619ad8fd6905a7b87b2c2a0cd0e8c89cdc2665ad642a1f216c7946d'),
    'mg07': ('03_minijogos_15_kits/mg07_pescaria_junina_MinimalPairs_ListeningChoice__9fcb1fe893bda7d0.jpeg',
            '0aa0b1ace39b1a9680ebf6d066d0e3c5f458c119d65b24b4b4eb92d120f190a0'),
    'mg08': ('03_minijogos_15_kits/mg08_livro_magico_WordRead_ReadingComprehension__64d0d7864c133151.jpeg',
            '99e7990340f2d3af36329f1f0e61ca46dc58b70fb985a24cddc9cf693f53786b'),
    'mg09': ('03_minijogos_15_kits/mg09_areia_magica_LetterTrace__97b6cd0d1c60fc6e.jpeg',
            '0a226b487aa853c7f92dc56597c58c61dbf18f64337c7bb70392f346ccc949c8'),
    'mg10': ('03_minijogos_15_kits/mg10_fabrica_de_sons_capivara_SoundBlend__351b5c46c45e6d50.jpeg',
            'd8861844079ce2cf4c117402d5643941e378fb5d86301653da7fc8728f55875b'),
    'mg11': ('03_minijogos_15_kits/mg11_ponte_das_silabas_BridgeComplete__7b0b1ddacb306f25.jpeg',
            '2946d1d6e9c6ee38e5c9e70f94c357999e845b98d5d992a43d2100f452ad8508'),
    'mg12': ('03_minijogos_15_kits/mg12_memoria_da_floresta_MemoryPairs__037f10cc615d6517.jpeg',
            '5aaa0b2e39fd5105b02fb4a5ac9b9a7f0c7c7065ab53a4596289597333b6a310'),
    'mg13': ('03_minijogos_15_kits/mg13_adivinha_do_saci_RiddleRead__969016b4793c8c9b.jpeg',
            'b2eeaf6effc827d1b65a2f9edf2baac29a33ffe6b39c26c8b6fcf066606a0cfc'),
    'mg14': ('03_minijogos_15_kits/mg14_trem_das_frases_SentenceOrder__629330af5de51a24.jpeg',
            '1f79c87bd103179542c82b0690190b0ff8bd3f1558822bfccb64edafa28437ee'),
    'mg15': ('03_minijogos_15_kits/mg15_escada_magica_WordLadder__8769da0dbbb17613.jpeg',
            '39e730a3f9dc9a0dddc3c40a7fa6cab76e3ff4ae9a6017f67c8e7f7251c66efa'),
    'vfx_agua': ('04_vfx_shaders_atmosfera/vfx_agua_causticas_ondas_splashes__5d1fb4838b013bf9.jpeg',
                '95a3f1cc95113a66c3e44c45177384b36c8732f9ad103e0ba7ec44d331f45e15'),
    'vfx_ceu': ('04_vfx_shaders_atmosfera/vfx_ceu_astros_nuvens_neblina_arcoiris__eb183d96bbe8d203.jpeg',
               '3213cf9b2a0ad9d38dda2af044b313f6f63d9fa531050681272d40416fcd5716'),
    'vfx_luz': ('04_vfx_shaders_atmosfera/vfx_luz_godrays_halos_vagalumes__a70ddada8c5c64aa.jpeg',
               'a2c842f620cc628986524a9c10dc40124782042c73ebb00a49b824bf09c583f9'),
    'vfx_overlays': ('04_vfx_shaders_atmosfera/vfx_overlays_vinhetas_pergaminho_sombras_folhas__9405445717ea5ae3.jpeg',
                    '0e54172f0959acf8d4fd0ed6ed8cfc9e9df20694e400b552b5f7fdb2afaf9844'),
    'typo': ('05_tipografia_alfabetos_medalhoes/typo_zona_a_blocos_creme_maiusculas_minusculas_acentos__be691eefa5533565.jpeg',
            '866a4d4fd3ae3e0ab9da28e0658cdc31eed7fd91d92931730affd2baffecf983'),
    'medals': ('05_tipografia_alfabetos_medalhoes/typo_alfabeto_brilhante_recompensa_medalhoes_cadeado__b4cdce911641e957.jpeg',
              '2e5a81f791bb54721a9c4c22af3f4f0c7bbbf60fb14de5fbdef8b407df4e02a7'),
}

# Retângulos (x, y, largura, altura, tipo de borda) em pixels da prancha; h = borda dura, s = brilho, o = opaca
TABELA = {
    'mg01': {
        'host_lala_fly': (80, 61, 340, 320, 'h'), 'pose_lala_pull_cord': (447, 90, 449, 304, 'h'),
        'pose_lala_lasso_throw': (934, 79, 567, 308, 'h'), 'pose_lala_celebrate': (1537, 42, 352, 336, 'h'),
        'pose_lala_surprised': (1949, 88, 295, 303, 'h'), 'pose_lala_fan_perch': (2263, 48, 324, 349, 'h'),
        'balloon_a': (99, 411, 211, 341, 'h'), 'balloon_e': (385, 414, 209, 337, 'h'),
        'balloon_i': (672, 418, 201, 334, 'h'), 'balloon_o': (959, 420, 199, 332, 'h'),
        'balloon_u': (1245, 423, 199, 328, 'h'), 'balloon_b': (1530, 418, 204, 333, 'h'),
        'balloon_m': (1814, 415, 198, 335, 'h'), 'balloon_p': (2099, 419, 199, 333, 'h'),
        'balloon_l': (2377, 413, 210, 338, 'h'), 'prop_slingshot_posts': (85, 772, 409, 233, 'h'),
        'prop_rope_straight': (536, 787, 411, 57, 'h'), 'prop_rope_double': (537, 852, 410, 55, 'h'),
        'prop_rope_wavy': (540, 915, 402, 64, 'h'), 'prop_rope_coil': (965, 804, 217, 180, 'h'),
        'prop_rope_knot_loop': (1225, 782, 157, 199, 'h'), 'prop_rope_ring_anchor': (1376, 779, 159, 202, 'h'),
        'prop_stake_metal': (1570, 787, 148, 188, 'h'), 'prop_stake_wood': (1709, 793, 168, 180, 'h'),
        'prop_carabiner': (1915, 775, 199, 210, 'h'), 'prop_sandbag': (2153, 788, 147, 204, 'h'),
        'glow_aim_rings': (2353, 779, 253, 210, 's'), 'prop_balloon_basket': (120, 1036, 365, 238, 'h'),
        'prop_sign_hanging': (531, 1008, 297, 257, 'h'), 'prop_seashells': (866, 1076, 309, 191, 'h'),
        'scenery_sandcastle': (1196, 1021, 263, 231, 'h'), 'scenery_dock': (1490, 1018, 480, 256, 'h'),
        'vfx_sparkle_glow': (1545, 1276, 300, 234, 's'), 'prop_net_hoop': (2006, 1021, 316, 249, 'h'),
        'prop_crab': (2365, 1089, 231, 181, 'h'), 'vfx_balloon_pop': (87, 1294, 303, 195, 'h'),
        'vfx_wind_swirl': (354, 1315, 239, 146, 's'), 'vfx_impact_streak': (680, 1302, 386, 173, 's'),
        'vfx_balloon_scraps': (1169, 1306, 305, 170, 'h'), 'vfx_sand_puff': (1903, 1311, 314, 163, 's'),
        'vfx_water_splash': (2306, 1311, 289, 162, 'h'),
    },
    'mg02': {
        'pose_frog_stump': (98, 71, 296, 345, 'h'), 'host_lala_cheer': (449, 101, 345, 315, 'h'),
        'prop_branch_cashew_small': (700, 51, 192, 161, 'h'), 'pose_lala_pull_branch': (899, 67, 428, 348, 'h'),
        'pose_lala_frog_celebrate': (1377, 75, 503, 334, 'h'), 'pose_lala_surprised_drop': (1928, 108, 315, 304, 'h'),
        'pose_lala_fruit_basket': (2297, 76, 308, 337, 'h'), 'fruit_cashew_red': (98, 481, 269, 316, 'h'),
        'fruit_cashew_bicolor': (421, 482, 264, 318, 'h'), 'fruit_cashew_orange': (752, 483, 225, 315, 'h'),
        'fruit_mango': (1032, 481, 279, 302, 'h'), 'fruit_guava': (1363, 491, 279, 287, 'h'),
        'fruit_coconut': (1702, 482, 268, 301, 'h'), 'fruit_papaya': (2027, 480, 254, 310, 'h'),
        'fruit_cashew_yellow': (2330, 483, 266, 316, 'h'), 'prop_cashew_crates': (83, 871, 421, 321, 'h'),
        'prop_cashew_basket': (552, 887, 291, 293, 'h'), 'prop_sign_hanging': (905, 852, 318, 300, 'h'),
        'prop_forked_pole': (1257, 856, 258, 356, 'h'), 'prop_ladder': (1492, 854, 276, 374, 'h'),
        'scenery_branch_flowering': (1799, 855, 392, 352, 'h'), 'prop_wheelbarrow': (2229, 896, 388, 285, 'h'),
        'vfx_branch_shake': (107, 1253, 454, 221, 'h'), 'vfx_leaves_twig_fall': (673, 1279, 386, 186, 'h'),
        'vfx_juice_splash': (1159, 1271, 326, 201, 'h'), 'vfx_sparkles': (1596, 1272, 193, 189, 's'),
        'vfx_dust_puff': (1899, 1292, 323, 179, 'h'), 'vfx_cream_splash': (2310, 1266, 283, 195, 'h'),
    },
    'mg03': {
        'prop_locomotive': (75, 116, 535, 358, 'h'), 'prop_tender': (606, 205, 243, 269, 'h'),
        'wagon_1': (905, 240, 300, 234, 'h'), 'wagon_2': (1270, 240, 298, 234, 'h'),
        'wagon_3': (1633, 240, 299, 234, 'h'), 'wagon_4': (1995, 240, 300, 234, 'h'),
        'prop_hook_a': (2383, 123, 89, 55, 'h'), 'prop_hook_b': (2499, 123, 86, 55, 'h'),
        'prop_chain': (2384, 218, 202, 43, 'h'), 'prop_spring_coupling': (2383, 301, 203, 52, 'h'),
        'prop_wheel_a': (2383, 387, 86, 86, 'h'), 'prop_wheel_b': (2500, 387, 86, 87, 'h'),
        'tile_ma': (103, 579, 227, 228, 'h'), 'tile_ca_highlight': (364, 559, 268, 269, 's'),
        'tile_co_selected': (665, 579, 228, 228, 'h'), 'tile_pa_correct': (949, 565, 240, 242, 'h'),
        'tile_la': (1231, 580, 227, 227, 'h'), 'tile_ba': (1512, 580, 227, 227, 'h'),
        'tile_na': (1795, 580, 227, 227, 'h'), 'tile_te': (2077, 580, 226, 227, 'h'),
        'tile_blank_slot': (2358, 580, 227, 227, 'h'), 'scenery_track_straight': (102, 947, 438, 187, 'h'),
        'scenery_track_curve': (590, 905, 330, 263, 'h'), 'scenery_bunting_a': (972, 914, 425, 123, 'h'),
        'scenery_bunting_b': (970, 1049, 429, 122, 'h'), 'prop_signal_post': (1458, 898, 136, 277, 'h'),
        'prop_bell_post': (1671, 901, 169, 276, 'h'), 'scenery_lanterns': (1883, 909, 259, 267, 'h'),
        'scenery_campfire': (2184, 902, 191, 273, 'h'), 'prop_lever': (2430, 976, 153, 176, 'h'),
        'vfx_chimney_smoke': (101, 1245, 176, 190, 'h'), 'vfx_smoke_puff_small': (253, 1256, 169, 173, 'h'),
        'vfx_smoke_puff_big': (438, 1241, 217, 190, 'h'), 'vfx_steam_ring': (689, 1268, 179, 155, 'h'),
        'vfx_whistle_waves': (884, 1255, 119, 182, 'h'), 'vfx_brake_sparks': (1058, 1262, 337, 170, 's'),
        'vfx_coupling_clank': (1455, 1254, 340, 177, 'h'), 'vfx_sparkle_star': (1861, 1259, 148, 171, 'h'),
        'vfx_confetti_burst': (2059, 1247, 206, 198, 'h'), 'vfx_wind_swirl': (2310, 1279, 275, 135, 'h'),
    },
    'mg04': {
        'host_frog_lilypad': (75, 101, 371, 344, 'h'), 'pose_frog_crouch': (526, 155, 359, 287, 'h'),
        'pose_frog_jump': (896, 81, 465, 361, 'h'), 'pose_frog_land_splash': (1395, 76, 411, 393, 'h'),
        'pose_frog_sing': (1857, 105, 376, 354, 'h'), 'pose_frog_sad': (2274, 123, 342, 333, 'h'),
        'lilypad_word_sapo': (75, 528, 289, 245, 'h'), 'lilypad_word_pato': (393, 528, 289, 245, 'h'),
        'lilypad_word_gato': (710, 528, 289, 245, 'h'), 'lilypad_word_rato': (1027, 528, 288, 245, 'h'),
        'sign_syllable_sa': (1347, 548, 223, 235, 'h'), 'sign_syllable_pa': (1590, 547, 221, 236, 'h'),
        'sign_syllable_ga': (1832, 547, 222, 236, 'h'), 'sign_syllable_ra': (2074, 548, 223, 235, 'h'),
        'lilypad_blank': (2327, 615, 287, 158, 'h'), 'scenery_water_lilies': (66, 920, 412, 285, 'h'),
        'scenery_cattails': (515, 843, 396, 357, 'h'), 'prop_sign_hanging': (921, 859, 254, 339, 'h'),
        'scenery_log': (1201, 937, 406, 230, 'h'), 'scenery_rope_posts': (1629, 891, 314, 299, 'h'),
        'prop_basket_floating': (1986, 916, 259, 254, 'h'), 'prop_fish': (2274, 970, 173, 107, 'h'),
        'prop_dragonfly': (2456, 897, 163, 138, 'h'), 'prop_tadpole': (2372, 1068, 192, 84, 'h'),
        'vfx_ripple_small': (91, 1333, 205, 78, 's'), 'vfx_ripple_medium': (344, 1322, 251, 108, 's'),
        'vfx_ripple_large': (636, 1313, 298, 125, 's'), 'vfx_splash_crown_a': (972, 1250, 319, 196, 'h'),
        'vfx_splash_crown_b': (1341, 1267, 281, 180, 'h'), 'vfx_song_ripples': (1659, 1263, 317, 176, 's'),
        'vfx_sparkles': (2041, 1254, 194, 190, 's'), 'vfx_dust_puff': (2308, 1249, 305, 182, 'h'),
    },
    'mg05': {
        'host_boi_stand': (67, 85, 437, 382, 'h'), 'pose_boi_bow': (479, 171, 456, 291, 'h'),
        'pose_boi_jump': (964, 63, 340, 400, 'h'), 'pose_lala_maracas': (1340, 98, 399, 367, 'h'),
        'pose_lala_drumsticks': (1769, 122, 326, 340, 'h'), 'pose_lala_celebrate': (2141, 133, 258, 328, 'h'),
        'pose_boi_celebrate': (2359, 85, 257, 379, 'h'), 'drum_big': (71, 528, 318, 290, 'h'),
        'drum_tilted': (427, 569, 260, 211, 'h'), 'drum_num_1': (725, 570, 198, 203, 'h'),
        'drum_num_2': (945, 569, 201, 204, 'h'), 'drum_num_3': (1170, 569, 198, 204, 'h'),
        'drum_num_4': (1392, 569, 199, 204, 'h'), 'drum_num_5': (1615, 570, 198, 202, 'h'),
        'drum_syllable_boi': (1861, 523, 160, 164, 'h'), 'drum_syllable_bum': (2027, 523, 167, 163, 'h'),
        'drum_syllable_ba': (2201, 522, 160, 165, 'h'), 'drum_syllable_ca': (1941, 669, 167, 164, 'h'),
        'drum_syllable_ju': (2113, 669, 168, 164, 'h'), 'prop_drumsticks': (2371, 544, 231, 259, 'h'),
        'scenery_arch_festive': (82, 881, 413, 340, 'h'), 'scenery_banner_poles': (537, 859, 341, 360, 'h'),
        'prop_sign_hanging': (927, 885, 284, 275, 'h'), 'prop_instrument_rack': (1273, 896, 325, 327, 'h'),
        'scenery_festive_cart': (1659, 895, 363, 319, 'h'), 'prop_maracas': (2032, 917, 211, 238, 'h'),
        'prop_agogo_bells': (2164, 1033, 146, 176, 'h'), 'prop_boi_banner': (2356, 861, 255, 366, 'h'),
        'vfx_sound_arcs': (90, 1316, 137, 98, 's'), 'vfx_sound_ring_small': (256, 1299, 157, 132, 's'),
        'vfx_sound_ring_large': (448, 1278, 164, 174, 's'), 'vfx_drum_hit': (677, 1261, 199, 192, 'h'),
        'vfx_drum_hit_notes': (928, 1270, 222, 181, 'h'), 'vfx_note_gold': (1216, 1296, 74, 91, 'h'),
        'vfx_note_purple': (1283, 1351, 80, 95, 'h'), 'vfx_note_orange': (1369, 1275, 63, 91, 'h'),
        'vfx_treble_clef': (1419, 1290, 67, 154, 'h'), 'vfx_confetti_streamers': (1551, 1275, 201, 163, 'h'),
        'vfx_confetti_burst': (1798, 1273, 185, 181, 'h'), 'vfx_sparkle_star': (2049, 1273, 159, 169, 'h'),
        'vfx_dance_swoosh': (2270, 1284, 325, 155, 'h'),
    },
    'mg06': {
        'host_lala_reflection_peek': (77, 57, 459, 393, 'h'), 'host_lala_magnifier': (565, 98, 483, 352, 'h'),
        'host_lala_open_wings': (1068, 89, 412, 318, 'h'), 'host_lala_cheer': (1539, 50, 337, 325, 'h'),
        'host_lala_confused_tile': (1940, 99, 312, 304, 'h'), 'host_lala_fan_log': (2244, 67, 391, 378, 'h'),
        'card_b_bola': (82, 525, 227, 264, 'h'), 'card_d_dado': (337, 526, 227, 263, 'h'),
        'card_p_pato': (591, 526, 229, 263, 'h'), 'card_q_queijo': (847, 526, 229, 263, 'h'),
        'tile_b_lilypad': (1108, 568, 222, 216, 'h'), 'tile_d_lilypad': (1348, 568, 224, 216, 'h'),
        'tile_p_lilypad': (1589, 568, 223, 216, 'h'), 'tile_q_lilypad': (1830, 568, 224, 216, 'h'),
        'mirror_lilypad': (2069, 495, 260, 290, 'h'), 'mirror_half_left': (2357, 525, 110, 251, 'h'),
        'mirror_half_right': (2511, 526, 109, 250, 'h'), 'pond_stone_waterfall': (70, 925, 439, 264, 'h'),
        'puddle_reflection_b': (547, 982, 354, 180, 'h'), 'sign_hanging_blank': (921, 859, 254, 339, 'h'),
        'scenery_reeds_lotus': (1205, 843, 424, 362, 'h'), 'mirror_standing': (1612, 844, 208, 353, 'h'),
        'dock_wooden': (1848, 933, 414, 269, 'h'), 'turtle_swimming': (2269, 983, 186, 106, 'h'),
        'dragonfly': (2455, 897, 164, 138, 'h'), 'fish_swimming': (2356, 1071, 200, 109, 'h'),
        'vfx_ripple_small': (91, 1333, 205, 79, 's'), 'vfx_ripple_medium': (344, 1322, 251, 109, 's'),
        'vfx_ripple_large': (636, 1314, 298, 124, 's'), 'vfx_water_glint': (977, 1290, 314, 156, 's'),
        'vfx_sparkle_burst': (1333, 1257, 195, 190, 's'), 'vfx_sparkle_star': (1562, 1289, 118, 136, 's'),
        'vfx_splash_crown': (1744, 1270, 263, 176, 'h'), 'vfx_magic_swirl': (2068, 1266, 190, 186, 's'),
        'vfx_confusion_ripple': (2310, 1263, 304, 179, 's'),
    },
    'mg07': {
        'host_lala_dock_fishing': (79, 80, 466, 389, 'h'), 'host_lala_cast': (577, 94, 501, 306, 'h'),
        'host_lala_pull': (1078, 86, 396, 321, 'h'), 'host_lala_cheer_fish': (1534, 50, 342, 325, 'h'),
        'host_lala_surprised_fish': (1932, 99, 314, 303, 'h'), 'host_lala_fan_stump': (2268, 66, 311, 355, 'h'),
        'card_pato': (82, 519, 226, 270, 'h'), 'card_bato': (337, 519, 227, 271, 'h'),
        'card_faca': (592, 519, 227, 270, 'h'), 'card_vaca': (847, 519, 228, 270, 'h'),
        'fish_casa': (1111, 580, 250, 209, 'h'), 'fish_gasa': (1396, 579, 251, 210, 'h'),
        'fish_bola': (1682, 580, 251, 209, 'h'), 'fish_dola': (1967, 580, 251, 209, 'h'),
        'hook_worm': (2278, 518, 132, 264, 'h'), 'bobber_line': (2468, 533, 121, 255, 'h'),
        'fishing_rod': (83, 863, 249, 319, 'h'), 'rope_coil': (367, 926, 222, 170, 'h'),
        'tin_can_bait': (481, 1078, 108, 98, 'h'), 'bobber_hook_small': (367, 1079, 104, 97, 'h'),
        'dock_wooden': (631, 933, 360, 232, 'h'), 'pond_reeds': (1027, 893, 402, 292, 'h'),
        'bunting_lanterns': (1448, 906, 298, 233, 'h'), 'stall_festa': (1773, 881, 301, 304, 'h'),
        'bucket_fish': (2121, 945, 204, 229, 'h'), 'sign_hanging_blank': (2378, 897, 229, 260, 'h'),
        'vfx_ripple_small': (91, 1333, 205, 79, 's'), 'vfx_ripple_medium': (344, 1321, 252, 110, 's'),
        'vfx_ripple_large': (635, 1314, 299, 125, 's'), 'vfx_bobber_splash': (996, 1276, 278, 162, 'h'),
        'vfx_bubbles': (1352, 1262, 94, 177, 's'), 'vfx_sparkle_burst': (1555, 1258, 272, 189, 's'),
        'vfx_tug_speed_burst': (1890, 1272, 354, 175, 's'), 'vfx_splash_crown': (2307, 1284, 286, 162, 'h'),
    },
    'mg08': {
        'host_lala_reading': (73, 84, 433, 358, 'h'), 'host_lala_turn_page': (517, 93, 482, 343, 'h'),
        'host_lala_point_book': (1020, 98, 474, 299, 'h'), 'host_lala_cheer': (1539, 50, 337, 325, 'h'),
        'host_lala_thinking': (1957, 100, 288, 302, 'h'), 'host_lala_fan_books': (2268, 67, 339, 354, 'h'),
        'book_open_blank': (77, 503, 473, 312, 'h'), 'book_closed_brown': (595, 507, 248, 330, 'h'),
        'ribbon_red': (905, 525, 60, 275, 'h'), 'ribbon_gold': (976, 525, 60, 275, 'h'),
        'ribbon_purple': (1045, 525, 61, 275, 'h'), 'highlight_bar_yellow': (1150, 526, 263, 80, 's'),
        'highlight_bar_blue': (1140, 610, 272, 91, 's'), 'highlight_bar_green': (1149, 713, 265, 76, 's'),
        'card_sapo': (1457, 532, 196, 247, 'h'), 'card_gato': (1679, 532, 195, 247, 'h'),
        'card_bola': (1900, 532, 196, 247, 'h'), 'card_casa': (2121, 532, 196, 247, 'h'),
        'book_closed_purple': (2359, 512, 262, 300, 'h'), 'lectern_wood': (94, 885, 352, 325, 'h'),
        'jar_fireflies': (496, 897, 268, 301, 'h'), 'lantern_hanging': (802, 870, 264, 333, 'h'),
        'quill_feather': (1150, 889, 220, 293, 'h'), 'inkwell': (1397, 929, 201, 262, 'h'),
        'magnifier': (1668, 908, 237, 272, 'h'), 'books_stack': (1962, 915, 334, 276, 'h'),
        'fireflies_hanging': (2350, 886, 254, 289, 's'), 'vfx_page_arrow': (81, 1282, 194, 164, 'h'),
        'vfx_page_turn_a': (306, 1262, 209, 183, 'h'), 'vfx_page_turn_b': (540, 1254, 207, 191, 'h'),
        'vfx_light_cone': (799, 1245, 263, 206, 's'), 'vfx_sparkle_cloud': (1108, 1268, 172, 178, 's'),
        'vfx_sparkle_burst': (1333, 1257, 195, 189, 's'), 'vfx_sparkle_star': (1561, 1289, 120, 136, 's'),
        'vfx_fireflies_glow': (1714, 1267, 232, 190, 's'), 'vfx_ink_swirl': (2000, 1253, 292, 205, 's'),
        'vfx_wind_lines': (2334, 1280, 264, 152, 's'),
    },
    'mg09': {
        'host_lala_sandbox': (88, 72, 474, 402, 'h'), 'host_lala_drawing': (600, 100, 460, 355, 'h'),
        'host_lala_point': (1127, 89, 355, 319, 'h'), 'host_lala_cheer': (1539, 50, 338, 325, 'h'),
        'host_lala_thinking': (1956, 99, 289, 303, 'h'), 'host_lala_fan_stump': (2268, 67, 309, 335, 'h'),
        'sandbox_large': (74, 555, 578, 245, 'h'), 'tile_letter_a': (714, 546, 212, 254, 'h'),
        'tile_letter_b': (969, 546, 212, 254, 'h'), 'tile_letter_c': (1223, 546, 212, 254, 'h'),
        'tile_letter_d': (1478, 546, 212, 254, 'h'), 'token_number_1': (1750, 595, 153, 158, 'h'),
        'token_number_2': (1935, 595, 153, 158, 'h'), 'token_number_3': (2120, 595, 152, 157, 'h'),
        'rake_wood': (2325, 518, 275, 289, 'h'), 'stick_stylus': (100, 908, 225, 243, 'h'),
        'stamp_shell': (372, 924, 215, 223, 'h'), 'bucket_sand_tools': (670, 895, 189, 261, 'h'),
        'shell_tiny_spiral': (915, 1002, 73, 45, 'h'), 'shell_purple_snail': (944, 1038, 102, 79, 'h'),
        'shell_pink_scallop': (989, 932, 134, 122, 'h'), 'shell_orange_conch': (1125, 934, 89, 85, 'h'),
        'shell_white_conch': (1168, 998, 118, 67, 'h'), 'starfish': (1052, 1030, 143, 118, 'h'),
        'shell_small_clam': (1207, 1079, 69, 50, 'h'), 'scoop_sand': (1330, 918, 254, 237, 'h'),
        'vfx_sand_trail_s': (1640, 939, 262, 218, 's'), 'vfx_sand_trail_curve': (1894, 899, 202, 142, 's'),
        'vfx_sand_trail_diagonal': (1944, 981, 279, 172, 's'), 'sign_hanging_blank': (2280, 864, 333, 289, 'h'),
        'vfx_sand_scatter': (90, 1290, 153, 134, 's'), 'vfx_sand_splash_small': (226, 1268, 230, 166, 's'),
        'vfx_sand_splash_big': (440, 1248, 240, 190, 's'), 'vfx_rake_dust_sweep': (726, 1237, 527, 211, 's'),
        'vfx_magic_trail_stick': (1290, 1234, 344, 197, 's'), 'vfx_sparkle_stars': (1670, 1243, 214, 193, 's'),
        'texture_beach_wave': (1935, 1264, 342, 182, 's'), 'texture_sand_ripples': (2313, 1265, 300, 177, 's'),
    },
    'mg10': {
        'host_capivara_console': (107, 76, 422, 456, 'h'), 'host_capivara_lever': (610, 110, 393, 421, 'h'),
        'host_capivara_listen': (1071, 96, 290, 425, 'h'), 'host_capivara_cheer': (1435, 77, 381, 443, 'h'),
        'host_capivara_thinking': (1890, 97, 295, 425, 'h'), 'host_capivara_clipboard': (2266, 75, 336, 453, 'h'),
        'bubble_ma': (82, 595, 212, 212, 'h'), 'bubble_ca': (329, 594, 214, 213, 'h'),
        'bubble_co': (575, 594, 215, 213, 'h'), 'bubble_pa': (824, 595, 212, 212, 'h'),
        'bubble_la': (1071, 595, 212, 212, 'h'), 'bubble_ba': (1319, 595, 212, 212, 'h'),
        'bubble_ta': (1566, 594, 212, 213, 'h'), 'bubble_so': (1813, 594, 212, 213, 'h'),
        'button_juntar': (2059, 647, 282, 109, 'h'), 'gauge_pressure': (2371, 588, 122, 228, 'h'),
        'valve_wheel': (2512, 590, 103, 105, 'h'), 'pipe_elbow_copper': (2513, 717, 96, 96, 'h'),
        'horn_funnel_up': (81, 890, 242, 298, 'h'), 'pipes_assembly': (353, 889, 487, 293, 'h'),
        'pipe_elbow_steam': (706, 896, 132, 187, 'h'), 'gears_brass': (880, 921, 290, 247, 'h'),
        'sign_hanging_blank': (1218, 891, 293, 268, 'h'), 'horn_gramophone': (1563, 896, 239, 283, 'h'),
        'card_macaco': (1851, 910, 207, 253, 'h'), 'card_sapato': (2087, 910, 206, 253, 'h'),
        'shelf_tools': (2326, 943, 302, 236, 'h'), 'vfx_steam_puff_small': (88, 1280, 122, 163, 'h'),
        'vfx_steam_puff_medium': (230, 1255, 145, 188, 'h'), 'vfx_steam_puff_large': (365, 1237, 175, 206, 'h'),
        'vfx_bubble_merge_two': (597, 1299, 214, 116, 'h'), 'vfx_bubble_merge_three': (863, 1281, 427, 148, 'h'),
        'vfx_pop_droplets': (1339, 1269, 168, 167, 'h'), 'vfx_pop_ring': (1551, 1274, 157, 162, 'h'),
        'vfx_star_burst_lines': (1730, 1283, 134, 142, 's'), 'horn_mouth_small': (1913, 1313, 68, 86, 'h'),
        'vfx_sound_waves': (1988, 1253, 126, 203, 's'), 'vfx_sparkle_burst': (2158, 1242, 208, 208, 's'),
        'vfx_gears_spinning': (2417, 1270, 197, 162, 's'),
    },
    'mg11': {
        'host_lala_on_post': (129, 69, 321, 434, 'h'), 'pose_lala_balance_rope': (484, 122, 411, 318, 'h'),
        'pose_lala_point_bridge': (930, 95, 591, 397, 'h'), 'pose_lala_celebrate': (1524, 57, 342, 347, 'h'),
        'pose_lala_wobble': (1879, 112, 354, 329, 'h'), 'pose_lala_fan_log': (2251, 75, 384, 379, 'h'),
        'post_anchor_left': (50, 569, 260, 254, 'h'), 'post_anchor_right': (335, 569, 259, 255, 'h'),
        'rope_straight': (622, 594, 359, 37, 'h'), 'rope_sag_loops': (622, 668, 359, 71, 'h'),
        'rope_sag_frayed': (626, 726, 353, 89, 'h'), 'tile_syllable_ba': (1029, 603, 123, 178, 'h'),
        'tile_syllable_na': (1175, 602, 124, 179, 'h'), 'tile_syllable_ma': (1320, 602, 125, 179, 'h'),
        'tile_syllable_la': (1465, 603, 125, 178, 'h'), 'tile_syllable_pa': (1611, 602, 127, 180, 'h'),
        'slot_bridge_gap_glow': (1743, 581, 161, 220, 's'), 'tile_question_mark': (1909, 613, 120, 159, 'h'),
        'medal_banana': (2063, 587, 203, 206, 'h'), 'bridge_segment': (2287, 587, 352, 204, 'h'),
        'scenery_rocks_grass': (53, 933, 365, 253, 'h'), 'scenery_cattails_lilies': (433, 865, 398, 344, 'h'),
        'scenery_frog_rock': (845, 991, 274, 200, 'h'), 'scenery_fern_bush': (1137, 925, 328, 270, 'h'),
        'sign_hanging_blank': (1484, 878, 253, 338, 'h'), 'prop_rope_coil': (1793, 922, 187, 161, 'h'),
        'prop_planks_crossed': (1776, 1071, 223, 122, 'h'), 'prop_rope_fence': (2033, 926, 189, 264, 'h'),
        'scenery_dock': (2242, 945, 401, 259, 'h'), 'vfx_rope_vibration': (83, 1293, 469, 126, 'h'),
        'vfx_plank_drop_dust': (598, 1269, 334, 174, 'h'), 'vfx_ripple_small': (977, 1339, 178, 70, 's'),
        'vfx_ripple_medium': (1194, 1329, 216, 99, 's'), 'vfx_ripple_large': (1442, 1322, 257, 112, 's'),
        'vfx_sparkle_burst': (1755, 1262, 328, 184, 's'), 'vfx_water_splash': (2129, 1274, 260, 172, 'h'),
        'vfx_wind_leaves': (2436, 1282, 180, 130, 'h'),
    },
    'mg12': {
        'host_lala_with_board': (103, 98, 436, 371, 'h'), 'pose_lala_flip_card': (515, 111, 447, 368, 'h'),
        'pose_lala_point_board': (975, 93, 547, 377, 'h'), 'pose_lala_celebrate': (1524, 58, 342, 346, 'h'),
        'pose_lala_thinking': (1889, 115, 361, 355, 'h'), 'pose_lala_fan_stump': (2268, 76, 317, 412, 'h'),
        'card_back_tree': (88, 539, 219, 297, 'h'), 'card_picture_cat': (352, 540, 219, 295, 'h'),
        'card_word_gato': (595, 539, 220, 298, 'h'), 'card_picture_frog': (859, 540, 219, 295, 'h'),
        'card_word_sapo': (1102, 540, 221, 297, 'h'), 'card_picture_ball': (1366, 540, 220, 295, 'h'),
        'card_word_bola': (1609, 540, 221, 297, 'h'), 'card_picture_house': (1874, 540, 219, 296, 'h'),
        'card_word_casa': (2117, 540, 219, 297, 'h'), 'frame_golden_vine_glow': (2367, 526, 257, 332, 's'),
        'frame_vine_panel': (75, 896, 426, 306, 'h'), 'scenery_hollow_stump': (526, 932, 351, 255, 'h'),
        'sign_hanging_blank': (855, 895, 327, 258, 'h'), 'scenery_monkey_toucan': (1206, 897, 359, 291, 'h'),
        'prop_butterfly_blue': (1459, 921, 81, 79, 'h'), 'scenery_fern_orchids': (1573, 923, 328, 269, 'h'),
        'prop_card_stand': (1921, 964, 334, 209, 'h'), 'scenery_log_flowers': (2276, 958, 355, 215, 'h'),
        'card_back_tilt_left': (89, 1257, 150, 188, 'h'), 'vfx_card_flip_edge': (278, 1248, 180, 198, 'h'),
        'card_back_tilt_right': (491, 1253, 166, 191, 'h'), 'vfx_pair_match_vine': (727, 1257, 456, 188, 'h'),
        'vfx_sparkle_burst': (1257, 1235, 225, 216, 's'), 'vfx_leaf_burst': (1554, 1250, 246, 196, 'h'),
        'vfx_cards_green_glow': (1863, 1239, 346, 221, 's'), 'vfx_cards_swap': (2264, 1257, 342, 187, 's'),
    },
    'mg13': {
        'host_saci_sit_pipe': (89, 89, 338, 398, 'h'), 'pose_saci_whirlwind': (468, 88, 316, 392, 'h'),
        'pose_saci_show_scroll': (857, 95, 352, 386, 'h'), 'pose_saci_celebrate': (1260, 63, 284, 418, 'h'),
        'pose_saci_tip_hat': (2352, 73, 249, 409, 'h'), 'pose_lala_read_scroll': (1591, 117, 341, 378, 'h'),
        'pose_lala_celebrate': (1985, 118, 351, 363, 'h'), 'scroll_riddle_big': (96, 513, 489, 404, 'h'),
        'card_abacaxi': (647, 554, 252, 322, 'h'), 'card_banana': (933, 553, 251, 323, 'h'),
        'card_caju': (1218, 554, 252, 323, 'h'), 'card_frame_blank': (1504, 536, 252, 340, 'h'),
        'button_dica': (1807, 648, 233, 163, 'h'), 'button_ouvir_adivinha': (2080, 656, 263, 114, 'h'),
        'medal_saci': (2386, 605, 212, 214, 'h'), 'prop_whirlwind_dust': (599, 950, 237, 252, 'h'),
        'prop_pipe': (904, 974, 198, 205, 'h'), 'scenery_hollow_stump': (1120, 946, 342, 263, 'h'),
        'sign_hanging_blank': (1473, 943, 342, 245, 'h'), 'prop_butterfly_blue': (1962, 958, 94, 89, 'h'),
        'scenery_armadillo': (1836, 1027, 266, 169, 'h'), 'prop_lantern_fireflies': (2090, 945, 252, 257, 'h'),
        'prop_satchel_scrolls': (2383, 960, 231, 236, 'h'), 'prop_sieve': (105, 984, 230, 208, 'h'),
        'prop_bottle_magic': (350, 974, 208, 222, 'h'), 'vfx_whirlwind_frame1': (109, 1273, 226, 184, 'h'),
        'vfx_whirlwind_frame2': (399, 1261, 234, 200, 'h'), 'vfx_whirlwind_frame3': (701, 1252, 256, 216, 'h'),
        'vfx_smoke_rings': (1012, 1263, 274, 186, 'h'), 'vfx_sparkle_burst': (1352, 1250, 220, 208, 's'),
        'vfx_sparkle_soft_glow': (1625, 1245, 240, 225, 's'), 'vfx_cap_flying': (1932, 1289, 329, 149, 'h'),
        'vfx_confetti_burst': (2324, 1249, 268, 206, 'h'),
    },
    'mg14': {
        'host_lala_conductor_watch': (99, 95, 323, 322, 'h'),
        'prop_station_post_clock_brown': (358, 63, 136, 334, 'h'), 'pose_lala_flag': (518, 103, 473, 308, 'h'),
        'pose_lala_pull_chain': (1002, 114, 515, 299, 'h'), 'pose_lala_celebrate': (1538, 56, 338, 325, 'h'),
        'pose_lala_confused_card': (1939, 107, 306, 301, 'h'), 'pose_lala_fan_suitcase': (2269, 66, 352, 358, 'h'),
        'train_locomotive': (70, 513, 511, 343, 'h'), 'train_tender_coal': (566, 591, 291, 266, 'h'),
        'train_wagon_wood': (862, 635, 321, 221, 'h'), 'tile_word_o': (1893, 517, 96, 102, 'h'),
        'tile_word_gato': (2002, 517, 167, 102, 'h'), 'tile_word_pula': (2183, 518, 177, 101, 'h'),
        'tile_word_no': (1893, 637, 175, 101, 'h'), 'tile_word_muro': (2184, 637, 176, 101, 'h'),
        'tile_word_a': (1893, 752, 96, 104, 'h'), 'tile_word_lala': (2002, 752, 167, 104, 'h'),
        'tile_word_canta': (2183, 753, 177, 102, 'h'), 'prop_chain_segment': (2416, 533, 191, 47, 'h'),
        'prop_chain_links_flat': (2416, 613, 79, 37, 'h'), 'prop_chain_links_tilted': (2545, 593, 48, 71, 'h'),
        'prop_coupler_spring': (2416, 688, 84, 49, 'h'), 'prop_coupler_buffer': (2537, 688, 71, 49, 'h'),
        'prop_train_wheel': (2413, 765, 90, 90, 'h'), 'prop_track_straight': (69, 1009, 443, 142, 'h'),
        'prop_track_curved': (545, 962, 324, 230, 'h'), 'scenery_bunting_flags': (909, 970, 382, 107, 'h'),
        'prop_station_clock_iron': (1336, 930, 143, 271, 'h'), 'prop_lever': (1499, 978, 164, 204, 'h'),
        'sign_hanging_blank': (1721, 949, 245, 214, 'h'), 'scenery_crates_suitcase': (2022, 974, 261, 202, 'h'),
        'scenery_bench': (2325, 980, 299, 178, 'h'), 'vfx_steam_frame1': (87, 1270, 179, 187, 'h'),
        'vfx_steam_frame2': (318, 1257, 209, 200, 'h'), 'vfx_steam_frame3': (562, 1260, 225, 197, 'h'),
        'prop_train_horn': (814, 1307, 176, 132, 'h'), 'vfx_horn_sound_waves': (989, 1258, 158, 192, 'h'),
        'vfx_coupling_impact': (1220, 1269, 223, 176, 'h'), 'vfx_success_check_sparkle': (1533, 1271, 158, 160, 's'),
        'vfx_confetti_burst': (1752, 1256, 228, 197, 's'), 'vfx_wheel_brake_sparks': (2040, 1283, 290, 149, 'h'),
        'vfx_wind_swirl': (2384, 1296, 224, 132, 'h'),
    },
    'mg15': {
        'host_lala_by_ladder': (68, 70, 442, 349, 'h'), 'pose_lala_climb': (554, 81, 414, 341, 'h'),
        'pose_lala_place_letter': (981, 76, 491, 346, 'h'), 'pose_lala_celebrate_wand': (1521, 38, 355, 337, 'h'),
        'pose_lala_confused_letter': (1940, 99, 305, 304, 'h'), 'pose_lala_fan_chest': (2268, 67, 333, 363, 'h'),
        'ladder_vines_lantern': (86, 495, 240, 392, 'h'), 'ladder_plain': (342, 497, 172, 386, 'h'),
        'ladder_word_slots': (569, 501, 229, 372, 'h'), 'ladder_word_slots_glow': (856, 501, 229, 372, 'h'),
        'card_gato': (1143, 525, 240, 319, 'h'), 'card_pato': (1429, 525, 238, 319, 'h'),
        'tile_letter_p': (1724, 525, 147, 146, 'h'), 'tile_letter_a': (1898, 525, 146, 146, 'h'),
        'tile_letter_t': (2071, 525, 145, 146, 'h'), 'tile_letter_o': (2243, 525, 146, 146, 'h'),
        'tile_letter_g': (1724, 696, 146, 147, 'h'), 'tile_letter_b': (1898, 696, 146, 147, 'h'),
        'tile_letter_m': (2071, 696, 145, 147, 'h'), 'tile_letter_r': (2243, 696, 146, 147, 'h'),
        'slot_letter_empty': (2433, 598, 174, 176, 'h'), 'scenery_wooden_steps': (77, 922, 431, 282, 'h'),
        'scenery_treehouse_platform': (544, 926, 318, 290, 'h'), 'sign_hanging_blank': (895, 931, 269, 241, 'h'),
        'prop_chest_letters': (1216, 938, 306, 266, 'h'), 'prop_rope_ladder': (1571, 945, 206, 251, 'h'),
        'scenery_tropical_flowers': (1816, 933, 359, 276, 'h'), 'scenery_monkey_branch': (2192, 934, 208, 277, 'h'),
        'prop_butterfly_blue': (2340, 926, 83, 83, 'h'), 'prop_wand_and_stump': (2409, 924, 205, 282, 'h'),
        'vfx_letter_poof_swap': (117, 1250, 395, 213, 'h'), 'vfx_sparkle_trail': (574, 1250, 264, 217, 's'),
        'vfx_ladder_slide_dust': (892, 1263, 236, 203, 'h'), 'vfx_ladder_land_dust': (1200, 1253, 319, 200, 'h'),
        'vfx_sparkle_burst': (1593, 1240, 245, 220, 's'), 'vfx_magic_swirl': (1903, 1267, 414, 167, 's'),
        'vfx_wood_chips_burst': (2384, 1276, 178, 164, 'h'),
    },
    'vfx_agua': {
        'vfx_agua_caustics_tile_light': (99, 99, 368, 367, 'o'),
        'vfx_agua_caustics_tile_deep': (524, 99, 367, 367, 'o'),
        'vfx_agua_caustics_fade_gold': (950, 172, 364, 239, 's'),
        'vfx_agua_surface_ripples_fade': (1374, 166, 365, 249, 's'),
        'vfx_agua_floor_caustics_persp': (1797, 161, 368, 244, 'o'),
        'vfx_agua_underwater_scene_rays': (2221, 100, 368, 366, 'o'),
        'vfx_agua_shore_beach_foam': (99, 583, 394, 171, 'h'), 'vfx_agua_wave_crest_band': (539, 585, 395, 169, 'h'),
        'vfx_agua_foam_patch': (984, 601, 315, 150, 'h'), 'vfx_agua_wave_single': (1342, 592, 277, 168, 'h'),
        'vfx_agua_wave_trio': (1645, 585, 304, 174, 'h'), 'vfx_agua_foam_net': (1980, 592, 296, 166, 's'),
        'vfx_agua_foam_streaks': (2304, 597, 286, 154, 's'), 'vfx_agua_ripple_with_drop': (90, 856, 418, 236, 's'),
        'vfx_agua_ripple_rings_medium': (548, 890, 340, 185, 's'),
        'vfx_agua_ripple_rings_flat': (930, 902, 337, 160, 's'), 'vfx_agua_ripple_double': (1308, 901, 316, 163, 's'),
        'vfx_agua_ripple_small_splash': (1669, 888, 306, 171, 's'), 'vfx_agua_wake_streak': (2025, 906, 308, 149, 's'),
        'vfx_agua_ripple_trio_small': (2377, 916, 222, 132, 's'),
        'vfx_agua_splash_crown_big': (102, 1194, 202, 208, 'h'),
        'vfx_agua_splash_crown_small': (315, 1250, 144, 140, 'h'),
        'vfx_agua_splash_drop_column': (473, 1276, 104, 108, 'h'),
        'vfx_agua_splash_rain_stream': (635, 1166, 283, 247, 'h'),
        'vfx_agua_splash_pour_stream': (1376, 1176, 301, 238, 'h'),
        'vfx_agua_drop_tear_large': (995, 1201, 60, 101, 'h'), 'vfx_agua_drop_tear_slim': (1086, 1208, 49, 93, 'h'),
        'vfx_agua_drop_bean': (1165, 1203, 73, 76, 'h'), 'vfx_agua_drop_tear_small': (1263, 1202, 27, 48, 'h'),
        'vfx_agua_drop_round': (991, 1331, 69, 71, 'h'), 'vfx_agua_drop_oval_medium': (1088, 1338, 41, 56, 'h'),
        'vfx_agua_drop_tear_big': (1165, 1293, 74, 111, 'h'), 'vfx_agua_drop_oval_small': (1231, 1262, 32, 41, 'h'),
        'vfx_agua_drop_oval_tiny': (1263, 1347, 29, 43, 'h'),
        'vfx_agua_underwater_light_bubbles': (1733, 1170, 325, 268, 's'),
        'vfx_agua_bubbles_cluster': (2118, 1172, 126, 242, 'h'),
        'vfx_agua_sparkle_glints': (2301, 1200, 292, 215, 's'),
    },
    'vfx_ceu': {
        'vfx_ceu_sun_rays': (78, 82, 335, 330, 's'), 'vfx_ceu_sunset_sea': (436, 94, 341, 302, 's'),
        'vfx_ceu_moon_full': (812, 95, 311, 311, 's'), 'vfx_ceu_moon_crescent': (1154, 109, 282, 282, 's'),
        'vfx_ceu_star_burst_big': (1480, 128, 215, 233, 's'), 'vfx_ceu_star_scatter': (1748, 134, 236, 238, 'h'),
        'vfx_ceu_shooting_star': (2029, 134, 262, 232, 's'), 'vfx_ceu_sunrays_fan': (2317, 123, 281, 265, 's'),
        'vfx_ceu_cloud_cumulus_big': (80, 474, 446, 258, 'h'),
        'vfx_ceu_cloud_cumulus_medium': (568, 501, 374, 215, 'h'),
        'vfx_ceu_cloud_flat_trio': (984, 525, 369, 170, 'h'), 'vfx_ceu_cloud_puffy': (1403, 519, 306, 174, 'h'),
        'vfx_ceu_cloud_small': (1762, 544, 208, 121, 'h'), 'vfx_ceu_cloud_wispy': (2000, 496, 286, 204, 's'),
        'vfx_ceu_cloudlets_cluster': (2333, 526, 275, 170, 'h'), 'vfx_ceu_cloud_sunset_big': (80, 825, 461, 256, 'h'),
        'vfx_ceu_cloud_sunset_flat': (552, 868, 465, 174, 'h'), 'vfx_ceu_cloud_dusk_big': (1047, 847, 431, 221, 'h'),
        'vfx_ceu_cloud_dusk_haze': (1459, 879, 434, 161, 's'), 'vfx_ceu_cloud_storm': (1934, 830, 354, 286, 's'),
        'vfx_ceu_cloud_rain': (2330, 842, 284, 272, 's'), 'vfx_ceu_mist_band': (80, 1228, 444, 182, 's'),
        'vfx_ceu_mist_swirl': (552, 1192, 404, 198, 's'), 'vfx_ceu_wind_curl': (984, 1222, 278, 158, 'h'),
        'vfx_ceu_misty_valley': (1312, 1202, 386, 218, 's'), 'vfx_ceu_rainbow_arc': (1764, 1191, 242, 211, 's'),
        'vfx_ceu_birds_flock': (2062, 1219, 232, 166, 'h'), 'vfx_ceu_pollen_motes': (2334, 1170, 262, 256, 's'),
    },
    'vfx_luz': {
        'vfx_luz_godray_diagonal': (108, 88, 348, 361, 's'), 'vfx_luz_godray_canopy': (531, 106, 346, 336, 's'),
        'vfx_luz_godray_clouds': (954, 120, 344, 314, 's'), 'vfx_luz_spotlight_floor': (1375, 101, 349, 357, 's'),
        'vfx_luz_beam_horizontal': (1797, 129, 375, 309, 's'), 'vfx_luz_window_beam': (2227, 101, 367, 364, 's'),
        'vfx_luz_halo_disc': (101, 499, 349, 347, 's'), 'vfx_luz_halo_ring_sparkle': (527, 520, 309, 308, 's'),
        'vfx_luz_glow_orb_warm': (914, 525, 294, 297, 's'), 'vfx_luz_flare_star_rings': (1259, 508, 325, 329, 's'),
        'vfx_luz_flare_star_prism': (1621, 512, 319, 318, 's'), 'vfx_luz_magic_orb': (1988, 538, 268, 268, 's'),
        'vfx_luz_glow_faint': (2313, 538, 275, 270, 's'), 'vfx_luz_firefly_pair_trail': (120, 931, 215, 192, 's'),
        'vfx_luz_firefly_curve_trail': (321, 892, 123, 156, 's'),
        'vfx_luz_firefly_loop_dash': (524, 921, 313, 181, 's'), 'vfx_luz_firefly_top_view': (967, 923, 179, 210, 's'),
        'vfx_luz_firefly_swarm': (1273, 900, 296, 222, 's'), 'vfx_luz_firefly_s_trail': (1663, 875, 244, 244, 's'),
        'vfx_luz_firefly_zigzag_trail': (2026, 882, 234, 241, 's'),
        'vfx_luz_glow_burst_green': (2360, 920, 186, 186, 's'),
        'vfx_luz_firefly_small_single': (343, 1059, 55, 65, 's'), 'vfx_luz_pollen_dots': (118, 1198, 312, 224, 's'),
        'vfx_luz_gold_dust_fall': (550, 1180, 258, 274, 's'), 'vfx_luz_sparkles_cluster': (936, 1206, 238, 222, 'h'),
        'vfx_luz_magic_swirl_trail': (1263, 1212, 307, 213, 's'),
        'vfx_luz_dust_light_cone': (1650, 1180, 265, 254, 's'), 'vfx_luz_embers': (2018, 1188, 216, 250, 's'),
        'vfx_luz_bokeh_circles': (2345, 1220, 218, 201, 's'),
    },
    'vfx_overlays': {
        'vfx_overlay_vignette_leaves': (100, 114, 431, 310, 's'),
        'vfx_overlay_jungle_side_left': (585, 100, 249, 338, 'h'),
        'vfx_overlay_jungle_side_right': (882, 99, 229, 339, 'h'),
        'vfx_overlay_corner_rocks_ferns': (1166, 238, 243, 200, 'h'),
        'vfx_overlay_corner_roots_ferns': (1447, 239, 246, 200, 'h'),
        'vfx_overlay_frame_vines': (1747, 100, 356, 338, 'o'),
        'vfx_overlay_vignette_sepia': (2158, 115, 430, 309, 's'),
        'vfx_overlay_parchment_square': (100, 497, 362, 361, 'o'),
        'vfx_overlay_paper_speckled': (521, 497, 361, 361, 'o'),
        'vfx_overlay_watercolor_wash': (938, 576, 379, 203, 'o'),
        'vfx_overlay_parchment_deckled': (1373, 527, 372, 303, 'o'),
        'vfx_overlay_wood_planks': (1798, 536, 372, 283, 'o'), 'vfx_overlay_leaf_shadows': (2227, 497, 361, 361, 'o'),
        'vfx_overlay_iris_small': (101, 916, 248, 220, 's'), 'vfx_overlay_iris_medium': (373, 916, 248, 220, 's'),
        'vfx_overlay_iris_large': (646, 916, 248, 220, 's'), 'vfx_overlay_stream_ribbon': (947, 945, 371, 167, 's'),
        'vfx_overlay_canopy_falling_leaves': (1369, 916, 372, 220, 'h'),
        'vfx_overlay_wind_swirl': (1793, 927, 371, 200, 's'), 'vfx_overlay_ink_blots': (2216, 916, 372, 220, 's'),
        'vfx_overlay_leaf_yellow': (1369, 1218, 81, 83, 'h'), 'vfx_overlay_leaf_orange': (1477, 1203, 73, 73, 'h'),
        'vfx_overlay_leaf_olive': (1558, 1250, 58, 67, 'h'),
        'vfx_overlay_leaf_yellow_curled': (1369, 1326, 101, 77, 'h'),
        'vfx_overlay_leaf_green_curled': (1438, 1283, 95, 71, 'h'),
        'vfx_overlay_leaf_brown': (1506, 1333, 91, 71, 'h'),
        'vfx_overlay_monstera_foreground': (100, 1195, 371, 218, 'o'),
        'vfx_overlay_misty_forest': (524, 1196, 370, 217, 'o'),
        'vfx_overlay_heat_haze_waves': (950, 1194, 346, 218, 's'),
        'vfx_overlay_leaf_gust': (1661, 1206, 336, 193, 's'),
        'vfx_overlay_seed_dandelion_small': (2087, 1217, 34, 45, 's'),
        'vfx_overlay_seed_dandelion_upper': (2229, 1210, 43, 55, 's'),
        'vfx_overlay_seed_dandelion_right': (2055, 1306, 60, 74, 's'),
        'vfx_overlay_seed_dandelion_big': (2124, 1250, 97, 127, 's'),
        'vfx_overlay_seed_dandelion_low': (2191, 1342, 59, 67, 's'),
        'vfx_overlay_seed_dandelion_flat': (2243, 1283, 45, 36, 's'),
        'vfx_overlay_dust_debris': (2334, 1200, 244, 210, 'h'),
    },
    'typo': {
        'maiuscula_a': (103, 133, 172, 209, 'h'), 'maiuscula_b': (295, 133, 172, 209, 'h'),
        'maiuscula_c': (487, 133, 172, 209, 'h'), 'maiuscula_d': (680, 133, 173, 209, 'h'),
        'maiuscula_e': (873, 133, 172, 209, 'h'), 'maiuscula_f': (1065, 133, 173, 209, 'h'),
        'maiuscula_g': (1257, 133, 173, 209, 'h'), 'maiuscula_h': (1451, 133, 172, 209, 'h'),
        'maiuscula_i': (1643, 133, 172, 209, 'h'), 'maiuscula_j': (1835, 133, 173, 209, 'h'),
        'maiuscula_k': (2028, 133, 173, 209, 'h'), 'maiuscula_l': (2221, 133, 172, 209, 'h'),
        'maiuscula_m': (2413, 133, 172, 209, 'h'), 'maiuscula_n': (103, 413, 172, 210, 'h'),
        'maiuscula_o': (295, 413, 172, 210, 'h'), 'maiuscula_p': (487, 414, 173, 209, 'h'),
        'maiuscula_q': (680, 414, 173, 209, 'h'), 'maiuscula_r': (873, 413, 172, 210, 'h'),
        'maiuscula_s': (1065, 413, 173, 210, 'h'), 'maiuscula_t': (1257, 414, 174, 209, 'h'),
        'maiuscula_u': (1450, 413, 173, 210, 'h'), 'maiuscula_v': (1643, 413, 172, 210, 'h'),
        'maiuscula_w': (1835, 414, 173, 209, 'h'), 'maiuscula_x': (2027, 414, 174, 209, 'h'),
        'maiuscula_y': (2221, 414, 172, 209, 'h'), 'maiuscula_z': (2413, 414, 172, 209, 'h'),
        'minuscula_a': (103, 695, 172, 208, 'h'), 'minuscula_b': (295, 695, 172, 208, 'h'),
        'minuscula_c': (487, 695, 173, 208, 'h'), 'minuscula_d': (679, 695, 174, 208, 'h'),
        'minuscula_e': (873, 694, 172, 209, 'h'), 'minuscula_f': (1065, 695, 173, 208, 'h'),
        'minuscula_g': (1257, 695, 174, 208, 'h'), 'minuscula_h': (1450, 695, 173, 208, 'h'),
        'minuscula_i': (1643, 695, 172, 208, 'h'), 'minuscula_j': (1835, 695, 173, 208, 'h'),
        'minuscula_k': (2028, 695, 173, 208, 'h'), 'minuscula_l': (2221, 695, 172, 208, 'h'),
        'minuscula_m': (2413, 695, 172, 208, 'h'), 'minuscula_n': (103, 975, 172, 209, 'h'),
        'minuscula_o': (295, 976, 172, 208, 'h'), 'minuscula_p': (487, 975, 172, 209, 'h'),
        'minuscula_q': (679, 975, 173, 209, 'h'), 'minuscula_r': (873, 975, 172, 209, 'h'),
        'minuscula_s': (1065, 975, 173, 209, 'h'), 'minuscula_t': (1257, 975, 173, 209, 'h'),
        'minuscula_u': (1450, 975, 173, 209, 'h'), 'minuscula_v': (1643, 975, 172, 209, 'h'),
        'minuscula_w': (1835, 975, 173, 209, 'h'), 'minuscula_x': (2028, 975, 173, 209, 'h'),
        'minuscula_y': (2221, 975, 172, 209, 'h'), 'minuscula_z': (2413, 975, 172, 209, 'h'),
        'glifo_c_cedilha_maiusculo': (113, 1280, 84, 144, 'h'), 'glifo_a_agudo_maiusculo': (234, 1246, 90, 147, 'h'),
        'glifo_e_agudo_maiusculo': (366, 1245, 69, 147, 'h'), 'glifo_i_agudo_maiusculo': (474, 1245, 51, 147, 'h'),
        'glifo_o_agudo_maiusculo': (565, 1245, 92, 148, 'h'), 'glifo_u_agudo_maiusculo': (700, 1246, 81, 147, 'h'),
        'glifo_a_circunflexo_maiusculo': (821, 1246, 91, 147, 'h'),
        'glifo_e_circunflexo_maiusculo': (953, 1245, 70, 147, 'h'),
        'glifo_o_circunflexo_maiusculo': (1062, 1246, 93, 147, 'h'),
        'glifo_a_til_maiusculo': (1192, 1251, 90, 141, 'h'), 'glifo_o_til_maiusculo': (1318, 1251, 93, 142, 'h'),
        'glifo_c_cedilha_minusculo': (1450, 1312, 66, 111, 'h'), 'glifo_a_agudo_minusculo': (1554, 1275, 70, 118, 'h'),
        'glifo_e_agudo_minusculo': (1666, 1275, 68, 118, 'h'), 'glifo_i_agudo_minusculo': (1777, 1275, 35, 117, 'h'),
        'glifo_o_agudo_minusculo': (1844, 1275, 71, 118, 'h'), 'glifo_u_agudo_minusculo': (1957, 1275, 66, 118, 'h'),
        'glifo_a_circunflexo_minusculo': (2065, 1275, 69, 118, 'h'),
        'glifo_e_circunflexo_minusculo': (2176, 1275, 68, 118, 'h'),
        'glifo_o_circunflexo_minusculo': (2283, 1275, 72, 118, 'h'),
        'glifo_a_til_minusculo': (2393, 1280, 70, 113, 'h'), 'glifo_o_til_minusculo': (2504, 1280, 72, 113, 'h'),
    },
    'medals': {
        'letter_cyan_a': (105, 102, 229, 271, 'h'), 'letter_cyan_b': (400, 102, 194, 271, 'h'),
        'letter_cyan_c': (656, 102, 213, 273, 'h'), 'letter_cyan_d': (934, 102, 208, 271, 'h'),
        'letter_cyan_e': (1212, 103, 175, 269, 'h'), 'letter_cyan_f': (1456, 103, 172, 269, 'h'),
        'letter_cyan_g': (1677, 102, 219, 273, 'h'), 'letter_cyan_h': (1966, 103, 204, 269, 'h'),
        'letter_cyan_i': (2250, 103, 74, 270, 'h'), 'letter_cyan_j': (2395, 103, 180, 272, 'h'),
        'letter_green_k': (102, 450, 223, 287, 'h'), 'letter_green_l': (359, 450, 195, 285, 'h'),
        'letter_green_m': (578, 450, 284, 286, 'h'), 'letter_green_n': (892, 450, 226, 287, 'h'),
        'letter_green_o': (1148, 447, 242, 291, 'h'), 'letter_green_p': (1417, 448, 207, 288, 'h'),
        'letter_green_q': (1644, 448, 247, 303, 'h'), 'letter_green_r': (1918, 448, 212, 289, 'h'),
        'letter_green_s': (2154, 448, 204, 291, 'h'), 'letter_green_t': (2374, 451, 223, 286, 'h'),
        'letter_gold_u': (283, 818, 209, 266, 'h'), 'letter_gold_v': (571, 817, 234, 264, 'h'),
        'letter_gold_w': (869, 817, 304, 264, 'h'), 'letter_gold_x': (1246, 816, 222, 268, 'h'),
        'letter_gold_y': (1550, 815, 229, 267, 'h'), 'letter_gold_z': (1867, 818, 204, 263, 'h'),
        'letter_gold_c_cedilha': (2171, 807, 210, 336, 'h'), 'medal_locked_a': (106, 1175, 247, 251, 'h'),
        'medal_locked_e': (391, 1175, 245, 251, 'h'), 'medal_locked_i': (673, 1175, 244, 251, 'h'),
        'medal_locked_o': (948, 1175, 244, 251, 'h'), 'medal_locked_u': (1227, 1175, 245, 251, 'h'),
        'medal_locked_b': (1510, 1175, 245, 251, 'h'), 'medal_locked_m': (1794, 1175, 245, 251, 'h'),
    },
}


class Pranchas:
    """Carrega cada prancha uma vez, confere o sha256 e monta o mapa de componentes (quem é dono de quê)."""

    def __init__(self) -> None:
        self._rgb: dict[str, np.ndarray] = {}
        self._alfa: dict[str, np.ndarray] = {}
        self._rotulos: dict[str, tuple[np.ndarray, dict[int, str]]] = {}
        self.usadas: dict[str, str] = {}

    def rel(self, chave: str) -> str:
        return f"{INBOX}/{FONTES[chave][0]}"

    def rgb(self, chave: str) -> np.ndarray:
        if chave not in self._rgb:
            rel = self.rel(chave)
            dados = ler(rel, MAX_SOURCE_BYTES)
            digest = sha256(dados)
            if digest != FONTES[chave][1]:
                raise Lote6Error(f"a prancha mudou desde a auditoria das coordenadas: {rel}")
            with Image.open(io.BytesIO(dados)) as imagem:
                if imagem.size != BOARD_SIZE:
                    raise Lote6Error(f"{rel}: {imagem.size}, esperado {BOARD_SIZE}")
                rgba = np.asarray(imagem.convert("RGBA"))
                if imagem.mode == "RGBA":
                    self._alfa[chave] = rgba[..., 3].copy()
            self._rgb[chave] = rgba[..., :3].copy()
            self.usadas[rel] = digest
        return self._rgb[chave]

    def alfa(self, chave: str) -> np.ndarray | None:
        self.rgb(chave)
        return self._alfa.get(chave)

    def rotulos(self, chave: str) -> tuple[np.ndarray, dict[int, str]]:
        """Componentes da prancha inteira e, para cada um, a peça que contém a maior parte dele."""
        if chave not in self._rotulos:
            rgb = self.rgb(chave)
            alfa = self.alfa(chave)
            if alfa is not None:
                frente = alfa > 96
            else:
                frente = frente_por_inundacao(rgb.astype(np.float32), fundo_cor(rgb.astype(np.float32)))
            rotulo, n = ndi.label(frente, structure=BLOCO8)
            total = np.bincount(rotulo.ravel(), minlength=n + 1)
            dono: dict[int, str] = {}
            melhor: dict[int, tuple[float, int]] = {}
            for nome, (x, y, w, h, _) in TABELA[chave].items():
                dentro = np.bincount(rotulo[y:y + h, x:x + w].ravel(), minlength=n + 1)
                fracao = dentro / np.maximum(total, 1)
                for c in np.nonzero(fracao >= 0.55)[0]:
                    # quem contém quase tudo num retângulo menor é o dono (borboleta dentro do cenário)
                    nota = (min(float(fracao[c]), 0.95), -w * h)
                    if c and (int(c) not in melhor or nota > melhor[int(c)]):
                        dono[int(c)] = nome
                        melhor[int(c)] = nota
            self._rotulos[chave] = (rotulo, dono)
        return self._rotulos[chave]


# ─────────────────────────── Recorte (alfa limpo, sem halo) ───────────────────────────

def fundo_cor(c: np.ndarray) -> np.ndarray:
    d = (255 - c).max(axis=2)
    m = d < 8
    return np.median(c[m], axis=0) if m.sum() > 50 else np.array([255.0, 255.0, 255.0])


def frente_por_inundacao(c: np.ndarray, fundo: np.ndarray, t_forte: float = 40,
                         furos: tuple = (), auto_furos: bool = False) -> np.ndarray:
    """Tudo que o fundo não alcança sem atravessar tinta forte."""
    d = np.clip((fundo - c).max(axis=2), 0, 255)
    lab, n = ndi.label(~(d > t_forte), structure=CRUZ)
    fora = set(np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]]))) - {0}
    for x, y in furos:
        if 0 <= y < lab.shape[0] and 0 <= x < lab.shape[1] and lab[y, x]:
            fora.add(int(lab[y, x]))
    if n and auto_furos:
        caixas = ndi.find_objects(lab)
        for i, caixa in enumerate(caixas, 1):
            if i in fora or caixa is None:
                continue
            m = lab[caixa] == i
            if m.sum() < 40:
                continue
            med = np.median(c[caixa][m], axis=0)
            if med.min() >= 241 and med.max() - med.min() <= 9:
                fora.add(i)
    frente = ~np.isin(lab, list(fora))
    # respingo de ruído do JPEG: ilhas minúsculas e fracas
    flab, fn = ndi.label(frente, structure=BLOCO8)
    if fn:
        maximo = np.asarray(ndi.maximum(d, flab, range(1, fn + 1)))
        area = np.bincount(flab.ravel(), minlength=fn + 1)[1:]
        fracos = np.nonzero((area < 12) & (maximo < 110))[0] + 1
        if fracos.size:
            frente &= ~np.isin(flab, fracos)
    return frente


def matte(crop: np.ndarray, furos: tuple = (), auto_furos: bool = False, t_forte: float = 40,
          raio_f: int = 2, preencher: int = 0) -> np.ndarray:
    """RGBA sem halo: fundo branco vira transparência e a cor da borda é descontaminada contra o branco.

    `preencher` (raio em px) segura o miolo quase branco cercado pelo traço (fumaça): fecha frestas do
    contorno e enche o que ele encerra."""
    c = crop.astype(np.float32)
    fundo = fundo_cor(c)
    d = np.clip((fundo - c).max(axis=2), 0, 255)
    frente = frente_por_inundacao(c, fundo, t_forte, furos, auto_furos)
    if preencher:
        traco = np.pad(d > t_forte, preencher)
        traco = ndi.binary_closing(traco, iterations=preencher)[preencher:-preencher, preencher:-preencher]
        frente |= ndi.binary_fill_holes(traco)
    # frestas brancas puras coladas à borda (entre penas, fios e folhas): são fundo
    d_fora = ndi.distance_transform_edt(frente)
    lab, n = ndi.label(frente & (d <= t_forte), structure=CRUZ)
    if n:
        for i, caixa in enumerate(ndi.find_objects(lab), 1):
            m = lab[caixa] == i
            area = m.sum()
            if area > 220 or area < 2 or d_fora[caixa][m].min() > 7.0:
                continue
            med = np.median(c[caixa][m], axis=0)
            if med.min() >= 244 and med.max() - med.min() <= 8:
                frente[caixa][m] = False
    dist_in = ndi.distance_transform_edt(frente)
    dist_out = ndi.distance_transform_edt(~frente)
    banda = (frente & (dist_in <= 1.6)) | (~frente & (dist_out <= 2.0) & (d > 10))
    # F: cor do pixel mais distante do fundo na vizinhança (a tinta por baixo do antisserrilhado)
    h, w = d.shape
    fd = d.copy()
    tinta = c.copy()
    pc = np.pad(c, ((raio_f, raio_f), (raio_f, raio_f), (0, 0)), mode="edge")
    pd = np.pad(d, raio_f, mode="edge")
    for dy in range(-raio_f, raio_f + 1):
        for dx in range(-raio_f, raio_f + 1):
            sd = pd[raio_f + dy:raio_f + dy + h, raio_f + dx:raio_f + dx + w]
            sc = pc[raio_f + dy:raio_f + dy + h, raio_f + dx:raio_f + dx + w]
            maior = sd > fd
            fd = np.where(maior, sd, fd)
            tinta = np.where(maior[..., None], sc, tinta)
    v = fundo - tinta
    nv = (v * v).sum(axis=2)
    alfa_borda = np.clip(((fundo - c) * v).sum(axis=2) / np.maximum(nv, 1.0), 0, 1)
    alfa_borda = np.where(nv < 40 ** 2, np.clip((d - 3) / 16.0, 0, 1), alfa_borda)
    alfa = np.where(frente, 1.0, 0.0)
    alfa = np.where(banda, alfa_borda, alfa)
    alfa = np.where(alfa < 0.08, 0, alfa)
    alfa = np.where(alfa > 0.93, 1, alfa)
    seguro = np.maximum(alfa, 0.05)[..., None]
    sem_fundo = np.clip((c - (1 - alfa[..., None]) * fundo) / seguro, 0, 255)
    peso = np.clip((alfa - 0.35) / 0.5, 0, 1)[..., None]
    cor = np.where((banda & (alfa < 1))[..., None], peso * sem_fundo + (1 - peso) * tinta, c)
    return (np.dstack([np.clip(cor, 0, 255), alfa * 255.0]) + 0.5).astype(np.uint8)


def matte_suave(crop: np.ndarray, furos: tuple = (), dmax: float = 110.0, t_forte: float = 40) -> np.ndarray:
    """Para brilhos e fumaças: o miolo cercado de tinta forte fica opaco; o halo vira cor-para-alfa."""
    base = matte(crop, furos=furos, t_forte=t_forte)
    c = crop.astype(np.float32)
    fundo = fundo_cor(c)
    d = np.clip((fundo - c).max(axis=2), 0, 255)
    alfa_c2a = np.clip((d - 3.0) / (dmax - 3.0), 0, 1)
    seguro = np.maximum(alfa_c2a, 0.04)[..., None]
    cor_c2a = np.clip((c - (1 - alfa_c2a[..., None]) * fundo) / seguro, 0, 255)
    alfa_m = base[..., 3].astype(np.float32) / 255.0
    miolo = ndi.binary_erosion(alfa_m > 0.99, iterations=2)
    miolo = ndi.gaussian_filter(miolo.astype(np.float32), 1.0)
    alfa = np.clip(miolo + (1 - miolo) * alfa_c2a, 0, 1)
    cor = np.where(miolo[..., None] > 0.5, c, cor_c2a)
    alfa = np.where(alfa < 0.04, 0, alfa)
    return (np.dstack([cor, alfa * 255.0]) + 0.5).astype(np.uint8)


def matte_com_halo(crop: np.ndarray, furos: tuple = (), dmax: float = 110.0, t_forte: float = 80,
                   auto_furos: bool = False) -> np.ndarray:
    """Objeto de traço firme envolto em luz (lanterna, pote): o objeto sai do recorte duro e a luz, do
    cor-para-alfa sem a rampa do traço (senão a borda fica com um halo claro)."""
    objeto = matte(crop, furos=furos, auto_furos=auto_furos, t_forte=t_forte).astype(np.float32)
    c = crop.astype(np.float32)
    d = np.clip((fundo_cor(c) - c).max(axis=2), 0, 255)
    # pontos de luz soltos ficam na camada da luz; só as formas grandes são objeto
    lab, n = ndi.label(objeto[..., 3] > 96, structure=BLOCO8)
    grandes = np.nonzero(np.bincount(lab.ravel(), minlength=n + 1) >= 600)[0]
    macico = np.isin(lab, grandes[grandes > 0])
    objeto[..., 3][~ndi.binary_dilation(macico, iterations=2)] = 0
    junto = ndi.binary_dilation(macico, iterations=3)
    _, (iy, ix) = ndi.distance_transform_edt(junto, return_indices=True)
    luz = c[iy, ix]
    a1 = np.clip((np.clip((fundo_cor(c) - luz).max(axis=2), 0, 255) - 3.0) / (dmax - 3.0), 0, 1)
    a1 = np.where(a1 < 0.04, 0, a1)
    cor1 = np.clip((luz - (1 - a1[..., None]) * fundo_cor(c)) / np.maximum(a1, 0.04)[..., None], 0, 255)
    # o miolo quase branco de cada ponto de luz é luz, não fundo
    cheio = ndi.grey_closing(a1, size=(11, 11))
    cor1 = np.where((cheio - a1 > 0.08)[..., None], luz, cor1)
    a1 = cheio
    for x, y in furos:
        # o vão fechado não tem luz por baixo
        lab, _ = ndi.label(d <= t_forte, structure=CRUZ)
        if 0 <= y < lab.shape[0] and 0 <= x < lab.shape[1] and lab[y, x]:
            a1[ndi.binary_dilation(lab == lab[y, x], iterations=3)] = 0
    a2 = objeto[..., 3] / 255.0
    alfa = a2 + a1 * (1 - a2)
    cor = (objeto[..., :3] * a2[..., None] + cor1 * (a1 * (1 - a2))[..., None]) / np.maximum(alfa, 0.004)[..., None]
    return (np.dstack([np.clip(cor, 0, 255), alfa * 255.0]) + 0.5).astype(np.uint8)


# Peças sem brancos próprios: os vãos brancos cercados de tinta são fundo (personagens e cartões ficam de fora)
SEM_FUROS_AUTOMATICOS = {
    "scenery_frog_rock", "prop_crab", "scenery_monkey_toucan", "scenery_armadillo", "prop_fish", "prop_tadpole",
    "turtle_swimming", "fish_swimming", "dragonfly", "prop_dragonfly", "prop_butterfly_blue", "stamp_shell",
    "prop_station_clock_iron", "prop_station_post_clock_brown", "gauge_pressure", "medal_saci",
}
PREFIXOS_SEM_FUROS = ("card_", "host_", "pose_", "bubble_", "vfx_", "glow_", "balloon_", "shell_", "frame_",
                      "mirror_", "puddle_", "medal_", "token_",
                      "letter_gold_")    # letras douradas não têm miolo vazado; o brilho branco nelas é pintura


# Vãos de fundo cercados pelo desenho (entre asa e chapéu, degraus, alça, moldura), em px da prancha
VAOS = {
    ("mg02", "host_lala_cheer"): ((568, 226),),
    ("mg06", "host_lala_cheer"): ((1769, 185),),
    ("mg07", "host_lala_cheer_fish"): ((1770, 185),),
    ("mg07", "host_lala_dock_fishing"): ((383, 207), (437, 157), (474, 134)),
    ("mg08", "host_lala_cheer"): ((1770, 186),),
    ("mg08", "host_lala_thinking"): ((2011, 247),),
    ("mg08", "host_lala_turn_page"): ((720, 346), (780, 293)),
    ("mg09", "host_lala_cheer"): ((1770, 186),),
    ("mg10", "host_capivara_console"): ((510, 350),),
    ("mg10", "host_capivara_lever"): ((893, 378),),
    ("mg11", "pose_lala_celebrate"): ((1757, 201),),
    ("mg11", "pose_lala_point_bridge"): ((1098, 354), (1289, 371)),
    ("mg12", "frame_golden_vine_glow"): ((2494, 691),),
    ("mg12", "pose_lala_celebrate"): ((1758, 202),),
    ("mg12", "pose_lala_flip_card"): ((663, 359), (757, 328)),
    ("mg12", "pose_lala_thinking"): ((2021, 232), (2027, 196)),
    ("mg13", "pose_saci_show_scroll"): ((903, 292),),
    ("mg13", "prop_lantern_fireflies"): ((2210, 1001), (2254, 993)),
    ("mg13", "pose_saci_tip_hat"): ((2510, 308),),
    ("mg14", "host_lala_conductor_watch"): ((349, 334),),
    ("mg14", "prop_station_clock_iron"): ((1369, 969), (1371, 997), (1372, 1011), (1376, 967), (1384, 979)),
    ("mg15", "host_lala_by_ladder"): ((378, 306), (387, 235), (404, 162)),
    ("mg15", "ladder_vines_lantern"): ((204, 844), (206, 837), (246, 523)),
    ("mg15", "pose_lala_celebrate_wand"): ((1769, 189),),
    ("mg15", "pose_lala_climb"): ((808, 147), (842, 316), (874, 254), (890, 171)),
    ("mg15", "scenery_treehouse_platform"): ((622, 1115), (654, 1118), (779, 959)),
    ("medals", "medal_locked_a"): ((324, 1357),),
    ("medals", "medal_locked_e"): ((604, 1360),),
    ("medals", "medal_locked_i"): ((886, 1359),),
    ("medals", "medal_locked_o"): ((1162, 1359),),
    ("medals", "medal_locked_b"): ((1722, 1361),),
}


def furos_automaticos(nome: str) -> bool:
    return nome not in SEM_FUROS_AUTOMATICOS and not nome.startswith(PREFIXOS_SEM_FUROS)


def recortar(pr: Pranchas, chave: str, nome: str, opc: dict | None = None) -> tuple[np.ndarray, int, int]:
    """Recorte RGBA da peça `nome` (ainda no tamanho do retângulo + margem) e a origem dele na prancha."""
    opc = opc or {}
    x, y, w, h, tipo = TABELA[chave][nome]
    rgb = pr.rgb(chave)
    alfa_fonte = pr.alfa(chave)
    margem = 6
    x0, y0 = max(x - margem, 0), max(y - margem, 0)
    x1, y1 = min(x + w + margem, rgb.shape[1]), min(y + h + margem, rgb.shape[0])
    crop = rgb[y0:y1, x0:x1]
    furos = tuple((fx - x0, fy - y0) for fx, fy in (*opc.get("furos", ()), *VAOS.get((chave, nome), ())))
    if alfa_fonte is not None:
        al = alfa_fonte[y0:y1, x0:x1].copy()
        al[al < 10] = 0
        rgba = np.dstack([crop, al])
    elif tipo == "o":
        rgba = np.dstack([crop, np.full(crop.shape[:2], 255, np.uint8)])
    elif opc.get("c2a"):
        # só luz e água sobre branco: a distância do branco vira transparência
        c = crop.astype(np.float32)
        fundo = fundo_cor(c)
        alfa = np.clip((np.clip((fundo - c).max(axis=2), 0, 255) - 3.0) / (opc.get("dmax", 90.0) - 3.0), 0, 1)
        cor = np.clip((c - (1 - alfa[..., None]) * fundo) / np.maximum(alfa, 0.04)[..., None], 0, 255)
        rgba = (np.dstack([cor, np.where(alfa < 0.04, 0, alfa) * 255]) + 0.5).astype(np.uint8)
    elif opc.get("suave"):
        rgba = matte_com_halo(crop, furos, opc.get("dmax", 110.0), opc.get("t_forte", 80),
                              opc.get("auto_furos", furos_automaticos(nome)))
    elif tipo == "s":
        rgba = matte_suave(crop, furos, opc.get("dmax", 110.0), opc.get("t_forte", 40))
    else:
        rgba = matte(crop, furos=furos, auto_furos=opc.get("auto_furos", furos_automaticos(nome)),
                     t_forte=opc.get("t_forte", 40), preencher=opc.get("preencher", 0))
    rgba = rgba.copy()
    if "solido_ret" in opc:
        # miolo maciço de barras claras: os riscos de brilho brancos não podem virar buraco
        sx, sy, sw, sh, raio = opc["solido_ret"]
        forma = Image.new("L", (crop.shape[1] * 4, crop.shape[0] * 4), 0)
        ImageDraw.Draw(forma).rounded_rectangle(
            [(sx - x0) * 4, (sy - y0) * 4, (sx - x0 + sw) * 4 - 1, (sy - y0 + sh) * 4 - 1], radius=raio * 4, fill=255)
        cheio = np.asarray(forma.resize((crop.shape[1], crop.shape[0]), Image.BOX)).astype(np.float32) / 255.0
        rgba[..., :3] = np.where(cheio[..., None] > 0.5, crop, rgba[..., :3])
        rgba[..., 3] = np.maximum(rgba[..., 3], (cheio * 255.0 + 0.5).astype(np.uint8))
    # nada fora do retângulo auditado
    fora = np.ones(rgba.shape[:2], bool)
    fora[y - y0:y - y0 + h, x - x0:x - x0 + w] = False
    rgba[..., 3][fora] = 0
    # pedaços de vizinhas que entram no retângulo
    if tipo != "o" and not opc.get("sem_dono"):
        rotulo, dono = pr.rotulos(chave)
        janela = rotulo[y0:y1, x0:x1]
        alheios = [c for c in np.unique(janela) if c and dono.get(int(c), nome) != nome]
        if alheios:
            alheio = np.isin(janela, alheios)
            meu = (janela > 0) & ~alheio
            alheio = ndi.binary_dilation(alheio, iterations=3) & ~ndi.binary_dilation(meu, iterations=1)
            rgba[..., 3][alheio] = 0
    for ax, ay, aw, ah in opc.get("apagar_ret", ()):
        rgba[..., 3][max(ay - y0, 0):max(ay - y0 + ah, 0), max(ax - x0, 0):max(ax - x0 + aw, 0)] = 0
    return limpar_fiapos(rgba, opc.get("fiapo", 0.012)), x0, y0


def limpar_fiapos(rgba: np.ndarray, fracao: float) -> np.ndarray:
    """Remove fiapos pequenos encostados na borda do recorte (restos da peça ao lado)."""
    m = rgba[..., 3] > 30
    lab, n = ndi.label(m, structure=BLOCO8)
    if n < 2:
        return rgba
    area = np.bincount(lab.ravel(), minlength=n + 1)
    maior = area[1:].max()
    ys, xs = np.nonzero(rgba[..., 3] > 0)
    if ys.size == 0:
        return rgba
    topo, base, esq, dir_ = ys.min(), ys.max(), xs.min(), xs.max()
    fora = []
    for i, caixa in enumerate(ndi.find_objects(lab), 1):
        if area[i] >= maior * fracao:
            continue
        sy, sx = caixa
        if sy.start <= topo + 1 or sy.stop >= base or sx.start <= esq + 1 or sx.stop >= dir_:
            fora.append(i)
    if fora:
        halo = ndi.binary_dilation(np.isin(lab, fora), iterations=2) & ~((lab > 0) & ~np.isin(lab, fora))
        rgba = rgba.copy()
        rgba[..., 3][halo] = 0
    return rgba


# ─────────────────────────── Texto pintado ───────────────────────────

def _base_poli(h: int, w: int, grau: int) -> np.ndarray:
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float64)
    xx = xx / max(w - 1, 1) * 2 - 1
    yy = yy / max(h - 1, 1) * 2 - 1
    return np.stack([xx ** i * yy ** j for i in range(grau + 1) for j in range(grau + 1 - i)], axis=-1)


def _ajuste(base: np.ndarray, val: np.ndarray, sel: np.ndarray) -> np.ndarray:
    coef = np.linalg.lstsq(base[sel], val[sel], rcond=None)[0]
    return base @ coef


def _harmonico(rgb: np.ndarray, mascara: np.ndarray, validos: np.ndarray) -> np.ndarray:
    """Preenche a máscara com a solução de Laplace: transição lisa entre as bordas, sem passar dos valores delas."""
    h, w = mascara.shape
    idx = -np.ones((h, w), np.int64)
    ys, xs = np.nonzero(mascara)
    n = ys.size
    if n == 0:
        return rgb
    idx[ys, xs] = np.arange(n)
    linhas, colunas, valores = [], [], []
    b = np.zeros((n, 3))
    diag = np.zeros(n)
    for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
        ny, nx = ys + dy, xs + dx
        dentro = (ny >= 0) & (ny < h) & (nx >= 0) & (nx < w)
        k = np.nonzero(dentro)[0]
        viz = idx[ny[k], nx[k]]
        interno = viz >= 0
        linhas.append(k[interno])
        colunas.append(viz[interno])
        valores.append(-np.ones(interno.sum()))
        diag[k[interno]] += 1
        borda = ~interno & validos[ny[k], nx[k]]
        diag[k[borda]] += 1
        b[k[borda]] += rgb[ny[k[borda]], nx[k[borda]]]
    linhas.append(np.arange(n))
    colunas.append(np.arange(n))
    valores.append(np.maximum(diag, 1e-6))
    matriz = sparse.csc_matrix((np.concatenate(valores), (np.concatenate(linhas), np.concatenate(colunas))), (n, n))
    solucao = splu(matriz).solve(b)
    saida = rgb.copy()
    saida[ys, xs] = solucao
    return saida


def apagar_texto(rgba: np.ndarray, area: tuple, metodo: str = "harmonico", limiar: float = 40, grau: int = 3,
                 folga: int = 10, dil: int = 3, caixa_cheia: bool = False, deteccao: str = "plano",
                 poupar_azul: bool = False, poligono: tuple = ()) -> np.ndarray:
    """Some com o texto pintado dentro de `area` (coordenadas do recorte) e reconstrói o fundo.

    Detecção `plano`: o que foge da superfície polinomial do fundo. `tinta`: traços mais escuros que o entorno
    (fechamento morfológico) e tudo o que eles cercam (miolo branco de letra contornada). Preenchimento
    `harmonico`: Laplace a partir da borda da máscara. `plano`: superfície polinomial. `linhas`/`colunas`: interpola
    no sentido do veio da madeira. `caixa_cheia` reconstrói o retângulo inteiro (texto com brilho em volta);
    `poupar_azul` não mexe em pixels azulados (asa roxa junto do texto)."""
    x, y, w, h = area
    altura, largura = rgba.shape[:2]
    x0, y0 = max(x - folga, 0), max(y - folga, 0)
    x1, y1 = min(x + w + folga, largura), min(y + h + folga, altura)
    reg = rgba[y0:y1, x0:x1].astype(np.float64)
    rgb = reg[..., :3]
    opaco = ndi.binary_erosion(reg[..., 3] >= 250, iterations=1)
    miolo = np.zeros(opaco.shape, bool)
    miolo[max(y - y0 - 3, 0):y - y0 + h + 3, max(x - x0 - 3, 0):x - x0 + w + 3] = True
    base = _base_poli(y1 - y0, x1 - x0, grau)
    if caixa_cheia:
        mascara = miolo & opaco
    elif deteccao == "tinta":
        lum = rgb @ LUMA
        entorno = ndi.grey_closing(lum, size=(29, 29))
        mascara = opaco & miolo & (entorno - lum > limiar)
        azul = rgb[..., 2] > rgb[..., 0] + 6
        if poupar_azul:
            mascara &= ~azul
        mascara = ndi.binary_fill_holes(mascara)
        mascara = ndi.binary_dilation(mascara, iterations=dil) & opaco
        if poupar_azul:
            mascara &= ~azul
        if poligono:
            forma = Image.new("L", (x1 - x0, y1 - y0), 0)
            ImageDraw.Draw(forma).polygon([(px - x0, py - y0) for px, py in poligono], fill=255)
            mascara &= np.asarray(forma) > 127
    else:
        sel = opaco & ~miolo
        for _ in range(4):
            res = np.abs(rgb - _ajuste(base, rgb, sel)).max(axis=2)
            sel = opaco & (res < max(limiar * 0.6, 14)) & (~miolo | (res < 14))
        mascara = opaco & miolo & (res > limiar)
        mascara = ndi.binary_dilation(mascara, iterations=dil) & opaco
        mascara = ndi.binary_fill_holes(mascara)
    limpos = opaco & ~mascara
    if deteccao == "tinta" and not caixa_cheia:
        # a borda do preenchimento só lê a superfície: traço escuro ou asa vizinha não entram
        lum = rgb @ LUMA
        superficie = (ndi.grey_closing(lum, size=(29, 29)) - lum) <= limiar * 0.6
        if poupar_azul:
            superficie &= rgb[..., 2] <= rgb[..., 0] + 6
        limpos &= superficie
    saida = rgb.copy()
    if metodo == "harmonico":
        saida = _harmonico(rgb, mascara, limpos)
    elif metodo == "plano":
        sel = limpos.copy()
        for _ in range(3):
            pred = _ajuste(base, rgb, sel)
            res = np.abs(rgb - pred).max(axis=2)
            sel = limpos & (res < max(limiar * 0.5, 12))
        saida[mascara] = pred[mascara]
    else:
        linhas = metodo == "linhas"
        fonte = rgb if linhas else rgb.transpose(1, 0, 2)
        mk = mascara if linhas else mascara.T
        ok = limpos if linhas else limpos.T
        destino = saida if linhas else saida.transpose(1, 0, 2)
        for i in range(fonte.shape[0]):
            furo = np.nonzero(mk[i])[0]
            bons = np.nonzero(ok[i] & ~mk[i])[0]
            if furo.size and bons.size > 1:
                for canal in range(3):
                    destino[i, furo, canal] = np.interp(furo, bons, fonte[i, bons, canal])
    suave = ndi.gaussian_filter(saida, sigma=(1.0, 1.0, 0))
    borda = ndi.binary_dilation(mascara, iterations=1) & opaco
    saida[borda] = suave[borda]
    final = rgba.copy()
    final[y0:y1, x0:x1, :3] = np.clip(saida + 0.5, 0, 255).astype(np.uint8)
    return final


# ─────────────────────────── Acabamento ───────────────────────────

def aparar(rgba: np.ndarray, margem: int = 2) -> tuple[np.ndarray, int, int]:
    """Corta no alfa, deixa `margem` px e arredonda para dimensões pares. Devolve o deslocamento do corte."""
    ys, xs = np.nonzero(rgba[..., 3] > 6)
    if ys.size == 0:
        raise Lote6Error("peça vazia depois do recorte")
    y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
    corte = rgba[y0:y1, x0:x1]
    h, w = corte.shape[:2]
    extra_h, extra_w = (h + 2 * margem) % 2, (w + 2 * margem) % 2
    saida = np.pad(corte, ((margem, margem + extra_h), (margem, margem + extra_w), (0, 0)))
    return saida, int(x0) - margem, int(y0) - margem


def limpar_poeira(rgba: np.ndarray) -> np.ndarray:
    """Zera pontinhos soltos quase transparentes (ruído do JPEG no branco do fundo)."""
    alfa = rgba[..., 3]
    lab, n = ndi.label(alfa > 0, structure=BLOCO8)
    if not n:
        return rgba
    area = np.bincount(lab.ravel(), minlength=n + 1)[1:]
    maximo = np.asarray(ndi.maximum(alfa, lab, range(1, n + 1)))
    fora = np.nonzero((area < 40) & (maximo < 110))[0] + 1
    if not fora.size:
        return rgba
    saida = rgba.copy()
    saida[..., 3][np.isin(lab, fora)] = 0
    return saida


def alisar(rgba: np.ndarray, passo: int = 8) -> np.ndarray:
    """Alisa o ruído de JPEG (filtro bilateral) e arredonda cor e alfa para o PNG ficar pequeno.

    Não reamostra; o degrau de cor (8 em 255, 3 nos brilhos) some no ruído do próprio JPEG da prancha."""
    rgb = rgba[..., :3].copy()
    filtrado = cv2.bilateralFilter(rgb, 5, 18 if passo > 3 else 8, 3)
    if passo > 1:
        filtrado = np.minimum(((filtrado.astype(np.int32) + passo // 2) // passo) * passo, 255).astype(np.uint8)
    saida = rgba.copy()
    saida[..., :3] = filtrado
    if passo > 1:
        alfa = rgba[..., 3].astype(np.int32)
        parcial = (alfa > 0) & (alfa < 250)
        saida[..., 3][parcial] = np.minimum((alfa[parcial] + 4) // 8 * 8, 255).astype(np.uint8)
    saida[saida[..., 3] == 0] = 0
    return saida


def reduzir(rgba: np.ndarray, largura: int, altura: int) -> np.ndarray:
    """Redimensiona com alfa pré-multiplicado (sem franja escura ou clara)."""
    a = rgba.astype(np.float32)
    al = a[..., 3:] / 255.0
    pm = np.dstack([a[..., :3] * al, a[..., 3]])
    canais = [np.asarray(Image.fromarray(pm[..., i].astype(np.float32), "F").resize((largura, altura), Image.LANCZOS))
              for i in range(4)]
    pm = np.stack(canais, axis=-1)
    alfa = np.clip(pm[..., 3], 0, 255)
    rgb = np.where(alfa[..., None] > 0.5, pm[..., :3] / np.maximum(alfa[..., None] / 255.0, 1e-3), 0)
    saida = np.dstack([np.clip(rgb, 0, 255), alfa])
    saida[alfa < 1.5] = 0
    return (saida + 0.5).astype(np.uint8)


# ─────────────────────────── Operações nas peças (coordenadas da prancha) ───────────────────────────

def op_apagar(rgba, x0, y0, info, x, y, w, h, metodo="plano", limiar=40, **extra):
    """Apaga o texto pintado e guarda a área e a cor da tinta original para o catálogo."""
    area = (x - x0, y - y0, w, h)
    if "poligono" in extra:
        extra = {**extra, "poligono": tuple((px - x0, py - y0) for px, py in extra["poligono"])}
    antes = rgba[max(y - y0, 0):y - y0 + h, max(x - x0, 0):x - x0 + w]
    saida = apagar_texto(rgba, area, metodo, limiar, **extra)
    depois = saida[max(y - y0, 0):y - y0 + h, max(x - x0, 0):x - x0 + w]
    mudou = (np.abs(antes[..., :3].astype(int) - depois[..., :3].astype(int)).max(axis=2) > 45) & (antes[..., 3] > 250)
    info.setdefault("areas", []).append((x, y, w, h))
    if mudou.sum() > 20 and "cor_texto" not in info:
        cor = np.median(antes[..., :3][mudou], axis=0).astype(int)
        info["cor_texto"] = "#%02X%02X%02X" % tuple(int(v) for v in cor)
    return saida


def op_balao(rgba, x0, y0, info):
    """Corta o barbante (o jogo desenha o próprio fio) e marca o centro do corpo como pivô."""
    largura = (rgba[..., 3] > 128).sum(axis=1)
    cheias = np.nonzero(largura > 20)[0]
    base = int(cheias.max()) + 2
    rgba = rgba.copy()
    rgba[base:, :, 3] = 0
    topo = int(cheias.min())
    cheio = largura.max()
    no = next(i for i in range(int(np.argmax(largura)), rgba.shape[0]) if largura[i] < cheio * 0.3)
    xs = np.nonzero(rgba[int(np.argmax(largura)), :, 3] > 128)[0]
    info["pivo_prancha"] = (x0 + (xs.min() + xs.max() + 1) / 2, y0 + (topo + no) / 2)
    info["no_prancha"] = y0 + base - 4
    return rgba


def op_apagar_ret(rgba, x0, y0, info, x, y, w, h):
    rgba = rgba.copy()
    rgba[max(y - y0, 0):max(y - y0 + h, 0), max(x - x0, 0):max(x - x0 + w, 0), 3] = 0
    return rgba


def op_sombra_chao(rgba, x0, y0, info, x, y, w, h):
    """A elipse cinza-clara sob os pés vira sombra translúcida (senão é uma mancha branca em fundo escuro)."""
    saida = rgba.copy()
    reg = saida[y - y0:y - y0 + h, x - x0:x - x0 + w]
    rgb = reg[..., :3].astype(float)
    lum = rgb @ LUMA
    neutro = (rgb.max(axis=2) - rgb.min(axis=2) < 22) & (lum > 180) & (reg[..., 3] > 0)
    neutro = ndi.binary_opening(neutro, iterations=1)
    cobre = ndi.binary_dilation(neutro, iterations=2) & (lum > 150) & (rgb.max(axis=2) - rgb.min(axis=2) < 30)
    cheia = ndi.gaussian_filter(neutro.astype(float), 1.2)
    reg[..., :3][cobre] = (46, 30, 22)
    reg[..., 3][cobre] = np.clip(cheia[cobre] * 72, 0, 255).astype(np.uint8)
    return saida


def op_cascalho(rgba, x0, y0, info, *faixas):
    """Tira o leito claro de brita dentro das faixas (linhas da prancha) e escurece a borda que sobra."""
    saida = rgba.copy()
    rgb = saida[..., :3].astype(float)
    lum = rgb @ LUMA
    sat = rgb.max(axis=2) - rgb.min(axis=2)
    faixa = np.zeros(lum.shape, bool)
    for ya, yb in faixas:
        faixa[max(ya - y0, 0):max(yb - y0, 0)] = True
    claro = faixa & (lum > 140) & (sat < 62)
    vazio = saida[..., 3] == 0
    lab, _ = ndi.label(claro | vazio)
    fora = claro & np.isin(lab, np.unique(lab[vazio]))  # só o que encosta no vazio: rebites ficam
    saida[..., 3][fora] = 0
    borda = faixa & (saida[..., 3] > 0) & ndi.binary_dilation(saida[..., 3] == 0, iterations=2) & (lum > 80) & (sat < 75)
    saida[..., 3][borda] = (saida[..., 3][borda] * np.clip((190.0 - lum[borda]) / 110.0, 0, 1)).astype(np.uint8)
    saida[..., :3][borda] = (72, 44, 30)
    return saida


def op_migalhas(rgba, x0, y0, info, area_minima):
    """Solta do desenho as pedrinhas e restos isolados menores que a área dada (ex.: brita do leito do trilho)."""
    saida = rgba.copy()
    lab, n = ndi.label(saida[..., 3] > 40, structure=CRUZ)
    if n:
        area = np.bincount(lab.ravel(), minlength=n + 1)
        grandes = (area[lab] >= area_minima) & (lab > 0)
        saida[..., 3][~ndi.binary_dilation(grandes, iterations=1)] = 0
    return saida


def op_quadrinho(rgba, x0, y0, info, x, y, w, h, raio=14, contorno=(96, 52, 26)):
    """Remove o quadrinho com figura sobreposto ao peixe e fecha o corte com o traço marrom do desenho."""
    mascara = Image.new("L", (rgba.shape[1], rgba.shape[0]), 0)
    ImageDraw.Draw(mascara).rounded_rectangle((x - x0, y - y0, x - x0 + w, y - y0 + h), raio, fill=255)
    fora = np.asarray(mascara) > 127
    saida = rgba.copy()
    antes = saida[..., 3] > 128
    saida[..., 3][fora] = 0
    corte = antes & ~fora & ndi.binary_dilation(fora, iterations=4)
    traco = ndi.gaussian_filter(corte.astype(float), 0.7)
    peso = np.clip(traco * 1.6, 0, 1)[..., None] * (saida[..., 3:] > 0)
    saida[..., :3] = (saida[..., :3] * (1 - peso) + np.array(contorno) * peso + 0.5).astype(np.uint8)
    return limpar_fiapos(saida, 0.05)


def op_cortar_poligono(rgba, x0, y0, info, *pontos, contorno=(96, 52, 26)):
    """Tira o que está dentro do polígono (coordenadas da prancha) e fecha o corte com o traço do desenho."""
    mascara = Image.new("L", (rgba.shape[1], rgba.shape[0]), 0)
    ImageDraw.Draw(mascara).polygon([(px - x0, py - y0) for px, py in pontos], fill=255)
    fora = np.asarray(mascara) > 127
    saida = rgba.copy()
    antes = saida[..., 3] > 128
    saida[..., 3][fora] = 0
    corte = antes & ~fora & ndi.binary_dilation(fora, iterations=4)
    traco = ndi.gaussian_filter(corte.astype(float), 0.7)
    peso = np.clip(traco * 1.6, 0, 1)[..., None] * (saida[..., 3:] > 0)
    saida[..., :3] = (saida[..., :3] * (1 - peso) + np.array(contorno) * peso + 0.5).astype(np.uint8)
    return limpar_fiapos(saida, 0.05)


def op_espelhar_canto(rgba, x0, y0, info, x, y, w, h, pena=4):
    """Reconstrói o canto tapado pelo quadrinho espelhando o canto oposto da moldura.

    O eixo do espelho é o que melhor casa a moldura logo acima do canto (ela continua sem degrau); as bordas de cima
    e da esquerda do trecho copiado se misturam com o original em `pena` pixels."""
    alfa = rgba[..., 3] > 128
    linhas = slice(max(y - y0 - 30, 0), max(y - y0 - 3, 0))
    colunas = np.arange(max(x - x0 + w - 44, 0), min(x - x0 + w, rgba.shape[1]))
    meios = []
    for linha in range(linhas.start, linhas.stop):
        cheias = np.nonzero(alfa[linha])[0]
        if cheias.size:
            meios.append((cheias.min() + cheias.max()) / 2.0)
    base = float(np.median(meios))
    trecho = rgba[linhas].astype(np.float32)

    def erro(eixo: float) -> float:
        origens = np.rint(2 * eixo - colunas).astype(int)
        validas = (origens >= 0) & (origens < rgba.shape[1])
        return float(np.abs(trecho[:, colunas[validas]] - trecho[:, origens[validas]]).mean())

    eixo = min((base + passo / 2 for passo in range(-10, 11)), key=erro)
    saida = rgba.astype(np.float32)
    for cy in range(max(y - y0, 0), min(y - y0 + h, saida.shape[0])):
        for cx in range(max(x - x0, 0), min(x - x0 + w, saida.shape[1])):
            origem = int(round(2 * eixo - cx))
            copia = saida.dtype.type(0) if not 0 <= origem < rgba.shape[1] else rgba[cy, origem].astype(np.float32)
            peso = min(1.0, (cx - (x - x0) + 1) / pena, (cy - (y - y0) + 1) / pena)
            saida[cy, cx] = saida[cy, cx] * (1 - peso) + copia * peso
    return (saida + 0.5).astype(np.uint8)


def op_face_lisa(rgba, x0, y0, info, x, y, w, h, ax, ay, aw, ah, raio=10):
    """Apaga tudo o que há no miolo do cartão: ajusta a cor do papel (amostra ax..ah) e preenche o retângulo."""
    rgb = rgba[..., :3].astype(float)
    amostra = rgb[ay - y0:ay - y0 + ah, ax - x0:ax - x0 + aw].reshape(-1, 3)
    papel = np.median(amostra, axis=0)
    parecido = (np.abs(rgb - papel).max(axis=2) < 22) & (rgba[..., 3] > 250)
    mascara = Image.new("L", (rgba.shape[1], rgba.shape[0]), 0)
    ImageDraw.Draw(mascara).rounded_rectangle((x - x0, y - y0, x - x0 + w, y - y0 + h), raio, fill=255)
    miolo = np.asarray(mascara).astype(float) / 255.0
    base = _base_poli(rgba.shape[0], rgba.shape[1], 2)
    pred = _ajuste(base, rgb, parecido)
    miolo = ndi.gaussian_filter(miolo, 1.5)[..., None]
    saida = rgba.copy()
    saida[..., :3] = np.clip(rgb * (1 - miolo) + pred * miolo + 0.5, 0, 255).astype(np.uint8)
    info.setdefault("areas", []).append((x, y, w, h))
    return saida


def op_girar(rgba, x0, y0, info):
    info["girado"] = True
    return np.rot90(rgba, k=1).copy()


def op_tinta(rgba, x0, y0, info, matiz, saturacao=1.0, valor=1.0):
    """Recolore o corpo (matiz em graus), preservando olho branco, traço escuro e sombreado."""
    hsv = np.asarray(Image.fromarray(rgba[..., :3], "RGB").convert("HSV")).astype(np.float32)
    h, sat, val = hsv[..., 0], hsv[..., 1], hsv[..., 2]
    corpo = np.clip((sat - 40) / 40.0, 0, 1) * np.clip((val - 120) / 60.0, 0, 1)
    ref_s = np.median(sat[corpo > 0.9])
    novo_h = np.full_like(h, matiz * 255.0 / 360.0)
    novo_s = np.clip(sat / ref_s * 165 * saturacao, 0, 235)
    novo_v = np.clip(val * valor, 0, 255)
    novo = np.dstack([novo_h, novo_s, novo_v]).astype(np.uint8)
    cor = np.asarray(Image.fromarray(novo, "HSV").convert("RGB")).astype(np.float32)
    saida = rgba.copy()
    saida[..., :3] = np.clip(rgba[..., :3] * (1 - corpo[..., None]) + cor * corpo[..., None] + 0.5, 0, 255)
    return saida


OPERACOES = {
    "apagar": op_apagar, "balao": op_balao, "apagar_ret": op_apagar_ret, "sombra_chao": op_sombra_chao,
    "migalhas": op_migalhas, "cascalho": op_cascalho,
    "quadrinho": op_quadrinho, "cortar_poligono": op_cortar_poligono, "espelhar_canto": op_espelhar_canto, "face_lisa": op_face_lisa, "girar": op_girar,
    "tinta": op_tinta,
}


# ─────────────────────────── Peças empacotadas por minijogo ───────────────────────────

@dataclass
class Peca:
    id: str
    origem: str
    papel: str
    desc: str
    ops: tuple = ()
    pivo: str = ""
    opc: dict = field(default_factory=dict)


def P(ident: str, origem: str, papel: str, desc: str, *ops: tuple, pivo: str = "", **opc: object) -> Peca:
    if not pivo:
        pivo = "centro" if papel in ("alvo", "vfx") else "base"
    return Peca(ident, origem, papel, desc, ops, pivo, opc)


# O quadrinho tapa parte da barbatana de baixo: o corte segue a barriga e poupa a ponta da cauda
CORTE_DO_PEIXE = ("cortar_poligono", (1248, 718), (1292, 693), (1301, 697), (1335, 697), (1338, 700), (1346, 700),
                  (1348, 697), (1372, 697), (1372, 800), (1248, 800))

# Texto escuro (ou contorno escuro de letra clara) sobre superfície lisa
TINTA = {"deteccao": "tinta", "dil": 4}


def _balao(ident: str, origem: str, cor: str, x: int, y: int, w: int, h: int) -> Peca:
    return P(ident, origem, "alvo", f"balão {cor} sem letra (o jogo escreve a letra; o fio é desenhado pelo jogo)",
             ("apagar", x, y, w, h, "harmonico", 26, TINTA), ("balao",), pivo="balao")


def _circulo(cx: float, cy: float, r: float) -> tuple:
    return tuple((round(cx + r * math.cos(math.radians(a))), round(cy + r * math.sin(math.radians(a))))
                 for a in range(0, 360, 10))


def _folha_silaba(ident: str, origem: str, cor: str, cx: int, cy: int, x: int, y: int, w: int, h: int) -> Peca:
    return P(ident, origem, "alvo", f"{cor} com etiqueta redonda em branco para a sílaba",
             ("apagar", x, y, w, h, "harmonico", 30, {**TINTA, "poligono": _circulo(cx, cy, 47)}))


def _bolha(ident: str, origem: str, cor: str, x: int, y: int, w: int, h: int) -> Peca:
    return P(ident, origem, "alvo", f"bolha {cor} sem sílaba", ("apagar", x, y, w, h, "plano", 26, {"dil": 4}))


def _carta(ident: str, origem: str, desc: str, x: int, y: int, w: int, h: int) -> Peca:
    return P(ident, origem, "alvo", desc, ("apagar", x, y, w, h, "plano", 34))


PECAS: dict[str, list[Peca]] = {
    "mg_01": [
        _balao("mg_01_balloon_red", "balloon_a", "vermelho", 152, 475, 104, 120),
        _balao("mg_01_balloon_orange", "balloon_e", "laranja", 447, 477, 84, 116),
        _balao("mg_01_balloon_yellow", "balloon_i", "amarelo", 741, 478, 66, 116),
        _balao("mg_01_balloon_green", "balloon_o", "verde", 1007, 476, 105, 119),
        _balao("mg_01_balloon_blue", "balloon_u", "azul", 1295, 477, 99, 116),
        _balao("mg_01_balloon_purple", "balloon_b", "roxo", 1586, 476, 91, 116),
        _balao("mg_01_balloon_pink", "balloon_m", "rosa", 1853, 477, 120, 114),
        P("mg_01_host_lala_fly", "host_lala_fly", "host", "Lalá voando de asas abertas"),
        P("mg_01_pose_lala_celebrate", "pose_lala_celebrate", "pose", "Lalá comemorando (acerto)"),
        P("mg_01_pose_lala_surprised", "pose_lala_surprised", "pose", "Lalá preocupada (tentar de novo)"),
        P("mg_01_prop_sign_hanging", "prop_sign_hanging", "prop", "placa de madeira pendurada, em branco"),
        P("mg_01_prop_balloon_basket", "prop_balloon_basket", "prop", "cesto de balões e carretel"),
        P("mg_01_prop_crab", "prop_crab", "prop", "caranguejo de óculos"),
        P("mg_01_scenery_sandcastle", "scenery_sandcastle", "cenario", "castelo de areia com bandeira"),
        P("mg_01_vfx_balloon_pop", "vfx_balloon_pop", "vfx", "estouro de balão com estrelas"),
        P("mg_01_vfx_balloon_scraps", "vfx_balloon_scraps", "vfx", "retalhos de balão voando"),
    ],
    "mg_02": [
        _folha_silaba("mg_02_fruit_cashew_red", "fruit_cashew_red", "caju vermelho", 308, 638, 270, 610, 78, 57),
        _folha_silaba("mg_02_fruit_cashew_yellow", "fruit_cashew_yellow", "caju amarelo", 2537, 637, 2498, 611, 77, 57),
        _folha_silaba("mg_02_fruit_mango", "fruit_mango", "manga", 1251, 659, 1209, 630, 86, 57),
        _folha_silaba("mg_02_fruit_guava", "fruit_guava", "goiaba", 1581, 664, 1543, 635, 77, 55),
        P("mg_02_host_lala_cheer", "host_lala_cheer", "host", "Lalá de asas abertas, animada"),
        P("mg_02_pose_lala_fruit_basket", "pose_lala_fruit_basket", "pose", "Lalá com o cesto de cajus (colheita)"),
        P("mg_02_pose_lala_surprised_drop", "pose_lala_surprised_drop", "pose", "Lalá surpresa (tentar de novo)"),
        P("mg_02_prop_cashew_basket", "prop_cashew_basket", "prop", "cesto de vime com cajus"),
        P("mg_02_prop_sign_hanging", "prop_sign_hanging", "prop", "placa pendurada em branco (dica/áudio)"),
        P("mg_02_prop_ladder", "prop_ladder", "prop", "escada de colheita"),
        P("mg_02_prop_cashew_crates", "prop_cashew_crates", "prop", "caixotes de caju"),
        P("mg_02_scenery_branch_flowering", "scenery_branch_flowering", "cenario", "galho de cajueiro florido"),
        P("mg_02_vfx_juice_splash", "vfx_juice_splash", "vfx", "respingo de suco"),
        P("mg_02_vfx_leaves_twig_fall", "vfx_leaves_twig_fall", "vfx", "folhas e graveto caindo"),
        P("mg_02_vfx_sparkles", "vfx_sparkles", "vfx", "brilhos dourados"),
    ],
    "mg_03": [
        P("mg_03_tile_wood", "tile_ma", "alvo", "bloco de madeira sem sílaba",
          ("apagar", 130, 640, 173, 102, "linhas", 40)),
        P("mg_03_tile_highlight", "tile_ca_highlight", "alvo", "bloco destacado (dourado) sem sílaba",
          ("apagar", 421, 638, 155, 103, "linhas", 40, {"caixa_cheia": True})),
        P("mg_03_tile_selected", "tile_co_selected", "alvo", "bloco selecionado (laranja) sem sílaba",
          ("apagar", 701, 640, 155, 102, "linhas", 40)),
        P("mg_03_tile_correct", "tile_pa_correct", "alvo", "bloco certo (verde com estrela) sem sílaba",
          ("apagar", 991, 640, 145, 102, "plano", 40)),
        P("mg_03_tile_slot", "tile_blank_slot", "alvo", "encaixe vazio de bloco"),
        P("mg_03_prop_locomotive", "prop_locomotive", "prop", "maria-fumaça (puxa à direita)",
          ("apagar_ret", 568, 738, 20, 86)),
        P("mg_03_prop_tender", "prop_tender", "prop", "tênder de carvão"),
        P("mg_03_prop_wagon", "wagon_1", "prop", "vagão de carga com placa em branco",
          ("apagar", 1033, 278, 37, 78, "harmonico", 30, TINTA)),
        P("mg_03_prop_signal_post", "prop_signal_post", "prop", "poste de sinal"),
        P("mg_03_prop_bell_post", "prop_bell_post", "prop", "sino da estação"),
        P("mg_03_scenery_track", "scenery_track_straight", "cenario", "trilho reto"),
        P("mg_03_scenery_bunting", "scenery_bunting_a", "cenario", "bandeirinhas de festa"),
        P("mg_03_scenery_lanterns", "scenery_lanterns", "cenario", "lanternas juninas"),
        P("mg_03_scenery_campfire", "scenery_campfire", "cenario", "fogueira"),
        P("mg_03_vfx_smoke_puff_big", "vfx_smoke_puff_big", "vfx", "baforada grande de vapor", preencher=3),
        P("mg_03_vfx_smoke_puff_small", "vfx_smoke_puff_small", "vfx", "baforada pequena de vapor", preencher=3),
        P("mg_03_vfx_confetti_burst", "vfx_confetti_burst", "vfx", "explosão de confete"),
    ],
    "mg_04": [
        P("mg_04_host_frog_lilypad", "host_frog_lilypad", "host", "sapo de chapéu sentado na vitória-régia"),
        P("mg_04_pose_frog_jump", "pose_frog_jump", "pose", "sapo saltando"),
        P("mg_04_pose_frog_land_splash", "pose_frog_land_splash", "pose", "sapo pousando com respingo",
          furos=((1610, 327),)),
        P("mg_04_pose_frog_sad", "pose_frog_sad", "pose", "sapo chateado (tentar de novo)"),
        P("mg_04_lilypad_word", "lilypad_word_sapo", "alvo", "vitória-régia com disco de madeira em branco",
          ("apagar", 159, 591, 121, 47, "harmonico", 30,
           {**TINTA, "poligono": ((163, 592), (276, 592), (281, 600), (281, 628), (276, 637), (163, 637),
                                  (159, 628), (159, 600))})),
        P("mg_04_lilypad_blank", "lilypad_blank", "alvo", "vitória-régia vazia (ponto de partida)"),
        P("mg_04_sign_syllable", "sign_syllable_sa", "alvo", "placa de papel em boia, sem sílaba",
          ("apagar", 1410, 592, 96, 53, "plano", 34)),
        P("mg_04_scenery_water_lilies", "scenery_water_lilies", "cenario", "flores de vitória-régia"),
        P("mg_04_scenery_cattails", "scenery_cattails", "cenario", "taboas e margem"),
        P("mg_04_prop_dragonfly", "prop_dragonfly", "prop", "libélula", pivo="centro"),
        P("mg_04_vfx_ripple", "vfx_ripple_medium", "vfx", "ondinhas na água", c2a=True),
        P("mg_04_vfx_splash_crown", "vfx_splash_crown_a", "vfx", "coroa de respingo"),
        P("mg_04_vfx_sparkles", "vfx_sparkles", "vfx", "brilhos dourados"),
    ],
    "mg_05": [
        P("mg_05_host_boi_stand", "host_boi_stand", "host", "Boi-Bumbá parado"),
        P("mg_05_pose_boi_bow", "pose_boi_bow", "pose", "Boi abaixando a cabeça na batida"),
        P("mg_05_pose_boi_jump", "pose_boi_jump", "pose", "Boi empinando e dançando"),
        P("mg_05_pose_lala_maracas", "pose_lala_maracas", "pose", "Lalá com maracás"),
        P("mg_05_pose_lala_celebrate", "pose_lala_celebrate", "pose", "Lalá comemorando"),
        P("mg_05_drum_big", "drum_big", "alvo", "tambor grande (tocar)"),
        P("mg_05_drum_num_1", "drum_num_1", "alvo", "tambor com o número 1"),
        P("mg_05_drum_num_2", "drum_num_2", "alvo", "tambor com o número 2"),
        P("mg_05_drum_num_3", "drum_num_3", "alvo", "tambor com o número 3"),
        P("mg_05_drum_num_4", "drum_num_4", "alvo", "tambor com o número 4"),
        P("mg_05_drum_num_5", "drum_num_5", "alvo", "tambor com o número 5"),
        P("mg_05_drum_syllable", "drum_syllable_boi", "alvo", "tamborzinho sem sílaba",
          ("apagar", 1895, 569, 82, 46, "plano", 34)),
        P("mg_05_scenery_arch_festive", "scenery_arch_festive", "cenario", "arco de bambu com bandeirinhas"),
        P("mg_05_scenery_banner_poles", "scenery_banner_poles", "cenario", "mastros com fitas"),
        P("mg_05_prop_drumsticks", "prop_drumsticks", "prop", "baquetas"),
        P("mg_05_vfx_drum_hit", "vfx_drum_hit", "vfx", "impacto da baqueta"),
        P("mg_05_vfx_note_gold", "vfx_note_gold", "vfx", "nota musical dourada"),
        P("mg_05_vfx_note_purple", "vfx_note_purple", "vfx", "nota musical roxa"),
        P("mg_05_vfx_sound_ring", "vfx_sound_ring_small", "vfx", "anéis de som"),
    ],
    "mg_06": [
        P("mg_06_host_lala_magnifier", "host_lala_magnifier", "host", "Lalá com lupa sobre um bloco na água",
          ("apagar", 884, 355, 102, 48, "harmonico", 30,
           {"deteccao": "tinta", "dil": 3,
            "poligono": ((891, 362), (901, 358), (985, 377), (983, 390), (952, 401), (913, 400), (890, 388))})),
        P("mg_06_pose_lala_cheer", "host_lala_cheer", "pose", "Lalá comemorando (acerto)"),
        P("mg_06_pose_lala_confused", "host_lala_confused_tile", "pose", "Lalá coçando a cabeça (tentar de novo)",
          ("apagar", 1968, 250, 62, 68, "harmonico", 30, {"deteccao": "tinta", "dil": 3, "poupar_azul": True})),
        P("mg_06_tile_lilypad", "tile_b_lilypad", "alvo", "bloco em branco sobre vitória-régia",
          ("apagar", 1184, 589, 70, 98, "plano", 34)),
        P("mg_06_card_blank", "card_b_bola", "alvo", "cartão de letra em branco (moldura com folhas)",
          ("apagar", 136, 723, 74, 27, "harmonico", 30, TINTA), ("espelhar_canto", 210, 690, 104, 104),
          ("apagar", 144, 566, 90, 132, "harmonico", 30, TINTA)),
        P("mg_06_mirror_lilypad", "mirror_lilypad", "prop", "espelho oval na vitória-régia"),
        P("mg_06_mirror_standing", "mirror_standing", "prop", "espelho de pé no toco"),
        P("mg_06_scenery_reeds_lotus", "scenery_reeds_lotus", "cenario", "taboas e lótus"),
        P("mg_06_prop_dragonfly", "dragonfly", "prop", "libélula azul", pivo="centro"),
        P("mg_06_prop_fish", "fish_swimming", "prop", "peixe azul nadando", pivo="centro"),
        P("mg_06_prop_turtle", "turtle_swimming", "prop", "tartaruga", pivo="centro"),
        P("mg_06_vfx_ripple", "vfx_ripple_medium", "vfx", "ondinhas na água", c2a=True),
        P("mg_06_vfx_sparkle_star", "vfx_sparkle_star", "vfx", "estrela de brilho"),
        P("mg_06_vfx_splash_crown", "vfx_splash_crown", "vfx", "coroa de respingo"),
    ],
    "mg_07": [
        P("mg_07_fish", "fish_casa", "alvo", "peixe sem palavra (cor original)",
          CORTE_DO_PEIXE, ("apagar", 1183, 639, 97, 35, "harmonico", 30, TINTA)),
    ] + [
        P(f"mg_07_fish_{nome}", "fish_casa", "alvo", f"peixe sem palavra, recolorido ({nome})",
          CORTE_DO_PEIXE, ("apagar", 1183, 639, 97, 35, "harmonico", 30, TINTA),
          ("tinta", matiz, sat, val))
        for nome, matiz, sat, val in (("coral", 346, 1.0, 1.0), ("tangerine", 26, 1.15, 1.0), ("teal", 174, 1.0, 0.86),
                                      ("lilac", 256, 0.82, 0.95), ("emerald", 134, 0.9, 0.86))
    ] + [
        P("mg_07_card_blank", "card_pato", "alvo", "cartão pendurado com o peixe, sem palavra",
          ("apagar", 136, 722, 76, 29, "harmonico", 30, TINTA), ("espelhar_canto", 210, 690, 104, 104)),
        P("mg_07_host_lala_dock_fishing", "host_lala_dock_fishing", "host", "Lalá pescando no trapiche"),
        P("mg_07_pose_lala_cheer_fish", "host_lala_cheer_fish", "pose", "Lalá comemorando com o peixe"),
        P("mg_07_pose_lala_surprised", "host_lala_surprised_fish", "pose", "Lalá surpresa (tentar de novo)"),
        P("mg_07_prop_fishing_rod", "fishing_rod", "prop", "vara de bambu com molinete"),
        P("mg_07_prop_bobber", "bobber_line", "prop", "boia na linha", pivo="centro"),
        P("mg_07_prop_hook", "hook_worm", "prop", "anzol com minhoca", pivo="centro"),
        P("mg_07_prop_bucket_fish", "bucket_fish", "prop", "balde de peixes"),
        P("mg_07_scenery_dock", "dock_wooden", "cenario", "trapiche de madeira"),
        P("mg_07_scenery_bunting", "bunting_lanterns", "cenario", "bandeirinhas e balões juninos"),
        P("mg_07_scenery_pond_reeds", "pond_reeds", "cenario", "lagoa com taboas"),
        P("mg_07_vfx_bobber_splash", "vfx_bobber_splash", "vfx", "boia batendo na água"),
        P("mg_07_vfx_bubbles", "vfx_bubbles", "vfx", "bolhas"),
        P("mg_07_vfx_splash_crown", "vfx_splash_crown", "vfx", "coroa de respingo"),
    ],
    "mg_08": [
        P("mg_08_host_lala_reading", "host_lala_reading", "host", "Lalá de óculos lendo"),
        P("mg_08_pose_lala_turn_page", "host_lala_turn_page", "pose", "Lalá virando a página"),
        P("mg_08_pose_lala_cheer", "host_lala_cheer", "pose", "Lalá comemorando"),
        P("mg_08_pose_lala_thinking", "host_lala_thinking", "pose", "Lalá pensando (tentar de novo)"),
        _carta("mg_08_card_sapo", "card_sapo", "cartão-figura sapo, sem palavra", 1502, 728, 106, 35),
        _carta("mg_08_card_gato", "card_gato", "cartão-figura gato, sem palavra", 1723, 728, 106, 35),
        _carta("mg_08_card_bola", "card_bola", "cartão-figura bola, sem palavra", 1946, 728, 105, 35),
        _carta("mg_08_card_casa", "card_casa", "cartão-figura casa, sem palavra", 2167, 728, 105, 35),
        P("mg_08_card_blank", "card_sapo", "alvo", "cartão totalmente em branco",
          ("face_lisa", 1467, 541, 178, 230, 1470, 728, 24, 30)),
        P("mg_08_prop_highlight_yellow", "highlight_bar_yellow", "prop", "barra marca-texto amarela", pivo="centro",
          solido_ret=(1167, 548, 222, 53, 7)),
        P("mg_08_prop_highlight_blue", "highlight_bar_blue", "prop", "barra marca-texto azul", pivo="centro",
          solido_ret=(1167, 633, 222, 53, 7)),
        P("mg_08_prop_highlight_green", "highlight_bar_green", "prop", "barra marca-texto verde", pivo="centro",
          solido_ret=(1167, 719, 222, 52, 7)),
        P("mg_08_prop_lantern", "lantern_hanging", "prop", "lanterna acesa no poste", suave=True, t_forte=80,
          furos=((992, 949), (907, 967))),
        P("mg_08_prop_jar_fireflies", "jar_fireflies", "prop", "pote de vaga-lumes", suave=True, t_forte=80),
        P("mg_08_prop_books_stack", "books_stack", "prop", "pilha de livros"),
        P("mg_08_vfx_page_turn_a", "vfx_page_turn_a", "vfx", "página virando (quadro 1)"),
        P("mg_08_vfx_page_turn_b", "vfx_page_turn_b", "vfx", "página virando (quadro 2)"),
        P("mg_08_vfx_sparkle_burst", "vfx_sparkle_burst", "vfx", "explosão de brilhos"),
        P("mg_08_vfx_fireflies_glow", "vfx_fireflies_glow", "vfx", "vaga-lumes brilhando"),
    ],
    "mg_09": [
        P("mg_09_host_lala_drawing", "host_lala_drawing", "host", "Lalá riscando a areia"),
        P("mg_09_pose_lala_point", "host_lala_point", "pose", "Lalá mostrando com a asa"),
        P("mg_09_pose_lala_cheer", "host_lala_cheer", "pose", "Lalá comemorando"),
        P("mg_09_pose_lala_thinking", "host_lala_thinking", "pose", "Lalá pensando"),
        P("mg_09_tile_blank", "tile_letter_a", "alvo", "plaquinha de madeira sem letra nem guias",
          ("apagar", 746, 582, 148, 177, "plano", 26, {"caixa_cheia": True, "grau": 2})),
        P("mg_09_token_number_1", "token_number_1", "alvo", "ficha com o número 1 (ordem dos traços)"),
        P("mg_09_token_number_2", "token_number_2", "alvo", "ficha com o número 2"),
        P("mg_09_token_number_3", "token_number_3", "alvo", "ficha com o número 3"),
        P("mg_09_prop_rake", "rake_wood", "prop", "rastelo de madeira"),
        P("mg_09_prop_stick", "stick_stylus", "prop", "graveto de desenhar"),
        P("mg_09_prop_bucket_tools", "bucket_sand_tools", "prop", "balde com brinquedos de areia"),
        P("mg_09_prop_starfish", "starfish", "prop", "estrela-do-mar", pivo="centro"),
        P("mg_09_prop_shell_pink", "shell_pink_scallop", "prop", "concha rosa", pivo="centro"),
        P("mg_09_prop_shell_orange", "shell_orange_conch", "prop", "concha laranja", pivo="centro"),
        P("mg_09_vfx_sand_splash_small", "vfx_sand_splash_small", "vfx", "areia espirrando (pequeno)"),
        P("mg_09_vfx_sand_splash_big", "vfx_sand_splash_big", "vfx", "areia espirrando (grande)"),
        P("mg_09_vfx_sparkle_stars", "vfx_sparkle_stars", "vfx", "estrelinhas douradas"),
    ],
    "mg_10": [
        P("mg_10_host_capivara_console", "host_capivara_console", "host", "capivara no painel de controle"),
        P("mg_10_pose_capivara_lever", "host_capivara_lever", "pose", "capivara puxando a alavanca"),
        P("mg_10_pose_capivara_listen", "host_capivara_listen", "pose", "capivara escutando"),
        P("mg_10_pose_capivara_cheer", "host_capivara_cheer", "pose", "capivara comemorando"),
        P("mg_10_pose_capivara_thinking", "host_capivara_thinking", "pose", "capivara pensando"),
        _bolha("mg_10_bubble_blue", "bubble_ma", "azul", 111, 657, 155, 89),
        _bolha("mg_10_bubble_orange", "bubble_ca", "laranja", 367, 657, 139, 89),
        _bolha("mg_10_bubble_yellow", "bubble_co", "amarela", 612, 657, 141, 91),
        _bolha("mg_10_bubble_green", "bubble_pa", "verde", 867, 657, 129, 91),
        _bolha("mg_10_bubble_purple", "bubble_la", "roxa", 1114, 657, 128, 90),
        _bolha("mg_10_bubble_pink", "bubble_ba", "rosa", 1359, 657, 135, 90),
        P("mg_10_button_juntar", "button_juntar", "alvo", "placa de botão em branco (sino/juntar)",
          ("apagar", 2108, 677, 184, 44, "linhas", 30, {"dil": 4})),
        _carta("mg_10_card_macaco", "card_macaco", "cartão-figura macaco, sem palavra", 1865, 1105, 180, 32),
        _carta("mg_10_card_sapato", "card_sapato", "cartão-figura sapato, sem palavra", 2124, 1105, 130, 32),
        P("mg_10_prop_gauge", "gauge_pressure", "prop", "manômetro"),
        P("mg_10_prop_gears", "gears_brass", "prop", "engrenagens de latão", pivo="centro"),
        P("mg_10_prop_horn_funnel", "horn_funnel_up", "prop", "funil de latão"),
        P("mg_10_prop_valve", "valve_wheel", "prop", "registro vermelho", pivo="centro"),
        P("mg_10_scenery_pipes", "pipes_assembly", "cenario", "conjunto de canos de cobre",
          ("apagar_ret", 353, 889, 1, 1)),
        P("mg_10_vfx_steam_puff", "vfx_steam_puff_large", "vfx", "vapor saindo do cano", pivo="base"),
        P("mg_10_vfx_pop_ring", "vfx_pop_ring", "vfx", "bolha estourando"),
        P("mg_10_vfx_sound_waves", "vfx_sound_waves", "vfx", "ondas de som"),
    ],
    "mg_11": [
        P("mg_11_host_lala_on_post", "host_lala_on_post", "host", "Lalá no poste com corda"),
        P("mg_11_pose_lala_point_bridge", "pose_lala_point_bridge", "pose", "Lalá apontando o vão da ponte"),
        P("mg_11_pose_lala_celebrate", "pose_lala_celebrate", "pose", "Lalá comemorando"),
        P("mg_11_pose_lala_wobble", "pose_lala_wobble", "pose", "Lalá desequilibrada (tentar de novo)"),
        P("mg_11_plank", "tile_syllable_ba", "alvo", "tábua em pé sem sílaba",
          ("apagar", 1046, 654, 90, 67, "colunas", 34)),
        P("mg_11_plank_horizontal", "tile_syllable_ba", "alvo", "a mesma tábua deitada (vão e opções)",
          ("apagar", 1046, 654, 90, 67, "colunas", 34), ("girar",)),
        P("mg_11_slot_gap_glow", "slot_bridge_gap_glow", "alvo", "vão da ponte com brilho (lacuna)"),
        P("mg_11_post_left", "post_anchor_left", "prop", "poste da margem esquerda"),
        P("mg_11_post_right", "post_anchor_right", "prop", "poste da margem direita"),
        P("mg_11_rope_straight", "rope_straight", "prop", "corda esticada", pivo="centro"),
        P("mg_11_rope_sag", "rope_sag_loops", "prop", "corda frouxa", pivo="centro"),
        P("mg_11_medal_banana", "medal_banana", "prop", "medalhão com bananas (figura de exemplo)", pivo="centro"),
        P("mg_11_scenery_frog_rock", "scenery_frog_rock", "cenario", "sapo na pedra"),
        P("mg_11_scenery_cattails_lilies", "scenery_cattails_lilies", "cenario", "taboas e vitórias-régias"),
        P("mg_11_scenery_rocks_grass", "scenery_rocks_grass", "cenario", "pedras na areia"),
        P("mg_11_vfx_water_splash", "vfx_water_splash", "vfx", "respingo"),
        P("mg_11_vfx_ripple", "vfx_ripple_medium", "vfx", "ondinhas na água", c2a=True),
        P("mg_11_vfx_sparkle_burst", "vfx_sparkle_burst", "vfx", "explosão de brilhos"),
    ],
    "mg_12": [
        P("mg_12_pose_lala_flip_card", "pose_lala_flip_card", "host", "Lalá virando um cartão"),
        P("mg_12_pose_lala_celebrate", "pose_lala_celebrate", "pose", "Lalá comemorando"),
        P("mg_12_pose_lala_thinking", "pose_lala_thinking", "pose", "Lalá pensando"),
        P("mg_12_card_back", "card_back_tree", "alvo", "verso do cartão (árvore)"),
        P("mg_12_card_picture_cat", "card_picture_cat", "alvo", "cartão-figura gato"),
        P("mg_12_card_picture_frog", "card_picture_frog", "alvo", "cartão-figura sapo"),
        P("mg_12_card_picture_ball", "card_picture_ball", "alvo", "cartão-figura bola"),
        P("mg_12_card_picture_house", "card_picture_house", "alvo", "cartão-figura casa"),
        P("mg_12_card_word_blank", "card_word_gato", "alvo", "cartão de palavra em branco",
          ("apagar", 615, 653, 178, 68, "colunas", 30, {"dil": 3})),
        P("mg_12_card_tilt_left", "card_back_tilt_left", "alvo", "cartão inclinado (virada, quadro 1)"),
        P("mg_12_card_flip_edge", "vfx_card_flip_edge", "vfx", "cartão de quina (virada, quadro 2)"),
        P("mg_12_card_tilt_right", "card_back_tilt_right", "alvo", "cartão inclinado (virada, quadro 3)"),
        P("mg_12_frame_golden_glow", "frame_golden_vine_glow", "vfx", "moldura dourada de cipó (par encontrado)"),
        P("mg_12_prop_butterfly", "prop_butterfly_blue", "prop", "borboleta azul", pivo="centro"),
        P("mg_12_scenery_monkey_toucan", "scenery_monkey_toucan", "cenario", "mico-leão e tucano nos galhos"),
        P("mg_12_scenery_fern_orchids", "scenery_fern_orchids", "cenario", "samambaias com orquídeas"),
        P("mg_12_vfx_sparkle_burst", "vfx_sparkle_burst", "vfx", "explosão de brilhos"),
        P("mg_12_vfx_leaf_burst", "vfx_leaf_burst", "vfx", "folhas e brilhos"),
    ],
    "mg_13": [
        P("mg_13_pose_saci_whirlwind", "pose_saci_whirlwind", "host", "Saci saindo do redemoinho"),
        P("mg_13_pose_saci_show_scroll", "pose_saci_show_scroll", "pose", "Saci mostrando o pergaminho",
          ("apagar", 1091, 232, 92, 50, "plano", 30), ("sombra_chao", 856, 440, 190, 50)),
        P("mg_13_pose_saci_celebrate", "pose_saci_celebrate", "pose", "Saci comemorando (acerto)",
          ("sombra_chao", 1262, 440, 284, 56)),
        P("mg_13_pose_saci_tip_hat", "pose_saci_tip_hat", "pose", "Saci cumprimentando com o chapéu",
          ("sombra_chao", 2352, 440, 249, 46)),
        P("mg_13_card_frame_blank", "card_frame_blank", "alvo", "cartão-resposta em branco com gorro"),
        _carta("mg_13_card_abacaxi", "card_abacaxi", "cartão-resposta abacaxi, sem palavra", 692, 804, 160, 40),
        _carta("mg_13_card_banana", "card_banana", "cartão-resposta banana, sem palavra", 978, 804, 160, 42),
        _carta("mg_13_card_caju", "card_caju", "cartão-resposta caju, sem palavra", 1292, 805, 102, 38),
        P("mg_13_scroll_riddle", "scroll_riddle_big", "alvo", "pergaminho grande da adivinha, em branco",
          ("apagar", 206, 636, 270, 145, "plano", 30, {"caixa_cheia": True, "grau": 4, "folga": 24})),
        P("mg_13_button_dica", "button_dica", "alvo", "botão de dica em branco",
          ("apagar", 1865, 684, 118, 52, "linhas", 30, {"dil": 4})),
        P("mg_13_button_ouvir", "button_ouvir_adivinha", "alvo", "botão de ouvir (só o alto-falante)",
          ("apagar", 2167, 675, 152, 70, "linhas", 30, {"dil": 4})),
        P("mg_13_prop_lantern_fireflies", "prop_lantern_fireflies", "prop", "lampião com vaga-lumes", suave=True, t_forte=80),
        P("mg_13_prop_hollow_stump", "scenery_hollow_stump", "cenario", "toco oco com cogumelos"),
        P("mg_13_prop_satchel", "prop_satchel_scrolls", "prop", "bolsa de pergaminhos"),
        P("mg_13_prop_butterfly", "prop_butterfly_blue", "prop", "borboleta azul", pivo="centro"),
        P("mg_13_vfx_whirlwind", "vfx_whirlwind_frame1", "vfx", "redemoinho com folhas", pivo="base"),
        P("mg_13_vfx_cap_flying", "vfx_cap_flying", "vfx", "gorro voando", c2a=True),
        P("mg_13_vfx_sparkle_burst", "vfx_sparkle_burst", "vfx", "explosão de brilhos"),
    ],
    "mg_14": [
        P("mg_14_host_lala_conductor", "host_lala_conductor_watch", "host", "Lalá maquinista olhando o relógio"),
        P("mg_14_pose_lala_flag", "pose_lala_flag", "pose", "Lalá com a bandeira"),
        P("mg_14_pose_lala_celebrate", "pose_lala_celebrate", "pose", "Lalá comemorando com apito"),
        P("mg_14_prop_locomotive", "train_locomotive", "prop", "maria-fumaça", ("apagar_ret", 566, 736, 20, 90)),
        P("mg_14_prop_tender", "train_tender_coal", "prop", "tênder de carvão"),
        P("mg_14_prop_wagon", "train_wagon_wood", "alvo", "vagão com painel em branco (palavra)"),
        P("mg_14_tile_word_short", "tile_word_o", "alvo", "bloco de palavra curta em branco",
          ("apagar", 1920, 544, 42, 50, "plano", 30)),
        P("mg_14_tile_word_wide", "tile_word_gato", "alvo", "bloco de palavra longa em branco",
          ("apagar", 2025, 543, 122, 50, "plano", 30)),
        P("mg_14_prop_clock", "prop_station_clock_iron", "prop", "relógio da estação"),
        P("mg_14_prop_lever", "prop_lever", "prop", "alavanca de desvio"),
        P("mg_14_scenery_track", "prop_track_straight", "cenario", "trilho reto",
          ("cascalho", (1009, 1025), (1043, 1106), (1126, 1152)), ("migalhas", 600),
          furos=tuple((x, y) for y, xs in ((1016, (81, 146, 203, 261, 319, 376, 434, 499)),
                                           (1075, (78, 141, 200, 263, 321, 373, 437, 498)),
                                           (1142, (73, 134, 196, 259, 321, 384, 446, 508))) for x in xs)),
        P("mg_14_scenery_bunting", "scenery_bunting_flags", "cenario", "bandeirinhas"),
        P("mg_14_scenery_bench", "scenery_bench", "cenario", "banco da estação"),
        P("mg_14_scenery_crates_suitcase", "scenery_crates_suitcase", "cenario", "caixotes e malas"),
        P("mg_14_vfx_steam", "vfx_steam_frame2", "vfx", "vapor da chaminé", pivo="base"),
        P("mg_14_vfx_success_check", "vfx_success_check_sparkle", "vfx", "selo de acerto com brilhos"),
        P("mg_14_vfx_confetti_burst", "vfx_confetti_burst", "vfx", "fogos de confete"),
    ],
    "mg_15": [
        P("mg_15_host_lala_by_ladder", "host_lala_by_ladder", "host", "Lalá ao lado da escada de cipó"),
        P("mg_15_pose_lala_climb", "pose_lala_climb", "pose", "Lalá subindo a escada"),
        P("mg_15_pose_lala_celebrate_wand", "pose_lala_celebrate_wand", "pose", "Lalá comemorando com a varinha"),
        P("mg_15_tile_letter", "tile_letter_a", "alvo", "bloco de letra em branco",
          ("apagar", 1924, 541, 93, 108, "plano", 26, {"grau": 2})),
        P("mg_15_slot_empty", "slot_letter_empty", "alvo", "encaixe vazio de letra"),
        _carta("mg_15_card_gato", "card_gato", "cartão-figura gato, sem palavra", 1205, 780, 118, 42),
        _carta("mg_15_card_pato", "card_pato", "cartão-figura pato, sem palavra", 1492, 780, 114, 42),
        P("mg_15_ladder_word_slots", "ladder_word_slots", "prop", "escada com encaixes de letra"),
        P("mg_15_ladder_vines_lantern", "ladder_vines_lantern", "prop", "escada com cipó e lampião",
          suave=True, t_forte=80),
        P("mg_15_prop_wand_stump", "prop_wand_and_stump", "prop", "varinha e toco", suave=True, t_forte=80),
        P("mg_15_prop_butterfly", "prop_butterfly_blue", "prop", "borboleta azul", pivo="centro"),
        P("mg_15_scenery_treehouse", "scenery_treehouse_platform", "cenario", "plataforma da casa na árvore",
          suave=True, t_forte=80),
        P("mg_15_scenery_flowers", "scenery_tropical_flowers", "cenario", "folhagem e flores"),
        P("mg_15_scenery_monkey", "scenery_monkey_branch", "cenario", "macaco no galho"),
        P("mg_15_vfx_sparkle_trail", "vfx_sparkle_trail", "vfx", "rastro de brilhos"),
        P("mg_15_vfx_magic_swirl", "vfx_magic_swirl", "vfx", "redemoinho mágico"),
        P("mg_15_vfx_land_dust", "vfx_ladder_land_dust", "vfx", "poeira do degrau pousando"),
    ],
}


def montar_peca(pr: Pranchas, chave: str, peca: Peca) -> tuple[np.ndarray, dict]:
    """Recorte, operações, apara e alisamento de uma peça empacotada. Devolve a mestra 2x e as medidas."""
    rgba, x0, y0 = recortar(pr, chave, peca.origem, peca.opc)
    info: dict = {}
    for op in peca.ops:
        args = list(op[1:])
        extras = args.pop() if args and isinstance(args[-1], dict) else {}
        rgba = OPERACOES[op[0]](rgba, x0, y0, info, *args, **extras)
    antes = rgba
    rgba, dx, dy = aparar(limpar_poeira(rgba))
    tipo = TABELA[chave][peca.origem][4]
    rgba = alisar(rgba, 8 if tipo == "h" and not (peca.opc.get("suave") or peca.opc.get("c2a")) else 3)
    origem_x, origem_y = x0 + dx, y0 + dy
    largura, altura = rgba.shape[1] // 2, rgba.shape[0] // 2
    if info.get("girado"):
        areas = []
        for ax, ay, aw, ah in info.pop("areas", []):
            # rot90 anti-horário: (x, y) -> (y, W - x)
            w_antes = antes.shape[1]
            rx, ry = ax - x0, ay - y0
            areas.append((ry - dy, w_antes - rx - aw - dx, ah, aw))
        textos = [[round(v / 2, 1) for v in a] for a in areas]
    else:
        textos = [[round((ax - origem_x) / 2, 1), round((ay - origem_y) / 2, 1), round(aw / 2, 1), round(ah / 2, 1)]
                  for ax, ay, aw, ah in info.get("areas", [])]
    if peca.pivo == "balao":
        px, py = info["pivo_prancha"]
        pivo = [round((px - origem_x) / 2, 1), round((py - origem_y) / 2, 1)]
    elif peca.pivo == "centro":
        pivo = [largura / 2, altura / 2]
    else:
        pivo = [largura / 2, float(altura - 1)]
    medidas = {"largura": largura, "altura": altura, "pivo": [float(pivo[0]), float(pivo[1])]}
    if textos:
        medidas["areas_de_texto"] = textos
    if "cor_texto" in info:
        medidas["cor_do_texto_original"] = info["cor_texto"]
    if "no_prancha" in info:
        medidas["no_do_fio"] = [round((info["pivo_prancha"][0] - origem_x) / 2, 1),
                                round((info["no_prancha"] - origem_y) / 2, 1)]
    return rgba, medidas


# ─────────────────────────── VFX universais (atlas vfx_universal) ───────────────────────────

VFX_CONTEXTO = "vfx_universal"


def _trecho(pr: Pranchas, chave: str, ret: tuple) -> np.ndarray:
    x, y, w, h = ret
    return pr.rgb(chave)[y:y + h, x:x + w].astype(np.float64)


def _aparar(rgba: np.ndarray) -> np.ndarray:
    return aparar(rgba)[0]


def _maiores(a: np.ndarray, quantos: int = 1, dil: int = 0) -> np.ndarray:
    """Mantém só as `quantos` maiores formas (descarta vizinhas que entraram no recorte)."""
    alfa = a[..., 3] > 40
    base = ndi.binary_dilation(alfa, iterations=dil) if dil else alfa
    lab, n = ndi.label(base, structure=BLOCO8)
    if not n:
        return a
    soma = ndi.sum(alfa, lab, range(1, n + 1))
    escolhidos = np.argsort(soma, kind="stable")[::-1][:quantos] + 1
    saida = a.copy()
    saida[~np.isin(lab, escolhidos)] = 0
    return saida


def _maior_mancha(mascara: np.ndarray) -> np.ndarray:
    lab, n = ndi.label(mascara)
    if not n:
        raise Lote6Error("VFX sem forma reconhecível")
    soma = ndi.sum(mascara, lab, range(1, n + 1))
    return lab == int(np.argmax(soma)) + 1


def _cinza(a: np.ndarray, lo: float, hi: float = 255.0) -> np.ndarray:
    """Leva a luminância para [lo, hi] em cinza: o jogo tinge a partícula e o sombreado da arte fica."""
    saida = a.astype(np.float64).copy()
    luz = saida[..., :3] @ LUMA
    p2, p98 = np.percentile(luz[saida[..., 3] > 128], [2, 98])
    saida[..., :3] = (lo + (np.clip(luz, p2, p98) - p2) / max(p98 - p2, 1.0) * (hi - lo))[..., None]
    return saida


def _caber(a: np.ndarray, maximo_logico: int) -> np.ndarray:
    """Mestra 2x com o maior lado em 2 x `maximo_logico` px (dimensões pares)."""
    h, w = a.shape[:2]
    f = 2 * maximo_logico / max(w, h)
    nw, nh = max(int(round(w * f / 2)) * 2, 2), max(int(round(h * f / 2)) * 2, 2)
    return reduzir(np.clip(a + 0.5, 0, 255).astype(np.uint8), nw, nh)


def _par(a: np.ndarray) -> np.ndarray:
    a = np.clip(a + 0.5, 0, 255).astype(np.uint8)
    h, w = a.shape[:2]
    return np.pad(a, ((0, h % 2), (0, w % 2), (0, 0)))


def _cor_para_alfa(rgb: np.ndarray, cor: tuple, dmax: float, forca: float = 1.0, dmin: float = 2.0) -> np.ndarray:
    """Luz sobre fundo branco: a distância do branco vira alfa e a cor passa a ser `cor`."""
    d = np.clip((255.0 - rgb).max(axis=2), 0, 255)
    saida = np.zeros(rgb.shape[:2] + (4,))
    saida[..., :3] = cor
    saida[..., 3] = np.clip((d - dmin) / (dmax - dmin), 0, 1) * forca * 255
    return saida


def _borda_macia(mascara: np.ndarray, sigma: float = 0.8) -> np.ndarray:
    return np.clip(ndi.gaussian_filter(mascara.astype(np.float64), sigma) * 1.8 - 0.4, 0, 1)


def vfx_estrela(pr: Pranchas) -> np.ndarray:
    a = _trecho(pr, "mg03", (1100, 555, 100, 95))
    m = (a[..., 0] > a[..., 1] + 12) & ((255 - a).max(axis=2) > 35)
    m = ndi.binary_fill_holes(_maior_mancha(ndi.binary_opening(m, iterations=1)))
    alfa = np.clip(ndi.gaussian_filter(m.astype(np.float64), 0.8) * 1.6 - 0.3, 0, 1)
    return _caber(_aparar(_cinza(np.dstack([a, alfa * 255]), 165)), 36)


def vfx_faisca(pr: Pranchas) -> np.ndarray:
    a = matte(_trecho(pr, "mg05", (2049, 1273, 159, 169)).astype(np.uint8))
    return _caber(_cinza(_aparar(_maiores(a)), 200), 40)


def vfx_silhueta(pr: Pranchas, chave: str, ret: tuple, piso: int, lado: int, auto_furos: bool) -> np.ndarray:
    """Confete, nota e folha: a forma da prancha em cinza, pequena."""
    a = matte(_trecho(pr, chave, ret).astype(np.uint8), auto_furos=auto_furos)
    return _caber(_cinza(_aparar(_maiores(a)), piso), lado)


def vfx_bolha(pr: Pranchas) -> np.ndarray:
    a = matte(_trecho(pr, "vfx_agua", (2118, 1225, 75, 75)).astype(np.uint8)).astype(np.float64)
    a = _aparar(_maiores(a))
    luz = a[..., :3] @ LUMA
    dentro = ndi.binary_erosion(a[..., 3] > 200, iterations=5)
    escuro = np.clip((205 - luz) / 80.0, 0, 1)
    brilho = np.clip((luz - 236) / 14.0, 0, 1)
    # miolo translúcido; o aro e o ponto de brilho continuam visíveis
    dentro = ndi.gaussian_filter(dentro.astype(np.float64), 1.6)
    peso = np.clip(0.38 + 0.62 * np.maximum(escuro, brilho * 0.95), 0, 1) * dentro + (1 - dentro)
    saida = _cinza(a, 212)
    saida[..., 3] = a[..., 3] * peso
    return _caber(saida, 36)


def vfx_brilho_radial(pr: Pranchas) -> np.ndarray:
    """Brilho redondo branco com o perfil de luz da orbe da prancha."""
    a = _trecho(pr, "vfx_luz", (914, 525, 294, 297))
    d = (255 - a).max(axis=2)
    h, w = d.shape
    suave = ndi.gaussian_filter(d, 6)
    ys, xs = np.nonzero(suave > suave.max() * 0.5)
    cy, cx = ys.mean(), xs.mean()
    yy, xx = np.mgrid[0:h, 0:w]
    raio_max = min(cx, cy, w - cx, h - cy)
    faixas = np.clip((np.hypot(xx - cx, yy - cy) / raio_max * 64).astype(int), 0, 64)
    perfil = np.array([np.median(d[faixas == i]) if (faixas == i).any() else 0 for i in range(65)])
    perfil = ndi.gaussian_filter1d(perfil, 2)
    pico = int(np.argmax(perfil))
    perfil[:pico] = perfil[pico]
    perfil = np.clip(perfil - perfil[-4:].mean(), 0, None)
    perfil /= perfil.max()
    perfil[-3:] = 0
    lado = 96
    yy, xx = np.mgrid[0:lado, 0:lado]
    r = np.hypot(xx - (lado - 1) / 2, yy - (lado - 1) / 2) / (lado / 2)
    alfa = np.interp(np.clip(r, 0, 1) * 64, np.arange(65), perfil) * np.clip((1 - r) / 0.12, 0, 1)
    saida = np.full((lado, lado, 4), 255.0)
    saida[..., 3] = alfa * 235
    return (saida + 0.5).astype(np.uint8)


def vfx_vagalume(pr: Pranchas) -> np.ndarray:
    a = _trecho(pr, "vfx_luz", (967, 923, 179, 210))
    traco = (a @ LUMA) < 150
    corpo = ndi.binary_fill_holes(ndi.binary_closing(traco, iterations=2))
    lab, n = ndi.label(corpo)
    soma = ndi.sum(corpo, lab, range(1, n + 1))
    corpo = np.isin(lab, np.nonzero(soma > 120)[0] + 1)
    alfa_corpo = _borda_macia(corpo)
    halo = _cor_para_alfa(a, (228, 250, 120), 120, 0.85, 4)
    alfa_halo = halo[..., 3] / 255
    alfa = alfa_corpo + alfa_halo * (1 - alfa_corpo)
    soma_cor = a * alfa_corpo[..., None] + halo[..., :3] * (alfa_halo * (1 - alfa_corpo))[..., None]
    rgb = soma_cor / np.maximum(alfa, 1e-3)[..., None]
    return _caber(_aparar(np.dstack([rgb, alfa * 255])), 34)


def vfx_respingo(pr: Pranchas) -> np.ndarray:
    """Coroa de água: o corpo sai do recorte duro e os anéis de baixo, do cor-para-alfa."""
    c = _trecho(pr, "vfx_agua", (102, 1194, 202, 208))
    a = matte(c.astype(np.uint8)).astype(np.float64)
    yy, xx = np.mgrid[0:c.shape[0], 0:c.shape[1]]
    corpo = (xx >= 46) & (xx <= 159) & (yy <= 170)
    aneis = (yy > 150) & ~corpo
    d = (255 - c).max(axis=2)
    alfa = np.clip((d - 4) / 70.0, 0, 1)
    rgb = np.clip((c - (1 - alfa[..., None]) * 255) / np.maximum(alfa, 0.05)[..., None], 0, 255)
    m = ndi.gaussian_filter(aneis.astype(np.float64), 1.0)
    a[..., :3] = a[..., :3] * (1 - m[..., None]) + rgb * m[..., None]
    a[..., 3] = a[..., 3] * (1 - m) + alfa * 255 * m
    # reflexos quase brancos dentro da água não são buraco (os vãos grandes entre os anéis são)
    lab, n = ndi.label(a[..., 3] < 160, structure=CRUZ)
    if n:
        area = np.bincount(lab.ravel(), minlength=n + 1)
        fora = set(np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]])))
        buracos = np.isin(lab, [i for i in range(1, n + 1) if i not in fora and area[i] < 120])
        a[buracos, :3] = c[buracos]
        a[buracos, 3] = 255
    return _par(_aparar(a))


def vfx_ondas(pr: Pranchas) -> np.ndarray:
    c = _trecho(pr, "vfx_agua", (548, 890, 340, 185))
    d = (255 - c).max(axis=2)
    alfa = np.clip((d - 4) / 120.0, 0, 1)
    rgb = np.clip((c - (1 - alfa[..., None]) * 255) / np.maximum(alfa, 0.05)[..., None], 0, 255)
    return _par(_aparar(np.dstack([rgb, alfa * 255])))


def vfx_raios(pr: Pranchas) -> np.ndarray:
    saida = _cor_para_alfa(_trecho(pr, "vfx_ceu", (2317, 123, 281, 265)), (255, 236, 170), 75, 0.75, 3)
    h, w = saida.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w]
    borda = np.minimum(np.minimum(xx, w - 1 - xx) / 24.0, np.minimum(yy, h - 1 - yy) / 40.0)
    saida[..., 3] *= np.clip(borda, 0, 1)
    return _par(aparar(saida, 1)[0])


def vfx_nuvem(pr: Pranchas, ret: tuple) -> np.ndarray:
    a = matte(_trecho(pr, "vfx_ceu", ret).astype(np.uint8)).astype(np.float64)
    return _par(_aparar(_maiores(a, 1, 2)))


def vfx_sol(pr: Pranchas) -> np.ndarray:
    c = _trecho(pr, "vfx_ceu", (78, 82, 335, 330))
    corpo = ndi.binary_fill_holes(ndi.binary_closing((255 - c).max(axis=2) > 70, iterations=2))
    corpo = ndi.binary_opening(_maior_mancha(corpo), iterations=1)
    alfa_corpo = _borda_macia(corpo)
    halo = _cor_para_alfa(c, (255, 222, 120), 90, 0.9, 3)
    alfa_halo = halo[..., 3] / 255 * (1 - alfa_corpo)
    alfa = alfa_corpo + alfa_halo
    rgb = (c * alfa_corpo[..., None] + halo[..., :3] * alfa_halo[..., None]) / np.maximum(alfa, 1e-3)[..., None]
    return _par(_aparar(np.dstack([rgb, alfa * 255])))


def vfx_lua(pr: Pranchas) -> np.ndarray:
    c = _trecho(pr, "vfx_ceu", (1154, 109, 282, 282))
    m = (c[..., 0] - c[..., 2] > 10) & ((c @ LUMA) > 120)
    m = ndi.binary_fill_holes(_maior_mancha(ndi.binary_opening(m, iterations=2)))
    m = ndi.binary_dilation(m, iterations=1)
    alfa_corpo = _borda_macia(m, 0.9)
    distancia = ndi.distance_transform_edt(~m)
    halo = np.clip(1 - distancia / 42.0, 0, 1) ** 2 * 0.62 * (1 - alfa_corpo)
    alfa = alfa_corpo + halo
    rgb = c * alfa_corpo[..., None] + np.array([255.0, 238.0, 180.0]) * halo[..., None]
    rgb /= np.maximum(alfa, 1e-3)[..., None]
    return _par(_aparar(np.dstack([rgb, alfa * 255])))


def vfx_vinheta(pr: Pranchas) -> np.ndarray:
    """Vinheta sépia 16:9: o escurecimento da prancha vira alfa de uma cor só (640 x 360 px)."""
    c = _trecho(pr, "vfx_overlays", (2158, 115, 430, 309))
    luz = ndi.gaussian_filter(c @ LUMA, 2)
    claro, escuro = np.percentile(luz, 99), np.percentile(luz, 1)
    alfa = ndi.gaussian_filter(np.clip((claro - luz) / (claro - escuro), 0, 1), 3)
    alfa = np.clip((alfa - 0.04) / 0.96, 0, 1) * 0.82
    f = np.asarray(Image.fromarray(alfa.astype(np.float32), "F").resize((640, 360), Image.BICUBIC))
    saida = np.zeros((360, 640, 4))
    saida[..., :3] = (58, 36, 20)
    saida[..., 3] = np.clip(f, 0, 1) * 255
    return (saida + 0.5).astype(np.uint8)


# (id, função, argumentos, prancha de origem, o que representa)
VFX_UNIVERSAIS = (
    ("vfx_star", vfx_estrela, (), "mg03", "estrela de acerto"),
    ("vfx_sparkle", vfx_faisca, (), "mg05", "faísca de quatro pontas"),
    ("vfx_confetti_1", vfx_silhueta, ("mg03", (2059, 1332, 74, 23), 170, 36, True), "mg03", "confete em tira"),
    ("vfx_confetti_2", vfx_silhueta, ("mg13", (2470, 1342, 80, 91), 170, 40, True), "mg13", "confete dobrado"),
    ("vfx_confetti_3", vfx_silhueta, ("mg13", (2351, 1271, 70, 106), 170, 44, True), "mg13", "serpentina"),
    ("vfx_bubble", vfx_bolha, (), "vfx_agua", "bolha translúcida"),
    ("vfx_glow", vfx_brilho_radial, (), "vfx_luz", "brilho redondo branco"),
    ("vfx_note_1", vfx_silhueta, ("mg05", (1216, 1296, 74, 91), 150, 40, True), "mg05", "nota musical"),
    ("vfx_note_2", vfx_silhueta, ("mg05", (1369, 1275, 63, 91), 150, 40, True), "mg05", "nota musical (outra)"),
    ("vfx_leaf_1", vfx_silhueta, ("vfx_overlays", (1369, 1218, 81, 83), 160, 40, False), "vfx_overlays", "folha"),
    ("vfx_leaf_2", vfx_silhueta, ("vfx_overlays", (1438, 1283, 95, 71), 160, 40, False), "vfx_overlays",
     "folha enrolada"),
    ("vfx_firefly", vfx_vagalume, (), "vfx_luz", "vaga-lume com halo"),
    ("vfx_splash", vfx_respingo, (), "vfx_agua", "respingo em coroa"),
    ("vfx_ripple", vfx_ondas, (), "vfx_agua", "anéis de onda"),
    ("vfx_godray", vfx_raios, (), "vfx_ceu", "leque de raios de sol"),
    ("vfx_cloud_1", vfx_nuvem, ((80, 474, 446, 258),), "vfx_ceu", "nuvem grande"),
    ("vfx_cloud_2", vfx_nuvem, ((1403, 519, 306, 174),), "vfx_ceu", "nuvem pequena"),
    ("vfx_sun", vfx_sol, (), "vfx_ceu", "sol com halo"),
    ("vfx_moon", vfx_lua, (), "vfx_ceu", "lua crescente com halo"),
    ("vfx_vignette", vfx_vinheta, (), "vfx_overlays", "vinheta sépia (esticar em 1280 x 720)"),
)


# ─────────────────────────── Zona A: bloco creme em branco ───────────────────────────

ZONA_CONTEXTO = "typo_zona_a"
ZONA_ID = "zona_a_bloco"
ZONA_LADO = 144            # mestra 2x (72 px lógicos)
ZONA_MARGEM = 56           # margem 9-slice na mestra (28 px lógicos)
TEXTO_ESCURO = (0x2B, 0x2B, 0x2B)
CONTRASTE_MINIMO = 12.0


def _luminancia(cor) -> float:
    linear = [c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4 for c in (v / 255.0 for v in cor)]
    return 0.2126 * linear[0] + 0.7152 * linear[1] + 0.0722 * linear[2]


def contraste(fundo, texto=TEXTO_ESCURO) -> float:
    claro, escuro = sorted((_luminancia(fundo), _luminancia(texto)), reverse=True)
    return (claro + 0.05) / (escuro + 0.05)


def _bloco_mediano(pr: Pranchas) -> np.ndarray:
    """Mediana dos 52 blocos de letra ignorando a tinta preta de cada um: sobra o bloco limpo."""
    rgb = pr.rgb("typo")
    pilha = []
    for nome, (x, y, w, h, _) in TABELA["typo"].items():
        if nome.startswith(("maiuscula_", "minuscula_")):
            cx, cy = x + w // 2, y + h // 2
            pilha.append(rgb[cy - 112:cy + 112, cx - 94:cx + 94])
    pilha = np.stack(pilha).astype(np.float32)
    tinta = ndi.binary_dilation((pilha @ LUMA.astype(np.float32)) < 100, structure=np.ones((1, 7, 7)))
    pilha[tinta] = np.nan
    with warnings.catch_warnings():
        warnings.simplefilter("ignore", RuntimeWarning)
        mediana = np.nanmedian(pilha, axis=0)
    vazio = np.isnan(mediana).any(axis=2)
    if vazio.any():
        _, (iy, ix) = ndi.distance_transform_edt(vazio, return_indices=True)
        mediana = mediana[iy, ix]
    return (mediana + 0.5).astype(np.uint8)


def _canto(canto: np.ndarray, faixa_h: np.ndarray, faixa_v: np.ndarray, miolo: np.ndarray,
           rampa: np.ndarray) -> np.ndarray:
    """Canto (já virado para o alto à esquerda) que emenda com as duas faixas e com o miolo."""
    wx = rampa[None, :, None]
    wy = rampa[:, None, None]
    return (canto * (1 - wx) * (1 - wy) + faixa_h[:, None, :] * wx * (1 - wy)
            + faixa_v[None, :, :] * (1 - wx) * wy + miolo * wx * wy)


def bloco_creme(pr: Pranchas) -> tuple[np.ndarray, dict]:
    """Bloco em branco pronto para 9-slice: cantos da arte, bordas retas e miolo liso."""
    bloco = _aparar(matte(_bloco_mediano(pr))).astype(np.float64)
    h, w = bloco.shape[:2]
    m, lado = ZONA_MARGEM, ZONA_LADO
    miolo = np.median(bloco[h // 2 - 30:h // 2 + 30, w // 2 - 30:w // 2 + 30].reshape(-1, 4), axis=0)
    rampa = np.clip((np.arange(m) - (m - 16)) / 15.0, 0, 1)    # 0 por fora, 1 junto do miolo
    topo = np.median(bloco[:m, w // 2 - 16:w // 2 + 16], axis=1)
    base = np.median(bloco[h - m:, w // 2 - 16:w // 2 + 16], axis=1)[::-1]
    esquerda = np.median(bloco[h // 2 - 16:h // 2 + 16, :m], axis=0)
    direita = np.median(bloco[h // 2 - 16:h // 2 + 16, w - m:], axis=0)[::-1]
    topo, base, esquerda, direita = (
        f * (1 - rampa[:, None]) + miolo * rampa[:, None] for f in (topo, base, esquerda, direita))
    saida = np.zeros((lado, lado, 4))
    saida[:, :] = miolo
    saida[:m, m:lado - m] = topo[:, None, :]
    saida[lado - m:, m:lado - m] = base[::-1][:, None, :]
    saida[m:lado - m, :m] = esquerda[None, :, :]
    saida[m:lado - m, lado - m:] = direita[::-1][None, :, :]
    saida[:m, :m] = _canto(bloco[:m, :m], topo, esquerda, miolo, rampa)
    saida[:m, lado - m:] = _canto(bloco[:m, w - m:][:, ::-1], topo, direita, miolo, rampa)[:, ::-1]
    saida[lado - m:, :m] = _canto(bloco[h - m:, :m][::-1], base, esquerda, miolo, rampa)[::-1]
    saida[lado - m:, lado - m:] = _canto(bloco[h - m:, w - m:][::-1, ::-1], base, direita, miolo, rampa)[::-1, ::-1]
    # o texto escuro do jogo precisa de contraste AAA com folga: clareia o creme se faltar
    cor = tuple(int(v + 0.5) for v in miolo[:3])
    ganho = 0.0
    while contraste([c + (255 - c) * ganho for c in cor]) < CONTRASTE_MINIMO + 0.3:
        ganho += 0.02
    if ganho:
        luz = saida[..., :3] @ LUMA
        peso = np.clip((luz - 190.0) / 30.0, 0, 1)[..., None] * ganho
        saida[..., :3] += (255 - saida[..., :3]) * peso
    mestra = alisar((np.clip(saida, 0, 255) + 0.5).astype(np.uint8), 2)
    final = tuple(int(v) for v in mestra[lado // 2, lado // 2, :3])
    return mestra, {"cor_do_miolo": "#%02X%02X%02X" % final,
                    "contraste_com_2B2B2B": round(contraste(final), 2),
                    "clareamento_aplicado": round(ganho, 2)}


# ─────────────────────────── Insígnias das ilhas ───────────────────────────

MEDALHAS_CONTEXTO = "typo_medals"
MEDALHA_LADO = 128         # mestra 2x (64 px lógicos)
# Uma vogal por ilha: medalhão com cadeado até o chefe cair; depois, a letra brilhante de recompensa
INSIGNIAS = (
    ("map_isl01_medal", "letter_cyan_a", "medal_locked_a"),
    ("map_isl02_medal", "letter_cyan_e", "medal_locked_e"),
    ("map_isl03_medal", "letter_cyan_i", "medal_locked_i"),
    ("map_isl04_medal", "letter_green_o", "medal_locked_o"),
    ("map_isl05_medal", "letter_gold_u", "medal_locked_u"),
)


def _so_o_maior(rgba: np.ndarray) -> np.ndarray:
    """Mantém só a maior mancha (com o antisserrilhado dela): saem riscos de movimento e brilhos soltos."""
    lab, n = ndi.label(rgba[..., 3] > 30, structure=BLOCO8)
    if n < 2:
        return rgba
    area = np.bincount(lab.ravel(), minlength=n + 1)
    area[0] = 0
    manter = ndi.binary_dilation(lab == int(area.argmax()), structure=BLOCO8, iterations=2)
    saida = rgba.copy()
    saida[..., 3][~manter] = 0
    return saida


def selo(pr: Pranchas, nome: str, util: int) -> np.ndarray:
    """Peça da prancha de recompensa centrada numa tela quadrada, com `util` px no lado maior."""
    peca = aparar(_so_o_maior(recortar(pr, "medals", nome)[0]), 0)[0]
    h, w = peca.shape[:2]
    fator = util / max(h, w)
    largura, altura = max(round(w * fator), 1), max(round(h * fator), 1)
    tela = np.zeros((MEDALHA_LADO, MEDALHA_LADO, 4), np.uint8)
    x, y = (MEDALHA_LADO - largura) // 2, (MEDALHA_LADO - altura) // 2
    tela[y:y + altura, x:x + largura] = reduzir(peca, largura, altura)
    return alisar(tela, 3)


# ─────────────────────────── Composição sugerida (tela virtual 1280 x 720) ───────────────────────────

POLEIRO_DO_TUTOR = (0, 560, 190, 160)


def C(peca: str, x: float, y: float, largura: float, quando: str = "sempre", nota: str = "",
      camada: str = "enfeite") -> tuple:
    """camada: fundo (atrás do jogo), enfeite (não pode cobrir o jogo) ou jogo (substitui ou anima um elemento)."""
    return peca, x, y, largura, quando, nota, camada


def J(peca: str, x: float, y: float, largura: float, quando: str, nota: str = "") -> tuple:
    return C(peca, x, y, largura, quando, nota, "jogo")


# x, y = posição do pivô; largura na tela em px (escala = largura / largura lógica)
COMPOSICAO = {
    "mg_01": {
        "nome": "Balões da Lala (LetterSound)", "fundo": "splash_ilha1 (praia)",
        "area_de_jogo": ((505, 174, 270, 94), (138, 300, 1004, 280)),
        "pecas": (
            J("balloon_red", 640, 400, 118, "sempre", "vale para as 7 cores; escala = 2*RadiusX/100, centro do "
              "corpo no pivô; o jogo desenha o fio a partir de no_do_fio e escreve a letra no centro"),
            J("vfx_balloon_pop", 640, 400, 150, "ao estourar", "na posição do balão"),
            J("vfx_balloon_scraps", 640, 420, 150, "ao estourar"),
            C("scenery_sandcastle", 1195, 712, 125),
            C("prop_crab", 1060, 712, 80, "sempre", "anda de lado devagar"),
            C("prop_balloon_basket", 905, 712, 150),
            C("prop_sign_hanging", 68, 500, 120, "opcional", "placa vazia na margem esquerda"),
            C("host_lala_fly", 1210, 300, 128, "intro", "opcional; o tutor já fica no poleiro"),
            C("pose_lala_celebrate", 1210, 300, 128, "acerto", "1,5 s"),
            C("pose_lala_surprised", 1210, 300, 112, "erro", "1,2 s"),
        ),
    },
    "mg_02": {
        "nome": "Pomar do Cajueiro (SyllableHunt)", "fundo": "splash_ilha5 (sítio)",
        "area_de_jogo": ((68, 274, 210, 168), (389, 192, 737, 272)),
        "pecas": (
            J("fruit_cashew_red", 585, 300, 130, "sempre", "vale para as 4 frutas; centro da fruta no AnchorPos; "
              "sílaba escrita na etiqueta (areas_de_texto)"),
            J("prop_cashew_basket", 968, 632, 150, "sempre", "cesta no BasketCenter (968, 572)"),
            J("vfx_juice_splash", 968, 540, 150, "fruta cai na cesta"),
            J("vfx_leaves_twig_fall", 640, 330, 180, "ao colher"),
            J("vfx_sparkles", 968, 520, 100, "acerto"),
            C("prop_sign_hanging", 173, 452, 230, "sempre", "atrás do cartão Ouvir", "fundo"),
            C("scenery_branch_flowering", 1202, 330, 140),
            C("prop_ladder", 1215, 560, 90),
            C("prop_cashew_crates", 1185, 714, 150),
            C("host_lala_cheer", 1200, 500, 130, "acerto"),
            C("pose_lala_fruit_basket", 1200, 500, 120, "intro"),
            C("pose_lala_surprised_drop", 1200, 500, 125, "erro"),
        ),
    },
    "mg_03": {
        "nome": "Trem das Sílabas (WordBuild)", "fundo": "splash_ilha3 (arraial)",
        "area_de_jogo": ((350, 174, 580, 94), (150, 290, 980, 290)),
        "pecas": (
            C("scenery_track", 110, 424, 221, "sempre", "repetir a cada 221 px de 0 a 1280", "fundo"),
            J("prop_locomotive", 150, 418, 180, "sempre", "no lugar da locomotiva desenhada"),
            J("prop_tender", 280, 418, 100, "sempre"),
            J("prop_wagon", 480, 418, 128, "sempre", "um por vaga; sílaba no painel liso"),
            J("tile_wood", 320, 534, 100, "sempre", "caixote da bandeja"),
            J("tile_highlight", 440, 534, 116, "dica ou foco"),
            J("tile_selected", 560, 534, 100, "arrastando"),
            J("tile_correct", 680, 534, 106, "acerto"),
            J("tile_slot", 800, 366, 100, "vaga vazia"),
            J("vfx_smoke_puff_big", 120, 270, 90, "trem parte"),
            J("vfx_smoke_puff_small", 100, 300, 60, "em movimento"),
            J("vfx_confetti_burst", 640, 330, 300, "palavra completa"),
            C("scenery_bunting", 175, 236, 200, "sempre", "repetir espelhado em x=1105"),
            C("scenery_lanterns", 1205, 300, 110),
            C("scenery_campfire", 1210, 712, 90),
            C("prop_bell_post", 1215, 560, 70),
            C("prop_signal_post", 55, 410, 55),
        ),
    },
    "mg_04": {
        "nome": "Sapo da Lagoa (RhymeMatch / InitialSound)", "fundo": "splash_ilha4 (rio)",
        "area_de_jogo": ((82, 182, 330, 114), (480, 260, 720, 300)),
        "pecas": (
            J("host_frog_lilypad", 246, 500, 160, "parado", "no StartPadPos (246, 442)"),
            J("pose_frog_jump", 500, 420, 175, "durante o salto"),
            J("pose_frog_land_splash", 800, 450, 160, "pouso certo"),
            J("pose_frog_sad", 246, 500, 145, "erro"),
            J("lilypad_word", 800, 390, 150, "opções", "palavra no medalhão de madeira"),
            J("lilypad_blank", 246, 470, 170, "sempre", "base das vitórias-régias"),
            J("vfx_ripple", 800, 450, 170, "pouso"),
            J("vfx_splash_crown", 800, 440, 160, "pouso"),
            J("vfx_sparkles", 800, 390, 100, "acerto"),
            C("sign_syllable", 1235, 330, 70, "opcional", "placa para o som inicial"),
            C("scenery_water_lilies", 900, 712, 170),
            C("scenery_cattails", 1210, 712, 130),
            C("prop_dragonfly", 1230, 220, 60, "sempre", "voando"),
        ),
    },
    "mg_05": {
        "nome": "Tambor do Boi-Bumbá (SyllableCount)", "fundo": "splash_ilha3 (arraial)",
        "area_de_jogo": ((430, 172, 420, 88), (541, 349, 190, 190), (868, 336, 332, 84), (920, 490, 230, 100)),
        "pecas": (
            C("scenery_arch_festive", 636, 610, 420, "sempre", "atrás do tambor", "fundo"),
            J("host_boi_stand", 316, 545, 220, "parado", "no BoiBasePos (316, 466)"),
            J("pose_boi_jump", 316, 545, 180, "acerto"),
            J("pose_boi_bow", 316, 545, 225, "erro"),
            J("drum_big", 636, 545, 220, "sempre", "no DrumCenter (636, 444), raio 95"),
            J("drum_num_1", 956, 560, 64, "resposta", "botões 1 a 5 (drum_num_1 .. drum_num_5)"),
            J("drum_syllable", 640, 300, 44, "cada batida", "um marcador por sílaba batida"),
            J("vfx_drum_hit", 636, 400, 130, "cada batida"),
            J("vfx_note_gold", 720, 340, 36, "cada batida", "sobe e some"),
            J("vfx_note_purple", 560, 340, 36, "cada batida"),
            J("vfx_sound_ring", 636, 420, 200, "ouvir palavra"),
            C("scenery_banner_poles", 65, 520, 110),
            C("prop_drumsticks", 790, 470, 80),
            C("pose_lala_maracas", 1215, 318, 110, "ouvir palavra"),
            C("pose_lala_celebrate", 1215, 318, 85, "acerto"),
        ),
    },
    "mg_06": {
        "nome": "Lagoa Espelhada (letras espelhadas)", "fundo": "splash_ilha4 (rio)",
        "area_de_jogo": ((174, 190, 1028, 412),),
        "pecas": (
            J("card_blank", 280, 347, 212, "sempre", "moldura do TargetCardRect (174, 200, 212, 294)"),
            J("tile_lilypad", 560, 300, 120, "sempre", "células da grade; letra no bloco"),
            J("vfx_ripple", 560, 340, 160, "toque"),
            J("vfx_sparkle_star", 560, 260, 70, "acerto"),
            J("vfx_splash_crown", 560, 340, 140, "erro"),
            C("mirror_standing", 1248, 560, 56),
            C("mirror_lilypad", 1010, 712, 86),
            C("scenery_reeds_lotus", 1188, 720, 128),
            C("prop_fish", 870, 704, 90, "sempre", "nada na borda"),
            C("prop_turtle", 760, 716, 80, "opcional", "some se a faixa de baixo tiver texto", "fundo"),
            C("prop_dragonfly", 1245, 230, 52, "sempre", "voando"),
            C("host_lala_magnifier", 86, 330, 134, "intro"),
            C("pose_lala_cheer", 86, 330, 120, "acerto"),
            C("pose_lala_confused", 86, 330, 115, "erro"),
        ),
    },
    "mg_07": {
        "nome": "Pescaria Junina (pares mínimos)", "fundo": "splash_ilha3 (arraial)",
        "area_de_jogo": ((176, 214, 1036, 380),),
        "pecas": (
            J("fish", 420, 330, 160, "nadando", "6 cores (fish, fish_coral, ...); o peixe olha para a esquerda: "
              "espelhar quando nadar para a direita; palavra escrita no corpo"),
            J("prop_fishing_rod", 694, 214, 90, "sempre", "a partir do PoleBase (694, 174)"),
            J("prop_bobber", 694, 300, 34, "linha"),
            J("prop_hook", 694, 340, 28, "linha"),
            J("card_blank", 1246, 380, 62, "placar", "peixe pescado"),
            J("vfx_bobber_splash", 694, 330, 140, "lançar a linha"),
            J("vfx_splash_crown", 694, 330, 150, "pescar"),
            J("vfx_bubbles", 500, 420, 50, "nadando"),
            C("scenery_bunting", 80, 262, 130),
            C("scenery_pond_reeds", 92, 540, 150),
            C("scenery_dock", 1190, 720, 150, "sempre", "sob a Lala pescando", "fundo"),
            C("host_lala_dock_fishing", 1195, 716, 135),
            C("prop_bucket_fish", 1246, 560, 58),
            C("pose_lala_cheer_fish", 1228, 212, 90, "acerto"),
            C("pose_lala_surprised", 1228, 212, 84, "erro"),
        ),
    },
    "mg_08": {
        "nome": "Livro Mágico (leitura de palavras e frases)", "fundo": "mg_biblioteca (biblioteca)",
        "area_de_jogo": ((152, 182, 976, 412),),
        "pecas": (
            J("card_blank", 760, 300, 130, "opções", "cartões na página direita; card_sapo, card_gato, card_bola e "
              "card_casa trazem a figura; o texto vai na faixa de baixo"),
            J("prop_highlight_yellow", 402, 300, 200, "lendo", "atrás da palavra; esticar na largura dela "
              "(azul e verde alternativos)"),
            J("vfx_page_turn_a", 878, 386, 300, "virar página", "alternar com vfx_page_turn_b"),
            J("vfx_sparkle_burst", 878, 290, 110, "acerto"),
            C("prop_lantern", 75, 520, 100),
            C("vfx_fireflies_glow", 72, 300, 100, "sempre", "flutuando", "fundo"),
            C("prop_jar_fireflies", 1205, 520, 90),
            C("prop_books_stack", 1205, 716, 128),
            C("host_lala_reading", 905, 716, 145, "intro"),
            C("pose_lala_turn_page", 905, 716, 160, "virar página"),
            C("pose_lala_cheer", 905, 716, 110, "acerto"),
            C("pose_lala_thinking", 905, 716, 100, "erro"),
        ),
    },
    "mg_09": {
        "nome": "Areia Mágica (traçar letras)", "fundo": "splash_ilha1 (praia)",
        "area_de_jogo": ((134, 198, 184, 308), (342, 186, 596, 404), (964, 198, 196, 152), (964, 374, 196, 68),
                         (960, 466, 204, 70)),
        "pecas": (
            J("tile_blank", 226, 352, 184, "sempre", "moldura do cartão da palavra-chave"),
            J("token_number_1", 520, 240, 40, "traçando", "ordem dos traços (1, 2 e 3)"),
            J("prop_stick", 700, 420, 60, "traçando", "graveto segue o ponteiro"),
            J("vfx_sand_splash_small", 640, 470, 90, "fim do traço"),
            J("vfx_sand_splash_big", 640, 470, 130, "letra completa"),
            J("vfx_sparkle_stars", 640, 330, 160, "letra completa"),
            C("prop_rake", 70, 520, 100),
            C("prop_bucket_tools", 1222, 662, 76),
            C("prop_starfish", 960, 668, 60),
            C("prop_shell_pink", 900, 712, 52),
            C("prop_shell_orange", 1000, 712, 40),
            C("host_lala_drawing", 1105, 716, 160, "intro"),
            C("pose_lala_point", 1105, 716, 135, "dica"),
            C("pose_lala_cheer", 1105, 716, 125, "acerto"),
            C("pose_lala_thinking", 1105, 716, 110, "erro"),
        ),
    },
    "mg_10": {
        "nome": "Fábrica de Sons (síntese fonêmica)", "fundo": "splash_ilha5 (sítio)",
        "area_de_jogo": ((112, 170, 1056, 166), (140, 356, 1000, 216)),
        "pecas": (
            J("host_capivara_console", 198, 332, 140, "parado", "no lugar da capivara desenhada em (198, 250)"),
            J("pose_capivara_lever", 198, 332, 130, "ao juntar"),
            J("pose_capivara_listen", 198, 332, 100, "tocando som"),
            J("pose_capivara_cheer", 198, 332, 125, "acerto"),
            J("pose_capivara_thinking", 198, 332, 100, "erro"),
            J("bubble_blue", 420, 236, 96, "sempre", "6 cores; fonema escrito no centro"),
            J("button_juntar", 1040, 250, 170, "sempre", "rótulo escrito pelo jogo"),
            J("card_macaco", 380, 464, 160, "opções", "card_sapato é o outro exemplo"),
            J("vfx_steam_puff", 290, 190, 60, "ao juntar"),
            J("vfx_pop_ring", 420, 236, 110, "tocar bolha"),
            J("vfx_sound_waves", 500, 236, 40, "tocando som"),
            C("scenery_pipes", 1180, 716, 180),
            C("prop_horn_funnel", 60, 332, 80),
            C("prop_valve", 60, 410, 44),
            C("prop_gauge", 1224, 332, 50),
            C("prop_gears", 1225, 470, 80),
        ),
    },
    "mg_11": {
        "nome": "Ponte das Sílabas (completar palavra)", "fundo": "splash_ilha4 (rio)",
        "area_de_jogo": ((440, 172, 400, 110), (214, 280, 852, 80), (84, 336, 1112, 82), (214, 452, 852, 100)),
        "pecas": (
            J("post_left", 214, 420, 100, "sempre"),
            J("post_right", 1066, 420, 100, "sempre"),
            J("rope_straight", 640, 312, 852, "ponte completa"),
            J("rope_sag", 640, 320, 852, "com vaga"),
            J("plank_horizontal", 520, 330, 104, "sempre", "sílaba na tábua (vagas e opções)"),
            J("plank", 640, 500, 70, "arrastando"),
            J("slot_gap_glow", 640, 330, 90, "vaga vazia"),
            J("medal_banana", 640, 300, 100, "palavra completa"),
            J("vfx_water_splash", 640, 390, 130, "tábua cai"),
            J("vfx_ripple", 640, 400, 120, "água"),
            J("vfx_sparkle_burst", 640, 300, 170, "acerto"),
            C("scenery_rocks_grass", 1180, 720, 160),
            C("scenery_cattails_lilies", 1230, 540, 90),
            C("scenery_frog_rock", 900, 716, 120),
            C("host_lala_on_post", 1190, 326, 78, "sempre"),
            C("pose_lala_point_bridge", 1190, 326, 130, "dica"),
            C("pose_lala_celebrate", 1190, 326, 95, "acerto"),
            C("pose_lala_wobble", 1190, 326, 100, "erro"),
        ),
    },
    "mg_12": {
        "nome": "Memória da Floresta (pares)", "fundo": "splash_ilha2 (floresta)",
        "area_de_jogo": ((212, 182, 856, 430),),
        "pecas": (
            J("card_back", 392, 275, 138, "virada para baixo", "encaixar pela altura (186) no centro de cada Rect"),
            J("card_word_blank", 640, 275, 138, "palavra", "as card_picture_* trazem a figura"),
            J("card_tilt_left", 392, 275, 96, "virando"),
            J("card_flip_edge", 392, 275, 110, "virando (meio)"),
            J("card_tilt_right", 392, 275, 100, "virando"),
            J("frame_golden_glow", 640, 275, 170, "par certo"),
            J("vfx_sparkle_burst", 640, 275, 130, "par certo"),
            J("vfx_leaf_burst", 640, 380, 200, "fim da rodada"),
            C("prop_butterfly", 1235, 230, 40, "sempre", "voando"),
            C("scenery_monkey_toucan", 1190, 716, 150),
            C("scenery_fern_orchids", 92, 540, 130),
            C("pose_lala_flip_card", 1180, 330, 150, "intro"),
            C("pose_lala_celebrate", 1180, 330, 120, "par certo"),
            C("pose_lala_thinking", 1180, 330, 130, "erro"),
        ),
    },
    "mg_13": {
        "nome": "Adivinha do Saci (charadas)", "fundo": "splash_ilha5 (sítio)",
        "area_de_jogo": ((118, 174, 1044, 190), (132, 386, 1016, 204)),
        "pecas": (
            J("card_frame_blank", 640, 488, 160, "opções", "encaixar pela altura (204) no centro de cada carta"),
            J("card_abacaxi", 370, 488, 160, "opções", "card_banana e card_caju completam os exemplos"),
            J("button_ouvir", 1057, 251, 170, "sempre", "no botão de ouvir (970, 224, 174, 54)"),
            J("button_dica", 1057, 320, 96, "sempre"),
            J("vfx_whirlwind", 1150, 650, 130, "Saci entra"),
            J("vfx_cap_flying", 700, 330, 180, "acerto"),
            J("vfx_sparkle_burst", 640, 470, 120, "acerto"),
            C("scroll_riddle", 70, 514, 100, "opcional", "pergaminho decorativo"),
            C("pose_saci_whirlwind", 1215, 716, 90, "intro"),
            C("pose_saci_show_scroll", 1215, 716, 100, "lendo"),
            C("pose_saci_celebrate", 1215, 716, 80, "acerto"),
            C("pose_saci_tip_hat", 1215, 716, 72, "despedida"),
            C("prop_lantern_fireflies", 1230, 340, 70),
            C("prop_hollow_stump", 1095, 720, 125),
            C("prop_satchel", 935, 716, 96),
            C("prop_butterfly", 58, 240, 40, "sempre", "voando"),
        ),
    },
    "mg_14": {
        "nome": "Trem das Frases (ordenar frase)", "fundo": "splash_ilha3 (arraial)",
        "area_de_jogo": ((586, 172, 108, 80), (110, 250, 1070, 340)),
        "pecas": (
            C("scenery_track", 112, 374, 224, "sempre", "repetir a cada 224 px de 0 a 1280", "fundo"),
            J("prop_locomotive", 182, 366, 170, "sempre", "no lugar da locomotiva em (182, 314)"),
            J("prop_tender", 320, 366, 110, "sempre"),
            J("prop_wagon", 470, 366, 150, "sempre", "um por vaga (y = 266)"),
            J("tile_word_short", 420, 470, 80, "fichas"),
            J("tile_word_wide", 540, 470, 150, "fichas", "palavra escrita pelo jogo"),
            J("vfx_steam", 130, 230, 90, "trem parte"),
            J("vfx_success_check", 640, 212, 80, "frase certa"),
            J("vfx_confetti_burst", 640, 330, 300, "frase certa"),
            C("prop_clock", 1234, 340, 52),
            C("prop_lever", 1225, 560, 64),
            C("scenery_bench", 1185, 716, 130),
            C("scenery_crates_suitcase", 985, 716, 108),
            C("scenery_bunting", 175, 236, 190, "sempre", "repetir espelhado em x=1105"),
            C("host_lala_conductor", 58, 330, 80, "intro"),
            C("pose_lala_flag", 58, 330, 90, "trem parte"),
            C("pose_lala_celebrate", 58, 330, 80, "acerto"),
        ),
    },
    "mg_15": {
        "nome": "Escada Mágica (trocar uma letra)", "fundo": "splash_ilha2 (floresta)",
        "area_de_jogo": ((946, 188, 156, 146), (200, 180, 740, 260), (200, 466, 880, 110)),
        "pecas": (
            J("tile_letter", 320, 520, 84, "sempre", "letra Lexend no centro (casas e opções)"),
            J("slot_empty", 560, 320, 96, "casa que muda"),
            J("card_gato", 1024, 261, 108, "alvo", "medalhão do alvo (946, 188, 156, 146); card_pato é o outro"),
            J("vfx_magic_swirl", 560, 330, 210, "troca de letra"),
            J("vfx_sparkle_trail", 640, 300, 140, "acerto"),
            J("vfx_land_dust", 560, 420, 130, "sobe um degrau"),
            C("ladder_word_slots", 80, 540, 90),
            C("ladder_vines_lantern", 1228, 560, 74),
            C("prop_wand_stump", 1212, 716, 86),
            C("prop_butterfly", 58, 240, 40, "sempre", "voando"),
            C("scenery_treehouse", 1196, 430, 145),
            C("scenery_flowers", 900, 716, 140),
            C("scenery_monkey", 58, 372, 70),
            C("host_lala_by_ladder", 1080, 716, 130, "intro"),
            C("pose_lala_climb", 1080, 716, 120, "acerto"),
            C("pose_lala_celebrate_wand", 1080, 716, 110, "fim"),
        ),
    },
}


def _sobrepoe(a: tuple, b: tuple) -> bool:
    return a[0] < b[0] + b[2] and b[0] < a[0] + a[2] and a[1] < b[1] + b[3] and b[1] < a[1] + a[3]


def composicao_do_jogo(contexto: str, medidas: dict) -> dict:
    """Converte a composição em escala e retângulo na tela; enfeite não pode cobrir o jogo nem o poleiro."""
    jogo = COMPOSICAO[contexto]
    itens = []
    for peca, x, y, largura, quando, nota, camada in jogo["pecas"]:
        ident = f"{contexto}_{peca}"
        if ident not in medidas:
            raise Lote6Error(f"composição cita peça inexistente: {ident}")
        m = medidas[ident]
        escala = largura / m["largura"]
        retangulo = (round(x - m["pivo"][0] * escala), round(y - m["pivo"][1] * escala),
                     round(m["largura"] * escala), round(m["altura"] * escala))
        if camada == "enfeite":
            for area in (*jogo["area_de_jogo"], POLEIRO_DO_TUTOR):
                if _sobrepoe(retangulo, area):
                    raise Lote6Error(f"{ident} em {retangulo} cobre a área {area}")
        item = {"peca": ident, "camada": camada, "quando": quando, "x": x, "y": y, "escala": round(escala, 3),
                "retangulo_na_tela": list(retangulo)}
        if nota:
            item["nota"] = nota
        itens.append(item)
    return {"nome": jogo["nome"], "fundo_sugerido": jogo["fundo"],
            "area_de_jogo_do_codigo": [list(a) for a in jogo["area_de_jogo"]], "composicao": itens}


# ─────────────────────────── Saída ───────────────────────────

def _id_do_recorte(chave: str, nome: str) -> str:
    """Id do recorte bruto. Os nomes seguem a taxonomia da biblioteca (prefixo mg_, ui_ ou vfx_)."""
    if chave == "medals":
        return f"ui_typo_{nome}"
    if chave.startswith("mg"):
        return f"mg_{chave[2:]}_recorte_{nome}"
    return f"ui_zona_a_{nome}" if chave == "typo" else nome


def _pasta_do_recorte(chave: str, nome: str) -> tuple[str, str]:
    ident = _id_do_recorte(chave, nome)
    if chave == "medals":
        return ident, f"assets/art/ui/medals/{ident}.png"
    pasta = f"minigames/{chave}" if chave.startswith("mg") else "ui/zona_a" if chave == "typo" else "vfx"
    return ident, f"assets/art/{pasta}/{ident}.png"


def _job(contexto: str, desenhos: list) -> None:
    """desenhos: (id, mestra 2x, pivô lógico). Grava o job e os exports @2x."""
    lista = []
    for ident, mestra, pivo in sorted(desenhos, key=lambda d: d[0]):
        h, w = mestra.shape[:2]
        if w % 2 or h % 2:
            raise Lote6Error(f"{ident}: mestra 2x ímpar ({w}x{h})")
        lista.append({"id": ident, "width": w // 2, "height": h // 2, "pivot_x": float(pivo[0]),
                      "pivot_y": float(pivo[1]), "sockets": [], "rects": []})
    job = {"schema_version": 1, "context": contexto, "variants": [], "drawings": lista, "clips": []}
    gravar(f"art/jobs/{contexto}.job.json", json_bytes(job))


def _peca_empacotada(pecas: list, contexto: str, ident: str, mestra: np.ndarray, arquivo: str,
                     fonte: str) -> None:
    dados = png_bytes(mestra)
    gravar(f"art/export_{contexto}/2x/{ident}@2x.png", dados)
    gravar(arquivo, dados)
    pecas.append({"id": ident, "atlas": contexto, "source": fonte, "file": arquivo, "sha256": sha256(dados),
                  "size": [int(mestra.shape[1]), int(mestra.shape[0])]})


def gerar() -> None:
    pr = Pranchas()
    pecas: list = []
    contextos: list = []
    medidas: dict = {}
    pesos: dict = {}
    jogos: list = []

    # minijogos
    for contexto, lista in PECAS.items():
        numero = int(contexto[-2:])
        chave = f"mg{numero:02d}"
        desenhos, do_catalogo = [], []
        for peca in lista:
            mestra, m = montar_peca(pr, chave, peca)
            medidas[peca.id] = m
            desenhos.append((peca.id, mestra, m["pivo"]))
            _peca_empacotada(pecas, contexto, peca.id, mestra, f"assets/art/minigames/{chave}/{peca.id}.png",
                             pr.rel(chave))
            item = {"id": peca.id, "papel": peca.papel, "representa": peca.desc,
                    "largura_logica": m["largura"], "altura_logica": m["altura"], "pivo": m["pivo"],
                    "recorte_de": _id_do_recorte(chave, peca.origem)}
            for extra in ("areas_de_texto", "cor_do_texto_original", "no_do_fio"):
                if extra in m:
                    item[extra] = m[extra]
            do_catalogo.append(item)
        _job(contexto, desenhos)
        contextos.append(contexto)
        pesos[contexto] = sum(len(png_bytes(d[1])) for d in desenhos)
        jogo = {"numero": numero, "atlas": contexto, **composicao_do_jogo(contexto, medidas), "pecas": do_catalogo}
        jogos.append(jogo)
        print(f"{contexto}: {len(desenhos)} peças")

    # VFX universais
    desenhos, universais = [], []
    for ident, funcao, args, fonte, desc in VFX_UNIVERSAIS:
        mestra = funcao(pr, *args)
        mestra = alisar(mestra, 3)
        h, w = mestra.shape[:2]
        pivo = [w / 4, h / 4]
        desenhos.append((ident, mestra, pivo))
        _peca_empacotada(pecas, VFX_CONTEXTO, ident, mestra, f"assets/art/vfx/{ident}.png", pr.rel(fonte))
        universais.append({"id": ident, "papel": "vfx", "representa": desc, "largura_logica": w // 2,
                           "altura_logica": h // 2, "pivo": pivo})
    _job(VFX_CONTEXTO, desenhos)
    contextos.append(VFX_CONTEXTO)

    # Zona A
    mestra, zona = bloco_creme(pr)
    lado = ZONA_LADO // 2
    _peca_empacotada(pecas, ZONA_CONTEXTO, ZONA_ID, mestra, f"assets/art/ui/zona_a/ui_{ZONA_ID}.png", pr.rel("typo"))
    _job(ZONA_CONTEXTO, [(ZONA_ID, mestra, [lado / 2, lado / 2])])
    contextos.append(ZONA_CONTEXTO)
    margem = ZONA_MARGEM // 2
    gravar(f"{ATLAS_REL}/{ZONA_CONTEXTO}.9slice.json", json_bytes(
        {"schema_version": 1, "context": ZONA_CONTEXTO,
         "slices": {ZONA_ID: {"left": margem, "right": margem, "top": margem, "bottom": margem}}}))

    # insígnias das ilhas
    desenhos = []
    for base, letra, medalhao in INSIGNIAS:
        for ident, nome, util in ((base, letra, 116), (f"{base}_locked", medalhao, 126)):
            mestra = selo(pr, nome, util)
            desenhos.append((ident, mestra, [MEDALHA_LADO / 4, MEDALHA_LADO / 4]))
            _peca_empacotada(pecas, MEDALHAS_CONTEXTO, ident, mestra, f"assets/art/ui/medals/{ident}.png",
                             pr.rel("medals"))
    _job(MEDALHAS_CONTEXTO, desenhos)
    contextos.append(MEDALHAS_CONTEXTO)

    # catálogo: todas as peças auditadas, inclusive as que não entram em atlas
    recortes: dict = {}
    for chave in TABELA:
        for nome in TABELA[chave]:
            rgba = aparar(recortar(pr, chave, nome)[0])[0]
            ident, arquivo = _pasta_do_recorte(chave, nome)
            dados = png_bytes(rgba)
            gravar(arquivo, dados)
            pecas.append({"id": ident, "atlas": None, "source": pr.rel(chave), "file": arquivo,
                          "sha256": sha256(dados), "size": [int(rgba.shape[1]), int(rgba.shape[0])]})
            recortes.setdefault(chave, []).append(ident)
        print(f"catálogo {chave}: {len(TABELA[chave])} recortes")

    for jogo in jogos:
        jogo["recortes_catalogados"] = recortes[f"mg{jogo['numero']:02d}"]

    catalogo = {
        "schema_version": 1, "lote": LOTE,
        "notas": [
            "Coordenadas na tela virtual 1280x720; x e y são a posição do pivô e escala = tamanho na tela / lógico.",
            "Camadas: fundo (atrás do jogo), enfeite (fora da área de jogo e do poleiro do tutor, canto inferior "
            "esquerdo 0..190 x 560..720) e jogo (substitui ou anima um elemento desenhado hoje por código).",
            "Alvos em branco: o jogo escreve letra, sílaba ou palavra com Lexend nas areas_de_texto "
            "(x, y, largura, altura em px lógicos a partir do canto da peça).",
            "As peças de Lala das pranchas são poses de cena; o tutor continua no poleiro com o rig próprio.",
        ],
        "vfx_universal": {"atlas": VFX_CONTEXTO, "pecas": universais},
        "zona_a": {"atlas": ZONA_CONTEXTO, "id": ZONA_ID, "largura_logica": lado, "altura_logica": lado,
                   "margens_9slice": margem, **zona, "letras_catalogadas": recortes["typo"]},
        "insignias": {"atlas": MEDALHAS_CONTEXTO, "recortes_catalogados": recortes["medals"],
                      "por_ilha": [{"ilha": int(base[7:9]), "vogal": letra[-1].upper(), "conquistada": base,
                                    "bloqueada": f"{base}_locked"} for base, letra, _ in INSIGNIAS]},
        "vfx_catalogados": sorted(i for c, ids in recortes.items() if c.startswith("vfx_") for i in ids),
        "minijogos": jogos,
    }
    gravar("art/manifest/lote6_catalog.json", json_bytes(catalogo))

    ids = [(p["atlas"], p["id"]) for p in pecas]
    if len(set(ids)) != len(ids) or len({p["file"] for p in pecas}) != len(pecas):
        raise Lote6Error("id ou arquivo repetido no manifesto")
    fontes = [{"path": rel, "sha256": digest} for rel, digest in sorted(pr.usadas.items())]
    manifesto = {
        "schema_version": 1, "lote": LOTE,
        "notes": "Recortes das pranchas do lote 6 (minijogos, VFX, tipografia da Zona A e insígnias das ilhas). "
                 "Texto pintado dos alvos apagado por preenchimento harmônico; partículas universais em cinza para o "
                 "jogo tingir.",
        "sources": fontes, "atlases": contextos,
        "assets": sorted(pecas, key=lambda p: (p["atlas"] or "", p["id"])),
    }
    gravar("art/manifest/lote6_provenance.json", json_bytes(manifesto))

    print(f"Zona A: miolo {zona['cor_do_miolo']}, contraste {zona['contraste_com_2B2B2B']}:1")
    print(f"Peças empacotadas: {sum(1 for p in pecas if p['atlas'])} · só catalogadas: "
          f"{sum(1 for p in pecas if not p['atlas'])} · PNG solto dos minijogos: {sum(pesos.values())} bytes")


# ─────────────────────────── Folhas de contato dos atlas empacotados ───────────────────────────

CAPTURAS = "art/relatorios/capturas_alpha3"
FUNDOS_DE_PROVA = ((255, 0, 255), (16, 24, 64))


def _regioes_2x(contexto: str) -> list:
    """(id, imagem RGBA) de cada desenho, lidos da página @2x do atlas empacotado."""
    atlas = json.loads(ler(f"{ATLAS_REL}/{contexto}.atlas.json", 4 * 1024 * 1024).decode("utf-8-sig"))
    variante = next(v for v in atlas["variants"] if v["scale"] == 2)
    paginas = []
    for pagina in variante["pages"]:
        nome = str(pagina["file"])
        if Path(nome).name != nome:
            raise Lote6Error(f"{contexto}: página com caminho: {nome}")
        with Image.open(io.BytesIO(ler(f"{ATLAS_REL}/{nome}", MAX_OUTPUT_BYTES))) as imagem:
            paginas.append(imagem.convert("RGBA"))
    regioes = []
    for desenho in atlas["drawings"]:
        r = next(r for r in desenho["rects"] if r["scale"] == 2)
        regioes.append((desenho["id"], paginas[r["page"]].crop((r["x"], r["y"], r["x"] + r["width"],
                                                                 r["y"] + r["height"]))))
    return regioes


def folha_de_contato(contexto: str) -> np.ndarray:
    largura = 1500
    itens = []
    for ident, imagem in _regioes_2x(contexto):
        # tamanho lógico (metade da mestra); partículas pequenas ficam na mestra, para dar para ver a borda
        fator = 0.5 if max(imagem.size) > 120 else 1.0
        if fator != 1.0:
            imagem = Image.fromarray(reduzir(np.asarray(imagem), max(int(imagem.width * fator), 1),
                                             max(int(imagem.height * fator), 1)), "RGBA")
        itens.append((ident, imagem))
    x = y = linha = 0
    posicoes = []
    for ident, imagem in itens:
        celula = max(imagem.width, 6 * len(ident)) + 12
        if x + celula > largura and x:
            x, y, linha = 0, y + linha + 20, 0
        posicoes.append((x + 4, y + 4, ident, imagem))
        x += celula
        linha = max(linha, imagem.height)
    altura = y + linha + 24
    folha = Image.new("RGB", (largura, altura * len(FUNDOS_DE_PROVA)))
    for i, cor in enumerate(FUNDOS_DE_PROVA):
        painel = Image.new("RGBA", (largura, altura), cor + (255,))
        desenho = ImageDraw.Draw(painel)
        for px, py, ident, imagem in posicoes:
            painel.alpha_composite(imagem, (px, py))
            desenho.text((px, py + imagem.height + 3), ident, fill=(255, 255, 255, 255))
        folha.paste(painel.convert("RGB"), (0, i * altura))
    return np.asarray(folha.convert("RGBA"))


def capturas() -> None:
    for contexto in [*PECAS, VFX_CONTEXTO, ZONA_CONTEXTO, MEDALHAS_CONTEXTO]:
        dados = png_bytes(folha_de_contato(contexto))
        gravar(f"{CAPTURAS}/lote6_{contexto}.png", dados)
        print(f"{CAPTURAS}/lote6_{contexto}.png")


def main(argumentos: list | None = None) -> int:
    parser = argparse.ArgumentParser(description="Extrai e promove a arte do lote 6.")
    parser.add_argument("--capturas", action="store_true", help="folhas de contato dos atlas já empacotados")
    args = parser.parse_args(argumentos)
    try:
        if args.capturas:
            capturas()
        else:
            gerar()
    except Lote6Error as erro:
        print(f"ERRO: {erro}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
