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
  5. Com --require-lote2 (Splash da Ilha 1): os 11 masters pintados (2× o tamanho lógico do job), os 18 masters do rig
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
"""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import struct
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
ART_ROOT = REPO_ROOT / "assets" / "art"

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


def read_png_dimensions(png_path: Path) -> tuple[int, int]:
    header = png_path.read_bytes()[:24]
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
    """Lê um arquivo que precisa estar dentro de `root` (CWE-22) e não passar de `limit` bytes (CWE-400)."""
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
    name = path.relative_to(REPO_ROOT).as_posix()
    if not path.is_file():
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

# id da região -> arquivo do master em characters/lala/rig; master = 4× o tamanho lógico do job lala_rig
LOTE2_RIG_MASTERS = {
    "chr_lala_head_base_open": "chr_lala_head_base__open.png",
    "chr_lala_head_base_closed": "chr_lala_head_base__closed.png",
    "chr_lala_head_victory": "chr_lala_head_victory.png",
    "chr_lala_head_gentle_doubt": "chr_lala_head_gentle_doubt.png",
    "chr_lala_head_incentive": "chr_lala_head_incentive.png",
    "chr_lala_head_startled": "chr_lala_head_startled.png",
    "chr_lala_head_courageous": "chr_lala_head_courageous.png",
    "chr_lala_eyelid_closed": "chr_lala_eyelid__closed.png",
    "chr_lala_crest_tuft": "chr_lala_crest_tuft.png",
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
    if not path.is_file():
        errors.append(f"Arquivo do {lote} ausente: {path.relative_to(REPO_ROOT).as_posix()}")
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

    states = rig.get("states") or {}
    if set(states) != set(LALA_EXPRESSIONS):
        fail(f"estados diferentes das expressões do domínio: {sorted(states)}")
    for state, chosen in states.items():
        for slot_id, name in chosen.items():
            if slot_id == "head" and name == "base":
                if not {"base_open", "base_closed"} <= set(slots.get("head", {})):
                    fail(f"estado {state}: 'base' exige base_open e base_closed")
            elif name not in slots.get(slot_id, {}):
                fail(f"estado {state}: anexo inexistente {slot_id}/{name}")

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
        if clip.get("trigger") == "timer" and not clip.get("repeatSeconds", 0) > 0:
            fail(f"clipe {clip.get('id')}: repetição sem repeatSeconds")

    if len(errors) == before:
        check_lala_vertex_budgets(mesh_vertices, slots, states, fail)
    return len(errors) == before


def check_lala_vertex_budgets(mesh_vertices: dict, slots: dict, states: dict, fail) -> None:
    """Pior caso visível de cada estado (com a pálpebra quando a cabeça é "base") dentro do orçamento do perfil."""
    for state, chosen in states.items():
        visible = dict(chosen)
        if visible.get("head") == "base":
            visible["head"] = "base_open"
            visible["eyelid"] = "closed"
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
        if hashlib.sha256(path.read_bytes()).hexdigest() != entry.get("output_sha256"):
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


def check_atlas(context: str, lote: str, errors: list[str]) -> bool:
    """O atlas tem os mesmos desenhos do job (tamanho e pivô), nas quatro escalas, com as páginas declaradas."""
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
            sizes = page_sizes.setdefault(float(variant["scale"]), [])
            for page in variant.get("pages") or []:
                file = str(page.get("file", ""))
                if not re.fullmatch(rf"{context}@[0-9]+(\.[0-9]+)?x_[0-9]+\.png", file):
                    fail(f"nome de página inesperado: '{file}'")
                    continue
                sizes.append((int(page["width"]), int(page["height"])))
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


def validate_art_tree(require_lote1: bool = False, require_lote2: bool = False, require_lote3: bool = False,
                      require_lote3b: bool = False, require_lote4: bool = False) -> int:
    errors: list[str] = []
    png_count = 0
    slice_count = 0
    rig_count = 0

    if not ART_ROOT.exists():
        print(f"ERROR: Pasta {ART_ROOT} ausente.", file=sys.stderr)
        return 1

    for path in sorted(ART_ROOT.rglob("*")):
        if not path.is_file() or "_inbox_raw" in path.parts or path.name in (".gitkeep", "README.md"):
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
            meta = json.loads(path.read_text(encoding="utf-8"))
            target_png = path.with_name(path.name.replace(".9slice.json", ".png"))
            for side in ("left", "top", "right", "bottom"):
                if int(meta.get(side, -1)) < 0:
                    errors.append(f"Margem 9-slice '{side}' inválida em {path.name}")
            if target_png.exists():
                w, h = read_png_dimensions(target_png)
                if meta["left"] + meta["right"] >= w or meta["top"] + meta["bottom"] >= h:
                    errors.append(f"Margens 9-slice excedem dimensões ({w}x{h}) em {path.name}")

        elif path.name.endswith(".rig.json"):
            rig_count += 1
            rig = json.loads(path.read_text(encoding="utf-8"))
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

    lote1_ready = sum(1 for rel in LOTE1_EXPECTED_REL_PATHS if (ART_ROOT / rel).exists())
    if require_lote1 and lote1_ready < len(LOTE1_EXPECTED_REL_PATHS):
        missing = [rel for rel in LOTE1_EXPECTED_REL_PATHS if not (ART_ROOT / rel).exists()]
        errors.append(f"Lote 1 incompleto ({lote1_ready}/{len(LOTE1_EXPECTED_REL_PATHS)}). Faltam ex.: {missing[:5]}")

    lote2_summary = check_lote2(errors) if require_lote2 else None
    lote3_summary = check_lote3(errors) if require_lote3 else None
    lote3b_summary = check_lote3b(errors) if require_lote3b else None
    lote4_summary = check_lote4(errors) if require_lote4 else None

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
    args = parser.parse_args()
    sys.exit(validate_art_tree(args.require_lote1, args.require_lote2, args.require_lote3,
                               args.require_lote3b, args.require_lote4))


if __name__ == "__main__":
    main()
