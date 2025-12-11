#Requires -Version 7.0
[CmdletBinding()]
param([string] $RepositoryRoot = (Join-Path $PSScriptRoot '..'))
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($RepositoryRoot)
# Git prints UTF-8. Decoding it with a legacy console code page yields paths that
# do not exist, and the content check below would then skip those files.
$consoleEncoding = [Console]::OutputEncoding
try {
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    $paths = @(& git -c "safe.directory=$($root.Replace('\', '/'))" -c core.quotePath=false -C $root ls-files --cached --others --exclude-standard)
}
finally { [Console]::OutputEncoding = $consoleEncoding }
if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect repository files for diagnostic privacy.' }
foreach ($relative in $paths | Sort-Object -Unique) {
    if ($relative -match '(^|/)(data|logs|crashes|diagnostics|recordings)/|\.(jsonl|dmp)$') {
        throw "Local diagnostic data must not be committed: $relative"
    }
    $path = Join-Path $root $relative
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { continue }
    if ([IO.Path]::GetExtension($path) -in @('.bin', '.png', '.ico')) { continue }
    $text = [IO.File]::ReadAllText($path)
    if ($text -match '(?m)^\s*\{\s*"Schema"\s*:\s*\d+\s*,\s*"Sequence"\s*:\s*\d+\s*,\s*"ElapsedTicks"\s*:') {
        throw "Possible renamed telemetry recording must not be committed: $relative"
    }
}
Write-Host 'No diagnostic recordings or crash dumps in repository candidates.'
