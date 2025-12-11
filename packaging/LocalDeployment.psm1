#Requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Assert-UnredirectedPath([string] $Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if (Test-Path -LiteralPath $cursor) {
            if (((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw 'Redirected deployment paths are forbidden.'
            }
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}

function Test-PortablePayload([string] $PayloadPath) {
    $root = [IO.Path]::GetFullPath($PayloadPath)
    Assert-UnredirectedPath $root
    $files = @(Get-ChildItem -LiteralPath $root -Recurse -Force)
    if (@($files | Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 }).Count) {
        throw 'Redirected payload content is forbidden.'
    }
    $manifest = Join-Path $root 'SHA256SUMS.txt'
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($line in [IO.File]::ReadAllLines($manifest)) {
        if ($line -cnotmatch '^([A-Fa-f0-9]{64})  ([^\r\n]+)$') { throw 'Malformed checksum manifest.' }
        $hash = $Matches[1]
        $name = $Matches[2]
        if ($name -match '\\|:|(^|/)\.{1,2}(/|$)|^/|//$|(^|/)(data|NVDA|logs|crashes|diagnostics)(/|$)|(^|/)(config\.json|portable\.flag)$' -or
            $name -ieq 'SHA256SUMS.txt' -or -not $names.Add($name)) { throw 'Unsafe or duplicate manifest path.' }
        $path = [IO.Path]::GetFullPath((Join-Path $root $name))
        if (-not $path.StartsWith($root.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Manifest path escapes payload.'
        }
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $hash) { throw "Checksum mismatch: $name" }
    }
    foreach ($file in $files | Where-Object { -not $_.PSIsContainer }) {
        $name = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\', '/')
        if ($name -ine 'SHA256SUMS.txt' -and -not $names.Contains($name)) { throw "Unlisted payload file: $name" }
    }
    if (-not $names.Contains('HaulCue.exe') -or -not $names.Contains('BUILD-PROVENANCE.json')) { throw 'Missing app or provenance.' }
    $provenance = Get-Content -LiteralPath (Join-Path $root 'BUILD-PROVENANCE.json') -Raw | ConvertFrom-Json
    if ($provenance.version -cnotmatch '^0\.1\.0-alpha\.[1-9][0-9]*$' -or
        $provenance.commit -cnotmatch '^[0-9a-f]{40}$' -or $provenance.dirty -isnot [bool] -or $provenance.dirty -or
        $provenance.signing -cne 'unsigned-private-test') { throw 'Expected clean, versioned private-test provenance.' }
}

function Set-LatestPortableBuild {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string] $PayloadPath, [Parameter(Mandatory)][string] $VersionsPath)
    $source = [IO.Path]::GetFullPath($PayloadPath)
    $versions = [IO.Path]::GetFullPath($VersionsPath).TrimEnd('\', '/')
    if ([IO.Path]::GetFileName($versions) -cne 'versions') { throw 'Deployment target must be a dedicated versions directory.' }
    Assert-UnredirectedPath $versions
    if ($source.StartsWith($versions + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or $source -ieq $versions) {
        throw 'Payload must be outside the deployment directory.'
    }
    Test-PortablePayload $source
    New-Item -ItemType Directory -Path $versions -Force | Out-Null
    $leasePath = Join-Path $versions '.deployment.lock'
    Assert-UnredirectedPath $leasePath
    $lease = [IO.FileStream]::new($leasePath, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    try {
        $latest = Join-Path $versions 'latest'
        $archives = Join-Path $versions 'archived'
        Assert-UnredirectedPath $latest
        Assert-UnredirectedPath $archives
        if ((Test-Path -LiteralPath (Join-Path $latest 'portable.flag')) -or (Test-Path -LiteralPath (Join-Path $latest 'data'))) {
            throw 'Portable user data detected. Migrate it explicitly; latest was not changed.'
        }
        if (Test-Path -LiteralPath $latest) {
            if (@(Get-ChildItem -LiteralPath $latest -Force -Recurse | Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 }).Count) {
                throw 'Previous latest contains redirected paths.'
            }
        }
        New-Item -ItemType Directory -Path $archives -Force | Out-Null
        $id = [guid]::NewGuid().ToString('N')
        $stage = Join-Path $versions ('.staging-' + $id)
        $archive = Join-Path $archives ([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss') + '-' + $id)
        New-Item -ItemType Directory -Path $stage | Out-Null
        foreach ($item in Get-ChildItem -LiteralPath $source -Force) {
            Copy-Item -LiteralPath $item.FullName -Destination $stage -Recurse
        }
        Test-PortablePayload $stage
        # All recursive move targets are explicit children of the validated versions root.
        $archived = $false
        try {
            if (Test-Path -LiteralPath $latest) {
                [IO.Directory]::Move($latest, $archive)
                $archived = $true
            }
            [IO.Directory]::Move($stage, $latest)
        } catch {
            if ($archived -and -not (Test-Path -LiteralPath $latest)) { [IO.Directory]::Move($archive, $latest) }
            throw
        }
        Write-Host "Verified current app: $(Join-Path $latest 'HaulCue.exe')"
        if ($archived) { Write-Host "Previous version preserved: $archive" }
    } finally { $lease.Dispose() }
}

Export-ModuleMember -Function Test-PortablePayload, Set-LatestPortableBuild
