#Requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot '../../packaging/PortableArchive.psm1') -Force
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('HaulCue-archive-' + [guid]::NewGuid())
try {
    $payload = New-Item -ItemType Directory -Path (Join-Path $testRoot 'payload')
    [IO.File]::WriteAllText((Join-Path $payload 'synthetic.txt'), 'synthetic fixture')
    $archive = Join-Path $testRoot 'test.zip'
    New-PortableArchive -PayloadPath $payload.FullName -ArchivePath $archive
    $manifest = Get-Content -LiteralPath (Join-Path $payload 'SHA256SUMS.txt') -Raw
    $expected = (Get-FileHash -LiteralPath (Join-Path $payload 'synthetic.txt')).Hash
    if ($manifest.Trim() -cne "$expected  synthetic.txt") { throw 'Manifest does not hash the actual bytes.' }
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        if ($zip.Entries.Count -ne 2 -or $null -eq $zip.GetEntry('synthetic.txt')) { throw 'ZIP root layout is wrong.' }
    } finally { $zip.Dispose() }
    $before = (Get-FileHash -LiteralPath $archive).Hash
    $rejected = $false
    try { New-PortableArchive -PayloadPath $payload.FullName -ArchivePath $archive } catch { $rejected = $true }
    if (-not $rejected -or (Get-FileHash -LiteralPath $archive).Hash -cne $before) { throw 'Existing archive was overwritten.' }
    [IO.File]::WriteAllText((Join-Path $payload 'private.haulcue.jsonl'), 'private fixture')
    $rejected = $false
    try { New-PortableArchive -PayloadPath $payload.FullName -ArchivePath (Join-Path $testRoot 'private.zip') } catch { $rejected = $true }
    if (-not $rejected) { throw 'Recording leaked into package.' }
    Write-Host 'Portable archive behavior tests passed.'
} finally {
    $resolved = [IO.Path]::GetFullPath($testRoot)
    if (-not $resolved.StartsWith([IO.Path]::GetTempPath(), [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe fixture path.' }
    if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}
