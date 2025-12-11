#Requires -Version 7.0

[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$sourceRoot = Join-Path $repositoryRoot "nvda/haulcueDrivingKeys"
$outputDirectory = Join-Path $repositoryRoot "out/nvda"
$packagePath = Join-Path $outputDirectory "haulcueDrivingKeys-0.1.0-dev.2.nvda-addon"
# Explicit allowlist: no user configuration, caches, tests or NVDA binaries.
$entries = @(
    "appModules/eurotrucks2.py",
    "globalPlugins/haulcueStartup.py",
    "doc/de/readme.html",
    "doc/en/readme.html",
    "manifest.ini",
    "RELEASE-NOTICE.txt",
    "LICENSE.txt"
)
foreach ($entry in $entries) {
    if (-not (Test-Path -LiteralPath (Join-Path $sourceRoot $entry) -PathType Leaf)) {
        throw "Missing NVDA add-on source: $entry"
    }
}

New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
$file = [System.IO.File]::Open($packagePath, [System.IO.FileMode]::Create)
try {
    $archive = [System.IO.Compression.ZipArchive]::new($file, [System.IO.Compression.ZipArchiveMode]::Create, $true)
    try {
        foreach ($entry in $entries) {
            $zipEntry = $archive.CreateEntry($entry, [System.IO.Compression.CompressionLevel]::NoCompression)
            $zipEntry.LastWriteTime = [DateTimeOffset]::new(2026, 9, 5, 0, 0, 0, [TimeSpan]::Zero)
            $payload = [System.IO.File]::ReadAllBytes((Join-Path $sourceRoot $entry))
            $stream = $zipEntry.Open()
            try { $stream.Write($payload, 0, $payload.Length) }
            finally { $stream.Dispose() }
        }
    }
    finally { $archive.Dispose() }
}
finally { $file.Dispose() }

$hash = (Get-FileHash -LiteralPath $packagePath -Algorithm SHA256).Hash
[System.IO.File]::WriteAllText("$packagePath.sha256", "$hash  $([System.IO.Path]::GetFileName($packagePath))`n")
Write-Host "Add-on package: $packagePath"
Write-Host "SHA-256: $hash"
