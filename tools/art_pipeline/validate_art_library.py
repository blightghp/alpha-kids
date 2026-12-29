#!/usr/bin/env python3
"""
WBS 0.2.2 — Validador da Biblioteca Visual Modular, 9-Slice, Malhas 2D e Conformidade ISO
Normas: ISO/IEC/IEEE 29148 (REQ-ARC-001, REQ-VIS-001..005) & 04_INVENTARIO_ASSETS_VISUAIS_E_MESHES.md.

Executa sem dependências externas obrigatórias (lê cabeçalho binário IHDR dos PNGs diretamente):
  1. Validação de nomenclatura (regex estrita ui_|map_|env_|mg_|chr_|lex_|til_|vfx_);
  2. Validação de metadados *.9slice.json (margens L+R < Width e T+B < Height do PNG correspondente);
  3. Validação de rigs e malhas 2D *.rig.json (orçamento <= 220 vértices, pesos de ossos normalizados = 1.0,
     índices de triângulos dentro dos limites e UV em [0, 1]);
  4. Checklist de prontidão dos 38 ativos do LOTE 1 (Prova de Conceito: Tela de Mapa das Ilhas);
  5. Com --require-lote2 (Splash da Ilha 1): os 11 masters pintados (2× o tamanho lógico do job), os 23 masters do rig
     texturizado da Lalá (4×), os dois jobs de atlas, o manifesto de proveniência e os invariantes do lala.rig.json.
     Não depende de art/export_* nem de assets/art/_inbox_raw.
  6. Com --require-lote3 (Lucas, Bia e Tico): as 34 poses canônicas com o sha256 e o tamanho registrados nos manifestos
     (lado maior <= 1024 px), e o rig texturizado do Lucas (job, masters 4×, proveniência e invariantes do
     lucas.rig.json). Também não depende de art/export_* nem de assets/art/_inbox_raw.
  7. Com --require-lote3b (Bia e Tico): os rigs texturizados (job, masters 4×, proveniência, invariantes do
     bia.rig.json e do tico.rig.json) e os atlas bia_rig e tico_rig.
  8. Com --require-lote4 (casca do app): a biblioteca ui do manifesto lote4_ui_provenance.json, o job e o atlas
     ui_universal e o ui_universal.9slice.json que o jogo lê.
     Nenhum dos dois depende de art/export_* nem de assets/art/_inbox_raw.
  9. Com --require-lote5 (parallax, biblioteca, mapas e logo) e --require-lote6 (VFX, bloco creme da Zona A, insígnias e
     minijogos): o manifesto de proveniência (fontes e peças com sha256 e tamanho), os jobs e atlas, os arquivos de
     disposição lidos pelo jogo (*.layout.json) e o typo_zona_a.9slice.json. As fontes da caixa de entrada e os
     exports 2x só são comparados quando existem na máquina.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import os
import re
import stat
import struct
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
ART_ROOT = REPO_ROOT / "assets" / "art"

POST_V1_FORBIDDEN_FRAGMENTS = (
    "07_chefes_de_ilha_rigs_veiculos_vfx",
    "02_chefes_ilhas_04_a_06_pos_v1_jogos_eletronicos",
    "06_phase_building_ilha01_praia",
)

NAME_RE = re.compile(
    r"^(ui|map|env|mg|chr|lex|til|vfx)_([a-z0-9_]+?)(?:__(idle|hover|pressed|disabled|locked|active|unlocked|open|closed|cracking|open_glow|completed|f[0-9]{2}))?\.png$"
)

LOTE1_EXPECTED_REL_PATHS = [
    "maps/world_map/map_ocean_sky_horizon.png",
    "maps/world_map/map_ocean_water_body.png",
    "maps/world_map/map_ocean_caustics_tile.png",
    "maps/world_map/map_ocean_reef_corners.png",
    "maps/world_map/map_island_01_praia.png",
    "maps/world_map/map_island_02_floresta.png",
    "maps/world_map/map_island_03_arraial.png",
    "maps/world_map/map_isl03_bonfire_flipbook.png",
    "maps/world_map/map_island_04_rio.png",
    "maps/world_map/map_island_05_folclore.png",
    "maps/world_map/map_isl05_waterwheel.png",
    "maps/world_map/map_sailboat_wooden.png",
    "maps/world_map/map_trail_dash_segment.png",
    "maps/world_map/map_fish_ambient_sheet.png",
    "maps/world_map/map_fog_bank_gray.png",
    "ui/frames_9slice/ui_frame_wood_topbar_hud.png",
    "ui/frames_9slice/ui_frame_parchment_rope.png",
    "ui/frames_9slice/ui_deco_corner_leaves_l.png",
    "ui/frames_9slice/ui_deco_corner_leaves_r.png",
    "ui/frames_9slice/ui_plaque_island_wood__unlocked.png",
    "ui/frames_9slice/ui_plaque_island_wood__active.png",
    "ui/frames_9slice/ui_plaque_island_wood__locked.png",
    "ui/portraits/ui_portrait_lucas_medallion.png",
    "ui/portraits/ui_portrait_bia_medallion.png",
    "ui/portraits/ui_portrait_lala_hud_ring.png",
    "ui/hud_icons/ui_icon_star_gold.png",
    "ui/hud_icons/ui_icon_star_silver.png",
    "ui/hud_icons/ui_icon_sticker_cards.png",
    "ui/hud_icons/ui_icon_padlock_stone.png",
    "ui/hud_icons/ui_arrow_active_gold_down.png",
    "ui/hud_icons/ui_progress_bar_track.png",
    "ui/hud_icons/ui_progress_fill_orange.png",
    "ui/hud_icons/ui_progress_fill_green.png",
    "ui/buttons_9slice/ui_btn_orange__idle.png",
    "ui/buttons_9slice/ui_btn_purple__idle.png",
    "ui/buttons_9slice/ui_btn_blue__idle.png",
    "ui/buttons_9slice/ui_btn_cream__idle.png",
    "ui/buttons_9slice/ui_btn_green_cta__idle.png",
]


def _is_reparse_or_link(path: Path) -> bool:
    info = os.lstat(path)
    reparse = getattr(info, "st_file_attributes", 0) & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0x400)
    return stat.S_ISLNK(info.st_mode) or bool(reparse)


def _check_no_symlink_chain(path: Path, root: Path) -> None:
    """Bloqueia symlinks e junções NTFS (CWE-59) nos segmentos não resolvidos de `path` dentro de `root`."""
    try:
        rel = path.relative_to(root)
    except ValueError:
        try:
            rel = path.relative_to(root.resolve())
        except ValueError as exc:
            raise ValueError(f"caminho fora de {root.name}") from exc
    if any(p == ".." for p in rel.parts):
        raise ValueError(f"travessia '..' fora de {root.name}")
    cur = root
    for part in rel.parts:
        cur = cur / part
        if os.path.lexists(cur) and _is_reparse_or_link(cur):
            raise ValueError(f"symlink ou junção não permitido (CWE-59): {cur.name}")


def _has_post_v1_fragment(rel_path: str) -> bool:
    low = rel_path.replace("\\", "/").lower()
    return any(frag in low for frag in POST_V1_FORBIDDEN_FRAGMENTS)


def read_png_dimensions(png_path: Path) -> tuple[int, int]:
    _check_no_symlink_chain(png_path, REPO_ROOT)
    _check_no_symlink_chain(png_path, ART_ROOT)
    resolved = png_path.resolve()
    if not resolved.is_relative_to(REPO_ROOT.resolve()) or not resolved.is_relative_to(ART_ROOT.resolve()):
        raise ValueError("PNG fora de assets/art")
    if not resolved.is_file():
        raise ValueError("não é um arquivo comum")
    with resolved.open("rb") as handle:
        header = handle.read(24)
    if len(header) < 24 or header[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("Assinatura PNG inválida")
    width, height = struct.unpack(">II", header[16:24])
    return int(width), int(height)


# ───────────────────────────── Leitura protegida ─────────────────────────────

MAX_JSON_BYTES = 4 << 20
MAX_PNG_BYTES = 32 << 20
# JSON válido com formato errado vira erro de validação, nunca exceção
MALFORMED = (AttributeError, TypeError, KeyError, ValueError, IndexError, OverflowError, RecursionError)


def read_confined(path: Path, root: Path, limit: int) -> bytes:
    """Lê um arquivo dentro de `root` (CWE-22), sem symlinks/junções desde a raiz do repo (CWE-59) e até `limit` bytes (CWE-400)."""
    _check_no_symlink_chain(path, REPO_ROOT)
    _check_no_symlink_chain(path, root)
    resolved = path.resolve()
    if not resolved.is_relative_to(root.resolve()):
        raise ValueError(f"caminho fora de {root.name}")
    if not resolved.is_file():
        raise ValueError("não é um arquivo comum")
    with resolved.open("rb") as handle:
        data = handle.read(limit + 1)
    if len(data) > limit:
        raise ValueError(f"passa de {limit} bytes")
    return data


def read_checked(path: Path, root: Path, limit: int, errors: list[str], lote: str) -> bytes | None:
    try:
        name = path.relative_to(REPO_ROOT).as_posix()
    except ValueError:
        name = path.as_posix()
    try:
        _check_no_symlink_chain(path, REPO_ROOT)
    except (OSError, ValueError) as exc:
        errors.append(f"Arquivo recusado ({name}): {exc}")
        return None
    if not os.path.lexists(path):
        errors.append(f"Arquivo do {lote} ausente: {name}")
        return None
    try:
        return read_confined(path, root, limit)
    except (OSError, ValueError) as exc:
        errors.append(f"Arquivo recusado ({name}): {exc}")
        return None


def png_size(data: bytes) -> tuple[int, int] | None:
    if len(data) < 24 or data[:8] != b"\x89PNG\r\n\x1a\n":
        return None
    width, height = struct.unpack(">II", data[16:24])
    return int(width), int(height)


# ─────────────────────────── LOTE 2 — Splash da Ilha 1 e rig texturizado da Lalá ───────────────────────────

JOBS_DIR = REPO_ROOT / "art" / "jobs"
PROVENANCE_PATH = REPO_ROOT / "art" / "manifest" / "lote2_provenance.json"
LOTE2_RIG_DIR = "characters/lala/rig"
LOTE2_RIG_JSON = f"{LOTE2_RIG_DIR}/lala.rig.json"
LALA_RIG_PROVENANCE_PATH = REPO_ROOT / "art" / "manifest" / "lala_rig_provenance.json"  # gravado por build_lala_rig.py

# id do desenho -> caminho do master (relativo a assets/art); master = 2× o tamanho lógico do job splash_ilha1
LOTE2_SPLASH_MASTERS = {
    "env_isl01_l1_sky_horizon": "environments/wallpapers_parallax/env_isl01_l1_sky_horizon.png",
    "env_isl01_l2_promontory_lighthouse": "environments/wallpapers_parallax/env_isl01_l2_promontory_lighthouse.png",
    "env_isl01_l3_pier_shore": "environments/wallpapers_parallax/env_isl01_l3_pier_shore.png",
    "env_isl01_l4_foreground_left": "environments/wallpapers_parallax/env_isl01_l4_foreground_left.png",
    "env_isl01_l4_foreground_right": "environments/wallpapers_parallax/env_isl01_l4_foreground_right.png",
    "env_isl01_lighthouse_beam_cone": "environments/wallpapers_parallax/env_isl01_lighthouse_beam_cone.png",
    "env_isl01_sailboat_far": "environments/wallpapers_parallax/env_isl01_sailboat_far.png",
    "env_isl01_sailboat_right": "environments/wallpapers_parallax/env_isl01_sailboat_right.png",
    "env_isl01_sailboat_main": "environments/wallpapers_parallax/env_isl01_sailboat_main.png",
    "env_isl01_crab_idle": "environments/wallpapers_parallax/env_isl01_crab_idle.png",
    "vfx_floating_notes_beam": "vfx/vfx_floating_notes_beam.png",
}

# bicos da sincronia labial, do fechado ao mais aberto
LALA_BEAKS = ("closed", "soft", "round_o", "open_small", "open_mid", "open_wide", "open_max")

# id da região -> arquivo do master em characters/lala/rig; master = 4× o tamanho lógico do job lala_rig
LOTE2_RIG_MASTERS = {
    "chr_lala_head_beakless": "chr_lala_head_beakless.png",
    "chr_lala_head_victory": "chr_lala_head_victory.png",
    "chr_lala_head_gentle_doubt": "chr_lala_head_gentle_doubt.png",
    "chr_lala_head_incentive": "chr_lala_head_incentive.png",
    "chr_lala_head_startled": "chr_lala_head_startled.png",
    "chr_lala_head_courageous": "chr_lala_head_courageous.png",
    **{f"chr_lala_beak_{name}": f"chr_lala_beak_{name}.png" for name in LALA_BEAKS},
    "chr_lala_eyelid_closed": "chr_lala_eyelid__closed.png",
    "chr_lala_torso_belly": "chr_lala_torso_belly.png",
    "chr_lala_tail_fan": "chr_lala_tail_fan.png",
    "chr_lala_legs_anklet_compass": "chr_lala_legs_anklet_compass.png",
    "chr_lala_wing_front_folded": "chr_lala_wing_front_folded.png",
    "chr_lala_wing_far_point": "chr_lala_wing_far_point.png",
    "chr_lala_wing_front_open": "chr_lala_wing_front_open.png",
    "chr_lala_wing_back_open": "chr_lala_wing_back_open.png",
    "chr_lala_prop_compass_open": "chr_lala_prop_compass_open.png",
    "chr_lala_prop_perch_wood_sign": "chr_lala_prop_perch_wood_sign.png",
}

# Pais dos 15 primeiros ossos (LalaBoneId): o runtime repassa as rotações do esqueleto do domínio por índice
LALA_CANONICAL_PARENTS = (-1, 0, 1, 2, 1, 1, 1, 6, 7, 8, 6, 10, 11, 6, 13)
LALA_BONE_COUNT = 18
LALA_EXPRESSIONS = ("Neutral", "Victory", "GentleDoubt", "Encouraging", "Speaking", "ComicStartle")
# Vértices visíveis por perfil: LOW só malhas leves, MÉDIO só o tronco completo, ALTO/MUITO ALTO tudo
LALA_TIER_VERTEX_LIMITS = {"LOW": 28, "MEDIUM": 40, "HIGH": 84}


def load_json_object(path: Path, errors: list[str], lote: str = "Lote 2") -> dict | None:
    try:
        name = path.relative_to(REPO_ROOT).as_posix()
    except ValueError:
        name = path.as_posix()
    try:
        _check_no_symlink_chain(path, REPO_ROOT)
    except (OSError, ValueError) as exc:
        errors.append(f"JSON recusado ({name}): {exc}")
        return None
    if not os.path.lexists(path):
        errors.append(f"Arquivo do {lote} ausente: {name}")
        return None
    try:
        data = json.loads(read_confined(path, REPO_ROOT, MAX_JSON_BYTES).decode("utf-8"))
    except (OSError, ValueError, RecursionError) as exc:
        errors.append(f"JSON ilegível ({path.name}): {exc}")
        return None
    if not isinstance(data, dict):
        errors.append(f"JSON deveria ser um objeto: {path.name}")
        return None
    return data


def check_lote2_masters(context: str, masters: dict[str, str], folder: str, scale: int, errors: list[str]) -> int:
    """Confere o job do contexto (mesmos ids) e cada master (existe e mede <scale>× o lógico). Devolve os presentes."""
    job = load_json_object(JOBS_DIR / f"{context}.job.json", errors)
    sizes: dict[str, tuple[int, int]] = {}
    if job is not None:
        if job.get("context") != context:
            errors.append(f"[{context}.job.json] context = '{job.get('context')}' (esperado '{context}')")
        sizes = {d["id"]: (int(d["width"]), int(d["height"])) for d in job.get("drawings", [])}
        if set(sizes) != set(masters):
            errors.append(f"[{context}.job.json] desenhos diferem do Lote 2: faltam {sorted(set(masters) - set(sizes))}, "
                          f"sobram {sorted(set(sizes) - set(masters))}")

    present = 0
    for drawing_id, rel in masters.items():
        path = ART_ROOT / folder / rel
        if not path.is_file():
            errors.append(f"Master do Lote 2 ausente: {path.relative_to(ART_ROOT).as_posix()}")
            continue
        present += 1
        if drawing_id not in sizes:
            continue
        try:
            actual = read_png_dimensions(path)
        except ValueError:
            continue  # já relatado pela varredura geral
        expected = (sizes[drawing_id][0] * scale, sizes[drawing_id][1] * scale)
        if actual != expected:
            errors.append(f"Master {path.name} mede {actual[0]}x{actual[1]} (esperado {expected[0]}x{expected[1]}, "
                          f"{scale}x o lógico do job)")
    return present


def check_lala_rig_provenance(errors: list[str]) -> set[str]:
    """Manifesto do build_lala_rig.py: fontes com SHA-256 e cada master igual ao output_sha256 gravado."""
    data = load_json_object(LALA_RIG_PROVENANCE_PATH, errors)
    if data is None:
        return set()
    name = LALA_RIG_PROVENANCE_PATH.name
    if data.get("schema_version") != 1 or data.get("rig") != "lala_textured":
        errors.append(f"[{name}] schema_version/rig inesperados")
    covered: set[str] = set()
    for region in data.get("regions") or []:
        region_id = str(region.get("region"))
        rel = LOTE2_RIG_MASTERS.get(region_id)
        if rel is None:
            errors.append(f"[{name}] região desconhecida: {region_id}")
            continue
        covered.add(region_id)
        sources = region.get("sources") or []
        if not sources or any(not is_repo_relative(str(s.get("path", "")))
                              or not SHA256_RE.fullmatch(str(s.get("sha256", "")))
                              or not isinstance(s.get("c2pa"), bool) for s in sources):
            errors.append(f"[{name}] fonte inválida na região {region_id}")
        master = ART_ROOT / LOTE2_RIG_DIR / rel
        if region.get("produced_by") != master.relative_to(REPO_ROOT).as_posix():
            errors.append(f"[{name}] produced_by inesperado na região {region_id}")
        content = read_checked(master, ART_ROOT, MAX_PNG_BYTES, errors, "Lote 2")
        if content is not None and hashlib.sha256(content).hexdigest() != region.get("output_sha256"):
            errors.append(f"[{name}] {rel} difere do output_sha256 (o retoque vai nas peças, depois build_lala_rig.py)")
    if missing := sorted(set(LOTE2_RIG_MASTERS) - covered):
        errors.append(f"[{name}] sem proveniência: {missing[:4]} ({len(missing)} ids)")
    return covered


def check_lote2_provenance(errors: list[str]) -> bool:
    before = len(errors)
    data = load_json_object(PROVENANCE_PATH, errors)
    if data is None:
        return False
    if data.get("schema_version") != 1 or data.get("lote") != 2:
        errors.append("[lote2_provenance.json] schema_version/lote inesperados")

    covered: set[str] = set()
    for entry in data.get("sources") or []:
        path = str(entry.get("path", ""))
        if not path or path.startswith(("/", "\\")) or ":" in path or "\\" in path or ".." in path.split("/"):
            errors.append(f"[lote2_provenance.json] caminho não relativo: '{path}'")
        if not re.fullmatch(r"[0-9a-f]{64}", str(entry.get("sha256", ""))):
            errors.append(f"[lote2_provenance.json] sha256 inválido: {path}")
        if not isinstance(entry.get("c2pa"), bool):
            errors.append(f"[lote2_provenance.json] campo c2pa ausente: {path}")
        covered.update(entry.get("ids") or [])

    covered |= check_lala_rig_provenance(errors)
    missing = sorted((set(LOTE2_SPLASH_MASTERS) | set(LOTE2_RIG_MASTERS)) - covered)
    if missing:
        errors.append(f"[lote2_provenance.json] sem fonte registrada para: {missing[:6]} ({len(missing)} ids)")
    return len(errors) == before


def check_lala_rig(errors: list[str]) -> bool:
    before = len(errors)
    rig = load_json_object(ART_ROOT / LOTE2_RIG_JSON, errors)
    if rig is None:
        return False

    def fail(message: str) -> None:
        errors.append(f"[lala.rig.json] {message}")

    for key, expected in (("schemaVersion", 1), ("rigId", "lala_textured"), ("atlasContext", "lala_rig")):
        if rig.get(key) != expected:
            fail(f"{key} = {rig.get(key)!r} (esperado {expected!r})")

    bones = rig.get("bones") or []
    if rig.get("boneCount") != LALA_BONE_COUNT or len(bones) != LALA_BONE_COUNT:
        fail(f"boneCount/bones != {LALA_BONE_COUNT}")
    for index, bone in enumerate(bones):
        parent = bone.get("parent", -2)
        if (parent != -1) if index == 0 else not 0 <= parent < index:
            fail(f"osso '{bone.get('id')}' precisa ter um pai de índice menor")
        if index < len(LALA_CANONICAL_PARENTS) and parent != LALA_CANONICAL_PARENTS[index]:
            fail(f"osso '{bone.get('id')}' diverge do esqueleto canônico (LalaBoneId)")

    def chain_ok(upper: object, lower: object, tip: object) -> bool:
        if not all(isinstance(i, int) and 0 <= i < len(bones) for i in (upper, lower, tip)):
            return False
        return bones[lower].get("parent") == upper and bones[tip].get("parent") == lower

    wing = (rig.get("ik") or {}).get("farWing") or {}
    if not chain_ok(wing.get("upper"), wing.get("lower"), wing.get("tip")):
        fail("cadeia de IK da asa distante inválida")
    crest = rig.get("crest") or {}
    if not chain_ok(crest.get("root"), crest.get("mid"), crest.get("tip")):
        fail("cadeia do topete inválida")

    mesh_vertices: dict[str, int] = {}
    for mesh in rig.get("meshes") or []:
        mesh_id = mesh.get("id")
        count = len(mesh.get("vertices", [])) // 2
        if mesh_id in mesh_vertices:
            fail(f"malha repetida: {mesh_id}")
        mesh_vertices[mesh_id] = count
        if mesh.get("regionId") not in LOTE2_RIG_MASTERS:
            fail(f"malha {mesh_id}: região desconhecida {mesh.get('regionId')}")
        if any(not 0.0 <= value <= 1.0 for value in mesh.get("uvs", [])):
            fail(f"malha {mesh_id}: UV fora de [0, 1]")
        weights = mesh.get("weights", [])
        if len(weights) != count:
            fail(f"malha {mesh_id}: {len(weights)} pesos para {count} vértices")
        for pairs in weights:
            if not 1 <= len(pairs) <= 4 or any(not 0 <= b < LALA_BONE_COUNT or w < 0 for b, w in pairs):
                fail(f"malha {mesh_id}: peso inválido {pairs}")
                break

    slots: dict[str, dict] = {}
    for slot in rig.get("slots") or []:
        if slot.get("id") in slots:
            fail(f"slot repetido: {slot.get('id')}")
        attachments = slot.get("attachments") or {}
        slots[slot.get("id")] = attachments
        for name, attachment in attachments.items():
            for key in ("mesh", "liteMesh"):
                if (key == "mesh" or key in attachment) and attachment.get(key) not in mesh_vertices:
                    fail(f"slot {slot.get('id')}/{name}: malha inexistente {attachment.get(key)}")
            if attachment.get("region") not in LOTE2_RIG_MASTERS:
                fail(f"slot {slot.get('id')}/{name}: região inexistente {attachment.get('region')}")

    if (rig.get("perch") or {}).get("region") not in LOTE2_RIG_MASTERS:
        fail("região do poleiro inexistente")

    # sincronia labial no bico: o silêncio é o bico fechado e os limiares crescem a cada nível
    lip = rig.get("lipSync") or {}
    levels = lip.get("levels") or []
    if lip.get("slot") != "beak" or not 2 <= len(levels) <= 8:
        fail("lipSync deve usar o slot 'beak' com 2 a 8 níveis")
    previous = 0.0
    for index, level in enumerate(levels):
        if level.get("attachment") not in slots.get("beak", {}):
            fail(f"lipSync: anexo inexistente {level.get('attachment')}")
        if index == 0:
            if level.get("attachment") != "closed":
                fail("lipSync: o silêncio deve ser o bico fechado")
            continue
        opens, closes = level.get("open", 0), level.get("close", 0)
        if not (0 < closes <= opens <= 1 and opens > previous):
            fail(f"lipSync: limiares fora de ordem em {level.get('attachment')}")
        previous = opens

    blink = rig.get("blink") or {}
    if (blink.get("slot") != "eyelid" or blink.get("attachment") not in slots.get("eyelid", {})
            or blink.get("whenHead") != ["beakless"] or "beakless" not in slots.get("head", {})):
        fail("blink deve usar a pálpebra só na cabeça sem bico ('beakless')")

    states = rig.get("states") or {}
    if set(states) != set(LALA_EXPRESSIONS):
        fail(f"estados diferentes das expressões do domínio: {sorted(states)}")
    for state, chosen in states.items():
        for slot_id, name in chosen.items():
            if slot_id == "beak" and name == "lip":
                continue
            if name not in slots.get(slot_id, {}):
                fail(f"estado {state}: anexo inexistente {slot_id}/{name}")
        # a cabeça sem bico precisa do bico da fala; as outras cabeças já têm o bico pintado
        if (chosen.get("head") == "beakless") != (chosen.get("beak") == "lip"):
            fail(f"estado {state}: a cabeça 'beakless' e o bico em 'lip' andam juntos")
    for state in ("Neutral", "Speaking"):
        if (states.get(state) or {}).get("beak") != "lip":
            fail(f"estado {state}: o bico precisa seguir a fala")

    looks = rig.get("looks")
    if looks is not None:
        if not isinstance(looks, dict) or len(looks) > 8:
            fail("looks deve ser objeto com no máximo 8 visuais")
        else:
            for look_id, overrides in looks.items():
                if not re.fullmatch(r"[a-z][a-z0-9_]*", str(look_id)) or not isinstance(overrides, dict) or not overrides:
                    fail(f"visual {look_id!r} inválido ou vazio")
                    continue
                for slot_id, name in overrides.items():
                    if slot_id not in slots:
                        fail(f"visual {look_id!r}: slot inexistente {slot_id!r}")
                    elif name is not None and name not in slots[slot_id]:
                        fail(f"visual {look_id!r}: anexo inexistente {slot_id}/{name}")

    clips = rig.get("clips") or []
    if len({c.get("id") for c in clips}) != len(clips):
        fail("clipes com id repetido")
    if [c.get("id") for c in clips if c.get("loop")] != ["idle"]:
        fail("deve haver exatamente um clipe em laço, 'idle'")
    for clip in clips:
        if clip.get("expression") not in states:
            fail(f"clipe {clip.get('id')}: expressão sem estado")
        if not clip.get("loop") and not max(clip.get("durationSeconds", 0), clip.get("maxSeconds", 0)) > 0:
            fail(f"clipe {clip.get('id')}: sem duração")
        clip_overrides = clip.get("overrides")
        if clip_overrides is not None:
            if not isinstance(clip_overrides, dict):
                fail(f"clipe {clip.get('id')}: overrides inválido")
            else:
                for slot_id, name in clip_overrides.items():
                    if slot_id not in slots:
                        fail(f"clipe {clip.get('id')}: slot inexistente em overrides {slot_id!r}")
                    elif name is not None and name not in slots[slot_id]:
                        fail(f"clipe {clip.get('id')}: anexo inexistente em overrides {slot_id}/{name}")
        if clip.get("trigger") == "timer" and not clip.get("repeatSeconds", 0) > 0:
            fail(f"clipe {clip.get('id')}: repetição sem repeatSeconds")

    if len(errors) == before:
        check_lala_vertex_budgets(mesh_vertices, slots, states, lip, blink, fail)
    return len(errors) == before


def check_lala_vertex_budgets(mesh_vertices: dict, slots: dict, states: dict, lip: dict, blink: dict, fail) -> None:
    """Pior caso visível de cada estado (bico da fala e pálpebra do piscar inclusos) dentro do orçamento do perfil."""
    for state, chosen in states.items():
        visible = dict(chosen)
        if visible.get(lip["slot"]) == "lip":
            visible[lip["slot"]] = max((level["attachment"] for level in lip["levels"]),
                                       key=lambda name: mesh_vertices[slots[lip["slot"]][name]["mesh"]])
        if visible.get("head") in blink["whenHead"]:
            visible[blink["slot"]] = blink["attachment"]
        for tier, limit in LALA_TIER_VERTEX_LIMITS.items():
            total = 0
            for slot_id, name in visible.items():
                attachment = slots[slot_id][name]
                lite = tier == "LOW" or (tier == "MEDIUM" and slot_id != "torso")
                total += mesh_vertices[attachment.get("liteMesh", attachment["mesh"]) if lite else attachment["mesh"]]
            if total > limit:
                fail(f"estado {state} no perfil {tier}: {total} vértices visíveis (limite {limit})")


def check_lote2(errors: list[str]) -> str:
    splash = check_lote2_masters("splash_ilha1", LOTE2_SPLASH_MASTERS, "", 2, errors)
    rig = check_lote2_masters("lala_rig", LOTE2_RIG_MASTERS, LOTE2_RIG_DIR, 4, errors)
    provenance_ok = check_lote2_provenance(errors)
    rig_ok = check_lala_rig(errors)
    return (f"Prontidão Lote 2 : {splash}/{len(LOTE2_SPLASH_MASTERS)} masters do splash, "
            f"{rig}/{len(LOTE2_RIG_MASTERS)} masters do rig | proveniência: {'OK' if provenance_ok else 'FALHA'} "
            f"| lala.rig.json: {'OK' if rig_ok else 'FALHA'}")


# ─────────────────────────── LOTE 3 — poses de Lucas, Bia e Tico e rig texturizado do Lucas ───────────────────────────

LOTE3_POSES = {
    "lucas": ("compass", "damage", "falling", "gentle_doubt", "incentive", "jumping", "learn_explain", "map", "moving",
              "pose_idle", "pose_victory", "speaking"),
    "bia": ("falling", "gentle_doubt", "incentive", "jumping", "learn_explain", "map", "moving", "pose_idle",
            "pose_idle_alt", "pose_victory"),
    "tico": ("attack_move", "damage", "diving", "flying_idle", "gentle_doubt", "impulse", "incentive", "learn_explain",
             "map", "moving", "pose_idle", "pose_victory"),
}
LOTE3_MANIFESTS = {"lote3_provenance.json": ("lucas",), "lote3b_provenance.json": ("bia", "tico")}
POSE_MAX_SIDE = 1024

# Rigs texturizados de 19 ossos; master = 4× o tamanho lógico do job <personagem>_rig
RIG_BONE_COUNT = 19
RIG_TIER_VERTEX_LIMITS = {"LOW": 96, "MEDIUM": 112, "HIGH": 112}
TEXTURED_RIGS = {
    # personagem: (rigId, driver, artigo para as mensagens)
    "lucas": ("lucas_textured", "poses", "do Lucas"),
    "bia": ("bia_textured", "poses", "da Bia"),
    "tico": ("tico", "domainSkeleton", "do Tico"),
}
TICO_HOST_CLIPS = ("greet", "speak", "sneeze", "celebrate")    # sem eles o TicoHostActor fica no desenho em código
ATLAS_ID_RE = re.compile(r"[a-z0-9]+(_[a-z0-9]+)*")    # ToonAtlasNaming.IsValidId
SHA256_RE = re.compile(r"[0-9a-f]{64}")


def is_repo_relative(path: str) -> bool:
    return (bool(path) and not path.startswith(("/", "\\")) and ":" not in path and "\\" not in path
            and ".." not in path.split("/"))


def check_pose_manifest(name: str, characters: tuple[str, ...], errors: list[str]) -> dict[str, int]:
    """Cada pose esperada registrada no manifesto e igual ao master em disco. Devolve os presentes por personagem."""
    present = {character: 0 for character in characters}
    data = load_json_object(REPO_ROOT / "art" / "manifest" / name, errors, "Lote 3")
    if data is None:
        return present
    if data.get("schema_version") != 1:
        errors.append(f"[{name}] schema_version inesperado")

    expected = {f"assets/art/characters/{c}/chr_{c}_{pose}.png": c for c in characters for pose in LOTE3_POSES[c]}
    covered: set[str] = set()
    for entry in data.get("sources") or []:
        source, master = str(entry.get("path", "")), str(entry.get("produced_by", ""))
        if not is_repo_relative(source) or not is_repo_relative(master):
            errors.append(f"[{name}] caminho não relativo: '{source}' -> '{master}'")
            continue
        for key in ("sha256", "output_sha256"):
            if not SHA256_RE.fullmatch(str(entry.get(key, ""))):
                errors.append(f"[{name}] {key} inválido: {master}")
        if not isinstance(entry.get("c2pa"), bool):
            errors.append(f"[{name}] campo c2pa ausente: {source}")
        if master not in expected:
            errors.append(f"[{name}] master fora da lista do Lote 3: {master}")
            continue

        covered.add(master)
        path = REPO_ROOT / master
        if not path.is_file():
            errors.append(f"Master do Lote 3 ausente: {master}")
            continue
        present[expected[master]] += 1
        try:
            actual_sha = hash_confined(path, REPO_ROOT, MAX_PNG_BYTES)
        except (OSError, ValueError) as exc:
            errors.append(f"[{name}] master recusado ({master}): {exc}")
            continue
        if actual_sha != entry.get("output_sha256"):
            errors.append(f"[{name}] {master} mudou depois da promoção (rode o script de promoção de novo)")
        try:
            size = read_png_dimensions(path)
        except ValueError:
            continue  # já relatado pela varredura geral
        if list(size) != entry.get("output_size") or max(size) > POSE_MAX_SIDE:
            errors.append(f"{master} mede {size[0]}x{size[1]} (manifesto {entry.get('output_size')}, "
                          f"lado maior até {POSE_MAX_SIDE})")

    if missing := sorted(set(expected) - covered):
        errors.append(f"[{name}] sem fonte registrada para {len(missing)} pose(s): {missing[:4]}")
    return present


def check_rig_masters(character: str, lote: str, errors: list[str]) -> tuple[set[str], int]:
    """Ids do job <personagem>_rig e quantos masters (4× o lógico) estão em characters/<personagem>/rig."""
    context = f"{character}_rig"
    owner = TEXTURED_RIGS[character][2]
    rig_dir = ART_ROOT / "characters" / character / "rig"
    job = load_json_object(JOBS_DIR / f"{context}.job.json", errors, lote)
    if job is None:
        return set(), 0
    if job.get("context") != context:
        errors.append(f"[{context}.job.json] context = '{job.get('context')}' (esperado '{context}')")

    ids: set[str] = set()
    hashes: dict[str, str] = {}
    present = 0
    for drawing in job.get("drawings") or []:
        drawing_id = str(drawing.get("id", ""))
        if not ATLAS_ID_RE.fullmatch(drawing_id) or len(drawing_id) > 96 or drawing_id in ids:
            errors.append(f"[{context}.job.json] id inválido ou repetido: '{drawing_id}'")
            continue
        ids.add(drawing_id)
        path = rig_dir / f"{drawing_id}.png"
        if not path.is_file():
            errors.append(f"Master do rig {owner} ausente: {path.relative_to(ART_ROOT).as_posix()}")
            continue
        data = read_checked(path, ART_ROOT, MAX_PNG_BYTES, errors, lote)
        if data is None:
            continue
        present += 1
        hashes[drawing_id] = hashlib.sha256(data).hexdigest()
        size = png_size(data)
        if size is None:
            continue    # já relatado pela varredura geral
        expected = (int(drawing.get("width", 0)) * 4, int(drawing.get("height", 0)) * 4)
        if size != expected:
            errors.append(f"Master {path.name} mede {size[0]}x{size[1]} (esperado {expected[0]}x{expected[1]})")

    name = f"{context}_provenance.json"
    provenance = load_json_object(REPO_ROOT / "art" / "manifest" / name, errors, lote)
    if provenance is not None:
        covered = set()
        for region in provenance.get("regions") or []:
            region_id = str(region.get("region"))
            covered.add(region_id)
            if region_id in hashes and hashes[region_id] != region.get("output_sha256"):
                errors.append(f"Master {region_id}.png difere do output_sha256 da proveniência "
                              f"(o retoque vai nas peças, depois build_{context}.py sem --from-masters)")
            for source in region.get("sources") or []:
                if not is_repo_relative(str(source.get("path", ""))) or not SHA256_RE.fullmatch(str(source.get("sha256", ""))):
                    errors.append(f"[{name}] fonte inválida na região {region_id}")
        if missing := sorted(ids - covered):
            errors.append(f"[{name}] sem proveniência: {missing[:4]} ({len(missing)} ids)")
    return ids, present


def check_textured_rig(character: str, region_ids: set[str], lote: str, errors: list[str]) -> bool:
    before = len(errors)
    rig_id, driver, _ = TEXTURED_RIGS[character]
    file_name = f"{character}.rig.json"
    rig = load_json_object(ART_ROOT / "characters" / character / "rig" / file_name, errors, lote)
    if rig is None:
        return False

    def fail(message: str) -> None:
        errors.append(f"[{file_name}] {message}")

    for key, expected in (("schemaVersion", 1), ("rigId", rig_id), ("atlasContext", f"{character}_rig"),
                          ("driver", driver)):
        if rig.get(key) != expected:
            fail(f"{key} = {rig.get(key)!r} (esperado {expected!r})")

    bones = rig.get("bones") or []
    if rig.get("boneCount") != RIG_BONE_COUNT or len(bones) != RIG_BONE_COUNT:
        fail(f"boneCount/bones != {RIG_BONE_COUNT}")
    names = [bone.get("id") for bone in bones]
    if len(set(names)) != len(names):
        fail("ossos com id repetido")
    for index, bone in enumerate(bones):
        parent = bone.get("parent", -2)
        if (parent != -1) if index == 0 else not 0 <= parent < index:
            fail(f"osso '{bone.get('id')}' precisa ter um pai de índice menor")
        if driver == "domainSkeleton" and index < len(LALA_CANONICAL_PARENTS) and parent != LALA_CANONICAL_PARENTS[index]:
            fail(f"osso '{bone.get('id')}' diverge do esqueleto canônico (LalaBoneId)")

    # Mesmas referências que o TexturedRigDocument do jogo recusa (senão o Lucas cai no desenho em código sem aviso)
    def need_bone(bone, where: str) -> None:
        if bone not in names:
            fail(f"{where}: osso inexistente {bone!r}")

    roles = rig.get("roles") or {}
    if driver == "poses":    # no esqueleto do domínio os papéis são os ossos canônicos
        for role in sorted({"root", "chest", "head", *roles}):
            need_bone(roles.get(role), f"roles.{role}")
    else:
        crest = rig.get("crest") or {}
        links = (crest.get("root"), crest.get("mid"), crest.get("tip"))
        if not (all(isinstance(i, int) and 0 <= i < len(bones) for i in links)
                and bones[links[1]].get("parent") == links[0] and bones[links[2]].get("parent") == links[1]):
            fail("cadeia do cachecol (crest) inválida")
        if (rig.get("perch") or {}).get("region") not in region_ids:
            fail("região do poleiro inexistente")

    point = (rig.get("ik") or {}).get("point") or {}
    chain = (point.get("upper"), point.get("lower"), point.get("tip"))
    if not (all(isinstance(i, int) and 0 <= i < len(bones) for i in chain)
            and bones[chain[1]].get("parent") == chain[0] and bones[chain[2]].get("parent") == chain[1]):
        fail("cadeia de IK do braço que aponta inválida")
    else:
        upper, lower, tip = chain
        for index, bone in enumerate(bones):
            parent = bone.get("parent")
            if (parent == upper and index != lower) or (parent == lower and index != tip) or parent == tip:
                fail(f"osso '{bone.get('id')}' não pode pender da cadeia de IK")

    motion = rig.get("motion") or {}
    for key in ("breath", "breathLite"):
        for bone in motion.get(key) or []:
            need_bone(bone, f"motion.{key}")
    gesture = motion.get("gesture")
    if gesture is not None and not isinstance(gesture, dict):
        fail("motion.gesture precisa mapear osso -> graus")
    else:
        for bone in gesture or {}:
            need_bone(bone, "motion.gesture")
    for expression, entries in (rig.get("poses") or {}).items():
        if expression not in LALA_EXPRESSIONS:
            fail(f"pose de expressão desconhecida: {expression}")
        if not isinstance(entries, dict):
            fail(f"poses.{expression} precisa mapear osso -> graus")
            continue
        for bone in entries:
            need_bone(bone, f"poses.{expression}")

    mesh_vertices: dict[str, int] = {}
    for mesh in rig.get("meshes") or []:
        mesh_id = mesh.get("id")
        count = len(mesh.get("vertices", [])) // 2
        if mesh_id in mesh_vertices:
            fail(f"malha repetida: {mesh_id}")
        mesh_vertices[mesh_id] = count
        if mesh.get("regionId") not in region_ids:
            fail(f"malha {mesh_id}: região fora do job {mesh.get('regionId')}")
        if any(not 0.0 <= value <= 1.0 for value in mesh.get("uvs", [])):
            fail(f"malha {mesh_id}: UV fora de [0, 1]")
        weights = mesh.get("weights", [])
        if len(weights) != count or any(
                not 1 <= len(pairs) <= 4 or any(not 0 <= b < RIG_BONE_COUNT or w < 0 for b, w in pairs)
                for pairs in weights):
            fail(f"malha {mesh_id}: pesos inválidos")

    slots: dict[str, dict] = {}
    for slot in rig.get("slots") or []:
        if slot.get("id") in slots:
            fail(f"slot repetido: {slot.get('id')}")
        attachments = slot.get("attachments") or {}
        slots[slot.get("id")] = attachments
        for name, attachment in attachments.items():
            for key in ("mesh", "liteMesh"):
                if (key == "mesh" or key in attachment) and attachment.get(key) not in mesh_vertices:
                    fail(f"slot {slot.get('id')}/{name}: malha inexistente {attachment.get(key)}")
            if attachment.get("region") not in region_ids:
                fail(f"slot {slot.get('id')}/{name}: região fora do job {attachment.get('region')}")
            adjust = attachment.get("boneAdjust")
            if adjust is not None:
                if not (isinstance(adjust, dict) and isinstance(adjust.get("offset"), list) and len(adjust["offset"]) == 2):
                    fail(f"slot {slot.get('id')}/{name}: boneAdjust incompleto")
                else:
                    need_bone(adjust.get("bone"), f"slot {slot.get('id')}/{name}.boneAdjust")

    for slot_id in rig.get("hitSlots") or []:
        if slot_id not in slots:
            fail(f"hitSlots cita o slot inexistente {slot_id!r}")
    attachments = slots.get(point.get("slot"), {})
    if point.get("attachment") not in attachments \
            or (point.get("fallback") is not None and point.get("fallback") not in attachments):
        fail("IK de apontar cita um slot ou anexo inexistente")

    lip = rig.get("lipSync") or {}
    lip_slot = lip.get("slot")
    lip_levels = [level.get("attachment") for level in lip.get("levels") or []]
    if not 2 <= len(lip_levels) <= 8 or any(name not in slots.get(lip_slot, {}) for name in lip_levels):
        fail("sincronia labial precisa de 2 a 8 níveis com anexos existentes")
    opened = 0.0
    for level in (lip.get("levels") or [])[1:]:
        if not (0 < level.get("close", 0) <= level.get("open", 0) <= 1 and level.get("open", 0) > opened):
            fail("limiares do lipSync fora de ordem")
            break
        opened = level["open"]
    if not 0 <= lip.get("holdSeconds", 0) <= 1:
        fail("holdSeconds do lipSync inválido")
    blink = rig.get("blink") or {}
    if blink.get("attachment") not in slots.get(blink.get("slot"), {}) or not blink.get("whenHead") or any(
            name not in slots.get("head", {}) for name in blink["whenHead"]):
        fail("piscada aponta anexo inexistente")

    states = rig.get("states") or {}
    if set(states) != set(LALA_EXPRESSIONS):
        fail(f"estados diferentes das expressões do domínio: {sorted(states)}")
    for state, chosen in states.items():
        for slot_id, name in chosen.items():
            if slot_id == lip_slot and (name in ("base", "lip") or name.startswith("lip:")):
                name = name.partition(":")[2] or next(iter(lip_levels), "")
            if name not in slots.get(slot_id, {}):
                fail(f"estado {state}: anexo inexistente {slot_id}/{name}")

    looks = rig.get("looks")
    if looks is not None:
        if not isinstance(looks, dict) or len(looks) > 8:
            fail("looks deve ser objeto com no máximo 8 visuais")
        else:
            for look_id, overrides in looks.items():
                if not re.fullmatch(r"[a-z][a-z0-9_]*", str(look_id)) or not isinstance(overrides, dict) or not overrides:
                    fail(f"visual {look_id!r} inválido ou vazio")
                    continue
                for slot_id, name in overrides.items():
                    if slot_id not in slots:
                        fail(f"visual {look_id!r}: slot inexistente {slot_id!r}")
                    elif name is not None and name not in slots[slot_id]:
                        fail(f"visual {look_id!r}: anexo inexistente {slot_id}/{name}")

    clips = rig.get("clips") or []
    if len({c.get("id") for c in clips}) != len(clips):
        fail("clipes com id repetido")
    if [c.get("id") for c in clips if c.get("loop")] != ["idle"]:
        fail("deve haver exatamente um clipe em laço, 'idle'")
    for clip in clips:
        if clip.get("expression") not in states:
            fail(f"clipe {clip.get('id')}: expressão sem estado")
        if not clip.get("loop") and not max(clip.get("durationSeconds", 0), clip.get("maxSeconds", 0)) > 0:
            fail(f"clipe {clip.get('id')}: sem duração")
        clip_overrides = clip.get("overrides")
        if clip_overrides is not None:
            if not isinstance(clip_overrides, dict):
                fail(f"clipe {clip.get('id')}: overrides inválido")
            else:
                for slot_id, name in clip_overrides.items():
                    if slot_id not in slots:
                        fail(f"clipe {clip.get('id')}: slot inexistente em overrides {slot_id!r}")
                    elif name is not None and name not in slots[slot_id]:
                        fail(f"clipe {clip.get('id')}: anexo inexistente em overrides {slot_id}/{name}")
    if character == "tico" and (absent := [c for c in TICO_HOST_CLIPS if c not in {clip.get("id") for clip in clips}]):
        fail(f"faltam os clipes do anfitrião: {absent}")

    if len(errors) == before:
        check_rig_vertex_budgets(mesh_vertices, slots, states, lip_slot, lip_levels, blink, fail)
    return len(errors) == before


def check_rig_vertex_budgets(mesh_vertices, slots, states, lip_slot, lip_levels, blink, fail) -> None:
    """Pior caso visível de cada estado (boca mais densa e pálpebra quando a cabeça pisca) dentro do perfil."""
    for state, chosen in states.items():
        visible: list[tuple[str, dict]] = []
        for slot_id, name in chosen.items():
            if slot_id == lip_slot and (name in ("base", "lip") or name.startswith("lip:")):
                candidates = [slots[slot_id][n] for n in lip_levels]
                name_attachment = max(candidates, key=lambda a: mesh_vertices[a["mesh"]])
                visible.append((slot_id, name_attachment))
            else:
                visible.append((slot_id, slots[slot_id][name]))
        if chosen.get("head") in (blink.get("whenHead") or []):
            visible.append((blink["slot"], slots[blink["slot"]][blink["attachment"]]))
        for tier, limit in RIG_TIER_VERTEX_LIMITS.items():
            total = 0
            for slot_id, attachment in visible:
                lite = tier == "LOW" or (tier == "MEDIUM" and slot_id != "torso")
                total += mesh_vertices[attachment.get("liteMesh", attachment["mesh"]) if lite else attachment["mesh"]]
            if total > limit:
                fail(f"estado {state} no perfil {tier}: {total} vértices visíveis (limite {limit})")


def check_rig(character: str, lote: str, errors: list[str]) -> tuple[int, int, bool]:
    """Masters presentes, total do job e se o rig JSON passou; estrutura inesperada vira erro, nunca exceção."""
    region_ids: set[str] = set()
    masters = 0
    try:
        region_ids, masters = check_rig_masters(character, lote, errors)
        rig_ok = check_textured_rig(character, region_ids, lote, errors)
    except MALFORMED as exc:
        errors.append(f"[rig {TEXTURED_RIGS[character][2]}] estrutura inesperada ({type(exc).__name__}: {exc})")
        rig_ok = False
    return masters, len(region_ids), rig_ok


def check_lote3(errors: list[str]) -> str:
    poses: dict[str, int] = {}
    for name, characters in LOTE3_MANIFESTS.items():
        poses.update(check_pose_manifest(name, characters, errors))
    masters, total, rig_ok = check_rig("lucas", "Lote 3", errors)
    counted = " · ".join(f"{c} {poses.get(c, 0)}/{len(LOTE3_POSES[c])}" for c in LOTE3_POSES)
    return (f"Prontidão Lote 3 : poses {counted} | rig do Lucas: {masters}/{total} masters "
            f"· lucas.rig.json: {'OK' if rig_ok else 'FALHA'}")


# ───────────────────────────── Atlas empacotado ─────────────────────────────

ATLAS_DIR = REPO_ROOT / "src" / "AlphaKids.Game" / "Assets" / "Toon" / "atlas"
ATLAS_SCALES = (0.5, 1.0, 1.5, 2.0)


ATLAS_MASTER_SCALE = 2.0


def check_atlas(context: str, lote: str, errors: list[str]) -> bool:
    """O atlas tem os mesmos desenhos do job (tamanho e pivô), nas quatro escalas, com as páginas declaradas.

    Só a mestra 2x fica em disco: as variantes menores declaram derived_from e o jogo as monta na carga."""
    before = len(errors)
    name = f"{context}.atlas.json"
    job = load_json_object(JOBS_DIR / f"{context}.job.json", errors, lote)
    atlas = load_json_object(ATLAS_DIR / name, errors, lote)
    if job is None or atlas is None:
        return False

    def fail(message: str) -> None:
        errors.append(f"[{name}] {message}")

    try:
        if atlas.get("schema_version") != 1 or atlas.get("context") != context:
            fail(f"schema_version/context inesperados ({atlas.get('context')!r})")

        page_sizes: dict[float, list[tuple[int, int]]] = {}
        for variant in atlas.get("variants") or []:
            scale = float(variant["scale"])
            derived_from = variant.get("derived_from")
            expected_origin = None if scale == ATLAS_MASTER_SCALE else ATLAS_MASTER_SCALE
            if (None if derived_from is None else float(derived_from)) != expected_origin:
                fail(f"escala {scale}: derived_from={derived_from!r} (esperado {expected_origin}; "
                     "empacote com --single-master-scale 2x)")
            sizes = page_sizes.setdefault(scale, [])
            for page in variant.get("pages") or []:
                file = str(page.get("file", ""))
                if not re.fullmatch(rf"{context}@[0-9]+(\.[0-9]+)?x_[0-9]+\.png", file):
                    fail(f"nome de página inesperado: '{file}'")
                    continue
                sizes.append((int(page["width"]), int(page["height"])))
                if derived_from is not None:
                    if (ATLAS_DIR / file).exists():
                        fail(f"página {file} de variante derivada não deve existir em disco")
                    continue
                data = read_checked(ATLAS_DIR / file, ATLAS_DIR, MAX_PNG_BYTES, errors, lote)
                if data is not None and (png_size(data) != sizes[-1] or max(sizes[-1]) > 4096):
                    fail(f"página {file} mede {png_size(data)} (declarado {sizes[-1]}, até 4096 px)")
        if sorted(page_sizes) != list(ATLAS_SCALES):
            fail(f"escalas {sorted(page_sizes)} (esperado {list(ATLAS_SCALES)})")

        def shape(drawing: dict) -> tuple:
            return tuple(drawing.get(key) for key in ("width", "height", "pivot_x", "pivot_y"))

        wanted = {d.get("id"): shape(d) for d in job.get("drawings") or []}
        packed = {d.get("id"): d for d in atlas.get("drawings") or []}
        if set(wanted) != set(packed) or len(packed) != len(atlas.get("drawings") or []):
            fail(f"desenhos diferem do job: faltam {sorted(set(wanted) - set(packed))[:4]}, "
                 f"sobram {sorted(set(packed) - set(wanted))[:4]}")
        for drawing_id, drawing in packed.items():
            if drawing_id in wanted and shape(drawing) != wanted[drawing_id]:
                fail(f"{drawing_id}: tamanho ou pivô diferem do job (empacote de novo)")
            rects = drawing.get("rects") or []
            if sorted(float(r["scale"]) for r in rects) != list(ATLAS_SCALES):
                fail(f"{drawing_id}: precisa de um retângulo por escala")
                continue
            for rect in rects:
                pages = page_sizes.get(float(rect["scale"]), [])
                x, y, w, h = (int(rect[key]) for key in ("x", "y", "width", "height"))
                page = int(rect["page"])
                if not (0 <= page < len(pages) and x >= 0 and y >= 0 and w > 0 and h > 0
                        and x + w <= pages[page][0] and y + h <= pages[page][1]):
                    fail(f"{drawing_id}: retângulo fora da página na escala {rect['scale']}")
    except MALFORMED as exc:
        fail(f"estrutura inesperada ({type(exc).__name__}: {exc})")
    return len(errors) == before


# ─────────────────────────── LOTE 3B — rigs texturizados de Bia e Tico ───────────────────────────

def check_lote3b(errors: list[str]) -> str:
    parts = []
    for character in ("bia", "tico"):
        masters, total, rig_ok = check_rig(character, "Lote 3B", errors)
        atlas_ok = check_atlas(f"{character}_rig", "Lote 3B", errors)
        parts.append(f"rig {TEXTURED_RIGS[character][2]}: {masters}/{total} masters · {character}.rig.json: "
                     f"{'OK' if rig_ok else 'FALHA'} · atlas: {'OK' if atlas_ok else 'FALHA'}")
    return "Prontidão Lote 3B: " + " | ".join(parts)


# ─────────────────────────── LOTE 4 — casca do app (ui_universal) ───────────────────────────

LOTE4_CONTEXT = "ui_universal"
LOTE4_MANIFEST = "lote4_ui_provenance.json"
SLICE_SIDES = ("left", "top", "right", "bottom")


def check_margins(cut: object, size: object, where: str, errors: list[str]) -> None:
    """Margens inteiras, não negativas e que deixam miolo para esticar."""
    if not (isinstance(cut, dict) and set(cut) == set(SLICE_SIDES)
            and all(isinstance(v, int) and v >= 0 for v in cut.values())):
        errors.append(f"{where}: margens 9-slice incompletas ou inválidas")
    elif cut["left"] + cut["right"] >= size[0] or cut["top"] + cut["bottom"] >= size[1]:
        errors.append(f"{where}: margens 9-slice não cabem em {size[0]}x{size[1]}")


def check_lote4_library(errors: list[str]) -> tuple[dict[str, dict], int]:
    """Cada região do manifesto e os masters dela (com o SHA-256 gravado na promoção). Devolve as regiões por id."""
    manifest = load_json_object(REPO_ROOT / "art" / "manifest" / LOTE4_MANIFEST, errors, "Lote 4")
    if manifest is None:
        return {}, 0
    if manifest.get("schema_version") != 1 or manifest.get("lote") != "lote4_ui_shell":
        errors.append(f"[{LOTE4_MANIFEST}] schema_version/lote inesperados")

    ui_root = ART_ROOT / "ui"
    regions: dict[str, dict] = {}
    present = 0
    for region in manifest.get("regions") or []:
        region_id, library = str(region.get("id", "")), str(region.get("library_name", ""))
        if not ATLAS_ID_RE.fullmatch(region_id) or region_id != library.replace("__", "_") or region_id in regions:
            errors.append(f"[{LOTE4_MANIFEST}] id inválido ou repetido: '{region_id}' ({library})")
            continue
        regions[region_id] = region

        source = region.get("source") or {}
        if not is_repo_relative(str(source.get("path", ""))) or not SHA256_RE.fullmatch(str(source.get("sha256", ""))):
            errors.append(f"[{LOTE4_MANIFEST}] fonte inválida: {region_id}")

        cut = region.get("slice")
        expected = {f"{library}.png"} | ({f"{library}.9slice.json"} if cut else set())
        found: set[str] = set()
        complete = True
        for rel, digest in (region.get("masters") or {}).items():
            if not is_repo_relative(rel) or not rel.startswith("assets/art/ui/"):
                errors.append(f"[{LOTE4_MANIFEST}] master fora de assets/art/ui: '{rel}'")
                complete = False
                continue
            path = REPO_ROOT / rel
            found.add(path.name)
            data = read_checked(path, ui_root, MAX_PNG_BYTES, errors, "Lote 4")
            if data is None:
                complete = False
                continue
            if hashlib.sha256(data).hexdigest() != digest:
                errors.append(f"[{LOTE4_MANIFEST}] {rel} mudou depois da promoção")
            if path.suffix == ".json":
                meta = json.loads(data.decode("utf-8"))
                if {side: meta.get(f"logical_{side}") for side in SLICE_SIDES} != cut \
                        or [meta.get("logical_width"), meta.get("logical_height")] != region.get("logical_size"):
                    errors.append(f"{path.name}: margens ou tamanho lógico diferem do manifesto")
        if found != expected:
            errors.append(f"[{LOTE4_MANIFEST}] {region_id}: masters {sorted(found)} (esperado {sorted(expected)})")
        present += complete and found == expected
    return regions, present


def check_lote4(errors: list[str]) -> str:
    regions: dict[str, dict] = {}
    present = sliced = 0
    slices_ok = False
    try:
        regions, present = check_lote4_library(errors)

        job = load_json_object(JOBS_DIR / f"{LOTE4_CONTEXT}.job.json", errors, "Lote 4")
        if job is not None:
            drawings = {d.get("id"): [d.get("width"), d.get("height")] for d in job.get("drawings") or []}
            library = {key: region.get("logical_size") for key, region in regions.items()}
            if job.get("context") != LOTE4_CONTEXT or drawings != library:
                errors.append(f"[{LOTE4_CONTEXT}.job.json] context, ids ou tamanhos diferem do manifesto")

        before = len(errors)
        name = f"{LOTE4_CONTEXT}.9slice.json"
        sidecar = load_json_object(ATLAS_DIR / name, errors, "Lote 4")
        if sidecar is not None:
            slices = sidecar.get("slices") or {}
            sliced = len(slices)
            if sidecar.get("schema_version") != 1 or sidecar.get("context") != LOTE4_CONTEXT:
                errors.append(f"[{name}] schema_version/context inesperados")
            wanted = {key: region["slice"] for key, region in regions.items() if region.get("slice")}
            if slices != wanted:
                errors.append(f"[{name}] margens diferem do manifesto: "
                              f"{sorted(k for k in set(slices) | set(wanted) if slices.get(k) != wanted.get(k))[:4]}")
            for key, cut in slices.items():
                if key in regions:
                    check_margins(cut, regions[key].get("logical_size"), f"[{name}] {key}", errors)
            slices_ok = len(errors) == before
    except MALFORMED as exc:
        errors.append(f"[Lote 4] estrutura inesperada ({type(exc).__name__}: {exc})")

    atlas_ok = check_atlas(LOTE4_CONTEXT, "Lote 4", errors)
    return (f"Prontidão Lote 4 : biblioteca ui: {present}/{len(regions)} regiões · 9-slice: {sliced} "
            f"({'OK' if slices_ok else 'FALHA'}) · atlas {LOTE4_CONTEXT}: {'OK' if atlas_ok else 'FALHA'}")


# ─────────────────── LOTES 5 e 6 — ambientes, mapas, logo, VFX, Zona A e minijogos ───────────────────

INBOX_PREFIX = "assets/art/_inbox_raw/"
MAX_SOURCE_BYTES = 128 << 20
LAYOUT_MAX_BYTES = 64 << 10       # ToonSceneLayout.MaxFileBytes
LAYOUT_MAX_ITEMS = 32             # ToonSceneLayout.MaxLayers / MaxNodes
SCREEN_SIZE = (1280, 720)
MIN_TOUCH_TARGET = 96
ISLAND_GRAPH_PATH = REPO_ROOT / "src" / "AlphaKids.Domain" / "Worlds" / "IslandStageGraph.cs"
STAGE_RE = re.compile(r'new\("([a-z0-9_]+)",\s*([1-9]),\s*[0-9]+,')
PARALLAX_CONTEXTS = ("splash_ilha2", "splash_ilha3", "splash_ilha4", "splash_ilha5", "mg_biblioteca")
ISLAND_MAP_CONTEXTS = tuple(f"island_map_isl0{i}" for i in range(1, 7))
MAP_UI_IDS = ("map_node_locked", "map_node_available", "map_node_done", "map_node_bonus", "map_node_boss",
              "map_lock", "map_star_full", "map_star_empty", "map_dot", "map_halo")
LOGO_ID = "typo_logo_alpha_kids"
VFX_IDS = ("vfx_star", "vfx_sparkle", "vfx_confetti_1", "vfx_confetti_2", "vfx_confetti_3", "vfx_bubble", "vfx_glow",
           "vfx_note_1", "vfx_note_2", "vfx_leaf_1", "vfx_leaf_2", "vfx_firefly", "vfx_splash", "vfx_ripple",
           "vfx_godray", "vfx_cloud_1", "vfx_cloud_2", "vfx_sun", "vfx_moon", "vfx_vignette")
ZONA_A_ID = "zona_a_bloco"
REQUIRED_MINIGAMES = tuple(f"mg_{i:02d}" for i in range(1, 16))
ALL_MINIGAME_KITS = tuple(f"mg{i:02d}" for i in range(1, 16))


def hash_confined(path: Path, root: Path, limit: int) -> str:
    """SHA-256 em blocos, com confinamento (CWE-22), recusa de symlinks/junções (CWE-59) e teto (CWE-400)."""
    _check_no_symlink_chain(path, REPO_ROOT)
    _check_no_symlink_chain(path, root)
    resolved = path.resolve()
    if not resolved.is_relative_to(REPO_ROOT.resolve()) or not resolved.is_relative_to(root.resolve()):
        raise ValueError(f"caminho fora de {root.name}")
    if not resolved.is_file():
        raise ValueError("não é um arquivo comum")
    digest, total = hashlib.sha256(), 0
    with resolved.open("rb") as handle:
        while chunk := handle.read(1 << 20):
            total += len(chunk)
            if total > limit:
                raise ValueError(f"passa de {limit} bytes")
            digest.update(chunk)
    return digest.hexdigest()


def is_number(value: object) -> bool:
    return isinstance(value, (int, float)) and not isinstance(value, bool) and math.isfinite(value)


def check_batch_manifest(lote: str, label: str, errors: list[str]) -> tuple[dict[str, dict[str, dict]], set[str], int]:
    """Manifesto <lote>_provenance.json: fontes, peças e os arquivos delas.

    Devolve as peças empacotadas por contexto, os caminhos das peças presentes e o total delas."""
    name = f"{lote}_provenance.json"
    data = load_json_object(REPO_ROOT / "art" / "manifest" / name, errors, label)
    if data is None:
        return {}, set(), 0
    if data.get("schema_version") != 1 or data.get("lote") != lote:
        errors.append(f"[{name}] schema_version/lote inesperados")

    sources: set[str] = set()
    for entry in data.get("sources") or []:
        path, digest = str(entry.get("path", "")), str(entry.get("sha256", ""))
        if not is_repo_relative(path) or not path.startswith(INBOX_PREFIX) or path in sources:
            errors.append(f"[{name}] fonte fora de {INBOX_PREFIX} ou repetida: '{path}'")
            continue
        sources.add(path)
        if not SHA256_RE.fullmatch(digest):
            errors.append(f"[{name}] sha256 inválido: {path}")
        elif (REPO_ROOT / path).is_file():    # a caixa de entrada não vai para cópias limpas
            try:
                if hash_confined(REPO_ROOT / path, ART_ROOT, MAX_SOURCE_BYTES) != digest:
                    errors.append(f"[{name}] a fonte mudou depois da promoção: {path}")
            except (OSError, ValueError) as exc:
                errors.append(f"[{name}] fonte recusada ({path}): {exc}")

    contexts = [str(c) for c in data.get("atlases") or []]
    if len(set(contexts)) != len(contexts) or not all(ATLAS_ID_RE.fullmatch(c) for c in contexts):
        errors.append(f"[{name}] lista de atlas inválida ou repetida")
    drawings: dict[str, dict[str, dict]] = {context: {} for context in contexts}
    files: set[str] = set()
    for asset in data.get("assets") or []:
        asset_id, context, rel = str(asset.get("id", "")), asset.get("atlas"), str(asset.get("file", ""))
        if not ATLAS_ID_RE.fullmatch(asset_id) or rel in files:
            errors.append(f"[{name}] id inválido ou arquivo repetido: '{asset_id}' ({rel})")
            continue
        if not is_repo_relative(rel) or not rel.startswith("assets/art/") or rel.startswith(INBOX_PREFIX):
            errors.append(f"[{name}] peça fora de assets/art: '{rel}'")
            continue
        if str(asset.get("source", "")) not in sources:
            errors.append(f"[{name}] fonte não registrada para {asset_id}")
        content = read_checked(REPO_ROOT / rel, ART_ROOT, MAX_PNG_BYTES, errors, label)
        if content is None:
            continue
        files.add(rel)
        if hashlib.sha256(content).hexdigest() != asset.get("sha256"):
            errors.append(f"[{name}] {rel} mudou depois da promoção")
        if list(png_size(content) or ()) != asset.get("size"):
            errors.append(f"[{name}] {rel}: tamanho difere do manifesto")
        if context is None:
            continue
        if context not in drawings or asset_id in drawings[context]:
            errors.append(f"[{name}] {asset_id}: atlas '{context}' não declarado ou id repetido nele")
        else:
            drawings[context][asset_id] = asset
    return drawings, files, len(files)


def check_batch_atlas(context: str, assets: dict[str, dict], label: str, errors: list[str]) -> set[str]:
    """Atlas válido e job com as mesmas peças do manifesto (mestra 2x = a peça). Devolve os ids do job."""
    check_atlas(context, label, errors)
    job = load_json_object(JOBS_DIR / f"{context}.job.json", errors, label)
    if job is None:
        return set()
    sizes = {str(d.get("id")): (d.get("width"), d.get("height")) for d in job.get("drawings") or []}
    if set(sizes) != set(assets):
        errors.append(f"[{context}] manifesto e job diferem: sem peça {sorted(set(sizes) - set(assets))[:4]}, "
                      f"fora do job {sorted(set(assets) - set(sizes))[:4]}")
    for drawing_id, asset in assets.items():
        width, height = sizes.get(drawing_id, (None, None))
        if not (is_number(width) and is_number(height)):
            continue
        if asset.get("size") != [2 * width, 2 * height]:
            errors.append(f"[{context}] {drawing_id}: peça {asset.get('size')} (esperado 2x de {width}x{height})")
        export = REPO_ROOT / "art" / f"export_{context}" / "2x" / f"{drawing_id}@2x.png"
        if export.is_file():    # os exports só existem na máquina de arte
            content = read_checked(export, REPO_ROOT / "art", MAX_PNG_BYTES, errors, label)
            if content is not None and hashlib.sha256(content).hexdigest() != asset.get("sha256"):
                errors.append(f"[{context}] export 2x de {drawing_id} difere da peça promovida")
    return set(sizes)


def read_island_stages(errors: list[str]) -> dict[int, set[str]]:
    """Fases de cada ilha lidas do catálogo do jogo, para os nós dos mapas não ficarem para trás."""
    try:
        source = read_confined(ISLAND_GRAPH_PATH, REPO_ROOT, MAX_JSON_BYTES).decode("utf-8-sig")
    except (OSError, ValueError) as exc:
        errors.append(f"Catálogo de fases ilegível ({ISLAND_GRAPH_PATH.name}): {exc}")
        return {}
    stages: dict[int, set[str]] = {}
    for stage, island in STAGE_RE.findall(source):
        stages.setdefault(int(island), set()).add(stage)
    if sorted(stages) != [1, 2, 3, 4, 5]:
        errors.append(f"Catálogo de fases: ilhas {sorted(stages)} (esperado 1 a 5)")
    return stages


def check_layout(context: str, job_ids: set[str], stages: set[str], label: str, errors: list[str]) -> None:
    """Mesmas regras do ToonSceneLayout: camadas do atlas, números finitos e, nos mapas, um nó por fase."""
    name = f"{context}.layout.json"
    raw = read_checked(ATLAS_DIR / name, ATLAS_DIR, LAYOUT_MAX_BYTES, errors, label)
    if raw is None:
        return

    def fail(message: str) -> None:
        errors.append(f"[{name}] {message}")

    try:
        layout = json.loads(raw.decode("utf-8-sig"))
        if layout.get("schema_version") != 1 or layout.get("context") != context:
            fail("schema_version/context inesperados")
        layers, nodes = layout.get("layers") or [], layout.get("nodes") or []
        if not 1 <= len(layers) <= LAYOUT_MAX_ITEMS or len(nodes) > LAYOUT_MAX_ITEMS:
            fail(f"{len(layers)} camadas e {len(nodes)} nós (1 a {LAYOUT_MAX_ITEMS})")
        def within(value: object, low: float, high: float) -> bool:
            return is_number(value) and low <= value <= high

        for layer in layers:
            if layer.get("id") not in job_ids:
                fail(f"camada fora do atlas: {layer.get('id')!r}")
            if not (within(layer.get("x"), -4096, 4096) and within(layer.get("y"), -4096, 4096)
                    and within(layer.get("scale"), 0.01, 16) and within(layer.get("parallax"), 0, 4)):
                fail(f"camada com número fora do aceito pelo jogo: {layer.get('id')!r}")
        placed: set[str] = set()
        for node in nodes:
            x, y, stage = node.get("x"), node.get("y"), node.get("stage")
            if not (within(x, 0, SCREEN_SIZE[0]) and within(y, 0, SCREEN_SIZE[1])):
                fail(f"nó fora da tela: {stage!r}")
            if not (isinstance(stage, str) and 0 < len(stage) <= 64):
                fail(f"nó sem fase válida: {stage!r}")
            placed.add(str(stage))
        if stages - placed:
            fail(f"fases sem nó: {sorted(stages - placed)[:4]}")
        size = layout.get("node_size")
        if size is not None and not within(size, 16, 512):
            fail(f"node_size {size!r} fora de 16..512")
        if stages and not (is_number(size) and size >= MIN_TOUCH_TARGET):
            fail(f"node_size {size!r} menor que o alvo de toque de {MIN_TOUCH_TARGET} px")
    except MALFORMED as exc:
        fail(f"estrutura inesperada ({type(exc).__name__}: {exc})")


def check_lote5(errors: list[str]) -> str:
    before = len(errors)
    total = 0
    try:
        drawings, _, total = check_batch_manifest("lote5", "Lote 5", errors)
        required = {*PARALLAX_CONTEXTS, *ISLAND_MAP_CONTEXTS, "island_map_ui", "typo_logo"}
        if missing := sorted(required - set(drawings)):
            errors.append(f"[lote5_provenance.json] atlas ausentes: {missing}")
        stages = read_island_stages(errors)
        for context, assets in drawings.items():
            job_ids = check_batch_atlas(context, assets, "Lote 5", errors)
            if context == "island_map_ui":
                if absent := sorted(set(MAP_UI_IDS) - job_ids):
                    errors.append(f"[island_map_ui] peças ausentes: {absent}")
                continue
            island = int(context[-2:]) if context in ISLAND_MAP_CONTEXTS else 0
            # A ilha 6 só fica reservada: sem mundo no jogo, a disposição dela é opcional
            if island != 6 or (ATLAS_DIR / f"{context}.layout.json").exists():
                check_layout(context, job_ids, stages.get(island, set()), "Lote 5", errors)
            if context == "typo_logo" and LOGO_ID not in job_ids:
                errors.append(f"[typo_logo] falta o desenho {LOGO_ID}")
    except MALFORMED as exc:
        errors.append(f"[Lote 5] estrutura inesperada ({type(exc).__name__}: {exc})")
    status = "OK" if len(errors) == before else "FALHA"
    return f"Prontidão Lote 5 : {total} peças · parallax, biblioteca, mapas das ilhas e logo: {status}"


def check_zona_a_slices(job_ids: set[str], errors: list[str]) -> None:
    name = "typo_zona_a.9slice.json"
    sidecar = load_json_object(ATLAS_DIR / name, errors, "Lote 6")
    job = load_json_object(JOBS_DIR / "typo_zona_a.job.json", errors, "Lote 6")
    if sidecar is None or job is None:
        return
    slices = sidecar.get("slices") or {}
    if sidecar.get("schema_version") != 1 or sidecar.get("context") != "typo_zona_a" or ZONA_A_ID not in slices:
        errors.append(f"[{name}] schema_version/context inesperados ou sem {ZONA_A_ID}")
    sizes = {d.get("id"): (d.get("width"), d.get("height")) for d in job.get("drawings") or []}
    for key, cut in slices.items():
        if key not in job_ids or key not in sizes:
            errors.append(f"[{name}] região fora do atlas: {key}")
        else:
            check_margins(cut, sizes[key], f"[{name}] {key}", errors)


def check_lote6(errors: list[str]) -> str:
    before = len(errors)
    total = kits = 0
    try:
        drawings, files, total = check_batch_manifest("lote6", "Lote 6", errors)
        required = {"vfx_universal", "typo_zona_a", "typo_medals", *REQUIRED_MINIGAMES}
        if missing := sorted(required - set(drawings)):
            errors.append(f"[lote6_provenance.json] atlas ausentes: {missing}")
        for context, assets in drawings.items():
            job_ids = check_batch_atlas(context, assets, "Lote 6", errors)
            if context == "vfx_universal" and (absent := sorted(set(VFX_IDS) - job_ids)):
                errors.append(f"[vfx_universal] peças ausentes: {absent}")
            if context == "typo_zona_a":
                check_zona_a_slices(job_ids, errors)
        catalog = load_json_object(REPO_ROOT / "art" / "manifest" / "lote6_catalog.json", errors, "Lote 6")
        kits = sum(any(f.startswith(f"assets/art/minigames/{kit}/") for f in files) for kit in ALL_MINIGAME_KITS)
        if catalog is not None and kits < len(ALL_MINIGAME_KITS):
            errors.append(f"[lote6] kits de minijogo catalogados: {kits}/{len(ALL_MINIGAME_KITS)}")
    except MALFORMED as exc:
        errors.append(f"[Lote 6] estrutura inesperada ({type(exc).__name__}: {exc})")
    status = "OK" if len(errors) == before else "FALHA"
    return (f"Prontidão Lote 6 : {total} peças · {kits}/{len(ALL_MINIGAME_KITS)} kits catalogados · "
            f"VFX, Zona A e minijogos: {status}")


LOTE7_ALBUM_CONTEXTS = (
    "album_ui",
    "album_vfx",
    "album_stickers_p1",
    "album_stickers_p2",
    "album_stickers_p3",
    "album_stickers_p4",
    "avatars_ui",
)
LOTE7_HOST_IDS = ("host_caju", "host_capivara", "host_pipoca", "host_saci", "host_boibumba")
LOTE7_HOST_CLIPS = ("idle", "greet", "speak", "react", "celebrate")
LOTE7_AVATAR_IDS = (
    "avatar_01_caio", "avatar_02_bia", "avatar_03_lucas", "avatar_04_taina",
    "avatar_05_pedro", "avatar_06_mariana", "avatar_07_yumi", "avatar_08_leo",
)


def png_color_type(data: bytes) -> int | None:
    if len(data) < 26 or data[:8] != b"\x89PNG\r\n\x1a\n":
        return None
    return int(data[25])


def check_album_ui_slices(errors: list[str]) -> None:
    name = "album_ui.9slice.json"
    sidecar = load_json_object(ATLAS_DIR / name, errors, "Lote 7")
    job = load_json_object(JOBS_DIR / "album_ui.job.json", errors, "Lote 7")
    if sidecar is None or job is None:
        return
    slices = sidecar.get("slices") or {}
    if sidecar.get("schema_version") != 1 or sidecar.get("context") != "album_ui" or not slices:
        errors.append(f"[{name}] schema_version/context/slices inválidos")
        return
    sizes = {d.get("id"): (d.get("width"), d.get("height")) for d in job.get("drawings") or []}
    for key, cut in slices.items():
        if key not in sizes:
            errors.append(f"[{name}] região fora do job album_ui: {key}")
        else:
            check_margins(cut, sizes[key], f"[{name}] {key}", errors)


def check_lote7_host_rig(host_id: str, expected_regions: set[str], errors: list[str]) -> bool:
    before = len(errors)
    file_name = f"{host_id}.rig.json"
    rig = load_json_object(ART_ROOT / "characters" / host_id / "rig" / file_name, errors, "Lote 7")
    if rig is None:
        return False

    def fail(msg: str) -> None:
        errors.append(f"[{file_name}] {msg}")

    for key, expected in (("schemaVersion", 1), ("rigId", host_id), ("atlasContext", f"{host_id}_rig"), ("driver", "poses")):
        if rig.get(key) != expected:
            fail(f"{key} = {rig.get(key)!r} (esperado {expected!r})")

    bones = rig.get("bones") or []
    bone_count = rig.get("boneCount", 0)
    if not (1 <= bone_count <= 32) or len(bones) != bone_count:
        fail(f"boneCount/bones inválido ({bone_count})")
    names = [b.get("id") for b in bones]
    if len(set(names)) != len(names):
        fail("ossos repetidos")
    for idx, bone in enumerate(bones):
        parent = bone.get("parent", -2)
        if (parent != -1) if idx == 0 else not (0 <= parent < idx):
            fail(f"osso '{bone.get('id')}' com parent inválido ({parent})")

    roles = rig.get("roles") or {}
    for req_role in ("root", "chest", "head"):
        if roles.get(req_role) not in names:
            fail(f"roles.{req_role} inválido")

    mesh_vertices: dict[str, int] = {}
    for mesh in rig.get("meshes") or []:
        mid = mesh.get("id")
        v_count = len(mesh.get("vertices", [])) // 2
        mesh_vertices[mid] = v_count
        if mesh.get("regionId") not in expected_regions:
            fail(f"malha '{mid}' aponta região fora do job: {mesh.get('regionId')}")
        if any(not 0.0 <= val <= 1.0 for val in mesh.get("uvs", [])):
            fail(f"malha '{mid}' tem UV fora de [0, 1]")
    if sum(mesh_vertices.values()) > 220:
        fail(f"excede orçamento ISO de 220 vértices ({sum(mesh_vertices.values())})")

    slots: dict[str, dict] = {}
    for slot in rig.get("slots") or []:
        sid = slot.get("id")
        attachments = slot.get("attachments") or {}
        slots[sid] = attachments
        for aname, att in attachments.items():
            if att.get("mesh") not in mesh_vertices or att.get("region") not in expected_regions:
                fail(f"slot {sid}/{aname} aponta malha/região inexistente")

    lip = rig.get("lipSync") or {}
    lip_slot = lip.get("slot")
    lip_levels = [lvl.get("attachment") for lvl in lip.get("levels") or []]
    if not (2 <= len(lip_levels) <= 8) or any(n not in slots.get(lip_slot, {}) for n in lip_levels):
        fail("lipSync inválido")

    blink = rig.get("blink") or {}
    if blink.get("attachment") not in slots.get(blink.get("slot"), {}) or not blink.get("whenHead"):
        fail("blink inválido")

    states = rig.get("states") or {}
    if set(states) != set(LALA_EXPRESSIONS):
        fail(f"states incompletos: {sorted(states)}")

    clip_ids = {c.get("id") for c in (rig.get("clips") or [])}
    if missing_clips := [c for c in LOTE7_HOST_CLIPS if c not in clip_ids]:
        fail(f"clipes obrigatórios ausentes: {missing_clips}")

    if len(errors) == before:
        check_rig_vertex_budgets(mesh_vertices, slots, states, lip_slot, lip_levels, blink, fail)
    return len(errors) == before


def check_lote7(errors: list[str]) -> str:
    """Valida Lote 7/8 Pré-v1.0: Álbum (48 figurinhas + UI + VFX), 8 avatares infantis e 5 rigs de anfitriões (Ilhas 2–5)."""
    before = len(errors)
    sticker_count = 0
    avatar_count = 0
    hosts_ok = 0
    try:
        # 1. Álbum de Figurinhas + 8 Avatares Infantis
        album_prov = load_json_object(REPO_ROOT / "art" / "manifest" / "lote7_album_profiles_provenance.json", errors, "Lote 7")
        if album_prov is not None:
            raw_sources = album_prov.get("sources")
            if isinstance(raw_sources, dict):
                for srel in raw_sources:
                    if _has_post_v1_fragment(str(srel)):
                        errors.append(f"[lote7_album_profiles_provenance.json] fonte reservada pós-v1.0 proibida: {srel}")
            elif isinstance(raw_sources, list):
                for sentry in raw_sources:
                    srel = str(sentry.get("path", sentry) if isinstance(sentry, dict) else sentry)
                    if _has_post_v1_fragment(srel):
                        errors.append(f"[lote7_album_profiles_provenance.json] fonte reservada pós-v1.0 proibida: {srel}")

            for item in album_prov.get("assets") or []:
                master_rel = str(item.get("file") or item.get("master_path") or item.get("masterPath") or "")
                source_rel = str(item.get("source") or item.get("source_path") or "")
                expected_sha = str(item.get("sha256") or item.get("output_sha256") or "")
                if _has_post_v1_fragment(source_rel) or _has_post_v1_fragment(master_rel):
                    errors.append(f"[lote7_album_profiles_provenance.json] ativo reservado pós-v1.0 proibido: {item.get('id')}")
                    continue
                if (not is_repo_relative(master_rel) or not SHA256_RE.fullmatch(expected_sha)
                        or "_inbox_raw" in master_rel.replace("\\", "/").lower()):
                    errors.append(f"[lote7_album_profiles_provenance.json] entrada inválida: {item.get('id')}")
                    continue
                master_path = REPO_ROOT / master_rel
                data = read_checked(master_path, ART_ROOT, MAX_PNG_BYTES, errors, "Lote 7")
                if data is not None and hashlib.sha256(data).hexdigest() != expected_sha:
                    errors.append(f"[Lote 7] master alterado após promoção: {master_rel}")

        for ctx in LOTE7_ALBUM_CONTEXTS:
            check_atlas(ctx, "Lote 7", errors)
            job = load_json_object(JOBS_DIR / f"{ctx}.job.json", errors, "Lote 7")
            if job is None:
                continue
            ids = {str(d.get("id", "")) for d in job.get("drawings") or []}
            if ctx.startswith("album_stickers_p"):
                sticker_count += sum(1 for i in ids if i.startswith("fig_"))
            elif ctx == "avatars_ui":
                avatar_count = sum(1 for a in LOTE7_AVATAR_IDS if a in ids)
                if missing_av := [a for a in LOTE7_AVATAR_IDS if a not in ids]:
                    errors.append(f"[avatars_ui] avatares infantis ausentes: {missing_av}")

        if sticker_count != 48:
            errors.append(f"[Lote 7] esperado exatamente 48 figurinhas empacotadas, encontrado {sticker_count}")
        check_album_ui_slices(errors)

        # 2. 5 Rigs Animados dos Anfitriões das Ilhas 2–5 (truecolor obrigatório — nunca PNG indexado!)
        hosts_prov = load_json_object(REPO_ROOT / "art" / "manifest" / "lote7_island_hosts_provenance.json", errors, "Lote 7")
        by_host = {h.get("hostId"): h for h in (hosts_prov.get("hosts") or [])} if hosts_prov else {}
        for host_id in LOTE7_HOST_IDS:
            ctx = f"{host_id}_rig"
            if host_id not in by_host:
                errors.append(f"[lote7_island_hosts_provenance.json] anfitrião ausente: {host_id}")
                continue
            rec = by_host[host_id]
            src_rel = str(rec.get("sourceRelPath") or "")
            if _has_post_v1_fragment(src_rel):
                errors.append(f"[lote7_island_hosts_provenance.json] fonte reservada pós-v1.0 proibida em {host_id}: {src_rel}")
            for m in rec.get("masters") or []:
                mrel = str(m.get("masterPath", ""))
                msha = str(m.get("sha256", ""))
                if (_has_post_v1_fragment(mrel) or not is_repo_relative(mrel)
                        or not SHA256_RE.fullmatch(msha)
                        or "_inbox_raw" in mrel.replace("\\", "/").lower()):
                    errors.append(f"[lote7_island_hosts_provenance.json] master inválido em {host_id}: {mrel}")
                    continue
                data = read_checked(REPO_ROOT / mrel, ART_ROOT, MAX_PNG_BYTES, errors, "Lote 7")
                if data is not None and hashlib.sha256(data).hexdigest() != msha:
                    errors.append(f"[Lote 7] master de rig alterado: {mrel}")

            job = load_json_object(JOBS_DIR / f"{ctx}.job.json", errors, "Lote 7")
            expected_regions = {str(d.get("id", "")) for d in (job.get("drawings") or [])} if job else set()
            rig_ok = check_lote7_host_rig(host_id, expected_regions, errors)
            atlas_ok = check_atlas(ctx, "Lote 7", errors)
            if not check_rig_atlas_truecolor(ctx, "Lote 7", errors):
                atlas_ok = False
            if rig_ok and atlas_ok:
                hosts_ok += 1
    except MALFORMED as exc:
        errors.append(f"[Lote 7] estrutura inesperada ({type(exc).__name__}: {exc})")
    status = "OK" if len(errors) == before else "FALHA"
    return (f"Prontidão Lote 7 : {sticker_count}/48 figurinhas · {avatar_count}/8 avatares · "
            f"{hosts_ok}/{len(LOTE7_HOST_IDS)} rigs de anfitriões (Ilhas 2–5 truecolor): {status}")


def check_rig_atlas_truecolor(ctx: str, lote: str, errors: list[str]) -> bool:
    """Confere que TODAS as páginas PNG reais de um atlas de rig são RGBA8 truecolor (color_type == 6)."""
    manifest = load_json_object(ATLAS_DIR / f"{ctx}.atlas.json", errors, lote)
    if manifest is None:
        return False
    variants = manifest.get("variants")
    if not isinstance(variants, list) or not variants:
        errors.append(f"[{ctx}.atlas.json] bloco 'variants' inválido")
        return False
    checked_pages = 0
    ok = True
    for s_entry in variants:
        if not isinstance(s_entry, dict) or s_entry.get("derived_from") is not None:
            continue
        for page in s_entry.get("pages") or []:
            fname = str(page.get("file") or "")
            if not fname or "/" in fname or "\\" in fname or ".." in fname:
                errors.append(f"[{ctx}.atlas.json] nome de página inválido: {fname}")
                ok = False
                continue
            png_path = ATLAS_DIR / fname
            png_data = read_checked(png_path, ATLAS_DIR, MAX_PNG_BYTES, errors, lote)
            if png_data is None:
                ok = False
                continue
            ctype = png_color_type(png_data)
            if ctype != 6:
                errors.append(f"[{fname}] rig deve ser PNG RGBA truecolor (color_type=6), encontrado {ctype}")
                ok = False
            else:
                checked_pages += 1
    if checked_pages == 0:
        errors.append(f"[{ctx}.atlas.json] nenhuma página PNG real encontrada para validação truecolor")
        return False
    return ok


def check_slice_sidecar(path: Path, errors: list[str]) -> None:
    """Margens do *.9slice.json avulso contra o PNG de mesmo nome."""
    meta = load_json_object(path, errors, "Biblioteca")
    if meta is None:
        return
    try:
        cut = {side: int(meta.get(side, -1)) for side in SLICE_SIDES}
        for side, value in cut.items():
            if value < 0:
                errors.append(f"Margem 9-slice '{side}' inválida em {path.name}")
        target_png = path.with_name(path.name.replace(".9slice.json", ".png"))
        _check_no_symlink_chain(target_png, REPO_ROOT)
        if os.path.lexists(target_png):
            w, h = read_png_dimensions(target_png)
            if cut["left"] + cut["right"] >= w or cut["top"] + cut["bottom"] >= h:
                errors.append(f"Margens 9-slice excedem dimensões ({w}x{h}) em {path.name}")
    except (OSError, *MALFORMED) as exc:
        errors.append(f"9-slice inválido ({path.name}): {exc}")


def check_library_rig(path: Path, errors: list[str]) -> None:
    """Orçamento e coerência das malhas de um *.rig.json da biblioteca."""
    rig = load_json_object(path, errors, "Biblioteca")
    if rig is None:
        return
    try:
        total_verts = 0
        for mesh in rig.get("meshes", []):
            verts = mesh.get("vertices", [])
            uvs = mesh.get("uvs", [])
            tris = mesh.get("triangles", [])
            weights = mesh.get("weights", [])
            v_count = len(verts) // 2
            total_verts += v_count
            if len(uvs) != len(verts):
                errors.append(f"[{path.name}] Mesh '{mesh.get('id')}' com UVs != vértices")
            if len(tris) % 3 != 0 or any(idx < 0 or idx >= v_count for idx in tris):
                errors.append(f"[{path.name}] Índices de triângulo inválidos em '{mesh.get('id')}'")
            for w_entry in weights:
                s = sum(float(pair[1]) for pair in w_entry)
                if abs(s - 1.0) > 0.01:
                    errors.append(f"[{path.name}] Pesos LBS não somam 1.0 ({s:.3f}) em '{mesh.get('id')}'")
                    break
        if total_verts > 220:
            errors.append(f"[{path.name}] Excede orçamento ISO de 220 vértices por rig ({total_verts})")
    except MALFORMED as exc:
        errors.append(f"Rig inválido ({path.name}): {exc}")


LOTE8_ALL_RIG_CONTEXTS = (
    "lala_rig", "lucas_rig", "bia_rig", "tico_rig",
    "host_caju_rig", "host_capivara_rig", "host_pipoca_rig", "host_saci_rig", "host_boibumba_rig",
)
LOTE8_CATEGORY_IDS = (
    "lex_cat_cerebro", "lex_cat_aprendizagem", "lex_cat_afetividade",
    "lex_cat_historia", "lex_cat_dislexia", "lex_cat_dica",
)
LOTE8_POLISH_REQUIRED_IDS = (
    "mg_04_pond_basin", "mg_04_scenery_log", "mg_04_scenery_rope_posts",
    "mg_02_tree_canopy", "mg_02_tree_trunk",
    "mg_11_frog_idle", "mg_11_frog_jump", "mg_11_rope_hanger",
    "vfx_toon_paper_grain", "vfx_toon_vignette",
)


def _read_canonical_artkey_words(errors: list[str]) -> set[str]:
    """Lê a lista canônica ArtKeys.Words diretamente de src/AlphaKids.Domain/Art/ArtKeys.cs (sem duplicação manual)."""
    raw = read_checked(REPO_ROOT / "src" / "AlphaKids.Domain" / "Art" / "ArtKeys.cs", REPO_ROOT, MAX_JSON_BYTES, errors, "Lote 8")
    if raw is None:
        return set()
    text = raw.decode("utf-8", errors="replace")
    m = re.search(r"Words\s*=\s*\[(.*?)\];", text, re.S)
    if not m:
        errors.append("[ArtKeys.cs] não foi possível localizar a lista Words")
        return set()
    return set(re.findall(r'"([a-z0-9_]+)"', m.group(1)))


def check_lote8(errors: list[str]) -> str:
    """Valida Lote 8 Pré-v1.0: proveniência completa, lexicon_icons (52/52 ArtKeys.Words), mg_polish, truecolor nos 9 rigs, .gitignore e bloqueio pós-v1.0."""
    before = len(errors)
    word_count = 0
    cat_count = 0
    polish_count = 0
    rigs_truecolor = 0
    manifest_ids: set[str] = set()
    manifest_files: set[str] = set()
    manifest_dims: dict[str, tuple[int, int]] = {}
    try:
        prov = load_json_object(REPO_ROOT / "art" / "manifest" / "lote8_lexicon_polish_provenance.json", errors, "Lote 8")
        if prov is not None:
            if prov.get("schema_version") != 1 or prov.get("lote") != "lote8_lexicon_polish":
                errors.append("[lote8_lexicon_polish_provenance.json] cabeçalho schema_version/lote inválido")
            sources_list = prov.get("sources")
            assets_list = prov.get("assets")
            if not isinstance(sources_list, list) or not sources_list:
                errors.append("[lote8_lexicon_polish_provenance.json] lista 'sources' vazia ou ausente")
                sources_list = []
            if not isinstance(assets_list, list) or not assets_list:
                errors.append("[lote8_lexicon_polish_provenance.json] lista 'assets' vazia ou ausente")
                assets_list = []

            verified_sources: set[str] = set()
            for sentry in sources_list:
                if not isinstance(sentry, dict):
                    errors.append("[lote8_lexicon_polish_provenance.json] entrada em 'sources' deve ser objeto")
                    continue
                srel = sentry.get("path")
                ssha = sentry.get("sha256")
                if not isinstance(srel, str) or not isinstance(ssha, str):
                    errors.append("[lote8_lexicon_polish_provenance.json] fonte com campos não-string")
                    continue
                if _has_post_v1_fragment(srel):
                    errors.append(f"[lote8_lexicon_polish_provenance.json] fonte reservada pós-v1.0 proibida: {srel}")
                    continue
                if not is_repo_relative(srel) or not SHA256_RE.fullmatch(ssha):
                    errors.append(f"[lote8_lexicon_polish_provenance.json] fonte inválida: {srel}")
                    continue
                if srel in verified_sources:
                    errors.append(f"[lote8_lexicon_polish_provenance.json] fonte duplicada: {srel}")
                    continue
                spath = REPO_ROOT / srel
                try:
                    _check_no_symlink_chain(spath, REPO_ROOT)
                except (OSError, ValueError) as exc:
                    errors.append(f"[Lote 8] fonte bloqueada (CWE-59): {srel} ({exc})")
                    continue
                if os.path.lexists(spath):
                    sdata = read_checked(spath, REPO_ROOT, 48 << 20, errors, "Lote 8")
                    if sdata is not None and hashlib.sha256(sdata).hexdigest() != ssha:
                        errors.append(f"[Lote 8] hash da fonte divergente: {srel}")
                        continue
                verified_sources.add(srel)

            for item in assets_list:
                if not isinstance(item, dict):
                    errors.append("[lote8_lexicon_polish_provenance.json] entrada em 'assets' deve ser objeto")
                    continue
                item_id = item.get("id")
                master_rel = item.get("file")
                expected_sha = item.get("sha256")
                item_sources = item.get("sources")
                master_size = item.get("master_size")
                if not isinstance(item_id, str) or not isinstance(master_rel, str) or not isinstance(expected_sha, str):
                    errors.append("[lote8_lexicon_polish_provenance.json] ativo com metadados não-string")
                    continue
                if not isinstance(item_sources, list) or not item_sources or not all(isinstance(s, str) for s in item_sources):
                    errors.append(f"[lote8_lexicon_polish_provenance.json] lista 'sources' inválida no ativo: {item_id}")
                    continue
                if _has_post_v1_fragment(master_rel) or any(_has_post_v1_fragment(s) for s in item_sources):
                    errors.append(f"[lote8_lexicon_polish_provenance.json] ativo reservado pós-v1.0 proibido: {item_id}")
                    continue
                if any(not is_repo_relative(s) or s not in verified_sources for s in item_sources):
                    errors.append(f"[lote8_lexicon_polish_provenance.json] ativo referencia fonte não verificada: {item_id}")
                    continue
                if (not item_id or not is_repo_relative(master_rel) or not SHA256_RE.fullmatch(expected_sha)
                        or "_inbox_raw" in master_rel.replace("\\", "/").lower()):
                    errors.append(f"[lote8_lexicon_polish_provenance.json] entrada inválida: {item_id}")
                    continue
                if item_id in manifest_ids or master_rel in manifest_files:
                    errors.append(f"[lote8_lexicon_polish_provenance.json] ativo ou arquivo duplicado: {item_id} ({master_rel})")
                    continue
                manifest_ids.add(item_id)
                manifest_files.add(master_rel)
                data = read_checked(REPO_ROOT / master_rel, ART_ROOT, MAX_PNG_BYTES, errors, "Lote 8")
                if data is not None:
                    if hashlib.sha256(data).hexdigest() != expected_sha:
                        errors.append(f"[Lote 8] master alterado após promoção: {master_rel}")
                    if len(data) < 24 or data[:8] != b"\x89PNG\r\n\x1a\n":
                        errors.append(f"[Lote 8] assinatura PNG inválida: {master_rel}")
                    else:
                        pw, ph = struct.unpack(">II", data[16:24])
                        manifest_dims[item_id] = (int(pw), int(ph))
                        if (not isinstance(master_size, list) or len(master_size) != 2
                                or master_size != [int(pw), int(ph)]):
                            errors.append(f"[Lote 8] master_size divergente em {item_id}: manifesto={master_size} png={[pw, ph]}")

        # 1. Atlas lexicon_icons (cobertura 1:1 com os 52 ArtKeys.Words canônicos)
        check_atlas("lexicon_icons", "Lote 8", errors)
        canonical_words = _read_canonical_artkey_words(errors)
        lex_job = load_json_object(JOBS_DIR / "lexicon_icons.job.json", errors, "Lote 8")
        lex_ids: set[str] = set()
        job_logical: dict[str, tuple[int, int]] = {}
        if lex_job is not None:
            for d in lex_job.get("drawings") or []:
                did = str(d.get("id", ""))
                lex_ids.add(did)
                if isinstance(d.get("width"), int) and isinstance(d.get("height"), int):
                    job_logical[did] = (d["width"], d["height"])
            word_ids = {i[len("lex_word_"):] for i in lex_ids if i.startswith("lex_word_")}
            word_count = len(word_ids & canonical_words) if canonical_words else len(word_ids)
            cat_count = sum(1 for c in LOTE8_CATEGORY_IDS if c in lex_ids)
            if canonical_words:
                if missing_words := sorted(canonical_words - word_ids):
                    errors.append(f"[lexicon_icons] palavras de ArtKeys.Words ausentes: {missing_words}")
            elif word_count < 52:
                errors.append(f"[lexicon_icons] cobertura 100% exige 52 pictogramas de palavras, encontrado {word_count}")
            if missing_cats := [c for c in LOTE8_CATEGORY_IDS if c not in lex_ids]:
                errors.append(f"[lexicon_icons] medalhões de categoria ausentes: {missing_cats}")

        # 2. Atlas mg_polish (peças pintadas de mg_02/mg_04/mg_11 + máscaras TA-05)
        check_atlas("mg_polish", "Lote 8", errors)
        pol_job = load_json_object(JOBS_DIR / "mg_polish.job.json", errors, "Lote 8")
        pol_ids: set[str] = set()
        if pol_job is not None:
            for d in pol_job.get("drawings") or []:
                did = str(d.get("id", ""))
                pol_ids.add(did)
                if isinstance(d.get("width"), int) and isinstance(d.get("height"), int):
                    job_logical[did] = (d["width"], d["height"])
            polish_count = sum(1 for req in LOTE8_POLISH_REQUIRED_IDS if req in pol_ids)
            if missing_pol := [req for req in LOTE8_POLISH_REQUIRED_IDS if req not in pol_ids]:
                errors.append(f"[mg_polish] peças obrigatórias ausentes: {missing_pol}")

        expected_lote8_ids = lex_ids | pol_ids
        if manifest_ids != expected_lote8_ids:
            missing_in_manifest = sorted(expected_lote8_ids - manifest_ids)
            extra_in_manifest = sorted(manifest_ids - expected_lote8_ids)
            errors.append(
                f"[lote8_lexicon_polish_provenance.json] cobertura 1:1 divergente "
                f"(ausentes={missing_in_manifest}, extras={extra_in_manifest})"
            )
        for did, (lw, lh) in job_logical.items():
            if did in manifest_dims and manifest_dims[did] != (lw * 2, lh * 2):
                errors.append(f"[Lote 8] dimensão 2x inconsistente em {did}: master={manifest_dims[did]} job2x={(lw * 2, lh * 2)}")

        # 3. Truecolor RGBA8 obrigatório em TODAS as páginas de TODOS os 9 rigs (*rig* nunca podem usar --palette!)
        for rctx in LOTE8_ALL_RIG_CONTEXTS:
            if check_atlas(rctx, "Lote 8", errors) and check_rig_atlas_truecolor(rctx, "Lote 8", errors):
                rigs_truecolor += 1

        # 4. .gitignore precisa cobrir lexicon* e mg_* em linhas ativas (não comentadas)
        gi_raw = read_checked(REPO_ROOT / ".gitignore", REPO_ROOT, MAX_JSON_BYTES, errors, "Lote 8")
        if gi_raw is not None:
            gi_lines = {
                line.strip()
                for line in gi_raw.decode("utf-8", errors="replace").splitlines()
                if line.strip() and not line.lstrip().startswith("#")
            }
            if "/src/AlphaKids.Game/Assets/Toon/atlas/lexicon*" not in gi_lines and "/src/AlphaKids.Game/Assets/Toon/atlas/lexicon_*" not in gi_lines:
                errors.append("[.gitignore] regra ativa ausente para atlas privados lexicon_*")
            if "/src/AlphaKids.Game/Assets/Toon/atlas/mg_*" not in gi_lines:
                errors.append("[.gitignore] regra ativa ausente para atlas privados mg_*")
    except MALFORMED as exc:
        errors.append(f"[Lote 8] estrutura inesperada ({type(exc).__name__}: {exc})")
    status = "OK" if len(errors) == before else "FALHA"
    return (f"Prontidão Lote 8 : {word_count} palavras + {cat_count}/6 categorias (`lexicon_icons`) · "
            f"{polish_count}/{len(LOTE8_POLISH_REQUIRED_IDS)} peças (`mg_polish`) · "
            f"{rigs_truecolor}/{len(LOTE8_ALL_RIG_CONTEXTS)} rigs truecolor: {status}")


def validate_art_tree(require_lote1: bool = False, require_lote2: bool = False, require_lote3: bool = False,
                      require_lote3b: bool = False, require_lote4: bool = False, require_lote5: bool = False,
                      require_lote6: bool = False, require_lote7: bool = False, require_lote8: bool = False) -> int:
    errors: list[str] = []
    png_count = 0
    slice_count = 0
    rig_count = 0

    if not ART_ROOT.exists():
        print(f"ERROR: Pasta {ART_ROOT} ausente.", file=sys.stderr)
        return 1

    for dirpath, dirnames, filenames in os.walk(ART_ROOT, followlinks=False):
        base = Path(dirpath)
        safe_dirs: list[str] = []
        for dname in sorted(dirnames):
            if dname == "_inbox_raw":
                continue
            dpath = base / dname
            if _is_reparse_or_link(dpath):
                errors.append(f"Diretório symlink/junção proibido (CWE-59): {dpath.relative_to(ART_ROOT)}")
                continue
            safe_dirs.append(dname)
        dirnames[:] = safe_dirs

        for fname in sorted(filenames):
            if fname in (".gitkeep", "README.md"):
                continue
            path = base / fname
            if _is_reparse_or_link(path):
                errors.append(f"Arquivo symlink/junção proibido (CWE-59): {path.relative_to(ART_ROOT)}")
                continue

            if path.suffix.lower() == ".png":
                png_count += 1
                if not NAME_RE.match(path.name):
                    errors.append(f"Nome fora da taxonomia ISO (04 §1.2): {path.relative_to(ART_ROOT)}")
                try:
                    w, h = read_png_dimensions(path)
                    if w <= 0 or h <= 0 or w > 4096 or h > 4096:
                        errors.append(f"Dimensão PNG fora do limite 1..4096 ({w}x{h}): {path.name}")
                except Exception as exc:
                    errors.append(f"PNG corrompido ({path.name}): {exc}")

            elif path.name.endswith(".9slice.json"):
                slice_count += 1
                check_slice_sidecar(path, errors)

            elif path.name.endswith(".rig.json"):
                rig_count += 1
                check_library_rig(path, errors)

    lote1_ready = sum(1 for rel in LOTE1_EXPECTED_REL_PATHS if (ART_ROOT / rel).exists())
    if require_lote1 and lote1_ready < len(LOTE1_EXPECTED_REL_PATHS):
        missing = [rel for rel in LOTE1_EXPECTED_REL_PATHS if not (ART_ROOT / rel).exists()]
        errors.append(f"Lote 1 incompleto ({lote1_ready}/{len(LOTE1_EXPECTED_REL_PATHS)}). Faltam ex.: {missing[:5]}")

    lote2_summary = check_lote2(errors) if require_lote2 else None
    lote3_summary = check_lote3(errors) if require_lote3 else None
    lote3b_summary = check_lote3b(errors) if require_lote3b else None
    lote4_summary = check_lote4(errors) if require_lote4 else None
    lote5_summary = check_lote5(errors) if require_lote5 else None
    lote6_summary = check_lote6(errors) if require_lote6 else None
    lote7_summary = check_lote7(errors) if require_lote7 else None
    lote8_summary = check_lote8(errors) if require_lote8 else None

    print("=== AUDITORIA ISO DA BIBLIOTECA VISUAL (/assets/art/) ===")
    print(f"PNGs catalogados : {png_count} | Sidecars 9-Slice: {slice_count} | Rigs/Meshes 2D: {rig_count}")
    print(f"Prontidão Lote 1 : {lote1_ready}/{len(LOTE1_EXPECTED_REL_PATHS)} ativos reais presentes")
    if lote2_summary is not None:
        print(lote2_summary)
    if lote3_summary is not None:
        print(lote3_summary)
    if lote3b_summary is not None:
        print(lote3b_summary)
    if lote4_summary is not None:
        print(lote4_summary)
    if lote5_summary is not None:
        print(lote5_summary)
    if lote6_summary is not None:
        print(lote6_summary)
    if lote7_summary is not None:
        print(lote7_summary)
    if lote8_summary is not None:
        print(lote8_summary)

    if errors:
        print(f"\nFALHA NA VALIDAÇÃO ({len(errors)} erros):", file=sys.stderr)
        for e in errors[:25]:
            print(f"  * {e}", file=sys.stderr)
        return 1

    print("RESULTADO: TAXONOMIA E METADADOS VISUAIS 100% VÁLIDOS.")
    return 0


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--require-lote1", action="store_true")
    parser.add_argument("--require-lote2", action="store_true")
    parser.add_argument("--require-lote3", action="store_true")
    parser.add_argument("--require-lote3b", action="store_true")
    parser.add_argument("--require-lote4", action="store_true")
    parser.add_argument("--require-lote5", action="store_true")
    parser.add_argument("--require-lote6", action="store_true")
    parser.add_argument("--require-lote7", action="store_true")
    parser.add_argument("--require-lote8", action="store_true")
    args = parser.parse_args()
    sys.exit(validate_art_tree(args.require_lote1, args.require_lote2, args.require_lote3,
                               args.require_lote3b, args.require_lote4, args.require_lote5,
                               args.require_lote6, args.require_lote7, args.require_lote8))


if __name__ == "__main__":
    main()
