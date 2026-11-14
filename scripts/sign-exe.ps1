# Authenticode-signs one exe with MINEPORTAL_SIGNING_CERT_PATH (+ optional MINEPORTAL_SIGNING_CERT_PASSWORD).
# Warns and returns without signing when the certificate is not configured.
# Usage: & scripts/sign-exe.ps1 -ExePath artifacts\publish\win-x64\MinePortal.exe

param(
    [Parameter(Mandatory = $true)][string]$ExePath
)

$ErrorActionPreference = "Stop"
$certPath = $env:MINEPORTAL_SIGNING_CERT_PATH
if ([string]::IsNullOrWhiteSpace($certPath) -or -not (Test-Path $certPath)) {
    Write-Warning "Sign requested but MINEPORTAL_SIGNING_CERT_PATH is missing; skipping Authenticode."
    return
}

if (-not (Test-Path $ExePath)) {
    throw "Cannot sign: $ExePath does not exist."
}

Write-Host "Signing $ExePath..."
$signArgs = @("sign", "/fd", "SHA256", "/f", $certPath)
if (-not [string]::IsNullOrWhiteSpace($env:MINEPORTAL_SIGNING_CERT_PASSWORD)) {
    $signArgs += @("/p", $env:MINEPORTAL_SIGNING_CERT_PASSWORD)
}
$signArgs += @("/tr", "http://timestamp.digicert.com", "/td", "SHA256", $ExePath)
& signtool @signArgs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
