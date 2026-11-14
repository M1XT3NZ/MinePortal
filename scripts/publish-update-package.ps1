# Builds a SELF-CONTAINED single-file win-x64 zip for MinePortal self-update, bumps updates/latest.json, prints sha256.
# Must stay self-contained: older clients (0.1.1 was self-contained) extract this zip over their install
# without checking for a .NET runtime, so a framework-dependent zip would leave them unable to start.
# The Setup.exe (scripts/build-installer.ps1) is framework-dependent and checks for the runtime itself.
# Usage: pwsh scripts/publish-update-package.ps1 [-Version 0.1.1] [-Sign] [-SkipManifestUpdate]
# Signing requires MINEPORTAL_SIGNING_CERT_PATH (+ optional password) and only applies to win-x64 exe.

param(
    [string]$Version = "",
    [switch]$Sign,
    [switch]$SkipManifestUpdate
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

$outDir = Join-Path $root "artifacts\publish\win-x64-update"
$zipName = "MinePortal-$Version-win-x64.zip"
$zipPath = Join-Path $root "artifacts\$zipName"

Write-Host "Publishing MinePortal $Version (win-x64, self-contained single-file)..."
if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Split-Path $zipPath) | Out-Null

dotnet publish $csproj `
    -p:PublishProfile=SingleFile `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -o $outDir `
    -p:Version=$Version `
    -p:InformationalVersion=$Version `
    -warnaserror
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Get-ChildItem $outDir -Filter *.pdb -Recurse -ErrorAction SilentlyContinue | Remove-Item -Force

if ($Sign) {
    & (Join-Path $PSScriptRoot "sign-exe.ps1") -ExePath (Join-Path $outDir "MinePortal.exe")
}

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
if (-not $SkipManifestUpdate) {
    $json = ($manifest | ConvertTo-Json -Depth 5) + [Environment]::NewLine
    [System.IO.File]::WriteAllText($manifestPath, $json, [System.Text.UTF8Encoding]::new($false))
}

Write-Host ""
Write-Host "Package: $zipPath"
Write-Host "SHA256:  $hash"
Write-Host "Published files: $((Get-ChildItem $outDir -File).Count)"
if (-not $SkipManifestUpdate) {
    Write-Host "Manifest updated: $manifestPath"
}
else {
    Write-Host "Manifest not updated (SkipManifestUpdate)."
}
Write-Host "Expected release asset URL: $downloadUrl"
Write-Host ""
Write-Host "Create the GitHub release (requires gh auth):"
Write-Host "  gh release create v$Version `"$zipPath`" --title `"MinePortal $Version`" --notes `"MinePortal $Version`""
