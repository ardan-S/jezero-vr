import json
import shutil
from pathlib import Path

import numpy as np
import pytest

from jezero.cli import main
from jezero.pipeline import calibration, validate


@pytest.fixture(scope="module")
def exported(tmp_path_factory):
    output = tmp_path_factory.mktemp("calibration")
    calibration(output)
    return output


def test_export_is_labelled_and_contains_all_modes(exported):
    result = validate(exported)
    manifest = json.loads((exported / "manifest.json").read_text())
    assert result["calibration"] is True
    assert result["tiles"] == 16
    assert result["meshes"] == 96
    assert "NOT MARS" in manifest["warning"]
    assert [x["id"] for x in manifest["layers"]] == ["colour", "monochrome", "elevation", "slope"]
    assert manifest["acceptance"]["headsetTested"] is False
    assert manifest["width"] == 256


def test_viewpoints_have_interpolatable_safe_footprints(exported):
    manifest = json.loads((exported / "manifest.json").read_text())
    n = manifest["gridSize"]
    safe = np.fromfile(exported / "landing.bytes", np.uint8).reshape(n, n)
    for point in manifest["viewpoints"]:
        c = int((point["x"] - manifest["originX"]) / manifest["spacing"])
        r = int((point["z"] - manifest["originZ"]) / manifest["spacing"])
        assert safe[r:r+2, c:c+2].all()


def test_palette_legend_is_exported(exported):
    from PIL import Image
    assert Image.open(exported / "elevation_legend.png").size == (256, 8)
    assert Image.open(exported / "slope_legend.png").size == (256, 8)


def test_checksum_paths_are_portable_and_include_nested_meshes(exported):
    checksums = json.loads((exported / "checksums.json").read_text(encoding="utf-8"))
    assert len(checksums) == 166
    assert "tile_000_000/lod_1.jmesh" in checksums
    assert "tile_000_000/collision.jmesh" in checksums
    assert all("\\" not in path for path in checksums)


def test_checksum_detects_modified_export(exported, tmp_path):
    import shutil
    target = tmp_path / "corrupt"
    shutil.copytree(exported, target)
    (target / "landing.bytes").write_bytes(b"broken")
    with pytest.raises(ValueError, match="Checksum"):
        validate(target)


def test_existing_export_cannot_be_accidentally_mixed(exported):
    with pytest.raises(ValueError, match="not empty"):
        calibration(exported)


def test_prepare_missing_data_exits_with_actionable_message(tmp_path, capsys):
    # Use an empty root so the test is independent of rasters in the checkout's data/raw.
    repo = Path(__file__).resolve().parents[1]
    (tmp_path / "data").mkdir()
    shutil.copy(repo / "data/sources.json", tmp_path / "data/sources.json")
    assert main(["prepare", "--root", str(tmp_path), "--config", str(repo / "config/site.json"),
                 "--output", str(tmp_path / "not-built")]) == 1
    assert "Missing source rasters" in capsys.readouterr().err
    assert not (tmp_path / "not-built").exists()
