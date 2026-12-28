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
| R | Fuel and rest ahead | Next fuel station and next rest stop on the own carriageway, with side and distance; time until rest |
| Z | Nearest road | Distance to the nearest road; puts a console command for the game on the clipboard |

All twelve queries are implemented. Stale telemetry still produces only an unavailable
message. New manual queries interrupt
ongoing NVDA speech. Ctrl can also
interrupt speech from other applications. To ask again, press the same shortcut
again. Each query uses the current data, not a stored announcement. There is no
separate repeat or stop hotkey; Q is unassigned by default, and R belongs to the
"fuel and rest ahead" query. A new Ctrl press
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
as “Job data unavailable”. This requires the current plug-in DLL; older
DLLs may still report an absent job as unknown. Cargo, city and company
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

## Fuel stations and rest stops ahead

This feature needs two things: the plug-in with protocol 1.1, which transfers
position and heading, and a local map index that a separate import program
creates once from the installed game files. Without both it stays silent. The
import program has not been published yet.

HaulCue announces each place once, shortly before its entry must be taken:
"Fuel station ahead, entry on the right in about 400 meters." Only places are
named where the map data says the player can actually refuel or sleep and whose
entry is reached from the own carriageway in the driving direction. Places of
the opposite carriageway are not announced. The distance is driving distance to
the entry, not the Route Advisor distance. At higher speed the announcement
comes earlier: about 20 seconds, at least 250 meters before the entry.

Nothing is announced at startup, after a pause, load or fast travel for places
already inside the announcement range, while reversing, when the road is not
recognized with certainty, when a turn would still be needed first, or when the
entry can no longer be reached in time. A fuel station and a rest stop behind
the same entry are named in one message.

The announcement itself never cuts off running speech. While it is spoken, only
an explicit query or Ctrl cuts it off; fuel, damage, connection and job messages
wait until it has ended. With the NVDA add-on 0.1.0-dev.3 or later, game keys
such as indicators, shifting or the parking brake no longer cut it off either;
until then the add-on protects only the arrow keys and WASD.

R queries the state at any time: next fuel station and next rest stop ahead with
side and distance, plus the time until the next required rest. The map index
knows a place only about one and a half kilometers before its entry; "nearby
ahead" means that range. Missing map data, map data of another game version, a
missing position and an uncertain road are reported as such, never as "nothing
ahead". With fatigue switched off in the game, ETS2 may still supply a rest
time. HaulCue cannot detect this; ignore the rest time in that case.

Limits: the route of the in-game navigation is unknown. "Rest stop ahead" is no
parking aid. The statements come from the map data and are not yet confirmed by
test drives in the game.

## Nearest road

Z helps when you are standing in a company yard and cannot find the way out.
HaulCue looks up the nearest drivable road in the local map index, says the
distance and puts a ready command for the game's developer console on the
clipboard, for example:
"Nearest road in about 60 meters. Goto command copied."

HaulCue presses no key in the game and moves nothing. You carry out the
following steps yourself:

1. Press Ctrl+Shift+Windows+Z and wait for the announcement.
2. Open the game console. That is the key to the left of the 1.
3. Press Ctrl+V and confirm with Enter. The game camera is now above the road.
4. Close the console with the same key.
5. Press Ctrl+F9. The game places the truck where the camera is.

This requires developer mode and the console to be enabled in the game's
`config.cfg` (`g_developer` and `g_console` set to `1`). HaulCue does not change
that file. Like "fuel and rest ahead", the query also needs the local map index
and the plugin DLL with position data.

The command contains a point in the middle of a lane, the height of the road
and the direction along the road. On a one-way road that is the permitted
direction, otherwise the direction the truck is already roughly facing. The
outer lane of that direction is chosen: the right-hand lane, in Great Britain
the left-hand one. On a motorway that is the right-hand lane of the own
carriageway, not the central reservation. The point stays at least 5 metres
from the ends of the section so that it does not land on a junction or the edge
of a company yard.

Limits:

- The search covers a radius of 2 kilometers; the distance is a straight line.
  If nothing is nearer, the answer is "No road found nearby."
- Lane positions are only part of a map index created since 13 December 2026.
  With an older index the point lies on the centre line of the road, and
  HaulCue adds "Lane position unknown, point on the centre line." Run the map
  import again in that case.
- Junctions and the company yard itself are not in the index. The query finds
  the nearest open stretch of road, not the exit of the yard.
- The previous clipboard content is replaced. The command contains your
  position in the game world; HaulCue keeps it out of the Windows clipboard
  history and out of syncing to other devices.
- If map data or position are missing, telemetry is stale, or Windows refuses
  access to the clipboard, nothing is copied and the reason is spoken.
- Checked in the game on 27 December 2026: the console accepts Ctrl+V and
  Ctrl+F9 moves the truck to the coordinates. The first version used the
  telemetry yaw convention, which turned the truck the opposite way and placed
  it across the lane on diagonal roads; the sign is corrected now. Not yet
  checked again in the game: whether the truck then faces the driving direction
  and stands in the lane, whether an attached trailer comes along, and whether
  the game blocks the jump on World of Trucks jobs.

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

The easiest way to change shortcuts is the HaulCue window under “Settings”;
it reports occupied and duplicate combinations before saving.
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
`fuel`, `damage`, `vehicle`, `trailers`, `distance`, `servicesAhead` and
`nearestRoad`.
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
