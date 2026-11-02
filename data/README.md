# Local project data

Keep source rasters in `data/raw/` inside this project. Keep processing scratch
files in `data/intermediate/`, exports in `data/generated/`, and inspection
outputs in `data/qa/`. These four directories are excluded by the root
`.gitignore`; this README and `sources.json` remain versioned.

The three core source products are listed in `sources.json`. Catalogue sizes
total approximately 20 GB before intermediate files and Unity imports. Downloads
and raster QA are not yet complete. Catalogue extents do not prove valid coverage.

## Download from Windows PowerShell

The WSL shell could not resolve the source hosts during the initial checks.
If Windows has working internet access, open PowerShell in this project folder
(accessible through File Explorer at the WSL project path) and run the following.
This uses the Windows-supplied `curl.exe`; it does not require Windows Python.
It downloads all three products and keeps interrupted downloads as `.part` files.
Re-running resumes those partial files where the server supports byte ranges.
If a host rejects the request or serves a challenge page, use the corresponding
`reference_url` in a browser and save the actual TIFF in `data/raw/`.

```powershell
$ErrorActionPreference = 'Stop'
$sources = Get-Content -Raw -LiteralPath './data/sources.json' | ConvertFrom-Json
$destination = New-Item -ItemType Directory -Force -Path './data/raw'
foreach ($source in $sources.sources) {
    $target = Join-Path $destination.FullName $source.filename
    if (Test-Path -LiteralPath $target) {
        Write-Host "Already present; inspect before use: $target"
        continue
    }
    $partial = "$target.part"
    & curl.exe --fail --location --retry 3 --continue-at - --output $partial $source.url
    if ($LASTEXITCODE -ne 0) {
        throw "Download failed for $($source.id); partial file retained."
    }
    if ($source.reported_md5) {
        $actual = (Get-FileHash -Algorithm MD5 -LiteralPath $partial).Hash
        if ($actual -ine $source.reported_md5) {
            throw "Checksum mismatch for $($source.id); partial file retained for inspection."
        }
    }
    Move-Item -LiteralPath $partial -Destination $target
}
```

MD5 is used only to compare the colour file with the publisher's reported
checksum. After acquisition, inspect every product with GDAL/Rasterio before use;
HTTP success alone does not establish that a response is a usable raster.
Record actual file sizes, local SHA-256 hashes, acquisition dates, metadata, and
processing provenance during inspection. The source products retain their own
terms regardless of the project's eventual code licence.
