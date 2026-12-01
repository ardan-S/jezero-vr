from __future__ import annotations

import json
import math
from pathlib import Path

import numpy as np
from PIL import Image
from rasterio.enums import Resampling
from scipy.ndimage import map_coordinates

from .geospatial import inspect, local_mars_crs, read_nodes, sha256
from .terrain import derivatives, landing_mask, mesh, read_mesh, write_mesh


def save_json(path, value):
    Path(path).write_text(json.dumps(value, indent=2, allow_nan=False) + "\n", encoding="utf-8")


def palette(values, lo, hi, name):
    from matplotlib import colormaps
    t = np.clip((values - lo) / max(hi - lo, 1e-6), 0, 1)
    return (colormaps[name](t)[..., :3] * 255).astype(np.uint8)


def resample_nodes(array, size):
    indices = np.linspace(0, array.shape[0] - 1, size)
    y, x = np.meshgrid(indices, indices, indexing="ij")
    return map_coordinates(array, [y, x], order=1, mode="nearest")


def choose_viewpoints(safe, heights, spacing, xmin, zmin):
    from scipy.ndimage import binary_erosion
    # Runtime interpolation needs all four surrounding nodes, not just one.
    safe = binary_erosion(safe, structure=np.ones((3, 3)), border_value=0)
    candidates = np.argwhere(safe)[::max(1, int(safe.sum()) // 10000)]
    if len(candidates) == 0:
        raise ValueError("No supported landing patch meets the slope/clearance criteria")
    centre = (np.array(safe.shape) - 1) / 2
    chosen = [candidates[np.argmin(np.sum((candidates - centre) ** 2, axis=1))]]
    for _ in range(3):
        distances = np.min([np.sum((candidates - p) ** 2, axis=1) for p in chosen], axis=0)
        if distances.max() < (10 / spacing) ** 2:
            break
        chosen.append(candidates[np.argmax(distances)])
    return [{"name": f"Viewpoint {i + 1}", "x": float(xmin + c * spacing),
             "y": float(heights[r, c]), "z": float(zmin + r * spacing), "yaw": 0.0,
             "description": "Automatically selected safe patch; interpretive route needs human review."}
            for i, (r, c) in enumerate(chosen)]


def export(output, heights, valid, config, imagery=None, provenance=None, fixture=False, colour_substitute=False):
    output = Path(output)
    if output.exists() and any(output.iterdir()):
        raise ValueError(f"Output is not empty: {output}. Use a new directory to avoid stale or mixed assets.")
    output.mkdir(parents=True, exist_ok=True)
    spacing = float(config["spacing_m"])
    tile_m = float(config["tile_size_m"])
    cells = int(round(tile_m / spacing))
    if spacing <= 0 or cells < 2 or abs(cells * spacing - tile_m) > 1e-6:
        raise ValueError("Tile size must be an integer multiple of positive spacing")
    if heights.shape != valid.shape or heights.shape[0] != heights.shape[1] or (heights.shape[0] - 1) % cells:
        raise ValueError("The square node grid must contain whole tiles")
    steps = config["lod_steps"]
    if not steps or steps[0] != 1 or steps != sorted(set(steps)) or any(cells % s for s in steps):
        raise ValueError("LOD steps must start at 1 and divide the tile cell count")
    if not valid.any():
        raise ValueError("No valid terrain")
    normals, slope, slope_valid = derivatives(heights, valid, spacing)
    reference = float(math.floor(float(heights[valid].min())))
    local_heights = np.where(valid, heights - reference, 0).astype(np.float32)
    safe = landing_mask(slope_valid, slope, spacing, config.get("landing_clearance_m", 3),
                        config.get("max_teleport_slope_degrees", 15), heights,
                        config.get("landing_max_height_range_m", .6))
    width = (heights.shape[1] - 1) * spacing
    lo, hi = float(heights[valid].min()), float(heights[valid].max())
    manifest = {
        "schemaVersion": 1, "name": config["name"], "isCalibration": fixture,
        "warning": "CALIBRATION SURFACE — SYNTHETIC TEST DATA, NOT MARS" if fixture else "Data-derived terrain; source registration and visitor route require visual review.",
        "spacing": spacing, "tileSize": tile_m, "width": width,
        "gridSize": heights.shape[0], "originX": -width / 2, "originZ": -width / 2,
        "referenceElevation": reference, "elevationMin": lo, "elevationMax": hi,
        "verticalReference": config.get("vertical_reference", "Calibration metres"),
        "maxTeleportSlope": config.get("max_teleport_slope_degrees", 15),
        "landingClearance": config.get("landing_clearance_m", 3),
        "viewpoints": choose_viewpoints(safe, local_heights, spacing, -width / 2, -width / 2),
        "credits": "Synthetic mathematical calibration surface; no Mars data loaded." if fixture else "Geometry/monochrome: USGS Mars 2020 TRN HiRISE DTM and orthomosaic (Fergason et al. 2020; NASA/JPL/UArizona/USGS). Colour: ESA/NASA/DLR/JPL/USGS/FUB/S.Walter; CC BY-NC-SA 4.0; https://doi.org/10.17169/refubium-45286. Cropped, reprojected and tiled. See bundled source manifest for provenance.",
        "layers": [
            {"id": "colour", "title": "Calibration colour" if fixture else ("Colour pending — HiRISE monochrome shown" if colour_substitute else "Colourised HiRISE–HRSC"),
             "legend": "Synthetic calibration pattern" if fixture else ("The FU Berlin colour mosaic was not available for this export; this slot repeats the HiRISE monochrome image" if colour_substitute else "HiRISE detail with HRSC colour; not direct high-resolution true colour")},
            {"id": "monochrome", "title": "Calibration monochrome" if fixture else "HiRISE monochrome", "legend": "Synthetic calibration pattern" if fixture else "Orthorectified HiRISE imagery"},
            {"id": "elevation", "title": "Elevation", "legend": f"{lo:.1f} to {hi:.1f} m | {config.get('vertical_reference', 'Calibration reference')} | viridis"},
            {"id": "slope", "title": "Slope", "legend": "0 to 45 degrees | magma | values above 45 saturate; invalid derivatives are transparent"}
        ], "tiles": [], "provenance": provenance or {},
        "acceptance": {"sourceRegistrationReviewed": False, "headsetTested": False,
                       "routeReviewed": False, "validFraction": float(valid.mean())}
    }
    np.asarray(local_heights, dtype="<f4").tofile(output / "heights.bytes")
    safe.astype(np.uint8).tofile(output / "landing.bytes")
    valid.astype(np.uint8).tofile(output / "valid.bytes")
    for mode, cmap in [("elevation", "viridis"), ("slope", "magma")]:
        ramp = palette(np.linspace(0, 1, 256)[None, :], 0, 1, cmap)
        Image.fromarray(np.repeat(ramp, 8, axis=0)).save(output / f"{mode}_legend.png")
    tw = int(round(tile_m / float(config["texture_spacing_m"]))) + 1
    if tw > 4097:
        raise ValueError("Texture exceeds the prototype's 4K tile budget")
    import sys
    import time
    started, rows = time.monotonic(), (heights.shape[0] - 1) // cells
    total = rows * ((heights.shape[1] - 1) // cells)
    for r in range(rows):
        for c in range((heights.shape[1] - 1) // cells):
            region = np.s_[r*cells:(r+1)*cells+1, c*cells:(c+1)*cells+1]
            tile_valid = valid[region]
            if not tile_valid.any():
                continue
            key = f"tile_{r:03d}_{c:03d}"
            folder = output / key
            folder.mkdir()
            th, tn = local_heights[region], normals[region]
            for step in steps:
                v, indices = mesh(th, tile_valid, tn, spacing, step,
                                  config.get("skirt_depth_m", 24), tw)
                write_mesh(folder / f"lod_{step}.jmesh", v, indices)
            v, indices = mesh(th, tile_valid, tn, spacing, 1, 0, tw)
            write_mesh(folder / "collision.jmesh", v, indices)
            alpha = (resample_nodes(tile_valid.astype(float), tw) > .999).astype(np.uint8) * 255
            absolute_h = resample_nodes(np.where(tile_valid, heights[region], lo), tw)
            sl = resample_nodes(slope[region], tw)
            images = {"elevation": palette(absolute_h, lo, hi, "viridis"), "slope": palette(sl, 0, 45, "magma")}
            if fixture:
                z, x = np.meshgrid(np.linspace(r*tile_m, (r+1)*tile_m, tw),
                                   np.linspace(c*tile_m, (c+1)*tile_m, tw), indexing="ij")
                checker = ((np.floor(x / 10) + np.floor(z / 10)) % 2)
                images["colour"] = np.stack([70 + checker*75, 105 + checker*75, 125 + checker*75], axis=-1).astype(np.uint8)
                images["monochrome"] = np.repeat((65 + checker[..., None]*135).astype(np.uint8), 3, axis=-1)
            else:
                bounds = (-width/2+c*tile_m, -width/2+r*tile_m, -width/2+(c+1)*tile_m, -width/2+(r+1)*tile_m)
                for mode, path in imagery.items():
                    bands = (1, 2, 3) if mode == "colour" and not colour_substitute else (1,)
                    # Area-average when the texture is coarser than the source pixels, avoiding aliasing.
                    data, image_valid = read_nodes(path, config["local_crs"], bounds, config["texture_spacing_m"], bands, Resampling.average)
                    if len(bands) == 1:
                        data = np.repeat(data, 3, axis=0)
                    images[mode] = np.moveaxis(np.clip(np.nan_to_num(data), 0, 255).astype(np.uint8), 0, -1)
                    if not image_valid.all():
                        alpha = np.minimum(alpha, image_valid.astype(np.uint8)*255)
            for mode, rgb in images.items():
                mode_alpha = alpha
                if mode == "slope":
                    mode_alpha = np.minimum(alpha, (resample_nodes(slope_valid[region].astype(float), tw) > .999).astype(np.uint8)*255)
                Image.fromarray(np.flipud(np.dstack([rgb, mode_alpha]))).save(folder / f"{mode}.png")
            manifest["tiles"].append({"id": key, "x": -width/2+c*tile_m, "z": -width/2+r*tile_m, "lodSteps": steps})
            if not fixture:
                done = r * (total // rows) + c + 1
                elapsed = time.monotonic() - started
                print(f"[export] {key} {done}/{total} · {elapsed/60:.1f} min elapsed · ~{elapsed/done*(total-done)/60:.0f} min left",
                      file=sys.stderr, flush=True)
    save_json(output / "manifest.json", manifest)
    save_json(output / "checksums.json", {p.relative_to(output).as_posix(): sha256(p) for p in sorted(output.rglob("*")) if p.is_file()})
    return manifest


def calibration(output):
    config = {"name": "Jezero VR — scale and interaction laboratory", "spacing_m": 1,
              "tile_size_m": 64, "texture_spacing_m": 1, "lod_steps": [1, 2, 4, 8, 16],
              "skirt_depth_m": 12, "vertical_reference": "Calibration zero (synthetic metres)",
              "landing_clearance_m": 3, "max_teleport_slope_degrees": 15}
    z, x = np.meshgrid(np.arange(257), np.arange(257), indexing="ij")
    # A mild analytic ramp with smooth relief, for scale/control regression only.
    h = (.035*x + 2*np.sin(x/35)*np.sin(z/45)).astype(np.float32)
    valid = np.ones_like(h, dtype=bool)
    valid[180:196, 180:196] = False  # Exercise holes and coarse-LOD coverage.
    return export(output, h, valid, config, fixture=True)


def prepare(root, config_path, output, allow_missing_colour=False):
    """Export a verified crop. With allow_missing_colour, an absent colour mosaic is
    replaced by the monochrome image in the colour slot, explicitly labelled as such."""
    import rasterio
    root = Path(root)
    config = json.loads(Path(config_path).read_text(encoding="utf-8"))
    sources = json.loads((root / "data/sources.json").read_text(encoding="utf-8"))["sources"]
    paths = {s["id"]: root / "data/raw" / s["filename"] for s in sources}
    colour_substitute = allow_missing_colour and not paths["fub_hirise_hrsc_colour"].is_file()
    if colour_substitute:
        del paths["fub_hirise_hrsc_colour"]
        sources = [s for s in sources if s["id"] != "fub_hirise_hrsc_colour"]
    missing = [str(p) for p in paths.values() if not p.is_file()]
    if missing:
        raise ValueError("Missing source rasters:\n" + "\n".join(missing))
    if not config.get("metadata_verified") or config.get("latitude_convention") not in ("planetocentric", "planetographic") or not config.get("vertical_reference") or config.get("vertical_units") != "metres":
        raise ValueError("Inspect sources first; record latitude_convention, vertical_reference, vertical_units='metres' and metadata_verified in the site config")
    metadata = {key: inspect(path) for key, path in paths.items()}
    with rasterio.open(paths["usgs_hirise_dem"]) as dem:
        latitude = config["centre_latitude"]
        from pyproj import CRS
        ellipsoid = CRS(dem.crs).ellipsoid
        if config["latitude_convention"] == "planetocentric":
            latitude = math.degrees(math.atan((ellipsoid.semi_major_metre/ellipsoid.semi_minor_metre)**2 * math.tan(math.radians(latitude))))
        local = local_mars_crs(dem.crs, latitude, config["centre_longitude"])
        if dem.scales != (1.0,) or dem.offsets != (0.0,):
            raise ValueError("DEM scale/offset require explicit review; expected physical metre values")
    for key, path in paths.items():
        with rasterio.open(path) as raster:
            local_mars_crs(raster.crs, latitude, config["centre_longitude"])
            if key != "usgs_hirise_dem" and any(dtype != "uint8" for dtype in raster.dtypes):
                raise ValueError(f"{key}: define a documented global radiometric stretch for non-byte imagery before export")
    config["local_crs"] = local.to_wkt()
    width = config["width_m"]
    if width <= 0 or width % config["tile_size_m"]:
        raise ValueError("Crop width must be a positive whole number of tiles")
    bounds = (-width/2, -width/2, width/2, width/2)
    h, valid = read_nodes(paths["usgs_hirise_dem"], local, bounds, config["spacing_m"])
    for key in [k for k in ["usgs_hirise_monochrome", "fub_hirise_hrsc_colour"] if k in paths]:
        _, mask = read_nodes(paths[key], local, bounds, config["spacing_m"], (1,2,3) if "colour" in key else (1,))
        valid &= mask
    qa = root / "data/qa"
    qa.mkdir(parents=True, exist_ok=True)
    make_qa(h[0], valid, config["spacing_m"], qa / "candidate_coverage.png")
    if valid.mean() < config.get("min_valid_fraction", .98):
        raise ValueError(f"Only {valid.mean():.1%} valid core overlap. Inspect data/qa/candidate_coverage.png and revise the crop; no unsupported terrain was exported.")
    from importlib.metadata import version
    provenance = {"config": config, "sources": sources, "metadata": metadata,
                  "software": {name: version(name) for name in ["numpy", "rasterio", "pyproj", "Pillow", "scipy", "matplotlib"]},
                  "sha256": {key: sha256(path) for key, path in paths.items()},
                  "coordinateMapping": "Unity X=east, Y=elevation minus referenceElevation, Z=north; no scale exaggeration",
                  "colourSubstitutedByMonochrome": colour_substitute}
    colour = paths["usgs_hirise_monochrome"] if colour_substitute else paths["fub_hirise_hrsc_colour"]
    return export(output, h[0], valid, config,
                  {"colour": colour, "monochrome": paths["usgs_hirise_monochrome"]}, provenance,
                  colour_substitute=colour_substitute)


def make_qa(heights, valid, spacing, output):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    normals, slope, slope_valid = derivatives(heights, valid, spacing)
    light = np.array([.4, .8, .45])
    light /= np.linalg.norm(light)
    shade = np.maximum(0, normals @ light)
    fig, axes = plt.subplots(1, 4, figsize=(18, 5), constrained_layout=True)
    for ax, image, title in zip(axes, [np.where(valid, heights, np.nan), np.where(slope_valid, slope, np.nan), np.where(slope_valid, shade, np.nan), valid],
                                ["Source elevation (m)", "Slope (degrees)", "Hillshade (QA lighting)", "Valid core-data intersection"]):
        view = ax.imshow(image, origin="lower")
        ax.set_title(title)
        ax.set_xlabel("sample column")
        fig.colorbar(view, ax=ax, shrink=.6)
    fig.savefig(output, dpi=120)
    plt.close(fig)


def validate(folder):
    folder = Path(folder)
    manifest = json.loads((folder / "manifest.json").read_text(encoding="utf-8"))
    if manifest["schemaVersion"] != 1:
        raise ValueError("Unsupported manifest schema")
    checksums = json.loads((folder / "checksums.json").read_text(encoding="utf-8"))
    for relative, expected in checksums.items():
        path = (folder / relative).resolve()
        if not path.is_relative_to(folder.resolve()) or sha256(path) != expected:
            raise ValueError(f"Checksum/path validation failed: {relative}")
    expected_nodes = manifest["gridSize"] ** 2
    for name, size in [("heights.bytes", 4), ("valid.bytes", 1), ("landing.bytes", 1)]:
        if (folder / name).stat().st_size != expected_nodes * size:
            raise ValueError(f"Invalid grid byte length: {name}")
    count = 0
    for path in folder.rglob("*.jmesh"):
        read_mesh(path)
        count += 1
    for point in manifest["viewpoints"]:
        c = round((point["x"] - manifest["originX"]) / manifest["spacing"])
        r = round((point["z"] - manifest["originZ"]) / manifest["spacing"])
        safe = np.fromfile(folder / "landing.bytes", np.uint8).reshape(manifest["gridSize"], -1)
        if not safe[r, c]:
            raise ValueError("Unsafe curated viewpoint")
    return {"tiles": len(manifest["tiles"]), "meshes": count, "calibration": manifest["isCalibration"], "checksums": len(checksums)}
