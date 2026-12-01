# Publish the web viewer to the gh-pages branch (served by GitHub Pages).
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\web\Publish-WebViewer.ps1 [-Rebuild] [-NoPush]
#
# The viewer's data is derived from the terrain export and is never committed to
# main; it lives only on gh-pages, alongside the viewer code from web/.
# One-off: in the repository's Settings > Pages, set the source to the gh-pages branch.
param(
    [switch]$Rebuild,   # regenerate web/data from unity/Assets/Jezero/Import/jezero first
    [switch]$NoPush
)
# git reports progress on stderr; check exit codes instead of treating that as failure.
$ErrorActionPreference = 'Continue'
function Invoke-Git {
    & git @args
    if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') failed ($LASTEXITCODE)" }
}
$root = Resolve-Path (Join-Path $PSScriptRoot '../..')
Set-Location $root
if ($Rebuild -or -not (Test-Path 'web/data/site.json')) {
    & (Join-Path $root '.venv/Scripts/python.exe') scripts/web/build_web_data.py unity/Assets/Jezero/Import/jezero web/data
    if ($LASTEXITCODE -ne 0) { throw 'Building web data failed' }
}
$source = git rev-parse --short HEAD
$worktree = Join-Path ([IO.Path]::GetTempPath()) 'jezero-gh-pages'
if (Test-Path $worktree) { Remove-Item -Recurse -Force $worktree }
Invoke-Git worktree prune
if (git ls-remote --heads origin gh-pages) {
    Invoke-Git fetch --quiet origin gh-pages
    Invoke-Git worktree add --quiet -B gh-pages $worktree origin/gh-pages
} elseif (git branch --list gh-pages) {
    # Published locally (e.g. with -NoPush) but not pushed yet.
    Invoke-Git worktree add --quiet $worktree gh-pages
} else {
    Invoke-Git worktree add --quiet --detach $worktree
    Push-Location $worktree
    Invoke-Git checkout --quiet --orphan gh-pages
    Invoke-Git rm -rf --quiet .
    Pop-Location
}
try {
    # The video (builds/media, made by scripts/media/make_media.py) is published once
    # and kept on later publishes from clones that don't have it.
    $video = 'jezero-vr.mp4'
    Get-ChildItem $worktree -Force | Where-Object { $_.Name -ne '.git' -and $_.Name -ne $video } | Remove-Item -Recurse -Force
    Copy-Item -Recurse web/* $worktree
    if (Test-Path 'docs/media/social.png') { Copy-Item 'docs/media/social.png' $worktree }
    if (Test-Path "builds/media/$video") { Copy-Item "builds/media/$video" $worktree }
    New-Item -ItemType File (Join-Path $worktree '.nojekyll') -Force | Out-Null
    Push-Location $worktree
    Invoke-Git add -A
    git diff --cached --quiet
    if ($LASTEXITCODE -ne 0) {
        Invoke-Git commit --quiet -m "Publish web viewer from $source"
        if (-not $NoPush) { Invoke-Git push --quiet origin gh-pages }
        Write-Host "Published web viewer from $source."
    } else { Write-Host 'No changes to publish.' }
    Pop-Location
} finally {
    Set-Location $root
    Invoke-Git worktree remove --force $worktree
}
