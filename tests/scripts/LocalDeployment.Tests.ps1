#Requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot '../../packaging/PortableArchive.psm1') -Force
Import-Module (Join-Path $PSScriptRoot '../../packaging/LocalDeployment.psm1') -Force
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('HaulCue-deploy-' + [guid]::NewGuid())
try {
    $payload = New-Item -ItemType Directory -Path (Join-Path $fixture 'payload')
    [IO.File]::WriteAllText((Join-Path $payload 'HaulCue.exe'), 'synthetic executable')
    [IO.File]::WriteAllText((Join-Path $payload 'BUILD-PROVENANCE.json'), '{"version":"0.1.0-alpha.3","commit":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","dirty":false,"signing":"unsigned-private-test"}')
    New-PortableArchive -PayloadPath $payload -ArchivePath (Join-Path $fixture 'test.zip')
    $versions = Join-Path $fixture 'versions'
    Set-LatestPortableBuild -PayloadPath $payload -VersionsPath $versions
    $exe = Join-Path $versions 'latest/HaulCue.exe'
    if ([IO.File]::ReadAllText($exe) -cne 'synthetic executable') { throw 'Latest is not the verified payload.' }
    Set-LatestPortableBuild -PayloadPath $payload -VersionsPath $versions
    if (@(Get-ChildItem -LiteralPath (Join-Path $versions 'archived') -Directory).Count -ne 1) { throw 'Previous build not archived.' }

    function Assert-Rejected {
        $rejected = $false
        try { Set-LatestPortableBuild -PayloadPath $payload -VersionsPath $versions } catch { $rejected = $true }
        if (-not $rejected -or [IO.File]::ReadAllText($exe) -cne 'synthetic executable') { throw 'Unsafe deployment changed latest.' }
    }
    $lease = [IO.FileStream]::new((Join-Path $versions '.deployment.lock'), [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    try { Assert-Rejected } finally { $lease.Dispose() }
    [IO.File]::WriteAllText((Join-Path $payload 'HaulCue.exe'), 'tampered')
    Assert-Rejected
    [IO.File]::WriteAllText((Join-Path $payload 'HaulCue.exe'), 'synthetic executable')
    [IO.File]::WriteAllText((Join-Path $payload 'unlisted.dll'), 'unlisted')
    Assert-Rejected
    Remove-Item -LiteralPath (Join-Path $payload 'unlisted.dll')
    $manifest = Join-Path $payload 'SHA256SUMS.txt'
    $original = [IO.File]::ReadAllText($manifest)
    [IO.File]::WriteAllText($manifest, $original + ('A' * 64) + "  ../outside.dll`n")
    Assert-Rejected
    [IO.File]::WriteAllText($manifest, $original)
    [IO.File]::WriteAllText((Join-Path $versions 'latest/portable.flag'), '')
    Assert-Rejected
    Write-Host 'Verified latest deployment: promotion, archive, tampering, unlisted files, traversal and portable-data guard passed.'
} finally {
    $resolved = [IO.Path]::GetFullPath($fixture)
    if (-not $resolved.StartsWith([IO.Path]::GetTempPath(), [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe fixture path.' }
    if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}
