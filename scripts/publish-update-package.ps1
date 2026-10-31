# Builds a self-contained win-x64 zip for MinePortal self-update and prints sha256.
# Usage: pwsh scripts/publish-update-package.ps1 [-Version 0.1.1]

param(
    [string]$Version = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$csproj = Join-Path $root "MinePortal\MinePortal.csproj"
if (-not $Version) {
    [xml]$proj = Get-Content $csproj
    $Version = $proj.Project.PropertyGroup.Version | Select-Object -First 1
    if (-not $Version) { $Version = "0.1.0" }
}

$outDir = Join-Path $root "artifacts\publish\win-x64"
$zipName = "MinePortal-$Version-win-x64.zip"
$zipPath = Join-Path $root "artifacts\$zipName"

Write-Host "Publishing MinePortal $Version (win-x64)..."
if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Split-Path $zipPath) | Out-Null

dotnet publish $csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -o $outDir `
    -p:Version=$Version `
    -p:InformationalVersion=$Version `
    -warnaserror
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
Compress-Archive -Path (Join-Path $outDir '*') -DestinationPath $zipPath -Force

$hash = (Get-FileHash -Algorithm SHA256 -Path $zipPath).Hash.ToLowerInvariant()
$downloadUrl = "https://github.com/M1XT3NZ/MinePortal/releases/download/v$Version/$zipName"

$manifest = [ordered]@{
    version      = $Version
    downloadUrl  = $downloadUrl
    releaseNotes = "MinePortal $Version for Windows x64 (self-contained)."
    sha256       = $hash
}

$manifestPath = Join-Path $root "updates\latest.json"
$manifest | ConvertTo-Json | Set-Content -Path $manifestPath -Encoding utf8

Write-Host ""
Write-Host "Package: $zipPath"
Write-Host "SHA256:  $hash"
Write-Host "Manifest updated: $manifestPath"
Write-Host "Expected release asset URL: $downloadUrl"
Write-Host ""
Write-Host "Create the GitHub release (requires gh auth):"
Write-Host "  gh release create v$Version `"$zipPath`" --title `"MinePortal $Version`" --notes `"MinePortal $Version`""
