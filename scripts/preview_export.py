"""Produce a QA view of exported layers, not a Unity screenshot."""
import argparse
import json
import textwrap
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np
from PIL import Image

parser = argparse.ArgumentParser()
parser.add_argument("folder", type=Path)
parser.add_argument("--output", type=Path, default=Path("data/qa/calibration-preview.png"))
args = parser.parse_args()
manifest = json.loads((args.folder / "manifest.json").read_text(encoding="utf-8"))
columns = round(manifest["width"] / manifest["tileSize"])
fig, axes = plt.subplots(2, 2, figsize=(11, 10), constrained_layout=True)
for ax, layer in zip(axes.flat, manifest["layers"]):
    first = Image.open(args.folder / manifest["tiles"][0]["id"] / (layer["id"] + ".png"))
    size = first.width - 1
    image = Image.new("RGBA", (columns * size, columns * size))
    for tile in manifest["tiles"]:
        r = round((tile["z"] - manifest["originZ"]) / manifest["tileSize"])
        c = round((tile["x"] - manifest["originX"]) / manifest["tileSize"])
        texture = Image.open(args.folder / tile["id"] / (layer["id"] + ".png"))
        image.paste(texture.crop((0, 1, size, size+1)), (c*size, (columns-r-1)*size))
    ax.set_facecolor("#182935")
    ax.imshow(image, extent=[-manifest["width"]/2, manifest["width"]/2]*2)
    ax.set_title(layer["title"])
    ax.set_xlabel("East (m)")
    ax.set_ylabel("North (m)")
    ax.text(.02, .02, textwrap.fill(layer["legend"], width=58), transform=ax.transAxes, fontsize=8,
            color="white", bbox={"facecolor": "#182935", "alpha": .9, "pad": 4})
fig.suptitle(("CALIBRATION — SYNTHETIC TEST DATA, NOT MARS" if manifest["isCalibration"] else manifest["name"]) +
             "\nExported texture QA · identical coordinates · not a Unity screenshot", fontsize=15)
args.output.parent.mkdir(parents=True, exist_ok=True)
fig.savefig(args.output, dpi=130)
plt.close(fig)
print(args.output)
