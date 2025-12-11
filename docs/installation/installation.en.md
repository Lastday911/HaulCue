# Install the HaulCue telemetry plugin

## Plugin error: check these first

- **No telemetry:** Finish loading a profile and drive. HaulCue also waits when
  the DLL is missing; waiting does not prove successful installation.
- **Incompatible protocol:** Record expected/found versions. Use the app and own
  plugin from the same verified ZIP. Unknown major versions are not read. Never
  rename a different plugin to match the expected filename.
- **Blocked/unloaded DLL:** Verify source and SHA-256 first. Do not broadly disable
  Windows protection. Once provenance is confirmed, inspect any file block in its
  properties; stop if uncertain. Look for the plugin load failure in ETS2's
  `game.log.txt`. It may contain profile/user names; share only redacted relevant lines.
- Restart ETS2 completely after replacing its plugin. Restarting HaulCue alone
  cannot reload a DLL in an already running game.

## Safe first installation

Extract the complete package into your own writable directory. .NET is included.
A separately prepared portable NVDA copy with the HaulCue add-on is required;
configure its `nvdaPortablePath`. The package does not install it.
In Steam use ETS2 → Properties → Installed Files → Browse to locate the actual
game directory. Copying into a protected game folder may require one-time Windows
administrator approval. Run both HaulCue and ETS2 normally afterwards, never elevated.

1. Exit Euro Truck Simulator 2.
2. Copy `haulcue-telemetry.dll` into the `bin\win_x64\plugins` directory of your ETS2 installation.
3. Start ETS2 and inspect its telemetry SDK notice. This notice is not proof of a digital publisher signature; use only the own plugin whose provenance you verified.
4. Then start `HaulCue.exe` without administrator rights.

The published `win-x64` package includes the required .NET 10 and Windows Desktop runtime. Users do not need to install or update .NET. Such a prompt indicates an incorrectly produced package and must not appear in a released build.

HaulCue may also be started before ETS2 and starts the prepared portable NVDA copy automatically when needed. It waits for the plugin during game startup and profile selection, then connects automatically when the plugin is ready. A slow start no longer causes a plugin error after ten seconds.

Select your profile, accept the SDK notice if prompted, and load a drive. Then press `Ctrl+Shift+Windows+G` to query speed, gear and cruise control. `Ctrl+Shift+Windows+N` announces remaining distance, remaining time and speed limit. Until driving data is available, the query reports its unavailability; paused output is labelled accordingly. If data remains unavailable during a loaded drive, verify that `haulcue-telemetry.dll` belongs to the installed HaulCue version and is located in the x64 plugin directory. Restart ETS2 after installing a plugin. HaulCue also keeps waiting when the DLL is actually missing, because it cannot reliably distinguish this case during game startup.

## Extended queries and plugin update

F and K now provide fuel and odometers, J the job, D truck wear and A trailer/cargo
damage. All still use `Ctrl+Shift+Windows`; see `hotkeys.en.md` in the documentation
directory for details.

A corrected plugin DLL ensures that “no job” can be distinguished reliably from
unknown data. Exit ETS2 before replacing it, back up the old DLL outside the plugin
directory, then copy the new test build's `haulcue-telemetry.dll` into the same
location. The protocol remains 1.0. Do not leave another old plugin DLL in the
plugin directory. Then restart ETS2 and HaulCue.

## NVDA output

The current build uses the prepared portable NVDA 2026.2 copy with the driving-key add-on. Configure its local executable once in `nvdaPortablePath`; the default is the adjacent `NVDA/nvda.exe`. See `configuration.en.md`. HaulCue reuses the running target or starts it automatically, replacing desktop NVDA when necessary. Switching briefly interrupts speech. Preparation is checked before replacement; HaulCue does not download or install NVDA or add-ons. Only the x64 NVDA Controller Client 2026.2 is bundled, not a complete NVDA copy. A failed bounded startup attempt stops HaulCue. Error dialogs appear only outside the ETS2 foreground on the normal Windows desktop; otherwise the error is deferred locally. No NVDA launch occurs on a secure desktop.

A new manual query and Ctrl alone use `nvdaController_cancelSpeech`. This NVDA command stops all currently running NVDA speech and can therefore also interrupt a message from another application. After a manual query, HaulCue speaks only the new answer. To ask again, press the same shortcut again; this uses the current data. There is no separate repeat shortcut.

## Updating and removal

Exit HaulCue and ETS2 before updating. Back up settings and wanted local diagnostics.
Extract and verify the new ZIP separately; do not mix one new EXE with old runtime
files. Replace only `haulcue-telemetry.dll`, keeping any backup outside the plugin
directory. Never move or delete other plugins. There is no automatic update check.

To remove, exit both applications and remove only
`bin\win_x64\plugins\haulcue-telemetry.dll`. Remove your HaulCue package directory
if desired. Remove `%LOCALAPPDATA%\HaulCue` or explicitly portable `data` only after
backing up wanted files. Leave NVDA and other add-ons intact. Deliberately remove
the separately installed HaulCue extension using that NVDA copy's add-on manager.
