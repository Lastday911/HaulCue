#Requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$gate = Join-Path $PSScriptRoot '../../scripts/Test-Documentation.ps1'
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('HaulCue-docs-' + [guid]::NewGuid())
New-Item -ItemType Directory -Path $fixture | Out-Null
try {
    [IO.File]::WriteAllText((Join-Path $fixture 'README.md'), '[help](missing.md)')
    $failed = $false
    try { & $gate -Root $fixture } catch { $failed = $true }
    if (-not $failed) { throw 'Broken documentation link accepted.' }
    [IO.File]::WriteAllText((Join-Path $fixture 'missing.md'), 'Synthetic help')
    & $gate -Root $fixture
    Write-Host 'Documentation behavior tests passed.'
} finally {
    $resolved = [IO.Path]::GetFullPath($fixture)
    if (-not $resolved.StartsWith([IO.Path]::GetTempPath(), [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe fixture path.' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
