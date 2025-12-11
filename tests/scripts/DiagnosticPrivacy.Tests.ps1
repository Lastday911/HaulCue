#Requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$gate = Join-Path $PSScriptRoot '../../scripts/Test-DiagnosticPrivacy.ps1'
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('HaulCue-privacy-' + [guid]::NewGuid())
New-Item -ItemType Directory -Path $fixture | Out-Null
try {
    & git init --quiet $fixture
    if ($LASTEXITCODE -ne 0) { throw 'Fixture git init failed.' }
    [IO.File]::WriteAllText((Join-Path $fixture 'README.md'), 'synthetic repository')
    & $gate -RepositoryRoot $fixture
    [IO.File]::WriteAllText((Join-Path $fixture 'umbenannt-ä.txt'), '{"Schema":1,"Sequence":0,"ElapsedTicks":0,"Update":null}')
    $rejected = $false
    try { & $gate -RepositoryRoot $fixture } catch { $rejected = $true }
    if (-not $rejected) { throw 'Renamed telemetry recording escaped the commit gate.' }
    Write-Host 'Diagnostic privacy behavior tests passed.'
} finally {
    $resolved = [IO.Path]::GetFullPath($fixture)
    if (-not $resolved.StartsWith([IO.Path]::GetTempPath(), [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe fixture path.' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
