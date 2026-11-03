"""Mars-specific transforms, node-aligned raster reads, and bounded inspection."""
from __future__ import annotations

import hashlib
from pathlib import Path

import numpy as np
import rasterio
from affine import Affine
from pyproj import CRS, Transformer
from rasterio.enums import Resampling


def sha256(path: Path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(8 * 1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def local_mars_crs(source_crs, latitude, longitude):
    source = CRS(source_crs)
    a, b = source.ellipsoid.semi_major_metre, source.ellipsoid.semi_minor_metre
    if not 3_300_000 < a < 3_500_000 or not 3_300_000 < b < 3_500_000:
        raise ValueError("Expected a Mars CRS; refusing an Earth or unknown reference body")
    return CRS.from_proj4(f"+proj=aeqd +lat_0={latitude} +lon_0={longitude} +a={a} +b={b} +units=m +no_defs")


def read_nodes(path, destination_crs, bounds, spacing, bands=(1,), resampling=Resampling.bilinear):
    xmin, ymin, xmax, ymax = bounds
    nx, ny = int(round((xmax - xmin) / spacing)) + 1, int(round((ymax - ymin) / spacing)) + 1
    transform = Affine(spacing, 0, xmin - spacing / 2, 0, -spacing, ymax + spacing / 2)
    with rasterio.open(path) as dataset:
        if dataset.crs is None:
            raise ValueError(f"Missing CRS: {path}")
        # A VRT reads bounded source windows and honours internal/alpha masks as
        # well as explicit NoData during interpolation, without loading full mosaics.
        from rasterio.vrt import WarpedVRT
        with WarpedVRT(dataset, crs=destination_crs, transform=transform,
                       width=nx, height=ny, resampling=resampling,
                       nodata=np.nan, dtype="float32") as vrt:
            data = vrt.read(indexes=list(bands), masked=True, out_dtype="float32")
            out = data.filled(np.nan)
            valid = ~np.ma.getmaskarray(data).any(axis=0) & np.isfinite(out).all(axis=0)
        return out[:, ::-1].copy(), valid[::-1].copy()


def inspect(path: Path):
    with rasterio.open(path) as src:
        shape = (min(768, src.height), min(768, src.width))
        preview = src.read(1, out_shape=shape, masked=True)
        valid = ~np.ma.getmaskarray(preview) & np.isfinite(preview.astype(float).filled(np.nan))
        result = {
            "file": str(path), "bytes": path.stat().st_size,
            "crs_wkt": src.crs.to_wkt() if src.crs else None,
            "shape": [src.height, src.width], "bands": src.count,
            "dtypes": list(src.dtypes), "nodata": [str(v) for v in src.nodatavals],
            "bounds": list(src.bounds), "pixel_spacing": list(src.res),
            "affine": list(src.transform)[:6], "units": list(src.units),
            "scales": list(src.scales), "offsets": list(src.offsets),
            "tags": src.tags(), "preview_valid_fraction": float(valid.mean()),
            "warning": "Preview statistics are sampled; pixel-level AOI intersection is required. Vertical datum is not inferred from a filename."
        }
        if src.crs:
            crs = CRS(src.crs)
            result["ellipsoid"] = {"a_m": crs.ellipsoid.semi_major_metre, "b_m": crs.ellipsoid.semi_minor_metre}
            transform = Transformer.from_crs(crs, crs.geodetic_crs, always_xy=True)
            result["geographic_corners"] = [list(transform.transform(x, y)) for x, y in
                [(src.bounds.left, src.bounds.bottom), (src.bounds.right, src.bounds.top)]]
        return result
