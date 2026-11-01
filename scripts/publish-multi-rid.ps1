# Publishes self-contained MinePortal builds for win-x64, linux-x64, and osx-x64.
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
    Write-Host "Publishing MinePortal $Version ($rid)..."
    if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }

    dotnet publish $csproj `
        -c Release `
        -r $rid `
        --self-contained true `
        -o $outDir `
        -p:Version=$Version `
        -p:InformationalVersion=$Version `
        -warnaserror
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    if ($Sign -and $rid -eq "win-x64") {
        $certPath = $env:MINEPORTAL_SIGNING_CERT_PATH
        $exePath = Join-Path $outDir "MinePortal.exe"
        if ([string]::IsNullOrWhiteSpace($certPath) -or -not (Test-Path $certPath)) {
            Write-Warning "Sign requested but MINEPORTAL_SIGNING_CERT_PATH is missing; skipping Authenticode."
        }
        elseif (Test-Path $exePath) {
            Write-Host "Signing $exePath..."
            $signArgs = @("sign", "/fd", "SHA256", "/f", $certPath, "/tr", "http://timestamp.digicert.com", "/td", "SHA256", $exePath)
            if (-not [string]::IsNullOrWhiteSpace($env:MINEPORTAL_SIGNING_CERT_PASSWORD)) {
                $signArgs = @("sign", "/fd", "SHA256", "/f", $certPath, "/p", $env:MINEPORTAL_SIGNING_CERT_PASSWORD, "/tr", "http://timestamp.digicert.com", "/td", "SHA256", $exePath)
            }
            & signtool @signArgs
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        }
    }

    Write-Host "Published $rid -> $outDir"
}

Write-Host ""
Write-Host "All RIDs published under $artifacts"
Write-Host "Coverage gate (opt-in): dotnet test -p:CollectCoverage=true"
