#Requires -Version 7.0

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Assert-ContainsLiteral {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Text,

        [Parameter(Mandatory = $true)]
        [string] $Expected
    )

    if (-not $Text.Contains($Expected, [System.StringComparison]::Ordinal)) {
        throw "Pull-request workflow is missing '$Expected'."
    }
}

function Assert-ExcludesLiteral {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Text,

        [Parameter(Mandatory = $true)]
        [string] $Forbidden
    )

    if ($Text.Contains($Forbidden, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Pull-request workflow must not contain '$Forbidden'."
    }
}

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
$workflowPath = Join-Path $repositoryRoot ".github\workflows\pull-request.yml"
if (-not (Test-Path -LiteralPath $workflowPath -PathType Leaf)) {
    throw "Pull-request workflow is missing: '$workflowPath'."
}

$workflow = Get-Content -LiteralPath $workflowPath -Raw
foreach ($required in @(
    "pull_request:",
    "permissions:",
    "contents: read",
    "runs-on: windows-2022",
    "actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1",
    "persist-credentials: false",
    "actions/setup-dotnet@a98b56852c35b8e3190ac28c8c2271da59106c68",
    "actions/upload-artifact@043fb46d1a93c77aae656e7c1c64a875d1fc6a0a",
    "managed-build-test",
    "nvda-addon",
    "actions/setup-python@ece7cb06caefa5fff74198d8649806c4678c61a1",
    "python-version: '3.13.15'",
    "./scripts/Build-NvdaAddon.ps1",
    "python -B -m unittest discover -s tests/nvda -v",
    "native-build-test",
    "./scripts/Acquire-ThirdParty.ps1 -Dependency scs-telemetry-sdk",
    "./scripts/Acquire-ThirdParty.ps1 -Dependency nvda-controller-client",
    "./scripts/Test-NvdaDistribution.ps1",
    "./scripts/Test-PackageContents.ps1 -PackagePath out/publish/haulcue",
    "dotnet publish src/HaulCue.App/HaulCue.App.csproj",
    "-p:SelfContained=true",
    "format",
    "third-party-licenses",
    "protocol-fixture",
    "managed-coverage",
    "./tests/scripts/PullRequestWorkflow.Tests.ps1"
    "./tests/scripts/LocalDeployment.Tests.ps1"
    "./tests/scripts/Test-PackageContents.Tests.ps1"
    "./tests/scripts/Test-NvdaDistribution.Tests.ps1"
)) {
    Assert-ContainsLiteral -Text $workflow -Expected $required
}

$publishLines = @($workflow -split "`r?`n" | Where-Object {
    $_.Contains(
        "dotnet publish src/HaulCue.App/HaulCue.App.csproj",
        [System.StringComparison]::Ordinal
    )
})
if ($publishLines.Count -ne 1) {
    throw "Pull-request workflow must contain exactly one application publish command."
}

if ($publishLines[0].Contains("--no-build", [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "The self-contained publish must not reuse a framework-dependent build."
}

if (-not $publishLines[0].Contains(
    "--self-contained true",
    [System.StringComparison]::OrdinalIgnoreCase
)) {
    throw "The application publish must explicitly be self-contained."
}

if (-not $publishLines[0].Contains(
    "--runtime win-x64",
    [System.StringComparison]::OrdinalIgnoreCase
)) {
    throw "The self-contained application publish must explicitly target win-x64."
}

foreach ($forbidden in @(
    "pull_request_target",
    "windows-latest",
    "windows-2025",
    "secrets.",
    "environment:",
    "signtool",
    "ets2.exe",
    "issue_comment",
    "pr-agent",
    "spikes/",
    "RenCloudSpike",
    "ReleaseReadiness"
)) {
    Assert-ExcludesLiteral -Text $workflow -Forbidden $forbidden
}

# The public repository runs no workflow that holds secrets or reacts to
# comments from anyone: this quality gate is the only workflow.
$workflowFiles = @(Get-ChildItem -LiteralPath (Split-Path -Parent $workflowPath) -File |
    ForEach-Object { $_.Name })
if ($workflowFiles.Count -ne 1 -or $workflowFiles[0] -cne "pull-request.yml") {
    throw "Only pull-request.yml may exist under .github/workflows; found: $($workflowFiles -join ', ')."
}

Write-Host "Pull-request workflow security and gate contract passed."
