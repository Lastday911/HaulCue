#Requires -Version 7.0

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string] $Dependency,

    [string] $ManifestPath = (Join-Path $PSScriptRoot "..\third_party\dependencies.json"),

    [string] $ArchivePath,

    [string] $SourceArchivePath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

function Get-FullPath {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Path,

        [Parameter(Mandatory = $true)]
        [string] $BasePath
    )

    if ([System.IO.Path]::IsPathFullyQualified($Path)) {
        return [System.IO.Path]::GetFullPath($Path)
    }

    return [System.IO.Path]::GetFullPath((Join-Path $BasePath $Path))
}

function Assert-ChildPath {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Parent,

        [Parameter(Mandatory = $true)]
        [string] $Child,

        [Parameter(Mandatory = $true)]
        [string] $Description
    )

    $parentPath = [System.IO.Path]::GetFullPath($Parent).TrimEnd(
        [System.IO.Path]::DirectorySeparatorChar,
        [System.IO.Path]::AltDirectorySeparatorChar
    )
    $childPath = [System.IO.Path]::GetFullPath($Child)
    $prefix = $parentPath + [System.IO.Path]::DirectorySeparatorChar

    if (-not $childPath.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "$Description must stay below '$parentPath', but resolved to '$childPath'."
    }
}

function Expand-VerifiedZip {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Path,

        [Parameter(Mandatory = $true)]
        [string] $Destination,

        [Parameter(Mandatory = $true)]
        [string[]] $ExpectedEntries,

        [switch] $ExpectedEntriesOnly
    )

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Directory]::CreateDirectory($Destination) | Out-Null
    $destinationPrefix = [System.IO.Path]::GetFullPath($Destination).TrimEnd(
        [System.IO.Path]::DirectorySeparatorChar,
        [System.IO.Path]::AltDirectorySeparatorChar
    ) + [System.IO.Path]::DirectorySeparatorChar

    $archive = [System.IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $entryNames = [System.Collections.Generic.HashSet[string]]::new(
            [System.StringComparer]::OrdinalIgnoreCase
        )
        $expectedEntryNames = [System.Collections.Generic.HashSet[string]]::new(
            [System.StringComparer]::OrdinalIgnoreCase
        )
        foreach ($expectedEntry in $ExpectedEntries) {
            $expectedEntryNames.Add($expectedEntry.Replace("\", "/")) | Out-Null
        }

        foreach ($entry in $archive.Entries) {
            $normalizedName = $entry.FullName.Replace("\", "/")
            $entryNames.Add($normalizedName) | Out-Null

            if ($ExpectedEntriesOnly -and -not $expectedEntryNames.Contains($normalizedName)) {
                continue
            }

            $targetPath = [System.IO.Path]::GetFullPath(
                (Join-Path $Destination $normalizedName)
            )
            if (-not $targetPath.StartsWith(
                $destinationPrefix,
                [System.StringComparison]::OrdinalIgnoreCase
            )) {
                throw "Archive entry escapes the extraction root: '$normalizedName'."
            }

            if ([string]::IsNullOrEmpty($entry.Name)) {
                [System.IO.Directory]::CreateDirectory($targetPath) | Out-Null
                continue
            }

            $parent = [System.IO.Path]::GetDirectoryName($targetPath)
            if ([string]::IsNullOrEmpty($parent)) {
                throw "Archive entry has no safe parent directory: '$normalizedName'."
            }

            [System.IO.Directory]::CreateDirectory($parent) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile(
                $entry,
                $targetPath,
                $false
            )
        }

        foreach ($expectedEntry in $ExpectedEntries) {
            $normalizedExpectedEntry = $expectedEntry.Replace("\", "/")
            if (-not $entryNames.Contains($normalizedExpectedEntry)) {
                throw "Verified archive is missing expected entry '$normalizedExpectedEntry'."
            }
        }
    }
    finally {
        $archive.Dispose()
    }
}

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$resolvedManifestPath = Get-FullPath -Path $ManifestPath -BasePath $repositoryRoot

$manifest = Get-Content -LiteralPath $resolvedManifestPath -Raw | ConvertFrom-Json
if ($manifest.schemaVersion -ne 1) {
    throw "Unsupported dependency manifest schema version '$($manifest.schemaVersion)'."
}

if ($manifest.payloadRoot -cne ".third-party") {
    throw "Dependency payload root must be exactly '.third-party'."
}

$resolvedDestinationRoot = Get-FullPath -Path ([string] $manifest.payloadRoot) -BasePath $repositoryRoot
$expectedDestinationRoot = Get-FullPath -Path ".third-party" -BasePath $repositoryRoot
if ($resolvedDestinationRoot -cne $expectedDestinationRoot) {
    throw "Dependency payload root resolved to an unexpected location."
}

Assert-ChildPath -Parent $repositoryRoot -Child $resolvedDestinationRoot -Description "Destination root"

$matches = @($manifest.dependencies | Where-Object { $_.id -ceq $Dependency })
if ($matches.Count -ne 1) {
    throw "Dependency '$Dependency' was not found exactly once in '$resolvedManifestPath'."
}

$entry = $matches[0]
if ($entry.sha256Status -cne "verified") {
    throw "Dependency '$Dependency' has no independently verified SHA-256 value."
}

if ($entry.sha256Provenance -cne "locally_verified") {
    throw "Dependency '$Dependency' has no accepted SHA-256 provenance."
}

$expectedHash = [string] $entry.sha256
if ($expectedHash -cnotmatch "^[0-9A-F]{64}$") {
    throw "Dependency '$Dependency' has an invalid SHA-256 value."
}

$archiveFileName = [string] $entry.archiveFileName
if ([string]::IsNullOrWhiteSpace($archiveFileName) -or
    $archiveFileName -ne [System.IO.Path]::GetFileName($archiveFileName)) {
    throw "Dependency '$Dependency' has no safe archive file name."
}

$downloadUri = $null
if ([string]::IsNullOrWhiteSpace($ArchivePath)) {
    if ([string]::IsNullOrWhiteSpace([string] $entry.downloadUrl)) {
        throw "Dependency '$Dependency' has no verified direct archive URL."
    }

    $downloadUri = [System.Uri]::new([string] $entry.downloadUrl)
    if (-not $downloadUri.IsAbsoluteUri -or $downloadUri.Scheme -cne "https") {
        throw "Dependency '$Dependency' must use an absolute HTTPS archive URL."
    }

    if ($downloadUri.AbsolutePath -match "(?i)(^|/)latest(?:/|$)") {
        throw "Dependency '$Dependency' uses a moving latest URL."
    }

    if ([System.Uri]::UnescapeDataString(
        [System.IO.Path]::GetFileName($downloadUri.AbsolutePath)
    ) -cne $archiveFileName) {
        throw "Archive URL file name does not match '$archiveFileName'."
    }
}

$finalPath = Get-FullPath -Path ([string] $entry.destination) -BasePath $resolvedDestinationRoot
Assert-ChildPath -Parent $resolvedDestinationRoot -Child $finalPath -Description "Dependency destination"
if (Test-Path -LiteralPath $finalPath) {
    throw "Destination already exists and will not be overwritten: '$finalPath'."
}

$temporaryRoot = Join-Path ([System.IO.Path]::GetTempPath()) (
    "haulcue-third-party-" + [System.Guid]::NewGuid().ToString("N")
)
$temporaryArchive = Join-Path $temporaryRoot $archiveFileName
$temporaryPayload = Join-Path $temporaryRoot "payload"
[System.IO.Directory]::CreateDirectory($temporaryRoot) | Out-Null

try {
    if ([string]::IsNullOrWhiteSpace($ArchivePath)) {
        Write-Host "Downloading pinned archive for $Dependency from $downloadUri"
        Invoke-WebRequest -Uri $downloadUri -OutFile $temporaryArchive
    }
    else {
        $resolvedArchivePath = Get-FullPath -Path $ArchivePath -BasePath (Get-Location).Path
        if (-not (Test-Path -LiteralPath $resolvedArchivePath -PathType Leaf)) {
            throw "Local archive was not found: '$resolvedArchivePath'."
        }

        Copy-Item -LiteralPath $resolvedArchivePath -Destination $temporaryArchive
    }

    $actualHash = (Get-FileHash -LiteralPath $temporaryArchive -Algorithm SHA256).Hash.ToUpperInvariant()
    if ($actualHash -cne $expectedHash) {
        throw "SHA-256 mismatch for '$Dependency'. Expected '$expectedHash', found '$actualHash'."
    }

    Write-Host "SHA-256 verified before extraction: $actualHash"
    $extractExpectedEntriesOnly = [string] $entry.purpose -ceq "spike-only"
    Expand-VerifiedZip -Path $temporaryArchive -Destination $temporaryPayload `
        -ExpectedEntries @($entry.expectedArchiveEntries) `
        -ExpectedEntriesOnly:$extractExpectedEntriesOnly

    $verifiedArchiveEntryRecords = @()
    if ($entry.PSObject.Properties.Name -contains "verifiedArchiveEntries") {
        foreach ($verifiedEntry in $entry.verifiedArchiveEntries) {
            $verifiedPath = Get-FullPath `
                -Path ([string] $verifiedEntry.path) `
                -BasePath $temporaryPayload
            Assert-ChildPath `
                -Parent $temporaryPayload `
                -Child $verifiedPath `
                -Description "Verified archive entry"

            if (-not (Test-Path -LiteralPath $verifiedPath -PathType Leaf)) {
                throw "Verified archive entry is missing: '$($verifiedEntry.path)'."
            }

            $expectedEntryHash = ([string] $verifiedEntry.sha256).ToUpperInvariant()
            if ($expectedEntryHash -cnotmatch "^[0-9A-F]{64}$") {
                throw "Verified archive entry '$($verifiedEntry.path)' has an invalid SHA-256 value."
            }

            $actualEntryHash = (
                Get-FileHash -LiteralPath $verifiedPath -Algorithm SHA256
            ).Hash.ToUpperInvariant()
            if ($actualEntryHash -cne $expectedEntryHash) {
                throw "SHA-256 mismatch for archive entry '$($verifiedEntry.path)'. Expected '$expectedEntryHash', found '$actualEntryHash'."
            }

            $verifiedArchiveEntryRecords += [ordered]@{
                path = [string] $verifiedEntry.path
                sha256 = $actualEntryHash
            }
        }
    }

    $sourceArchiveRecord = $null
    if ($entry.PSObject.Properties.Name -contains "sourceArchive") {
        $sourceArchive = $entry.sourceArchive
        if ([string] $sourceArchive.revision -cne [string] $entry.revision) {
            throw "Source archive revision must match dependency revision '$($entry.revision)'."
        }

        if ($sourceArchive.sha256Status -cne "verified" -or
            $sourceArchive.sha256Provenance -cne "locally_verified") {
            throw "Source archive for '$Dependency' is not locally hash-verified."
        }

        $expectedSourceHash = ([string] $sourceArchive.sha256).ToUpperInvariant()
        if ($expectedSourceHash -cnotmatch "^[0-9A-F]{64}$") {
            throw "Source archive for '$Dependency' has an invalid SHA-256 value."
        }

        $sourceArchiveFileName = [string] $sourceArchive.archiveFileName
        if ([string]::IsNullOrWhiteSpace($sourceArchiveFileName) -or
            $sourceArchiveFileName -ne [System.IO.Path]::GetFileName($sourceArchiveFileName)) {
            throw "Source archive for '$Dependency' has no safe archive file name."
        }

        $temporarySourceArchive = Join-Path $temporaryRoot $sourceArchiveFileName
        if ([string]::IsNullOrWhiteSpace($SourceArchivePath)) {
            $sourceUri = [System.Uri]::new([string] $sourceArchive.downloadUrl)
            if (-not $sourceUri.IsAbsoluteUri -or $sourceUri.Scheme -cne "https") {
                throw "Source archive for '$Dependency' must use an absolute HTTPS URL."
            }

            if (-not $sourceUri.AbsoluteUri.Contains(
                [string] $entry.revision,
                [System.StringComparison]::Ordinal
            )) {
                throw "Source archive URL for '$Dependency' is not pinned to revision '$($entry.revision)'."
            }

            Write-Host "Downloading pinned source archive for $Dependency from $sourceUri"
            Invoke-WebRequest -Uri $sourceUri -OutFile $temporarySourceArchive
        }
        else {
            $resolvedSourceArchivePath = Get-FullPath `
                -Path $SourceArchivePath `
                -BasePath (Get-Location).Path
            if (-not (Test-Path -LiteralPath $resolvedSourceArchivePath -PathType Leaf)) {
                throw "Local source archive was not found: '$resolvedSourceArchivePath'."
            }

            Copy-Item -LiteralPath $resolvedSourceArchivePath -Destination $temporarySourceArchive
        }

        $actualSourceSize = (Get-Item -LiteralPath $temporarySourceArchive).Length
        if ($actualSourceSize -ne [long] $sourceArchive.sizeBytes) {
            throw "Size mismatch for source archive '$Dependency'. Expected '$($sourceArchive.sizeBytes)', found '$actualSourceSize'."
        }

        $actualSourceHash = (
            Get-FileHash -LiteralPath $temporarySourceArchive -Algorithm SHA256
        ).Hash.ToUpperInvariant()
        if ($actualSourceHash -cne $expectedSourceHash) {
            throw "SHA-256 mismatch for source archive '$Dependency'. Expected '$expectedSourceHash', found '$actualSourceHash'."
        }

        $sourceDestination = Get-FullPath `
            -Path ([string] $sourceArchive.destination) `
            -BasePath $temporaryPayload
        Assert-ChildPath `
            -Parent $temporaryPayload `
            -Child $sourceDestination `
            -Description "Source archive destination"
        Expand-VerifiedZip `
            -Path $temporarySourceArchive `
            -Destination $sourceDestination `
            -ExpectedEntries @($sourceArchive.expectedArchiveEntries) `
            -ExpectedEntriesOnly

        $verifiedSourceEntryRecords = @()
        foreach ($verifiedEntry in $sourceArchive.verifiedEntries) {
            $verifiedSourcePath = Get-FullPath `
                -Path ([string] $verifiedEntry.path) `
                -BasePath $sourceDestination
            Assert-ChildPath `
                -Parent $sourceDestination `
                -Child $verifiedSourcePath `
                -Description "Verified source archive entry"

            if (-not (Test-Path -LiteralPath $verifiedSourcePath -PathType Leaf)) {
                throw "Verified source archive entry is missing: '$($verifiedEntry.path)'."
            }

            $expectedSourceEntryHash = ([string] $verifiedEntry.sha256).ToUpperInvariant()
            if ($expectedSourceEntryHash -cnotmatch "^[0-9A-F]{64}$") {
                throw "Verified source archive entry '$($verifiedEntry.path)' has an invalid SHA-256 value."
            }

            $actualSourceEntryHash = (
                Get-FileHash -LiteralPath $verifiedSourcePath -Algorithm SHA256
            ).Hash.ToUpperInvariant()
            if ($actualSourceEntryHash -cne $expectedSourceEntryHash) {
                throw "SHA-256 mismatch for source archive entry '$($verifiedEntry.path)'. Expected '$expectedSourceEntryHash', found '$actualSourceEntryHash'."
            }

            $verifiedSourceEntryRecords += [ordered]@{
                path = [string] $verifiedEntry.path
                sha256 = $actualSourceEntryHash
            }
        }

        $sourceArchiveRecord = [ordered]@{
            revision = [string] $sourceArchive.revision
            sourceUrl = [string] $sourceArchive.downloadUrl
            archiveFileName = $sourceArchiveFileName
            sha256 = $actualSourceHash
            sizeBytes = $actualSourceSize
            root = [string] $sourceArchive.root
            destination = [string] $sourceArchive.destination
            verifiedEntries = @($verifiedSourceEntryRecords)
        }
    }
    elseif (-not [string]::IsNullOrWhiteSpace($SourceArchivePath)) {
        throw "Dependency '$Dependency' does not define a source archive."
    }

    $record = [ordered]@{
        manifestSchemaVersion = $manifest.schemaVersion
        dependencyId = $entry.id
        version = $entry.version
        releaseTag = if ($entry.PSObject.Properties.Name -contains "releaseTag") {
            $entry.releaseTag
        }
        else {
            $null
        }
        revision = if ($entry.PSObject.Properties.Name -contains "revision") {
            $entry.revision
        }
        else {
            $null
        }
        sourceUrl = if ([string]::IsNullOrWhiteSpace([string] $entry.downloadUrl)) {
            $null
        }
        else {
            [string] $entry.downloadUrl
        }
        archiveFileName = $archiveFileName
        sha256 = $actualHash
        sha256Provenance = $entry.sha256Provenance
        verifiedArchiveEntries = @($verifiedArchiveEntryRecords)
        sourceArchive = $sourceArchiveRecord
        license = $entry.license.spdx
    }
    $record | ConvertTo-Json -Depth 4 |
        Set-Content -LiteralPath (Join-Path $temporaryPayload "acquisition-record.json") -Encoding utf8NoBOM

    $finalParent = [System.IO.Path]::GetDirectoryName($finalPath)
    if ([string]::IsNullOrEmpty($finalParent)) {
        throw "Dependency destination has no safe parent directory."
    }

    [System.IO.Directory]::CreateDirectory($finalParent) | Out-Null
    Move-Item -LiteralPath $temporaryPayload -Destination $finalPath

    Write-Host "Acquired '$Dependency' into '$finalPath'."
}
finally {
    if (Test-Path -LiteralPath $temporaryRoot) {
        Remove-Item -LiteralPath $temporaryRoot -Recurse -Force
    }
}
