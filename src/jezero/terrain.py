"""Terrain geometry in east/up/north metres; rows run south to north.

JZMS v1: magic, uint32 version/vertex-count/index-count (little endian),
interleaved float32 position(3)/normal(3)/UV(2), then uint32 indices.
Skirts hide visual LOD cracks and are NEVER included in collision geometry.
"""
from __future__ import annotations

import struct
from pathlib import Path

import numpy as np
from scipy.ndimage import binary_erosion, distance_transform_edt, maximum_filter, minimum_filter


def derivatives(heights: np.ndarray, valid: np.ndarray, spacing: float):
    if spacing <= 0 or heights.shape != valid.shape or min(heights.shape) < 3:
        raise ValueError("Height/mask grids must match and contain at least 3x3 samples; spacing must be positive")
    # Fill only for calculating derivatives, never for exported terrain/coverage.
    indices = distance_transform_edt(~valid, return_distances=False, return_indices=True)
    filled = heights[tuple(indices)]
    dz, dx = np.gradient(filled.astype(np.float64), spacing, spacing)
    normals = np.stack([-dx, np.ones_like(dx), -dz], axis=-1)
    normals /= np.linalg.norm(normals, axis=-1, keepdims=True)
    slope = np.degrees(np.arctan(np.hypot(dx, dz)))
    derivative_valid = binary_erosion(valid, structure=np.ones((3, 3)), border_value=0)
    return normals.astype(np.float32), slope.astype(np.float32), derivative_valid


def mesh(heights, valid, normals, spacing, step=1, skirt_depth=0, texture_width=None):
    heights, valid = np.asarray(heights), np.asarray(valid, dtype=bool)
    if heights.shape != valid.shape or normals.shape != (*heights.shape, 3):
        raise ValueError("Grid dimensions do not match")
    rows, cols = heights.shape
    if step < 1 or (rows - 1) % step or (cols - 1) % step:
        raise ValueError("LOD step must divide the number of grid cells")
    if not np.isfinite(heights[valid]).all():
        raise ValueError("Valid terrain has non-finite heights")
    zz, xx = np.meshgrid(np.arange(0, rows, step), np.arange(0, cols, step), indexing="ij")
    w = texture_width or cols
    vertices = np.concatenate([
        np.stack([xx * spacing, np.where(valid[zz, xx], heights[zz, xx], 0), zz * spacing], axis=-1),
        normals[zz, xx],
        np.stack([(xx / (cols - 1) * (w - 1) + .5) / w,
                  (zz / (rows - 1) * (w - 1) + .5) / w], axis=-1)
    ], axis=-1).reshape(-1, 8).astype("<f4")
    # An LOD cell is supported only if every underlying fine sample is valid.
    bad = np.pad((~valid).astype(np.int64), ((1, 0), (1, 0))).cumsum(0).cumsum(1)
    triangles = []
    n = xx.shape[1]
    for r in range(xx.shape[0] - 1):
        for c in range(n - 1):
            y, x = r * step, c * step
            count = bad[y + step + 1, x + step + 1] - bad[y, x + step + 1] - bad[y + step + 1, x] + bad[y, x]
            if count == 0:
                a = r * n + c
                triangles.extend([a, a + n, a + 1, a + 1, a + n, a + n + 1])
    if skirt_depth:
        extra = []
        edges = [list(range(n)), list(range(n - 1, len(vertices), n)),
                 list(range(len(vertices) - 1, len(vertices) - n - 1, -1)),
                 list(range(len(vertices) - n, -1, -n))]
        flat_valid = valid[zz, xx].reshape(-1)
        for edge in edges:
            for a, b in zip(edge, edge[1:]):
                # Restrict skirts to supported edge segments too.
                ar, ac, br, bc = a // n * step, a % n * step, b // n * step, b % n * step
                if not valid[min(ar, br):max(ar, br)+1, min(ac, bc):max(ac, bc)+1].all():
                    continue
                if flat_valid[a] and flat_valid[b]:
                    k = len(vertices) + len(extra)
                    va, vb = vertices[a].copy(), vertices[b].copy()
                    va[1] -= skirt_depth
                    vb[1] -= skirt_depth
                    extra.extend([va, vb])
                    triangles.extend([a, b, k, b, k + 1, k])
        if extra:
            vertices = np.concatenate([vertices, extra]).astype("<f4")
    return vertices, np.asarray(triangles, dtype="<u4")


def write_mesh(path: Path, vertices, indices):
    with path.open("wb") as stream:
        stream.write(struct.pack("<4sIII", b"JZMS", 1, len(vertices), len(indices)))
        stream.write(np.asarray(vertices, dtype="<f4").tobytes())
        stream.write(np.asarray(indices, dtype="<u4").tobytes())


def read_mesh(path: Path):
    data = path.read_bytes()
    if len(data) < 16:
        raise ValueError("Truncated mesh")
    magic, version, nv, ni = struct.unpack_from("<4sIII", data)
    if magic != b"JZMS" or version != 1 or ni % 3 or len(data) != 16 + nv * 32 + ni * 4:
        raise ValueError("Invalid mesh header/length")
    vertices = np.frombuffer(data, "<f4", nv * 8, 16).reshape(-1, 8)
    indices = np.frombuffer(data, "<u4", ni, 16 + nv * 32)
    if not np.isfinite(vertices).all() or (ni and indices.max() >= nv):
        raise ValueError("Invalid mesh geometry")
    return vertices, indices


def landing_mask(valid, slope, spacing, clearance=3, max_slope=15, heights=None, max_height_range=.6):
    supported = valid & np.isfinite(slope) & (slope <= max_slope)
    # Padding treats the outside of the dataset as unsafe, including all-valid grids.
    distance = distance_transform_edt(np.pad(supported, 1))[1:-1, 1:-1] * spacing
    safe = supported & (distance > clearance)
    if heights is not None:
        size = 2 * int(np.ceil(clearance / spacing)) + 1
        # Flat tracked floors cannot follow arbitrary virtual hills. Restrict the
        # landing neighbourhood rather than silently moving the tracked camera.
        high = maximum_filter(np.where(valid, heights, np.inf), size=size, mode="constant", cval=np.inf)
        low = minimum_filter(np.where(valid, heights, -np.inf), size=size, mode="constant", cval=-np.inf)
        safe &= high - low <= max_height_range
    return safe
