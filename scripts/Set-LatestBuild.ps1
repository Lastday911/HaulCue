#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string] $PayloadPath)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$payload = [IO.Path]::GetFullPath($PayloadPath)
$packages = (Join-Path $repo 'out/packages') + [IO.Path]::DirectorySeparatorChar
if (-not $payload.StartsWith($packages, [StringComparison]::OrdinalIgnoreCase)) { throw 'Use a freshly built out/packages/.../payload directory.' }
if (@(Get-Process -Name HaulCue -ErrorAction SilentlyContinue).Count) { throw 'Close HaulCue before replacing latest. NVDA and ETS2 may remain running.' }
Import-Module (Join-Path $repo 'packaging/LocalDeployment.psm1') -Force
Set-LatestPortableBuild -PayloadPath $payload -VersionsPath (Join-Path $repo 'out/versions')
