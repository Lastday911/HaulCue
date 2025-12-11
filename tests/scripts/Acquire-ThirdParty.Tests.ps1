#Requires -Version 7.0

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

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

function New-TestZip {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Path,

        [Parameter(Mandatory = $true)]
        [hashtable] $Entries
    )

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [System.IO.Compression.ZipFile]::Open(
        $Path,
        [System.IO.Compression.ZipArchiveMode]::Create
    )

    try {
        foreach ($entryName in $Entries.Keys) {
            $entry = $archive.CreateEntry($entryName)
            $stream = $entry.Open()
            try {
                $bytes = [System.Text.Encoding]::UTF8.GetBytes([string] $Entries[$entryName])
                $stream.Write($bytes, 0, $bytes.Length)
            }
            finally {
                $stream.Dispose()
            }
        }
    }
    finally {
        $archive.Dispose()
    }
}

function Write-TestManifest {
    param(
        [Parameter(Mandatory = $true)]
        [object] $Manifest,

        [Parameter(Mandatory = $true)]
        [string] $Path
    )

    $Manifest | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $Path -Encoding utf8NoBOM
}

function Get-TextSha256 {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Text
    )

    $bytes = [System.Text.Encoding]::UTF8.GetBytes($Text)
    $hash = [System.Security.Cryptography.SHA256]::HashData($bytes)
    return [System.Convert]::ToHexString($hash)
}

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
$acquisitionScript = Join-Path $repositoryRoot "scripts\Acquire-ThirdParty.ps1"
$sourceManifestPath = Join-Path $repositoryRoot "third_party\dependencies.json"
$testId = [System.Guid]::NewGuid().ToString("N")
$temporaryRoot = Join-Path ([System.IO.Path]::GetTempPath()) "haulcue-third-party-tests-$testId"
$testOutputRoot = Join-Path $repositoryRoot ".third-party\script-tests\$testId"
[System.IO.Directory]::CreateDirectory($temporaryRoot) | Out-Null

try {
    $wrongArchive = Join-Path $temporaryRoot "wrong.zip"
    [System.IO.File]::WriteAllBytes($wrongArchive, [byte[]] @(1, 2, 3))
    $wrongHashManifest = Get-Content -LiteralPath $sourceManifestPath -Raw | ConvertFrom-Json
    $wrongHashEntry = $wrongHashManifest.dependencies |
        Where-Object { $_.id -ceq "scs-telemetry-sdk" }
    $wrongHashEntry.destination = "script-tests/$testId/wrong-hash"
    $wrongHashManifestPath = Join-Path $temporaryRoot "wrong-hash.json"
    Write-TestManifest -Manifest $wrongHashManifest -Path $wrongHashManifestPath
    Assert-ThrowsLike -Pattern "SHA-256 mismatch*" -Action {
        & $acquisitionScript -Dependency "scs-telemetry-sdk" `
            -ManifestPath $wrongHashManifestPath -ArchivePath $wrongArchive
    }

    $movingManifest = Get-Content -LiteralPath $sourceManifestPath -Raw | ConvertFrom-Json
    $movingEntry = $movingManifest.dependencies |
        Where-Object { $_.id -ceq "scs-telemetry-sdk" }
    $movingEntry.downloadUrl = "https://example.invalid/latest/scs_sdk_1_14.zip"
    $movingManifestPath = Join-Path $temporaryRoot "moving-url.json"
    Write-TestManifest -Manifest $movingManifest -Path $movingManifestPath
    Assert-ThrowsLike -Pattern "*moving latest URL*" -Action {
        & $acquisitionScript -Dependency "scs-telemetry-sdk" -ManifestPath $movingManifestPath
    }

    $wrongRootManifest = Get-Content -LiteralPath $sourceManifestPath -Raw | ConvertFrom-Json
    $wrongRootManifest.payloadRoot = "src"
    $wrongRootManifestPath = Join-Path $temporaryRoot "wrong-root.json"
    Write-TestManifest -Manifest $wrongRootManifest -Path $wrongRootManifestPath
    Assert-ThrowsLike -Pattern "*must be exactly '.third-party'*" -Action {
        & $acquisitionScript -Dependency "scs-telemetry-sdk" `
            -ManifestPath $wrongRootManifestPath -ArchivePath $wrongArchive
    }

    $unsafeArchive = Join-Path $temporaryRoot "unsafe.zip"
    New-TestZip -Path $unsafeArchive -Entries @{ "../escape.txt" = "blocked" }
    $unsafeManifest = Get-Content -LiteralPath $sourceManifestPath -Raw | ConvertFrom-Json
    $unsafeEntry = $unsafeManifest.dependencies |
        Where-Object { $_.id -ceq "scs-telemetry-sdk" }
    $unsafeEntry.archiveFileName = "unsafe.zip"
    $unsafeEntry.sha256 = (Get-FileHash -LiteralPath $unsafeArchive -Algorithm SHA256).Hash
    $unsafeEntry.destination = "script-tests/$testId/unsafe"
    $unsafeEntry.expectedArchiveEntries = @("../escape.txt")
    $unsafeManifestPath = Join-Path $temporaryRoot "unsafe.json"
    Write-TestManifest -Manifest $unsafeManifest -Path $unsafeManifestPath
    Assert-ThrowsLike -Pattern "*escapes the extraction root*" -Action {
        & $acquisitionScript -Dependency "scs-telemetry-sdk" `
            -ManifestPath $unsafeManifestPath -ArchivePath $unsafeArchive
    }

    $safeArchive = Join-Path $temporaryRoot "safe.zip"
    New-TestZip -Path $safeArchive -Entries @{ "sdk_license.txt" = "synthetic test only" }
    $safeManifest = Get-Content -LiteralPath $sourceManifestPath -Raw | ConvertFrom-Json
    $safeEntry = $safeManifest.dependencies |
        Where-Object { $_.id -ceq "scs-telemetry-sdk" }
    $safeEntry.archiveFileName = "safe.zip"
    $safeEntry.sha256 = (Get-FileHash -LiteralPath $safeArchive -Algorithm SHA256).Hash
    $safeEntry.destination = "script-tests/$testId/safe"
    $safeManifestPath = Join-Path $temporaryRoot "safe.json"
    Write-TestManifest -Manifest $safeManifest -Path $safeManifestPath

    & $acquisitionScript -Dependency "scs-telemetry-sdk" `
        -ManifestPath $safeManifestPath -ArchivePath $safeArchive

    $recordPath = Join-Path $testOutputRoot "safe\acquisition-record.json"
    $record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
    if ($record.sha256 -cne $safeEntry.sha256) {
        throw "Acquisition record does not contain the verified archive hash."
    }

    $releaseArchive = Join-Path $temporaryRoot "rencloud-release.zip"
    $binaryContent = "synthetic RenCloud binary fixture"
    New-TestZip -Path $releaseArchive -Entries @{
        "release_v_1_12_1/Win64/scs-telemetry.dll" = $binaryContent
        "release_v_1_12_1/Demo/unrelated.exe" = "must not be materialized"
    }

    $sourceArchive = Join-Path $temporaryRoot "rencloud-source.zip"
    $sourceContent = "synthetic RenCloud layout fixture"
    New-TestZip -Path $sourceArchive -Entries @{
        "scs-sdk-plugin-test/scs-telemetry/inc/scs-telemetry-common.hpp" = $sourceContent
        "scs-sdk-plugin-test/unrelated.cpp" = "must not be materialized"
    }

    $rencloudManifest = Get-Content -LiteralPath $sourceManifestPath -Raw | ConvertFrom-Json
    $rencloudEntry = $rencloudManifest.dependencies |
        Where-Object { $_.id -ceq "rencloud-scs-sdk-plugin" }
    $rencloudEntry.archiveFileName = "rencloud-release.zip"
    $rencloudEntry.sha256 = (Get-FileHash -LiteralPath $releaseArchive -Algorithm SHA256).Hash
    $rencloudEntry.destination = "script-tests/$testId/rencloud"
    $rencloudEntry.verifiedArchiveEntries[0].sha256 = Get-TextSha256 -Text $binaryContent
    $rencloudEntry.sourceArchive.archiveFileName = "rencloud-source.zip"
    $rencloudEntry.sourceArchive.sha256 = (
        Get-FileHash -LiteralPath $sourceArchive -Algorithm SHA256
    ).Hash
    $rencloudEntry.sourceArchive.sizeBytes = (Get-Item -LiteralPath $sourceArchive).Length
    $rencloudEntry.sourceArchive.root = "scs-sdk-plugin-test/"
    $rencloudEntry.sourceArchive.expectedArchiveEntries = @(
        "scs-sdk-plugin-test/scs-telemetry/inc/scs-telemetry-common.hpp"
    )
    $rencloudEntry.sourceArchive.verifiedEntries = @(
        [pscustomobject]@{
            path = "scs-sdk-plugin-test/scs-telemetry/inc/scs-telemetry-common.hpp"
            sha256 = Get-TextSha256 -Text $sourceContent
        }
    )
    $rencloudManifestPath = Join-Path $temporaryRoot "rencloud.json"
    Write-TestManifest -Manifest $rencloudManifest -Path $rencloudManifestPath

    & $acquisitionScript -Dependency "rencloud-scs-sdk-plugin" `
        -ManifestPath $rencloudManifestPath `
        -ArchivePath $releaseArchive `
        -SourceArchivePath $sourceArchive

    $rencloudOutput = Join-Path $testOutputRoot "rencloud"
    $rencloudRecord = Get-Content `
        -LiteralPath (Join-Path $rencloudOutput "acquisition-record.json") `
        -Raw | ConvertFrom-Json
    if ($rencloudRecord.revision -cne $rencloudEntry.revision -or
        $rencloudRecord.sourceArchive.revision -cne $rencloudEntry.revision) {
        throw "Acquisition record does not bind release and source archives to one revision."
    }

    if ($rencloudRecord.verifiedArchiveEntries[0].sha256 -cne
        $rencloudEntry.verifiedArchiveEntries[0].sha256) {
        throw "Acquisition record does not retain the verified RenCloud DLL hash."
    }

    if ($rencloudRecord.sourceArchive.verifiedEntries[0].sha256 -cne
        $rencloudEntry.sourceArchive.verifiedEntries[0].sha256) {
        throw "Acquisition record does not retain the verified RenCloud structure hash."
    }

    $unexpectedBinary = Join-Path $rencloudOutput "release_v_1_12_1\Demo\unrelated.exe"
    if (Test-Path -LiteralPath $unexpectedBinary) {
        throw "Spike-only acquisition materialized an unrequested release file."
    }

    $acquiredSource = Join-Path $rencloudOutput (
        "source\scs-sdk-plugin-test\scs-telemetry\inc\scs-telemetry-common.hpp"
    )
    if (-not (Test-Path -LiteralPath $acquiredSource -PathType Leaf)) {
        throw "Pinned RenCloud data-structure source was not acquired."
    }

    $unexpectedSource = Join-Path $rencloudOutput "source\scs-sdk-plugin-test\unrelated.cpp"
    if (Test-Path -LiteralPath $unexpectedSource) {
        throw "Source acquisition materialized an unrequested RenCloud file."
    }

    Write-Host "Acquire-ThirdParty behavior tests passed."
}
finally {
    if ([System.IO.Directory]::Exists($testOutputRoot)) {
        [System.IO.Directory]::Delete($testOutputRoot, $true)
    }

    if ([System.IO.Directory]::Exists($temporaryRoot)) {
        [System.IO.Directory]::Delete($temporaryRoot, $true)
    }
}
