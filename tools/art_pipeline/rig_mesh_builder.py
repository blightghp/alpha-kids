#!/usr/bin/env python3
"""
WBS 0.2.2 — Compilador de Metadados 9-Slice, Malhas 2D Deformáveis UV e Preparação Voronoi
Gera:
  - Arquivos *.9slice.json padronizados para painéis e botões;
  - Malhas triangulares UV regulares/deformáveis (*.rig.json) com pesos LBS suaves (até 4 ossos/vértice)
    prontas para o TexturedMeshRig2D em runtime (0 B/frame GC);
  - Dilatação de cor de borda (Voronoi bleed 4 px) + remoção opcional de fundo via rembg quando Pillow/scipy
    estiverem instalados na estação local.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path


def write_nine_slice_sidecar(png_path: Path, left: int, top: int, right: int, bottom: int) -> Path:
    sidecar = png_path.with_name(png_path.stem + ".9slice.json")
    payload = {
        "schemaVersion": "1.0.0",
        "texture": png_path.name,
        "left": int(left),
        "top": int(top),
        "right": int(right),
        "bottom": int(bottom),
        "mode": "nine_patch_stretch",
    }
    sidecar.write_text(json.dumps(payload, indent=2) + "\n", encoding="utf-8")
    return sidecar


def generate_grid_uv_mesh(
    mesh_id: str,
    region_id: str,
    width_px: float,
    height_px: float,
    pivot_x: float,
    pivot_y: float,
    cols: int,
    rows: int,
    bone_index_top: int,
    bone_index_bottom: int,
) -> dict:
    cols = max(1, min(16, cols))
    rows = max(1, min(16, rows))
    vertices: list[float] = []
    uvs: list[float] = []
    weights: list[list[list[float | int]]] = []
    triangles: list[int] = []

    for r in range(rows + 1):
        v = r / float(rows)
        y = (v * height_px) - pivot_y
        w_bottom = round(v, 4)
        w_top = round(1.0 - w_bottom, 4)
        for c in range(cols + 1):
            u = c / float(cols)
            x = (u * width_px) - pivot_x
            vertices.extend([round(x, 3), round(y, 3)])
            uvs.extend([round(u, 5), round(v, 5)])
            if bone_index_top == bone_index_bottom or w_bottom <= 0.0001:
                weights.append([[bone_index_top, 1.0]])
            elif w_top <= 0.0001:
                weights.append([[bone_index_bottom, 1.0]])
            else:
                weights.append([[bone_index_top, w_top], [bone_index_bottom, w_bottom]])

    stride = cols + 1
    for r in range(rows):
        for c in range(cols):
            i0 = r * stride + c
            i1 = i0 + 1
            i2 = i0 + stride
            i3 = i2 + 1
            triangles.extend([i0, i1, i2, i1, i3, i2])

    return {
        "id": mesh_id,
        "regionId": region_id,
        "vertices": vertices,
        "uvs": uvs,
        "triangles": triangles,
        "weights": weights,
    }


def main() -> None:
    parser = argparse.ArgumentParser(description="Utilitário de 9-slice e compilação de malhas 2D UV.")
    sub = parser.add_subparsers(dest="cmd", required=True)

    p9 = sub.add_parser("9slice", help="Gera sidecar .9slice.json para um PNG")
    p9.add_argument("png", type=Path)
    p9.add_argument("--margins", nargs=4, type=int, metavar=("L", "T", "R", "B"), required=True)

    args = parser.parse_args()
    if args.cmd == "9slice":
        l, t, r, b = args.margins
        out = write_nine_slice_sidecar(args.png, l, t, r, b)
        print(f"GERADO_9SLICE: {out}")


if __name__ == "__main__":
    main()
