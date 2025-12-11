#Requires -Version 7.0

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $PackagePath,

    [string] $ManifestPath = (Join-Path $PSScriptRoot "..\third_party\dependencies.json")
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$resolvedPackagePath = [System.IO.Path]::GetFullPath($PackagePath)
if (-not (Test-Path -LiteralPath $resolvedPackagePath -PathType Container)) {
    throw "Package directory is missing: '$resolvedPackagePath'."
}

$resolvedManifestPath = [System.IO.Path]::GetFullPath($ManifestPath)
if (-not (Test-Path -LiteralPath $resolvedManifestPath -PathType Leaf)) {
    throw "Third-party manifest is missing: '$resolvedManifestPath'."
}

$manifest = Get-Content -LiteralPath $resolvedManifestPath -Raw | ConvertFrom-Json
if ($manifest.schemaVersion -ne 1) {
    throw "Unsupported dependency manifest schema version '$($manifest.schemaVersion)'."
}

$nvdaEntries = @($manifest.dependencies | Where-Object {
    [string] $_.id -ceq "nvda-controller-client"
})
if ($nvdaEntries.Count -ne 1) {
    throw "The manifest must contain exactly one NVDA Controller Client entry."
}

$nvda = $nvdaEntries[0]
if ([string] $nvda.purpose -cne "runtime" -or
    [string] $nvda.sha256Status -cne "verified") {
    throw "NVDA Controller Client must be a verified runtime dependency."
}

$revision = [string] $nvda.revision
if ($revision -cnotmatch '^[0-9a-f]{40}$') {
    throw "NVDA Controller Client revision pin is invalid."
}

if (-not ($nvda.PSObject.Properties.Name -contains "correspondingSource")) {
    throw "NVDA corresponding source access is missing."
}

$source = $nvda.correspondingSource
$sourceUri = $null
if ([string] $source.revision -cne $revision -or
    [string] $source.sha256Status -cne "verified" -or
    [string] $source.sha256Provenance -cne "locally_verified" -or
    [string] $source.sha256 -cnotmatch '^[0-9A-F]{64}$' -or
    [long] $source.sizeBytes -lt 1 -or
    -not [System.Uri]::TryCreate(
        [string] $source.downloadUrl,
        [System.UriKind]::Absolute,
        [ref] $sourceUri
    ) -or
    $sourceUri.Scheme -cne "https" -or
    -not ([string] $source.downloadUrl).Contains(
        $revision,
        [System.StringComparison]::Ordinal
    )) {
    throw "NVDA corresponding source access is not pinned to the controller revision."
}

$dllArchivePath = "x64/nvdaControllerClient.dll"
$expectedEntries = @($nvda.expectedArchiveEntries)
if (-not ($expectedEntries -ccontains $dllArchivePath) -or
    -not ($expectedEntries -ccontains "license.txt")) {
    throw "NVDA Controller Client x64 DLL and license archive entries are not pinned."
}

$dllPins = @($nvda.verifiedArchiveEntries | Where-Object {
    [string] $_.path -ceq $dllArchivePath -and
    [string] $_.sha256 -cmatch '^[0-9A-F]{64}$'
})
if ($dllPins.Count -ne 1) {
    throw "NVDA Controller Client x64 DLL hash pin is missing."
}

if ([string] $nvda.license.spdx -cne "LGPL-2.1-only" -or
    [string] $nvda.license.archivePath -cne "license.txt" -or
    [string] $nvda.license.sha256 -cnotmatch '^[0-9A-F]{64}$') {
    throw "NVDA Controller Client LGPL 2.1 license pin is invalid."
}

$dllPath = Join-Path $resolvedPackagePath "nvdaControllerClient.dll"
if (-not (Test-Path -LiteralPath $dllPath -PathType Leaf)) {
    throw "NVDA Controller Client DLL is missing from '$resolvedPackagePath'."
}

$expectedDllHash = ([string] $dllPins[0].sha256).ToUpperInvariant()
$actualDllHash = (Get-FileHash -LiteralPath $dllPath -Algorithm SHA256).Hash.ToUpperInvariant()
if ($actualDllHash -cne $expectedDllHash) {
    throw "NVDA Controller Client DLL hash mismatch. Expected '$expectedDllHash', found '$actualDllHash'."
}

$licensePath = Join-Path $resolvedPackagePath "NVDA-Controller-Client-LGPL-2.1.txt"
if (-not (Test-Path -LiteralPath $licensePath -PathType Leaf)) {
    throw "NVDA Controller Client license is missing from '$resolvedPackagePath'."
}

$expectedLicenseHash = ([string] $nvda.license.sha256).ToUpperInvariant()
$actualLicenseHash = (Get-FileHash -LiteralPath $licensePath -Algorithm SHA256).Hash.ToUpperInvariant()
if ($actualLicenseHash -cne $expectedLicenseHash) {
    throw "NVDA Controller Client license hash mismatch. Expected '$expectedLicenseHash', found '$actualLicenseHash'."
}

$noticePath = Join-Path $resolvedPackagePath "THIRD-PARTY-NOTICES.md"
if (-not (Test-Path -LiteralPath $noticePath -PathType Leaf)) {
    throw "Third-party notices are missing from '$resolvedPackagePath'."
}

$notice = Get-Content -LiteralPath $noticePath -Raw
if (-not $notice.Contains("NVDA Controller Client", [System.StringComparison]::Ordinal) -or
    -not $notice.Contains($revision, [System.StringComparison]::Ordinal)) {
    throw "Third-party notices do not identify the pinned NVDA revision '$revision'."
}

$sourceUrl = [string] $source.downloadUrl
$sourceHash = [string] $source.sha256
if (-not $notice.Contains($sourceUrl, [System.StringComparison]::Ordinal) -or
    -not $notice.Contains($sourceHash, [System.StringComparison]::Ordinal)) {
    throw "Third-party notices do not identify the pinned NVDA source access."
}

Write-Host "NVDA Controller Client x64 DLL, LGPL license and pinned notice distribution checks passed."
