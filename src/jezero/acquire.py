"""Resumable acquisition with TIFF/header/range checks and publisher checksum."""
from __future__ import annotations

import hashlib
import json
from pathlib import Path
from urllib.request import Request, urlopen


def verify(path, expected_md5=None):
    with Path(path).open("rb") as stream:
        magic = stream.read(4)
        if magic not in (b"II*\x00", b"MM\x00*", b"II+\x00", b"MM\x00+"):
            raise ValueError(f"Not a TIFF/BigTIFF: {path}; possible server challenge or HTML response")
        if expected_md5:
            digest = hashlib.md5(usedforsecurity=False)
            stream.seek(0)
            for chunk in iter(lambda: stream.read(8 * 1024 * 1024), b""):
                digest.update(chunk)
            if digest.hexdigest().lower() != expected_md5.lower():
                raise ValueError(f"Publisher checksum mismatch: {path}")


def download(source, destination, opener=urlopen):
    destination = Path(destination)
    name = source["filename"]
    if Path(name).name != name or not source["url"].startswith("https://"):
        raise ValueError("Source must use a basename and HTTPS URL")
    destination.mkdir(parents=True, exist_ok=True)
    target = destination / name
    if target.exists():
        verify(target, source.get("reported_md5"))
        return target
    partial = target.with_suffix(target.suffix + ".part")
    offset = partial.stat().st_size if partial.exists() else 0
    headers = {"User-Agent": "JezeroVR-research-prototype/0.1"}
    if offset:
        headers["Range"] = f"bytes={offset}-"
    with opener(Request(source["url"], headers=headers), timeout=30) as response:
        if offset and (response.status != 206 or not response.headers.get("Content-Range", "").startswith(f"bytes {offset}-")):
            raise ValueError("Server did not honour resume range; partial file retained without modification")
        if not offset and response.status != 200:
            raise ValueError(f"Unexpected download response: {response.status}")
        if "text/" in response.headers.get("Content-Type", "").lower():
            raise ValueError("Server returned a text/challenge page instead of raster data")
        expected_length = response.headers.get("Content-Length")
        count = 0
        with partial.open("ab" if offset else "wb") as output:
            for chunk in iter(lambda: response.read(8 * 1024 * 1024), b""):
                count += len(chunk)
                output.write(chunk)
        if expected_length is not None and count != int(expected_length):
            raise ValueError("Interrupted response; partial file retained for resume")
    verify(partial, source.get("reported_md5"))
    partial.replace(target)
    return target


def acquire(root, ids=None):
    root = Path(root)
    sources = json.loads((root / "data/sources.json").read_text(encoding="utf-8"))["sources"]
    if ids and set(ids) - {s["id"] for s in sources}:
        raise ValueError("Unknown source identifier")
    return [str(download(source, root / "data/raw")) for source in sources if not ids or source["id"] in ids]
