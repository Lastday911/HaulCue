#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string] $Root)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$resolved = [IO.Path]::GetFullPath($Root)
foreach ($file in Get-ChildItem -LiteralPath $resolved -Filter '*.md' -Recurse -File) {
    $text = [IO.File]::ReadAllText($file.FullName)
    foreach ($match in [regex]::Matches($text, '\[[^\]]*\]\(([^\s\)]+)\)')) {
        $link = $match.Groups[1].Value
        if ($link -match '^[a-z][a-z0-9+.-]*:|^#') { continue }
        $relative = [Uri]::UnescapeDataString(($link -split '#', 2)[0])
        $target = [IO.Path]::GetFullPath((Join-Path $file.DirectoryName $relative))
        if (-not $target.StartsWith($resolved.TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
            -not (Test-Path -LiteralPath $target)) { throw "Broken or escaping documentation link in $($file.Name): $link" }
    }
}
Write-Host 'Local Markdown document links resolve inside the package.'
