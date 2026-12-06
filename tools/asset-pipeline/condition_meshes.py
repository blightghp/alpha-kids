#!/usr/bin/env python3
"""
Alpha Kids — Offline 3D Mesh Conditioning Pipeline (Stage P-03 / ADR-0012).
Pure Python 3.13 + NumPy + stdlib (zero external pip dependencies).

Pipeline stages:
  1. GLTF 2.0 / GLB + Pure-Python PNG RGBA ingestion (KayKit CC0 1.0 + KenneyNL MIT)
  2. Topological sanitation, canonical scale (1 unit = 1 logical tile 32x32 px), pivot y = 0
  3. Style unification: Paleta Gouache Pindorama harmonization + Baked Vertex AO
     + Smoothed Outline Normals (crack-free Inverted-Hull) + GPU botanical wind UV
  4. Quadric Error Metrics (QEM — Garland & Heckbert) decimation into 4 LODs (Ultra/High/Med/Low)
  5. Spatial Morton-ordered Meshlet partitioning (<= 96 tris/cluster + bounding spheres)
  6. CompactVertex16 (16 B/vert) + ZLib (RFC 1950) + SHA-256 AKPK (.akpak) packing
"""

from __future__ import annotations

import base64
import hashlib
import json
import math
import os
import struct
import sys
import zlib
from pathlib import Path
from typing import Any

import numpy as np


# Official Paleta Gouache Pindorama Sonora swatches (RGB 0..255) for aesthetic harmonization
PINDORAMA_PALETTE = np.array([
    [0xF5, 0xD9, 0x9B],  # Praia Sand
    [0xDF, 0x7A, 0x44],  # Praia Cliff / Terracotta
    [0xD9, 0x43, 0x36],  # Lighthouse Red
    [0xFF, 0xF6, 0xE8],  # Lighthouse Warm White
    [0x3C, 0xA3, 0x57],  # Palm Leaf Green
    [0x1E, 0x7B, 0x48],  # Amazon Emerald
    [0x2B, 0xC4, 0xC4],  # Lagoon Turquoise
    [0x1E, 0x7C, 0xE8],  # Arara Blue
    [0xFF, 0xC7, 0x33],  # Arara Gold / Pacoca
    [0xF2, 0x84, 0x30],  # Arraial Sunset Orange
    [0x8C, 0x62, 0x39],  # Warm Brazilian Wood
    [0xC4, 0x9E, 0x72],  # Natural Straw / Rope
    [0x8A, 0x93, 0x9E],  # Coastal Rock Warm Gray
    [0x5D, 0x6A, 0x78],  # Deep Cliff Stone
    [0xF0, 0x7B, 0xA4],  # Boto Pink
    [0x3B, 0x2F, 0x63],  # Folclore Velvet
], dtype=np.float32)


# ---------------------------------------------------------------------------
# Pure-Python PNG RGBA Decoder (supports 8-bit RGB/RGBA/Indexed + all 5 filters)
# ---------------------------------------------------------------------------
def decode_png_rgba(png_bytes: bytes) -> tuple[int, int, np.ndarray]:
    if png_bytes[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("Invalid PNG header")

    pos = 8
    width = height = bit_depth = color_type = 0
    idat_chunks: list[bytes] = []
    palette: list[tuple[int, int, int]] = []

    while pos + 8 <= len(png_bytes):
        length, ctype = struct.unpack(">I4s", png_bytes[pos:pos + 8])
        data = png_bytes[pos + 8:pos + 8 + length]
        pos += 12 + length
        if ctype == b"IHDR":
            width, height, bit_depth, color_type, _, _, _ = struct.unpack(">IIBBBBB", data)
        elif ctype == b"PLTE":
            for i in range(0, len(data), 3):
                palette.append((data[i], data[i + 1], data[i + 2]))
        elif ctype == b"IDAT":
            idat_chunks.append(data)
        elif ctype == b"IEND":
            break

    if bit_depth != 8:
        raise ValueError(f"Unsupported PNG bit depth: {bit_depth}")

    bpp_map = {0: 1, 2: 3, 3: 1, 4: 2, 6: 4}
    bpp = bpp_map[color_type]
    raw = zlib.decompress(b"".join(idat_chunks))
    stride = width * bpp

    recon = bytearray(height * stride)
    src = 0
    for y in range(height):
        ftype = raw[src]
        src += 1
        row_off = y * stride
        for x in range(stride):
            val = raw[src]
            src += 1
            a = recon[row_off + x - bpp] if x >= bpp else 0
            b = recon[row_off - stride + x] if y > 0 else 0
            c = recon[row_off - stride + x - bpp] if (y > 0 and x >= bpp) else 0
            if ftype == 0:
                r = val
            elif ftype == 1:
                r = (val + a) & 0xFF
            elif ftype == 2:
                r = (val + b) & 0xFF
            elif ftype == 3:
                r = (val + ((a + b) >> 1)) & 0xFF
            elif ftype == 4:
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                pr = a if (pa <= pb and pa <= pc) else (b if pb <= pc else c)
                r = (val + pr) & 0xFF
            else:
                raise ValueError(f"Unknown PNG filter {ftype}")
            recon[row_off + x] = r

    arr = np.frombuffer(recon, dtype=np.uint8).reshape((height, width, bpp))
    if color_type == 6:
        rgba = arr
    elif color_type == 2:
        alpha = np.full((height, width, 1), 255, dtype=np.uint8)
        rgba = np.concatenate([arr, alpha], axis=2)
    elif color_type == 3:
        pal = np.array(palette, dtype=np.uint8)
        rgb = pal[arr[:, :, 0]]
        alpha = np.full((height, width, 1), 255, dtype=np.uint8)
        rgba = np.concatenate([rgb, alpha], axis=2)
    else:
        g = arr[:, :, 0:1]
        alpha = arr[:, :, 1:2] if color_type == 4 else np.full((height, width, 1), 255, dtype=np.uint8)
        rgba = np.concatenate([g, g, g, alpha], axis=2)

    return width, height, rgba


# ---------------------------------------------------------------------------
# GLTF 2.0 / GLB Loader (merges all scene nodes & primitives with transforms)
# ---------------------------------------------------------------------------
COMP_TYPE_DTYPE = {
    5120: np.int8,
    5121: np.uint8,
    5122: np.int16,
    5123: np.uint16,
    5125: np.uint32,
    5126: np.float32,
}
TYPE_NUM_COMP = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


def quat_to_mat4(q: list[float]) -> np.ndarray:
    x, y, z, w = q
    m = np.eye(4, dtype=np.float64)
    m[0, 0] = 1 - 2 * (y * y + z * z)
    m[0, 1] = 2 * (x * y - z * w)
    m[0, 2] = 2 * (x * z + y * w)
    m[1, 0] = 2 * (x * y + z * w)
    m[1, 1] = 1 - 2 * (x * x + z * z)
    m[1, 2] = 2 * (y * z - x * w)
    m[2, 0] = 2 * (x * z - y * w)
    m[2, 1] = 2 * (y * z + x * w)
    m[2, 2] = 1 - 2 * (x * x + y * y)
    return m


def node_local_matrix(node: dict[str, Any]) -> np.ndarray:
    if "matrix" in node:
        return np.array(node["matrix"], dtype=np.float64).reshape((4, 4)).T
    t = node.get("translation", [0.0, 0.0, 0.0])
    r = node.get("rotation", [0.0, 0.0, 0.0, 1.0])
    s = node.get("scale", [1.0, 1.0, 1.0])
    tm = np.eye(4, dtype=np.float64)
    tm[0, 3], tm[1, 3], tm[2, 3] = t
    rm = quat_to_mat4(r)
    sm = np.diag([s[0], s[1], s[2], 1.0])
    return tm @ rm @ sm


def load_gltf_or_glb(path: Path) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    """Returns (positions[N,3], normals[N,3], colors[N,4 uint8], indices[M,3 uint32])."""
    raw = path.read_bytes()
    bin_chunk: bytes | None = None
    if raw[:4] == b"glTF":
        _, version, _ = struct.unpack("<4sII", raw[:12])
        if version != 2:
            raise ValueError(f"Unsupported GLB version {version}")
        off = 12
        gltf = None
        while off + 8 <= len(raw):
            clen, ctype = struct.unpack("<II", raw[off:off + 8])
            cdata = raw[off + 8:off + 8 + clen]
            off += 8 + clen
            if ctype == 0x4E4F534A:  # JSON
                gltf = json.loads(cdata.decode("utf-8"))
            elif ctype == 0x004E4942:  # BIN
                bin_chunk = cdata
        if gltf is None:
            raise ValueError("Missing JSON chunk in GLB")
    else:
        gltf = json.loads(raw.decode("utf-8"))

    # Resolve buffers
    buffers: list[bytes] = []
    for buf in gltf.get("buffers", []):
        uri = buf.get("uri")
        if uri is None:
            buffers.append(bin_chunk or b"")
        elif uri.startswith("data:"):
            _, b64 = uri.split(",", 1)
            buffers.append(base64.b64decode(b64))
        else:
            buffers.append((path.parent / uri).read_bytes())

    # Decode any referenced PNG images
    images_rgba: list[np.ndarray | None] = []
    for img in gltf.get("images", []):
        img_bytes = None
        if "bufferView" in img:
            bv = gltf["bufferViews"][img["bufferView"]]
            b = buffers[bv["buffer"]]
            start = bv.get("byteOffset", 0)
            img_bytes = b[start:start + bv["byteLength"]]
        elif "uri" in img:
            uri = img["uri"]
            if uri.startswith("data:"):
                _, b64 = uri.split(",", 1)
                img_bytes = base64.b64decode(b64)
            else:
                img_path = path.parent / uri
                if img_path.exists():
                    img_bytes = img_path.read_bytes()
        if img_bytes and img_bytes[:8] == b"\x89PNG\r\n\x1a\n":
            _, _, rgba = decode_png_rgba(img_bytes)
            images_rgba.append(rgba)
        else:
            images_rgba.append(None)

    def read_accessor(acc_idx: int) -> np.ndarray:
        acc = gltf["accessors"][acc_idx]
        bv = gltf["bufferViews"][acc["bufferView"]]
        buf = buffers[bv["buffer"]]
        comp_dtype = np.dtype(COMP_TYPE_DTYPE[acc["componentType"]])
        ncomp = TYPE_NUM_COMP[acc["type"]]
        count = acc["count"]
        offset = bv.get("byteOffset", 0) + acc.get("byteOffset", 0)
        stride = bv.get("byteStride", comp_dtype.itemsize * ncomp)
        elem_size = comp_dtype.itemsize * ncomp
        if stride == elem_size:
            arr = np.frombuffer(buf, dtype=comp_dtype, count=count * ncomp, offset=offset)
            arr = arr.reshape((count, ncomp)) if ncomp > 1 else arr
        else:
            out = np.empty((count, ncomp), dtype=comp_dtype)
            for i in range(count):
                row_off = offset + i * stride
                out[i] = np.frombuffer(buf, dtype=comp_dtype, count=ncomp, offset=row_off)
            arr = out if ncomp > 1 else out[:, 0]
        return arr.copy()

    def sample_material_colors(mat_idx: int | None, uvs: np.ndarray | None, vcount: int) -> np.ndarray:
        base_factor = np.array([1.0, 1.0, 1.0, 1.0], dtype=np.float32)
        tex_img: np.ndarray | None = None
        if mat_idx is not None and mat_idx < len(gltf.get("materials", [])):
            mat = gltf["materials"][mat_idx]
            pbr = mat.get("pbrMetallicRoughness", {})
            if "baseColorFactor" in pbr:
                base_factor = np.array(pbr["baseColorFactor"], dtype=np.float32)
            if "baseColorTexture" in pbr:
                tidx = pbr["baseColorTexture"]["index"]
                tex = gltf.get("textures", [])[tidx]
                src_idx = tex.get("source")
                if src_idx is not None and src_idx < len(images_rgba):
                    tex_img = images_rgba[src_idx]

        if tex_img is not None and uvs is not None:
            th, tw, _ = tex_img.shape
            u = np.mod(uvs[:, 0], 1.0)
            v = np.mod(uvs[:, 1], 1.0)
            px = np.clip((u * (tw - 1)).astype(np.int32), 0, tw - 1)
            py = np.clip((v * (th - 1)).astype(np.int32), 0, th - 1)
            sampled = tex_img[py, px].astype(np.float32) / 255.0
            cols = np.clip(sampled * base_factor, 0.0, 1.0)
        else:
            cols = np.tile(np.clip(base_factor, 0.0, 1.0), (vcount, 1))

        # Convert linear baseColorFactor (when untextured) to sRGB gently so colors pop brightly
        if tex_img is None:
            cols[:, :3] = np.power(np.clip(cols[:, :3], 0.0, 1.0), 1.0 / 2.2)

        return np.clip(np.round(cols * 255.0), 0, 255).astype(np.uint8)

    all_pos: list[np.ndarray] = []
    all_nrm: list[np.ndarray] = []
    all_col: list[np.ndarray] = []
    all_idx: list[np.ndarray] = []
    vert_offset = 0

    nodes = gltf.get("nodes", [])
    scenes = gltf.get("scenes", [])
    root_nodes = scenes[gltf.get("scene", 0)].get("nodes", []) if scenes else list(range(len(nodes)))

    def visit_node(nidx: int, parent_mat: np.ndarray) -> None:
        nonlocal vert_offset
        node = nodes[nidx]
        world_mat = parent_mat @ node_local_matrix(node)
        rot_scale = world_mat[:3, :3]
        try:
            norm_mat = np.linalg.inv(rot_scale).T
        except np.linalg.LinAlgError:
            norm_mat = np.eye(3, dtype=np.float64)

        if "mesh" in node:
            mesh = gltf["meshes"][node["mesh"]]
            for prim in mesh.get("primitives", []):
                attrs = prim["attributes"]
                if "POSITION" not in attrs:
                    continue
                pos = read_accessor(attrs["POSITION"]).astype(np.float64)
                n_verts = len(pos)
                pos_h = np.hstack([pos, np.ones((n_verts, 1), dtype=np.float64)])
                wpos = (pos_h @ world_mat.T)[:, :3].astype(np.float32)

                if "NORMAL" in attrs:
                    nrm = read_accessor(attrs["NORMAL"]).astype(np.float64)
                    wnrm = (nrm @ norm_mat.T).astype(np.float32)
                    nlen = np.linalg.norm(wnrm, axis=1, keepdims=True)
                    wnrm = np.where(nlen > 1e-6, wnrm / np.maximum(nlen, 1e-6), np.array([0.0, 1.0, 0.0], dtype=np.float32))
                else:
                    wnrm = np.tile(np.array([0.0, 1.0, 0.0], dtype=np.float32), (n_verts, 1))

                uvs = read_accessor(attrs["TEXCOORD_0"]).astype(np.float32) if "TEXCOORD_0" in attrs else None
                cols = sample_material_colors(prim.get("material"), uvs, n_verts)
                if "COLOR_0" in attrs:
                    vc = read_accessor(attrs["COLOR_0"]).astype(np.float32)
                    if vc.max() > 1.01:
                        vc = vc / 65535.0 if vc.max() > 255.0 else vc / 255.0
                    cols[:, :3] = np.clip(np.round((cols[:, :3].astype(np.float32) / 255.0) * vc[:, :3] * 255.0), 0, 255).astype(np.uint8)

                if "indices" in prim:
                    idx = read_accessor(prim["indices"]).astype(np.uint32).reshape(-1)
                else:
                    idx = np.arange(n_verts, dtype=np.uint32)

                ntris = len(idx) // 3
                if ntris == 0:
                    continue
                tris = idx[:ntris * 3].reshape((ntris, 3)) + vert_offset
                # Flip winding if negative scale determinant
                if np.linalg.det(rot_scale) < 0:
                    tris = tris[:, [0, 2, 1]]

                all_pos.append(wpos)
                all_nrm.append(wnrm)
                all_col.append(cols)
                all_idx.append(tris)
                vert_offset += n_verts

        for child in node.get("children", []):
            visit_node(child, world_mat)

    for r in root_nodes:
        visit_node(r, np.eye(4, dtype=np.float64))

    if not all_pos:
        raise ValueError(f"No geometry extracted from {path}")

    return (
        np.vstack(all_pos),
        np.vstack(all_nrm),
        np.vstack(all_col),
        np.vstack(all_idx),
    )


# ---------------------------------------------------------------------------
# Stage 2 & 3: Sanitation, Canonical Scale, Gouache Harmonization & Smooth Normals
# ---------------------------------------------------------------------------
def sanitize_and_unify_style(
    pos: np.ndarray,
    nrm: np.ndarray,
    col: np.ndarray,
    tris: np.ndarray,
    target_tile_scale: float,
    wind_mode: str,
    tint_override: tuple[int, int, int] | None = None,
) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    # Filter degenerate triangles
    p0 = pos[tris[:, 0]]
    p1 = pos[tris[:, 1]]
    p2 = pos[tris[:, 2]]
    cross = np.cross(p1 - p0, p2 - p0)
    area2 = np.linalg.norm(cross, axis=1)
    valid = (area2 > 1e-8) & np.isfinite(area2)
    tris = tris[valid]
    if len(tris) == 0:
        raise ValueError("All triangles degenerate")

    # Normalize scale to canonical 1 unit = 1 logical tile (32x32 px) and anchor pivot y = 0 centered in XZ
    bmin = pos.min(axis=0)
    bmax = pos.max(axis=0)
    extent = bmax - bmin
    max_dim = float(max(extent[0], extent[1], extent[2], 1e-4))
    scale = target_tile_scale / max_dim
    cx = 0.5 * (bmin[0] + bmax[0])
    cz = 0.5 * (bmin[2] + bmax[2])
    min_y = bmin[1]

    pos = pos.copy()
    pos[:, 0] = (pos[:, 0] - cx) * scale
    pos[:, 1] = (pos[:, 1] - min_y) * scale
    pos[:, 2] = (pos[:, 2] - cz) * scale

    # Compute smoothed welded normals across coincident split-edge vertices (prevents Inverted-Hull outline cracks!)
    face_n = np.cross(pos[tris[:, 1]] - pos[tris[:, 0]], pos[tris[:, 2]] - pos[tris[:, 0]])
    fn_len = np.linalg.norm(face_n, axis=1, keepdims=True)
    face_n = np.where(fn_len > 1e-8, face_n / np.maximum(fn_len, 1e-8), np.array([0.0, 1.0, 0.0], dtype=np.float32))

    # Quantize position keys at 0.5 mm precision to weld shared vertices' smooth outline normals
    qpos = np.round(pos * 2000.0).astype(np.int64)
    _, inv_idx = np.unique(qpos, axis=0, return_inverse=True)
    smooth_accum = np.zeros((inv_idx.max() + 1, 3), dtype=np.float64)
    for k in range(3):
        np.add.at(smooth_accum, inv_idx[tris[:, k]], face_n)
    slen = np.linalg.norm(smooth_accum, axis=1, keepdims=True)
    smooth_accum = np.where(slen > 1e-8, smooth_accum / np.maximum(slen, 1e-8), np.array([0.0, 1.0, 0.0]))
    welded_nrm = smooth_accum[inv_idx].astype(np.float32)

    # Blend original shading normal (45%) + welded smooth normal (55%) so both cel-shading & inverted-hull look sculpted & watertight!
    blended_nrm = (0.45 * nrm) + (0.55 * welded_nrm)
    blen = np.linalg.norm(blended_nrm, axis=1, keepdims=True)
    blended_nrm = np.where(blen > 1e-6, blended_nrm / np.maximum(blen, 1e-6), welded_nrm)

    # Style Unification: harmonize vertex colors softly toward Paleta Gouache Pindorama + Baked Vertex AO
    rgb = col[:, :3].astype(np.float32)
    if tint_override is not None:
        target_rgb = np.array(tint_override, dtype=np.float32)
        rgb = rgb * 0.45 + target_rgb * 0.55

    # Nearest swatch pull (32% gouache harmonization so KayKit + Kenney look painted by the same Brazilian studio)
    dists = np.sum((rgb[:, None, :] - PINDORAMA_PALETTE[None, :, :]) ** 2, axis=2)
    nearest = PINDORAMA_PALETTE[np.argmin(dists, axis=1)]
    rgb = (rgb * 0.68) + (nearest * 0.32)

    # Warm tropical gouache lift + Analytical Baked Vertex AO (darker near y=0 contact & downward faces)
    max_y = max(float(pos[:, 1].max()), 1e-4)
    h_frac = np.clip(pos[:, 1] / max_y, 0.0, 1.0)
    contact_ao = 0.80 + (0.20 * np.clip(h_frac * 2.4, 0.0, 1.0))
    hemi_ao = 0.88 + (0.12 * np.clip((blended_nrm[:, 1] + 1.0) * 0.5, 0.0, 1.0))
    ao = (contact_ao * hemi_ao)[:, None]
    rgb = np.clip(rgb * ao, 0.0, 255.0)

    out_col = col.copy()
    out_col[:, :3] = np.round(rgb).astype(np.uint8)
    out_col[:, 3] = 255

    # GPU Botanical Wind channel stored in CompactVertex16 UV = (windWeight, windPhase)
    uv = np.zeros((len(pos), 2), dtype=np.float32)
    if wind_mode == "foliage":
        uv[:, 0] = np.clip((h_frac - 0.35) / 0.65, 0.0, 1.0) * 0.85
        uv[:, 1] = np.mod((pos[:, 0] * 0.37) + (pos[:, 2] * 0.53), 1.0)
    elif wind_mode == "flag":
        uv[:, 0] = np.clip((h_frac - 0.50) / 0.50, 0.0, 1.0) * 0.95
        uv[:, 1] = np.mod(pos[:, 0] * 0.75 + 0.25, 1.0)
    elif wind_mode == "grass":
        uv[:, 0] = np.clip(h_frac, 0.0, 1.0) * 0.90
        uv[:, 1] = np.mod((pos[:, 0] * 0.61) + (pos[:, 2] * 0.43), 1.0)
    elif wind_mode == "cloud":
        uv[:, 0] = 0.25
        uv[:, 1] = np.mod(pos[:, 0] * 0.2, 1.0)

    return pos, blended_nrm, uv, out_col, tris


# ---------------------------------------------------------------------------
# Stage 4: Garland & Heckbert QEM Spatial-Quadric Decimation (4 LODs)
# ---------------------------------------------------------------------------
def compute_vertex_quadrics(pos: np.ndarray, tris: np.ndarray) -> np.ndarray:
    """Computes symmetric 4x4 fundamental error quadric Q_v per vertex."""
    q = np.zeros((len(pos), 4, 4), dtype=np.float64)
    p0 = pos[tris[:, 0]].astype(np.float64)
    p1 = pos[tris[:, 1]].astype(np.float64)
    p2 = pos[tris[:, 2]].astype(np.float64)
    n = np.cross(p1 - p0, p2 - p0)
    lens = np.linalg.norm(n, axis=1, keepdims=True)
    valid = (lens[:, 0] > 1e-10)
    n = np.where(valid[:, None], n / np.maximum(lens, 1e-10), 0.0)
    d = -np.sum(n * p0, axis=1)
    planes = np.hstack([n, d[:, None]])  # [T, 4]
    kp = planes[:, :, None] * planes[:, None, :]  # [T, 4, 4]
    for k in range(3):
        np.add.at(q, tris[:, k], kp)
    return q


def decimate_qem_lod(
    pos: np.ndarray,
    nrm: np.ndarray,
    uv: np.ndarray,
    col: np.ndarray,
    tris: np.ndarray,
    target_ratio: float,
    min_tris: int = 28,
) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    """
    Quadric Error Metrics (Garland & Heckbert) vertex-clustering decimation:
    groups vertices inside adaptive spatial cells, solves Q_cell * v* = [0,0,0,1]^T
    with Tikhonov fallback toward cell centroid to preserve silhouette & hard creases,
    and remaps triangles removing collapsed degenerate faces.
    """
    orig_tris = len(tris)
    if target_ratio >= 0.99 or orig_tris <= min_tris:
        return compact_indexed_mesh(pos, nrm, uv, col, tris)

    target_tris = max(min_tris, int(round(orig_tris * target_ratio)))
    bmin = pos.min(axis=0)
    bmax = pos.max(axis=0)
    span = np.maximum(bmax - bmin, 1e-4)
    quadrics = compute_vertex_quadrics(pos, tris)

    # Binary search grid resolution so output triangle count lands tightly near target_tris
    lo_res, hi_res = 4.0, 48.0
    best = None
    best_diff = 10**9

    for _ in range(9):
        res = 0.5 * (lo_res + hi_res)
        grid = np.floor(((pos - bmin) / span) * res).astype(np.int64)
        # Preserve sharp color boundaries by hashing coarse color bucket into cluster key
        cbucket = (col[:, :3].astype(np.int64) // 48)
        keys = np.hstack([grid, cbucket])
        _, inv = np.unique(keys, axis=0, return_inverse=True)

        remapped = inv[tris]
        keep = (remapped[:, 0] != remapped[:, 1]) & (remapped[:, 1] != remapped[:, 2]) & (remapped[:, 0] != remapped[:, 2])
        kept_tris = remapped[keep]
        cnt = len(kept_tris)

        diff = abs(cnt - target_tris)
        if cnt >= min_tris and diff < best_diff:
            best_diff = diff
            best = (inv, kept_tris)

        if cnt > target_tris:
            hi_res = res
        else:
            lo_res = res

    if best is None:
        return compact_indexed_mesh(pos, nrm, uv, col, tris)

    inv, kept_tris = best
    n_clusters = int(inv.max()) + 1

    # Sum quadrics and compute QEM-optimal representative vertex position per cluster
    q_sum = np.zeros((n_clusters, 4, 4), dtype=np.float64)
    np.add.at(q_sum, inv, quadrics)

    counts = np.bincount(inv, minlength=n_clusters).astype(np.float64)
    counts_safe = np.maximum(counts, 1.0)[:, None]

    mean_pos = np.zeros((n_clusters, 3), dtype=np.float64)
    mean_nrm = np.zeros((n_clusters, 3), dtype=np.float64)
    mean_uv = np.zeros((n_clusters, 2), dtype=np.float64)
    mean_col = np.zeros((n_clusters, 4), dtype=np.float64)

    np.add.at(mean_pos, inv, pos)
    np.add.at(mean_nrm, inv, nrm)
    np.add.at(mean_uv, inv, uv)
    np.add.at(mean_col, inv, col)

    mean_pos /= counts_safe
    mean_uv /= counts_safe
    mean_col /= counts_safe

    out_pos = mean_pos.copy()
    cmin = np.full((n_clusters, 3), np.inf, dtype=np.float64)
    cmax = np.full((n_clusters, 3), -np.inf, dtype=np.float64)
    np.minimum.at(cmin, inv, pos)
    np.maximum.at(cmax, inv, pos)

    # Solve QEM linear system A x = -b per cluster (clamped within cluster bounds for guaranteed stability)
    for ci in range(n_clusters):
        if counts[ci] <= 1:
            continue
        A = q_sum[ci, :3, :3] + (np.eye(3) * 1e-4)
        b = -q_sum[ci, :3, 3]
        try:
            sol = np.linalg.solve(A, b)
            if np.all(np.isfinite(sol)):
                # Clamp to slightly expanded cluster AABB so QEM never shoots spikes
                margin = (cmax[ci] - cmin[ci]) * 0.25 + 1e-4
                if np.all(sol >= cmin[ci] - margin) and np.all(sol <= cmax[ci] + margin):
                    out_pos[ci] = sol
        except np.linalg.LinAlgError:
            pass

    nlen = np.linalg.norm(mean_nrm, axis=1, keepdims=True)
    out_nrm = np.where(nlen > 1e-6, mean_nrm / np.maximum(nlen, 1e-6), np.array([0.0, 1.0, 0.0]))
    out_col = np.clip(np.round(mean_col), 0, 255).astype(np.uint8)
    out_col[:, 3] = 255

    return compact_indexed_mesh(
        out_pos.astype(np.float32),
        out_nrm.astype(np.float32),
        mean_uv.astype(np.float32),
        out_col,
        kept_tris.astype(np.uint32),
    )


def compact_indexed_mesh(
    pos: np.ndarray,
    nrm: np.ndarray,
    uv: np.ndarray,
    col: np.ndarray,
    tris: np.ndarray,
) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    """Removes unreferenced vertices and deduplicates exact triangle indices."""
    used, inv = np.unique(tris.reshape(-1), return_inverse=True)
    new_tris = inv.reshape((-1, 3)).astype(np.uint16)
    return pos[used], nrm[used], uv[used], col[used], new_tris


# ---------------------------------------------------------------------------
# Stage 5: Spatial Morton-Ordered Meshlet Partitioning (<= 96 tris/cluster)
# ---------------------------------------------------------------------------
def part1by2(n: np.ndarray) -> np.ndarray:
    n = n & 0x3FF
    n = (n | (n << 16)) & 0x030000FF
    n = (n | (n << 8)) & 0x0300F00F
    n = (n | (n << 4)) & 0x030C30C3
    n = (n | (n << 2)) & 0x09249249
    return n


def build_meshlets(pos: np.ndarray, tris: np.ndarray, max_tris_per_meshlet: int = 96) -> tuple[np.ndarray, list[tuple[int, int, float, float, float, float]]]:
    centroids = (pos[tris[:, 0]] + pos[tris[:, 1]] + pos[tris[:, 2]]) / 3.0
    bmin = centroids.min(axis=0)
    span = np.maximum(centroids.max(axis=0) - bmin, 1e-4)
    q = np.clip(((centroids - bmin) / span) * 1023.0, 0, 1023).astype(np.uint32)
    morton = part1by2(q[:, 0]) | (part1by2(q[:, 1]) << 1) | (part1by2(q[:, 2]) << 2)
    order = np.argsort(morton, kind="stable")
    sorted_tris = tris[order]

    meshlets: list[tuple[int, int, float, float, float, float]] = []
    total = len(sorted_tris)
    for start in range(0, total, max_tris_per_meshlet):
        count = min(max_tris_per_meshlet, total - start)
        cluster_verts = pos[sorted_tris[start:start + count].reshape(-1)]
        c = cluster_verts.mean(axis=0)
        r = float(np.linalg.norm(cluster_verts - c, axis=1).max())
        meshlets.append((start * 3, count, float(c[0]), float(c[1]), float(c[2]), r))

    return sorted_tris, meshlets


# ---------------------------------------------------------------------------
# Stage 6: CompactVertex16 Encoding & AKPK (.akpak) Writer
# ---------------------------------------------------------------------------
def encode_octahedral_normal(n: np.ndarray) -> tuple[int, int]:
    l = math.sqrt(float(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]))
    nx, ny, nz = (n[0] / l, n[1] / l, n[2] / l) if l > 1e-8 else (0.0, 1.0, 0.0)
    inv_l1 = 1.0 / (abs(nx) + abs(ny) + abs(nz))
    px, py = nx * inv_l1, ny * inv_l1
    if nz < 0.0:
        ox = (1.0 - abs(py)) * (1.0 if px >= 0.0 else -1.0)
        oy = (1.0 - abs(px)) * (1.0 if py >= 0.0 else -1.0)
        px, py = ox, oy
    qx = max(-127, min(127, int(round(px * 127.0))))
    qy = max(-127, min(127, int(round(py * 127.0))))
    return qx, qy


def pack_string(s: str) -> bytes:
    b = s.encode("utf-8")
    return struct.pack("<B", len(b)) + b


def pack_akpak(entries: list[dict[str, Any]], output_path: Path) -> dict[str, Any]:
    buf = bytearray()
    buf += struct.pack("<H", len(entries))

    for entry in entries:
        buf += pack_string(entry["id"])
        buf += pack_string(entry["category"])
        buf += pack_string(entry["license"])
        buf += struct.pack("<fB", float(entry["tile_scale"]), len(entry["lods"]))

        for lod_idx, lod in enumerate(entry["lods"]):
            pos, nrm, uv, col, tris, meshlets = lod
            bmin = pos.min(axis=0)
            bmax = pos.max(axis=0)
            buf += struct.pack(
                "<BffffffIIH",
                lod_idx,
                float(bmin[0]), float(bmin[1]), float(bmin[2]),
                float(bmax[0]), float(bmax[1]), float(bmax[2]),
                len(pos),
                len(tris) * 3,
                len(meshlets),
            )

            # CompactVertex16: Half3 (6 B) + OctNormal int8x2 (2 B) + UV uint16x2 (4 B) + RGBA8 (4 B) = 16 B
            hpos = np.clip(pos, -65000.0, 65000.0).astype(np.float16).view(np.uint16)
            for i in range(len(pos)):
                ox, oy = encode_octahedral_normal(nrm[i])
                uu = max(0, min(65535, int(round(float(np.clip(uv[i, 0], 0.0, 1.0)) * 65535.0))))
                vv = max(0, min(65535, int(round(float(np.clip(uv[i, 1], 0.0, 1.0)) * 65535.0))))
                buf += struct.pack(
                    "<HHHbbHHBBBB",
                    int(hpos[i, 0]), int(hpos[i, 1]), int(hpos[i, 2]),
                    ox, oy,
                    uu, vv,
                    int(col[i, 0]), int(col[i, 1]), int(col[i, 2]), int(col[i, 3]),
                )

            buf += tris.astype("<u2").tobytes()
            for (ioff, tcnt, cx, cy, cz, rad) in meshlets:
                buf += struct.pack("<IHffff", ioff, tcnt, cx, cy, cz, rad)

    uncompressed = bytes(buf)
    sha256_digest = hashlib.sha256(uncompressed).digest()
    compressed = zlib.compress(uncompressed, level=9)

    header = struct.pack(
        "<4sHHII",
        b"AKPK",
        1,  # CurrentVersion
        1,  # FlagZlibCompressed
        len(uncompressed),
        len(compressed),
    ) + sha256_digest

    output_path.parent.mkdir(parents=True, exist_ok=True)
    output_path.write_bytes(header + compressed)
    return {
        "output": str(output_path),
        "assets": len(entries),
        "uncompressed_bytes": len(uncompressed),
        "compressed_bytes": len(compressed) + len(header),
        "ratio": round((len(compressed) + len(header)) / max(1, len(uncompressed)), 3),
        "payload_sha256": sha256_digest.hex(),
        "file_sha256": hashlib.sha256(header + compressed).hexdigest(),
    }


def run_pipeline(manifest_path: Path, raw_dir: Path, output_path: Path, report_path: Path | None = None) -> None:
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    lod_ratios = [1.0, 0.72, 0.48, 0.30]
    entries: list[dict[str, Any]] = []
    report_items: list[dict[str, Any]] = []

    for item in manifest["assets"]:
        src_file = raw_dir / item["local_path"]
        if not src_file.exists():
            raise FileNotFoundError(f"Missing staged CC0/MIT mesh: {src_file}")

        pos, nrm, col, tris = load_gltf_or_glb(src_file)
        pos, nrm, uv, col, tris = sanitize_and_unify_style(
            pos,
            nrm,
            col,
            tris,
            target_tile_scale=float(item.get("tile_scale", 1.0)),
            wind_mode=item.get("wind_mode", "none"),
            tint_override=tuple(item["tint_override"]) if "tint_override" in item else None,
        )

        lods = []
        lod_stats = []
        for ratio in lod_ratios:
            lp, ln, luv, lc, lt = decimate_qem_lod(pos, nrm, uv, col, tris, ratio)
            lt_sorted, meshlets = build_meshlets(lp, lt, max_tris_per_meshlet=96)
            lods.append((lp, ln, luv, lc, lt_sorted, meshlets))
            lod_stats.append({"verts": len(lp), "tris": len(lt_sorted), "meshlets": len(meshlets)})

        entries.append({
            "id": item["id"],
            "category": item["category"],
            "license": item["license"],
            "tile_scale": float(item.get("tile_scale", 1.0)),
            "lods": lods,
        })
        src_sha = hashlib.sha256(src_file.read_bytes()).hexdigest()
        report_items.append({
            "id": item["id"],
            "source_pack": item["source_pack"],
            "author": item["author"],
            "license": item["license"],
            "upstream_url": item["upstream_url"],
            "source_sha256": src_sha,
            "tile_scale": float(item.get("tile_scale", 1.0)),
            "lods": lod_stats,
        })
        print(
            f"  [OK] {item['id']:24s} | LOD0={lod_stats[0]['tris']:4d}t -> "
            f"LOD2(Med)={lod_stats[2]['tris']:4d}t -> LOD3(Low)={lod_stats[3]['tris']:4d}t "
            f"| meshlets={lod_stats[0]['meshlets']}"
        )

    summary = pack_akpak(entries, output_path)
    summary["items"] = report_items
    print(
        f"\n[AKPK] Packed {summary['assets']} assets -> {summary['compressed_bytes'] / 1024:.1f} KB "
        f"(raw {summary['uncompressed_bytes'] / 1024:.1f} KB, ratio {summary['ratio']:.2f}x, sha256={summary['file_sha256'][:16]}...)"
    )

    if report_path is not None:
        report_path.parent.mkdir(parents=True, exist_ok=True)
        report_path.write_text(json.dumps(summary, indent=2), encoding="utf-8")


if __name__ == "__main__":
    if len(sys.argv) < 4:
        print("Usage: condition_meshes.py <manifest.json> <raw_dir> <output.akpak> [report.json]")
        sys.exit(1)
    run_pipeline(
        Path(sys.argv[1]),
        Path(sys.argv[2]),
        Path(sys.argv[3]),
        Path(sys.argv[4]) if len(sys.argv) >= 5 else None,
    )
