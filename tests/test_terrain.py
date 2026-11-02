import struct

import numpy as np
import pytest

from jezero.terrain import derivatives, landing_mask, mesh, read_mesh, write_mesh


def plane(n=17):
    z, x = np.meshgrid(np.arange(n), np.arange(n), indexing="ij")
    return (2 + .1*x + .2*z).astype(np.float32), np.ones((n, n), bool)


def test_slope_is_physical_and_independent_of_render_lod():
    h, valid = plane()
    normals, slope, supported = derivatives(h, valid, 1)
    assert np.allclose(slope[supported], np.degrees(np.arctan(np.hypot(.1, .2))), atol=1e-4)
    assert np.allclose(np.linalg.norm(normals, axis=-1), 1)
    assert not supported[0].any()


@pytest.mark.parametrize("step", [1, 2, 4, 8])
def test_no_lod_triangle_bridges_a_hole(step):
    h, valid = plane()
    valid[7, 7] = False
    normals, _, _ = derivatives(h, valid, 1)
    vertices, triangles = mesh(h, valid, normals, 1, step)
    for triangle in triangles.reshape(-1, 3):
        xyz = vertices[triangle, :3]
        x0, z0 = xyz[:, [0, 2]].min(axis=0).astype(int)
        x1, z1 = xyz[:, [0, 2]].max(axis=0).astype(int)
        assert valid[z0:z1+1, x0:x1+1].all()


def test_mesh_faces_up_and_keeps_one_metre_scale():
    h, valid = plane()
    normals, _, _ = derivatives(h, valid, 1)
    vertices, triangles = mesh(h, valid, normals, 1)
    points = vertices[triangles.reshape(-1, 3), :3]
    assert np.all(np.cross(points[:, 1] - points[:, 0], points[:, 2] - points[:, 0])[:, 1] > 0)
    assert vertices[16, 0] == 16
    assert vertices[-1, 2] == 16
    assert np.isclose(vertices[-1, 1], h[-1, -1])


def test_adjacent_tiles_share_positions_and_normals():
    h, valid = plane(33)
    normals, _, _ = derivatives(h, valid, 1)
    left, _ = mesh(h[:, :17], valid[:, :17], normals[:, :17], 1)
    right, _ = mesh(h[:, 16:], valid[:, 16:], normals[:, 16:], 1)
    a = left.reshape(33, 17, 8)[:, -1]
    b = right.reshape(33, 17, 8)[:, 0].copy()
    b[:, 0] += 16
    assert np.array_equal(a[:, :6], b[:, :6])


def test_skirts_are_separate_from_collision():
    h, valid = plane()
    normals, _, _ = derivatives(h, valid, 1)
    collision, _ = mesh(h, valid, normals, 1)
    visual, _ = mesh(h, valid, normals, 1, skirt_depth=24)
    assert len(visual) > len(collision)
    assert np.array_equal(visual[:len(collision)], collision)
    assert visual[:, 1].min() < collision[:, 1].min() - 20


def test_landing_excludes_edges_holes_and_steep_slopes():
    h, valid = plane(33)
    slope = np.zeros_like(h)
    valid[16, 16] = False
    slope[10, 10] = 30
    safe = landing_mask(valid, slope, 1, clearance=3, max_slope=15)
    assert not safe[:3].any()
    assert not safe[16, 18]
    assert not safe[10, 12]
    assert safe[6, 24]


def test_binary_round_trip_and_corruption(tmp_path):
    h, valid = plane()
    normals, _, _ = derivatives(h, valid, 1)
    vertices, triangles = mesh(h, valid, normals, 1)
    path = tmp_path / "tile.jmesh"
    write_mesh(path, vertices, triangles)
    actual_v, actual_i = read_mesh(path)
    assert np.array_equal(vertices, actual_v)
    assert np.array_equal(triangles, actual_i)
    path.write_bytes(path.read_bytes()[:-1])
    with pytest.raises(ValueError, match="length"):
        read_mesh(path)


def test_room_scale_landings_require_a_stable_height_neighbourhood():
    z, x = np.meshgrid(np.arange(33), np.arange(33), indexing="ij")
    valid = np.ones((33, 33), bool)
    gentle = landing_mask(valid, np.zeros((33, 33)), 1, heights=.03*x)
    tilted = landing_mask(valid, np.ones((33, 33))*12, 1, heights=.2*x)
    assert gentle[16, 16]
    assert not tilted[16, 16]


def test_invalid_vertex_is_rejected():
    h, valid = plane()
    h[1, 1] = np.nan
    with pytest.raises(ValueError, match="non-finite"):
        mesh(h, valid, np.ones((*h.shape, 3)), 1)
