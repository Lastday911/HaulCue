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

    $caught = $false
    try {
        & $Action
    }
    catch {
        $caught = $true
        if ($_.Exception.Message -notlike $Pattern) {
            throw
        }
    }

    if (-not $caught) {
        throw "Expected an error matching '$Pattern', but no error was raised."
    }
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

function Add-SyntheticSelfContainedPayload {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Directory
    )

    foreach ($peFile in @(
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
    )) {
        Copy-Item -LiteralPath (Join-Path $PSHOME "pwsh.exe") `
            -Destination (Join-Path $Directory $peFile) `
            -Force
    }

    $dependencyManifest = [ordered]@{
        runtimeTarget = [ordered]@{
            name = ".NETCoreApp,Version=v10.0/win-x64"
            signature = ""
        }
        libraries = [ordered]@{
            "HaulCue/1.0.0" = @{}
            "HaulCue.Core/1.0.0" = @{}
            "HaulCue.Telemetry/1.0.0" = @{}
            "runtimepack.Microsoft.NETCore.App.Runtime.win-x64/10.0.11" = @{}
            "runtimepack.Microsoft.WindowsDesktop.App.Runtime.win-x64/10.0.11" = @{}
        }
        targets = [ordered]@{
            ".NETCoreApp,Version=v10.0/win-x64" = [ordered]@{
                "HaulCue/1.0.0" = [ordered]@{
                    runtime = [ordered]@{
                        "HaulCue.dll" = @{}
                    }
                }
                "HaulCue.Core/1.0.0" = [ordered]@{
                    runtime = [ordered]@{
                        "HaulCue.Core.dll" = @{}
                    }
                }
                "HaulCue.Telemetry/1.0.0" = [ordered]@{
                    runtime = [ordered]@{
                        "HaulCue.Telemetry.dll" = @{}
                    }
                }
                "runtimepack.Microsoft.NETCore.App.Runtime.win-x64/10.0.11" = [ordered]@{
                    runtime = [ordered]@{
                        "System.Private.CoreLib.dll" = @{}
                    }
                    native = [ordered]@{
                        "coreclr.dll" = @{}
                        "clrjit.dll" = @{}
                        "hostfxr.dll" = @{}
                        "hostpolicy.dll" = @{}
                    }
                }
                "runtimepack.Microsoft.WindowsDesktop.App.Runtime.win-x64/10.0.11" = [ordered]@{
                    runtime = [ordered]@{
                        "System.Windows.Forms.dll" = @{}
                    }
                }
            }
        }
    } | ConvertTo-Json -Depth 5
    Set-Content -LiteralPath (Join-Path $Directory "HaulCue.deps.json") `
        -Value $dependencyManifest `
        -Encoding utf8NoBOM
}

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
$packageGate = Join-Path $repositoryRoot "scripts\Test-PackageContents.ps1"
$sourceManifestPath = Join-Path $repositoryRoot "third_party\dependencies.json"
$temporaryRoot = Join-Path ([System.IO.Path]::GetTempPath()) (
    "haulcue-package-gate-tests-" + [System.Guid]::NewGuid().ToString("N")
)
[System.IO.Directory]::CreateDirectory($temporaryRoot) | Out-Null

try {
    $forbiddenContent = "synthetic renamed RenCloud payload"
    $manifest = Get-Content -LiteralPath $sourceManifestPath -Raw | ConvertFrom-Json
    $rencloudEntry = $manifest.dependencies |
        Where-Object { $_.id -ceq "rencloud-scs-sdk-plugin" }
    $rencloudEntry.verifiedArchiveEntries[0].sha256 = Get-TextSha256 -Text $forbiddenContent
    $rencloudEntry.sourceArchive.verifiedEntries[0].sha256 = Get-TextSha256 `
        -Text "synthetic renamed RenCloud structure source"
    $manifestPath = Join-Path $temporaryRoot "manifest.json"
    $manifest | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $manifestPath -Encoding utf8NoBOM

    $safePackage = Join-Path $temporaryRoot "safe-package"
    [System.IO.Directory]::CreateDirectory($safePackage) | Out-Null
    Add-SyntheticSelfContainedPayload -Directory $safePackage
    $runtimeConfigPath = Join-Path $safePackage "HaulCue.runtimeconfig.json"
    $selfContainedRuntimeConfig = [ordered]@{
        runtimeOptions = [ordered]@{
            tfm = "net10.0"
            includedFrameworks = @(
                [ordered]@{
                    name = "Microsoft.NETCore.App"
                    version = "10.0.11"
                },
                [ordered]@{
                    name = "Microsoft.WindowsDesktop.App"
                    version = "10.0.11"
                }
            )
        }
    } | ConvertTo-Json -Depth 5
    Set-Content -LiteralPath $runtimeConfigPath `
        -Value $selfContainedRuntimeConfig `
        -Encoding utf8NoBOM
    & $packageGate -PackagePath $safePackage -ManifestPath $manifestPath

    $appHostPath = Join-Path $safePackage "HaulCue.exe"
    Remove-Item -LiteralPath $appHostPath
    Assert-ThrowsLike -Pattern "*required root file 'HaulCue.exe'*" -Action {
        & $packageGate -PackagePath $safePackage -ManifestPath $manifestPath
    }
    Copy-Item -LiteralPath (Join-Path $PSHOME "pwsh.exe") `
        -Destination $appHostPath

    $hostFxrPath = Join-Path $safePackage "hostfxr.dll"
    Remove-Item -LiteralPath $hostFxrPath
    Assert-ThrowsLike -Pattern "*required root file 'hostfxr.dll'*" -Action {
        & $packageGate -PackagePath $safePackage -ManifestPath $manifestPath
    }
    Copy-Item -LiteralPath (Join-Path $PSHOME "pwsh.exe") `
        -Destination $hostFxrPath

    Set-Content -LiteralPath $hostFxrPath `
        -Value "not a PE image" `
        -Encoding utf8NoBOM
    Assert-ThrowsLike -Pattern "*required package executable is not a valid x64 PE image*" -Action {
        & $packageGate -PackagePath $safePackage -ManifestPath $manifestPath
    }
    Copy-Item -LiteralPath (Join-Path $PSHOME "pwsh.exe") `
        -Destination $hostFxrPath `
        -Force

    $clrJitPath = Join-Path $safePackage "clrjit.dll"
    $dependencyManifestPath = Join-Path $safePackage "HaulCue.deps.json"
    Remove-Item -LiteralPath $clrJitPath
    $coupledMissingClrJitManifest = Get-Content `
        -LiteralPath $dependencyManifestPath `
        -Raw | ConvertFrom-Json
    $coupledMissingClrJitTarget = $coupledMissingClrJitManifest.targets.PSObject.Properties[
        ".NETCoreApp,Version=v10.0/win-x64"
    ].Value
    $coupledMissingClrJitRuntime = $coupledMissingClrJitTarget.PSObject.Properties[
        "runtimepack.Microsoft.NETCore.App.Runtime.win-x64/10.0.11"
    ].Value
    $coupledMissingClrJitRuntime.native.PSObject.Properties.Remove("clrjit.dll")
    $coupledMissingClrJitManifest | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $dependencyManifestPath -Encoding utf8NoBOM
    Assert-ThrowsLike -Pattern "*required root file 'clrjit.dll'*" -Action {
        & $packageGate -PackagePath $safePackage -ManifestPath $manifestPath
    }
    Add-SyntheticSelfContainedPayload -Directory $safePackage

    foreach ($requiredAssembly in @("HaulCue.Core.dll", "HaulCue.Telemetry.dll")) {
        $requiredAssemblyPath = Join-Path $safePackage $requiredAssembly
        Remove-Item -LiteralPath $requiredAssemblyPath
        $coupledMissingAssemblyManifest = Get-Content `
            -LiteralPath $dependencyManifestPath `
            -Raw | ConvertFrom-Json
        $coupledMissingAssemblyTarget = $coupledMissingAssemblyManifest.targets.PSObject.Properties[
            ".NETCoreApp,Version=v10.0/win-x64"
        ].Value
        $requiredAssemblyLibrary = [System.IO.Path]::GetFileNameWithoutExtension(
            $requiredAssembly
        ) + "/1.0.0"
        $coupledMissingAssemblyTarget.PSObject.Properties.Remove(
            $requiredAssemblyLibrary
        )
        $coupledMissingAssemblyManifest.libraries.PSObject.Properties.Remove(
            $requiredAssemblyLibrary
        )
        $coupledMissingAssemblyManifest | ConvertTo-Json -Depth 10 |
            Set-Content -LiteralPath $dependencyManifestPath -Encoding utf8NoBOM
        Assert-ThrowsLike -Pattern "*required root file '$requiredAssembly'*" -Action {
            & $packageGate -PackagePath $safePackage -ManifestPath $manifestPath
        }
        Add-SyntheticSelfContainedPayload -Directory $safePackage
    }

    $incompleteDependencyManifest = [ordered]@{
        runtimeTarget = [ordered]@{
            name = ".NETCoreApp,Version=v10.0/win-x64"
            signature = ""
        }
        libraries = [ordered]@{
            "runtimepack.Microsoft.NETCore.App.Runtime.win-x64/10.0.11" = @{}
        }
    } | ConvertTo-Json -Depth 5
    Set-Content -LiteralPath $dependencyManifestPath `
        -Value $incompleteDependencyManifest `
        -Encoding utf8NoBOM
    Assert-ThrowsLike -Pattern "*does not include 'Microsoft.WindowsDesktop.App.Runtime.win-x64' 10.0.x*" -Action {
        & $packageGate -PackagePath $safePackage -ManifestPath $manifestPath
    }
    Add-SyntheticSelfContainedPayload -Directory $safePackage

    $wrongRuntimeIdentifierManifest = [ordered]@{
        runtimeTarget = [ordered]@{
            name = ".NETCoreApp,Version=v10.0/win-arm64"
            signature = ""
        }
        libraries = [ordered]@{
            "runtimepack.Microsoft.NETCore.App.Runtime.win-x64/10.0.11" = @{}
            "runtimepack.Microsoft.WindowsDesktop.App.Runtime.win-x64/10.0.11" = @{}
        }
    } | ConvertTo-Json -Depth 5
    Set-Content -LiteralPath $dependencyManifestPath `
        -Value $wrongRuntimeIdentifierManifest `
        -Encoding utf8NoBOM
    Assert-ThrowsLike -Pattern "*does not target self-contained win-x64*" -Action {
        & $packageGate -PackagePath $safePackage -ManifestPath $manifestPath
    }
    Add-SyntheticSelfContainedPayload -Directory $safePackage

    $x86Executable = Join-Path $env:WINDIR "SysWOW64\notepad.exe"
    if (-not (Test-Path -LiteralPath $x86Executable -PathType Leaf)) {
        throw "Required x86 PE test fixture is unavailable: '$x86Executable'."
    }
    Copy-Item -LiteralPath $x86Executable -Destination $hostFxrPath -Force
    Assert-ThrowsLike -Pattern "*required package executable is not a valid x64 PE image*" -Action {
        & $packageGate -PackagePath $safePackage -ManifestPath $manifestPath
    }
    Copy-Item -LiteralPath (Join-Path $PSHOME "pwsh.exe") `
        -Destination $hostFxrPath `
        -Force

    Copy-Item -LiteralPath $x86Executable -Destination $clrJitPath -Force
    Assert-ThrowsLike -Pattern "*not a valid x64 PE image*clrjit.dll*" -Action {
        & $packageGate -PackagePath $safePackage -ManifestPath $manifestPath
    }
    Copy-Item -LiteralPath (Join-Path $PSHOME "pwsh.exe") `
        -Destination $clrJitPath `
        -Force

    $frameworkDependentRuntimeConfig = [ordered]@{
        runtimeOptions = [ordered]@{
            tfm = "net10.0"
            frameworks = @(
                [ordered]@{
                    name = "Microsoft.NETCore.App"
                    version = "10.0.0"
                },
                [ordered]@{
                    name = "Microsoft.WindowsDesktop.App"
                    version = "10.0.0"
                }
            )
        }
    } | ConvertTo-Json -Depth 5
    Set-Content -LiteralPath $runtimeConfigPath `
        -Value $frameworkDependentRuntimeConfig `
        -Encoding utf8NoBOM
    Assert-ThrowsLike -Pattern "*runtime configuration is not self-contained*" -Action {
        & $packageGate -PackagePath $safePackage -ManifestPath $manifestPath
    }
    Set-Content -LiteralPath $runtimeConfigPath `
        -Value $selfContainedRuntimeConfig `
        -Encoding utf8NoBOM

    $renamedPayload = Join-Path $safePackage "helper.bin"
    Set-Content -LiteralPath $renamedPayload -Value $forbiddenContent -NoNewline -Encoding utf8NoBOM
    Assert-ThrowsLike -Pattern "*matches forbidden spike-only hash*" -Action {
        & $packageGate -PackagePath $safePackage -ManifestPath $manifestPath
    }
    Remove-Item -LiteralPath $renamedPayload

    $renamedSource = Join-Path $safePackage "layout.dat"
    Set-Content -LiteralPath $renamedSource `
        -Value "synthetic renamed RenCloud structure source" `
        -NoNewline `
        -Encoding utf8NoBOM
    Assert-ThrowsLike -Pattern "*matches forbidden spike-only hash*" -Action {
        & $packageGate -PackagePath $safePackage -ManifestPath $manifestPath
    }
    Remove-Item -LiteralPath $renamedSource

    $markerDirectory = Join-Path $safePackage "RenCloud"
    [System.IO.Directory]::CreateDirectory($markerDirectory) | Out-Null
    Set-Content -LiteralPath (Join-Path $markerDirectory "renamed.txt") `
        -Value "synthetic marker fixture" -Encoding utf8NoBOM
    Assert-ThrowsLike -Pattern "*matches forbidden spike-only path*" -Action {
        & $packageGate -PackagePath $safePackage -ManifestPath $manifestPath
    }
    [System.IO.Directory]::Delete($markerDirectory, $true)

    Add-Type -AssemblyName System.IO.Compression.FileSystem

    $validZipSource = Join-Path $temporaryRoot "valid-zip-source"
    [System.IO.Directory]::CreateDirectory($validZipSource) | Out-Null
    Add-SyntheticSelfContainedPayload -Directory $validZipSource
    Set-Content -LiteralPath (Join-Path $validZipSource "HaulCue.runtimeconfig.json") `
        -Value $selfContainedRuntimeConfig `
        -Encoding utf8NoBOM
    $validPackageZip = Join-Path $temporaryRoot "valid-package.zip"
    [System.IO.Compression.ZipFile]::CreateFromDirectory($validZipSource, $validPackageZip)
    & $packageGate -PackagePath $validPackageZip -ManifestPath $manifestPath

    $missingCoreClrSource = Join-Path $temporaryRoot "missing-coreclr-source"
    [System.IO.Directory]::CreateDirectory($missingCoreClrSource) | Out-Null
    foreach ($fixtureFile in Get-ChildItem -LiteralPath $validZipSource -File) {
        Copy-Item -LiteralPath $fixtureFile.FullName -Destination $missingCoreClrSource
    }
    Remove-Item -LiteralPath (Join-Path $missingCoreClrSource "coreclr.dll")
    $missingCoreClrZip = Join-Path $temporaryRoot "missing-coreclr.zip"
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $missingCoreClrSource,
        $missingCoreClrZip
    )
    Assert-ThrowsLike -Pattern "*required root file 'coreclr.dll'*" -Action {
        & $packageGate -PackagePath $missingCoreClrZip -ManifestPath $manifestPath
    }

    $coupledMissingClrJitSource = Join-Path $temporaryRoot "coupled-missing-clrjit-source"
    [System.IO.Directory]::CreateDirectory($coupledMissingClrJitSource) | Out-Null
    foreach ($fixtureFile in Get-ChildItem -LiteralPath $validZipSource -File) {
        Copy-Item -LiteralPath $fixtureFile.FullName -Destination $coupledMissingClrJitSource
    }
    $coupledMissingClrJitPath = Join-Path $coupledMissingClrJitSource "clrjit.dll"
    Remove-Item -LiteralPath $coupledMissingClrJitPath
    $coupledMissingClrJitManifestPath = Join-Path `
        $coupledMissingClrJitSource `
        "HaulCue.deps.json"
    $coupledMissingClrJitManifest = Get-Content `
        -LiteralPath $coupledMissingClrJitManifestPath `
        -Raw | ConvertFrom-Json
    $coupledMissingClrJitTarget = $coupledMissingClrJitManifest.targets.PSObject.Properties[
        ".NETCoreApp,Version=v10.0/win-x64"
    ].Value
    $coupledMissingClrJitRuntime = $coupledMissingClrJitTarget.PSObject.Properties[
        "runtimepack.Microsoft.NETCore.App.Runtime.win-x64/10.0.11"
    ].Value
    $coupledMissingClrJitRuntime.native.PSObject.Properties.Remove("clrjit.dll")
    $coupledMissingClrJitManifest | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $coupledMissingClrJitManifestPath -Encoding utf8NoBOM
    $coupledMissingClrJitZip = Join-Path $temporaryRoot "coupled-missing-clrjit.zip"
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $coupledMissingClrJitSource,
        $coupledMissingClrJitZip
    )
    Assert-ThrowsLike -Pattern "*required root file 'clrjit.dll'*" -Action {
        & $packageGate -PackagePath $coupledMissingClrJitZip -ManifestPath $manifestPath
    }

    foreach ($requiredAssembly in @("HaulCue.Core.dll", "HaulCue.Telemetry.dll")) {
        $assemblyStem = [System.IO.Path]::GetFileNameWithoutExtension($requiredAssembly)
        $coupledMissingAssemblySource = Join-Path `
            $temporaryRoot `
            ("coupled-missing-" + $assemblyStem.ToLowerInvariant() + "-source")
        [System.IO.Directory]::CreateDirectory($coupledMissingAssemblySource) | Out-Null
        foreach ($fixtureFile in Get-ChildItem -LiteralPath $validZipSource -File) {
            Copy-Item `
                -LiteralPath $fixtureFile.FullName `
                -Destination $coupledMissingAssemblySource
        }
        Remove-Item -LiteralPath (Join-Path $coupledMissingAssemblySource $requiredAssembly)
        $coupledMissingAssemblyManifestPath = Join-Path `
            $coupledMissingAssemblySource `
            "HaulCue.deps.json"
        $coupledMissingAssemblyManifest = Get-Content `
            -LiteralPath $coupledMissingAssemblyManifestPath `
            -Raw | ConvertFrom-Json
        $coupledMissingAssemblyTarget = $coupledMissingAssemblyManifest.targets.PSObject.Properties[
            ".NETCoreApp,Version=v10.0/win-x64"
        ].Value
        $requiredAssemblyLibrary = "$assemblyStem/1.0.0"
        $coupledMissingAssemblyTarget.PSObject.Properties.Remove(
            $requiredAssemblyLibrary
        )
        $coupledMissingAssemblyManifest.libraries.PSObject.Properties.Remove(
            $requiredAssemblyLibrary
        )
        $coupledMissingAssemblyManifest | ConvertTo-Json -Depth 10 |
            Set-Content `
                -LiteralPath $coupledMissingAssemblyManifestPath `
                -Encoding utf8NoBOM
        $coupledMissingAssemblyZip = Join-Path `
            $temporaryRoot `
            ("coupled-missing-" + $assemblyStem.ToLowerInvariant() + ".zip")
        [System.IO.Compression.ZipFile]::CreateFromDirectory(
            $coupledMissingAssemblySource,
            $coupledMissingAssemblyZip
        )
        Assert-ThrowsLike -Pattern "*required root file '$requiredAssembly'*" -Action {
            & $packageGate `
                -PackagePath $coupledMissingAssemblyZip `
                -ManifestPath $manifestPath
        }
    }

    $x86NativeSource = Join-Path $temporaryRoot "x86-native-source"
    [System.IO.Directory]::CreateDirectory($x86NativeSource) | Out-Null
    foreach ($fixtureFile in Get-ChildItem -LiteralPath $validZipSource -File) {
        Copy-Item -LiteralPath $fixtureFile.FullName -Destination $x86NativeSource
    }
    Copy-Item -LiteralPath $x86Executable `
        -Destination (Join-Path $x86NativeSource "clrjit.dll") `
        -Force
    $x86NativeZip = Join-Path $temporaryRoot "x86-native.zip"
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $x86NativeSource,
        $x86NativeZip
    )
    Assert-ThrowsLike -Pattern "*not a valid x64 PE image*clrjit.dll*" -Action {
        & $packageGate -PackagePath $x86NativeZip -ManifestPath $manifestPath
    }

    $missingRuntimeSource = Join-Path $temporaryRoot "missing-runtime-source"
    [System.IO.Directory]::CreateDirectory($missingRuntimeSource) | Out-Null
    Set-Content -LiteralPath (Join-Path $missingRuntimeSource "HaulCue.exe") `
        -Value "synthetic HaulCue package fixture" `
        -Encoding utf8NoBOM
    $missingRuntimeZip = Join-Path $temporaryRoot "missing-runtime.zip"
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $missingRuntimeSource,
        $missingRuntimeZip
    )
    Assert-ThrowsLike -Pattern "*must contain exactly one root HaulCue.runtimeconfig.json*" -Action {
        & $packageGate -PackagePath $missingRuntimeZip -ManifestPath $manifestPath
    }

    $frameworkDependentSource = Join-Path $temporaryRoot "framework-dependent-source"
    [System.IO.Directory]::CreateDirectory($frameworkDependentSource) | Out-Null
    Set-Content -LiteralPath (Join-Path $frameworkDependentSource "HaulCue.runtimeconfig.json") `
        -Value $frameworkDependentRuntimeConfig `
        -Encoding utf8NoBOM
    $frameworkDependentZip = Join-Path $temporaryRoot "framework-dependent.zip"
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $frameworkDependentSource,
        $frameworkDependentZip
    )
    Assert-ThrowsLike -Pattern "*runtime configuration is not self-contained*" -Action {
        & $packageGate -PackagePath $frameworkDependentZip -ManifestPath $manifestPath
    }

    $invalidRuntimeSource = Join-Path $temporaryRoot "invalid-runtime-source"
    [System.IO.Directory]::CreateDirectory($invalidRuntimeSource) | Out-Null
    Set-Content -LiteralPath (Join-Path $invalidRuntimeSource "HaulCue.runtimeconfig.json") `
        -Value "{ invalid runtime configuration" `
        -Encoding utf8NoBOM
    $invalidRuntimeZip = Join-Path $temporaryRoot "invalid-runtime.zip"
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $invalidRuntimeSource,
        $invalidRuntimeZip
    )
    Assert-ThrowsLike -Pattern "*runtime configuration is invalid JSON*" -Action {
        & $packageGate -PackagePath $invalidRuntimeZip -ManifestPath $manifestPath
    }

    $duplicateRuntimeZip = Join-Path $temporaryRoot "duplicate-runtime.zip"
    [System.IO.File]::Copy($validPackageZip, $duplicateRuntimeZip)
    $duplicateArchive = [System.IO.Compression.ZipFile]::Open(
        $duplicateRuntimeZip,
        [System.IO.Compression.ZipArchiveMode]::Update
    )
    try {
        $duplicateEntry = $duplicateArchive.CreateEntry("HaulCue.runtimeconfig.json")
        $duplicateStream = $duplicateEntry.Open()
        try {
            $duplicateWriter = [System.IO.StreamWriter]::new(
                $duplicateStream,
                [System.Text.UTF8Encoding]::new($false),
                1024,
                $true
            )
            try {
                $duplicateWriter.Write($selfContainedRuntimeConfig)
            }
            finally {
                $duplicateWriter.Dispose()
            }
        }
        finally {
            $duplicateStream.Dispose()
        }
    }
    finally {
        $duplicateArchive.Dispose()
    }
    Assert-ThrowsLike -Pattern "*must contain exactly one root HaulCue.runtimeconfig.json*" -Action {
        & $packageGate -PackagePath $duplicateRuntimeZip -ManifestPath $manifestPath
    }

    $traversalZip = Join-Path $temporaryRoot "traversal.zip"
    [System.IO.File]::Copy($validPackageZip, $traversalZip)
    $traversalArchive = [System.IO.Compression.ZipFile]::Open(
        $traversalZip,
        [System.IO.Compression.ZipArchiveMode]::Update
    )
    try {
        $traversalEntry = $traversalArchive.CreateEntry("../escape.txt")
        $traversalStream = $traversalEntry.Open()
        try {
            $traversalStream.WriteByte(1)
        }
        finally {
            $traversalStream.Dispose()
        }
    }
    finally {
        $traversalArchive.Dispose()
    }
    Assert-ThrowsLike -Pattern "*unsafe package entry path '../escape.txt'*" -Action {
        & $packageGate -PackagePath $traversalZip -ManifestPath $manifestPath
    }

    $caseCollisionZip = Join-Path $temporaryRoot "case-collision.zip"
    [System.IO.File]::Copy($validPackageZip, $caseCollisionZip)
    $caseCollisionArchive = [System.IO.Compression.ZipFile]::Open(
        $caseCollisionZip,
        [System.IO.Compression.ZipArchiveMode]::Update
    )
    try {
        $caseCollisionEntry = $caseCollisionArchive.CreateEntry("haulcue.exe")
        $caseCollisionStream = $caseCollisionEntry.Open()
        try {
            $caseCollisionStream.WriteByte(1)
        }
        finally {
            $caseCollisionStream.Dispose()
        }
    }
    finally {
        $caseCollisionArchive.Dispose()
    }
    Assert-ThrowsLike -Pattern "*colliding package entry path 'haulcue.exe'*" -Action {
        & $packageGate -PackagePath $caseCollisionZip -ManifestPath $manifestPath
    }

    $ancestorFileZip = Join-Path $temporaryRoot "ancestor-file.zip"
    [System.IO.File]::Copy($validPackageZip, $ancestorFileZip)
    $ancestorFileArchive = [System.IO.Compression.ZipFile]::Open(
        $ancestorFileZip,
        [System.IO.Compression.ZipArchiveMode]::Update
    )
    try {
        foreach ($entryName in @("docs", "docs/readme.txt")) {
            $ancestorEntry = $ancestorFileArchive.CreateEntry($entryName)
            $ancestorStream = $ancestorEntry.Open()
            try {
                $ancestorStream.WriteByte(1)
            }
            finally {
                $ancestorStream.Dispose()
            }
        }
    }
    finally {
        $ancestorFileArchive.Dispose()
    }
    Assert-ThrowsLike -Pattern "*colliding package entry path 'docs/readme.txt'*" -Action {
        & $packageGate -PackagePath $ancestorFileZip -ManifestPath $manifestPath
    }

    $descendantFirstZip = Join-Path $temporaryRoot "descendant-first.zip"
    [System.IO.File]::Copy($validPackageZip, $descendantFirstZip)
    $descendantFirstArchive = [System.IO.Compression.ZipFile]::Open(
        $descendantFirstZip,
        [System.IO.Compression.ZipArchiveMode]::Update
    )
    try {
        foreach ($entryName in @("assets/readme.txt", "assets")) {
            $descendantEntry = $descendantFirstArchive.CreateEntry($entryName)
            $descendantStream = $descendantEntry.Open()
            try {
                $descendantStream.WriteByte(1)
            }
            finally {
                $descendantStream.Dispose()
            }
        }
    }
    finally {
        $descendantFirstArchive.Dispose()
    }
    Assert-ThrowsLike -Pattern "*colliding package entry path 'assets'*" -Action {
        & $packageGate -PackagePath $descendantFirstZip -ManifestPath $manifestPath
    }

    $reservedNameZip = Join-Path $temporaryRoot "reserved-name.zip"
    [System.IO.File]::Copy($validPackageZip, $reservedNameZip)
    $reservedNameArchive = [System.IO.Compression.ZipFile]::Open(
        $reservedNameZip,
        [System.IO.Compression.ZipArchiveMode]::Update
    )
    try {
        $reservedNameEntry = $reservedNameArchive.CreateEntry("docs/CON.txt")
        $reservedNameStream = $reservedNameEntry.Open()
        try {
            $reservedNameStream.WriteByte(1)
        }
        finally {
            $reservedNameStream.Dispose()
        }
    }
    finally {
        $reservedNameArchive.Dispose()
    }
    Assert-ThrowsLike -Pattern "*unsafe package entry path 'docs/CON.txt'*" -Action {
        & $packageGate -PackagePath $reservedNameZip -ManifestPath $manifestPath
    }

    $consoleDeviceZip = Join-Path $temporaryRoot "console-device.zip"
    [System.IO.File]::Copy($validPackageZip, $consoleDeviceZip)
    $consoleDeviceArchive = [System.IO.Compression.ZipFile]::Open(
        $consoleDeviceZip,
        [System.IO.Compression.ZipArchiveMode]::Update
    )
    try {
        $consoleDeviceEntry = $consoleDeviceArchive.CreateEntry('docs/CONIN$.txt')
        $consoleDeviceStream = $consoleDeviceEntry.Open()
        try {
            $consoleDeviceStream.WriteByte(1)
        }
        finally {
            $consoleDeviceStream.Dispose()
        }
    }
    finally {
        $consoleDeviceArchive.Dispose()
    }
    Assert-ThrowsLike -Pattern "*unsafe package entry path 'docs/CONIN`$.txt'*" -Action {
        & $packageGate -PackagePath $consoleDeviceZip -ManifestPath $manifestPath
    }

    $superscriptDeviceZip = Join-Path $temporaryRoot "superscript-device.zip"
    [System.IO.File]::Copy($validPackageZip, $superscriptDeviceZip)
    $superscriptDeviceArchive = [System.IO.Compression.ZipFile]::Open(
        $superscriptDeviceZip,
        [System.IO.Compression.ZipArchiveMode]::Update
    )
    try {
        $superscriptDeviceEntry = $superscriptDeviceArchive.CreateEntry("docs/COM¹.txt")
        $superscriptDeviceStream = $superscriptDeviceEntry.Open()
        try {
            $superscriptDeviceStream.WriteByte(1)
        }
        finally {
            $superscriptDeviceStream.Dispose()
        }
    }
    finally {
        $superscriptDeviceArchive.Dispose()
    }
    Assert-ThrowsLike -Pattern "*unsafe package entry path 'docs/COM¹.txt'*" -Action {
        & $packageGate -PackagePath $superscriptDeviceZip -ManifestPath $manifestPath
    }

    $longSegment = ("a" * 256) + ".txt"
    $longSegmentPath = "docs/$longSegment"
    $longSegmentZip = Join-Path $temporaryRoot "long-segment.zip"
    [System.IO.File]::Copy($validPackageZip, $longSegmentZip)
    $longSegmentArchive = [System.IO.Compression.ZipFile]::Open(
        $longSegmentZip,
        [System.IO.Compression.ZipArchiveMode]::Update
    )
    try {
        $longSegmentEntry = $longSegmentArchive.CreateEntry($longSegmentPath)
        $longSegmentStream = $longSegmentEntry.Open()
        try {
            $longSegmentStream.WriteByte(1)
        }
        finally {
            $longSegmentStream.Dispose()
        }
    }
    finally {
        $longSegmentArchive.Dispose()
    }
    Assert-ThrowsLike -Pattern "*unsafe package entry path '$longSegmentPath'*" -Action {
        & $packageGate -PackagePath $longSegmentZip -ManifestPath $manifestPath
    }

    $longTotalSegment = "b" * 250
    $longTotalPath = ((1..127 | ForEach-Object { "$longTotalSegment/" }) -join "") +
        "end.txt"
    $longTotalPathZip = Join-Path $temporaryRoot "long-total-path.zip"
    [System.IO.File]::Copy($validPackageZip, $longTotalPathZip)
    $longTotalPathArchive = [System.IO.Compression.ZipFile]::Open(
        $longTotalPathZip,
        [System.IO.Compression.ZipArchiveMode]::Update
    )
    try {
        $longTotalPathEntry = $longTotalPathArchive.CreateEntry($longTotalPath)
        $longTotalPathStream = $longTotalPathEntry.Open()
        try {
            $longTotalPathStream.WriteByte(1)
        }
        finally {
            $longTotalPathStream.Dispose()
        }
    }
    finally {
        $longTotalPathArchive.Dispose()
    }
    Assert-ThrowsLike -Pattern "*unsafe package entry path*" -Action {
        & $packageGate -PackagePath $longTotalPathZip -ManifestPath $manifestPath
    }

    $deepPath = ((1..128 | ForEach-Object { "d/" }) -join "") + "end.txt"
    $deepPathZip = Join-Path $temporaryRoot "deep-path.zip"
    [System.IO.File]::Copy($validPackageZip, $deepPathZip)
    $deepPathArchive = [System.IO.Compression.ZipFile]::Open(
        $deepPathZip,
        [System.IO.Compression.ZipArchiveMode]::Update
    )
    try {
        $deepPathEntry = $deepPathArchive.CreateEntry($deepPath)
        $deepPathStream = $deepPathEntry.Open()
        try {
            $deepPathStream.WriteByte(1)
        }
        finally {
            $deepPathStream.Dispose()
        }
    }
    finally {
        $deepPathArchive.Dispose()
    }
    Assert-ThrowsLike -Pattern "*unsafe package entry path '$deepPath'*" -Action {
        & $packageGate -PackagePath $deepPathZip -ManifestPath $manifestPath
    }

    $directoryTraversalZip = Join-Path $temporaryRoot "directory-traversal.zip"
    [System.IO.File]::Copy($validPackageZip, $directoryTraversalZip)
    $directoryTraversalArchive = [System.IO.Compression.ZipFile]::Open(
        $directoryTraversalZip,
        [System.IO.Compression.ZipArchiveMode]::Update
    )
    try {
        $directoryTraversalArchive.CreateEntry("../escape/") | Out-Null
    }
    finally {
        $directoryTraversalArchive.Dispose()
    }
    Assert-ThrowsLike -Pattern "*unsafe package entry path '../escape/'*" -Action {
        & $packageGate -PackagePath $directoryTraversalZip -ManifestPath $manifestPath
    }

    $zipSource = Join-Path $temporaryRoot "zip-source"
    [System.IO.Directory]::CreateDirectory($zipSource) | Out-Null
    Set-Content -LiteralPath (Join-Path $zipSource "renamed.dat") `
        -Value $forbiddenContent -NoNewline -Encoding utf8NoBOM
    Set-Content -LiteralPath (Join-Path $zipSource "HaulCue.runtimeconfig.json") `
        -Value $selfContainedRuntimeConfig `
        -Encoding utf8NoBOM
    $packageZip = Join-Path $temporaryRoot "tester-package.zip"
    [System.IO.Compression.ZipFile]::CreateFromDirectory($zipSource, $packageZip)
    Assert-ThrowsLike -Pattern "*matches forbidden spike-only hash*" -Action {
        & $packageGate -PackagePath $packageZip -ManifestPath $manifestPath
    }

    Write-Host "Package-content exclusion behavior tests passed."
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
