# Publishes framework-dependent MinePortal builds for win-x64, linux-x64, and osx-x64.
# Usage: powershell -File scripts/publish-multi-rid.ps1 [-Version 0.1.1] [-Sign]
# Signing requires MINEPORTAL_SIGNING_CERT_PATH (+ optional password) and only applies to win-x64 exe.

param(
    [string]$Version = "",
    [switch]$Sign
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

$rids = @("win-x64", "linux-x64", "osx-x64")
$artifacts = Join-Path $root "artifacts\publish"
New-Item -ItemType Directory -Force -Path $artifacts | Out-Null

foreach ($rid in $rids) {
    $outDir = Join-Path $artifacts $rid
    Write-Host "Publishing MinePortal $Version ($rid, framework-dependent single-file)..."
    if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }

    dotnet publish $csproj `
        -p:PublishProfile=SingleFile `
        -c Release `
        -r $rid `
        -o $outDir `
        -p:Version=$Version `
        -p:InformationalVersion=$Version `
        -warnaserror
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Get-ChildItem $outDir -Filter *.pdb -Recurse -ErrorAction SilentlyContinue | Remove-Item -Force

    if ($Sign -and $rid -eq "win-x64") {
        & (Join-Path $PSScriptRoot "sign-exe.ps1") -ExePath (Join-Path $outDir "MinePortal.exe")
    }

    Write-Host "Published $rid -> $outDir ($((Get-ChildItem $outDir -File).Count) files)"
}

Write-Host ""
Write-Host "All RIDs published under $artifacts"
Write-Host "Coverage gate (opt-in): dotnet test -p:CollectCoverage=true"
