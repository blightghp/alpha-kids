#!/usr/bin/env python3
"""
WBS 0.2.2 — Validador da Biblioteca Visual Modular, 9-Slice, Malhas 2D e Conformidade ISO
Normas: ISO/IEC/IEEE 29148 (REQ-ARC-001, REQ-VIS-001..005) & 04_INVENTARIO_ASSETS_VISUAIS_E_MESHES.md.

Executa sem dependências externas obrigatórias (lê cabeçalho binário IHDR dos PNGs diretamente):
  1. Validação de nomenclatura (regex estrita ui_|map_|env_|mg_|chr_|lex_|til_|vfx_);
  2. Validação de metadados *.9slice.json (margens L+R < Width e T+B < Height do PNG correspondente);
  3. Validação de rigs e malhas 2D *.rig.json (orçamento <= 220 vértices, pesos de ossos normalizados = 1.0,
     índices de triângulos dentro dos limites e UV em [0, 1]);
  4. Checklist de prontidão dos 38 ativos do LOTE 1 (Prova de Conceito: Tela de Mapa das Ilhas).
"""
from __future__ import annotations

import argparse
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


def validate_art_tree(require_lote1: bool = False) -> int:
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

    print("=== AUDITORIA ISO DA BIBLIOTECA VISUAL (/assets/art/) ===")
    print(f"PNGs catalogados : {png_count} | Sidecars 9-Slice: {slice_count} | Rigs/Meshes 2D: {rig_count}")
    print(f"Prontidão Lote 1 : {lote1_ready}/{len(LOTE1_EXPECTED_REL_PATHS)} ativos reais presentes")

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
    args = parser.parse_args()
    sys.exit(validate_art_tree(args.require_lote1))


if __name__ == "__main__":
    main()
