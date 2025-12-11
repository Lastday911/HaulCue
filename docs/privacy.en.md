# Privacy

HaulCue processes telemetry locally between its ETS2 plugin, companion app and
NVDA. There is no runtime network connection, cloud telemetry, analytics,
automatic update check or upload feature. Development, intentional downloads
and future cloud signing are separate activities.

Settings, bounded technical logs and the latest failure report live under
`%LOCALAPPDATA%\HaulCue`, or adjacent `data` in explicitly enabled portable mode.
Technical logs contain no driving snapshots or keystrokes. The latest failure
report contains time, exception type, error code and build identity. The diagnostic
build adds at most 16 call sites from HaulCue's own modules: module identifier
(App/Core/Telemetry), numeric method token and IL offset. These require the matching
build for offline interpretation. No file paths, method arguments, exception
messages or memory dumps are stored. The secure desktop suppresses speech.

The written message viewer retains up to 100 messages, each limited to 4000
characters plus a truncation marker, only in memory. These may contain announced
game names. A detected protected desktop or application exit clears the history;
it is not written to technical logs or automatically saved to a file.

Only an intentional command in the window or tray starts recording. By default all telemetry text
is replaced with randomly keyed identifiers stable within one capture. Real names
require `diagnostics.includeNames: true` and restart. The truck's position in
the game world is recorded only with `diagnostics.includePosition: true`. Even redacted histories may
be personal. See [diagnostics](diagnostics.en.md) for limits and deletion; old
recordings are not deleted automatically.

The map index for fuel station and rest stop hints is created locally from the
installed game files and stays on this computer. HaulCue only reads it and
transfers neither it nor the position anywhere.

On your key press, the "nearest road" query puts a console command containing
the truck's position in the game world on the Windows clipboard and replaces
its previous content. The entry is marked so that Windows neither adds it to
the clipboard history nor syncs it to other devices. Other running programs
can read the clipboard as always.

Share error reports deliberately, removing names, paths and driving data first.
Never post passwords, entire profiles or unreviewed game.log.txt files. External
test invitations must not enable silent uploads.
