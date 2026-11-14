# Publishes a fresh framework-dependent Release win-x64 build, then compiles the Inno Setup installer.
# Requires .NET 9 runtime on target machines (installer checks and links to the download).
# Usage:
#   powershell -ExecutionPolicy Bypass -File scripts/build-installer.ps1
#   powershell -ExecutionPolicy Bypass -File scripts/build-installer.ps1 -Version 0.1.1
#   powershell -ExecutionPolicy Bypass -File scripts/build-installer.ps1 -Sign
#   powershell -ExecutionPolicy Bypass -File scripts/build-installer.ps1 -SkipPublish
# Signing requires MINEPORTAL_SIGNING_CERT_PATH (+ optional password).

param(
    [string]$Version = "",
    [switch]$SkipPublish,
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

$outDir = Join-Path $root "artifacts\publish\win-x64"
$iss = Join-Path $root "installer\MinePortal.iss"

if (-not $SkipPublish) {
    Write-Host "Publishing MinePortal $Version (win-x64 Release, framework-dependent single-file)..."
    if (Test-Path $outDir) {
        Remove-Item $outDir -Recurse -Force
    }

    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
    dotnet publish $csproj `
        -p:PublishProfile=SingleFile `
        -c Release `
        -r win-x64 `
        -o $outDir `
        -p:Version=$Version `
        -p:InformationalVersion=$Version `
        -warnaserror
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Get-ChildItem $outDir -Filter *.pdb -Recurse -ErrorAction SilentlyContinue | Remove-Item -Force
    if ($Sign) {
        & (Join-Path $PSScriptRoot "sign-exe.ps1") -ExePath (Join-Path $outDir "MinePortal.exe")
    }
    Write-Host "Published files: $((Get-ChildItem $outDir -File).Count)"
}
elseif (-not (Test-Path (Join-Path $outDir "MinePortal.exe"))) {
    throw "SkipPublish was set but $outDir\MinePortal.exe is missing. Run without -SkipPublish first."
}

$iscc = @(
    "${env:ProgramFiles}\Inno Setup 7\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles}\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $iscc) {
    throw "ISCC.exe not found. Install Inno Setup 6+ from https://jrsoftware.org/isinfo.php"
}

Write-Host "Compiling installer with $iscc..."
# SkipPublish is always passed to ISCC: this script already published (or reused an existing publish).
& $iscc "/DAppVersion=$Version" "/DSkipPublish=1" $iss
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$setup = Join-Path $root "artifacts\MinePortal-$Version-win-x64-Setup.exe"
if (-not (Test-Path $setup)) {
    throw "Installer was not produced at $setup"
}

Write-Host ""
Write-Host "Installer: $setup"
