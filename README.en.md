# HaulCue

[Deutsch](README.md)

HaulCue reads ETS2 driving information through an own plugin for the official
SCS Telemetry SDK and announces it using NVDA. It never drives the vehicle and
does not make ETS2 menus or the freight market accessible.

**Status: unsigned pre-release (alpha). Version 0.1 is not released yet.**
Windows 11 x64, NVDA only. A separately prepared portable NVDA copy with the
HaulCue extension is required. The selected running copy is reused; otherwise
HaulCue starts it, replacing desktop NVDA if necessary. This can briefly interrupt
speech. Exiting HaulCue leaves NVDA running.

## Getting started

1. Extract the entire self-contained ZIP. No installed .NET is needed.
2. Follow [installation](docs/installation/installation.en.md) for the own plugin.
   Only copying into a protected game folder may need one-time UAC approval.
3. Select the prepared portable NVDA copy in [configuration](docs/configuration.en.md).
   NVDA and add-ons are not downloaded or installed automatically.
4. Start HaulCue.exe normally, then load an ETS2 profile and drive. The HaulCue
   window offers every query and setting by click.
5. Ctrl+Shift+Windows+G reads driving values; Ctrl alone stops speech.

All twelve [query shortcuts](docs/hotkeys.en.md), German/English output,
metric/imperial units, fuel/wear warnings and job events are implemented.
See [window, tray and diagnostics](docs/diagnostics.en.md), [privacy](docs/privacy.en.md),
[compatibility and limits](docs/compatibility.en.md), [licenses](docs/licenses.en.md)
and [building from source](docs/build.md).

## Limitations

No cloud telemetry, analytics, automatic updates, memory injection, internal hooks,
overlays, image recognition or automated game input. ATS, TruckersMP, public betas,
other screen readers and braille are excluded. Ordinary mods have no guarantee.
New manual queries and Ctrl may also stop NVDA speech from other applications.
Game-provided names may remain in the game's language. Automatic messages never
take focus from ETS2; the window and tray actions you open may move focus.

HaulCue is independent of SCS Software. The [SCS notice](docs/legal/scs-independence-and-compatibility.en.md)
describes the relationship to the game.

## License and contributions

HaulCue is open source under the [MIT License](LICENSE). Third-party components
keep their own licenses; see [LICENSING.md](LICENSING.md) for details. Bug
reports, test results and pull requests are welcome; see
[CONTRIBUTING.md](CONTRIBUTING.md).

## Development

Build: `pwsh -File build.ps1 -Configuration Release`. Package:
`pwsh -File scripts/Build-PortablePackage.ps1 -Version 0.1.0-alpha.1`.
[docs/build.md](docs/build.md) lists prerequisites and tests.
The application is not signed, so Windows SmartScreen may warn.
