# Main window, tray menu and local diagnostics

## Main window

HaulCue opens a window with five sections when it starts. It stays closed while
ETS2 is in the foreground. The list on the left switches sections with the arrow
keys or a click; Ctrl+Tab and Ctrl+Shift+Tab work from anywhere.

- **Overview:** state of telemetry, NVDA, map data and diagnostic recording, each
  with the matching button. Restart and exit HaulCue here as well.
- **Queries:** all twelve queries as buttons with their shortcuts, followed by the
  last message as text and a button that stops speech.
- **Messages:** the last 100 messages for reading.
- **Settings:** see [configuration](configuration.en.md).
- **Help:** guides, recording and log folders, configuration file and version.

Closing the window or pressing Escape only hides it; shortcuts and announcements
keep running. To open it again, start HaulCue.exe once more, click the icon in the
notification area or choose “Open HaulCue” there. Automatic announcements never
open the window.

“Import map” starts the separate map import program, which has not been published
yet. Its path is under “Programs”
in the settings. The import takes about a minute; restart HaulCue afterwards.

## Tray menu

Press Windows+B, select the HaulCue icon and open
its menu with the context-menu key or Shift+F10. You may first need to expand
hidden icons. Use arrow keys, Enter and Escape. NVDA reads native Windows menu
items. This intentional focus change is permitted; automatic notices never
open the menu.

Commands: open HaulCue, settings, connection status, test NVDA, show messages,
open configuration file, open log folder,
start/stop diagnostic recording, About HaulCue, restart HaulCue and exit.
Status is refreshed when opening the menu; selecting it speaks through the
guarded NVDA output. Opening configuration reminds you that edits take effect
after restarting. Restart also ends any active recording.

“Test NVDA” shows “HaulCue NVDA speech test.” in the Messages section. After the
window transition, the sentence is sent to NVDA. Detected connection errors appear
there. Successful submission does not establish that speech was audible.

If NVDA stops answering while HaulCue runs, for example during an NVDA restart,
HaulCue keeps running. Messages from that time are lost and not repeated later,
warnings included. Once NVDA answers again, HaulCue speaks again without being
restarted; this can take about a second. HaulCue may cancel the NVDA speech
running at that moment once.

“Show messages” opens the last 100 texts dispatched for speech, including text
whose subsequent speech submission failed. Long texts are truncated after 4000
characters. “Refresh” loads the current history; Tab moves between text and buttons,
and Escape closes. Automatic announcements never open a window or replace text
while you read it. History exists only in memory, may contain game names, and is
cleared on a detected protected desktop and on exit.

## Local files

Default: `%LOCALAPPDATA%\HaulCue`. An explicitly created `portable.flag` beside
the executable selects its local `data` directory instead.

- `logs`: at most five technical files of about 1 MB each. The historical
  `plugin-failures.jsonl` family now also holds startup, shutdown, connection
  transitions and technical error codes. No 10-Hz snapshots, names, keystrokes
  or exception text.
- `crashes`: the last bounded failure report (`last-error.json`). The diagnostic
  build adds at most 16 numerically identified call sites from its own modules,
  without file paths, arguments, exception text or driving data. Windows errors
  also carry their numeric code in `NativeErrorCode`. Retain its build
  identity and matching program files for interpretation. Not a full memory dump.
- `diagnostics`: user-started `recording-….haulcue.jsonl` captures only. From
  the opened log folder, go up one level and enter `diagnostics`.

A recording stops manually, on exit, after two hours or before 250,000,000 bytes.
A bounded disk queue keeps recording work off the live telemetry reader. Overflow
or disk errors stop recording and attempt a guarded spoken notice. Damaged or
unfinished files are not accepted as complete replays. Stop/exit waits at most
two seconds for the recording writer before requesting cancellation; a stuck
driver must not hold the application open. Such files may remain incomplete.
Limits apply per recording;
old captures are not automatically deleted. Remove unwanted captures yourself
to limit total disk usage.

Cargo, city, company, plate and other text fields are replaced with randomly keyed
identifiers stable within one capture, preserving detectable identity changes for
rule tests. The key is not saved. Actual names require `diagnostics.includeNames:
true` in JSON and a restart. The truck's position in the game world is recorded
only with `diagnostics.includePosition: true` and a restart, independently of
the names option. Even redacted captures contain driving histories; share them
deliberately. There is no upload path.

## Backend errors and the current build

About HaulCue shows the compiled version and source commit of the running app.
Startup logs (`Build`) and crash reports use the same identity. Do not select
executables by modification date. In the development workspace, start only
`out\versions\latest\HaulCue.exe`; predecessors are under `out\versions\archived`.
`scripts/Set-LatestBuild.ps1` verifies the entire hash manifest of a newly built
package, archives the previous folder, then promotes the candidate. Close HaulCue
first; the script does not stop NVDA or ETS2. It refuses automatic deployment when
`portable.flag` or `data` is present, protecting portable user settings. SHA-256
detects changed bytes but does not establish publisher identity.

Backend errors distinguish process detection, shared-memory access and plugin
writer state, including the Windows/HRESULT code in hexadecimal when available.
Record the code, build and whether ETS2 was running. Do not elevate applications
or disable security protections as a workaround. Dialogs stay suppressed over
foreground ETS2; pending errors are retained for the next safe startup.

Rolling logs now also record `Event: 7` (baseline), `Revision` and `Baseline`:
0 startup, 1 new writer, 2 profile change, 3 data gap or renewed output baseline
after a protected desktop. No 10-Hz snapshots are logged. `FailureKind`:
0 missing plugin, 1 incompatible protocol, 2 unsupported environment, 3 memory
backend, 4 process detection, 5 writer state. `Event: 8` records that NVDA
stopped answering, with the Windows error code in `ErrorCode` (1460 for a
timeout); `Event: 9` records that NVDA answers again. Each appears once per
outage. `ErrorCode` is numeric; `Dropped`
counts lost log entries. Log loss or rotation limits evidence; empty logs are
not proof of ten-hour stability. Preserve test evidence locally.

## Developer replay

Versioned JSON Lines preserve sequence numbers, relative monotonic time in
100-nanosecond ticks, normalized snapshots, baseline reasons, events and observed
output permission. A name-free checkpoint captures the relevant prior warning
state at the first recorded update. The actual update and its events are preserved,
including when recording starts mid-drive. Replay must use the matching versioned
rule set. Replay is for telemetry/rule tests, not keyboard playback or vehicle
control. Manual queries and audible NVDA speech are not recorded. Internal readers
validate completion, order and version; there is no user-facing replay command yet.

## Test package

The ZIP is self-contained for Windows x64 and does not require installed .NET.
Extract everything, not just HaulCue.exe. Install the own plugin using the included
guide. A prepared portable NVDA copy with the HaulCue extension is separately
required; `nvdaPortablePath` must point to it. The ZIP deliberately excludes your
NVDA copy and settings. Automatic startup does not create or install that copy.
This build is unsigned.
