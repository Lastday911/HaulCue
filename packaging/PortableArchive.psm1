#Requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function New-PortableArchive {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string] $PayloadPath, [Parameter(Mandatory)][string] $ArchivePath)
    $root = [IO.Path]::GetFullPath($PayloadPath)
    $archive = [IO.Path]::GetFullPath($ArchivePath)
    $prefix = $root.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    if ($archive.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $archive)) {
        throw 'Archive must be new and outside the payload.'
    }
    $manifestPath = Join-Path $root 'SHA256SUMS.txt'
    $entries = @(Get-ChildItem -LiteralPath $root -Recurse -Force | Sort-Object FullName)
    $lines = [Collections.Generic.List[string]]::new()
    foreach ($entry in $entries) {
        $relative = [IO.Path]::GetRelativePath($root, $entry.FullName).Replace('\', '/')
        if (($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
            $relative -match '(^|/)(data|logs|crashes|diagnostics|recordings|NVDA)(/|$)|(^|/)(config\.json|portable\.flag)$|\.haulcue\.jsonl$|\.dmp$') {
            throw "Private data or redirected path is forbidden in a package: $relative"
        }
        if (-not $entry.PSIsContainer -and $relative -cne 'SHA256SUMS.txt') {
            $hash = (Get-FileHash -LiteralPath $entry.FullName -Algorithm SHA256).Hash
            $lines.Add("$hash  $relative")
        }
    }
    if ($lines.Count -eq 0) { throw 'Empty package.' }
    [IO.File]::WriteAllText($manifestPath, [string]::Join("`n", $lines) + "`n", [Text.UTF8Encoding]::new($false))
    [IO.Compression.ZipFile]::CreateFromDirectory($root, $archive, [IO.Compression.CompressionLevel]::Optimal, $false)
    $zipHash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
    [IO.File]::WriteAllText($archive + '.sha256', "$zipHash  $([IO.Path]::GetFileName($archive))`n", [Text.UTF8Encoding]::new($false))
}

Export-ModuleMember -Function New-PortableArchive
