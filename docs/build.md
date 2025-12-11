# Build from a clean checkout

## Separate NVDA driving-key add-on

Build with `pwsh -NoProfile -File ./scripts/Build-NvdaAddon.ps1`, then run
`python -B -m unittest discover -s tests/nvda -v`. Tests do not use live NVDA.
CI pins Python 3.13.15 x64 and setup-python to commit
`ece7cb06caefa5fff74198d8649806c4678c61a1`.
The archive and SHA-256 file are generated under `out/nvda` using an explicit
file allowlist, fixed order/timestamps and no compression. Package tests verify
the actual archive and identical repeated builds. Nothing is installed or
restarted.
The root managed/native build remains separate and does not install Python.

## Main application and telemetry plug-in

HaulCue uses one root command for the managed and native reference builds.

## Prerequisites

- Windows 11 x64
- PowerShell 7
- .NET SDK 10.0.400 x64
- CMake and CTest 3.31.6 or newer
- Visual Studio 2022 C++ toolchain with MSVC v143 and an x64 Windows SDK

Before the first native build, acquire the pinned, hash-verified SCS Telemetry
SDK 1.14 into the ignored `.third-party` directory:

```powershell
pwsh -NoProfile -File .\scripts\Acquire-ThirdParty.ps1 -Dependency scs-telemetry-sdk
```

The build refuses a missing SDK payload. The acquisition script accepts only
the pinned manifest entry and verifies SHA-256
`C6C1F7376B7324994D9F9C567F3C4141FBBF305B6BF803BC4CFEEF2437B2023A` before
extraction.

CMake may be available on `PATH` or in the official default location
`C:\Program Files\CMake\bin`. The script selects the Visual Studio 2022,
v143 and x64 toolchain through committed presets.

## Complete build

From the repository root, run either configuration:

```powershell
pwsh -NoProfile -File .\build.ps1 -Configuration Debug
pwsh -NoProfile -File .\build.ps1 -Configuration Release
```

Each command restores the solution, builds and tests all managed projects for
`win-x64`, configures and builds the matching native preset, and runs CTest.
Managed output is written below the project `bin` and `obj` directories;
native output is written below `out/build`.

The managed restore is always executed in locked mode. Package versions are
owned by `Directory.Packages.props`, and every managed project commits its own
`packages.lock.json`. A deliberate dependency update therefore requires an
explicit unlocked `--force-evaluate` restore and a review of every changed
lock file before the normal root build can pass again.

For example, regenerate lock files deliberately with:

```powershell
dotnet restore .\HaulCue.sln --force-evaluate -p:RestoreLockedMode=false
```

Then review every lock-file diff and run `build.ps1`, which restores in locked
mode again.
