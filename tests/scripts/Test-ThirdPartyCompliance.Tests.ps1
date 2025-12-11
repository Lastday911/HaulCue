#Requires -Version 7.0

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Assert-ThrowsLike {
    param(
        [Parameter(Mandatory = $true)]
        [scriptblock] $Action,

        [Parameter(Mandatory = $true)]
        [string] $Pattern
    )

    try {
        & $Action
        throw "Expected an error matching '$Pattern'."
    }
    catch {
        if ($_.Exception.Message -notlike $Pattern) {
            throw
        }
    }
}

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
$complianceScript = Join-Path $repositoryRoot "scripts\Test-ThirdPartyCompliance.ps1"
$manifestPath = Join-Path $repositoryRoot "third_party\dependencies.json"
$temporaryRoot = Join-Path ([System.IO.Path]::GetTempPath()) (
    "haulcue-license-tests-" + [System.Guid]::NewGuid().ToString("N")
)
[System.IO.Directory]::CreateDirectory($temporaryRoot) | Out-Null

try {
    & $complianceScript -RepositoryRoot $repositoryRoot -ManifestPath $manifestPath

    $licenseFixtureRoot = Join-Path $temporaryRoot "license-fixture"
    foreach ($relativePath in @(
        "LICENSE",
        "LICENSING.md",
        "THIRD-PARTY-NOTICES.md",
        "LICENSES",
        "nvda/haulcueDrivingKeys/LICENSE.txt"
    )) {
        $target = Join-Path $licenseFixtureRoot $relativePath
        [System.IO.Directory]::CreateDirectory((Split-Path -Parent $target)) | Out-Null
        Copy-Item -LiteralPath (Join-Path $repositoryRoot $relativePath) -Destination $target -Recurse
    }
    & $complianceScript -RepositoryRoot $licenseFixtureRoot -ManifestPath $manifestPath

    Set-Content -LiteralPath (Join-Path $licenseFixtureRoot "nvda/haulcueDrivingKeys/LICENSE.txt") `
        -Value "changed license" -Encoding utf8NoBOM
    Assert-ThrowsLike -Pattern "NVDA add-on LICENSE.txt must be an unchanged copy of the root LICENSE.*" -Action {
        & $complianceScript -RepositoryRoot $licenseFixtureRoot -ManifestPath $manifestPath
    }

    Remove-Item -LiteralPath (Join-Path $licenseFixtureRoot "LICENSE")
    Assert-ThrowsLike -Pattern "*LICENSE*" -Action {
        & $complianceScript -RepositoryRoot $licenseFixtureRoot -ManifestPath $manifestPath
    }

    $invalidManifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $invalidManifest.dependencies[0].license.sha256 = "0" * 64
    $invalidManifestPath = Join-Path $temporaryRoot "invalid-license-hash.json"
    $invalidManifest | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $invalidManifestPath -Encoding utf8NoBOM

    Assert-ThrowsLike -Pattern "License hash mismatch*" -Action {
        & $complianceScript -RepositoryRoot $repositoryRoot -ManifestPath $invalidManifestPath
    }

    $missingDependencyManifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $missingDependencyManifest.dependencies = @(
        $missingDependencyManifest.dependencies |
            Where-Object { $_.id -cne "nvda-controller-client" }
    )
    $missingDependencyManifestPath = Join-Path $temporaryRoot "missing-dependency.json"
    $missingDependencyManifest | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $missingDependencyManifestPath -Encoding utf8NoBOM

    Assert-ThrowsLike -Pattern "Required dependency 'nvda-controller-client' is missing.*" -Action {
        & $complianceScript `
            -RepositoryRoot $repositoryRoot `
            -ManifestPath $missingDependencyManifestPath
    }

    $unpinnedSourceManifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $nvdaEntry = $unpinnedSourceManifest.dependencies |
        Where-Object { $_.id -ceq "nvda-controller-client" }
    $nvdaEntry.license.sourceUrl = "https://example.invalid/license.txt"
    $unpinnedSourceManifestPath = Join-Path $temporaryRoot "unpinned-source.json"
    $unpinnedSourceManifest | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $unpinnedSourceManifestPath -Encoding utf8NoBOM

    Assert-ThrowsLike -Pattern "License source for 'nvda-controller-client' is not pinned*" -Action {
        & $complianceScript `
            -RepositoryRoot $repositoryRoot `
            -ManifestPath $unpinnedSourceManifestPath
    }

    $wrongLicenseManifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $wrongNvdaEntry = $wrongLicenseManifest.dependencies |
        Where-Object { $_.id -ceq "nvda-controller-client" }
    $wrongNvdaEntry.license.spdx = "MIT"
    $wrongLicenseManifestPath = Join-Path $temporaryRoot "wrong-license.json"
    $wrongLicenseManifest | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $wrongLicenseManifestPath -Encoding utf8NoBOM

    Assert-ThrowsLike -Pattern "Dependency 'nvda-controller-client' must retain license 'LGPL-2.1-only'.*" -Action {
        & $complianceScript `
            -RepositoryRoot $repositoryRoot `
            -ManifestPath $wrongLicenseManifestPath
    }

    $invalidNvdaSourceManifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $invalidNvdaSourceEntry = $invalidNvdaSourceManifest.dependencies |
        Where-Object { $_.id -ceq "nvda-controller-client" }
    $invalidNvdaSourceEntry.correspondingSource.sha256 = "0" * 63
    $invalidNvdaSourceManifestPath = Join-Path $temporaryRoot "invalid-nvda-source.json"
    $invalidNvdaSourceManifest | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $invalidNvdaSourceManifestPath -Encoding utf8NoBOM

    Assert-ThrowsLike -Pattern "NVDA corresponding source access is not pinned*" -Action {
        & $complianceScript `
            -RepositoryRoot $repositoryRoot `
            -ManifestPath $invalidNvdaSourceManifestPath
    }

    $wrongRevisionManifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $wrongRevisionEntry = $wrongRevisionManifest.dependencies |
        Where-Object { $_.id -ceq "rencloud-scs-sdk-plugin" }
    $wrongRevisionEntry.sourceArchive.revision = "0" * 40
    $wrongRevisionManifestPath = Join-Path $temporaryRoot "wrong-rencloud-revision.json"
    $wrongRevisionManifest | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $wrongRevisionManifestPath -Encoding utf8NoBOM

    Assert-ThrowsLike -Pattern "RenCloud release and source revisions must match.*" -Action {
        & $complianceScript `
            -RepositoryRoot $repositoryRoot `
            -ManifestPath $wrongRevisionManifestPath
    }

    $missingDllHashManifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $missingDllHashEntry = $missingDllHashManifest.dependencies |
        Where-Object { $_.id -ceq "rencloud-scs-sdk-plugin" }
    $missingDllHashEntry.verifiedArchiveEntries = @()
    $missingDllHashManifestPath = Join-Path $temporaryRoot "missing-rencloud-dll-hash.json"
    $missingDllHashManifest | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $missingDllHashManifestPath -Encoding utf8NoBOM

    Assert-ThrowsLike -Pattern "RenCloud DLL hash pin is missing.*" -Action {
        & $complianceScript `
            -RepositoryRoot $repositoryRoot `
            -ManifestPath $missingDllHashManifestPath
    }

    $missingStructureHashManifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $missingStructureHashEntry = $missingStructureHashManifest.dependencies |
        Where-Object { $_.id -ceq "rencloud-scs-sdk-plugin" }
    $missingStructureHashEntry.sourceArchive.verifiedEntries = @()
    $missingStructureHashManifestPath = Join-Path $temporaryRoot "missing-structure-hash.json"
    $missingStructureHashManifest | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $missingStructureHashManifestPath -Encoding utf8NoBOM

    Assert-ThrowsLike -Pattern "RenCloud data-structure source hash pin is missing.*" -Action {
        & $complianceScript `
            -RepositoryRoot $repositoryRoot `
            -ManifestPath $missingStructureHashManifestPath
    }

    $wrongSourceLicenseManifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $wrongSourceLicenseEntry = $wrongSourceLicenseManifest.dependencies |
        Where-Object { $_.id -ceq "rencloud-scs-sdk-plugin" }
    $sourceLicense = $wrongSourceLicenseEntry.sourceArchive.verifiedEntries |
        Where-Object { [string] $_.path -like "*/LICENSE" }
    $sourceLicense.sha256 = "0" * 64
    $wrongSourceLicenseManifestPath = Join-Path $temporaryRoot "wrong-source-license.json"
    $wrongSourceLicenseManifest | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $wrongSourceLicenseManifestPath -Encoding utf8NoBOM

    Assert-ThrowsLike -Pattern "RenCloud source archive license hash pin does not match*" -Action {
        & $complianceScript `
            -RepositoryRoot $repositoryRoot `
            -ManifestPath $wrongSourceLicenseManifestPath
    }

    Write-Host "Third-party compliance behavior tests passed."
}
finally {
    $resolvedTemporaryRoot = [System.IO.Path]::GetFullPath($temporaryRoot)
    $expectedPrefix = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath())
    if (-not $resolvedTemporaryRoot.StartsWith(
        $expectedPrefix,
        [System.StringComparison]::OrdinalIgnoreCase
    )) {
        throw "Refusing to clean unexpected test path '$resolvedTemporaryRoot'."
    }

    if ([System.IO.Directory]::Exists($resolvedTemporaryRoot)) {
        [System.IO.Directory]::Delete($resolvedTemporaryRoot, $true)
    }
}
