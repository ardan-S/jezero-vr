import hashlib
import io

import pytest

from jezero.acquire import download


SOURCE = {"filename": "source.tif", "url": "https://example.org/source.tif"}
TIFF = b"II*\x00" + bytes(range(64))


class Response(io.BytesIO):
    def __init__(self, data, status=200, headers=None):
        super().__init__(data)
        self.status = status
        self.headers = headers or {"Content-Length": str(len(data)), "Content-Type": "image/tiff"}


def test_download_validates_and_promotes_partial(tmp_path):
    source = dict(SOURCE, reported_md5=hashlib.md5(TIFF).hexdigest())
    path = download(source, tmp_path, lambda *a, **k: Response(TIFF))
    assert path.read_bytes() == TIFF
    assert not path.with_suffix(".tif.part").exists()


def test_html_is_not_accepted_as_a_raster(tmp_path):
    with pytest.raises(ValueError, match="text/challenge"):
        download(SOURCE, tmp_path, lambda *a, **k: Response(b"<html>", headers={"Content-Type": "text/html"}))
    assert not (tmp_path / "source.tif").exists()


def test_resume_requires_matching_content_range(tmp_path):
    partial = tmp_path / "source.tif.part"
    partial.write_bytes(TIFF[:16])
    with pytest.raises(ValueError, match="resume range"):
        download(SOURCE, tmp_path, lambda *a, **k: Response(TIFF))
    assert partial.read_bytes() == TIFF[:16]
    def opener(request, timeout):
        assert request.headers["Range"] == "bytes=16-"
        return Response(TIFF[16:], 206, {"Content-Range": f"bytes 16-{len(TIFF)-1}/{len(TIFF)}"})
    assert download(SOURCE, tmp_path, opener).read_bytes() == TIFF


def test_checksum_failure_does_not_promote_file(tmp_path):
    with pytest.raises(ValueError, match="checksum"):
        download(dict(SOURCE, reported_md5="0" * 32), tmp_path, lambda *a, **k: Response(TIFF))
    assert not (tmp_path / "source.tif").exists()


def test_truncated_transfer_keeps_partial(tmp_path):
    with pytest.raises(ValueError, match="Interrupted"):
        download(SOURCE, tmp_path, lambda *a, **k: Response(TIFF[:10], headers={"Content-Length": "100"}))
    assert (tmp_path / "source.tif.part").stat().st_size == 10


def test_source_cannot_escape_destination(tmp_path):
    with pytest.raises(ValueError, match="basename"):
        download(dict(SOURCE, filename="../outside.tif"), tmp_path)
