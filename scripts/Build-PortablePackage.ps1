#Requires -Version 7.0
[CmdletBinding()]
param([ValidatePattern('^0\.1\.0-alpha\.[1-9][0-9]*$')][string] $Version = '0.1.0-alpha.1')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Push-Location $repo
try {
    & (Join-Path $repo 'build.ps1') -Configuration Release
    & (Join-Path $repo 'scripts/Test-ThirdPartyCompliance.ps1')
    & (Join-Path $repo 'scripts/Test-DiagnosticPrivacy.ps1')
    $commit = (& git -c "safe.directory=$($repo.Replace('\', '/'))" rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0 -or $commit -cnotmatch '^[0-9a-f]{40}$') { throw 'Cannot determine source revision.' }
    $dirty = @(& git -c "safe.directory=$($repo.Replace('\', '/'))" status --porcelain).Count -ne 0
    if ($LASTEXITCODE -ne 0) { throw 'Cannot determine source state.' }
    $output = Join-Path $repo ("out/packages/$Version-" + [guid]::NewGuid().ToString('N'))
    $payload = Join-Path $output 'payload'
    New-Item -ItemType Directory -Path $payload | Out-Null
    & dotnet publish src/HaulCue.App/HaulCue.App.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 -p:ContinuousIntegrationBuild=true "-p:Version=$Version" "-p:SourceRevisionId=$commit" -o $payload
    if ($LASTEXITCODE -ne 0) { throw 'Self-contained publish failed.' }
    # Testers must not receive the builder's local folder or Windows user name.
    foreach ($encoding in @([Text.Encoding]::UTF8, [Text.Encoding]::Unicode)) {
        $localPath = [Text.Encoding]::Latin1.GetString($encoding.GetBytes($repo))
        foreach ($binary in Get-ChildItem -LiteralPath $payload -File -Filter 'HaulCue*' | Where-Object Extension -in '.dll', '.exe', '.pdb') {
            if ([Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($binary.FullName)).Contains($localPath, [StringComparison]::OrdinalIgnoreCase)) {
                throw "Published binary embeds the local build path: $($binary.Name)"
            }
        }
    }
    $pluginDirectory = New-Item -ItemType Directory -Path (Join-Path $payload 'plugin')
    Copy-Item -LiteralPath (Join-Path $repo 'out/build/vs2022-x64-release/native/HaulCue.Plugin/Release/haulcue-telemetry.dll') -Destination $pluginDirectory.FullName
    $licenses = New-Item -ItemType Directory -Path (Join-Path $payload 'LICENSES')
    Copy-Item -LiteralPath (Join-Path $repo 'LICENSES/SCS-SDK-1.14-MIT.txt'), (Join-Path $repo 'LICENSES/Phosphor-Icons-MIT.txt') -Destination $licenses.FullName
    Copy-Item -LiteralPath (Join-Path $repo 'LICENSE'), (Join-Path $repo 'LICENSING.md'), (Join-Path $repo 'CONTRIBUTING.md') -Destination $payload
    Copy-Item -LiteralPath (Join-Path $repo 'packaging/config.example.json') -Destination $payload
    Copy-Item -LiteralPath (Join-Path $repo 'README.md'), (Join-Path $repo 'README.en.md') -Destination $payload
    foreach ($folder in @('installation','legal')) {
        New-Item -ItemType Directory -Path (Join-Path $payload "docs/$folder") | Out-Null
    }
    Copy-Item -Path (Join-Path $repo 'docs/installation/*.md') -Destination (Join-Path $payload 'docs/installation')
    Copy-Item -Path (Join-Path $repo 'docs/legal/*.md') -Destination (Join-Path $payload 'docs/legal')
    Copy-Item -LiteralPath (Join-Path $repo 'docs/build.md') -Destination (Join-Path $payload 'docs')
    foreach ($name in @('privacy','compatibility','licenses')) {
        Copy-Item -Path (Join-Path $repo "docs/$name.*.md") -Destination (Join-Path $payload 'docs')
    }
    # Only explicitly selected public-facing docs; never captures or user data.
    foreach ($document in Get-ChildItem -LiteralPath (Join-Path $repo 'docs') -Filter 'diagnostics.*.md' -File) {
        Copy-Item -LiteralPath $document.FullName -Destination (Join-Path $payload 'docs')
    }
    $provenance = [ordered]@{ version = $Version; commit = $commit; dirty = $dirty; signing = 'unsigned-private-test'; runtime = 'win-x64-self-contained'; utc = [DateTime]::UtcNow.ToString('O') }
    [IO.File]::WriteAllText((Join-Path $payload 'BUILD-PROVENANCE.json'), ($provenance | ConvertTo-Json) + "`n", [Text.UTF8Encoding]::new($false))
    & (Join-Path $repo 'scripts/Test-PackageContents.ps1') -PackagePath $payload
    & (Join-Path $repo 'scripts/Test-NvdaDistribution.ps1') -PackagePath $payload
    & (Join-Path $repo 'scripts/Test-Documentation.ps1') -Root $payload
    Import-Module (Join-Path $repo 'packaging/PortableArchive.psm1') -Force
    $archive = Join-Path $output "HaulCue-$Version-win-x64.zip"
    New-PortableArchive -PayloadPath $payload -ArchivePath $archive
    & (Join-Path $repo 'scripts/Test-PackageContents.ps1') -PackagePath $archive
    Write-Host "Unsigned package: $archive"
    Write-Host "Source dirty: $dirty. No game installation, signing, upload or release performed."
} finally { Pop-Location }
