#Requires -Version 7.0

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string] $PackagePath,

    [string] $ManifestPath = (Join-Path $PSScriptRoot "..\third_party\dependencies.json")
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$requiredPeRootFiles = @(
    "HaulCue.exe",
    "HaulCue.dll",
    "HaulCue.Core.dll",
    "HaulCue.Telemetry.dll",
    "hostfxr.dll",
    "hostpolicy.dll",
    "coreclr.dll",
    "clrjit.dll",
    "System.Private.CoreLib.dll",
    "System.Windows.Forms.dll"
)
$requiredSelfContainedRootFiles = @(
    "HaulCue.deps.json",
    "HaulCue.runtimeconfig.json"
) + $requiredPeRootFiles
$maximumWindowsExtendedPathLength = 32767
$minimumDestinationPathReserve = 1024
$maximumPackageRelativePathLength = $maximumWindowsExtendedPathLength -
    $minimumDestinationPathReserve - 1
$maximumPackagePathDepth = 128

function Get-StreamSha256 {
    param(
        [Parameter(Mandatory = $true)]
        [System.IO.Stream] $Stream
    )

    $algorithm = [System.Security.Cryptography.SHA256]::Create()
    try {
        return [System.Convert]::ToHexString($algorithm.ComputeHash($Stream))
    }
    finally {
        $algorithm.Dispose()
    }
}

function Assert-SelfContainedRuntimeConfiguration {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Json,

        [Parameter(Mandatory = $true)]
        [string] $Description
    )

    try {
        $configuration = $Json | ConvertFrom-Json
    }
    catch {
        throw "Package runtime configuration is invalid JSON: '$Description'."
    }

    if (-not ($configuration.PSObject.Properties.Name -contains "runtimeOptions")) {
        throw "Package runtime configuration has no runtime options: '$Description'."
    }

    $runtimeOptions = $configuration.runtimeOptions
    $runtimePropertyNames = @($runtimeOptions.PSObject.Properties.Name)
    if ($runtimePropertyNames -contains "framework" -or
        $runtimePropertyNames -contains "frameworks" -or
        -not ($runtimePropertyNames -contains "includedFrameworks")) {
        throw "Package runtime configuration is not self-contained: '$Description'."
    }

    if ([string] $runtimeOptions.tfm -cne "net10.0") {
        throw "Package runtime configuration has an unexpected target framework: '$Description'."
    }

    $includedFrameworks = @($runtimeOptions.includedFrameworks)
    foreach ($requiredFramework in @(
        "Microsoft.NETCore.App",
        "Microsoft.WindowsDesktop.App"
    )) {
        $matches = @($includedFrameworks | Where-Object {
            [string] $_.name -ceq $requiredFramework -and
            [string] $_.version -cmatch '^10\.0\.[0-9]+$'
        })
        if ($matches.Count -ne 1) {
            throw "Package runtime configuration does not include '$requiredFramework' 10.0.x: '$Description'."
        }
    }
}

function Assert-SelfContainedDependencyManifest {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Json,

        [Parameter(Mandatory = $true)]
        [string] $Description,

        [Parameter(Mandatory = $true)]
        [object[]] $Entries
    )

    try {
        $manifest = $Json | ConvertFrom-Json
    }
    catch {
        throw "Package dependency manifest is invalid JSON: '$Description'."
    }

    if (-not ($manifest.PSObject.Properties.Name -contains "runtimeTarget") -or
        [string] $manifest.runtimeTarget.name -cne ".NETCoreApp,Version=v10.0/win-x64") {
        throw "Package dependency manifest does not target self-contained win-x64: '$Description'."
    }
    if (-not ($manifest.PSObject.Properties.Name -contains "libraries")) {
        throw "Package dependency manifest has no runtime libraries: '$Description'."
    }
    $libraryNames = @($manifest.libraries.PSObject.Properties.Name)
    foreach ($requiredRuntimePack in @(
        "Microsoft.NETCore.App.Runtime.win-x64",
        "Microsoft.WindowsDesktop.App.Runtime.win-x64"
    )) {
        $matches = @($libraryNames | Where-Object {
            $_ -cmatch "^runtimepack\.$([System.Text.RegularExpressions.Regex]::Escape($requiredRuntimePack))/10\.0\.[0-9]+$"
        })
        if ($matches.Count -ne 1) {
            throw "Package dependency manifest does not include '$requiredRuntimePack' 10.0.x: '$Description'."
        }
    }

    if (-not ($manifest.PSObject.Properties.Name -contains "targets")) {
        throw "Package dependency manifest has no runtime targets: '$Description'."
    }

    $runtimeTargetName = [string] $manifest.runtimeTarget.name
    $runtimeTargetProperty = $manifest.targets.PSObject.Properties[$runtimeTargetName]
    if ($null -eq $runtimeTargetProperty) {
        throw "Package dependency manifest does not define its active runtime target '$runtimeTargetName': '$Description'."
    }

    $declaredAssets = [System.Collections.Generic.HashSet[string]]::new(
        [System.StringComparer]::Ordinal
    )
    $nativeAssets = [System.Collections.Generic.HashSet[string]]::new(
        [System.StringComparer]::Ordinal
    )
    foreach ($library in $runtimeTargetProperty.Value.PSObject.Properties) {
        foreach ($assetGroupName in @("runtime", "native")) {
            $assetGroup = $library.Value.PSObject.Properties[$assetGroupName]
            if ($null -eq $assetGroup) {
                continue
            }

            foreach ($asset in $assetGroup.Value.PSObject.Properties) {
                $normalizedAssetPath = ([string] $asset.Name).Replace("\", "/")
                $assetSegments = @($normalizedAssetPath.Split("/"))
                if ([string]::IsNullOrWhiteSpace($normalizedAssetPath) -or
                    [System.IO.Path]::IsPathRooted($normalizedAssetPath) -or
                    $assetSegments -contains "" -or
                    $assetSegments -contains "." -or
                    $assetSegments -contains "..") {
                    throw "Package dependency manifest declares an invalid $assetGroupName asset path '$normalizedAssetPath': '$Description'."
                }

                $declaredAssets.Add($normalizedAssetPath) | Out-Null
                if ($assetGroupName -ceq "native") {
                    $nativeAssets.Add($normalizedAssetPath) | Out-Null
                }
            }
        }
    }

    if ($declaredAssets.Count -lt 1) {
        throw "Package dependency manifest declares no runtime or native assets: '$Description'."
    }

    foreach ($declaredAsset in $declaredAssets) {
        $matches = @($Entries | Where-Object {
            [string] $_.Path -ceq $declaredAsset
        })
        if ($matches.Count -ne 1) {
            throw "Package must contain exactly one declared runtime asset '$declaredAsset': '$Description'."
        }
        if ([long] $matches[0].Length -le 0) {
            throw "Declared runtime asset '$declaredAsset' is empty: '$Description'."
        }
    }

    return [pscustomobject]@{
        NativeAssets = [string[]] @($nativeAssets)
    }
}

function Assert-RequiredSelfContainedPayload {
    param(
        [Parameter(Mandatory = $true)]
        [object[]] $Entries,

        [Parameter(Mandatory = $true)]
        [string] $Description
    )

    foreach ($requiredFile in $requiredSelfContainedRootFiles) {
        $matches = @($Entries | Where-Object { [string] $_.Path -ceq $requiredFile })
        if ($matches.Count -ne 1) {
            throw "Package must contain exactly one required root file '$requiredFile': '$Description'."
        }
        if ([long] $matches[0].Length -le 0) {
            throw "Required package root file '$requiredFile' is empty: '$Description'."
        }
    }
}

function Assert-PeSignature {
    param(
        [Parameter(Mandatory = $true)]
        [System.IO.Stream] $Stream,

        [Parameter(Mandatory = $true)]
        [string] $Description
    )

    $inspectionStream = $Stream
    $buffer = $null
    if (-not $Stream.CanSeek) {
        $buffer = [System.IO.MemoryStream]::new()
        $Stream.CopyTo($buffer)
        $buffer.Position = 0
        $inspectionStream = $buffer
    }

    $reader = $null
    $isValidX64Pe = $false
    try {
        $reader = [System.Reflection.PortableExecutable.PEReader]::new(
            $inspectionStream,
            [System.Reflection.PortableExecutable.PEStreamOptions]::LeaveOpen
        )
        $isValidX64Pe = $null -ne $reader.PEHeaders.PEHeader -and
            $reader.PEHeaders.CoffHeader.Machine -eq
                [System.Reflection.PortableExecutable.Machine]::Amd64
    }
    catch {
        $isValidX64Pe = $false
    }
    finally {
        if ($null -ne $reader) {
            $reader.Dispose()
        }
        if ($null -ne $buffer) {
            $buffer.Dispose()
        }
    }

    if (-not $isValidX64Pe) {
        throw "Required package executable is not a valid x64 PE image: '$Description'."
    }
}

function Assert-SafePackageEntryPath {
    param(
        [Parameter(Mandatory = $true)]
        [string] $RelativePath,

        [switch] $Directory
    )

    $normalizedPath = $RelativePath.Replace("\", "/")
    $pathToInspect = $normalizedPath
    if ($Directory) {
        if (-not $normalizedPath.EndsWith("/", [System.StringComparison]::Ordinal)) {
            throw "Package contains unsafe package entry path '$normalizedPath'."
        }
        $pathToInspect = $normalizedPath.Substring(0, $normalizedPath.Length - 1)
    }
    elseif ($normalizedPath.EndsWith("/", [System.StringComparison]::Ordinal)) {
        throw "Package contains unsafe package entry path '$normalizedPath'."
    }

    $pathSegments = @($pathToInspect.Split("/"))
    $invalidFileNameCharacters = [System.IO.Path]::GetInvalidFileNameChars()
    $hasUnsafeSegment = $false
    foreach ($segment in $pathSegments) {
        $deviceBaseName = @($segment -split '\.', 2)[0].TrimEnd(
            [char[]] @(" ", ".")
        )
        if ([string]::IsNullOrWhiteSpace($segment) -or
            $segment -ceq "." -or
            $segment -ceq ".." -or
            $segment.EndsWith(" ", [System.StringComparison]::Ordinal) -or
            $segment.EndsWith(".", [System.StringComparison]::Ordinal) -or
            $segment.Length -gt 255 -or
            $segment.IndexOfAny($invalidFileNameCharacters) -ge 0 -or
            $deviceBaseName -imatch '^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[1-9¹²³]|LPT[1-9¹²³])$') {
            $hasUnsafeSegment = $true
            break
        }
    }

    if ([string]::IsNullOrWhiteSpace($pathToInspect) -or
        [System.IO.Path]::IsPathRooted($normalizedPath) -or
        $pathToInspect.Length -gt $maximumPackageRelativePathLength -or
        $pathSegments.Count -gt $maximumPackagePathDepth -or
        $hasUnsafeSegment) {
        throw "Package contains unsafe package entry path '$normalizedPath'."
    }
}

function Assert-AllowedPackageEntry {
    param(
        [Parameter(Mandatory = $true)]
        [string] $RelativePath,

        [string] $Sha256 = "",

        [Parameter(Mandatory = $true)]
        [string[]] $ForbiddenPatterns,

        [Parameter(Mandatory = $true)]
        [System.Collections.Generic.HashSet[string]] $ForbiddenHashes,

        [switch] $Directory
    )

    $normalizedPath = $RelativePath.Replace("\", "/")
    Assert-SafePackageEntryPath -RelativePath $normalizedPath -Directory:$Directory

    foreach ($pattern in $ForbiddenPatterns) {
        if ($normalizedPath -like $pattern) {
            throw "Package entry '$normalizedPath' matches forbidden spike-only path '$pattern'."
        }
    }

    if (-not $Directory -and $ForbiddenHashes.Contains($Sha256)) {
        throw "Package entry '$normalizedPath' matches forbidden spike-only hash '$Sha256'."
    }
}

$resolvedManifestPath = [System.IO.Path]::GetFullPath($ManifestPath)
if (-not (Test-Path -LiteralPath $resolvedManifestPath -PathType Leaf)) {
    throw "Third-party manifest is missing: '$resolvedManifestPath'."
}

$manifest = Get-Content -LiteralPath $resolvedManifestPath -Raw | ConvertFrom-Json
$spikeOnlyDependencies = @($manifest.dependencies | Where-Object {
    $_.purpose -ceq "spike-only"
})
if ($spikeOnlyDependencies.Count -lt 1) {
    throw "Package exclusion cannot run without a spike-only dependency definition."
}

$forbiddenHashes = [System.Collections.Generic.HashSet[string]]::new(
    [System.StringComparer]::OrdinalIgnoreCase
)
$forbiddenPatterns = [System.Collections.Generic.List[string]]::new()

foreach ($dependency in $spikeOnlyDependencies) {
    if ($dependency.sha256Status -cne "verified" -or
        [string] $dependency.sha256 -cnotmatch '^[0-9A-F]{64}$') {
        throw "Package exclusion cannot run with an unverified spike-only archive hash."
    }

    $forbiddenHashes.Add([string] $dependency.sha256) | Out-Null
    $forbiddenHashes.Add([string] $dependency.license.sha256) | Out-Null

    if (-not ($dependency.PSObject.Properties.Name -contains "verifiedArchiveEntries") -or
        @($dependency.verifiedArchiveEntries).Count -lt 1) {
        throw "Package exclusion cannot run without verified spike-only payload hashes."
    }

    foreach ($verifiedEntry in $dependency.verifiedArchiveEntries) {
        if ([string] $verifiedEntry.sha256 -cnotmatch '^[0-9A-F]{64}$') {
            throw "Package exclusion cannot run with an invalid spike-only payload hash."
        }

        $forbiddenHashes.Add([string] $verifiedEntry.sha256) | Out-Null
    }

    if ($dependency.PSObject.Properties.Name -contains "sourceArchive") {
        if ($dependency.sourceArchive.sha256Status -cne "verified" -or
            [string] $dependency.sourceArchive.sha256 -cnotmatch '^[0-9A-F]{64}$') {
            throw "Package exclusion cannot run with an unverified spike-only source hash."
        }

        $forbiddenHashes.Add([string] $dependency.sourceArchive.sha256) | Out-Null

        if (-not ($dependency.sourceArchive.PSObject.Properties.Name -contains "verifiedEntries") -or
            @($dependency.sourceArchive.verifiedEntries).Count -lt 1) {
            throw "Package exclusion cannot run without verified spike-only source payload hashes."
        }

        foreach ($verifiedSourceEntry in $dependency.sourceArchive.verifiedEntries) {
            if ([string] $verifiedSourceEntry.sha256 -cnotmatch '^[0-9A-F]{64}$') {
                throw "Package exclusion cannot run with an invalid spike-only source payload hash."
            }

            $forbiddenHashes.Add([string] $verifiedSourceEntry.sha256) | Out-Null
        }
    }

    if (-not ($dependency.PSObject.Properties.Name -contains "packageExclusionPatterns") -or
        @($dependency.packageExclusionPatterns).Count -lt 1) {
        throw "Package exclusion cannot run without spike-only path patterns."
    }

    foreach ($pattern in $dependency.packageExclusionPatterns) {
        $forbiddenPatterns.Add([string] $pattern)
    }
}

$resolvedPackagePath = [System.IO.Path]::GetFullPath($PackagePath)
if (Test-Path -LiteralPath $resolvedPackagePath -PathType Container) {
    $runtimeConfigPath = Join-Path $resolvedPackagePath "HaulCue.runtimeconfig.json"
    if (-not (Test-Path -LiteralPath $runtimeConfigPath -PathType Leaf)) {
        throw "Package runtime configuration is missing: '$runtimeConfigPath'."
    }

    Assert-SelfContainedRuntimeConfiguration `
        -Json (Get-Content -LiteralPath $runtimeConfigPath -Raw) `
        -Description $runtimeConfigPath

    $packageRootPrefix = $resolvedPackagePath.TrimEnd(
        [System.IO.Path]::DirectorySeparatorChar,
        [System.IO.Path]::AltDirectorySeparatorChar
    ) + [System.IO.Path]::DirectorySeparatorChar

    $packageEntries = [System.Collections.Generic.List[object]]::new()
    foreach ($file in Get-ChildItem -LiteralPath $resolvedPackagePath -File -Recurse -Force) {
        if (-not $file.FullName.StartsWith(
            $packageRootPrefix,
            [System.StringComparison]::OrdinalIgnoreCase
        )) {
            throw "Package entry escapes the package root: '$($file.FullName)'."
        }

        $relativePath = $file.FullName.Substring($packageRootPrefix.Length)
        $packageEntries.Add([pscustomobject]@{
            Path = $relativePath.Replace("\", "/")
            Length = $file.Length
        })
        $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        Assert-AllowedPackageEntry `
            -RelativePath $relativePath `
            -Sha256 $hash `
            -ForbiddenPatterns $forbiddenPatterns.ToArray() `
            -ForbiddenHashes $forbiddenHashes
    }

    Assert-RequiredSelfContainedPayload `
        -Entries $packageEntries.ToArray() `
        -Description $resolvedPackagePath

    $dependencyManifestPath = Join-Path $resolvedPackagePath "HaulCue.deps.json"
    $dependencyContract = Assert-SelfContainedDependencyManifest `
        -Json (Get-Content -LiteralPath $dependencyManifestPath -Raw) `
        -Description $dependencyManifestPath `
        -Entries $packageEntries.ToArray()

    foreach ($nativeAsset in $dependencyContract.NativeAssets) {
        $nativeAssetPath = Join-Path $resolvedPackagePath $nativeAsset
        $nativeAssetStream = [System.IO.File]::OpenRead($nativeAssetPath)
        try {
            Assert-PeSignature `
                -Stream $nativeAssetStream `
                -Description $nativeAssetPath
        }
        finally {
            $nativeAssetStream.Dispose()
        }
    }

    foreach ($peFile in $requiredPeRootFiles) {
        $pePath = Join-Path $resolvedPackagePath $peFile
        $peStream = [System.IO.File]::OpenRead($pePath)
        try {
            Assert-PeSignature -Stream $peStream -Description $pePath
        }
        finally {
            $peStream.Dispose()
        }
    }
}
elseif (Test-Path -LiteralPath $resolvedPackagePath -PathType Leaf) {
    if (([System.IO.Path]::GetExtension($resolvedPackagePath)) -ieq ".zip") {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $archive = [System.IO.Compression.ZipFile]::OpenRead($resolvedPackagePath)
        try {
            $runtimeConfigEntries = @($archive.Entries | Where-Object {
                $_.FullName.Replace("\", "/") -ceq "HaulCue.runtimeconfig.json"
            })
            if ($runtimeConfigEntries.Count -ne 1) {
                throw "Package ZIP must contain exactly one root HaulCue.runtimeconfig.json."
            }

            $runtimeConfigStream = $runtimeConfigEntries[0].Open()
            try {
                $reader = [System.IO.StreamReader]::new(
                    $runtimeConfigStream,
                    [System.Text.UTF8Encoding]::new($false),
                    $true,
                    1024,
                    $true
                )
                try {
                    $runtimeConfigJson = $reader.ReadToEnd()
                }
                finally {
                    $reader.Dispose()
                }
            }
            finally {
                $runtimeConfigStream.Dispose()
            }

            Assert-SelfContainedRuntimeConfiguration `
                -Json $runtimeConfigJson `
                -Description $resolvedPackagePath

            $packageEntries = [System.Collections.Generic.List[object]]::new()
            $seenWindowsPaths = [System.Collections.Generic.HashSet[string]]::new(
                [System.StringComparer]::OrdinalIgnoreCase
            )
            $seenWindowsFilePaths = [System.Collections.Generic.HashSet[string]]::new(
                [System.StringComparer]::OrdinalIgnoreCase
            )
            foreach ($entry in $archive.Entries) {
                $isDirectory = [string]::IsNullOrEmpty($entry.Name)
                Assert-SafePackageEntryPath `
                    -RelativePath $entry.FullName `
                    -Directory:$isDirectory

                $normalizedEntryPath = $entry.FullName.Replace("\", "/")
                $windowsTargetPath = $normalizedEntryPath.TrimEnd("/")
                if (-not $seenWindowsPaths.Add($windowsTargetPath)) {
                    throw "Package contains colliding package entry path '$normalizedEntryPath'."
                }

                $targetSegments = @($windowsTargetPath.Split("/"))
                for ($segmentCount = 1; $segmentCount -lt $targetSegments.Count; $segmentCount++) {
                    $ancestorPath = [string]::Join(
                        "/",
                        $targetSegments[0..($segmentCount - 1)]
                    )
                    if ($seenWindowsFilePaths.Contains($ancestorPath)) {
                        throw "Package contains colliding package entry path '$normalizedEntryPath'."
                    }
                }

                if (-not $isDirectory) {
                    $descendantPrefix = $windowsTargetPath + "/"
                    $hasExistingDescendant = $false
                    foreach ($seenPath in $seenWindowsPaths) {
                        if ($seenPath.StartsWith(
                            $descendantPrefix,
                            [System.StringComparison]::OrdinalIgnoreCase
                        )) {
                            $hasExistingDescendant = $true
                            break
                        }
                    }
                    if ($hasExistingDescendant) {
                        throw "Package contains colliding package entry path '$normalizedEntryPath'."
                    }
                    $seenWindowsFilePaths.Add($windowsTargetPath) | Out-Null
                }

                if ($isDirectory) {
                    Assert-AllowedPackageEntry `
                        -RelativePath $entry.FullName `
                        -ForbiddenPatterns $forbiddenPatterns.ToArray() `
                        -ForbiddenHashes $forbiddenHashes `
                        -Directory
                    continue
                }

                $packageEntries.Add([pscustomobject]@{
                    Path = $entry.FullName.Replace("\", "/")
                    Length = $entry.Length
                })

                $stream = $entry.Open()
                try {
                    $hash = Get-StreamSha256 -Stream $stream
                }
                finally {
                    $stream.Dispose()
                }

                Assert-AllowedPackageEntry `
                    -RelativePath $entry.FullName `
                    -Sha256 $hash `
                    -ForbiddenPatterns $forbiddenPatterns.ToArray() `
                    -ForbiddenHashes $forbiddenHashes
            }

            Assert-RequiredSelfContainedPayload `
                -Entries $packageEntries.ToArray() `
                -Description $resolvedPackagePath

            $dependencyEntries = @($archive.Entries | Where-Object {
                $_.FullName.Replace("\", "/") -ceq "HaulCue.deps.json"
            })
            $dependencyStream = $dependencyEntries[0].Open()
            try {
                $dependencyReader = [System.IO.StreamReader]::new(
                    $dependencyStream,
                    [System.Text.UTF8Encoding]::new($false),
                    $true,
                    1024,
                    $true
                )
                try {
                    $dependencyJson = $dependencyReader.ReadToEnd()
                }
                finally {
                    $dependencyReader.Dispose()
                }
            }
            finally {
                $dependencyStream.Dispose()
            }
            $dependencyContract = Assert-SelfContainedDependencyManifest `
                -Json $dependencyJson `
                -Description $resolvedPackagePath `
                -Entries $packageEntries.ToArray()

            foreach ($nativeAsset in $dependencyContract.NativeAssets) {
                $nativeAssetEntry = @($archive.Entries | Where-Object {
                    $_.FullName.Replace("\", "/") -ceq $nativeAsset
                })[0]
                $nativeAssetStream = $nativeAssetEntry.Open()
                try {
                    Assert-PeSignature `
                        -Stream $nativeAssetStream `
                        -Description "$resolvedPackagePath::$nativeAsset"
                }
                finally {
                    $nativeAssetStream.Dispose()
                }
            }

            foreach ($peFile in $requiredPeRootFiles) {
                $peEntry = @($archive.Entries | Where-Object {
                    $_.FullName.Replace("\", "/") -ceq $peFile
                })[0]
                $peStream = $peEntry.Open()
                try {
                    Assert-PeSignature `
                        -Stream $peStream `
                        -Description "$resolvedPackagePath::$peFile"
                }
                finally {
                    $peStream.Dispose()
                }
            }
        }
        finally {
            $archive.Dispose()
        }
    }
    else {
        $hash = (Get-FileHash -LiteralPath $resolvedPackagePath -Algorithm SHA256).Hash
        Assert-AllowedPackageEntry `
            -RelativePath ([System.IO.Path]::GetFileName($resolvedPackagePath)) `
            -Sha256 $hash `
            -ForbiddenPatterns $forbiddenPatterns.ToArray() `
            -ForbiddenHashes $forbiddenHashes
    }
}
else {
    throw "Package path does not exist: '$resolvedPackagePath'."
}

Write-Host "Package contains no pinned spike-only artifact paths or hashes: '$resolvedPackagePath'."
