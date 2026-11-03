import json

import numpy as np
import pytest
import rasterio
from affine import Affine
from pyproj import CRS

from jezero.pipeline import prepare, validate


def sources(tmp_path, mask_hole=False):
    root = tmp_path / "project"
    (root / "data/raw").mkdir(parents=True)
    crs = CRS.from_proj4("+proj=aeqd +lat_0=18.456 +lon_0=77.407 +R=3396190 +units=m")
    source_list = []
    for key, bands, dtype in [("usgs_hirise_dem", 1, "float32"), ("usgs_hirise_monochrome", 1, "uint8"), ("fub_hirise_hrsc_colour", 3, "uint8")]:
        filename = key + ".tif"
        source_list.append({"id": key, "filename": filename})
        z, x = np.meshgrid(np.arange(33), np.arange(33), indexing="ij")
        values = (100 + .03*x) if dtype == "float32" else (100 + x)
        with rasterio.open(root / "data/raw" / filename, "w", driver="GTiff", count=bands,
                           width=33, height=33, dtype=dtype, crs=crs,
                           transform=Affine(1, 0, -16.5, 0, -1, 16.5)) as dst:
            for band in range(1, bands+1):
                dst.write(values.astype(dtype), band)
            if mask_hole and key == "fub_hirise_hrsc_colour":
                mask = np.full((33, 33), 255, np.uint8)
                mask[10:23, 10:23] = 0
                dst.write_mask(mask)
    (root / "data/sources.json").write_text(json.dumps({"sources": source_list}))
    config = {"name": "TEST RASTERS ONLY — Jezero α", "centre_latitude": 18.456, "centre_longitude": 77.407,
              "width_m": 32, "spacing_m": 1, "tile_size_m": 16, "texture_spacing_m": 1,
              "lod_steps": [1, 2, 4, 8, 16], "metadata_verified": True,
              "vertical_reference": "Synthetic test datum", "vertical_units": "metres", "latitude_convention": "planetocentric"}
    config_path = root / "site.json"
    config_path.write_text(json.dumps(config, ensure_ascii=False), encoding="utf-8")
    return root, config_path


def test_full_raster_to_export_path(tmp_path):
    root, config = sources(tmp_path)
    output = root / "export"
    manifest = prepare(root, config, output)
    assert validate(output)["tiles"] == 4
    assert manifest["referenceElevation"] == 100
    assert manifest["name"] == "TEST RASTERS ONLY — Jezero α"
    assert manifest["acceptance"]["sourceRegistrationReviewed"] is False
    assert manifest["provenance"]["software"]["rasterio"]
    h = np.fromfile(output / "heights.bytes", "<f4").reshape(33, 33)
    assert np.allclose(h[:, -1], .96, atol=1e-4)
    assert (root / "data/qa/candidate_coverage.png").exists()


def test_insufficient_core_overlap_blocks_export_but_leaves_qa(tmp_path):
    root, config = sources(tmp_path, mask_hole=True)
    with pytest.raises(ValueError, match="valid core overlap"):
        prepare(root, config, root / "unsupported")
    assert not (root / "unsupported").exists()
    assert (root / "data/qa/candidate_coverage.png").exists()


def test_unverified_metadata_blocks_export(tmp_path):
    root, config = sources(tmp_path)
    values = json.loads(config.read_text(encoding="utf-8"))
    values["metadata_verified"] = False
    config.write_text(json.dumps(values))
    with pytest.raises(ValueError, match="Inspect sources first"):
        prepare(root, config, root / "unsupported")


def test_missing_colour_is_refused_unless_explicitly_substituted(tmp_path):
    root, config = sources(tmp_path)
    (root / "data/raw/fub_hirise_hrsc_colour.tif").unlink()
    with pytest.raises(ValueError, match="Missing source rasters"):
        prepare(root, config, root / "refused")
    manifest = prepare(root, config, root / "export", allow_missing_colour=True)
    colour = manifest["layers"][0]
    assert colour["id"] == "colour" and "monochrome shown" in colour["title"]
    assert manifest["provenance"]["colourSubstitutedByMonochrome"] is True
    assert "fub_hirise_hrsc_colour" not in manifest["provenance"]["sha256"]
    assert validate(root / "export")["tiles"] == 4
