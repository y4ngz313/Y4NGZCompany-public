# BlacksiteChurnChecks

Headless suite for #1219 slice B and #1233 S2. Run it with
`tests/run-regressions.ps1 -Suite BlacksiteChurnChecks -Configuration Debug` or
`dotnet run --project tests/BlacksiteChurnChecks`. Python is not needed.

It pins `.claude/skills/blacksite-log-forensics/blacksite-churn.py` to round 3 of the 2026-09-26
playtest, the round where members 0-3 alternated `Infiltrate`/`Escort` and re-crossed the main
entrance 166 times, pins the entrance gate's `[UAT][Entrance] event=refused` line, and drives the
mission-world rules the host applies (`BlacksiteMissionWorld`: the squad's world is the objective's
world), including a replay of round 1 of the 2026-09-27 playtest.

It links `BlacksiteMissionWorld.cs`, `BlacksiteSquadFocusPolicy.cs` and the phase and kind enum
stubs of `tests/BlacksiteJobLifecycleRegression` (the real enums need Unity; the native
`BlacksiteDutyChecks` pins the stubs against them).

## Fixture

`fixtures/round3-89750-128470.txt` is lines 89750-128470 (1-based, inclusive) of
`874-playtest-0923\playtest-2026-09-26-1120\LogOutput.log` under the artifacts root, kept verbatim
but filtered to the `[UAT]` areas Job, Planner, Entrance, SmartPath, Squad, Capture, Monitor,
Drive, Mission, Objective, Navigation, Wait and WorldCommit. Its first line is a `#` comment naming
the source, the range and the filter. It is a `.txt` because `.gitignore` ignores `*.log`.

## Checks

a. **Parser equivalence.** `ChurnScript` reads the regex literals `TS`, `JOB`, `PLANNER`,
   `ENTRANCE`, `SMART`, `SQUAD` and `CAPTURE`, and the monitor event rule
   (`MONITOR_PREFIX`, `MONITOR_EVENTS` and `monitor_sample`'s `head = re.match(...)`), out of the
   script at run time and compiles them with .NET `Regex`; a missing or duplicated name fails with
   its name. `ChurnPort` is a line-for-line port of `tally()` and `monitor_summary()`. Over the
   fixture the suite asserts the per-member `[Job]` issue counts by kind, the `[Planner]` samples,
   the per-member and total `event=cleared` crossings (159) and the monitor verdict counts, then
   compares the rendered tally and `--monitor` text with what the script printed for the fixture.
   Plain string tests count the raw lines, and the parsed count must equal the raw count for every
   `[Job] t=<t> member=..., kind=...` issue line (230; the `event=retarget, kind=retarget` job
   events are not issues), every `[Entrance] ... event=cleared` line, every `[Capture]` line and
   every `[Monitor]` line, so a regex edit that stops matching fails loudly.

b. **Refused line.** `BlacksiteMissionWorld.RefusedLine` is exactly the contract's
   `event=refused, member=<n>, world=<destination>, missionWorld=<outside|inside>,
   reason=notMissionWorld` format, the script's `ENTRANCE` regex reads it as `event=refused` for its
   member, and the tally counts refusals in their own `Entrance refusals` line, never as crossings.

c. **Round-1 replay.** The 26 `event=cleared` crossing requests of
   `874-playtest-0923/playtest-2026-09-27-1954/rounds/round1-adamance-payload.log`, with the
   objective's reservations, pickups, drops, loss and recall from the same log, run in order
   through the gate. A gate that admits every doorway reproduces the logged round and crosses a
   member more than once per objective-world change; the mission-world gate admits 16, refuses 5
   (5 more are already on their far side), changes the objective's world only at the five carrier
   crossings, their drops, the loss and the recall, and crosses each member at most once per change.
   The row prints the deleted rule's eleven epoch commits and five oscillation expiries beside it.

d. **MissionWorld.** The rules `RequiresInterior` and the entrance gate read, one row per rule:
   (a) a record dropped inside keeps the mission world inside, so the former carrier walking back
   out is admitted in again and a helper inside is refused the exit; (b) helpers cross only toward
   the objective's world for an Available, Reserved or Carried record, and with no objective the
   baton raiders clear inside while other spawns stay outside; (c) a Carried record with a live
   carrier is where the carrier stands, so the carrier crossing with it flips every member's
   permission; (d) of two live non-Loot records in opposite worlds the primary focus record
   (`TryFocusRecord`: Carried over Reserved over Available, ties to the earlier record) decides,
   and Loot never does.

## When the script changes

A change to what the default tally or `--monitor` prints for this fixture must update the pinned
lines in `Program.cs` with the script's new output.
