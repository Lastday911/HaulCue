# HaulCue hotkeys in the current test build

Every query shortcut includes **Ctrl + Shift + Windows**. To stop speech, press **Ctrl alone**, left or right.

A separate NVDA add-on keeps arrow and WASD key presses from cancelling speech.
It is installed into the portable NVDA copy; a desktop NVDA installation does not
contain this add-on.
See [configuration](configuration.en.md) for preparation and limitations.
Query bindings and the ETS2 plug-in DLL remain unchanged.

| Additional key | Command | Current test build |
|---|---|---|
| G | Driving | Speed, gear and cruise control |
| S | Short status | Driving, fuel percentage, navigation and currently critical damage |
| U | Full status | All available information in nine sections |
| N | Navigation | Remaining distance, remaining time and speed limit |
| J | Job | Cargo, source/destination, companies, expected income, deadline and planned distance |
| F | Fuel | Percentage, amount, capacity and estimated range |
| D | Damage and wear | All five truck wear components individually |
| V | Lights and vehicle states | Engine, parking brake, indicators, hazards, lights and wipers |
| A | Trailers and cargo | Attachment, wear and cargo damage per trailer; job cargo damage separately |
| K | Odometers | Truck odometer and distance this session |

All ten queries are implemented. Stale telemetry still produces only an unavailable
message. New manual queries interrupt
ongoing NVDA speech. Ctrl can also
interrupt speech from other applications. To ask again, press the same shortcut
again. Each query uses the current data, not a stored announcement. There is no
separate repeat or stop hotkey; R and Q are unassigned by default. A new Ctrl press
clears HaulCue's queue and stops NVDA. Holding or releasing Ctrl does not stop
again. Starting a query by pressing Ctrl first still works. Passive Windows input
detection does not swallow keys or record keyboard input.

## Driving and navigation

G announces speed, the displayed gear (falling back to the selected gear if the
displayed value is missing), and cruise control. Example:
“80 kilometers per hour. Gear 12. Cruise control active, 90 kilometers per hour.”
A disabled cruise control is explicitly announced as “Cruise control off”.
Negative speed from 0.1 kilometers per hour is announced as reversing, even when
the rounded number is zero; below that the truck counts as standing. A negative
gear is “Reverse gear” and gear zero is “Neutral”.

N announces the game navigation's remaining distance and time, plus the game's
speed limit. The limit also depends on the ETS2 Route Advisor speed-limit setting.
A missing or zero limit is “Speed limit unavailable”, never “unrestricted”.
Zero remaining meters or minutes remain valid values; they do not imply that a
job has ended.

Each missing field is named explicitly. Paused queries read the last data with
a “Game paused” prefix. Stale, disconnected or failed telemetry produces only
“Telemetry unavailable”. These queries do not generate automatic cruise-control
or speed-limit warnings. Startup loads language and units from the
[configuration](configuration.en.md).

## Fuel and odometers

F announces fuel percentage, amount remaining, tank capacity and estimated range
in that order. Range comes only from valid game telemetry; HaulCue does not
calculate a replacement from consumption. Missing or invalid fields are named
individually. Zero capacity is invalid, but zero fuel means an empty tank. If the
amount exceeds capacity, no percentage is invented; individual valid readings
remain audible. Imperial volumes are explicitly US gallons.

K separates “Truck odometer” from “Distance this session”. Session distance belongs
to the ETS2 game/profile session, not a job, and does not reset on a short connection
interruption.

## Job

J announces an active job in this order: cargo, cargo mass, source city/company,
destination city/company, expected income, delivery deadline and planned job
distance. The deadline uses game time, not wall-clock time, and distinguishes
due now, remaining time and overdue. Income is the expected amount before
possible penalties. Planned distance is not navigation distance remaining and,
according to the SDK, excludes ferry distance.

“No active job” requires an explicitly known state. Unknown job data is announced
as “Job data unavailable”. This requires the corrected HC-045 plugin DLL; older
test DLLs may still report an absent job as unknown. Cargo, city and company
names retain the game's language. Mixed-language announcements are allowed.
Missing companies, for example in special transports, are named as unavailable;
shortened names are marked “truncated” and never completed by guessing.

## Wear, trailers and cargo

D names engine, transmission, cabin, chassis and wheels separately. No truck total
damage is invented. The highest-value selection for the
short status compares valid unrounded values and uses this component order on
ties. Short status includes the highest truck value only at 50 percent or above.

A speaks all reported trailers in SDK-index order, numbered from 1 for users:
attachment, body wear, chassis wear, wheel wear and cargo damage. Gaps in numbering
are not renumbered. A reported detached trailer remains identifiable with its state.
Job cargo damage follows as a separate value for a known active job. Values are
never combined into total or average damage. An unknown trailer list differs from
“No trailers reported”; missing values do not become zero percent.

These queries share G and N's pause, freshness and secure-screen guards. They do
not themselves trigger automatic warnings. Independent connection, fuel and
separate wear/damage warnings and confirmed job events are now active.

## Automatic announcements

Real game events announce “Job delivered” and “Job cancelled”. The official SCS
SDK delivers no event for accepting a job, failing one, or connecting and
disconnecting a trailer. HaulCue therefore does not announce these
automatically; J and A read the current state. The announced events also work
while paused (for example when delivering); driving warnings remain paused. Missing snapshot fields, startup,
reconnection, profile changes and event gaps never invent events. Confirmed new
events remain ordered and deduplicated; manual queries have higher priority.

HaulCue announces waiting for telemetry once at startup, then the first connection.
A continuously unavailable state produces one loss announcement after five seconds,
followed by one reconnection announcement. For missing live frames this means two
seconds until stale plus five seconds of loss debounce. Paused counts as connected;
waiting for a game that has not started does not repeat. Pending old driving answers
are discarded on connection loss.

Fuel warns when reaching or falling below 20, 10 and 5 percent. A warned threshold
rearms only at least three percentage points above it. Truck components, each
trailer's body/chassis/wheels, and trailer/job cargo damage warn separately at
5, 10, 25 and 50 percent. Those thresholds rearm only after falling at least one
percentage point below them. Fuel at 5 percent and wear/damage at 50 percent are
critical. Text explicitly identifies the reached threshold.

An existing condition at startup, after pause or a data gap is silent. Missing
values are not zero. Warnings do not repeat periodically. Ctrl alone stops this
speech too; the locked screen suppresses all output. Do not deliberately damage
the truck or run out of fuel for testing: synthetic tests cover threshold sequences.

## Vehicle states and status

V names engine, parking brake, left and right indicators, hazards, parking lights,
low beam, high beam and wipers. Unknown does not mean off. Hazards are never inferred
from both indicators. The SDK wiper channel only supplies on/off, not a real speed
setting. Conflicting wiper readings are unavailable.

S includes driving, active cruise control, fuel percentage and navigation distance/time
remaining. The highest critical truck wear value (50 percent or above), critical trailer
wear and cargo damage are labelled separately. Noncritical vehicle states and disabled
cruise are omitted; engine off or an applied parking brake does not imply a hazard.

U follows connection/pause → driving → fuel → odometers → navigation → job → truck
wear → trailers/cargo → vehicle states. S and U omit unknown optional values without
empty headings; thematic queries still name them explicitly. U can be long with ten
trailers: Ctrl alone stops speech and a new query interrupts as before.

## Change bindings

An optional `config.json` in `%LOCALAPPDATA%\HaulCue` may contain a `hotkeys`
object. With `portable.flag` next to the executable, HaulCue reads `data\config.json`
next to the application instead. A missing file is created with complete defaults;
see [configuration](configuration.en.md).

```json
{
  "hotkeys": {
    "speed": "Ctrl+Alt+F8"
  }
}
```

Command identifiers are `shortStatus`, `fullStatus`, `speed`, `navigation`, `job`,
`fuel`, `damage`, `vehicle`, `trailers` and `distance`.
Remove manually added legacy `hotkeys.repeat` and `hotkeys.stopSpeech` entries;
each is rejected with an
error message like any unknown command.
Omitted commands keep their defaults. Supported modifiers are Ctrl/Strg,
Shift/Umschalt, Windows/Win and Alt, with exactly one A–Z letter, 0–9 digit or
F1–F24 key except F12. At least one modifier is required. F12 is reserved for
Windows debuggers.

Restart HaulCue to apply changes. Invalid, duplicate or occupied combinations
abort startup and name the affected command. Previously registered keys are
released. An invalid file is never overwritten. No dialog opens while ETS2 has
focus; speech is also suppressed on a locked screen. The error is retained for
the next safe start.
