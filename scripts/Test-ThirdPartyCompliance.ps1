#Requires -Version 7.0

[CmdletBinding()]
param(
    [string] $RepositoryRoot = (Join-Path $PSScriptRoot ".."),

    [string] $ManifestPath = (Join-Path $PSScriptRoot "..\third_party\dependencies.json")
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Assert-RepositoryFile {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Root,

        [Parameter(Mandatory = $true)]
        [string] $RelativePath
    )

    $rootPath = [System.IO.Path]::GetFullPath($Root).TrimEnd(
        [System.IO.Path]::DirectorySeparatorChar,
        [System.IO.Path]::AltDirectorySeparatorChar
    )
    $candidate = [System.IO.Path]::GetFullPath((Join-Path $rootPath $RelativePath))
    $prefix = $rootPath + [System.IO.Path]::DirectorySeparatorChar

    if (-not $candidate.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Repository path escapes the checkout: '$RelativePath'."
    }

    if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) {
        throw "Required repository file is missing: '$RelativePath'."
    }

    return $candidate
}

$resolvedRepositoryRoot = [System.IO.Path]::GetFullPath($RepositoryRoot)
$resolvedManifestPath = [System.IO.Path]::GetFullPath($ManifestPath)
if (-not (Test-Path -LiteralPath $resolvedManifestPath -PathType Leaf)) {
    throw "Third-party manifest is missing: '$resolvedManifestPath'."
}

$manifest = Get-Content -LiteralPath $resolvedManifestPath -Raw | ConvertFrom-Json
if ($manifest.schemaVersion -ne 1) {
    throw "Unsupported dependency manifest schema version '$($manifest.schemaVersion)'."
}

if ($manifest.payloadRoot -cne ".third-party") {
    throw "Dependency payloadRoot must be exactly '.third-party'."
}

$seenIds = [System.Collections.Generic.HashSet[string]]::new(
    [System.StringComparer]::Ordinal
)
$requiredDependencies = [ordered]@{
    "scs-telemetry-sdk" = [pscustomobject]@{
        Purpose = "build-only"
        License = "MIT"
    }
    "nvda-controller-client" = [pscustomobject]@{
        Purpose = "runtime"
        License = "LGPL-2.1-only"
    }
    "rencloud-scs-sdk-plugin" = [pscustomobject]@{
        Purpose = "spike-only"
        License = "MIT"
    }
}

foreach ($dependency in $manifest.dependencies) {
    if (-not $seenIds.Add([string] $dependency.id)) {
        throw "Duplicate dependency id '$($dependency.id)'."
    }

    if ([string]::IsNullOrWhiteSpace([string] $dependency.version)) {
        throw "Dependency '$($dependency.id)' has no pinned version."
    }

    if ($requiredDependencies.Contains([string] $dependency.id)) {
        $requirement = $requiredDependencies[[string] $dependency.id]
        if ([string] $dependency.purpose -cne $requirement.Purpose) {
            throw "Dependency '$($dependency.id)' must retain purpose '$($requirement.Purpose)'."
        }

        if ([string] $dependency.license.spdx -cne $requirement.License) {
            throw "Dependency '$($dependency.id)' must retain license '$($requirement.License)'."
        }
    }

    if ($dependency.sha256Status -cne "verified" -or
        $dependency.sha256Provenance -cne "locally_verified") {
        throw "Dependency '$($dependency.id)' is not locally hash-verified."
    }

    if ([string] $dependency.sha256 -cnotmatch '^[0-9A-F]{64}$') {
        throw "Dependency '$($dependency.id)' has an invalid SHA-256."
    }

    $sourceUri = $null
    if (-not [System.Uri]::TryCreate(
        [string] $dependency.sourcePage,
        [System.UriKind]::Absolute,
        [ref] $sourceUri
    ) -or $sourceUri.Scheme -cne "https") {
        throw "Dependency '$($dependency.id)' sourcePage must be an absolute HTTPS URL."
    }

    if (-not [string]::IsNullOrWhiteSpace([string] $dependency.downloadUrl) -and
        [string] $dependency.downloadUrl -match '/latest(?:/|$)') {
        throw "Dependency '$($dependency.id)' uses a moving latest URL."
    }

    $licenseSourceUri = $null
    if (-not [System.Uri]::TryCreate(
        [string] $dependency.license.sourceUrl,
        [System.UriKind]::Absolute,
        [ref] $licenseSourceUri
    ) -or $licenseSourceUri.Scheme -cne "https") {
        throw "License source for '$($dependency.id)' must be an absolute HTTPS URL."
    }

    if ($dependency.PSObject.Properties.Name -contains "revision") {
        $revision = [string] $dependency.revision
        if ([string]::IsNullOrWhiteSpace($revision) -or
            -not ([string] $dependency.license.sourceUrl).Contains(
                $revision,
                [System.StringComparison]::Ordinal
            )) {
            throw "License source for '$($dependency.id)' is not pinned to revision '$revision'."
        }
    }

    $licensePath = Assert-RepositoryFile `
        -Root $resolvedRepositoryRoot `
        -RelativePath ([string] $dependency.license.repositoryPath)
    $actualLicenseHash = (Get-FileHash -LiteralPath $licensePath -Algorithm SHA256).Hash.ToUpperInvariant()
    $expectedLicenseHash = ([string] $dependency.license.sha256).ToUpperInvariant()
    if ($actualLicenseHash -cne $expectedLicenseHash) {
        throw "License hash mismatch for '$($dependency.id)'. Expected '$expectedLicenseHash', found '$actualLicenseHash'."
    }
}

foreach ($requiredDependencyId in $requiredDependencies.Keys) {
    if (-not $seenIds.Contains($requiredDependencyId)) {
        throw "Required dependency '$requiredDependencyId' is missing."
    }
}

$rencloud = @($manifest.dependencies | Where-Object {
    $_.id -ceq "rencloud-scs-sdk-plugin"
})[0]
if (-not ($rencloud.PSObject.Properties.Name -contains "releaseTag") -or
    -not ($rencloud.PSObject.Properties.Name -contains "revision")) {
    throw "RenCloud release tag and revision pins are missing."
}

$releaseTag = [string] $rencloud.releaseTag
$revision = [string] $rencloud.revision
if (-not ([string] $rencloud.downloadUrl).Contains(
    "/releases/download/$releaseTag/",
    [System.StringComparison]::Ordinal
)) {
    throw "RenCloud binary URL is not pinned to release tag '$releaseTag'."
}

if (-not ($rencloud.PSObject.Properties.Name -contains "sourceArchive")) {
    throw "RenCloud pinned source archive is missing."
}

$sourceArchive = $rencloud.sourceArchive
if ([string] $sourceArchive.revision -cne $revision) {
    throw "RenCloud release and source revisions must match."
}

if (-not ([string] $sourceArchive.downloadUrl).Contains(
    $revision,
    [System.StringComparison]::Ordinal
)) {
    throw "RenCloud source archive URL is not pinned to revision '$revision'."
}

if ($sourceArchive.sha256Status -cne "verified" -or
    $sourceArchive.sha256Provenance -cne "locally_verified" -or
    [string] $sourceArchive.sha256 -cnotmatch '^[0-9A-F]{64}$') {
    throw "RenCloud source archive is not locally hash-verified."
}

if ([long] $sourceArchive.sizeBytes -lt 1) {
    throw "RenCloud source archive has no verified size."
}

$authoritativeStructurePath = "$($sourceArchive.root)scs-telemetry/inc/scs-telemetry-common.hpp"
$sourceArchiveEntries = @($sourceArchive.expectedArchiveEntries)
if (-not ($sourceArchiveEntries -ccontains $authoritativeStructurePath)) {
    throw "RenCloud authoritative data-structure source is not required from the source archive."
}

$verifiedStructureEntries = @()
if ($sourceArchive.PSObject.Properties.Name -contains "verifiedEntries") {
    $verifiedStructureEntries = @($sourceArchive.verifiedEntries | Where-Object {
        [string] $_.path -ceq $authoritativeStructurePath -and
        [string] $_.sha256 -cmatch '^[0-9A-F]{64}$'
    })
}

if ($verifiedStructureEntries.Count -ne 1) {
    throw "RenCloud data-structure source hash pin is missing."
}

$sourceLicensePath = "$($sourceArchive.root)LICENSE"
$verifiedSourceLicenseEntries = @($sourceArchive.verifiedEntries | Where-Object {
    [string] $_.path -ceq $sourceLicensePath -and
    [string] $_.sha256 -ceq [string] $rencloud.license.sha256
})
if ($verifiedSourceLicenseEntries.Count -ne 1) {
    throw "RenCloud source archive license hash pin does not match the pinned license."
}

$verifiedDllEntries = @()
if ($rencloud.PSObject.Properties.Name -contains "verifiedArchiveEntries") {
    $verifiedDllEntries = @($rencloud.verifiedArchiveEntries | Where-Object {
        [string] $_.path -ceq "release_v_1_12_1/Win64/scs-telemetry.dll" -and
        [string] $_.sha256 -cmatch '^[0-9A-F]{64}$'
    })
}

if ($verifiedDllEntries.Count -ne 1) {
    throw "RenCloud DLL hash pin is missing."
}

$nvda = @($manifest.dependencies | Where-Object {
    $_.id -ceq "nvda-controller-client"
})[0]
if (-not ($nvda.PSObject.Properties.Name -contains "correspondingSource")) {
    throw "NVDA corresponding source access is missing."
}

$nvdaSource = $nvda.correspondingSource
$nvdaSourceUri = $null
if ([string] $nvdaSource.revision -cne [string] $nvda.revision -or
    [string] $nvdaSource.sha256Status -cne "verified" -or
    [string] $nvdaSource.sha256Provenance -cne "locally_verified" -or
    [string] $nvdaSource.sha256 -cnotmatch '^[0-9A-F]{64}$' -or
    [long] $nvdaSource.sizeBytes -lt 1 -or
    -not [System.Uri]::TryCreate(
        [string] $nvdaSource.downloadUrl,
        [System.UriKind]::Absolute,
        [ref] $nvdaSourceUri
    ) -or
    $nvdaSourceUri.Scheme -cne "https" -or
    -not ([string] $nvdaSource.downloadUrl).Contains(
        [string] $nvda.revision,
        [System.StringComparison]::Ordinal
    )) {
    throw "NVDA corresponding source access is not pinned to the controller revision."
}

$exclusionPatterns = @()
if ($rencloud.PSObject.Properties.Name -contains "packageExclusionPatterns") {
    $exclusionPatterns = @($rencloud.packageExclusionPatterns)
}

if ($exclusionPatterns.Count -lt 1 -or
    -not ($exclusionPatterns -ccontains "*rencloud*") -or
    -not ($exclusionPatterns -ccontains "*scs-telemetry.dll*")) {
    throw "RenCloud package exclusion patterns are incomplete."
}

foreach ($requiredFile in @(
    "LICENSE",
    "LICENSING.md",
    "THIRD-PARTY-NOTICES.md",
    "LICENSES/README.md"
)) {
    Assert-RepositoryFile -Root $resolvedRepositoryRoot -RelativePath $requiredFile | Out-Null
}

# HaulCue is MIT licensed. The NVDA add-on package ships its own copy,
# which must never drift from the root text.
$rootLicense = Assert-RepositoryFile -Root $resolvedRepositoryRoot -RelativePath "LICENSE"
if (-not ([IO.File]::ReadAllText($rootLicense)).StartsWith("MIT License`n", [StringComparison]::Ordinal)) {
    throw "Root LICENSE must be the MIT License text."
}
$addonLicense = Assert-RepositoryFile -Root $resolvedRepositoryRoot -RelativePath "nvda/haulcueDrivingKeys/LICENSE.txt"
if ((Get-FileHash -LiteralPath $rootLicense -Algorithm SHA256).Hash -cne
    (Get-FileHash -LiteralPath $addonLicense -Algorithm SHA256).Hash) {
    throw "NVDA add-on LICENSE.txt must be an unchanged copy of the root LICENSE."
}

Write-Host "Third-party dependency and license compliance checks passed for $($seenIds.Count) entries."
