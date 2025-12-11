#Requires -Version 7.0

[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string] $Configuration = "Debug"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"

function Invoke-CheckedCommand {
    param(
        [Parameter(Mandatory = $true)]
        [string] $FilePath,

        [Parameter(Mandatory = $true)]
        [string[]] $ArgumentList
    )

    Write-Host "> $FilePath $($ArgumentList -join ' ')"

    $normalizedEnvironment = [System.Collections.Generic.Dictionary[string, string]]::new(
        [System.StringComparer]::OrdinalIgnoreCase
    )

    foreach ($entry in [System.Environment]::GetEnvironmentVariables().GetEnumerator()) {
        $name = [string] $entry.Key
        if ($name.Equals("Path", [System.StringComparison]::OrdinalIgnoreCase)) {
            continue
        }

        $normalizedEnvironment[$name] = [string] $entry.Value
    }

    $normalizedEnvironment["Path"] = $env:PATH

    $startInfo = [System.Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $FilePath
    $startInfo.UseShellExecute = $false
    # Push-Location does not move the process working directory that a directly
    # started child inherits; without this the build runs wherever pwsh was started.
    $startInfo.WorkingDirectory = $PSScriptRoot
    $startInfo.Environment.Clear()

    foreach ($entry in $normalizedEnvironment.GetEnumerator()) {
        $startInfo.Environment[$entry.Key] = $entry.Value
    }

    foreach ($argument in $ArgumentList) {
        $startInfo.ArgumentList.Add($argument)
    }

    $process = [System.Diagnostics.Process]::Start($startInfo)
    if ($null -eq $process) {
        throw "Command could not be started: $FilePath"
    }

    try {
        $process.WaitForExit()
        $exitCode = $process.ExitCode
    }
    finally {
        $process.Dispose()
    }

    if ($exitCode -ne 0) {
        throw "Command failed with exit code ${exitCode}: $FilePath"
    }
}

function Resolve-CMakePath {
    $pathCommand = Get-Command "cmake.exe" -CommandType Application -ErrorAction SilentlyContinue |
        Select-Object -First 1

    if ($null -ne $pathCommand) {
        return $pathCommand.Source
    }

    $knownInstallPath = Join-Path ${env:ProgramFiles} "CMake\bin\cmake.exe"
    if (Test-Path -LiteralPath $knownInstallPath -PathType Leaf) {
        return $knownInstallPath
    }

    throw "CMake was not found on PATH or at '$knownInstallPath'."
}

$repositoryRoot = $PSScriptRoot
$presetName = "vs2022-x64-$($Configuration.ToLowerInvariant())"
$cmakePath = Resolve-CMakePath
$ctestPath = Join-Path (Split-Path -Parent $cmakePath) "ctest.exe"

if (-not (Test-Path -LiteralPath $ctestPath -PathType Leaf)) {
    throw "CTest was not found next to CMake at '$ctestPath'."
}

Push-Location $repositoryRoot

try {
    Invoke-CheckedCommand "dotnet" @(
        "restore",
        "HaulCue.sln",
        "--locked-mode",
        "--nologo",
        "-p:Platform=x64"
    )

    Invoke-CheckedCommand "dotnet" @(
        "build",
        "HaulCue.sln",
        "--configuration", $Configuration,
        "--no-restore",
        "--nologo",
        "-p:Platform=x64",
        "-p:ContinuousIntegrationBuild=true"
    )

    Invoke-CheckedCommand "dotnet" @(
        "test",
        "HaulCue.sln",
        "--configuration", $Configuration,
        "--no-build",
        "--no-restore",
        "--nologo",
        "-p:Platform=x64",
        "-p:ContinuousIntegrationBuild=true"
    )

    Invoke-CheckedCommand $cmakePath @("--preset", $presetName, "--fresh")
    Invoke-CheckedCommand $cmakePath @("--build", "--preset", $presetName)
    Invoke-CheckedCommand $ctestPath @("--preset", $presetName)
}
finally {
    Pop-Location
}
