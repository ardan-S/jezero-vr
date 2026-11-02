[CmdletBinding()]
param([string[]]$SourceId)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$sources = (Get-Content -Raw -LiteralPath (Join-Path $root 'data/sources.json') | ConvertFrom-Json).sources
if ($SourceId) {
    foreach ($id in $SourceId) {
        if ($id -notin $sources.id) { throw "Unknown source: $id" }
    }
    $sources = $sources | Where-Object { $_.id -in $SourceId }
}
$destination = New-Item -ItemType Directory -Force -Path (Join-Path $root 'data/raw')
foreach ($source in $sources) {
    $target = Join-Path $destination.FullName $source.filename
    $partial = "$target.part"
    if (-not (Test-Path -LiteralPath $target)) {
        Write-Host "Downloading $($source.id) ($($source.reported_size))"
        & curl.exe --fail --location --retry 3 --continue-at - --output $partial $source.url
        if ($LASTEXITCODE -ne 0) { throw "Download failed; retained partial file: $partial" }
        $inspectPath = $partial
    } else { $inspectPath = $target }
    $stream = [System.IO.File]::OpenRead($inspectPath)
    try {
        $header = New-Object byte[] 4
        if ($stream.Read($header, 0, 4) -ne 4) { throw 'Truncated download' }
        $magic = [System.BitConverter]::ToString($header)
        if ($magic -notin @('49-49-2A-00', '4D-4D-00-2A', '49-49-2B-00', '4D-4D-00-2B')) {
            throw "Not a TIFF: $inspectPath. The host may have returned a challenge page; open $($source.reference_url) in a browser."
        }
    } finally { $stream.Dispose() }
    if ($source.reported_md5) {
        if ((Get-FileHash -Algorithm MD5 -LiteralPath $inspectPath).Hash -ine $source.reported_md5) {
            throw "Publisher checksum mismatch: $inspectPath"
        }
    }
    if ($inspectPath -eq $partial) { Move-Item -LiteralPath $partial -Destination $target }
    Write-Host "Available: $target"
}
Write-Host 'Downloads complete. Inspect raster metadata with the project Python CLI before preparing terrain; see docs/MIGRATION.md for Windows and WSL commands.'
