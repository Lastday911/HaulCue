# HaulCue: configuration (schema 1)

## Settings in the window

All settings are in the HaulCue window under “Settings”: language, units,
automatic announcements, shortcuts, the paths to the NVDA copy and the map import
program, and the diagnostic recording options. There is no need to edit the file.

- “Save and restart” writes the file and restarts HaulCue. “Save only” writes it;
  the changes then apply from the next start.
- A duplicate or occupied shortcut and a path without a prepared NVDA copy are
  reported before saving. The file then stays unchanged.
- The previous file stays as `config.json.bak`. Every save replaces that backup.
- If the file was changed elsewhere in the meantime, HaulCue does not save.
  Restart HaulCue and make the change again.
- If a setting or the NVDA copy prevents HaulCue from starting, a window opens
  with only the settings and the reason. Correct it and choose “Save and start”.
  It stays closed while ETS2 is in the foreground.

## The file

`config.json` normally lives in `%LOCALAPPDATA%\HaulCue`. With `portable.flag`
next to the EXE it lives in the adjacent `data` directory instead. First startup
creates a complete default file and announces its path. Changes apply only after
restarting HaulCue, never during a drive. NVDA does not need a restart.

```json
{
  "schemaVersion": 1,
  "language": "auto",
  "units": "metric",
  "openWindowAtStart": true,
  "nvdaPortablePath": "NVDA/nvda.exe",
  "mapImportPath": "MapImport/HaulCue.MapImport.exe",
  "hotkeys": {
    "shortStatus": "Ctrl+Shift+Windows+S",
    "fullStatus": "Ctrl+Shift+Windows+U",
    "speed": "Ctrl+Shift+Windows+G",
    "navigation": "Ctrl+Shift+Windows+N",
    "job": "Ctrl+Shift+Windows+J",
    "fuel": "Ctrl+Shift+Windows+F",
    "damage": "Ctrl+Shift+Windows+D",
    "vehicle": "Ctrl+Shift+Windows+V",
    "trailers": "Ctrl+Shift+Windows+A",
    "distance": "Ctrl+Shift+Windows+K",
    "servicesAhead": "Ctrl+Shift+Windows+R",
    "nearestRoad": "Ctrl+Shift+Windows+Z"
  },
  "diagnostics": { "includeNames": false, "includePosition": false },
  "serviceAnnouncements": { "fuel": "always", "rest": "always" },
  "thresholds": { "fuelPercent": [20, 10, 5], "wearPercent": [5, 10, 25, 50] }
}
```

- Language: `auto` uses Windows UI language (English for `en`, German for `de`
  and as the fallback for other languages);
  `de` and `en` explicitly override it.
- Units: `metric` or `imperial`, independently of language. Imperial fuel amounts
  use US gallons.
- `openWindowAtStart`: `true` (default) opens the HaulCue window at startup unless
  ETS2 is in the foreground. `false` starts in the notification area only.
- `mapImportPath`: path to the separate map import program for the “Import map”
  button. Relative paths start at the folder of HaulCue.exe. HaulCue does not
  include that program and starts it only on a click.
- Hotkeys: see [keyboard shortcuts](hotkeys.en.md). Ctrl alone stops speech and
  has no configurable hotkey entry.
- `diagnostics.includeNames`: only explicit `true` permits full names in a
  user-started recording. This setting does not start recording; use the window
  or the tray command. `false` is the safe default.
- `diagnostics.includePosition`: only explicit `true` writes the truck's
  position in the game world into a user-started recording. It is independent
  of `includeNames`. `false` is the safe default.
- `serviceAnnouncements.fuel` and `serviceAnnouncements.rest`: when fuel
  stations and rest stops ahead are announced automatically. `always` (default)
  announces every reachable place. `whenNeeded` announces fuel stations at 25
  percent fuel or less or with an unknown fuel level, and rest stops once the
  next rest is due within 120 game minutes. `off` disables the announcement; the
  R query stays available. An unknown value is reported and keeps that
  announcement off. The feature needs the local map index, see
  [keyboard shortcuts](hotkeys.en.md).
- Confirmed percentage thresholds are fixed in 0.1. Different arrays produce a
  warning and use the defaults above, not modified warning rules.
- There is no `speech.provider`: only NVDA is supported.

Strict UTF-8 JSON allows no comments or trailing commas. One UTF-8 BOM is accepted;
other encodings are not. Maximum file size is 1 MB. Missing fields use defaults;
valid legacy partial configurations without `schemaVersion` are migrated in memory
to schema 1, fully validated and installed without overwriting concurrent editor
saves. The original remains as
`config.json.<identifier>.bak` in the same directory. Schema 1 is not rewritten.
Any invalid, duplicate or unknown field prevents on-disk migration. A required
migration fails safely if writing/backing up is unavailable. Other version numbers
are not interpreted as invented legacy formats.
An interrupted handoff leaves `config.json.migration-original` and stops startup
safely. Back up both files separately, close HaulCue and deliberately restore the
desired configuration. Move the recovery original out of the data directory only
after verified recovery. HaulCue does not create defaults over interrupted migration.

Invalid ordinary fields use defaults while valid neighbouring fields remain
effective. Duplicate known fields are ambiguous and use defaults. Unknown fields
are reported and ignored. Errors are collected with file, field, line and reason,
spoken and shown outside the ETS2 foreground. For very long lists, speech points
to the complete local `pending-hotkey-error.txt` file. The locked screen suppresses
all output; deferred errors appear at the next safe startup.

Exception: invalid, duplicate or occupied hotkeys and unsupported schema versions
abort startup. Malformed JSON or invalid UTF-8 use complete defaults. An unreadable
file or inability to create a first configuration is a startup failure. Damaged
files are never automatically replaced.

## Automatic portable NVDA startup

HaulCue uses the prepared portable NVDA copy with the driving-key add-on.
`nvdaPortablePath` selects its local executable; relative paths resolve against
HaulCue.exe's directory, not the working directory or the configuration directory.
The default is the adjacent `NVDA/nvda.exe`. A different local location can be
configured once using an absolute path. No whole-drive search, download or
automatic NVDA/add-on installation occurs.

An already-running selected copy is reused. Otherwise HaulCue starts it, replacing
desktop NVDA if necessary. This explicitly authorized switch ends the previous
NVDA instance and briefly interrupts speech. The executable and the driving-key
add-on files in adjacent `userConfig` must exist before replacement is attempted.
File presence does not prove an add-on is enabled; disabled add-ons stay disabled.
Launch uses no elevation and passes `--minimal` and the portable `userConfig`.
HaulCue waits up to 20 seconds for matching process identity, the local readiness
signal from add-on `0.1.0-dev.2` or later, and Controller availability.
The signal is set only after NVDA startup completes and contains no driving data.
After installing, updating or reloading the add-on, fully restart NVDA before
starting HaulCue. A disabled add-on produces no signal and causes an explained
startup failure rather than premature speech.
Failure stops HaulCue; errors do not open dialogs over focused ETS2 or the locked
desktop. No NVDA launch occurs on a secure/unknown desktop. HaulCue shutdown leaves
NVDA running and does not switch back to desktop NVDA. A standalone EXE is not a
complete portable copy.

## Safe test

### Storage and process control

The default data directory is `%LOCALAPPDATA%\HaulCue`; `portable.flag` selects
`data` beside `HaulCue.exe`. Writability is checked before NVDA/hotkey startup,
even with an existing configuration. There is no silent fallback. Subdirectories:
`logs` for new plugin error logs, `crashes` for the latest technical error report,
and `diagnostics` for user-started recordings. Existing older logs/pending files at the
data root are not deleted. Crash reports contain time, exception type and error
number, not driving data or exception messages. Unwritable storage cannot hold a report.

Press Windows+B, select HaulCue with arrow keys, then use the context-menu key or
Shift+F10; see [diagnostics](diagnostics.en.md) for its commands and the main
window. Opening
configuration first shows the restart reminder; this deliberate action may move
focus. Alt+Up from an opened subfolder reaches the shared data root.

Restart HaulCue closes readers, speech and hotkeys, then releases the user mutex
before launching exactly one replacement. NVDA keeps running. Opening the EXE a
second time announces “HaulCue is already running” through the existing instance,
without launching NVDA again. Protection spans Windows sessions of the same user.
The lock screen suppresses this notice. Errors never trigger automatic restart.

Unexpected errors are recorded locally. No dialog opens over foreground ETS2 or
a protected desktop; the explanation is deferred to the next safe startup. Forced
process termination or an OS crash cannot guarantee a report.

### Stationary acceptance

1. Open the EXE again while HaulCue runs: one already-running notice; G still
   works, with no game menu or automatic focus change.
2. Select Restart HaulCue in the tray, then test G. NVDA should keep running,
   with no occupied-hotkey error.
3. Open configuration and log folder through the tray; check NVDA labels and
   keyboard operation. Never test corrupted files during a drive.

### Language and configuration errors

Exit HaulCue and back up your configuration. Set `language` to `en` and `units`
to `imperial`, start HaulCue and check G/F. Exit again, change only `units` to
`invalid` and restart: expect an English error with file/field/line, English
speech and metric units. The file must remain unchanged. Restore your backup
afterwards. Do not test invalid configurations during a drive.
