import numpy as np
import pytest
import rasterio
from affine import Affine
from pyproj import CRS, Transformer

from jezero.geospatial import inspect, local_mars_crs, read_nodes


MARS = CRS.from_proj4("+proj=eqc +lat_ts=0 +R=3396190 +units=m +no_defs")


def test_local_frame_preserves_geodesic_distance():
    local = local_mars_crs(MARS, 18.456, 77.407)
    forward = Transformer.from_crs(local.geodetic_crs, local, always_xy=True)
    geod = local.get_geod()
    lon, lat, _ = geod.fwd(77.407, 18.456, 90, 1000)
    x, y = forward.transform(lon, lat)
    assert abs(np.hypot(x, y) - 1000) < .001
    # Equatorial equirectangular source x is not true east-west scale at Jezero.
    source = Transformer.from_crs(MARS.geodetic_crs, MARS, always_xy=True)
    x0, _ = source.transform(77.407, 18.456)
    x1, _ = source.transform(lon, lat)
    assert 1.05 < (x1 - x0) / 1000 < 1.06


def test_earth_reference_is_rejected():
    with pytest.raises(ValueError, match="Mars CRS"):
        local_mars_crs(CRS.from_epsg(3857), 18.456, 77.407)


def raster(path, dtype="float32", internal_mask=False):
    values = np.arange(25, dtype=dtype).reshape(5, 5)
    with rasterio.open(path, "w", driver="GTiff", width=5, height=5, count=1,
                       dtype=dtype, crs=MARS, transform=Affine(1, 0, -.5, 0, -1, 4.5)) as dst:
        dst.write(values, 1)
        if internal_mask:
            mask = np.full((5, 5), 255, np.uint8)
            mask[2, 2] = 0
            dst.write_mask(mask)
    return values


def test_raster_orientation_pixel_centres_and_internal_mask(tmp_path):
    path = tmp_path / "nodes.tif"
    expected = raster(path, internal_mask=True)
    data, valid = read_nodes(path, MARS, (0, 0, 4, 4), 1)
    assert data.shape == (1, 5, 5)
    assert np.array_equal(data[0][valid], expected[::-1][valid])
    assert not valid[2, 2]
    assert valid.sum() == 24


def test_inspect_byte_raster_with_mask(tmp_path):
    path = tmp_path / "image.tif"
    raster(path, "uint8", internal_mask=True)
    result = inspect(path)
    assert result["preview_valid_fraction"] == 24/25
    assert result["ellipsoid"]["a_m"] == 3396190
    assert result["scales"] == [1.0]
