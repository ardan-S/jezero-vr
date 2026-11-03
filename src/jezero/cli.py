from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

from . import pipeline


def main(argv=None):
    parser = argparse.ArgumentParser(description="Jezero VR offline asset pipeline")
    commands = parser.add_subparsers(dest="command", required=True)
    download = commands.add_parser("download", help="Download/resume source GeoTIFFs into ignored data/raw")
    download.add_argument("--root", type=Path, default=Path("."))
    download.add_argument("--source", action="append", help="Limit acquisition to a source ID; repeatable")
    fixture = commands.add_parser("calibration", help="Export labelled synthetic scale/control test assets")
    fixture.add_argument("--output", type=Path, default=Path("data/generated/calibration"))
    inspect = commands.add_parser("inspect", help="Inspect local raster metadata without reading entire rasters")
    inspect.add_argument("rasters", type=Path, nargs="+")
    inspect.add_argument("--output", type=Path, default=Path("data/qa/metadata.json"))
    prepare = commands.add_parser("prepare", help="Export a verified real Mars crop")
    prepare.add_argument("--root", type=Path, default=Path("."))
    prepare.add_argument("--config", type=Path, default=Path("config/site.json"))
    prepare.add_argument("--output", type=Path, default=Path("data/generated/jezero"))
    prepare.add_argument("--allow-missing-colour", action="store_true",
                         help="If the colour mosaic is absent, show labelled HiRISE monochrome in the colour slot")
    validate = commands.add_parser("validate", help="Check manifest, hashes, mesh format and viewpoints")
    validate.add_argument("folder", type=Path)
    args = parser.parse_args(argv)
    try:
        if args.command == "download":
            from .acquire import acquire
            result = acquire(args.root, args.source)
        elif args.command == "calibration":
            pipeline.calibration(args.output)
            result = pipeline.validate(args.output)
        elif args.command == "inspect":
            from .geospatial import inspect
            result = [inspect(path) for path in args.rasters]
            args.output.parent.mkdir(parents=True, exist_ok=True)
            pipeline.save_json(args.output, result)
        elif args.command == "prepare":
            pipeline.prepare(args.root, args.config, args.output, args.allow_missing_colour)
            result = pipeline.validate(args.output)
        else:
            result = pipeline.validate(args.folder)
        print(json.dumps(result, indent=2))
        return 0
    except (OSError, ValueError) as exc:
        print(f"jezero: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
