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

function Write-FixtureFile {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Path,

        [Parameter(Mandatory = $true)]
        [string] $Content
    )

    [System.IO.File]::WriteAllBytes(
        $Path,
        [System.Text.UTF8Encoding]::new($false).GetBytes($Content)
    )
}

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
$distributionGate = Join-Path $repositoryRoot "scripts\Test-NvdaDistribution.ps1"
$sourceManifestPath = Join-Path $repositoryRoot "third_party\dependencies.json"
$sourceManifest = Get-Content -LiteralPath $sourceManifestPath -Raw | ConvertFrom-Json
$sourceNvda = @($sourceManifest.dependencies | Where-Object {
    $_.id -ceq "nvda-controller-client"
})
$expectedVersion = "2026.2"
$expectedRevision = "f62c980589d1ac30babf68ad48177e9ad29a2e84"
if ($sourceNvda.Count -ne 1 -or
    [string] $sourceNvda[0].version -cne $expectedVersion -or
    [string] $sourceNvda[0].releaseTag -cne "release-$expectedVersion" -or
    [string] $sourceNvda[0].revision -cne $expectedRevision -or
    [string] $sourceNvda[0].correspondingSource.revision -cne $expectedRevision) {
    throw "The runtime manifest is not pinned to stable NVDA $expectedVersion."
}

$applicationProjectPath = Join-Path $repositoryRoot "src\HaulCue.App\HaulCue.App.csproj"
$applicationProject = Get-Content -LiteralPath $applicationProjectPath -Raw
$expectedRuntimePath = "nvda-controller-client\$expectedVersion\x64\nvdaControllerClient.dll"
if (-not $applicationProject.Contains(
    $expectedRuntimePath,
    [System.StringComparison]::Ordinal
)) {
    throw "The application project does not package the stable NVDA $expectedVersion runtime."
}

$temporaryRoot = Join-Path ([System.IO.Path]::GetTempPath()) (
    "haulcue-nvda-distribution-tests-" + [System.Guid]::NewGuid().ToString("N")
)
$packagePath = Join-Path $temporaryRoot "package"
[System.IO.Directory]::CreateDirectory($packagePath) | Out-Null

try {
    $dllPath = Join-Path $packagePath "nvdaControllerClient.dll"
    $licensePath = Join-Path $packagePath "NVDA-Controller-Client-LGPL-2.1.txt"
    $noticePath = Join-Path $packagePath "THIRD-PARTY-NOTICES.md"
    $revision = "5d92106f17e461dac62aa48257bbbf4183e033d0"
    $sourceUrl = "https://example.invalid/nvda-$revision.tar.gz"
    $sourceHash = "A" * 64
    Write-FixtureFile -Path $dllPath -Content "synthetic x64 NVDA controller client"
    Write-FixtureFile -Path $licensePath -Content "synthetic LGPL 2.1 license"
    Write-FixtureFile -Path $noticePath -Content (
        "NVDA Controller Client`nRevision: $revision`nSource: $sourceUrl`nSHA-256: $sourceHash"
    )
    $dllHash = (Get-FileHash -LiteralPath $dllPath -Algorithm SHA256).Hash
    $licenseHash = (Get-FileHash -LiteralPath $licensePath -Algorithm SHA256).Hash
    $manifest = [ordered]@{
        schemaVersion = 1
        dependencies = @(
            [ordered]@{
                id = "nvda-controller-client"
                revision = $revision
                purpose = "runtime"
                sha256Status = "verified"
                expectedArchiveEntries = @(
                    "x64/nvdaControllerClient.dll",
                    "license.txt"
                )
                verifiedArchiveEntries = @(
                    [ordered]@{
                        path = "x64/nvdaControllerClient.dll"
                        sha256 = $dllHash
                    }
                )
                correspondingSource = [ordered]@{
                    revision = $revision
                    downloadUrl = $sourceUrl
                    archiveFileName = "nvda-$revision.tar.gz"
                    sha256 = $sourceHash
                    sha256Status = "verified"
                    sha256Provenance = "locally_verified"
                    sizeBytes = 1
                }
                license = [ordered]@{
                    spdx = "LGPL-2.1-only"
                    archivePath = "license.txt"
                    sha256 = $licenseHash
                }
            }
        )
    }
    $manifestPath = Join-Path $temporaryRoot "dependencies.json"
    $manifest | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $manifestPath -Encoding utf8NoBOM

    & $distributionGate -PackagePath $packagePath -ManifestPath $manifestPath

    Remove-Item -LiteralPath $dllPath
    Assert-ThrowsLike -Pattern "NVDA Controller Client DLL is missing*" -Action {
        & $distributionGate -PackagePath $packagePath -ManifestPath $manifestPath
    }

    Write-FixtureFile -Path $dllPath -Content "tampered controller client"
    Assert-ThrowsLike -Pattern "NVDA Controller Client DLL hash mismatch*" -Action {
        & $distributionGate -PackagePath $packagePath -ManifestPath $manifestPath
    }

    Write-FixtureFile -Path $dllPath -Content "synthetic x64 NVDA controller client"
    Remove-Item -LiteralPath $licensePath
    Assert-ThrowsLike -Pattern "NVDA Controller Client license is missing*" -Action {
        & $distributionGate -PackagePath $packagePath -ManifestPath $manifestPath
    }

    Write-FixtureFile -Path $licensePath -Content "tampered license"
    Assert-ThrowsLike -Pattern "NVDA Controller Client license hash mismatch*" -Action {
        & $distributionGate -PackagePath $packagePath -ManifestPath $manifestPath
    }

    Write-FixtureFile -Path $licensePath -Content "synthetic LGPL 2.1 license"
    Remove-Item -LiteralPath $noticePath
    Assert-ThrowsLike -Pattern "Third-party notices are missing*" -Action {
        & $distributionGate -PackagePath $packagePath -ManifestPath $manifestPath
    }

    Write-FixtureFile -Path $noticePath -Content "NVDA Controller Client without revision"
    Assert-ThrowsLike -Pattern "Third-party notices do not identify the pinned NVDA revision*" -Action {
        & $distributionGate -PackagePath $packagePath -ManifestPath $manifestPath
    }

    Write-FixtureFile -Path $noticePath -Content "NVDA Controller Client`nRevision: $revision"
    Assert-ThrowsLike -Pattern "Third-party notices do not identify the pinned NVDA source access*" -Action {
        & $distributionGate -PackagePath $packagePath -ManifestPath $manifestPath
    }

    Write-Host "NVDA distribution behavior tests passed."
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
