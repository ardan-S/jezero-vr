"""Build the web viewer's data from a Jezero terrain export.

    python scripts/web/build_web_data.py unity/Assets/Jezero/Import/jezero web/data

Writes a downsampled height grid (uint16), one mosaic per view at two sizes
(4K for desktops, 2K for phones), the legends, and the place/route markers.
The output is derived from the source imagery and keeps its licence terms; it is
gitignored and published only to the gh-pages branch.
"""
import json
import shutil
import sys
from pathlib import Path

import numpy as np
from PIL import Image

STEP = 8           # height-grid decimation: 2 m posts -> 16 m (705 x 705 vertices)
TILE_PX = {"4k": 186, "2k": 93}  # pixels per 512 m tile in each mosaic size

# Site positions (metres east, north of the site centre), identical to
# unity/Assets/Jezero/Runtime/ExplorerSession.cs. Sources are listed there.
LANDING = {"name": "Perseverance landing site", "detail": "18 February 2021", "east": 61.9, "north": -1203.3}
PLACES = [
    {"name": "Séítah formation", "detail": "Intrusive igneous rocks", "east": -404.9, "north": -1867.1},
    {"name": "Máaz formation", "detail": "Basaltic lava flows", "east": 755.1, "north": -249.5},
    {"name": "Hogwallow Flats", "detail": "Fine-grained lake sediments", "east": -2459.9, "north": -373.7},
    {"name": "Jezero western fan", "detail": "River delta built into the ancient lake", "east": -3636.6, "north": 2964.4},
    {"name": "Belva crater", "detail": "0.9 km impact crater in the fan", "east": -3918.4, "north": 889.9},
]


def read_route(path):
    segments, points = [], []
    for line in (path.read_text(encoding="utf-8") + "\n").splitlines():
        line = line.strip()
        if line.startswith("#"):
            continue
        if not line:
            if len(points) > 1:
                segments.append(points)
            points = []
            continue
        east, north = (float(v) for v in line.split(","))
        points.append([round(east, 1), round(north, 1)])
    if len(points) > 1:
        segments.append(points)
    return segments


def mosaic(export, manifest, layer, tile_px):
    n = int(round(manifest["width"] / manifest["tileSize"]))
    grey = layer == "monochrome"
    out = Image.new("L" if grey else "RGB", (n * tile_px, n * tile_px))
    for row in range(n):          # row 0 is the southern edge
        for col in range(n):      # col 0 is the western edge
            with Image.open(export / f"tile_{row:03d}_{col:03d}" / f"{layer}.png") as tile:
                tile = tile.convert("L" if grey else "RGB")
                # Tiles share their edge nodes: drop the north row and east column.
                size = tile.width - 1
                tile = tile.crop((0, 1, size, size + 1))
                tile = tile.resize((tile_px, tile_px), Image.Resampling.LANCZOS)
            out.paste(tile, (col * tile_px, (n - 1 - row) * tile_px))  # north at the top
    return out


def main(export, output):
    export, output = Path(export), Path(output)
    manifest = json.loads((export / "manifest.json").read_text(encoding="utf-8"))
    if manifest.get("isCalibration"):
        sys.exit("Refusing to publish synthetic calibration data as Mars.")
    output.mkdir(parents=True, exist_ok=True)

    size = manifest["gridSize"]
    heights = np.fromfile(export / "heights.bytes", dtype="<f4").reshape(size, size)
    valid = np.fromfile(export / "valid.bytes", dtype=np.uint8).reshape(size, size)
    heights, valid = heights[::STEP, ::STEP], valid[::STEP, ::STEP]
    if not valid.all():
        heights = np.where(valid > 0, heights, np.nan)
    lo, hi = float(np.nanmin(heights)), float(np.nanmax(heights))
    quantised = np.round((heights - lo) / (hi - lo) * 65534).astype("<u2")
    quantised[~(valid > 0)] = 65535  # NoData
    quantised.tofile(output / "heights.bin")

    sizes = {}
    for layer in (layer["id"] for layer in manifest["layers"]):
        for name, tile_px in TILE_PX.items():
            image = mosaic(export, manifest, layer, tile_px)
            image.save(output / f"{layer}_{name}.jpg", quality=85 if layer in ("colour", "monochrome") else 90, optimize=True)
            sizes[name] = image.width
        print(f"{layer}: done")
    for legend in ("elevation_legend.png", "slope_legend.png"):
        shutil.copy(export / legend, output / legend)

    reference = manifest["referenceElevation"]
    site = {
        "name": "Western Jezero Crater, Mars",
        "width": manifest["width"],
        "grid": {"size": int(heights.shape[0]), "spacing": manifest["spacing"] * STEP,
                 "min": lo, "max": hi, "southRowFirst": True, "noData": 65535},
        "elevation": {"min": lo + reference, "max": hi + reference},
        "textureSizes": sizes,
        "layers": [{"id": l["id"], "title": l["title"], "legend": l["legend"]} for l in manifest["layers"]],
        "credits": manifest["credits"],
        "landing": LANDING,
        "places": PLACES,
        "route": read_route(Path(__file__).resolve().parents[2] / "unity/Assets/Jezero/Resources/RoverTraverse.txt"),
    }
    (output / "site.json").write_text(json.dumps(site, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
    total = sum(p.stat().st_size for p in output.iterdir())
    print(f"Wrote {output} ({total / 1e6:.1f} MB)")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2])
